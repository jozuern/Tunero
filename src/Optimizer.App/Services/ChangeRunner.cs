using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;
using Badge = Optimizer.App.ViewModels.Badge;

namespace Optimizer.App.Services;

/// <summary>A result line and how it is shown (success, caution, error).</summary>
public sealed record ResultMessage(string Text, InfoBarSeverity Severity);

/// <summary>The changes a decision to leave them as they are, or no longer to, was recorded for.</summary>
/// <param name="NotSaved">Their backup could not be written: they stay as they were before.</param>
public sealed record LeftChanges(IReadOnlyList<string> Saved, IReadOnlyList<string> NotSaved);

/// <summary>
/// What the user decided about changes no longer in place: the ones left as they are, the ticked changes that still ask on their
/// own, and whether a batch was applied.
/// </summary>
public sealed record ResetDecision(LeftChanges Left, IReadOnlyList<TweakDefinition> OneByOne, bool Applied);

/// <summary>What came of a confirmed apply, change by change.</summary>
public sealed record AppliedChanges(IReadOnlyList<BatchItemResult> Results)
{
    /// <summary>Several changes behind one confirmation.</summary>
    public bool IsBatch { get; init; }

    /// <summary>How many the user's Stop left out.</summary>
    public int NotStarted { get; init; }

    /// <summary>A change was made whose backup could not be completed.</summary>
    public bool BackupsNotUpdated { get; init; }

    public IReadOnlyList<TweakDefinition> Written => Results.Where(r => r.Result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective).Select(r => r.Tweak).ToList();
}

