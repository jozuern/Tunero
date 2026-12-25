using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using Optimizer.Core.Updates;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IPageHost
{
    private readonly CatalogData _catalog = CatalogData.Current;
    private readonly AppSettings _settings;
    private readonly AppServices _services;
    private readonly IDialogs _dialogs;
    private readonly WindowSystem _system;

    /// <summary>The scan and plan state: the last scan's results, the profile in use and the plan (<see cref="ScanState"/>).</summary>
    private readonly ScanState _state;

    private readonly SetupDecision _setup;

    /// <summary>False for a developer run, which only looks and records nothing.</summary>
    private readonly bool _recordsScans;

    /// <param name="system">What else the window takes from this PC: <see cref="WindowSystem.ForThisPc"/> in the app, fakes in tests.</param>
    /// <param name="recordScans">False for a run of a developer switch (a screenshot, --perf, --smoke): its scans are no visit.</param>
    internal MainViewModel(AppSettings settings, AppServices services, IDialogs dialogs, WindowSystem system, bool recordScans = true)
    {
        _settings = settings;
        _services = services;
        _dialogs = dialogs;
        _system = system;
        _recordsScans = recordScans;
        _state = new ScanState(_catalog, settings, settings.Save, system.Scan, () => ChangeGate.Instance.Busy, system.Now,
            visits: recordScans ? new VisitState(services.History, settings, settings.Save) : null)
        {
            AfterScan = RefreshChangesStateAsync,
        };
        _state.Updated += OnScanUpdated;
        _state.Probed += probe => ScanStatus = Loc.Instance.Format("Scan_Probe", probe);
        _expertMode = settings.ExpertMode;
        _checkForUpdates = settings.CheckForUpdates;
        Runner = new ChangeRunner(services, dialogs, () => _state.Facts, () => ExpertMode) { ScanInProgress = () => ScanInProgress };
        Install = system.Install;
        Updates = new UpdateService(Install, dialogs, this, system.Launch, system.CheckRelease, system.Update);
        _setup = new SetupDecision(Install, settings, system.Setup);
        Updates.StateChanged += (_, _) => OnUpdateStateChanged();
        Uninstalls = new UninstallService(Install, dialogs, this, Updates, () => services.Store.CountForUninstall(ElevationInfo.AccountName),
            note => Runner.UndoAllAsync(confirm: false, incompleteNote: note), () => StartMenuFolder, DataPaths.Root, system.Launch,
            InstalledCopyOf(Install.ExePath, services.Context.Registry), system.PawnIoInstalled, system.OtherCopyRuns);
        Runner.Status += (_, result) => ShowResult(result.Text, result.Severity);
        Runner.Changed += async (_, t) => await OnChangedAsync(t);
        Runner.Changed += (_, _) => RefreshReapply();
        ChangeGate.Instance.PropertyChanged += OnGateChanged;

        Games = new GamesViewModel(this, services, dialogs)
        {
            Settings = settings,
            SaveSettings = settings.Save,
            Measure = (exe, title) => MeasureGameAsync(exe, title).Forget("measure a game"),
            FindLimit = (exe, title) => FindLimitAsync(exe, title).Forget("what limits a game"),
            OpenPriority = OpenPriorityRule,
        };
        Network = new NetworkViewModel(this, services)
        {
            RunFix = id => Tools!.RunFixAsync(id),
            OpenSettings = OpenSettingsPage,
        };
        PowerSleep = new PowerSleepViewModel(this, services);
        Debloat = new DebloatViewModel(this, services, dialogs);
        Cleanup = new CleanupViewModel(this, services, dialogs)
        {
            Settings = settings,
            SaveSettings = settings.Save,
            OpenPrograms = () =>
            {
                Programs!.ProgramSort = "size";
                DebloatTab = 1;
                CurrentPage = Page.Debloat;
            },
            OpenStorage = () => CurrentPage = Page.Storage,
        };
        Storage = new StorageViewModel(this, services, dialogs) { KeepAnalyses = recordScans };
        Startup = new StartupViewModel(this, services, Runner);
        ServicesPage = new ServicesViewModel(this, services, Runner);
        Programs = new ProgramsViewModel(this, services, dialogs);
        Apps = new AppsViewModel(this, services, dialogs, programsPage: Programs) { UsageGoal = () => _state.Usage.Goal };
        Tools = new ToolsViewModel(this, services, Runner, dialogs);
        InstallMedia = new InstallMediaViewModel(this, dialogs, system.MediaCatalog, system.MediaBuild,
            system.Media(new MediaWindow(() => _state.Usage.Id, () => _settings.Theme, path => ShowInExplorerCommand.Execute(path))), system.CleanMediaLeftovers);
        Changes = new ChangesViewModel(this, services, dialogs, system);
        Health = new HealthViewModel(this) { Results = HealthRows, History = () => services.History.Read(), ScanFailed = () => ScanFailed };
        Performance = new PerformanceViewModel(this, dialogs, OpenPriorityRule)
        {
            AppInstalled = id => Apps.InstalledElsewhere([id]),
            PawnIoInstalled = system.PawnIoInstalled,
            Benchmark = new BenchmarkViewModel(this, dialogs)
            {
                Settings = settings,
                SaveSettings = settings.Save,
                Share = saved => ShowReportAsync(ReportForm.Picture, saved).Forget("picture of a benchmark"),
            },
            OpenCheck = id => OpenFinding(Page.Overview, id),
        };
        Pages = Views.PageRegistry.All.SelectMany(p => p.ViewModels(this)).Distinct().ToList();
        _virusTotalConfigured = !string.IsNullOrEmpty(settings.VirusTotalKey);
        Loc.Instance.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>Tools, Program start priorities, with this program filled in: from Live readings and from a game's row.</summary>
    private void OpenPriorityRule(string exe)
    {
        Tools.PrefillPriorityRule(exe);
        ToolsTab = ToolsViewModel.TabPriorities;
        CurrentPage = Page.Tools;
    }

    /// <summary>From a game's row: Performance with the game picked for the benchmark.</summary>
    private async Task MeasureGameAsync(string exe, string title)
    {
        CurrentPage = Page.Performance;
        await Performance.EnsureLoadedAsync();
        await Performance.Benchmark.ChooseGameAsync(exe, title);
    }

    /// <summary>From a game's row: Performance with the game picked for "What limits my game".</summary>
    private async Task FindLimitAsync(string exe, string title)
    {
        CurrentPage = Page.Performance;
        await Performance.EnsureLoadedAsync();
        await Performance.PlayCheck.ChooseGameAsync(exe, title);
    }

    private void OnGateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Results that went out of date while a change or an update ran were left for its end.
        if (e.PropertyName is nameof(ChangeGate.Busy) or nameof(ChangeGate.Updating)) RefreshStaleResults();
        if (e.PropertyName != nameof(ChangeGate.CanChange)) return;
        OnPropertyChanged(nameof(CanChange));
        foreach (var command in new CommunityToolkit.Mvvm.Input.IRelayCommand[]
                 {
                     RunActionCommand, RunRowActionCommand, ApplyRecommendedCommand, ApplyTweakGroupCommand, SetWindowsDefaultCommand, TurnOnPickedCommand, UndoPickedCommand, SetBackPickedCommand, UndoAllCommand, UndoRecordCommand, ReapplyRecordCommand, RestartWindowsCommand,
                     ReapplyDriftCommand, EnableRestorePointsCommand, ScanCommand, UpdateNowCommand, ImportChangesCommand, CopyToNewAccountsCommand, UninstallCommand,
                 })
            command.NotifyCanExecuteChanged();
        Changes.GateChanged();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        Changes.Relabel();
        Rebuild();
        // Facts hold numbers in the format of the language the checks ran in: they run again in the new one.
        _state.ReevaluateForLanguageAsync().Forget("findings in the new language");
        OnPropertyChanged(nameof(ReapplyHint));
        OnPropertyChanged(nameof(PassOnSteps));
        OnPropertyChanged(nameof(StartMenuHint));
        // The setup screen is built once, with the window: its two computed texts follow the language here.
        OnPropertyChanged(nameof(SetupLocationText));
        OnPropertyChanged(nameof(SetupProgramFilesHint));
        // Rebuild relabels the rows of Games and the DNS choice; every other page relabels its own rows.
        foreach (var page in Pages)
            if (page != Games && page != Network) page.OnLanguageChanged();
    }

    /// <summary>
    /// Lets go of what lives as long as the process (the language, the change gate). The app's one window never needs it; a
    /// test's window would go on reacting to the tests after it.
    /// </summary>
    internal void Release()
    {
        Loc.Instance.LanguageChanged -= OnLanguageChanged;
        ChangeGate.Instance.PropertyChanged -= OnGateChanged;
    }

    /// <summary>Every page view model with data of its own (<see cref="Views.PageInfo.ViewModels"/>).</summary>
    public IReadOnlyList<PageViewModel> Pages { get; }

    /// <summary>
    /// After the first scan, the pages that read slow data of their own (<see cref="Views.PageInfo.Preload"/>: startup
    /// entries, services, programs and drivers, AppX packages, folder sizes) load it in the background, each starting when
    /// the window is idle, so they open with their rows instead of a loading state. Their reads overlap: most of the time is
    /// spent waiting for Windows (WMI, PowerShell, the folders, signatures of files that changed since the last session), and
    /// one after another they took about 5 seconds. Everything here only reads; a page the user opens meanwhile joins its load.
    /// </summary>
    public async Task PreloadPagesAsync()
    {
        var loads = new List<Task>();
        foreach (var page in Views.PageRegistry.Ahead.Select(p => p.Preload?.Invoke(this)).OfType<PageViewModel>())
        {
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            loads.Add(page.EnsureLoadedAsync());
        }
        await Task.WhenAll(loads);
        // The first key press on the Tweaks page would build the search index on the window's thread.
        await Task.Run(() => _services.Search.TweakIds("index"));
    }

    public AppServices Services => _services;
    public ChangeRunner Runner { get; }
    public GamesViewModel Games { get; }
    public PerformanceViewModel Performance { get; }

    /// <summary>The DNS servers and the DNS test: Tools, tab Network.</summary>
    public NetworkViewModel Network { get; }

    /// <summary>The screen, sleep, power button and lid settings: Tools, tab Power and sleep.</summary>
    public PowerSleepViewModel PowerSleep { get; }
    public DebloatViewModel Debloat { get; }
    public CleanupViewModel Cleanup { get; }
    public StorageViewModel Storage { get; }
    public StartupViewModel Startup { get; }
    public ServicesViewModel ServicesPage { get; }
    public AppsViewModel Apps { get; }

    /// <summary>Remove apps, Installed programs; Install &amp; update reads the installed state of its list from it.</summary>
    public ProgramsViewModel Programs { get; }
    public ToolsViewModel Tools { get; }
    public InstallMediaViewModel InstallMedia { get; }
    public HealthViewModel Health { get; }
    public ChangesViewModel Changes { get; }

    [ObservableProperty] private Page _currentPage = Page.Overview;
    [ObservableProperty] private bool _isScanning;

    /// <summary>The last scan stopped with an error: the verdict says so instead of "the scan is reading this PC".</summary>
    [ObservableProperty] private bool _scanFailed;
    [ObservableProperty] private string _scanStatus = "";
    [ObservableProperty] private HardwareProfile? _profile;
    [ObservableProperty] private int _score;
    [ObservableProperty] private string _lastScanText = "";
    [ObservableProperty] private string _headline = "";

    /// <summary>The Overview's verdict: one sentence on what holds this PC back (the problems listed right under it).</summary>
    [ObservableProperty] private string _verdict = "";

    /// <summary>The problems in the Overview's two lists; Game access is not counted.</summary>
    private int _problems;

    /// <summary>
    /// The verdict names the settings against the profile and they come right under it: the section moves up from the
    /// page end, and the other results follow under a heading of their own.
    /// </summary>
    [ObservableProperty] private bool _againstFirst;

    /// <summary>The profile card: why this profile was suggested (when it is the active one) and that switching is harmless.</summary>
    [ObservableProperty] private string _profileWhyText = "";

    /// <summary>The legend of the rating marks, shown under a list when one of its rows has a mark (null: none has).</summary>
    [ObservableProperty] private string? _findingsLegend;
    [ObservableProperty] private string? _advisorLegend;

    /// <summary>The legend inside the Recommended card, when no result above is rated (then <see cref="FindingsLegend"/> says it).</summary>
    [ObservableProperty] private string? _recommendationsLegend;

    private void UpdateVerdict() =>
        Verdict = VerdictText(_problems, AgainstProfile.Count, _state.Plan.Items.Count, ProfileName(_state.Usage));

    /// <summary>
    /// The verdict: the problems listed under it, or without any, whether recommended changes can still help. The score
    /// counts only problems, so "100 of 100" and two recommended changes are both true; a sentence that said only "nothing
    /// holds this PC back" next to the recommendations read as a contradiction. A setting that works against the profile
    /// (listed right under the verdict with a warning) comes next: it costs what the profile is for, so the sentence does
    /// not open with "no problems" either.
    /// </summary>
    internal static string VerdictText(int problems, int against, int planItems, string profile) => problems switch
    {
        0 when against == 1 => Loc.Instance.Format("Dash_VerdictNoneOneAgainst", profile),
        0 when against > 1 => Loc.Instance.Format("Dash_VerdictNoneAgainst", profile, against),
        0 when planItems == 1 => Loc.Instance["Dash_VerdictNoneOneChange"],
        0 when planItems > 1 => Loc.Instance.Format("Dash_VerdictNoneChanges", planItems),
        0 => Loc.Instance["Dash_VerdictNone"],
        1 => Loc.Instance["Dash_VerdictOne"],
        _ => Loc.Instance.Format("Dash_VerdictMany", problems),
    };

    /// <summary>
    /// The empty Recommended card: "set up well" only when nothing else on the Overview says otherwise
    /// (no problem, nothing against the profile, nothing that needs something first); else the neutral line.
    /// </summary>
    internal static string RecommendationsEmptyKey(int excluded, int against, int problems) =>
        excluded > 0 ? "Rec_EmptyButExcluded" : against > 0 || problems > 0 ? "Rec_Empty" : "Rec_AllSet";

    /// <summary>
    /// The profile card's second line: why the suggested profile fits this PC (ProfileWhy_&lt;id&gt;, only while it is
    /// the active one) and that switching changes nothing on the PC.
    /// </summary>
    /// <param name="desktop">Office is suggested for laptops and for desktops, each for a reason of its own.</param>
    internal static string ProfileWhy(string activeId, string? suggestedId, bool desktop = false) =>
        activeId == suggestedId
            ? $"{Loc.Instance[activeId == "office" && desktop ? "ProfileWhy_officeDesktop" : $"ProfileWhy_{activeId}"]} {Loc.Instance["Profile_Harmless"]}"
            : Loc.Instance["Profile_Harmless"];

    /// <summary>The readiness score and the passed checks, one quiet line under the verdict.</summary>
    [ObservableProperty] private string _readinessLine = "";


    /// <summary>
    /// "Recommended changes for this PC: 5": the way from the verdict to the list with the Apply recommended button, which
    /// stands below the results and the profile. Null with nothing to apply in one click.
    /// </summary>
    [ObservableProperty] private string? _recommendedLinkText;
    [ObservableProperty] private bool _showPassed;
    [ObservableProperty] private InspectorItem? _selectedItem;
    [ObservableProperty] private FindingItemViewModel? _gameAccess;
    [ObservableProperty] private bool _onlyRecommended;
    /// <summary>Tweaks page: words in the title or summary (or the tweak id). Not saved.</summary>
    [ObservableProperty] private string _tweakSearch = "";
    [ObservableProperty] private bool _expertMode;
    [ObservableProperty] private bool _checkForUpdates;
    [ObservableProperty] private string _restorePointText = "";
    [ObservableProperty] private bool _canEnableRestorePoints;

    /// <summary>The safety net card's icon follows the state: a check only when System Protection is known to be on.</summary>
    [ObservableProperty] private SymbolRegular _restorePointIcon = SymbolRegular.Shield24;
    [ObservableProperty] private string _tweaksSummary = "";

    /// <summary>"Risky changes hidden: 3", next to the Tweaks page's link to Expert mode; null when the filters hide none.</summary>
    [ObservableProperty] private string? _tweaksExpertLink;
    [ObservableProperty] private string? _resultText;

    /// <summary>The result is about a change: the bar offers the way to the Changes page.</summary>
    [ObservableProperty] private bool _resultShowsChanges;

    /// <summary>The result says a new version is out: the bar offers the update (<see cref="ResultUpdateText"/>).</summary>
    [ObservableProperty] private bool _resultShowsUpdate;
    [ObservableProperty] private string? _resultUpdateText;

    /// <summary>Counts in the navigation (null = no badge).</summary>
    [ObservableProperty] private string? _overviewBadge;

    /// <summary>A new version is available: Settings, where the update is, carries a badge on every page.</summary>
    [ObservableProperty] private string? _settingsBadge;

    [RelayCommand]
    private void OpenChanges()
    {
        ResultOpen = false;
        ChangesTab = ChangesViewModel.TabActive;
        CurrentPage = Page.Changes;
    }

    /// <summary>The button of the banner about changes that wait for a restart.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private void RestartWindows()
    {
        if (!_dialogs.Ask(Loc.Instance["Restart_Title"], Loc.Instance["Restart_Text"], Loc.Instance["Restart_Now"])) return;
        try
        {
            Log.Info("ui", "restart asked for");
            _system.Restart();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException)
        {
            Log.Error("ui", "the restart did not start", ex);
            ShowResult(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
        }
    }
    [ObservableProperty] private bool _resultOpen;
    [ObservableProperty] private string _recommendedButtonText = "";
    [ObservableProperty] private bool _hasRecommendations;
    [ObservableProperty] private string _recommendationsEmptyText = "";

    /// <summary>
    /// Under the empty Recommended card: how many changes Tunero made and where to undo them. After Apply recommended the
    /// card said only "Nothing to recommend", and the page looked as if the click had done nothing.
    /// </summary>
    [ObservableProperty] private string? _recommendationsAppliedText;

    /// <summary>
    /// The Overview's way to the pages that free space and shorten the start, with what the scan found. People who come
    /// because the PC is full or slow found no word about either on the page they start on.
    /// </summary>
    [ObservableProperty] private string _cleanupCardText = "";

    [ObservableProperty] private string _startupCardText = "";
    [ObservableProperty] private bool _virusTotalConfigured;
    [ObservableProperty] private ProfileOption? _selectedProfile;
    [ObservableProperty] private bool _onlyProfile = true;
    [ObservableProperty] private string _profileDescription = "";
    [ObservableProperty] private string? _suggestedProfileText;
    [ObservableProperty] private string _scoreHint = "";
    [ObservableProperty] private string? _hiddenFindingsText;
    [ObservableProperty] private string _recommendationsIntro = "";
    [ObservableProperty] private bool _hasAgainst;
    [ObservableProperty] private string _againstTitle = "";

    /// <summary>The line under the works-against title: what the settings do, and only the buttons their rows show.</summary>
    [ObservableProperty] private string _againstHint = "";

    public ObservableCollection<ProfileOption> ProfileOptions { get; } = [];
    public ObservableCollection<AgainstLine> AgainstProfile { get; } = [];

    /// <summary>Developer switch --profile: use this profile for the session without saving it.</summary>
    public string? ProfileOverride
    {
        get => _state.ProfileOverride;
        set => _state.ProfileOverride = value;
    }

    public ObservableCollection<FindingItemViewModel> Findings { get; } = [];

    /// <summary>The Overview's second list: what Tunero cannot change itself (<see cref="FindingKind.Advisor"/>).</summary>
    public ObservableCollection<FindingItemViewModel> AdvisorItems { get; } = [];

    /// <summary>Every tweak that passes the filters, also those in closed groups (selection, details pane).</summary>
    public ObservableCollection<TweakItemViewModel> Tweaks { get; } = [];

    /// <summary>What the Tweaks page lists: each group's heading, followed by its tweaks when the group is open.</summary>
    public ObservableCollection<object> TweakRows { get; } = [];
    public ObservableCollection<LogLine> ChangeLog { get; } = [];
    public ObservableCollection<Banner> Banners { get; } = [];
    public ObservableCollection<HwSection> HardwareSections { get; } = [];
    public ObservableCollection<HwTile> HardwareTiles { get; } = [];

    public ObservableCollection<RecommendationLine> Recommendations { get; } = [];
    public ObservableCollection<RecommendationLine> RecommendationsExcluded { get; } = [];

    public Facts Facts => _state.Facts;
    public IReadOnlyList<TweakStatus> DeviceStates => _state.DeviceStates;

    /// <summary>Neither list of the Overview has a row: every check passed, and passed ones are hidden.</summary>
    public bool FindingsEmpty => Profile is not null && Findings.Count == 0 && AdvisorItems.Count == 0;

    /// <summary>Tweaks page: the search, the view or the impact filter leave nothing (not while the first scan runs).</summary>
    public bool TweaksNoMatch => Profile is not null && Tweaks.Count == 0;

    /// <summary>
    /// The line over the Overview's second list: how many checks there are and how they came out, since the list itself
    /// hides the passed ones. Null without a result: then the page has no second list.
    /// </summary>
    [ObservableProperty] private string? _advisorSummary;

    private void BuildAdvisorSummary()
    {
        // Checks that do not apply to this PC (no such hardware) are not counted as checked.
        var all = _state.ProfiledFindings.Where(f => f.Kind == FindingKind.Advisor && f.Status != FindingStatus.Unsupported).ToList();
        if (Profile is null || all.Count == 0)
        {
            AdvisorSummary = null;
            return;
        }
        var problems = all.Count(f => f.IsProblem);
        var passed = all.Count(f => f.Status == FindingStatus.Ok);
        var unknown = all.Count(f => f.Status == FindingStatus.Unknown);
        var notes = all.Count(f => f.Status == FindingStatus.Info);
        // "9 checked: 1 with a problem, 7 passed, 1 could not be checked", parts of zero left out (like the counts on the
        // Tweaks page)
        var parts = new[]
        {
            (Count: problems, Key: "Advisor_CountProblems"),
            (Count: passed, Key: "Advisor_CountPassed"),
            (Count: unknown, Key: "Advisor_CountUnknown"),
            (Count: notes, Key: "Advisor_CountNotes"),
        }.Where(x => x.Count > 0).Select(x => Loc.Instance.Format(x.Key, x.Count)).ToList();
        var checkedText = Loc.Instance.Format("Advisor_SummaryCounts", all.Count);
        AdvisorSummary = parts.Count == 0 ? checkedText : $"{checkedText}: {string.Join(", ", parts)}";
    }

    public bool ChangeLogEmpty => ChangeLog.Count == 0;
    public bool IsElevated => _services.Elevation.IsElevated;

    public string Version => AppInfo.Text;
    public string AboutText => Loc.Instance.Format("About_Text", Version);
    public string LogFile => Log.CurrentFile ?? Log.Directory;
    public string DataFolder => AppServices.DataFolder;

    /// <summary>Where the original values are kept (one file per tweak), shown on Changes next to System Protection.</summary>
    public string BackupFolder => _services.Store.BackupFolder;
    public string? VirusTotalKey => Optimizer.Core.Startup.Dpapi.Unprotect(_settings.VirusTotalKey);

    /// <summary>
    /// "Show passed checks" on the Overview: only its two lists change. The Tweaks page has its
    /// own view for what does not apply (<see cref="TweakView.Everything"/>), so its list and view stay as they are.
    /// </summary>
    partial void OnShowPassedChanged(bool value) => RebuildFindings();

    partial void OnOnlyRecommendedChanged(bool value)
    {
        // Set directly only by the --perf run (the view sets the field): the Changed and Everything views no longer hold.
        if (value) (_onlyChanged, _tweaksShowAll, _onlyDifferent, _onlyOutside) = (false, false, false, false);
        OnPropertyChanged(nameof(TweakViewMode));
        RefillTweaks();
    }

    partial void OnTweakSearchChanged(string value)
    {
        RefillTweaks();
        AnnounceTweakCount();
    }

    /// <summary>After a search or filter on the Tweaks page: the new count, which only the eye saw change.</summary>
    private void AnnounceTweakCount() => _system.Say(TweaksNoMatch ? Loc.Instance["List_NoMatch"] : TweaksSummary);

    partial void OnOnlyProfileChanged(bool value)
    {
        // Nothing sets it directly today (the view sets the field); kept so a direct set keeps the views consistent.
        if (value) (_onlyChanged, _tweaksShowAll, _onlyDifferent, _onlyOutside) = (false, false, false, false);
        OnPropertyChanged(nameof(TweakViewMode));
        RefillTweaks();
    }

    /// <summary>A filter or the search changed: the rows are created again, and the selected tweak stays selected if it is still listed.</summary>
    private void RefillTweaks()
    {
        var selectedKey = SelectedItem?.Key;
        FillTweaks();
        RestoreSelection(selectedKey);
    }

    /// <summary>The user picked another profile: re-rate everything (nothing on the PC changes).</summary>
    partial void OnSelectedProfileChanged(ProfileOption? value)
    {
        if (value is null || value.Id == _state.Usage.Id) return;
        _state.SetProfile(value.Id, save: true);
        Rebuild();
    }

    /// <summary>Developer aid (--perf): switches the profile as the picker does, without saving it.</summary>
    public void SetProfileForSession(ProfileOption option)
    {
        if (option.Id == _state.Usage.Id) return;
#pragma warning disable MVVMTK0034
        _selectedProfile = option;
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(SelectedProfile));
        _state.SetProfile(option.Id, save: false);
        Rebuild();
    }

    [RelayCommand]
    private void UseSuggestedProfile()
    {
        if (_state.Suggested is not null && ProfileOptions.FirstOrDefault(o => o.Id == _state.Suggested.Id) is { } option) SelectedProfile = option;
    }

    private static string ProfileName(UsageProfile p) => ProfileNames.Of(p);

    partial void OnCurrentPageChanged(Page value)
    {
        SelectedItem = null;
        ShowLastScan();
        // Told of leaving too: it reads its sensors only while it is shown.
        Performance.PageShown(value == Page.Performance);
        (Views.PageRegistry.Of(value).Load?.Invoke(this) ?? Task.CompletedTask).Forget($"loading page {value}");
        RefreshStaleResults();
    }

    /// <summary>Developer switch --expert on: Expert mode for this session only (not saved, no confirmation).</summary>
    public void EnableExpertForSession()
    {
#pragma warning disable MVVMTK0034
        _expertMode = true;
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(ExpertMode));
    }

    partial void OnExpertModeChanged(bool value)
    {
        if (value && !_settings.ExpertMode)
        {
            // Asked after the switch's binding has finished (a modal dialog inside a setter re-enters it, and a screen
            // reader's toggle call waits for the dialog); a "no" turns the switch back off.
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (!ExpertMode || _settings.ExpertMode) return;
                if (_dialogs.ConfirmExpertMode()) SaveExpertMode(true);
                else ExpertMode = false;
            });
            return;
        }
        SaveExpertMode(value);
    }

    private void SaveExpertMode(bool value)
    {
        _settings.ExpertMode = value;
        _settings.Save();
        Rebuild();
    }

    /// <summary>Developer aid (--perf): switches Expert mode for this session as the switch does, without the question and without saving.</summary>
    public void SetExpertModeForSession(bool value)
    {
#pragma warning disable MVVMTK0034
        _expertMode = value;
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(ExpertMode));
        Rebuild();
    }

    /// <summary>
    /// Score and counts only after a finished scan: during a scan the cards keep their layout but show "--". The quick
    /// rescan after a change leaves the last result in place until the new one is there a moment later.
    /// </summary>
    public bool HasScore => Profile is not null && (!IsScanning || _state.IsRefresh);

    /// <summary>While a scan runs (and before the first): what the scan is doing, not an old or empty verdict.</summary>
    public string VerdictShown => HasScore ? Verdict : ScanFailed && !IsScanning ? Loc.Instance["Dash_VerdictFailed"] : Loc.Instance["Dash_VerdictPending"];
    public string ReadinessShown => HasScore ? ReadinessLine : "";
    public string? RecommendedLinkShown => HasScore ? RecommendedLinkText : null;

    private void NotifyScore()
    {
        foreach (var name in new[] { nameof(HasScore), nameof(VerdictShown), nameof(ReadinessShown), nameof(RecommendedLinkShown) })
            OnPropertyChanged(name);
    }

    partial void OnVerdictChanged(string value) => NotifyScore();
    partial void OnReadinessLineChanged(string value) => NotifyScore();
    partial void OnRecommendedLinkTextChanged(string? value) => NotifyScore();
    partial void OnProfileChanged(HardwareProfile? value)
    {
        NotifyScore();
        ReportsAvailable();
    }
    partial void OnScanFailedChanged(bool value)
    {
        NotifyScore();
        Health.Rebuild(); // says that nothing will come when the first scan failed
    }

    partial void OnIsScanningChanged(bool value)
    {
        ChangeGate.Instance.Scanning = value && !_state.IsRefresh;
        ChangeGate.Instance.Refreshing = value && _state.IsRefresh;
        NotifyScore();
    }

    /// <summary>No change, full scan or update is running: switches and change buttons are enabled.</summary>
    public bool CanChange => ChangeGate.Instance.CanChange;

    /// <summary>A scan may start while no change or update runs. During a scan it asks for one more after it (<see cref="ScanState.ScanAsync"/>).</summary>
    private bool CanScan() => !ChangeGate.Instance.Busy && !ChangeGate.Instance.Updating;

    /// <summary>
    /// The simple or the technical view of the lists: off hides paths, registry locations and package names (the details
    /// pane, confirmations and copied reports keep them).
    /// </summary>
    public bool ShowTechnical
    {
        get => _technicalForSession ?? _settings.TechnicalDetails;
        set
        {
            if (value == ShowTechnical) return;
            _technicalForSession = null;
            _settings.TechnicalDetails = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>The view chosen by a developer switch (--technical) for this run; the saved setting stays as it is.</summary>
    private bool? _technicalForSession;

    internal void ShowTechnicalForSession(bool on)
    {
        _technicalForSession = on;
        OnPropertyChanged(nameof(ShowTechnical));
    }

    partial void OnCheckForUpdatesChanged(bool value)
    {
        _settings.CheckForUpdates = value;
        _settings.Save();
    }

    public InstallFacts Install { get; }
    public UpdateService Updates { get; }
    public UninstallService Uninstalls { get; }

    void IShell.OpenLink(string url) => OpenLink(url);

    void IShell.Shutdown() => System.Windows.Application.Current.Shutdown();

    public string? UpdateStatus => Updates.Checking ? Loc.Instance["Update_Checking"] : Updates.Release?.Status switch
    {
        ReleaseCheckStatus.UpToDate => Loc.Instance.Format("Update_UpToDate", Version),
        ReleaseCheckStatus.NewerAvailable => Loc.Instance.Format("Update_Available", Updates.Release.Latest!.ToString(3)),
        ReleaseCheckStatus.NoRelease => Loc.Instance["Update_NoRelease"],
        ReleaseCheckStatus.Error => Loc.Instance["Update_Error"],
        _ => null,
    };

    public bool UpdateAvailable => Updates.UpdateAvailable;
    public bool CanUpdateInApp => Updates.CanUpdateInApp;
    public bool Updating => Updates.Updating;
    public PackageInstall? Package => Install.Package;
    public bool CanUninstall => Uninstalls.CanUninstall;

    private void OnUpdateStateChanged()
    {
        OnPropertyChanged(nameof(UpdateStatus));
        OnPropertyChanged(nameof(UpdateAvailable));
        OnPropertyChanged(nameof(CanUpdateInApp));
        OnPropertyChanged(nameof(Updating));
    }

    /// <summary>At start only while the check is on in Settings; "Check now" always asks.</summary>
    public async Task CheckForUpdatesAsync(bool atStart)
    {
        if (atStart && !_settings.CheckForUpdates) return;
        await Updates.CheckAsync();
        BuildBanners();
        SettingsBadge = UpdateAvailable ? "1" : null;
        if (atStart && UpdateAvailable) ShowUpdateNotice();
    }

    /// <summary>Developer aid (--screenshot with --update-shot): as if the check at start had found <paramref name="latest"/>.</summary>
    public void PreviewUpdateFound(Version latest)
    {
        Updates.PreviewFound(latest);
        BuildBanners();
        SettingsBadge = "1";
        ShowUpdateNotice();
    }

    /// <summary>
    /// The check at start found a new version: the result bar says so on whatever page is open, with the button that
    /// updates (or opens the release page when this copy cannot update itself), and stays until it is closed or used.
    /// </summary>
    private void ShowUpdateNotice()
    {
        if (Updates.Release?.Latest is not { } latest) return;
        var version = latest.ToString(3);
        // A package manager offers the version only after its review (winget and Chocolatey can take days): its copy gets
        // the bar once per version, saying so; the Settings badge stays until the update is installed.
        if (Package is { } package)
        {
            if (_settings.UpdateNoticeShownFor == version) return;
            _settings.UpdateNoticeShownFor = version;
            _settings.Save();
            ShowResult(Loc.Instance.Format("Update_AvailablePackage", version, package.DisplayName));
        }
        else
        {
            ShowResult(UpdateStatus!);
        }
        _resultTimer?.Stop();
        ResultUpdateText = Loc.Instance[CanUpdateInApp ? "Update_Install" : "Update_Open"];
        ResultShowsUpdate = true;
    }

    [RelayCommand]
    private Task CheckUpdatesNow() => CheckForUpdatesAsync(atStart: false);

    [RelayCommand]
    private void OpenReleasePage() => OpenLink(ReleaseCheck.LatestReleaseUrl);

    /// <summary>
    /// Opens the GitHub bug form with version and Windows build filled in. Both are part of the link, so GitHub receives
    /// them when the browser opens it (docs/PRIVACY.md); the report itself is sent only when the user submits it there.
    /// </summary>
    [RelayCommand]
    private void ReportProblem() =>
        OpenLink($"https://github.com/{ReleaseCheck.Repository}/issues/new?template=bug_report.yml" +
                 $"&version={Uri.EscapeDataString(Version)}&windows={Uri.EscapeDataString(_services.Os.BuildString)}");

    /// <summary>Copies this session's log for a bug report (the clipboard, not a file in a user-writable folder).</summary>
    [RelayCommand]
    private void CopyLog()
    {
        var entries = Log.Snapshot(400);
        if (_system.CopyText(SharedLines(entries))) ShowResult(Loc.Instance.Format("Log_Copied", entries.Count));
        else ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    /// <summary>Settings > Delete history. The backups stay, so every change can still be undone.</summary>
    [RelayCommand]
    private async Task DeleteHistoryAsync()
    {
        if (!_dialogs.Ask(Loc.Instance["History_DeleteTitle"], Loc.Instance["History_DeleteText"], Loc.Instance["History_Delete"])) return;
        if (!await Task.Run(_services.History.Clear))
        {
            ShowResult(Loc.Instance["History_DeleteFailed"], InfoBarSeverity.Warning);
            return;
        }
        _state.ForgetVisits();
        ShowResult(Loc.Instance["History_Deleted"], InfoBarSeverity.Success);
    }

    /// <summary>Copies the System info page as text (technical rows included), for a forum post or a bug report.</summary>
    [RelayCommand]
    private void CopyHardware()
    {
        if (ClipboardText.TryCopy(HardwareReport.ToText(PartsText.Section(Parts) is { } parts ? HardwareSections.Prepend(parts) : HardwareSections))) ShowResult(Loc.Instance["Hw_Copied"]);
        else ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task UpdateNowAsync() => Updates.UpdateNowAsync();
}
