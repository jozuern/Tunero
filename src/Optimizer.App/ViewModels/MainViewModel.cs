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
        _state.Probed += part => ScanStatus = ReadingText(part);
        _expertMode = settings.ExpertMode;
        _checkForUpdates = settings.CheckForUpdates;
        Runner = new ChangeRunner(services, dialogs, () => _state.Facts, () => ExpertMode) { ScanInProgress = () => ScanInProgress };
        Install = system.Install;
        Updates = new UpdateService(Install, dialogs, this, system.Launch, system.CheckRelease, system.Update);
        _setup = new SetupDecision(Install, settings, system.Setup);
        _offerPending = _setup.MayOffer;
        Updates.StateChanged += (_, _) => OnUpdateStateChanged();
        Uninstalls = new UninstallService(Install, dialogs, this, Updates, () => services.Store.CountForUninstall(ElevationInfo.AccountName),
            note => Runner.UndoAllAsync(confirm: false, incompleteNote: note), () => StartMenuFolder, DataPaths.Root, system.Launch,
            InstalledCopyOf(Install.ExePath, services.Context.Registry), system.PawnIoInstalled, system.OtherCopyRuns);
        Runner.Applied += (_, done) => OnApplied(done);
        Runner.Status += (_, result) => OnRunnerStatus(result);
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
        // The page is read after the first scan: only then is it known which removed apps came back.
        Debloat.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DebloatViewModel.CameBackText)) BuildSince();
        };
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
            IsCheckOpen = id => IgnoredResults.Without(_state.Findings, _state.IgnoredKeys()).Any(f => f.Id == id && CheckResults.Of(f, CatalogData.Current.Guide) is CheckResult.Problem or CheckResult.Note),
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
        if (e.PropertyName == nameof(ChangeGate.Busy)) _state.CatchUpAsync().Forget("what came during a change");
        if (e.PropertyName != nameof(ChangeGate.CanChange)) return;
        OnPropertyChanged(nameof(CanChange));
        // What Install had to wait for is over.
        if (CanChange) SetupNote = null;
        foreach (var command in new CommunityToolkit.Mvvm.Input.IRelayCommand[]
                 {
                     RunActionCommand, RunRowActionCommand, ApplyRecommendedCommand, TakePrimaryCommand, ApplyPlanLineCommand, ApplyTweakGroupCommand, SetWindowsDefaultCommand, TurnOnPickedCommand, UndoPickedCommand, SetBackPickedCommand, UndoAllCommand, UndoRecordCommand, ReapplyRecordCommand, RestartWindowsCommand,
                     ChooseDriftCommand, LeaveDriftCommand, LeaveRecordCommand, EnableRestorePointsCommand, ScanCommand, UpdateNowCommand, ImportChangesCommand, CopyToNewAccountsCommand, UninstallCommand,
                 })
            command.NotifyCanExecuteChanged();
        Changes.GateChanged();
    }

    /// <summary>The search index in the UI language: done once the background has built it.</summary>
    internal Task SearchPrepared { get; private set; } = Task.CompletedTask;

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        (SearchPrepared = _services.Search.PrepareAsync()).Forget("search index");
        Changes.Relabel();
        Rebuild();
        // Facts hold numbers in the format of the language the checks ran in: they run again in the new one.
        _state.ReevaluateForLanguageAsync().Forget("findings in the new language");
        OnPropertyChanged(nameof(ReapplyHint));
        OnPropertyChanged(nameof(PassOnSteps));
        OnPropertyChanged(nameof(StartMenuHint));
        // The setup screen is built once, with the window: its computed text follows the language here.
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
        await (SearchPrepared = _services.Search.PrepareAsync());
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

    /// <summary>The Overview's verdict: one sentence on how much there is to improve, and who does it (<see cref="VerdictText"/>).</summary>
    [ObservableProperty] private string _verdict = "";

    /// <summary>Behind the info button at the profile picker: what the profile is for, why it was suggested (when it is the active one) and that switching is harmless.</summary>
    [ObservableProperty] private string _profileInfo = "";

    /// <summary>
    /// The profile's second sentence: why the suggested profile fits this PC (ProfileWhy_&lt;id&gt;, only while it is
    /// the active one) and that switching changes nothing on the PC.
    /// </summary>
    /// <param name="desktop">Office is suggested for laptops and for desktops, each for a reason of its own.</param>
    internal static string ProfileWhy(string activeId, string? suggestedId, bool desktop = false) =>
        activeId == suggestedId
            ? $"{Loc.Instance[activeId == "office" && desktop ? "ProfileWhy_officeDesktop" : $"ProfileWhy_{activeId}"]} {Loc.Instance["Profile_Harmless"]}"
            : Loc.Instance["Profile_Harmless"];

    /// <summary>The readiness score in words, for a screen reader: the card shows the number alone.</summary>
    [ObservableProperty] private string _readinessLine = "";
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
    [ObservableProperty] private bool _virusTotalConfigured;
    [ObservableProperty] private ProfileOption? _selectedProfile;
    [ObservableProperty] private bool _onlyProfile = true;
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

    /// <summary>Every result that needs a look: the lists of the Overview take their rows from here.</summary>
    public ObservableCollection<FindingItemViewModel> Findings { get; } = [];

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

    /// <summary>Tweaks page: the search, the view or the impact filter leave nothing (not while the first scan runs).</summary>
    public bool TweaksNoMatch => Profile is not null && Tweaks.Count == 0;

    public bool ChangeLogEmpty => ChangeLog.Count == 0;
    public bool IsElevated => _services.Elevation.IsElevated;

    public string Version => AppInfo.Text;
    public string AboutText => Loc.Instance.Format("About_Text", Version);
    public string LogFile => Log.CurrentFile ?? Log.Directory;
    public string DataFolder => AppServices.DataFolder;

    /// <summary>Where the original values are kept (one file per tweak), shown on Changes next to System Protection.</summary>
    public string BackupFolder => _services.Store.BackupFolder;
    public string? VirusTotalKey => Optimizer.Core.Startup.Dpapi.Unprotect(_settings.VirusTotalKey);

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
    private void AnnounceTweakCount() =>
        _system.Say($"{(TweaksNoMatch ? Loc.Instance["List_NoMatch"] : TweaksSummary)} {HiddenTweakMatches}".TrimEnd());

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
        if (value == Page.Settings) ReadForSettingsAsync().Forget("what Settings says about this copy");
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
    /// Score and counts only after a finished scan. The quick
    /// rescan after a change leaves the last result in place until the new one is there a moment later.
    /// </summary>
    public bool HasScore => Profile is not null && (!IsScanning || _state.IsRefresh);

    /// <summary>While a scan runs (and before the first): what the scan is doing, not an old or empty verdict.</summary>
    public string VerdictShown => HasScore ? Verdict : ScanFailed && !IsScanning ? Loc.Instance["Dash_VerdictFailed"] : Loc.Instance["Dash_VerdictPending"];

    private void NotifyScore()
    {
        foreach (var name in new[] { nameof(HasScore), nameof(HasActions), nameof(VerdictShown), nameof(ScanFailedNote), nameof(ShowsScanProgress), nameof(ShowsLists), nameof(StillReadingText) })
            OnPropertyChanged(name);
        UpdatePrimary();
    }

    partial void OnVerdictChanged(string value) => NotifyScore();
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

    /// <summary>
    /// A scan of the app's own may start while no change or update runs; during a scan it asks for one more after it
    /// (<see cref="ScanState.ScanAsync"/>). One the user asks for waits for the running one instead (<see cref="ScanAsync"/>).
    /// </summary>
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

    /// <summary>The details pane as wide as the window allows (the button beside Close); it stays so for the next start.</summary>
    public bool DetailsWide
    {
        get => _settings.DetailsWide;
        set
        {
            if (value == _settings.DetailsWide) return;
            _settings.DetailsWide = value;
            _settings.Save();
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
        // The note for a first start names the check only while it is on.
        OnPropertyChanged(nameof(IntroNote));
        OnPropertyChanged(nameof(UpdateCheckNote));
        BuildBanners();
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
    /// Not on the Overview, whose info bar says the same with the same button.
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
            if (CurrentPage == Page.Overview) return;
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
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task CopyLogAsync()
    {
        var (entries, profile) = (Log.Snapshot(400), Profile);
        if (_system.CopyText(await Task.Run(() => SharedLines(entries, profile)))) ShowResult(Loc.Instance.Format("Log_Copied", entries.Count));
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
