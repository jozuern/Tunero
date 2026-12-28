using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace Optimizer.App.ViewModels;

public sealed partial class FeatureRow : SwitchRow
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;

    private readonly AppServices _services;
    private readonly ChangeRunner _runner;
    private readonly Action<bool>? _switched;

    /// <param name="switched">Called with the new state once the switch was written, so the page's own list follows.</param>
    public FeatureRow(FeatureEntry entry, bool enabled, string lang, AppServices services, ChangeRunner runner, Action<bool>? switched = null) : base(enabled)
    {
        _services = services;
        _runner = runner;
        _switched = switched;
        Entry = entry;
        Title = entry.Label(lang);
        Text = entry.Text(lang);
        Note = entry.Recommend == "off" && enabled ? Loc.Instance["Feat_RecommendOff"] : entry.Hypervisor ? Loc.Instance["Feat_Hypervisor"] : null;
    }

    public FeatureEntry Entry { get; }
    public string Title { get; }
    public string Text { get; }
    public string? Note { get; }

    protected override async Task<bool> ToggleAsync(bool on)
    {
        if (!await Switching.SetAsync(_services, _runner,
                enabled => Entry.Capability ? OptionalCapabilityAction.Tweak(Entry, enabled) : OptionalFeatureAction.Tweak(Entry, enabled, _services.Store.Exists), on)) return false;
        _switched?.Invoke(on);
        return true;
    }
}

public sealed record StepRow(string Text, bool Ok, string? Detail)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;
}

