using System.IO;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Backup;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Export and import of the changes (Changes page): the catalog tweaks this app changed and the start priority rules,
/// as a file for another PC or a reinstall. The import applies through the same runner as Apply recommended.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Opt-in sections of the export (Changes page), remembered for the next export.</summary>
    public bool ExportApps
    {
        get => _settings.ExportApps;
        set { _settings.ExportApps = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool ExportServices
    {
        get => _settings.ExportServices;
        set { _settings.ExportServices = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool ExportStartup
    {
        get => _settings.ExportStartup;
        set { _settings.ExportStartup = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool ExportExisting
    {
        get => _settings.ExportExisting;
        set { _settings.ExportExisting = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool ExportInstalled
    {
        get => _settings.ExportInstalled;
        set { _settings.ExportInstalled = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool ExportPower
    {
        get => _settings.ExportPower;
        set { _settings.ExportPower = value; _settings.Save(); OnPropertyChanged(); }
    }

    [RelayCommand]
    private async Task ExportChangesAsync()
    {
        try
        {
            var (facts, profile, states) = (_state.Facts, Profile, _state.TweakStates);
            var parts = new ExportParts(ExportApps, ExportServices, ExportStartup, ExportExisting, ExportInstalled, ExportPower);
            // winget needs a few seconds for its list: said, or the button looks dead.
            if (parts.Installed) ShowResult(Loc.Instance["Transfer_ReadingPrograms"]);
            var winget = parts.Installed ? await Apps.TrustedWingetAsync() : null;
            var ((file, pcSpecific), content) = await Task.Run(async () =>
            {
                var read = await TransferData.SectionsAsync(_services, facts, profile, states, parts, winget);
                var backedUp = _services.Store.All().Select(b => b.TweakId).ToList();
                var applied = TransferData.WithDefaults(_services, facts, ChangeTransfer.Exportable(states.Concat(_state.DeviceStates)), backedUp);
                return (ChangeTransfer.Create(backedUp, applied, _services.Catalog, ProgramPriority.Read(_services.Context.Registry), AppInfo.Text, _services.Os.BuildString,
                    read.Sections, _settings.Profile), read);
            });
            if (file.Count == 0)
            {
                ShowResult(content.SetOutside > 0 && !parts.Existing ? Loc.Instance.Format("Transfer_NothingButExisting", content.SetOutside) : Loc.Instance["Transfer_NothingToExport"]);
                return;
            }
            var name = $"Tunero-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}{ChangeTransfer.Extension}";
            if (_dialogs.PickSaveFile(name, Loc.Instance["Transfer_FileType"], ChangeTransfer.Extension) is not { } path) return;
            var text = ChangeTransfer.Serialize(file);
            await Task.Run(() => SafeDelete.WriteReplacing(path, text));
            Log.Info("transfer", "exported", new { tweaks = file.Tweaks.Count, priorities = file.Priorities.Count, apps = file.Apps?.Count, services = file.Services?.Count, startup = file.Startup?.Count, existing = file.Existing?.Count, installed = file.Installed?.Count, power = file.Power?.Count, pcSpecific });
            ShowResult(string.Join(" ", ExportNotes(file, content).Prepend(Loc.Instance.Format("Transfer_Exported", file.Count, Path.GetFileName(path), pcSpecific)).Append(WhereToKeep(path))),
                InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("transfer", $"export failed: {ex.Message}");
            ShowResult(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message),
                InfoBarSeverity.Error);
        }
    }

    /// <summary>What the export's line adds about the settings that were on without Tunero, and about the installed programs.</summary>
    internal static IEnumerable<string> ExportNotes(TransferFile file, ExportContent content)
    {
        if (file.Existing is { Count: > 0 } existing)
        {
            yield return Loc.Instance.Format("Transfer_WithExisting", existing.Count);
            if (content.DefaultUnknown > 0) yield return Loc.Instance.Format("Transfer_DefaultUnknown", content.DefaultUnknown);
        }
        else if (content.SetOutside > 0) yield return Loc.Instance.Format("Transfer_ExistingLeftOut", content.SetOutside);
        if (file.Installed is { } installed) yield return Loc.Instance.Format(content.ProgramsPartly ? "Transfer_ProgramsPartly" : "Transfer_Programs", installed.Count);
    }

    /// <summary>The file is for the time after a reinstall, which starts with an empty Windows drive: said while it can still be copied.</summary>
    internal static string WhereToKeep(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path)) ?? "";
        var windows = Path.GetPathRoot(Environment.SystemDirectory);
        return root.Equals(windows, StringComparison.OrdinalIgnoreCase) || root.Length == 0
            ? Loc.Instance["Transfer_KeepWindowsDrive"]
            : Loc.Instance.Format("Transfer_KeepOther", root.TrimEnd('\\'));
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ImportChangesAsync()
    {
        if (_dialogs.PickOpenFile(Loc.Instance["Transfer_FileType"], ChangeTransfer.ImportPattern) is not { } path) return;
        TransferFile? file;
        try
        {
            file = await ChangeTransfer.ReadFileAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowResult(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
            return;
        }
        if (file is null)
        {
            ShowResult(Loc.Instance["Transfer_Invalid"], InfoBarSeverity.Warning);
            return;
        }
        await Runner.InTurnAsync(() => ImportFileAsync(file));
    }

    private async Task ImportFileAsync(TransferFile file)
    {
        var (profile, facts, usage) = (Profile, _state.Facts, _state.Usage.Id);
        if (file.Installed is { Count: > 0 }) ShowResult(Loc.Instance["Transfer_ReadingPrograms"]);
        var winget = file.Installed is { Count: > 0 } ? await Apps.TrustedWingetAsync() : null;
        var states = AppliedIds();
        var (targets, applied) = await Task.Run(async () => (await TransferData.TargetsAsync(_services, file, profile, winget, usage), TransferData.WithDefaults(_services, facts, states, file.Tweaks)));
        var plan = await Task.Run(() => ChangeTransfer.Plan(file, _services.Catalog, facts, applied, targets, t => _services.Engine.IsLeftToPolicy(t, facts)));
        Log.Info("transfer", "import", new { together = plan.Together.Count, oneByOne = plan.OneByOne.Count, apps = plan.Apps.Count, install = plan.Install.Count, plan.AlreadyOn, plan.NotForThisPc, plan.SetByPolicy, plan.Unknown });
        var skipped = plan.Skipped.Count > 0 ? Loc.Instance.Format("Transfer_Skipped", plan.AlreadyOn, plan.NotForThisPc, plan.Unknown) : null;
        if (plan.SetByPolicy > 0) skipped += " " + Loc.Instance.Format("Transfer_SkippedPolicy", plan.SetByPolicy);
        // Also with nothing to apply: the window then names what was left out and why.
        var checklist = new ImportChecklist(plan, file.Created, ExpertMode);
        var goOn = _dialogs.PickImport(checklist);
        if (plan.IsEmpty)
        {
            ShowResult(string.Join(" ", new[] { Loc.Instance["Transfer_Nothing"], skipped }.OfType<string>()));
            return;
        }
        if (!goOn)
        {
            ShowResult(Loc.Instance["Transfer_Cancelled"]);
            return;
        }
        var chosen = checklist.Chosen();
        using var reported = new ReportedResults(Runner);
        // The batch, the changes with their own confirmation and the removed apps are one import in the history.
        using var run = _services.History.BeginRun();
        if (await ImportAsync(Runner, chosen, skipped, new ImportSteps(TakeProfile, RemoveImportedAppsAsync, InstallImportedAppsAsync), reported) is not { } line)
        {
            if (reported is { Line: null, Changed: false }) ShowResult(Loc.Instance["Transfer_Cancelled"]);
            return;
        }
        ShowFinishList();
        ShowResult(line.Text, line.Severity);
        ResultShowsChanges = reported.Changed;
    }

    /// <summary>What an import does besides the changes the runner applies; each returns its part of the closing line.</summary>
    internal sealed record ImportSteps(
        Func<Optimizer.Core.Profiles.UsageProfile, ResultMessage?> Profile,
        Func<IReadOnlyList<Optimizer.Core.Debloat.DebloatItem>, Task<ResultMessage?>> RemoveApps,
        Func<IReadOnlyList<ImportApp>, Task<ResultMessage?>> InstallApps);

    /// <summary>
    /// Runs the import's parts one after the other, only what was ticked in the checklist, and returns the one line for all of
    /// them: what the runner reported for each, the profile, the removed and installed apps and what was skipped, with the
    /// severity of the worst. The skipped counts alone at the end replaced the message that a change had failed. Null when the
    /// import stopped at the first part (cancelled, stopped, refused): the runner's own message stays.
    /// </summary>
    internal static async Task<ResultMessage?> ImportAsync(ChangeRunner runner, ImportPlan plan, string? skipped, ImportSteps steps, ReportedResults reported)
    {
        // All of them in one sheet. What needs a word of its own (preview, Expert and anti-cheat warnings) stands at its end
        // with that word and without a tick, also when it was ticked in the import's list, which does not say all of it.
        var run = await runner.ApplyTickedAsync([.. plan.Together, .. plan.OneByOne], Loc.Instance["Transfer_Title"], Loc.Instance["Transfer_Intro"], new ApplyOptions());
        // Cancelled, or stopped (fewer results than changes): the rest of the import does not follow.
        if (plan.Together.Count + plan.OneByOne.Count > 0 && !run.Decided) return null;
        if (plan.Profile is { } profile && steps.Profile(profile) is { } taken) reported.Add(taken.Text, taken.Severity);
        // A removal or an install that was refused reported why itself.
        if (plan.Apps.Count > 0 && await steps.RemoveApps(plan.Apps) is { } removal) reported.Add(removal.Text, removal.Severity);
        if (plan.Install.Count > 0 && await steps.InstallApps(plan.Install) is { } installed) reported.Add(installed.Text, installed.Severity);
        if (skipped is not null) reported.Add(skipped);
        return reported.Line;
    }

    /// <summary>The file's profile, chosen as on the Overview: it rates and recommends, and changes nothing by itself.</summary>
    private ResultMessage? TakeProfile(Optimizer.Core.Profiles.UsageProfile profile)
    {
        if (ProfileOptions.FirstOrDefault(o => o.Id == profile.Id) is not { } option) return null;
        SelectedProfile = option;
        return new ResultMessage(Loc.Instance.Format("Transfer_ProfileSet", ProfileName(profile)), InfoBarSeverity.Success);
    }

    /// <summary>The ticked programs through the run of Install and update, after its question: a download from the internet starts only then.</summary>
    private async Task<ResultMessage?> InstallImportedAppsAsync(IReadOnlyList<ImportApp> apps)
    {
        var text = AppsViewModel.ConfirmText(apps);
        var foreign = apps.Where(a => !a.Reviewed).Select(a => a.App.Id).ToList();
        if (foreign.Count > 0) text += "\n\n" + Loc.Instance.Format("Transfer_InstallUnreviewed", string.Join(", ", foreign));
        if (!_dialogs.Ask(Loc.Instance["Transfer_InstallTitle"], text, Loc.Instance.Format("Apps_InstallSelected", apps.Count), focusPrimary: foreign.Count == 0)) return null;
        return await Apps.InstallManyAsync(apps);
    }

    /// <summary>
    /// "Copy to new accounts": the per-user tweaks that are on, written to the Default profile as one change with its own
    /// confirmation (every value is listed) and undo on this page.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task CopyToNewAccountsAsync() => Runner.InTurnAsync(async () =>
    {
        // Only what Tunero turned on (it has a backup): a tweak that reads as on because Windows' default matches stays out.
        var on = _state.TweakStates.Where(s => s.State is TweakState.Applied or TweakState.PendingRestart && HasBackup(s.Tweak.Id)).Select(s => s.Tweak).ToList();
        var engine = _services.Engine;
        var tweak = await Task.Run(() => NewUserDefaults.Build(on.Select(t => (t, engine.Expand(t)))));
        if (tweak is null)
        {
            ShowResult(Loc.Instance["NewUsers_Nothing"]);
            return;
        }
        await Runner.ApplyAsync(tweak);
    });

    /// <summary>
    /// The file's removed apps that this PC has: removing cannot be undone (the Store link stays for apps the Store
    /// offers), so they are asked for on their own, after the changes, with every name listed.
    /// </summary>
    /// <returns>The removal's result; null when it was cancelled or did not run (the change gate reported why).</returns>
    private async Task<ResultMessage?> RemoveImportedAppsAsync(IReadOnlyList<Optimizer.Core.Debloat.DebloatItem> apps)
    {
        var lang = Loc.Instance.Language;
        var question = AppRemoval.WithoutStore(Loc.Instance.Format("Transfer_AppsText", apps.Count, AppRemoval.Names(apps, lang)), apps, lang);
        if (!_dialogs.Ask(Loc.Instance["Transfer_AppsTitle"], question, Loc.Instance["Debloat_Remove"])) return null;
        IReadOnlyList<(string Name, string Error)> failed = [];
        var ran = await Runner.RunExclusiveAsync("import remove apps", async () =>
            failed = await AppRemoval.RunAsync(new Optimizer.Core.Debloat.DebloatService(_services.Context.Processes, AppServices.DataFolder), apps, lang, _services.History));
        if (!ran) return null;
        MarkStale(StaleParts.Current | StaleParts.Programs);
        await Debloat.ReloadAsync();
        return new ResultMessage(Loc.Instance.Format("Transfer_AppsRemoved", apps.Count - failed.Count) + (failed.Count > 0 ? " " + string.Join("; ", failed.Select(f => $"{f.Name}: {f.Error}")) : ""),
            failed.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
    }
}
