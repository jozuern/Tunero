using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>
    /// The row's action button: the same action its label names (<see cref="TweakItemViewModel.Action"/>). A click during the
    /// quick rescan is decided by the row that rescan leaves: when its button would now do something else (the change
    /// before this one already set it, or solved the problem), nothing is left to do.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRunAction))]
    private async Task RunActionAsync(InspectorItem? item)
    {
        item ??= SelectedItem;
        switch (item)
        {
            case TweakItemViewModel { Action: not RowAction.None } clicked:
                await Runner.InTurnAsync(() => CurrentRow(clicked) switch
                {
                    var now when now.Action != clicked.Action => NothingLeftToDo(),
                    { Action: RowAction.Undo } now => Runner.UndoAsync(now.Tweak),
                    var now => Runner.ApplyAsync(now.Tweak),
                });
                break;
            // Before the fix: a note can know a tweak it does not offer, and its button leads somewhere else.
            case FindingItemViewModel { NextStep: { } next }:
                await TakeNextStepAsync(next);
                break;
            case FindingItemViewModel { Fix: { } offered } clicked:
                await FromOverviewAsync(() => Runner.InTurnAsync(() =>
                    _state.Findings.FirstOrDefault(f => f.Key == clicked.Finding.Key) is { } now && FixFor(now) is { } fix && fix.Id == offered.Id
                        ? Runner.ApplyAsync(fix) : NothingLeftToDo()));
                break;
        }
    }

    private Task<bool> NothingLeftToDo()
    {
        ShowResult(Loc.Instance["Result_NothingToDo"]);
        return Task.FromResult(false);
    }

    /// <summary>
    /// The row that stands for <paramref name="row"/> now: a rescan builds every row again. One no list shows (a filter, the
    /// Expert switch) is built from the last scan; the old one only when that no longer knows the tweak.
    /// </summary>
    private TweakItemViewModel CurrentRow(TweakItemViewModel row)
    {
        var (games, others) = AllRows();
        return FindRow(row.Key, CurrentPage == Page.Games, games, others) as TweakItemViewModel
            ?? (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == row.Tweak.Id) is { } p ? PaneRow(p) : row);
    }

    /// <summary>Switch on a tweak row: on = apply (confirmation first), off = undo. The switch shows the real state.</summary>
    public async Task ToggleAsync(TweakItemViewModel item, bool on)
    {
        // Called from the switch's binding setter: the confirmation dialog must not open inside the click and the
        // switch's property update (undo reaches ShowDialog before its first await), as SwitchRow.RunAsync does.
        await Task.Yield();
        var done = false;
        try
        {
            // During the quick rescan it waits, and then goes by the row as it is by then.
            done = await Runner.InTurnAsync(async () =>
            {
                var now = CurrentRow(item);
                if (!CanChange) ShowResult(Loc.Instance["Change_Busy"]);
                else if (on && !now.IsOn) return await Runner.ApplyAsync(now.Tweak);
                else if (!on && now.HasBackup) return await Runner.UndoAsync(now.Tweak);
                else if (!on) ShowResult(Loc.Instance["Tweak_NoBackup"]);
                return false;
            });
        }
        finally
        {
            // A switch that was just turned on and confirmed stays on until the rescan rebuilds the row (flipping back for a
            // few seconds reads like a failure); cancelled or failed, it shows the real state again.
            item.ResetSwitch(done ? on : null);
            if (CurrentRow(item) is var now && now != item) now.ResetSwitch(done ? on : null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task ApplyRecommendedAsync() => Runner.InTurnAsync(async () =>
    {
        if (_state.Plan.IsEmpty)
        {
            ShowResult(Loc.Instance["Rec_None"]);
            return;
        }
        // Only the ticked lines of the plan on the overview (all of them unless the user unticked some).
        var chosen = Recommendations.Where(r => r.IsSelected && r.Tweak is not null).Select(r => r.Tweak!).ToList();
        if (chosen.Count == 0)
        {
            ShowResult(Loc.Instance["Rec_NoneSelected"]);
            return;
        }
        await Runner.ApplyBatchAsync(chosen, Loc.Instance["Rec_Title"], Loc.Instance["Rec_Intro"], new ApplyOptions(), improves: true);
    });

    /// <summary>
    /// The first sign-in on a PC installed from Tunero's install media (<see cref="FirstSignInStart.ApplySwitch"/>, once its
    /// pending marker was taken), after the first scan: the profile's recommended changes exactly as --apply-recommended
    /// picks them (<see cref="CommandLineApply.RecommendedPlanAsync"/>), applied as the only change with the banner showing
    /// each one, without the confirmation (the owner chose them on the media) and without a restore point (a new
    /// installation has nothing to go back to). Changes needing their own confirmation stay on the Overview. Whenever a plan
    /// was made, the pages read the PC again and Changes opens with the result (also after an error, with what was applied
    /// listed there), and each change can be undone there. Without a scan, with a profile this PC does not offer (a laptop
    /// profile on a desktop) or while another change runs, nothing is applied and the message says so.
    /// After the profile, in the same run, the <paramref name="apps"/> the media named are installed with winget one after
    /// the other (<see cref="InstallFirstSignInAppsAsync"/>); the result names those that were not, and Install and update opens
    /// with them ticked. The <paramref name="changes"/> the media named besides go first: where one of them conflicts with
    /// the profile's, the user's own choice counts.
    /// </summary>
    public async Task FirstSignInApplyAsync(string profileId, IReadOnlyList<string>? apps = null, IReadOnlyList<string>? changes = null)
    {
        apps ??= [];
        changes ??= [];
        if (ScanFailed || Profile is null)
        {
            Log.Warn("firstsignin", "the first scan failed: nothing applied");
            ShowResult(WithApps(Loc.Instance["Media_FirstSignInScanFailed"], [], apps), InfoBarSeverity.Error);
            return;
        }
        var known = _catalog.Profiles.Profiles.FirstOrDefault(p => p.Id == profileId);
        var name = known is null ? profileId : ProfileName(known);
        RecommendedSelection? plan = null;
        IReadOnlyList<TweakDefinition> own = [];
        BatchOutcome? outcome = null;
        Exception? error = null;
        IReadOnlyList<string> installed = [];
        using var run = _services.History.BeginRun(Optimizer.Core.History.HistorySource.FirstSignIn);
        var ran = await Runner.RunExclusiveAsync("first sign-in", Loc.Instance.Format("Media_FirstSignInTitle", name), async work =>
        {
            try
            {
                work.Indeterminate(Loc.Instance["Scan_Running"]);
                (var pc, plan) = await CommandLineApply.RecommendedPlanAsync(_services, profileId, null, _state.IgnoredKeys(), _state.IgnoredTweakIds(), newPc: true);
                // A profile this PC does not offer applies nothing, but the user's own changes are still applied and the apps
                // below installed (no return here).
                own = OwnFirstSignInChanges(_services.Catalog, pc, changes);
                var together = own.Concat(plan?.Together ?? []).DistinctBy(t => t.Id).ToList();
                if (together.Count > 0)
                {
                    foreach (var t in together) ChangeLogText.Remember(t);
                    // No Stop: each change applies whole; the banner counts them.
                    var steps = new Progress<BatchStep>(s => work.Step(s.Done, s.Total, s.Tweak is { } t ? Runner.Title(t) : null));
                    outcome = await _services.Session.ApplyBatchAsync(together, pc.Facts, new ApplyOptions { WithoutRestorePoint = true },
                        () => RestorePointChoice.Continue, steps);
                }
            }
            catch (Exception ex)
            {
                // Caught here, not by the runner: what was applied before the error still has to be read and shown.
                Log.Error("firstsignin", "the first sign-in stopped with an error", ex);
                error = ex;
            }
            // The apps do not depend on the profile: they are installed also when it was not offered or stopped.
            if (apps.Count > 0) installed = await InstallFirstSignInAppsAsync(apps, work);
        });
        Apps.InstalledElsewhere(installed);
        // The rescan below reads the installed programs again only when it is told.
        if (installed.Count > 0) _state.MarkStale(StaleParts.Programs);
        if (!ran)
        {
            // Another change or an update ran (the runner said so): nothing was applied.
            Log.Warn("firstsignin", "another change was running: nothing applied", new { profileId });
            ShowResult(WithApps(Loc.Instance["Media_FirstSignInBusy"], [], apps), InfoBarSeverity.Warning);
            return;
        }
        var appsMissing = installed.Count < apps.Count;
        // One click away once the PC is online.
        if (appsMissing) Apps.Tick(apps.Where(a => !installed.Contains(a)));
        if (plan is null)
        {
            Log.Warn("firstsignin", error is null ? "the profile is not offered on this PC: nothing applied" : "the scan failed: nothing applied", new { profileId });
            var why = error is not null ? Loc.Instance["Media_FirstSignInScanFailed"]
                : outcome is { } alone ? Loc.Instance.Format("Media_FirstSignInOwnOnly", name, alone.Applied, alone.Failed, alone.Skipped)
                : Loc.Instance.Format("Media_FirstSignInNoProfile", name);
            ShowResult(WithApps(why, installed, apps), error is null ? InfoBarSeverity.Warning : InfoBarSeverity.Error);
            if (installed.Count > 0 || outcome is not null) Runner.NotifyChanged(null);
            return;
        }
        // The plan may have taken the laptop profile of the media's goal (ProfileCatalog.ForNewPc): the window shows and
        // keeps the profile that was applied.
        if (plan.Profile.Id != _state.Usage.Id && ProfileOptions.FirstOrDefault(o => o.Id == plan.Profile.Id) is { } applied)
        {
            Log.Info("firstsignin", "the profile fits this PC better", new { requested = profileId, applied = applied.Id });
            SelectedProfile = applied;
        }
        string text;
        InfoBarSeverity severity;
        if (error is not null)
        {
            text = Loc.Instance.Format("Media_FirstSignInError", ProfileName(plan.Profile), error.Message);
            severity = InfoBarSeverity.Error;
        }
        else
        {
            var done = outcome ?? BatchOutcome.Cancelled;
            Log.Info("firstsignin", "profile applied", new { profileId, done.Applied, done.Failed, done.Skipped, inApp = plan.InApp.Count });
            text = Loc.Instance.Format("Media_FirstSignInDone", ProfileName(plan.Profile), done.Applied, done.Failed, done.Skipped + plan.InApp.Count);
            if (own.Count > 0) text = $"{text} {Loc.Instance.Format("Media_FirstSignInOwn", own.Count)}";
            if (done.BackupsNotUpdated) text = $"{text} {Loc.Instance["Result_BackupsNotUpdated"]}";
            severity = done.Failed > 0 || done.BackupsNotUpdated || appsMissing ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
        }
        text = WithApps(text, installed, apps);
        // Changes shows what was applied; the result stays open (also when the rescan after the change shows it again), and
        // the change event lets every page read the PC again, as after Apply recommended.
        CurrentPage = Page.Changes;
        ShowFinishList();
        _stickyResult = text;
        ShowResult(text, severity);
        Runner.NotifyChanged(null);
    }

    /// <summary>
    /// The user's own changes of the media that this PC can take, by the rules of Import: known, not on already, fitting this PC,
    /// and only what applies together.
    /// </summary>
    internal static IReadOnlyList<TweakDefinition> OwnFirstSignInChanges(TweakCatalog catalog, PcSnapshot pc, IReadOnlyList<string> changes)
    {
        var carried = changes.Select(Optimizer.Core.Media.MediaChoices.ChangeOf).OfType<Optimizer.Core.Setups.SetupChange>().ToList();
        if (carried.Count == 0) return [];
        var file = new Optimizer.Core.Backup.TransferFile(Optimizer.Core.Backup.ChangeTransfer.FileKind, Optimizer.Core.Backup.ChangeTransfer.CurrentFormat, "", "", default,
            [.. carried.Where(c => c.Value is null).Select(c => c.TweakId)], [])
        {
            Values = carried.Where(c => c.Value is not null).ToDictionary(c => c.TweakId, c => c.Value!.Value, StringComparer.Ordinal),
        };
        return Optimizer.Core.Backup.ChangeTransfer.Plan(file, catalog, pc.Facts, pc.Applied).Together;
    }

    /// <summary>
    /// Installs the media's apps with the trusted winget (<see cref="Optimizer.Core.Apps.Winget.FindTrusted()"/>), machine-wide and one after the
    /// other, with the banner naming each. Returns the ids winget installed; the others are logged with winget's code. Needs
    /// the internet: offline every one fails, and the result says where to install them later.
    /// </summary>
    private async Task<IReadOnlyList<string>> InstallFirstSignInAppsAsync(IReadOnlyList<string> apps, WorkProgress.Scope work)
    {
        var done = new List<string>();
        var profilePath = _services.ProfilePath;
        var (winget, wingetForUser) = await Task.Run(() => (Optimizer.Core.Apps.Winget.FindTrusted(), Optimizer.Core.Apps.Winget.FindForUser(profilePath)));
        if (winget is null)
        {
            Log.Warn("firstsignin", "winget was not found: no app installed", new { apps });
            return done;
        }
        // Machine-wide apps first (this elevated copy), then the per-user ones as the account that signed in.
        var offered = Optimizer.Core.Media.MediaChoices.InstallableApps(_catalog.Apps).ToList();
        var ordered = apps.Select(id => offered.FirstOrDefault(a => a.Id == id)).OfType<Optimizer.Core.Apps.AppEntry>()
            .OrderBy(a => a.Scope == Optimizer.Core.Apps.AppScope.User).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var app = ordered[i];
            work.Step(i, ordered.Count, Loc.Instance.Format("Media_FirstSignInInstalling", app.Name));
            if (await InstalledAsync(app.Id, async () => app.Scope == Optimizer.Core.Apps.AppScope.User
                    ? await Optimizer.Core.Apps.Winget.InstallForUserAndWaitAsync(_services.Context.Processes, wingetForUser ?? winget, app, _services.Elevation, TimeSpan.FromMinutes(20), CancellationToken.None)
                    : await Optimizer.Core.Apps.Winget.InstallAsync(_services.Context.Processes, winget, app, null, CancellationToken.None, MachineInstallLimit)))
                done.Add(app.Id);
        }
        Log.Info("firstsignin", "apps installed", new { installed = done, asked = apps });
        return done;
    }

    /// <summary>
    /// How long one machine-wide install of the first sign-in may take. Nobody can stop it there, and an installer waiting
    /// for a window nobody sees kept the window busy for good. Generous: at the limit winget is ended in the middle of its work,
    /// and a large download on a slow line is no hang.
    /// </summary>
    private static readonly TimeSpan MachineInstallLimit = TimeSpan.FromMinutes(60);

    /// <summary>
    /// Whether winget installed the app; a failure is logged with its reason. One that did not start or ran into its time
    /// limit counts as not installed, so the apps after it are still installed.
    /// </summary>
    internal static async Task<bool> InstalledAsync(string id, Func<Task<int?>> install)
    {
        try
        {
            var code = await install();
            if (code is { } c && Optimizer.Core.Apps.Winget.IsSuccess(c)) return true;
            Log.Warn("firstsignin", code is { } failed ? $"{id} not installed: winget 0x{failed:X8}" : $"{id} not installed: winget did not run as the user or did not finish");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException or InvalidOperationException or TimeoutException)
        {
            Log.Warn("firstsignin", $"{id} not installed: {ex.Message}");
        }
        return false;
    }

    /// <summary>The first sign-in's result with what became of the media's apps: those installed, and those that were not.</summary>
    private string WithApps(string text, IReadOnlyList<string> installed, IReadOnlyList<string> apps)
    {
        if (apps.Count == 0) return text;
        string Names(IEnumerable<string> ids) => string.Join(", ", ids.Select(id => _catalog.Apps.Apps.FirstOrDefault(a => a.Id == id)?.Name ?? id));
        if (installed.Count > 0) text = $"{text} {Loc.Instance.Format("Media_FirstSignInAppsDone", Names(installed))}";
        var missing = apps.Where(a => !installed.Contains(a)).ToList();
        if (missing.Count > 0) text = $"{text} {Loc.Instance.Format("Media_FirstSignInAppsMissing", Names(missing))}";
        return text;
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task UndoRecordAsync(string tweakId)
    {
        if (ResolveTweak(tweakId) is { } t) await Runner.UndoAsync(t, sayLeft: true);
        else ShowResult(Loc.Instance.Format("Result_Error", tweakId), Wpf.Ui.Controls.InfoBarSeverity.Error);
    }

    /// <summary>The values a change wrote and the originals it keeps, to read without pressing Undo.</summary>
    [RelayCommand]
    private void ShowRecordValues(ChangeRecordItem record) => Runner.ShowValues(record.TweakId, record.Title);

    /// <summary>Catalog entry, the definition stored with the backup, or the runtime fix of this scan.</summary>
    public TweakDefinition? ResolveTweak(string id) => _services.Catalog.Get(id) ?? Described(id, _services.Engine.Resolve(id));

    /// <summary>
    /// The change as it was made. The fix a scan proposes can have its id with other values (it joins an earlier change), so it
    /// stands in only for a backup without a definition of its own.
    /// </summary>
    private TweakDefinition? Described(string id, TweakDefinition? stored) =>
        stored is { Actions.Count: > 0 } ? stored : _state.Findings.Select(f => f.Fix).FirstOrDefault(f => f?.Id == id) ?? stored;

    /// <summary>The runner refreshes the pages after it (also when some changes could not be undone).</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task UndoAllAsync() => Runner.UndoAllAsync();

    /// <summary>Opens Windows' System Restore wizard (rstrui.exe from System32) to go back to a restore point.</summary>
    [RelayCommand]
    private void OpenSystemRestore()
    {
        try
        {
            Optimizer.Core.Platform.ProcessLauncher.StartDetached(Optimizer.Core.Platform.ProcessLauncher.Info("rstrui.exe", hidden: false));
        }
        catch (Exception ex)
        {
            Log.Error("ui", "starting System Restore failed", ex);
            ShowResult(Loc.Instance.Format("Result_Error", ex.Message), Wpf.Ui.Controls.InfoBarSeverity.Error);
        }
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task EnableRestorePointsAsync()
    {
        // The same gate as every change: one at a time, errors logged and shown.
        await Runner.RunExclusiveAsync("enable System Restore", () => Task.Run(() => _services.RestorePoints.Enable()));
        MarkStale(StaleParts.Current);
        await RefreshChangesStateAsync();
    }

    /// <summary>
    /// Catalog tweaks need a rescan (their rows, states and the findings they change); the run-time changes of other pages
    /// (a startup entry, a service, a feature, a priority) refresh only their page and mark the scan's results as out of
    /// date, which the Overview reads again when it is shown. Null: several changes at once (Undo all).
    /// </summary>
    private async Task OnChangedAsync(TweakDefinition? t)
    {
        try
        {
            if (RefreshesPageOnly(t, _services.Catalog.Get, [.. _state.Drift, .. _state.Left]))
            {
                MarkStale(StaleParts.Current);
                await RefreshChangesStateAsync();
                return;
            }
            await AfterChangeAsync();
        }
        catch (Exception ex)
        {
            Log.Error("ui", "refresh after a change failed", ex);
        }
    }

    /// <summary>
    /// A run-time change of another page, built by that page (startup entry, service, feature, priority, time or button of the power plan): its page refreshes
    /// itself. Decided by origin, not by category alone: a catalog tweak of the same category (the services preset on the
    /// Tweaks page) needs the rescan, or its row keeps the old state and its switch then does nothing. So does a change that
    /// was reset (<paramref name="drift"/>): only a scan reads that list again, and the banner and the Changes page kept
    /// calling it reset after it was applied again or undone.
    /// </summary>
    internal static bool RefreshesPageOnly(TweakDefinition? t, Func<string, TweakDefinition?> catalogGet, IReadOnlyList<DriftItem> drift) =>
        t is { Category: "Startup" or "Services" or "Features" or "Priorities" or Optimizer.Core.Tools.PowerChoices.Category or Optimizer.Core.Power.PowerSettings.Category } && catalogGet(t.Id) is null && drift.All(d => d.Tweak.Id != t.Id);

    /// <summary>After a change: the quick rescan (only what a change can affect), then the change's result again. Also timed by --perf.</summary>
    internal Task AfterChangeAsync() => RescanAsync(afterChange: true);

    public void MarkStale(StaleParts parts)
    {
        _state.MarkStale(parts);
        RefreshStaleResults();
    }

    /// <summary>
    /// The quick rescan when something the open page shows changed since the last scan. Not beside a change or an update:
    /// this is called again when that ends.
    /// </summary>
    private void RefreshStaleResults()
    {
        if ((_state.Stale & Views.PageRegistry.Of(CurrentPage).RereadsAfter) != StaleParts.None && Profile is not null && CanScan())
            RescanAsync(afterChange: false).Forget("rescan of what changed");
    }

    /// <summary>How long the window must have been in the background before coming back to it reads the PC again.</summary>
    internal static readonly TimeSpan AwayBeforeRescan = TimeSpan.FromSeconds(10);

    private DateTime? _leftAt;

    /// <summary>Another window came to the front.</summary>
    public void WindowLeft()
    {
        _leftAt = _system.Now();
        _settings.SaveUnsaved(wait: false);
    }

    /// <summary>The window is closed: what a save could not write until now is written, also when that takes a moment.</summary>
    public void WindowClosed()
    {
        // Its recording is a session of Windows, which would go on without the window that shows the result.
        Delays.Stop();
        _settings.SaveUnsaved(wait: true);
    }

    /// <summary>
    /// The window is in front again. Many problems are solved in Windows Settings or the driver's own program: with one
    /// listed, the quick rescan looks whether it is still there. Without one only the settings are read again, which other
    /// programs change too. Not after a moment (a glance at another window), and not while something else runs.
    /// </summary>
    public void WindowReturned()
    {
        var away = _leftAt is { } left ? _system.Now() - left : TimeSpan.Zero;
        _leftAt = null;
        if (away > TimeSpan.Zero)
            foreach (var page in Pages) page.WindowReturned();
        if (away <= AwayBeforeRescan || SetupShown || IsScanning || !CanScan()) return;
        if (Numbers.Problems.Count == 0)
        {
            _state.RefreshTweaksAsync().Forget("settings read again after coming back");
            return;
        }
        // The driver's own program and an uninstall are what the user may come back from: nothing of theirs from memory.
        _state.MarkStale(StaleParts.Outside | StaleParts.Programs);
        RescanAsync(afterChange: false).Forget("rescan after coming back");
    }

    /// <summary>
    /// The quick rescan, then what came of it: the problems that are gone by name, behind the result the bar still shows,
    /// and for screen readers that text and the new verdict in one message. When nothing changed nothing more is said:
    /// a second message cut off the first, where what still has to be done stands at the end. The verdict alone (one
    /// recommended change less) is said only where it stands: turning on ten tweaks would say it ten times.
    /// </summary>
    /// <param name="afterChange">The bar shows a change's result: it stays as long again and offers the way to Changes.</param>
    private async Task RescanAsync(bool afterChange)
    {
        var (result, severity, verdict) = (ResultOpen ? ResultText : null, ResultSeverity, Verdict);
        await _state.ScanAsync(reuseSlowParts: true);
        // Without the new results the card still says what was applied.
        if (ScanFailed && _before is not null) BuildResultCard();
        if (afterChange) ShowCard();
        if (ScanFailed) return;
        // A full scan asked for meanwhile has said its own end.
        var solved = _state is { IsRefresh: true, Solved: { Count: > 0 } gone }
            ? Loc.Instance.Format("Scan_Solved", string.Join("; ", gone.Select(f => new FindingItemViewModel(f, Loc.Instance.Language).Title).Distinct())) : null;
        // A newer message stays in the bar as it is, and a bar closed before or during the rescan is not opened again for the
        // old one. What the rescan found is said behind either.
        var newer = ResultOpen && ResultText != result;
        var open = ResultOpen ? ResultText : null;
        var shown = solved is null ? open ?? "" : open is null ? solved : $"{ReportedResults.Sentence(open)} {solved}";
        var changed = _state.IsRefresh && (solved is not null || Verdict != verdict && CurrentPage == Page.Overview);
        if (!Runner.SheetRead.IsCompleted)
        {
            if (changed) SayAfterReadingAsync(solved).Forget("what came of the change");
            return;
        }
        // The offer of a new version keeps its button: a text shown now would take it away.
        // The result card above the lists names what is solved.
        if (shown.Length > 0 && !newer && !ResultShowsUpdate && (afterChange || solved is not null) && !(CardShows && !ResultOpen))
        {
            var showsChanges = ResultOpen && (afterChange || ResultShowsChanges);
            var style = ResultOpen ? severity : InfoBarSeverity.Success;
            // The first sign-in's result stays until it is closed, also with more behind it.
            if (result is not null && result == _stickyResult) _stickyResult = shown;
            if (changed) ShowQuietly(shown, style);
            else ShowResult(shown, style);
            ResultShowsChanges = showsChanges;
        }
        if (changed) _system.Say(shown.Length > 0 ? Loc.Instance.Format("Scan_Now", ReportedResults.Sentence(shown), Verdict) : Verdict);
    }

    /// <summary>The same once the sheet with the change's result is closed: behind it the bar would close unread, and its words would cut into the sheet's.</summary>
    private async Task SayAfterReadingAsync(string? solved)
    {
        await Runner.SheetRead;
        if (solved is not null && !ResultOpen && !CardShows) ShowQuietly(solved, InfoBarSeverity.Success);
        _system.Say(solved is null ? Verdict : Loc.Instance.Format("Scan_Now", solved, Verdict));
    }

    // The Changes page reads every backup file and asks WMI whether System Restore is on: done in the background after a
    // scan or a change, not on every rebuild (filter, language, theme, profile).
    private IReadOnlyList<Optimizer.Core.Backup.TweakBackup> _backups = [];
    private bool? _restoreEnabled;
    private IReadOnlyList<Optimizer.Core.Backup.UnreadableBackup> _unreadableBackups = [];

    // The search for a cause that runs, and the last run when a crash or a power cut stopped it (asked for once, before the
    // window makes a change of its own).
    private SearchState? _search;
    internal InterruptedRun? Interrupted { get; set; }

    /// <summary>
    /// The changes somebody turned back. Not the one a cut-off run stopped in: that one is gone because of Tunero, and the
    /// notice about the run names it.
    /// </summary>
    private List<DriftItem> TurnedBack => _state.Drift.Where(d => d.Tweak.Id != Interrupted?.HalfDone?.TweakId).ToList();
    private bool _askedForInterrupted;

    // The definitions of the backups, resolved with them in the background (a definition stored with a backup would
    // otherwise be read from its file again on the UI thread at every rebuild).
    private IReadOnlyDictionary<string, TweakDefinition?> _backupTweaks = new Dictionary<string, TweakDefinition?>();

    // States of changes the tweak lists do not cover (startup entries, services, tasks, the restore point frequency),
    // so their Changes rows show On or Off like the others.
    private IReadOnlyDictionary<string, TweakState> _otherChangeStates = new Dictionary<string, TweakState>();

    internal async Task RefreshChangesStateAsync()
    {
        var store = _services.Store;
        var engine = _services.Engine;
        var facts = _state.Facts;
        var known = _state.TweakStates.Concat(_state.DeviceStates).Select(s => s.Tweak.Id).ToHashSet(StringComparer.Ordinal);
        // A developer run only looks: the note of a cut-off run stays for the window that can act on it.
        var askForRun = !_askedForInterrupted && _recordsScans;
        _askedForInterrupted = true;
        InterruptedRun? cutOff = null;
        (_backups, _restoreEnabled, _otherChangeStates, _backupTweaks) = await Task.Run(() =>
        {
            if (askForRun) cutOff = _services.Session.InterruptedRun();
            _search = CulpritSearch.Load(store);
            var read = store.ReadAll();
            _unreadableBackups = read.Unreadable;
            var backups = read.Own;
            var tweaks = backups.ToDictionary(b => b.TweakId, b => engine.Resolve(b), StringComparer.Ordinal);
            return (backups, SafeRestoreEnabled(), OtherChangeStates(tweaks, engine, backups, known, facts), (IReadOnlyDictionary<string, TweakDefinition?>)tweaks);
        });
        if (askForRun) Interrupted = cutOff;
        RefreshReapply();
        BuildChanges();
        BuildBanners();
        BuildTiles();
        BuildSince();
        Changes.History.Reread();
    }

    private static IReadOnlyDictionary<string, TweakState> OtherChangeStates(IReadOnlyDictionary<string, TweakDefinition?> tweaks,
        TweakEngine engine, IReadOnlyList<Optimizer.Core.Backup.TweakBackup> backups, HashSet<string> known, Facts facts)
    {
        var states = new Dictionary<string, TweakState>(StringComparer.Ordinal);
        foreach (var b in backups.Where(b => !known.Contains(b.TweakId)))
        {
            // A retired tweak has no actions: its state cannot be read, only undone. The Default profile is loaded only
            // for a change (TweakEngine.WritesDefaultProfile).
            if (tweaks.GetValueOrDefault(b.TweakId) is not { Actions.Count: > 0 } t || TweakEngine.WritesDefaultProfile(t)) continue;
            try
            {
                states[b.TweakId] = engine.DetectState(t, facts);
            }
            catch (Exception ex)
            {
                Log.Warn("changes", $"state of {b.TweakId} unreadable: {ex.Message}");
            }
        }
        return states;
    }

    public HashSet<string> AppliedIds() =>
        _state.TweakStates.Concat(_state.DeviceStates).Where(s => s.State is TweakState.Applied or TweakState.PendingRestart).Select(s => s.Tweak.Id).ToHashSet();
}