/// <param name="processes">Runs sfc and DISM for the System files card; null: the app's own runner (tests pass a fake).</param>
public sealed partial class ToolsViewModel(IPageHost owner, AppServices services, ChangeRunner runner, IDialogs dialogs,
    Optimizer.Core.Actions.IProcessRunner? processes = null) : PageViewModel(owner)
{
    /// <summary>The tabs of the page (<see cref="MainViewModel.ToolsTab"/>); the DNS part of the network tab is <see cref="NetworkViewModel"/>'s, Power and sleep <see cref="PowerSleepViewModel"/>'s.</summary>
    public const int TabFixes = 0, TabNetwork = 1, TabFeatures = 2, TabPriorities = 3, TabPower = 4, TabCount = 5;

    protected override IReadOnlyList<Page> ShownOn => [Page.Tools];

    /// <summary>A Windows feature or a start priority changed elsewhere (undone on Changes): DISM's lists are slow, so nothing else reads them again.</summary>
    protected override bool AffectedBy(Optimizer.Core.Tweaks.TweakDefinition? change) => change is null or { Category: "Features" or "Priorities" };

    private Optimizer.Core.Actions.IProcessRunner ToolRunner => processes ?? services.Context.Processes;

    public ObservableCollection<FeatureRow> Features { get; } = [];
    public ObservableCollection<StepRow> RepairSteps { get; } = [];

    [ObservableProperty] private string? _featuresNote;

    public ObservableCollection<PriorityRow> PriorityRules { get; } = [];
    [ObservableProperty] private IReadOnlyList<FilterOption> _priorityChoices = BuildPriorityChoices();

    private static IReadOnlyList<FilterOption> BuildPriorityChoices() =>
    [
        new(nameof(CpuPriority.AboveNormal), Loc.Instance["Prio_AboveNormal"]),
        new(nameof(CpuPriority.High), Loc.Instance["Prio_High"]),
        new(nameof(CpuPriority.BelowNormal), Loc.Instance["Prio_BelowNormal"]),
        new(nameof(CpuPriority.Low), Loc.Instance["Prio_Low"]),
    ];

    /// <summary>After a language switch the page loads again: lists with texts are built again in the new language.</summary>
    private void RebuildTexts()
    {
        var key = NewPriority?.Key;
        PriorityChoices = BuildPriorityChoices();
        NewPriority = PriorityChoices.FirstOrDefault(o => o.Key == key) ?? PriorityChoices[0];
        // Only for another language: a reload would drop the report of a repair, and of one that still runs.
        if (_quickFixLanguage is { } shown && shown != Loc.Instance.Language) RebuildRepairs();
        _quickFixLanguage = Loc.Instance.Language;
    }

    private string? _quickFixLanguage;

    /// <summary>The repairs in the words of the language and the view. A report stays in the card that ran the repair.</summary>
    internal void RebuildRepairs()
    {
        var full = Owner.FullView;
        (ExplorerRow, IconCacheRow, SystemFilesRow, UpdateRepairRow) = (new(ExplorerKey, full), new(IconCacheKey, full), new(SystemFilesKey, full), new(UpdateRepairKey, full));
        QuickFixRows = QuickFixes.All.Select(f => new QuickFixRow(f, full) { Output = QuickFixRows.FirstOrDefault(r => r.Fix.Id == f.Id)?.Output }).ToList();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddPriorityRuleCommand))]
    [NotifyPropertyChangedFor(nameof(CanAddPriorityRule))]
    private string _newPriorityExe = "";

    /// <summary>From Live readings: the rule form with this program filled in (nothing is applied).</summary>
    public void PrefillPriorityRule(string exe) => NewPriorityExe = exe;
    [ObservableProperty] private FilterOption? _newPriority;
    [ObservableProperty] private bool _newPriorityLowIo;
    [ObservableProperty] private bool _newPriorityLowMemory;
    [ObservableProperty] private string? _priorityNote;

    /// <summary>Reads the rules in the background: Image File Execution Options has a key per program.</summary>
    private async Task LoadPriorityRulesAsync()
    {
        NewPriority ??= PriorityChoices[0];
        var rules = await Task.Run(() => ProgramPriority.Read(services.Context.Registry));
        PriorityRules.Clear();
        // Every rule uses the same undocumented values in a place anti-cheat systems check, set here or by another program.
        IReadOnlyList<Badge> badges =
        [
            new(Labels.Current.Get(Lang, "badge.undocumented"), false, Loc.Instance["Badge_TipUndocumented"]),
            new(Labels.Current.Get(Lang, "badge.antiCheat"), true, Loc.Instance["Badge_TipAntiCheat"]),
        ];
        foreach (var r in rules)
            PriorityRules.Add(new PriorityRow(r, r.Cpu is { } c ? PriorityChoices.First(o => o.Key == c.ToString()).Text
                    : r.OtherCpu is { } o ? Loc.Instance.Format("Prio_Other", o) : "",
                string.Join(", ", new[] { r.LowIo ? Loc.Instance["Prio_LowIo"] : null, r.LowMemory ? Loc.Instance["Prio_LowMemory"] : null }.OfType<string>()) is { Length: > 0 } low ? low : null)
            {
                Badges = badges,
            });
        NoPriorityRules = PriorityRules.Count == 0;
    }

    /// <summary>The rules were read and there are none: the page says so (an empty area could also be a list still loading).</summary>
    [ObservableProperty] private bool _noPriorityRules;

    [RelayCommand]
    private void BrowsePriorityExe()
    {
        // Only the file name goes into the rule (Windows matches by name); the file itself is neither read nor started.
        if (dialogs.PickOpenFile(Loc.Instance["Prio_ProgramFiles"], ".exe") is { } path) NewPriorityExe = System.IO.Path.GetFileName(path);
    }

    /// <summary>Add rule waits for a program: with an empty field there is nothing to add.</summary>
    public bool CanAddPriorityRule => NewPriorityExe.Trim().Length > 0;

    /// <summary>Adds a start priority rule through the engine (confirmation, backup, Changes page).</summary>
    [RelayCommand(CanExecute = nameof(CanAddPriorityRule))]
    private async Task AddPriorityRuleAsync()
    {
        var exe = NewPriorityExe.Trim();
        if (!ProgramPriority.IsValidExe(exe))
        {
            PriorityNote = Loc.Instance["Prio_InvalidName"];
            return;
        }
        var cpu = Enum.Parse<CpuPriority>((NewPriority ?? PriorityChoices[0]).Key);
        PriorityNote = null;
        // Another program's rule for this exe was removed here: that change holds the same values, and the engine would
        // refuse a new rule as a conflict. Undone first, so the new rule's backup keeps the other program's as the original.
        using var own = OwnChange();
        var removal = ProgramPriority.RemoveTweak(exe);
        if (services.Store.Exists(removal.Id) && !await runner.UndoAsync(removal))
        {
            await LoadPriorityRulesAsync();
            return;
        }
        if (await runner.ApplyAsync(ProgramPriority.Tweak(exe, cpu, NewPriorityLowIo, NewPriorityLowMemory))) NewPriorityExe = "";
        await LoadPriorityRulesAsync();
    }

    /// <summary>Undoes a rule this app set; a rule from elsewhere is removed with its own backup.</summary>
    [RelayCommand]
    private async Task RemovePriorityRuleAsync(PriorityRow? row)
    {
        if (row is null) return;
        using var own = OwnChange();
        var ours = ProgramPriority.Tweak(row.Rule.Exe, row.Rule.Cpu ?? CpuPriority.AboveNormal, row.Rule.LowIo, row.Rule.LowMemory);
        if (services.Store.Exists(ours.Id)) await runner.UndoAsync(ours);
        else await runner.ApplyAsync(ProgramPriority.RemoveTweak(row.Rule.Exe));
        await LoadPriorityRulesAsync();
    }

    /// <summary>Repairs that run documented Windows commands (restart a service or device, renew network state, rebuild a cache).</summary>
    [ObservableProperty] private IReadOnlyList<QuickFixRow> _quickFixRows = QuickFixes.All.Select(f => new QuickFixRow(f, owner.FullView)).ToList();

    // The repairs with code or a card of their own, by the title keys of their cards.
    private const string ExplorerKey = "Quick_Explorer", IconCacheKey = "Quick_IconCache", SystemFilesKey = "Health_SystemFiles", UpdateRepairKey = "Repair_Title";

    internal RepairRow ExplorerRow { get; private set; } = new(ExplorerKey, owner.FullView);
    internal RepairRow IconCacheRow { get; private set; } = new(IconCacheKey, owner.FullView);
    public RepairRow SystemFilesRow { get; private set; } = new(SystemFilesKey, owner.FullView);
    public RepairRow UpdateRepairRow { get; private set; } = new(UpdateRepairKey, owner.FullView);

    /// <summary>In which order to use the buttons for the system files.</summary>
    public string SystemFilesHint => Loc.Instance[Owner.FullView ? "Health_SystemFilesHint" : "Health_SystemFilesPlainMore"];
    public string SfcText => Loc.Instance[Owner.FullView ? "Health_Sfc" : "Health_SfcPlain"];
    public string RestoreText => Loc.Instance[Owner.FullView ? "Health_DismRestore" : "Health_DismRestorePlain"];

    // The page shows the repairs in groups, from the mildest to the ones that ask for the most: start a part of Windows again,
    // repair Windows, set something back, restart into a menu. Those of the network have a tab of their own, in the order to try them.
    internal static readonly string[] NetworkFixes = ["Dns", "IpRenew", "Winsock", "TcpIpReset"];

    public IReadOnlyList<RepairRow> QuickRestartRows => [ExplorerRow, Fix("AudioRestart"), Fix("PrintRestart"), Fix("BluetoothRestart"), Fix("SearchRestart"), IconCacheRow, Fix("GraphicsRestart")];
    public IReadOnlyList<RepairRow> QuickRepairRows => [Fix("TimeSync"), Fix("DefenderUpdate"), Fix("RecoveryEnable"), Fix("DiskScan")];
    public IReadOnlyList<RepairRow> QuickResetRows => [Fix("PerfCounters"), Fix("WingetSourceReset")];
    public IEnumerable<QuickFixRow> QuickMenuRows => new[] { Fix("AdvancedStartup"), Fix(QuickFixes.BiosRestart) }.Where(r => !r.Fix.NeedsUefi || Bios.IsUefi != false);
    public IEnumerable<QuickFixRow> QuickNetworkRows => NetworkFixes.Select(Fix);

    private QuickFixRow Fix(string id) => QuickFixRows.Single(r => r.Fix.Id == id);

    /// <summary>A link or the search led to a repair that the simple view leaves out: it shows them until the view is changed.</summary>
    private bool _resetsWanted;

    /// <summary>The repairs that set something back show: in the full view, and once somebody was led to one of them.</summary>
    public bool ShowsResets => Owner.FullView || _resetsWanted;

    /// <summary>How many repairs the simple view leaves out here; null when it leaves out none.</summary>
    public string? MoreRepairsText => ShowsResets ? null : Loc.Instance.Format("Quick_MoreRepairs", QuickResetRows.Count + 1);

    /// <summary>Before the page is asked for a card by the title key of its entry in the search.</summary>
    internal void Reveal(string? titleKey)
    {
        if (ShowsResets || titleKey != UpdateRepairKey && QuickResetRows.All(r => r.Key != titleKey)) return;
        _resetsWanted = true;
        NotifyResets();
    }

    /// <summary>The simple and the full view have other words and another number of repairs.</summary>
    internal void ViewSwitched()
    {
        _resetsWanted = false;
        RebuildRepairs();
        NotifyResets();
    }

    private void NotifyResets()
    {
        OnPropertyChanged(nameof(ShowsResets));
        OnPropertyChanged(nameof(MoreRepairsText));
    }

    /// <summary>What the last scan says about the BIOS, for the restart into it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuickMenuRows))]
    private BiosFacts _bios = BiosFacts.Unknown;

    /// <summary>The restart into the BIOS, for the Overview and a result's details: the same question and outcome as here.</summary>
    internal Task RestartIntoBiosAsync() => RunQuickFixAsync(QuickFixRows.Single(r => r.Fix.Id == QuickFixes.BiosRestart));

    /// <summary>The question before a fix. The restart into the BIOS adds the recovery key, which Windows can ask for after a change there.</summary>
    private string ConfirmText(QuickFix fix)
    {
        var text = Loc.Instance[$"Quick_{fix.Id}Confirm"];
        return fix.Id == QuickFixes.BiosRestart && Bios.KeyNote.Length > 0 ? $"{text}{Environment.NewLine}{Environment.NewLine}{Bios.KeyNote}" : text;
    }

    partial void OnQuickFixRowsChanged(IReadOnlyList<QuickFixRow> value)
    {
        OnPropertyChanged(nameof(QuickNetworkRows));
        OnPropertyChanged(nameof(QuickRestartRows));
        OnPropertyChanged(nameof(QuickRepairRows));
        OnPropertyChanged(nameof(QuickResetRows));
        OnPropertyChanged(nameof(QuickMenuRows));
        OnPropertyChanged(nameof(SystemFilesRow));
        OnPropertyChanged(nameof(SystemFilesHint));
        OnPropertyChanged(nameof(SfcText));
        OnPropertyChanged(nameof(RestoreText));
        OnPropertyChanged(nameof(UpdateRepairRow));
        OnPropertyChanged(nameof(MoreRepairsText));
    }

    /// <summary>The Windows features and their states (WMI, or DISM through the context); tests give their own list.</summary>
    internal Func<IReadOnlyDictionary<string, string>> ReadFeatures { get; init; } = () => services.Elevation.IsElevated
        ? OptionalFeatureAction.ReadAllQuick(services.Context.Processes, services.Context.Registry)
        : OptionalFeatureAction.ReadAll(services.Context.Processes);

    protected override async Task LoadAsync()
    {
        RebuildTexts();
        await LoadPriorityRulesAsync();
        // Side by side: the features come from WMI in about 2 seconds while DISM lists the capabilities (about 3 seconds
        // in all instead of 10 one after the other). Without administrator rights DISM fails, as before, and the page
        // says so instead of listing features nobody can switch.
        var features = Task.Run(ReadFeatures);
        var capabilities = Task.Run(() => OptionalCapabilityAction.ReadAll(services.Context.Processes));
        _featureStates = (await features).Concat(await capabilities).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        ShowFeatures(_featureStates);
    }

    private Dictionary<string, string>? _featureStates;

    // A language switch builds the rows again without DISM (two lists that take seconds); the priority rules are a quick read.
    protected override async Task RelabelAsync()
    {
        if (_featureStates is null)
        {
            await LoadAsync();
            return;
        }
        RebuildTexts();
        ShowFeatures(_featureStates);
        await LoadPriorityRulesAsync();
    }

    private void ShowFeatures(Dictionary<string, string> states)
    {
        var lang = Lang;
        Features.Clear();
        foreach (var f in CatalogData.Current.Features.Features)
            if (states.TryGetValue(f.Name, out var s))
                Features.Add(new FeatureRow(f, s == "Enabled", lang, services, runner, on => states[f.Name] = on ? "Enabled" : "Disabled") { OwnChange = OwnChange });
        // DISM needs administrator rights to list features.
        FeaturesNote = Features.Count > 0 ? null : services.Elevation.IsElevated ? Loc.Instance["Feat_None"] : Loc.Instance["Feat_NeedsAdmin"];
    }

    // System files (SFC, DISM)

    private CancellationTokenSource? _toolCancel;

    /// <summary>The live output of sfc or DISM, with the exit code or "Stopped." at the end.</summary>
    [ObservableProperty] private string _toolOutput = "";

    /// <summary>sfc or DISM runs: the card shows Stop.</summary>
    [ObservableProperty] private bool _isToolRunning;

    /// <summary>
    /// Runs sfc or DISM as the page's work (<see cref="PageViewModel.IsWorking"/>), so the quick fixes wait while it runs
    /// and the System files buttons wait while a quick fix runs, as every card on the page does.
    /// </summary>
    /// <param name="fix">The repair's name in the history; null for a scan that repairs nothing.</param>
    private async Task RunToolAsync(Func<Optimizer.Core.Actions.IProcessRunner, IProgress<string>, CancellationToken, Task<int>> run, string title, string? fix)
    {
        _toolCancel = new CancellationTokenSource();
        var token = _toolCancel.Token;
        IsToolRunning = true;
        Services.WorkProgress.Scope? banner = null;
        // sfc and dism print how far they are; other lines (the phase) keep the last percentage.
        var output = new LiveOutput(text => ToolOutput = text, onLine: l =>
        {
            if (ToolProgress.Percent(l) is { } percent) banner?.Report(percent, l);
        });
        try
        {
            // SFC and DISM repair system files: no tweak, scan or update at the same time.
            await RunWorkAsync("system file repair", title, async work =>
            {
                banner = work;
                try
                {
                    var code = await run(ToolRunner, output.Progress, token);
                    if (fix is not null) await Task.Run(() => services.History.QuickFixRan(fix, code == 0));
                    output.Add(Loc.Instance.Format("Health_ExitCode", code));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    output.End(Loc.Instance["Health_Stopped"]);
                }
            }, _toolCancel, duration: Durations.Servicing);
        }
        finally
        {
            IsToolRunning = false;
            _toolCancel.Dispose();
            _toolCancel = null;
        }
    }

    [RelayCommand] private Task SfcAsync() => RunToolAsync(SystemRepair.ScanNowAsync, Loc.Instance["Work_Sfc"], OtherFixes.Sfc);
    [RelayCommand] private Task DismScanAsync() => RunToolAsync(SystemRepair.ScanHealthAsync, Loc.Instance["Work_DismScan"], null);
    [RelayCommand] private Task DismRestoreAsync() => RunToolAsync(SystemRepair.RestoreHealthAsync, Loc.Instance["Work_DismRestore"], OtherFixes.DismRestore);
    [RelayCommand] private void StopTool() => _toolCancel?.Cancel();

    [RelayCommand]
    private async Task RepairUpdateAsync()
    {
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance["Repair_Title"], Loc.Instance["Repair_Text"], Loc.Instance["Repair_Run"])) return;
        RepairSteps.Clear();
        var lang = Lang;
        var progress = new Progress<RepairStep>(s => RepairSteps.Add(new StepRow(Labels.Current.Get(lang, s.Key), s.Ok, s.Detail)));
        await RunWorkAsync("windows update repair", async () =>
        {
            var steps = await Task.Run(() => UpdateRepair.Run(services.Context.Processes, services.Context.Services, progress));
            var ok = steps.All(s => s.Ok);
            await Task.Run(() => services.History.QuickFixRan(OtherFixes.UpdateRepair, ok));
            Owner.ShowResult(ok ? Loc.Instance["Repair_Done"] : Loc.Instance["Repair_Partial"], ok ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
        });
    }

    /// <summary>False when it did not run (refused, or its question answered with no) or failed; so is the icon cache's.</summary>
    private async Task<bool> ExplorerAgainAsync()
    {
        if (RefusedAsBusy()) return false;
        if (!dialogs.Ask(Loc.Instance["Quick_ExplorerTitle"], Loc.Instance["Quick_ExplorerText"], Loc.Instance["Quick_Explorer"])) return false;
        var worked = false;
        await RunWorkAsync("restart explorer", async () => worked = await RestartExplorerCoreAsync(OtherFixes.Explorer, null, Loc.Instance["Quick_ExplorerRestarted"]));
        return worked;
    }

    /// <summary>
    /// Rebuilds the icon cache: Explorer ends, the signed-in user's icon cache files are deleted (Explorer's
    /// iconcache_*.db, which Windows 10 and 11 use, and the older IconCache.db), Explorer starts again and builds new ones.
    /// </summary>
    private async Task<bool> IconsAgainAsync()
    {
        if (services.ProfilePath is not { Length: > 0 } profile)
        {
            Owner.ShowResult(Loc.Instance["Quick_IconCacheNoProfile"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            return false;
        }
        if (RefusedAsBusy()) return false;
        if (!dialogs.Ask(Loc.Instance["Quick_IconCache"], Loc.Instance["Quick_IconCacheConfirm"], Loc.Instance["Quick_IconCacheAction"])) return false;
        var local = Path.Combine(profile, "AppData", "Local");
        var worked = false;
        await RunWorkAsync("reset icon cache", async () => worked = await RestartExplorerCoreAsync(OtherFixes.IconCache, () =>
        {
            // The user's own folder: each file is deleted only through a handle that resolves to that very file (no link
            // swapped in). One still open in another program stays and is named in the result, the others go.
            var (_, skipped) = IconCache.Delete(local);
            return skipped == 0 ? null : (Loc.Instance["Quick_IconCacheDone"] + " " + Loc.Instance.Format("Quick_IconCacheSkipped", skipped), Wpf.Ui.Controls.InfoBarSeverity.Warning);
        }, Loc.Instance["Quick_IconCacheDone"]));
        return worked;
    }

    /// <param name="whileStopped">
    /// Runs after Explorer ended and before it starts again; an exception is shown and Explorer still starts. What it
    /// returns, if anything, replaces <paramref name="done"/> as the result.
    /// </param>
    private async Task<bool> RestartExplorerCoreAsync(string fix, Func<(string Text, Wpf.Ui.Controls.InfoBarSeverity Severity)?>? whileStopped, string done)
    {
        // Only Explorer of this session: the elevated taskkill would otherwise end it for every signed-in user, and it is
        // started again only for this one.
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        await Task.Run(() => services.Context.Processes.Run("taskkill.exe", $"/f /im explorer.exe /fi \"SESSION eq {session}\""));
        await Task.Delay(1000);
        string? failure = null;
        (string Text, Wpf.Ui.Controls.InfoBarSeverity Severity)? result = null;
        if (whileStopped is not null)
        {
            try
            {
                result = await Task.Run(whileStopped);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failure = ex.Message;
            }
        }
        // Explorer must run as the signed-in user, never elevated.
        var path = DeElevatedLauncher.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), null, services.Elevation);
        await Task.Run(() => services.History.QuickFixRan(fix, failure is null));
        if (path == DeElevatedLauncher.Path.Failed) Owner.ShowResult(Loc.Instance["Quick_ExplorerManual"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
        else if (failure is not null) Owner.ShowResult(Loc.Instance.Format("Result_Error", failure), Wpf.Ui.Controls.InfoBarSeverity.Error);
        else if (result is { } r) Owner.ShowResult(r.Text, r.Severity);
        else Owner.ShowResult(done, Wpf.Ui.Controls.InfoBarSeverity.Success);
        return failure is null && path != DeElevatedLauncher.Path.Failed;
    }

    [RelayCommand]
    private Task RunQuickFixAsync(RepairRow row) => RunRepairAsync(row.Key);

    /// <summary>False when it did not run (refused, or its question answered with no) or failed.</summary>
    private async Task<bool> RunFixAsync(QuickFixRow row)
    {
        var fix = row.Fix;
        // A fix that asks first says "another change is running" before its question, not after the answer.
        if (fix.Confirm && (RefusedAsBusy() || !dialogs.Ask(row.Title, ConfirmText(fix), row.ActionText))) return false;
        row.Output = null;
        var worked = false;
        await RunWorkAsync($"quick fix {fix.Id}", async () =>
        {
            var (ok, output, noWinget) = await Task.Run(() => QuickFixes.Run(services.Context.Processes, fix));
            // App Installer missing: the same sentence as on Install and update, in the user's language.
            if (noWinget)
            {
                Owner.ShowResult(Loc.Instance["Apps_NoWinget"], Wpf.Ui.Controls.InfoBarSeverity.Error);
                return;
            }
            worked = ok;
            await Task.Run(() => services.History.QuickFixRan(fix.Id, ok));
            // A board that Windows cannot ask: its key at the start opens the BIOS all the same.
            if (!ok && fix.Id == QuickFixes.BiosRestart) output = $"{output.Trim()} {Bios.OpenKey}".Trim();
            // An update that Windows installs at this moment (Defender's own among them): say that, not its error code.
            if (!ok && output.Contains(QuickFixes.InstallRunning, StringComparison.OrdinalIgnoreCase)) output = Loc.Instance["Quick_InstallRunning"];
            ShowQuickResult(ok, Loc.Instance[$"Quick_{fix.Id}Done"], output);
            // A report worth reading (chkdsk, reagentc) stays in the card that ran it; the result bar closes by itself.
            // Another view or language made new cards meanwhile: the one that is there now.
            if (ok && fix.ShowOutput) Fix(fix.Id).Output = string.Join("\n", output.Trim().Split('\n').Select(l => l.TrimEnd()).TakeLast(8));
        }, slow: fix.TakesMinutes);
        return worked;
    }

    /// <summary>A repair by its id, for the connection check on the tab Network: the same question and outcome as from its card.</summary>
    internal Task<bool> RunFixAsync(string id) => RunFixAsync(Fix(id));

    /// <summary>The start of the title key of a repair with a card like all others.</summary>
    private const string FixKey = "Quick_";

    /// <summary>Whether a card is a repair, by its title key; the two with a card of their own are not quick fixes.</summary>
    internal static bool IsRepair(string titleKey) => titleKey.StartsWith(FixKey, StringComparison.Ordinal) || titleKey is SystemFilesKey or UpdateRepairKey;

    /// <summary>A repair by the title key of its card, for a symptom's list: the same question and outcome as from the card.</summary>
    internal Task<bool> RunRepairAsync(string titleKey) => titleKey switch
    {
        ExplorerKey => ExplorerAgainAsync(),
        IconCacheKey => IconsAgainAsync(),
        _ => RunFixAsync(titleKey[FixKey.Length..]),
    };

    /// <summary>
    /// The outcome of a quick fix goes to the result bar at the bottom of the window: the cards sit high up on a long
    /// page, so a line below the last card would be out of view.
    /// </summary>
    private void ShowQuickResult(bool ok, string done, string output) =>
        Owner.ShowResult(ok ? done : Loc.Instance.Format("Result_Error", output.Trim()),
            ok ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Error);
}

/// <summary>What the scan knows about the BIOS.</summary>
/// <param name="IsUefi">Null before the first scan and when it could not be read.</param>
/// <param name="OpenKey">"Press Del or F2 during the start to open the BIOS."; empty where no manual names the key.</param>
/// <param name="KeyNote">What to do about the recovery key of an encrypted drive; empty for another one.</param>
public sealed record BiosFacts(bool? IsUefi, string OpenKey, string KeyNote)
{
    public static readonly BiosFacts Unknown = new(null, "", "");
}

/// <summary>A start priority rule found in Image File Execution Options.</summary>
public sealed record PriorityRow(PriorityRule Rule, string CpuText, string? IoText)
{
    public string Exe => Rule.Exe;
    public string Details => IoText is null ? CpuText : CpuText.Length == 0 ? IoText : $"{CpuText}, {IoText}";

    /// <summary>Undocumented value and Anti-cheat, as on the tweak rows and in the confirmation.</summary>
    public IReadOnlyList<Badge> Badges { get; init; } = [];

    /// <summary>What a screen reader says for the row's Remove button.</summary>
    public string RemoveLabel => Loc.Instance.Format("Prio_RemoveName", Exe);
}

/// <summary>A repair on its card, in the words of the view (<see cref="RepairText"/>).</summary>
/// <param name="key">The title key of its card, which the search and the lists of the symptoms know it by.</param>
/// <param name="full">The technical words of the full view instead of the everyday ones.</param>
public partial class RepairRow(string key, bool full) : ObservableObject
{
    public string Key { get; } = key;
    public string Title { get; } = RepairText.Title(key, full);
    public string Hint { get; } = RepairText.Hint(key, full);

    /// <summary>The button names what it does ("Renew", "Restart") instead of a generic "Run".</summary>
    public string ActionText { get; } = RepairText.Action(key, full);

    /// <summary>How long it takes and what it does to open programs.</summary>
    public string EffectText { get; } = RepairText.Effect(key) ?? "";

    public virtual bool NeedsRestart => false;

    /// <summary>Restarts the PC right away (Advanced startup): its own tag, not "Restart needed".</summary>
    public virtual bool RestartsNow => false;

    public SymbolRegular Icon => Key switch
    {
        "Quick_Explorer" => SymbolRegular.WindowApps24,
        "Quick_AudioRestart" => SymbolRegular.Speaker224,
        "Quick_PrintRestart" => SymbolRegular.Print24,
        "Quick_BluetoothRestart" => SymbolRegular.Bluetooth24,
        "Quick_SearchRestart" => SymbolRegular.Search24,
        "Quick_IconCache" => SymbolRegular.ImageMultiple24,
        "Quick_GraphicsRestart" => SymbolRegular.Desktop24,
        "Quick_TimeSync" => SymbolRegular.Clock24,
        "Quick_DefenderUpdate" => SymbolRegular.ShieldCheckmark24,
        "Quick_DiskScan" => SymbolRegular.Storage24,
        "Quick_PerfCounters" => SymbolRegular.Gauge24,
        "Quick_WingetSourceReset" => SymbolRegular.AppsList24,
        "Quick_AdvancedStartup" => SymbolRegular.Power24,
        "Quick_BiosRestart" => SymbolRegular.DeveloperBoard24,
        "Quick_Dns" => SymbolRegular.GlobeSearch24,
        "Quick_IpRenew" => SymbolRegular.Router24,
        "Quick_Winsock" or "Quick_TcpIpReset" => SymbolRegular.PlugConnected24,
        _ => SymbolRegular.Wrench24,
    };

    /// <summary>The last lines of the tool's report (chkdsk, reagentc), shown in the card that ran it.</summary>
    [ObservableProperty] private string? _output;

    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>A repair that is a documented command of Windows (<see cref="QuickFixes"/>).</summary>
public sealed class QuickFixRow(QuickFix fix, bool full = true) : RepairRow($"Quick_{fix.Id}", full)
{
    public QuickFix Fix { get; } = fix;
    public override bool NeedsRestart => Fix.NeedsRestart;
    public override bool RestartsNow => Fix.RestartsNow;
}
