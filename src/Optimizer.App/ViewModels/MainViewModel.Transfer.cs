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

    [RelayCommand]
    private async Task ExportChangesAsync()
    {
        try
        {
            var facts = _state.Facts;
            var (apps, serviceTypes, startup) = (ExportApps, ExportServices, ExportStartup);
            var (file, pcSpecific) = await Task.Run(() => ChangeTransfer.Create(
                _services.Store.All().Select(b => b.TweakId), ChangeTransfer.Exportable(_state.TweakStates.Concat(_state.DeviceStates)), _services.Catalog,
                ProgramPriority.Read(_services.Context.Registry), AppInfo.Text, _services.Os.BuildString,
                apps || serviceTypes || startup ? TransferData.Sections(_services, facts, apps, serviceTypes, startup) : null));
            if (file.Count == 0)
            {
                ShowResult(Loc.Instance["Transfer_NothingToExport"]);
                return;
            }
            var name = $"Tunero-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}{ChangeTransfer.Extension}";
            if (_dialogs.PickSaveFile(name, Loc.Instance["Transfer_FileType"], ChangeTransfer.Extension) is not { } path) return;
            var text = ChangeTransfer.Serialize(file);
            await Task.Run(() => SafeDelete.WriteReplacing(path, text));
            Log.Info("transfer", "exported", new { tweaks = file.Tweaks.Count, priorities = file.Priorities.Count, apps = file.Apps?.Count, services = file.Services?.Count, startup = file.Startup?.Count, pcSpecific });
            ShowResult($"{Loc.Instance.Format("Transfer_Exported", file.Count, Path.GetFileName(path), pcSpecific)} {WhereToKeep(path)}", InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("transfer", $"export failed: {ex.Message}");
            ShowResult(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message),
                InfoBarSeverity.Error);
        }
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
        var profile = Profile;
        var targets = await Task.Run(() => TransferData.Targets(_services, file, profile));
        var plan = ChangeTransfer.Plan(file, _services.Catalog, _state.Facts, AppliedIds(), targets);
        Log.Info("transfer", "import", new { together = plan.Together.Count, oneByOne = plan.OneByOne.Count, apps = plan.Apps.Count, plan.AlreadyOn, plan.NotForThisPc, plan.Unknown });
        var skipped = Loc.Instance.Format("Transfer_Skipped", plan.AlreadyOn, plan.NotForThisPc, plan.Unknown);
        if (plan.IsEmpty)
        {
            ShowResult(Loc.Instance["Transfer_Nothing"] + " " + skipped);
            return;
        }
        using var reported = new ReportedResults(Runner);
        // The batch, the changes with their own confirmation and the removed apps are one import in the history.
        using var run = _services.History.BeginRun();
        var hasSkipped = plan.AlreadyOn + plan.NotForThisPc + plan.Unknown > 0;
        if (await ImportAsync(Runner, _dialogs, plan, hasSkipped ? skipped : null, () => RemoveImportedAppsAsync(plan.Apps), reported) is not { } line) return;
        ShowResult(line.Text, line.Severity);
        ResultShowsChanges = reported.Changed;
    }

    /// <summary>
    /// Runs the import's parts one after the other and returns the one line for all of them: what the runner reported for
    /// each, the removed apps and what was skipped, with the severity of the worst. The skipped counts alone at the end
    /// replaced the message that a change had failed. Null when the import stopped at the first part (cancelled, stopped,
    /// refused): the runner's own message stays.
    /// </summary>
    internal static async Task<ResultMessage?> ImportAsync(ChangeRunner runner, IDialogs dialogs, ImportPlan plan, string? skipped,
        Func<Task<ResultMessage?>> removeApps, ReportedResults reported)
    {
        if (plan.Together.Count > 0)
        {
            var summary = Loc.Instance["Transfer_Intro"];
            if (plan.OneByOne.Count > 0) summary += " " + Loc.Instance.Format("Transfer_LaterOneByOne", plan.OneByOne.Count);
            var results = await runner.ApplyBatchAsync(plan.Together, Loc.Instance["Transfer_Title"], summary);
            // Cancelled, or stopped in the banner (fewer results than changes): the rest of the import does not follow.
            if (results.Count < plan.Together.Count) return null;
        }
        if (plan.OneByOne.Count > 0 &&
            dialogs.Ask(Loc.Instance["Transfer_OneByOneTitle"], Loc.Instance.Format("Transfer_OneByOneText", plan.OneByOne.Count), Loc.Instance["Transfer_OneByOneGo"]))
        {
            // Each one with its own confirmation (preview, Expert and anti-cheat warnings); cancelling skips it.
            foreach (var t in plan.OneByOne) await runner.ApplyAsync(t);
        }
        // A removal that was refused or failed reported why itself.
        if (plan.Apps.Count > 0 && await removeApps() is { } removal) reported.Add(removal.Text, removal.Severity);
        if (skipped is not null) reported.Add(skipped);
        return reported.Line;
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