/// <summary>
/// One path for every change in the app (tweaks, fixes, startup entries, services, features, device tweaks): exact
/// changes in the confirmation dialog, the restore point decision, apply with backup, undo. Pages only build the
/// TweakDefinition; this class does the rest and reports a result line.
/// <para>
/// One change at a time (<see cref="ChangeGate"/>): the gate is taken before the preview, so a second click cannot
/// stack a second confirmation built from the same, soon stale state. Detection, preview, apply and undo run off the UI
/// thread (DISM, bcdedit, powercfg and PowerShell can take minutes); the dialogs stay on it. Every failure is caught,
/// logged and reported with a text that says what is left.
/// </para>
/// </summary>
/// <param name="session">The change session whose lock the runner holds; null: the app's (<see cref="AppServices.Session"/>). Tests pass one with a fake lock.</param>
public sealed class ChangeRunner(AppServices services, IDialogs dialogs, Func<Facts> facts, Func<bool> expertMode,
    ChangeSession? session = null)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    private ChangeSession Session => session ?? services.Session;

    /// <summary>
    /// Whether System Protection is on, for the question after no restore point came of it, in the words that fit: the
    /// engine asks both when System Protection is off and when it is on but Windows refused to create one (a WMI or VSS
    /// error, the 24 hour limit), and "System Protection is off" with "Turn on" was wrong in the second case. Unknown or
    /// unreadable counts as off, as before.
    /// </summary>
    internal static bool ProtectionOn(Optimizer.Core.Backup.IRestorePoints points)
    {
        try
        {
            return points.IsEnabled() == true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// <see cref="ProtectionOn"/>, read on the engine's thread as it starts on the restore point
    /// (<see cref="ApplyOptions.RestorePointStarting"/>) and not when the question opens: that WMI query on the window's
    /// thread held the window before the question, for seconds when WMI or VSS is why no restore point came of it.
    /// </summary>
    internal sealed class Protection(Optimizer.Core.Backup.IRestorePoints points)
    {
        private volatile bool _on;

        public void Read() => _on = ProtectionOn(points);

        /// <summary>The question in the words that fit what <see cref="Read"/> found.</summary>
        public RestorePointChoice Ask(IDialogs dialogs) => dialogs.AskRestorePoint(_on);
    }

    /// <summary>The scan that runs now, or a completed task: a change waits for it (see <see cref="InTurnAsync"/>).</summary>
    public Func<Task> ScanInProgress { get; init; } = () => Task.CompletedTask;

    public event EventHandler<ResultMessage>? Status;

    /// <summary>The banner over every page while a change runs (after its confirmation).</summary>
    public WorkProgress Work { get; } = new();

    /// <summary>What a confirmed apply came to, one change or several: raised before its <see cref="Status"/> line and before <see cref="Changed"/>.</summary>
    public event EventHandler<AppliedChanges>? Applied;

    /// <summary>Raised after any change was written or undone (also when it failed half-way), so pages refresh their state.</summary>
    public event EventHandler<TweakDefinition?>? Changed;

    /// <summary>
    /// Raises <see cref="Changed"/> for changes made inside <see cref="RunExclusiveAsync(string, string, Func{WorkProgress.Scope, Task}, CancellationTokenSource?)"/>
    /// through the change session (the first sign-in); null: several at once, everything is read again.
    /// </summary>
    public void NotifyChanged(TweakDefinition? t) => Changed?.Invoke(this, t);

    public string Title(TweakDefinition t) => TitleOf(t, Loc.Instance.Language);

    // HKU\<SID of this process>: the hive that this process sees as HKCU.
    private static readonly string? OwnHive = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value is { } sid ? $@"HKU\{sid}" : null;

    /// <summary>
    /// A registry path of the signed-in user as people know it ("HKCU\Software\...") instead of "HKU\S-1-5-21-...\Software\...".
    /// Only when this app runs as that user: with a separate administrator account the SID stays, since HKCU would be
    /// that account's hive. Other targets ("Service Spooler (start type)") in the UI language, line by line; a target only
    /// known as English text (a backup or log of 1.0.0 or older) is translated by its pattern.
    /// </summary>
    public static string ShortTarget(string target) =>
        string.Join("\n", target.Split('\n').Select(line => Labels.Current.Target(Loc.Instance.Language, ShortHive(line))));

    /// <summary>A change line's target in the UI language. A title line in front of the target (Apply recommended) stays.</summary>
    public static string ShortTarget(ChangeLine line) => line.Label is { } label ? ShortTarget(line.Target, label) : ShortTarget(line.Target);

    /// <summary>The last line of <paramref name="target"/> rendered from its label; the lines before it stay as they are.</summary>
    public static string ShortTarget(string target, TargetText label)
    {
        var rendered = Labels.Current.Render(Loc.Instance.Language, label with { Args = label.Args.Select(ShortHive).ToList() });
        var cut = target.LastIndexOf('\n');
        return cut < 0 ? rendered : target[..(cut + 1)] + rendered;
    }

    private static string ShortHive(string target) =>
        OwnHive is { } own && target.StartsWith(own, StringComparison.OrdinalIgnoreCase) && (target.Length == own.Length || target[own.Length] == '\\')
            ? "HKCU" + target[own.Length..]
            : target;

    public static IReadOnlyList<ChangeLine> ShortTargets(IReadOnlyList<ChangeLine> lines) => lines.Select(c => c with { Target = ShortTarget(c), Label = null }).ToList();

    /// <summary>The explanation page's title, with the subject for tweaks that share a page (DNS presets, services).</summary>
    public static string TitleOf(TweakDefinition t, string lang) => TitleOf(t.Id, t.DocId, t.Subject, lang);

    /// <summary>The same for a record of the history, whose tweak this version may not know any more.</summary>
    public static string TitleOf(Optimizer.Core.History.TweakRecord r, string lang) => StoredTitle(r.Tweak, r.Page, r.Subject, lang);

    /// <summary>The same for a change known only by what a file stored of it (the history, a search, a run that was cut off).</summary>
    public static string StoredTitle(string id, string? page, string? subject, string lang) =>
        TweakCatalog.Current.Get(id) is { } t ? TitleOf(t, lang) : TitleOf(id, page ?? id, subject, lang);

    private static string TitleOf(string id, string page, string? subject, string lang)
    {
        var title = DocStore.GetOrEnglish(page, lang)?.Title ?? id;
        if (subject is { Length: > 0 } s) title = $"{title}: {SubjectText(s, lang)}";
        // "Set back to Windows default" shares the tweak's page: its change says which of the two it is.
        return WindowsDefaults.IsDefaultId(id) ? Loc.Instance.Format("Default_ChangeTitle", title) : title;
    }

    /// <summary>The subject of a tweak: a name as it is, or for the settings of the power plan their label in the language.</summary>
    public static string SubjectText(string subject, string lang) => Labels.Current.Subject(lang, subject);

    /// <summary>
    /// A block reason as text. A conflict names the other change by id; the user sees its title instead (a fix built for
    /// this PC is not in the catalog: the block carries its definition).
    /// </summary>
    public static string BlockText(Block b, string lang)
    {
        var detail = b.Detail ?? "";
        if (b.ReasonKey is "block.conflict" && (b.Other ?? TweakCatalog.Current.Get(detail)) is { } other) detail = TitleOf(other, lang);
        return Labels.Current.Get(lang, b.ReasonKey) + detail;
    }

    public string Summary(TweakDefinition t)
    {
        // The tweak's own summary says what turning it on does: setting it back does the opposite.
        if (WindowsDefaults.IsDefaultId(t.Id)) return Loc.Instance["Default_ChangeSummary"];
        var lang = Loc.Instance.Language;
        var page = DocStore.GetOrEnglish(t.DocId, lang);
        return page?.Section(DocHeadings.Summary(page.Language))?.Body ?? "";
    }

    /// <summary>The end of the line of changes asked for while a scan ran.</summary>
    private Task _line = Task.CompletedTask;

    /// <summary>Set inside <see cref="InTurnAsync"/>: the changes it makes have their turn already.</summary>
    private readonly AsyncLocal<bool> _inTurn = new();

    /// <summary>
    /// Runs <paramref name="change"/> at once, or when a scan runs (the quick one after a change), after it and after the
    /// changes asked for before this one: every click counts, one after the other, and none decides by a state that is
    /// being read again. Whoever decides by what the window shows (a switch that applies or undoes, the ticked
    /// recommendations) does so inside <paramref name="change"/>, where the rows are the new ones.
    /// </summary>
    public async Task<T> InTurnAsync<T>(Func<Task<T>> change)
    {
        if (_inTurn.Value || _line.IsCompleted && !ScanDelaysChanges) return await change();
        var before = _line;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _line = done.Task;
        try
        {
            await before;
            await ScanEndedAsync();
            _inTurn.Value = true;
            return await change();
        }
        finally
        {
            done.SetResult();
        }
    }

    /// <inheritdoc cref="InTurnAsync{T}(Func{Task{T}})"/>
    public Task InTurnAsync(Func<Task> change) => InTurnAsync(async () =>
    {
        await change();
        return true;
    });

    private static bool ScanDelaysChanges => ChangeGate.Instance is { Busy: false, Updating: false } and ({ Scanning: true } or { Refreshing: true });

    /// <summary>Waits until no scan runs; WhenAny, because a scan's own error is not the change's.</summary>
    private async Task ScanEndedAsync()
    {
        while (ScanDelaysChanges && ScanInProgress() is { IsCompleted: false } scan) await Task.WhenAny(scan);
    }

    /// <summary>
    /// Runs <paramref name="work"/> as the only change. Returns <paramref name="whenNotRun"/> when another change or an
    /// update is running, and after an unexpected error.
    /// </summary>
    private Task<T> ExclusiveAsync<T>(string what, Func<Task<T>> work, T whenNotRun) => InTurnAsync(() => RunAloneAsync(what, work, whenNotRun));

    private async Task<T> RunAloneAsync<T>(string what, Func<Task<T>> work, T whenNotRun)
    {
        // Every change starts a rescan; the next change of the same turn (the next item of an import, a DNS choice after
        // its undo) waits for it instead of being refused as busy.
        await ScanEndedAsync();
        if (!ChangeGate.Instance.CanChange || !_gate.Wait(0))
        {
            Report(Loc.Instance["Change_Busy"], InfoBarSeverity.Warning);
            return whenNotRun;
        }
        try
        {
            // Another Tunero (a second window, a command line run, another account) may be changing this PC right now:
            // the session takes the cross-process lock for the confirmation and the change together.
            var result = whenNotRun;
            if (await Session.ExclusiveAsync(async () =>
                {
                    Busy(true);
                    result = await work();
                }))
                return result;
            Report(Loc.Instance["Change_OtherInstance"], InfoBarSeverity.Warning);
            return whenNotRun;
        }
        catch (ChangeBusyException)
        {
            Report(Loc.Instance["Change_OtherInstance"], InfoBarSeverity.Warning);
            return whenNotRun;
        }
        catch (Exception ex)
        {
            Log.Error("ui", $"{what} failed", ex);
            Report(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
            return whenNotRun;
        }
        finally
        {
            Busy(false);
            _gate.Release();
        }
    }

    /// <summary>
    /// A page operation that changes the system outside the tweak engine (remove an app, clean up, uninstall, a quick
    /// fix): runs as the only change, like an apply, and an unexpected error is logged and shown. False when it did not
    /// run or failed.
    /// </summary>
    public Task<bool> RunExclusiveAsync(string what, Func<Task> work) => RunExclusiveAsync(what, Loc.Instance["Busy"], _ => work());

    /// <summary>
    /// The same with the banner titled <paramref name="title"/>; <paramref name="work"/> reports its steps to the scope.
    /// <paramref name="stop"/> adds Stop to the banner (only for work that can end between two safe points);
    /// <paramref name="slow"/> has the banner say that it can take several minutes.
    /// </summary>
    public Task<bool> RunExclusiveAsync(string what, string title, Func<WorkProgress.Scope, Task> work, CancellationTokenSource? stop = null, bool slow = false,
        string? duration = null) =>
        ExclusiveAsync(what, async () =>
        {
            using var scope = Work.Begin(title, stop, slow, duration);
            await work(scope);
            return true;
        }, false);

    /// <summary>The restore point can take a minute: the banner says so (the engine calls this on its own thread).</summary>
    private static Action RestorePointNote(WorkProgress.Scope scope)
    {
        IProgress<string> onUi = new Progress<string>(scope.Indeterminate);
        return () => onUi.Report(Loc.Instance["Work_RestorePoint"]);
    }

    /// <summary>
    /// The changes since the window opened that take effect at the next sign-in, and whether they turned something on.
    /// Signing out ends Tunero, so what is still in here waits; a change and its undo cancel each other out.
    /// </summary>
    private readonly Dictionary<string, bool> _waitForSignIn = new(StringComparer.Ordinal);

    public int WaitForSignIn => _waitForSignIn.Count;

    private void NoteSignOut(string id, bool on)
    {
        if (_waitForSignIn.TryGetValue(id, out var before) && before != on) _waitForSignIn.Remove(id);
        else _waitForSignIn[id] = on;
    }

    private void NoteSignOut(IEnumerable<(TweakDefinition Tweak, RevertResult Result)> undone)
    {
        foreach (var (t, result) in undone)
            if (result.SignOut) NoteSignOut(t.Id, on: false);
    }

    /// <summary>
    /// While a search for a cause has changes turned off, nothing new is applied: said before the confirmation, not after it.
    /// </summary>
    private async Task<bool> RefusedBySearchAsync()
    {
        if (!await Task.Run(() => services.Engine.SearchRuns)) return false;
        Report(Labels.Current.Get(Loc.Instance.Language, TweakEngine.SearchBlock), InfoBarSeverity.Warning);
        return true;
    }

    /// <summary>Confirms and applies one tweak. Returns true when something was written.</summary>
    public Task<bool> ApplyAsync(TweakDefinition t) => ExclusiveAsync($"apply {t.Id}", async () =>
    {
        if (await RefusedBySearchAsync()) return false;
        ChangeLogText.Remember(t);
        var currentFacts = facts();
        var status = await Task.Run(() => services.Engine.Detect(t, currentFacts));
        var request = ConfirmRequestFor(t, status, expertMode(), Title(t), Summary(t), await Task.Run(() => services.Engine.Preview(t))) with { Note = RestorePointNote() };
        // A service turned off takes the ones that need it along: named where it is decided, from what runs right now.
        if (t is { DocId: "service.change", Actions: [ServiceAction service] })
            request = request with { Warnings = [.. request.Warnings, .. await Task.Run(() => Optimizer.Core.Services.ServiceManager.Warnings(service, services.Context.Services, Loc.Instance.Language))] };
        var confirm = dialogs.ConfirmApply(request);
        if (confirm is null) return false;

        using var work = Work.Begin(Loc.Instance["Work_ApplyOne"], duration: Durations.For(t));
        work.Indeterminate(request.Title);
        var protection = new Protection(services.RestorePoints);
        var note = RestorePointNote(work);
        var options = new ApplyOptions
        {
            ExpertMode = expertMode(),
            AcknowledgeAntiCheat = confirm.AcknowledgedAntiCheat,
            RestorePointStarting = () =>
            {
                note();
                protection.Read();
            },
        };
        if (await Session.ApplyAsync(t, currentFacts, options, () => protection.Ask(dialogs)) is not { } result) return false;
        Applied?.Invoke(this, new AppliedChanges([new BatchItemResult(t, result)]) { BackupsNotUpdated = result.BackupNotUpdated });
        Report(ResultText(t, request.Title, result), SeverityOf(result));
        var written = result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective;
        if (written && t is { SignOut: true, Restart: false }) NoteSignOut(t.Id, on: true);
        // A failed apply can leave a backup behind (a rollback that did not work): the pages show it as a change.
        if (written || result.Outcome == ApplyOutcome.Failed) Changed?.Invoke(this, t);
        return written;
    }, false);

    /// <summary>
    /// Before the session's first change the engine creates a restore point and, for it, lifts Windows' limit of one a
    /// day, a backed-up change of its own: said where the change is confirmed, not found afterwards on the Changes page.
    /// </summary>
    private string? RestorePointNote() => !services.Engine.RestorePointPending ? null
        : services.Engine.LiftsRestorePointLimit ? $"{Loc.Instance["Confirm_RestorePointFirst"]} {Loc.Instance["Confirm_RestorePointLimit"]}"
        : Loc.Instance["Confirm_RestorePointFirst"];

    /// <summary>
    /// The result of a batch: what was applied, and only when there are any, what was not needed or possible and what
    /// failed, by name. "12 applied, 0 failed, 0 skipped" named nothing and left "skipped" unexplained.
    /// </summary>
    internal string BatchText(BatchOutcome outcome)
    {
        var parts = new List<string> { Loc.Instance.Format("Result_BatchApplied", outcome.Applied) };
        if (outcome.Skipped > 0) parts.Add(Loc.Instance.Format("Result_BatchNotNeeded", outcome.Skipped));
        if (outcome.Failed > 0)
            parts.Add(Loc.Instance.Format("Result_BatchFailedNames", string.Join(", ",
                outcome.Results.Where(r => r.Result.Outcome == ApplyOutcome.Failed).Select(r => Title(r.Tweak)))));
        return string.Join(" ", parts);
    }

    /// <summary>The confirmation dialog of one tweak (also used by the --confirm-shot developer switch).</summary>
    public static ConfirmRequest ConfirmRequestFor(TweakDefinition t, TweakStatus status, bool expert, string title, string summary, IReadOnlyList<ChangeLine> preview)
    {
        var lang = Loc.Instance.Language;
        var labels = Labels.Current;
        // The row's own tags, risks in the caution color ("Moderate risk", not a gray "Moderate"), and what the row leaves out
        // because it is the usual case: here, where it is decided, safe and reversible are said too.
        var badges = TweakItemViewModel.BadgesFor(t, labels, lang);
        if (t.Reversibility == Reversibility.Reversible) badges.Insert(t.EffectiveRisk == Risk.Safe ? 0 : 1, new(labels.Get(lang, "reversibility.Reversible"), false));
        if (t.EffectiveRisk == Risk.Safe) badges.Insert(0, new(labels.Get(lang, "risk.Safe"), false));
        var warnings = new List<string>();
        if (t.Preview) warnings.Add(labels.Get(lang, t.PreviewKey));
        if (t.IsBootCritical) warnings.Add(labels.Get(lang, "undo.bootCritical"));
        // A power plan setting with a consequence people do not expect: said on its page, and here again for every other way to it.
        warnings.AddRange(Optimizer.Core.Power.PowerSettings.CautionsOf(t).Select(c => labels.Get(lang, c.TextKey)));
        if (status.IgnoredByEdge) warnings.Add(Loc.Instance["Confirm_EdgeIgnores"]);
        // The footer promises undo for every change: a change that deletes data says here what undo cannot bring back.
        if (t.Reversibility == Reversibility.Permanent) warnings.Add(labels.Get(lang, "undo.permanent"));
        // What stops the change goes first and keeps Apply off; notes about the change stay warnings below it.
        var blocks = status.Blocks.Where(b => b.ReasonKey is not ("block.antiCheat" or "block.antiCheatUnread" or "block.expertMode")).Select(b => BlockText(b, lang)).ToList();
        if (t.EffectiveRisk == Risk.Expert && !expert) blocks.Add(labels.Get(lang, "block.expertMode"));
        var antiCheat = status.Blocks.FirstOrDefault(b => b.ReasonKey is "block.antiCheat" or "block.antiCheatUnread") is { } ac ? labels.Get(lang, ac.ReasonKey) + ac.Detail : null;
        return new ConfirmRequest(title, summary, preview, badges, warnings, antiCheat, false) { Blocks = blocks, Duration = Durations.For(t), Notice = ChangeRecordItem.NoticeOf(t.CanAffect) };
    }

    /// <summary>
    /// Shows what a change wrote and the original values Undo writes back, read from its backup, in the confirmation's
    /// table with only a Close button: the Changes page said "Values: 9" and the values were seen only after pressing Undo.
    /// </summary>
    public void ShowValues(string tweakId, string title)
    {
        TweakBackup? backup;
        try
        {
            backup = services.Store.Get(tweakId);
        }
        catch (BackupUnreadableException ex)
        {
            Report(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
            return;
        }
        if (backup is null)
        {
            Report(Loc.Instance["Tweak_NoBackup"], InfoBarSeverity.Warning);
            return;
        }
        var lines = backup.Entries.Select(e => new ChangeLine(e.Description, e.Applied?.Display ?? "?", e.Original.Display, e.Label)).ToList();
        dialogs.ConfirmApply(new ConfirmRequest(title, Loc.Instance["Changes_ValuesSummary"], lines, [], [], null, true)
        {
            ViewOnly = true,
            Footer = Loc.Instance.Format("Changes_ValuesFooter", DateText.DateAndClock(backup.LastApplied.LocalDateTime)),
        });
    }

    /// <summary>When an undo takes effect, as the tags of its confirmation.</summary>
    private static List<Badge> UndoBadges(IEnumerable<TweakDefinition> tweaks)
    {
        var all = tweaks.ToList();
        var badges = new List<Badge>();
        if (all.Exists(t => t.Restart)) badges.Add(new(Labels.Current.Get(Loc.Instance.Language, "badge.restart"), false));
        if (all.Exists(t => t is { SignOut: true, Restart: false })) badges.Add(new(Labels.Current.Get(Loc.Instance.Language, "badge.signOut"), false));
        return badges;
    }

    /// <summary><paramref name="text"/> with what is left to do until it takes effect.</summary>
    internal static string ToFinish(string text, bool restart, bool signOut) =>
        restart || signOut ? $"{text.TrimEnd('.')}. {Loc.Instance[restart ? "Result_FinishRestart" : "Result_FinishSignOut"]}" : text;

    /// <summary>The result line of one undone change.</summary>
    internal static string UndoneText(string title, RevertResult result)
    {
        var skipped = result.AlreadyRevertedByWindows.Count;
        var text = !result.Success ? Loc.Instance.Format("Result_UndoIncomplete", title, string.Join("; ", result.Errors.Select(e => e.In(Loc.Instance.Language))).TrimEnd('.'))
            : skipped > 0 ? Loc.Instance.Format(skipped == 1 ? "Result_UndoneSkippedOne" : "Result_UndoneSkipped", title, skipped)
            : Loc.Instance.Format("Result_Undone", title);
        return ToFinish(text, result.Restart, result.SignOut);
    }

    /// <summary>Confirms and undoes one tweak from its backup.</summary>
    /// <param name="sayLeft">The result says how many changes are still active (the Changes page, where the row goes away).</param>
    public Task<bool> UndoAsync(TweakDefinition t, bool sayLeft = false) => ExclusiveAsync($"undo {t.Id}", async () =>
    {
        ChangeLogText.Remember(t);
        var lang = Loc.Instance.Language;
        TweakBackup? backup;
        try
        {
            backup = services.Store.Get(t.Id);
        }
        catch (BackupUnreadableException ex)
        {
            Report(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
            return false;
        }
        if (backup is null)
        {
            Report(services.Store.IsDamaged(t.Id)
                ? Labels.Current.Get(lang, "block.backupDamaged") + services.Store.DamagedFile(t.Id)
                : Loc.Instance["Tweak_NoBackup"], InfoBarSeverity.Warning);
            return false;
        }
        var lines = backup.Entries.Select(e => new ChangeLine(e.Description, e.Applied?.Display ?? "?", e.Original.Display, e.Label)).ToList();
        var warnings = t.IsBootCritical ? new List<string> { Labels.Current.Get(lang, "undo.bootCritical") } : [];
        var title = Title(t);
        if (dialogs.ConfirmApply(new ConfirmRequest(title, Labels.Current.Get(lang, "undo.reversible"), lines, UndoBadges([t]), warnings, null, true) { Duration = Durations.For(t) }) is null)
            return false;
        using var work = Work.Begin(Loc.Instance["Work_UndoOne"], duration: Durations.For(t));
        work.Indeterminate(title);
        try
        {
            var result = await Session.UndoAsync(t);
            NoteSignOut([(t, result)]);
            var text = UndoneText(title, result);
            if (sayLeft && result.Success)
                text = $"{text.TrimEnd('.')}. {Loc.Instance.Format("Changes_Left", await Task.Run(() => services.Store.Active().Count))}";
            Report(text, !result.Success ? InfoBarSeverity.Error : result.AlreadyRevertedByWindows.Count > 0 ? InfoBarSeverity.Informational : InfoBarSeverity.Success);
            return result.Success;
        }
        finally
        {
            // Also after a failure: part of it may be undone, and the Changes page must show what is left.
            Changed?.Invoke(this, t);
        }
    }, false);

    /// <summary>
    /// Undoes every change this app made (one confirmation, unless the caller already asked: the uninstall).
    /// <paramref name="incompleteNote"/> is added to the message when not everything was undone; it is part of the
    /// runner's own message because the rescan after the change shows that message again.
    /// </summary>
    public Task<bool> UndoAllAsync(bool confirm = true, string? incompleteNote = null) => ExclusiveAsync("undo all", async () =>
    {
        var backups = await Task.Run(() =>
        {
            var all = services.Store.All();
            // The undo deletes the backups that hold run-time tweaks: keep their titles for the change log.
            return all.Select(b => (Backup: b, Tweak: services.Engine.Resolve(b))).ToList();
        });
        foreach (var (_, t) in backups)
            if (t is not null) ChangeLogText.Remember(t);
        if (backups.Count == 0 || (confirm && !ConfirmUndoAll(backups))) return false;
        // No Stop: the uninstall undoes everything before it removes the app, and must not end up with half of it.
        using var work = Work.Begin(Loc.Instance["Work_UndoAll"]);
        try
        {
            var outcome = await Session.UndoAllAsync(new Progress<BatchStep>(s =>
            {
                work.Duration = s.Tweak is { } slow ? Durations.For(slow) : null;
                work.Step(s.Done, s.Total, s.Tweak is { } t ? Title(t) : null);
            }));
            NoteSignOut(outcome.Results);
            if (outcome.Failed == 0) Report(ToFinish(Loc.Instance.Format("Result_UndoAll", outcome.Results.Count), outcome.Restart, outcome.SignOut), InfoBarSeverity.Success);
            else Report((ToFinish(UndoAllIncompleteText(outcome), outcome.Restart, outcome.SignOut) + " " + incompleteNote).TrimEnd(), InfoBarSeverity.Error);
            return outcome.Failed == 0;
        }
        finally
        {
            Changed?.Invoke(this, null);
        }
    }, false);

    /// <summary>
    /// Which changes Undo all could not undo, with the first reason of each: "Not fully undone: 1" named neither, and the
    /// Changes page it pointed to has no field for a reason.
    /// </summary>
    internal static string UndoAllIncompleteText(UndoAllOutcome outcome) => Loc.Instance.Format("Result_UndoAllIncomplete", outcome.Undone,
        string.Join("; ", outcome.Results.Where(r => !r.Result.Success)
            .Select(r => r.Result.Errors.FirstOrDefault()?.In(Loc.Instance.Language) is { Length: > 0 } why ? $"{TitleOf(r.Tweak, Loc.Instance.Language)} ({why.TrimEnd('.')})" : TitleOf(r.Tweak, Loc.Instance.Language))));

    /// <summary>
    /// Undo all asks with the list the other undos show, the changes by name and every value that goes back: it said only
    /// "Changes to undo: 12".
    /// </summary>
    private bool ConfirmUndoAll(IReadOnlyList<(TweakBackup Backup, TweakDefinition? Tweak)> backups)
    {
        var lang = Loc.Instance.Language;
        string Name((TweakBackup Backup, TweakDefinition? Tweak) x) => x.Tweak is { } t ? Title(t) : x.Backup.TweakId;
        var lines = backups.SelectMany(x => x.Backup.Entries.Select(e =>
            new ChangeLine($"{Name(x)}\n{e.Description}", e.Applied?.Display ?? "?", e.Original.Display, e.Label))).ToList();
        var warnings = backups.Any(x => x.Tweak?.IsBootCritical == true) ? new List<string> { Labels.Current.Get(lang, "undo.bootCritical") } : [];
        return dialogs.ConfirmApply(new ConfirmRequest(Loc.Instance["UndoAll_Title"], Loc.Instance["UndoAll_Text"], lines,
            UndoBadges(backups.Select(x => x.Tweak).OfType<TweakDefinition>()), warnings, null, true)
        {
            Items = backups.Select(x => new ConfirmItem(Name(x))).ToList(),
            Primary = Loc.Instance["Changes_UndoAll"],
            Duration = Durations.For(backups.Select(x => x.Tweak).OfType<TweakDefinition>()),
        }) is not null;
    }

    /// <summary>
    /// Undoes several changes of this app after one confirmation listing every value that goes back (the Tweaks page's
    /// selection, a group of the Changes page, a run that was cut off). Returns the tweaks it tried; one without a readable
    /// backup is left out and stays selected.
    /// </summary>
    /// <param name="title">The confirmation's title; null: the selection's.</param>
    public Task<IReadOnlyList<TweakDefinition>> UndoBatchAsync(IReadOnlyList<TweakDefinition> tweaks, string? title = null) =>
        tweaks.Count == 0 ? Task.FromResult<IReadOnlyList<TweakDefinition>>([]) : ExclusiveAsync<IReadOnlyList<TweakDefinition>>("undo batch", async () =>
    {
        foreach (var t in tweaks) ChangeLogText.Remember(t);
        var lang = Loc.Instance.Language;
        var backups = await Task.Run(() => tweaks.Select(t =>
        {
            try
            {
                return (Tweak: t, Backup: services.Store.Get(t.Id));
            }
            catch (BackupUnreadableException)
            {
                return (Tweak: t, Backup: (TweakBackup?)null);
            }
        }).Where(x => x.Backup is not null).ToList());
        if (backups.Count == 0)
        {
            Report(Loc.Instance["Tweak_NoBackup"], InfoBarSeverity.Warning);
            return [];
        }
        var lines = backups.SelectMany(x => x.Backup!.Entries.Select(e =>
            new ChangeLine($"{Title(x.Tweak)}\n{e.Description}", e.Applied?.Display ?? "?", e.Original.Display, e.Label))).ToList();
        var warnings = backups.Any(x => x.Tweak.IsBootCritical) ? new List<string> { Labels.Current.Get(lang, "undo.bootCritical") } : [];
        // The newest first, as Undo all does.
        backups = [.. backups.OrderByDescending(x => x.Backup!.LastApplied)];
        var badges = new List<Badge> { new(Loc.Instance.Format("Rec_Count", backups.Count), false) };
        badges.AddRange(UndoBadges(backups.Select(x => x.Tweak)));
        if (dialogs.ConfirmApply(new ConfirmRequest(title ?? Loc.Instance["Tweaks_PickedUndoTitle"], Labels.Current.Get(lang, "undo.reversible"), lines, badges, warnings, null, true)
                { Duration = Durations.For(backups.Select(x => x.Tweak)), Items = backups.Select(x => new ConfirmItem(Title(x.Tweak))).ToList() }) is null)
            return [];

        using var work = Work.Begin(Loc.Instance["Work_UndoPicked"]);
        try
        {
            var outcome = await Session.UndoSetAsync(backups.Select(x => x.Tweak).ToList(), new Progress<BatchStep>(s =>
            {
                work.Duration = s.Tweak is { } slow ? Durations.For(slow) : null;
                work.Step(s.Done, s.Total, s.Tweak is { } t ? Title(t) : null);
            }));
            NoteSignOut(outcome.Results);
            // Under "engine", like its own line per failed action: the Changes page lists every "change" line, and this one
            // has no data to show there in the UI language (the result bar names the failures).
            foreach (var (t, result) in outcome.Results.Where(r => !r.Result.Success))
                Log.Warn("engine", $"undo of {t.Id} incomplete: {string.Join("; ", result.Errors)}");
            if (outcome.Failed == 0) Report(ToFinish(Loc.Instance.Format("Result_UndoAll", outcome.Undone), outcome.Restart, outcome.SignOut), InfoBarSeverity.Success);
            else Report(ToFinish(UndoAllIncompleteText(outcome), outcome.Restart, outcome.SignOut), InfoBarSeverity.Error);
        }
        finally
        {
            // Also after a failure: part of it may be undone, and the Changes page must show what is left.
            Changed?.Invoke(this, null);
        }
        return backups.Select(x => x.Tweak).ToList();
    }, []);

    /// <summary>The confirmation of a batch: its changes by name, then every value (also used by the --confirm-shot developer switch).</summary>
    internal async Task<ConfirmRequest> BatchRequestAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary)
    {
        var lang = Loc.Instance.Language;
        var preview = await Task.Run(() => tweaks.SelectMany(t => services.Engine.Preview(t).Select(c => c with { Target = $"{Title(t)}\n{c.Target}" })).ToList());
        var badges = new List<Badge> { new(Loc.Instance.Format("Rec_Count", tweaks.Count), false) };
        if (tweaks.Any(t => t.Restart)) badges.Add(new(Labels.Current.Get(lang, "badge.restart"), false));
        if (tweaks.Any(t => t is { SignOut: true, Restart: false })) badges.Add(new(Labels.Current.Get(lang, "badge.signOut"), false));
        var duration = Durations.For(tweaks);
        if (duration is not null) badges.Add(new(Labels.Current.Get(lang, "badge.takesMinutes"), false));
        // The risk is the only caution tag a change of a batch can have (IsBatchSafe).
        var items = tweaks.Select(t => new ConfirmItem(Title(t), TweakItemViewModel.BadgesFor(t, Labels.Current, lang).Find(b => b.Caution), ChangeRecordItem.NoticeOf(t.CanAffect))).ToList();
        return new ConfirmRequest(title, summary, preview, badges, [], null, false) { Duration = duration, Note = RestorePointNote(), Items = items };
    }

    /// <summary>Applies the given set after one confirmation listing every change (Apply recommended).</summary>
    public Task<IReadOnlyList<BatchItemResult>> ApplyBatchAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary) =>
        tweaks.Count == 0 ? Task.FromResult<IReadOnlyList<BatchItemResult>>([]) : ExclusiveAsync<IReadOnlyList<BatchItemResult>>("apply batch", async () =>
    {
        if (await RefusedBySearchAsync()) return [];
        foreach (var t in tweaks) ChangeLogText.Remember(t);
        if (dialogs.ConfirmApply(await BatchRequestAsync(tweaks, title, summary)) is null) return [];
        return await RunBatchAsync(tweaks) ?? [];
    }, []);

    /// <summary>
    /// The confirmed batch: the banner, the restore point question, the changes and their result line. Null when nothing was
    /// tried, because the user cancelled at that question or no restore point came of it.
    /// </summary>
    /// <param name="beforeRefresh">Runs after the changes and before the window reads the PC again.</param>
    private async Task<IReadOnlyList<BatchItemResult>?> RunBatchAsync(IReadOnlyList<TweakDefinition> tweaks, Func<Task>? beforeRefresh = null)
    {
        // Stop ends the batch after the change that runs: every change is applied whole or not at all.
        using var stop = new CancellationTokenSource();
        using var work = Work.Begin(Loc.Instance["Work_Apply"], stop);
        var steps = new Progress<BatchStep>(s =>
        {
            if (s.RestorePoint) work.Indeterminate(Loc.Instance["Work_RestorePoint"]);
            else
            {
                work.Duration = s.Tweak is { } slow ? Durations.For(slow) : null;
                work.Step(s.Done, s.Total, s.Tweak is { } t ? Title(t) : null);
            }
        });
        var protection = new Protection(services.RestorePoints);
        var outcome = await Session.ApplyBatchAsync(tweaks, facts(), new ApplyOptions { ExpertMode = expertMode(), RestorePointStarting = protection.Read },
            () => protection.Ask(dialogs), steps, stop.Token);
        // Cancelled at the restore point question: nothing was changed, like a cancelled confirmation (Import then stops too).
        if (outcome.Results.Count == 0 && !outcome.Stopped) return null;
        if (outcome.StoppedForRestorePoint)
        {
            // Enabling System Protection did not lead to a restore point: the batch stopped before changing anything.
            Report(Loc.Instance["Result_NoRestorePoint"], InfoBarSeverity.Warning);
            return null;
        }
        Applied?.Invoke(this, new AppliedChanges(outcome.Results)
            { IsBatch = true, NotStarted = outcome.Stopped ? tweaks.Count - outcome.Results.Count : 0, BackupsNotUpdated = outcome.BackupsNotUpdated });
        var text = outcome.Stopped
            ? Loc.Instance.Format("Result_BatchStopped", outcome.Applied, outcome.Failed, outcome.Skipped, tweaks.Count - outcome.Results.Count)
            : BatchText(outcome);
        Report(outcome.BackupsNotUpdated ? $"{text} {Loc.Instance["Result_BackupsNotUpdated"]}" : text,
            outcome.Failed > 0 || outcome.BackupsNotUpdated || outcome.Stopped ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
        foreach (var r in outcome.Results.Where(r => r.Result.Outcome == ApplyOutcome.Applied && r.Tweak is { SignOut: true, Restart: false })) NoteSignOut(r.Tweak.Id, on: true);
        if (beforeRefresh is not null) await beforeRefresh();
        // Several changes at once: null makes the app read everything again (a single page-level item would not).
        if (outcome.Applied > 0 || outcome.Failed > 0) Changed?.Invoke(this, tweaks.Count == 1 ? tweaks[0] : null);
        return outcome.Results;
    }

    /// <summary>
    /// The changes no longer in place, to decide about each in one confirmation with check boxes and values. The ticked ones that
    /// go together are applied again in one batch, the others are recorded as left as they are, and the ticked ones with a
    /// confirmation of their own come back for <see cref="ApplyAsync"/>. Null when nothing was decided: cancelled here or at the
    /// restore point question, refused by a search for a cause, or another change runs.
    /// </summary>
    public Task<ResetDecision?> DecideResetAsync(ResetChecklist list) => ExclusiveAsync<ResetDecision?>("decide about changes no longer in place", async () =>
    {
        if (await RefusedBySearchAsync()) return null;
        if (dialogs.ConfirmApply(await ResetRequestAsync(list)) is null) return null;

        var left = new LeftChanges([], []);
        async Task RecordLeftAsync()
        {
            if (list.NotTicked is { Count: > 0 } not) left = await RecordAsync(not.Select(r => r.Key).ToList(), true);
        }
        var ticked = list.Ticked.Select(r => r.Tweak).ToList();
        var together = ticked.Where(t => t.IsBatchSafe).ToList();
        // The left ones are recorded before the window reads the PC again, so that it does not list them once more.
        if (together.Count == 0) await RecordLeftAsync();
        else if (await RunBatchAsync(together, RecordLeftAsync) is null) return null;
        return new ResetDecision(left, ticked.Where(t => !t.IsBatchSafe).ToList(), together.Count > 0);
    }, null);

    /// <summary>The confirmation with the list of changes that are no longer in place and their values (also used by the --drift-shot developer switch).</summary>
    internal async Task<ConfirmRequest> ResetRequestAsync(ResetChecklist list)
    {
        var values = await Task.Run(() => list.Rows.Select(r => services.Engine.Preview(r.Tweak)).ToList());
        foreach (var (row, lines) in list.Rows.Zip(values))
        {
            row.Values = lines;
            ChangeLogText.Remember(row.Tweak);
        }
        return new ConfirmRequest(Loc.Instance["Drift_ChooseTitle"], Loc.Instance["Drift_ChooseIntro"], [], [], [], null, false)
            { Choices = list, Note = RestorePointNote(), Footer = Loc.Instance["Drift_ChooseFooter"] };
    }

    /// <summary>Records that the user leaves these changes turned back; null when another change runs.</summary>
    public Task<LeftChanges?> LeaveAsync(IReadOnlyCollection<string> ids) =>
        ExclusiveAsync<LeftChanges?>("leave changes as they are", async () => await RecordAsync(ids, true), null);

    /// <summary>The user wants to hear about a change again that was left as it is.</summary>
    public Task<LeftChanges?> StopLeavingAsync(string id) =>
        ExclusiveAsync<LeftChanges?>("stop leaving a change as it is", async () => await RecordAsync([id], false), null);

    /// <summary>A change without a backup was undone meanwhile: there is nothing left to decide about it.</summary>
    private async Task<LeftChanges> RecordAsync(IReadOnlyCollection<string> ids, bool left)
    {
        var saved = await Session.SetLeftAsync(ids, left);
        return new LeftChanges(saved, ids.Where(id => !saved.Contains(id) && services.Store.Exists(id)).ToList());
    }

    public static string ResultText(TweakDefinition t, string title, ApplyResult result)
    {
        var text = OutcomeText(t, title, result);
        return result.BackupNotUpdated ? $"{text} {Loc.Instance["Result_BackupNotUpdated"]}" : text;
    }

    /// <summary>
    /// <see cref="ResultText"/> for a list of results (the command line): a result that does not name its tweak (nothing
    /// to do, blocked, failed) gets the title in front, since the line stands on its own there.
    /// </summary>
    public static string ResultLine(TweakDefinition t, string title, ApplyResult result) => result.Outcome switch
    {
        ApplyOutcome.NothingToDo or ApplyOutcome.Blocked or ApplyOutcome.NeedsRestorePointDecision => Loc.Instance.Format("Cli_NotAppliedNamed", title, ResultText(t, title, result)),
        ApplyOutcome.Failed when !result.LeftChanged => Loc.Instance.Format("Cli_FailedNamed", title, result.ErrorIn(Loc.Instance.Language) ?? "?"),
        _ => ResultText(t, title, result),
    };

    private static string OutcomeText(TweakDefinition t, string title, ApplyResult result)
    {
        var lang = Loc.Instance.Language;
        return result.Outcome switch
        {
            ApplyOutcome.Applied => Loc.Instance.Format(t.Restart ? "Result_AppliedRestart" : t.SignOut ? "Result_AppliedSignOut" : "Result_Applied", title),
            ApplyOutcome.AppliedIneffective => Loc.Instance.Format("Result_Ineffective", title),
            ApplyOutcome.NothingToDo => Loc.Instance["Result_NothingToDo"],
            ApplyOutcome.Blocked => string.Join(" ", (result.Blocks ?? []).Select(b => BlockText(b, lang))),
            // Only reached when a restore point was requested but could not be created: nothing was changed.
            ApplyOutcome.NeedsRestorePointDecision => Loc.Instance["Result_NoRestorePoint"],
            // The engine keeps the backup when part of the change could not be rolled back: then say so.
            _ when result.LeftChanged => Loc.Instance.Format("Result_FailedPartly", title, result.Error),
            _ => Loc.Instance.Format("Result_Failed", result.ErrorIn(lang) ?? "?"),
        };
    }

    public void Report(string text, InfoBarSeverity severity = InfoBarSeverity.Informational) => Status?.Invoke(this, new ResultMessage(text, severity));

    private static InfoBarSeverity SeverityOf(ApplyResult result) => result.Outcome switch
    {
        ApplyOutcome.Applied when result.BackupNotUpdated => InfoBarSeverity.Warning,
        ApplyOutcome.Applied => InfoBarSeverity.Success,
        ApplyOutcome.AppliedIneffective or ApplyOutcome.Blocked or ApplyOutcome.NeedsRestorePointDecision => InfoBarSeverity.Warning,
        ApplyOutcome.Failed => InfoBarSeverity.Error,
        _ => InfoBarSeverity.Informational,
    };

    private static void Busy(bool busy) => ChangeGate.Instance.Busy = busy;
}
