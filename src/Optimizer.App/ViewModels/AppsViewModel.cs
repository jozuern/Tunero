using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed partial class AppsViewModel(IPageHost owner, AppServices services, IDialogs dialogs, PackageUpdates? packageRuns = null) : PageViewModel(owner)
{
    // Remove apps lists the installed programs from here too.
    protected override IReadOnlyList<Page> ShownOn => [Page.Apps, Page.Debloat];

    /// <summary>
    /// The scan result gives the board maker for the driver update links, and the installed state of the catalog apps until
    /// this page has read the programs itself (<see cref="LoadProgramsAsync"/>).
    /// </summary>
    protected override bool UsesProfile => true;
    private List<ProgramRow> _allPrograms = [];
    private bool _restorePointReady;

    /// <summary>Starts a program's uninstaller (elevated: its exit code; as the user: null) and stops waiting for it at the token; tests give their own.</summary>
    internal Func<UninstallCommand, CancellationToken, Task<int?>> RunUninstaller { get; init; } = (command, ct) => ProgramUninstaller.RunAsync(command, services.Elevation, ct);

    /// <summary>Reads the drivers (a WMI query); tests give their own.</summary>
    internal Func<IReadOnlyList<DriverRow>> ReadDrivers { get; init; } = DriverInventory.Read;

    /// <summary>Looks for what removed programs left behind; null: <see cref="FindLeftoversAsync"/>. Tests give their own.</summary>
    internal Func<IReadOnlyList<DesktopProgram>, Task>? LeftoverSearch { get; init; }

    /// <summary>The goal of the usage profile ("gaming", "everyday", ...), which orders the app categories; null: the catalog's order.</summary>
    internal Func<string?> UsageGoal { get; init; } = () => null;

    public ObservableCollection<ProgramRow> ProgramRows { get; } = [];

    /// <summary>What uninstalled programs left behind, for the user to review (see <see cref="ProgramLeftovers"/>).</summary>
    public ObservableCollection<LeftoverRow> Leftovers { get; } = [];

    [ObservableProperty] private string _programSearch = "";
    [ObservableProperty] private string _programsText = "";
    [ObservableProperty] private bool _isUpdatingAll;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private bool _quietUninstall = true;
    [ObservableProperty] private bool _isQueueRunning;
    [ObservableProperty] private bool _isWaitingForUninstaller;
    [ObservableProperty] private string _queueText = "";
    [ObservableProperty] private bool _isRecycling;

    /// <summary>The packages winget can update, from the last "Check for updates" (null: not checked in this session).</summary>
    private IReadOnlyList<WingetUpgrade>? _upgrades;

    [ObservableProperty] private bool _isCheckingUpdates;

    /// <summary>"Updates available: 2", "All installed apps of the list are up to date", or why the check failed.</summary>
    [ObservableProperty] private string? _updatesText;

    /// <summary>
    /// Asks winget which installed packages have a newer version in its repository (it reads its catalog from Microsoft;
    /// started by the user, nothing is installed) and marks the list's apps: Update stays only where there is one.
    /// </summary>
    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        if (_winget is not { } winget || IsCheckingUpdates) return;
        IsCheckingUpdates = true;
        UpdatesText = Loc.Instance["Apps_CheckingUpdates"];
        try
        {
            _upgrades = await Task.Run(() => Winget.ListUpgradesAsync(services.Context.Processes, winget, CancellationToken.None));
            ShowUpgrades();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"update check failed: {ex.Message}");
            UpdatesText = Loc.Instance.Format("Apps_CheckUpdatesFailed", ex.Message);
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    private void ShowUpgrades()
    {
        if (_upgrades is not { } upgrades) return;
        foreach (var row in Apps)
            row.ShowUpdate(upgrades.FirstOrDefault(u => string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)));
        UpdateUpgradesText();
    }

    /// <summary>The count line from what is still to update (also after one app was updated from its row).</summary>
    private void UpdateUpgradesText()
    {
        if (_upgrades is not { } upgrades) return;
        var listed = Apps.Count(r => r.AvailableVersion is not null);
        // Update all also updates what winget installed outside this list: the count names both.
        UpdatesText = upgrades.Count == 0 ? Loc.Instance["Apps_NoUpdates"]
            : Loc.Instance.Format("Apps_UpdatesFound", upgrades.Count, listed);
    }

    /// <summary>
    /// Every package manager Update all may run, one after the other (<see cref="PackageUpdates"/>): winget, Chocolatey from
    /// its checked folder, Scoop as the signed-in user, then the Store's updates page. One question names them all.
    /// </summary>
    [RelayCommand]
    private async Task UpdateAllAsync()
    {
        var plan = PackageManagers.UpdateAllPlan(_managers);
        if (plan.Count == 0)
        {
            // No card to show it in: the result line says it.
            Owner.ShowResult(Loc.Instance["Apps_NoWinget"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            return;
        }
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance["Apps_UpdateAllTitle"], PackageUpdates.ConfirmText(plan), Loc.Instance["Apps_UpdateAll"])) return;
        // The screenshot demo's managers are not this PC's: nothing runs.
        if (_managerDemo) return;
        IsUpdatingAll = true;
        // The output and each manager's result line go to the Package managers card: unfolded, so a failure is seen.
        ManagersExpanded = true;
        WorkProgress.Scope? banner = null;
        var output = new LiveOutput(text => ManagerOutput = text, OutputMax, l =>
        {
            // "(2/5) Found ..." as winget starts each package; without it the bar keeps moving.
            if (ToolProgress.WingetPackage(l) is var (done, total)) banner?.Step(done, total, l[(l.IndexOf(')') + 1)..].Trim());
        });
        var ran = false;
        try
        {
            // No Stop: ending a package manager in the middle of an installer can leave a program half updated.
            ran = await RunWorkAsync("update all apps", Loc.Instance["Work_UpdateApps"], async work =>
            {
                banner = work;
                output.AddRange(await PackageRuns.RunAllAsync(plan, output.Progress));
            }, slow: true);
        }
        finally
        {
            IsUpdatingAll = false;
            // What the last check found is out of date now: the rows show their buttons again until the next check. A run
            // that was refused (another change was running) changed nothing, so the check stays.
            if (ran && _upgrades is not null)
            {
                _upgrades = null;
                UpdatesText = null;
                foreach (var row in Apps) row.ForgetUpdateCheck();
            }
        }
        // The new versions in Installed programs and the search.
        if (ran) ReadProgramsAfterInstall();
    }

    /// <summary>The lines an output box of this page keeps (install, update, Update all, Chocolatey); older ones go.</summary>
    private const int OutputMax = 40;

    // ---------------- package managers ----------------

    private IReadOnlyList<PackageManagerInfo> _managers = [];
    private bool _managerDemo;
    private PackageUpdates? _packageRuns = packageRuns;

    private PackageUpdates PackageRuns => _packageRuns ??= new PackageUpdates(new Launch { Processes = services.Context.Processes }, services.Elevation);

    public ObservableCollection<ManagerRow> Managers { get; } = [];
    public ObservableCollection<ManagerRow> DeveloperTools { get; } = [];
    public ObservableCollection<ChocolateyUpdateRow> ChocolateyUpdates { get; } = [];

    /// <summary>What Update all and the Chocolatey updates printed, on the Package managers card.</summary>
    [ObservableProperty] private string _managerOutput = "";
    [ObservableProperty] private bool _hasManagers;
    [ObservableProperty] private bool _hasDeveloperTools;
    [ObservableProperty] private bool _hasManagerCard;
    [ObservableProperty] private string _managersSummary = "";

    /// <summary>The folded card's name for screen readers: its title and the summary under it.</summary>
    [ObservableProperty] private string _managersAutomationName = "";

    /// <summary>What Update all does with the listed managers; the Store's page only when the Store is there.</summary>
    [ObservableProperty] private string _managersHint = "";

    /// <summary>The card starts folded; opened or closed, it stays so for the session (the view model lives as long as the window).</summary>
    [ObservableProperty] private bool _managersExpanded;
    [ObservableProperty] private bool _canCheckChocolatey;
    [ObservableProperty] private bool _isCheckingChocolatey;
    [ObservableProperty] private string? _chocolateyNote;

    /// <summary>
    /// Developer aid for screenshots (--pm-demo): fixed package managers (all found, some developer tools) and a sample
    /// Chocolatey update list instead of this PC's. Nothing is read or run; Update all only shows its question. With
    /// <paramref name="expand"/> the card starts open.
    /// </summary>
    public void UseManagerDemo(bool expand = false)
    {
        _managerDemo = true;
        ManagersExpanded = expand;
    }

    /// <summary>The detected package managers (tests set them directly instead of reading this PC).</summary>
    internal void SetManagers(IReadOnlyList<PackageManagerInfo> managers)
    {
        _managers = managers;
        ShowManagers();
    }

    private void ShowManagers()
    {
        Managers.Clear();
        DeveloperTools.Clear();
        foreach (var m in _managers) (m.IsDeveloperTool ? DeveloperTools : Managers).Add(new ManagerRow(m));
        HasManagers = Managers.Count > 0;
        HasDeveloperTools = DeveloperTools.Count > 0;
        // Developer tools alone still get the card.
        HasManagerCard = HasManagers || HasDeveloperTools;
        var names = string.Join(", ", Managers.Select(m => m.Name));
        ManagersSummary = !HasDeveloperTools ? names
            : HasManagers ? Loc.Instance.Format("Apps_ManagersSummary", names, DeveloperTools.Count)
            : Loc.Instance.Format("Apps_DevToolsSummary", DeveloperTools.Count);
        ManagersAutomationName = Loc.Instance["Apps_ManagersTitle"] + ", " + ManagersSummary;
        ManagersHint = _managers.Any(m => m.Kind == ManagerKind.Store) ? Loc.Instance["Apps_ManagersHint"] : Loc.Instance["Apps_ManagersHintNoStore"];
        CanCheckChocolatey = TrustedChocolatey is not null;
        if (_managerDemo && ChocolateyUpdates.Count == 0)
        {
            ChocolateyUpdates.Add(new ChocolateyUpdateRow(new ChocolateyOutdated("git", "2.47.0", "2.47.1")));
            ChocolateyUpdates.Add(new ChocolateyUpdateRow(new ChocolateyOutdated("7zip", "24.08.0", "24.09.0")));
        }
        // A language switch relabels the rows in place: an update that runs keeps its row and its state.
        foreach (var row in ChocolateyUpdates) row.Relabel();
        if (_managerDemo && _chocolateyNoteText is null) ShowChocolateyNote(() => Loc.Instance.Format("Apps_ChocoCount", ChocolateyUpdates.Count));
        else if (_chocolateyNoteText is { } note) ChocolateyNote = note();
    }

    /// <summary>The note beside Check Chocolatey updates, built again in the new language after a switch.</summary>
    private Func<string>? _chocolateyNoteText;

    private void ShowChocolateyNote(Func<string> note)
    {
        _chocolateyNoteText = note;
        ChocolateyNote = note();
    }

    private PackageManagerInfo? TrustedChocolatey => _managers.FirstOrDefault(m => m is { Kind: ManagerKind.Chocolatey, Run: ManagerRun.Elevated });

    /// <summary>
    /// choco outdated from the checked folder (a read that asks the package sources; started by the user). It runs like
    /// any page operation (one at a time with changes, scans and updates), never while a package of the list updates,
    /// and ends after <see cref="PackageUpdates.OutdatedTimeout"/>.
    /// </summary>
    [RelayCommand]
    private async Task CheckChocolateyAsync()
    {
        if (IsCheckingChocolatey || TrustedChocolatey is not { } choco || _managerDemo) return;
        if (ChocolateyUpdates.Any(r => r.IsUpdating)) return;
        if (!ChangeGate.Instance.CanChange)
        {
            ShowChocolateyNote(() => Loc.Instance["Change_Busy"]);
            return;
        }
        IsCheckingChocolatey = true;
        try
        {
            await RunWorkAsync("choco outdated", async () =>
            {
                ShowChocolateyNote(() => Loc.Instance["Apps_ChocoChecking"]);
                ChocolateyUpdates.Clear();
                try
                {
                    var found = await PackageRuns.ChocolateyOutdatedAsync(choco);
                    foreach (var p in found ?? []) ChocolateyUpdates.Add(new ChocolateyUpdateRow(p));
                    ShowChocolateyNote(() => found is null ? Loc.Instance["Apps_ChocoCheckFailed"]
                        : found.Count == 0 ? Loc.Instance["Apps_ChocoNone"]
                        : Loc.Instance.Format("Apps_ChocoCount", found.Count));
                }
                catch (TimeoutException)
                {
                    ShowChocolateyNote(() => Loc.Instance["Apps_ChocoTimeout"]);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
                {
                    ShowChocolateyNote(() => Loc.Instance.Format("Result_Error", ex.Message));
                }
            });
        }
        finally
        {
            IsCheckingChocolatey = false;
        }
    }

    /// <summary>choco upgrade for one package of the update list, elevated from the checked folder.</summary>
    [RelayCommand]
    private async Task UpdateChocolateyPackageAsync(ChocolateyUpdateRow? row)
    {
        if (row is null || row.IsUpdating || row.Updated || IsCheckingChocolatey || TrustedChocolatey is not { } choco || _managerDemo) return;
        row.IsUpdating = true;
        row.ShowState(() => Loc.Instance["Apps_Updating"]);
        var progress = new LiveOutput(text => ManagerOutput = text, OutputMax).Progress;
        try
        {
            if (!await RunWorkAsync($"choco upgrade {row.Name}", async () =>
                {
                    // Inside the work, as for Check Chocolatey updates: the runner would catch a failed start itself and the
                    // row would say nothing.
                    try
                    {
                        var code = await PackageRuns.ChocolateyUpgradeAsync(choco, row.Package.Id, progress);
                        row.Updated = Chocolatey.IsSuccess(code);
                        row.ShowState(row.Updated ? () => Loc.Instance["Apps_Updated"] : () => Loc.Instance.Format("Apps_ChocoUpdateFailed", code));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or ArgumentException)
                    {
                        row.ShowState(() => Loc.Instance.Format("Result_Error", ex.Message));
                    }
                }))
                row.ShowState(null);
        }
        finally
        {
            row.IsUpdating = false;
        }
    }

    /// <summary>Copies a developer tool's commands; Tunero never runs them.</summary>
    [RelayCommand]
    private void CopyManagerCommand(ManagerRow? row)
    {
        if (row is null || row.CommandText.Length == 0) return;
        if (ClipboardText.TryCopy(row.CommandText)) row.CopyState = Loc.Instance["Apps_Copied"];
        else Owner.ShowResult(Loc.Instance["Log_CopyFailed"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    // Elevated installs only use winget from the protected package folder; per-user installs run as the user and may use the alias.
    private string? _winget;
    private string? _wingetForUser;

    /// <summary>Every app of the reviewed list, in the catalog's order.</summary>
    public ObservableCollection<AppRow> Apps { get; } = [];

    /// <summary>The apps the search and the category filter leave, categories in the order of the usage profile.</summary>
    public ObservableCollection<AppRow> ShownApps { get; } = [];

    public ObservableCollection<DriverItem> Drivers { get; } = [];

    [ObservableProperty] private string _output = "";
    [ObservableProperty] private bool _wingetMissing;

    private IReadOnlyList<DriverRow>? _drivers;

    /// <summary>Why the drivers could not be read (the rest of the page loaded), or null.</summary>
    private string? _driversFailure;

    /// <summary>The verdict above the driver list: none of the drivers that matter is old, or which ones are.</summary>
    [ObservableProperty] private string? _driversSummary;

    /// <summary>The driver read failed: said in the drivers section only, Remove apps and the app list work as usual.</summary>
    [ObservableProperty] private string? _driversError;

    protected override async Task LoadAsync()
    {
        (_winget, _wingetForUser, _managers) = await Task.Run(() =>
        {
            var trusted = Winget.FindTrusted();
            var forUser = Winget.FindForUser(services.ProfilePath);
            // Detection checks files only; nothing it finds is started here.
            var managers = _managerDemo ? PackageManagers.Demo()
                : PackageManagers.Detect(ManagerSystem.ForThisPc(services.Context.Registry, services.ProfilePath, trusted, forUser));
            return (trusted, forUser, managers);
        });
        WingetMissing = _winget is null && _wingetForUser is null;
        ShowManagers();
        ShowApps();
        await LoadProgramsAsync();
        await LoadDriversAsync();
    }

    /// <summary>Reads the drivers and builds their rows, the verdict above them or the reason they could not be read.</summary>
    internal async Task LoadDriversAsync()
    {
        (_drivers, _driversFailure) = await ReadDriversAsync();
        ShowDrivers(_drivers);
    }

    /// <summary>
    /// The drivers, or none and why: a broken or slow WMI fails only this part. The programs this view model also lists on
    /// Remove apps stay, and a language switch does not read everything again for a list that failed.
    /// </summary>
    private async Task<(IReadOnlyList<DriverRow> Drivers, string? Failure)> ReadDriversAsync()
    {
        try
        {
            return (await Task.Run(ReadDrivers), null);
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException
                                       or TimeoutException)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"drivers not read: {ex.Message}");
            return ([], ex.Message);
        }
    }

    // A language switch builds the rows from the programs and drivers already read.
    protected override Task RelabelAsync()
    {
        if (_drivers is null) return LoadAsync();
        ShowManagers();
        ShowApps();
        OnPropertyChanged(nameof(ProgramSorts));
        OnPropertyChanged(nameof(ProgramSort));
        OnPropertyChanged(nameof(AppCategories));
        OnPropertyChanged(nameof(AppCategory));
        // The rows stay (an uninstall may write to one); sizes and dates follow the new language, in the search too.
        foreach (var row in _allPrograms) row.Relabel();
        UpdateProgramSearch();
        FilterPrograms();
        ShowDrivers(_drivers);
        for (var i = 0; i < Leftovers.Count; i++)
            Leftovers[i] = new LeftoverRow(Leftovers[i].Leftover, Leftovers[i].ProgramName) { Selected = Leftovers[i].Selected };
        OnPropertyChanged(nameof(ProgramSelectionText));
        // A result being installed, or showing how its install went, keeps its row: the install writes to it.
        for (var i = 0; i < SearchResults.Count; i++)
            if (SearchResults[i] is { IsInstalling: false, StateText.Length: 0 } idle) SearchResults[i] = new WingetResultRow(idle.Package);
        if (!IsSearching && SearchResults.Count > 0) SearchNote = Loc.Instance.Format("Apps_SearchCount", SearchResults.Count);
        return Task.CompletedTask;
    }

    /// <summary>The rows of the reviewed list (internal for tests, which read no programs: the scan result's list is empty there).</summary>
    internal void ShowApps()
    {
        var lang = Lang;
        var programs = _installed ?? Owner.Profile?.Extras?.Programs ?? [];
        // A row whose install or update runs stays the same object: that run writes its progress and result to it.
        var running = new Dictionary<string, AppRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in Apps)
            if (r.IsInstalling) running[r.App.Id] = r;
        Apps.Clear();
        foreach (var a in CatalogData.Current.Apps.Apps)
            Apps.Add(running.TryGetValue(a.Id, out var busy) ? busy : new AppRow(a, lang, a.IsInstalled(programs)));
        ShowUpgrades();
        FilterApps();
    }

    // ---------------- finding an app in the reviewed list ----------------

    /// <summary>The one search field of the tab: it filters the reviewed list as the user types, and Search winget looks it up in all of winget.</summary>
    [ObservableProperty] private string _wingetQuery = "";

    partial void OnWingetQueryChanged(string value) => FilterApps();

    /// <summary>The category the list shows; "" for all of them.</summary>
    [ObservableProperty] private string _appCategory = "";

    partial void OnAppCategoryChanged(string value) => FilterApps();

    /// <summary>"All categories", then the categories in the order the list shows them.</summary>
    public IReadOnlyList<FilterOption> AppCategories =>
        [new("", Loc.Instance["Apps_AllCategories"]), .. CategoryOrder().Select(c => new FilterOption(c, Labels.Current.Get(Lang, $"appCategory.{c}")))];

    /// <summary>The search or the category leaves no app of the list: the page says so and points to Search winget.</summary>
    public bool AppsNoMatch => Apps.Count > 0 && ShownApps.Count == 0;

    /// <summary>
    /// Game launchers and streaming come first for a gaming profile, as in the catalog. Any other profile sees browsers,
    /// communication, media and tools first, and the gaming categories last.
    /// </summary>
    private IReadOnlyList<string> CategoryOrder()
    {
        var catalog = CatalogData.Current.Apps.Apps.Select(a => a.Category).Distinct().ToList();
        if (UsageGoal() is null or "gaming") return catalog;
        string[] first = ["browsers", "communication", "media", "tools"];
        string[] last = ["launchers", "streaming"];
        return first.Where(catalog.Contains).Concat(catalog.Where(c => !first.Contains(c) && !last.Contains(c))).Concat(last.Where(catalog.Contains)).ToList();
    }

    /// <summary>The goal the shown order was built for: a profile switch orders the list again (<see cref="FollowUsage"/>).</summary>
    private string? _shownForGoal;

    /// <summary>After the window rebuilt its rows (a scan, a switch, another profile): the category order follows a new profile.</summary>
    public void FollowUsage()
    {
        if (Apps.Count == 0 || UsageGoal() == _shownForGoal) return;
        FilterApps();
        OnPropertyChanged(nameof(AppCategories));
        OnPropertyChanged(nameof(AppCategory));
    }

    private void FilterApps()
    {
        _shownForGoal = UsageGoal();
        var q = (WingetQuery ?? "").Trim();
        var category = AppCategory ?? "";
        var rank = CategoryOrder().Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i, StringComparer.Ordinal);
        // OrderBy is stable: within a category the catalog's order stays.
        var shown = Apps.Where(r => (category.Length == 0 || r.App.Category == category)
                                    && (q.Length == 0 || r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.App.Id.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(r => rank.GetValueOrDefault(r.App.Category, int.MaxValue)).ToList();
        string? last = null;
        foreach (var r in shown)
        {
            r.GroupHeader = r.App.Category == last ? null : Labels.Current.Get(Lang, $"appCategory.{r.App.Category}");
            last = r.App.Category;
        }
        // Moved, not rebuilt: the list filters as the user types, and a row that stays keeps its card.
        var keep = shown.ToHashSet();
        for (var i = ShownApps.Count - 1; i >= 0; i--)
            if (!keep.Contains(ShownApps[i])) ShownApps.RemoveAt(i);
        for (var i = 0; i < shown.Count; i++)
        {
            if (i < ShownApps.Count && ReferenceEquals(ShownApps[i], shown[i])) continue;
            var at = ShownApps.IndexOf(shown[i]);
            if (at >= 0) ShownApps.Move(at, i);
            else ShownApps.Insert(i, shown[i]);
        }
        OnPropertyChanged(nameof(AppsNoMatch));
    }

    private void ShowDrivers(IReadOnlyList<DriverRow> drivers)
    {
        var vendor = CatalogData.Current.Bios.NormalizeVendor(Owner.Profile?.Firmware?.BoardManufacturer);
        var board = BiosAgeCheck.SupportUrl(vendor);
        DriversError = _driversFailure is { } failure ? Loc.Instance.Format("Drv_ReadFailed", failure) : null;
        Drivers.Clear();
        var today = DateTime.Today;
        // One link per update source instead of one per driver: most chipset rows lead to the same Intel page. Sources
        // keep the order of their first driver; drivers without a known source come last.
        var groups = drivers.GroupBy(d => DriverInventory.UpdateUrl(d, board) ?? "").OrderBy(g => g.Key.Length == 0);
        foreach (var g in groups)
        {
            var first = true;
            foreach (var d in g)
            {
                var url = g.Key.Length == 0 ? null : g.Key;
                var days = d.AgeDays(today);
                var old = DriverItem.IsOld(days, d.Class);
                var (date, age) = DriverItem.Describe(d.Date, days, old);
                Drivers.Add(new DriverItem(d.Device, Loc.Instance[$"DrvClass_{d.Class}"] is var c && c != $"DrvClass_{d.Class}" ? c : d.Class,
                    d.Provider ?? "", d.Version ?? "", date, age, old)
                {
                    GroupHeader = first ? GroupTitle(url) : null,
                    GroupUrl = first ? url : null,
                });
                first = false;
            }
        }
        DriversSummary = Summary(Drivers, _driversFailure is null);
    }

    /// <summary>
    /// One verdict for the tab (the rule that marks a row old): no graphics, network or audio driver is older than two
    /// years, or which ones are. Nothing when the drivers could not be read.
    /// </summary>
    internal static string? Summary(IReadOnlyCollection<DriverItem> drivers, bool read)
    {
        if (!read) return null;
        var old = drivers.Where(d => d.Old).Select(d => d.Device).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return old.Count == 0 ? Loc.Instance["Drv_SummaryOk"] : Loc.Instance.Format("Drv_SummaryOld", string.Join(", ", old));
    }

    /// <summary>Who the update link leads to, for the group heading.</summary>
    private static string GroupTitle(string? url) =>
        url is null ? Loc.Instance["Drv_GroupOther"]
        : url.Contains("nvidia.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "NVIDIA")
        : url.Contains("amd.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "AMD")
        : url.Contains("intel.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "Intel")
        : Loc.Instance["Drv_GroupBoard"];

    [RelayCommand]
    private async Task InstallAsync(AppRow? row)
    {
        if (row is null) return;
        if (row.PerUser)
        {
            if (_wingetForUser is null) return;
            var path = Winget.InstallForUser(_wingetForUser, row.App, services.Elevation);
            row.StateText = path == DeElevatedLauncher.Path.Failed ? Loc.Instance.Format("Result_Error", "winget") : Loc.Instance["Apps_StartedForUser"];
            return;
        }
        if (_winget is null)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        row.IsInstalling = true;
        row.StateText = Loc.Instance["Apps_Installing"];
        var progress = new LiveOutput(text => Output = text, OutputMax).Progress;
        try
        {
            var winget = _winget;
            if (!await RunWorkAsync($"install {row.App.Id}", async () =>
                {
                    var code = await Winget.InstallAsync(services.Context.Processes, winget, row.App, progress, CancellationToken.None);
                    row.Installed = Winget.IsSuccess(code);
                    row.StateText = row.Installed ? Loc.Instance["Apps_Installed"] : Loc.Instance.Format("Apps_Failed", $"0x{code:X8}");
                }))
                row.StateText = "";
        }
        finally
        {
            row.IsInstalling = false;
        }
        if (row.Installed) ReadProgramsAfterInstall();
    }

    /// <summary>winget upgrade for one app: the newest version from the winget source, or "already up to date".</summary>
    [RelayCommand]
    private async Task UpdateAppAsync(AppRow? row)
    {
        if (row is null || !row.CanUpdate) return;
        if (_winget is null)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        row.IsInstalling = true;
        var before = row.StateText;
        var changed = false;
        row.StateText = Loc.Instance["Apps_Updating"];
        var progress = new LiveOutput(text => Output = text, OutputMax).Progress;
        try
        {
            var winget = _winget;
            if (!await RunWorkAsync($"update {row.App.Id}", async () =>
                {
                    var code = await Winget.UpgradeAsync(services.Context.Processes, winget, row.App, progress, CancellationToken.None);
                    row.StateText = code == Winget.UpdateNotApplicable ? Loc.Instance["Apps_UpToDate"]
                        : Winget.IsSuccess(code) ? Loc.Instance["Apps_Updated"]
                        : Loc.Instance.Format("Apps_UpdateFailed", $"0x{code:X8}");
                    // Updated (or nothing to update): the button goes; the line keeps what happened.
                    if (code == Winget.UpdateNotApplicable || Winget.IsSuccess(code))
                    {
                        _upgrades = _upgrades?.Where(u => !string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)).ToList();
                        var text = row.StateText;
                        row.ShowUpdate(null);
                        row.StateText = text;
                        // The count line no longer counts this app (the other rows keep their lines).
                        UpdateUpgradesText();
                        changed = Winget.IsSuccess(code);
                    }
                }))
                // Refused (another change was running) or failed before winget answered: the line shows what it showed.
                row.StateText = before;
        }
        finally
        {
            row.IsInstalling = false;
        }
        if (changed) ReadProgramsAfterInstall();
    }

    /// <summary>
    /// After an install or update: Installed programs, the installed state of the list and the global search show it at
    /// once, not only after Refresh. Not awaited and outside the page load, so a failed read is logged here. Only when the
    /// page has read the programs before; its load reads them anyway.
    /// </summary>
    private void ReadProgramsAfterInstall()
    {
        if (_installed is not null) LoadProgramsAsync().Forget("programs after install");
    }

    // ---------------- any package from winget ----------------

    public ObservableCollection<WingetResultRow> SearchResults { get; } = [];
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private string? _searchNote;

    /// <summary>What winget printed for an install from the search, under the results (the page's own output box is below the long list).</summary>
    [ObservableProperty] private string _searchOutput = "";

    /// <summary>Searches the winget community repository with the trusted winget (a read: nothing is installed).</summary>
    [RelayCommand]
    private async Task SearchWingetAsync()
    {
        if (IsSearching) return;
        var query = WingetQuery.Trim();
        if (!Winget.IsSafeQuery(query))
        {
            SearchNote = Loc.Instance["Apps_SearchInvalid"];
            return;
        }
        if (_winget is null)
        {
            SearchNote = Loc.Instance["Apps_NoWinget"];
            return;
        }
        IsSearching = true;
        SearchNote = Loc.Instance["Apps_Searching"];
        SearchResults.Clear();
        try
        {
            var found = await Winget.SearchAsync(services.Context.Processes, _winget, query, CancellationToken.None);
            foreach (var p in found) SearchResults.Add(new WingetResultRow(p));
            SearchNote = found.Count == 0 ? Loc.Instance.Format("Apps_SearchNone", query) : Loc.Instance.Format("Apps_SearchCount", found.Count);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or TimeoutException)
        {
            SearchNote = Loc.Instance.Format("Result_Error", ex.Message);
        }
        finally
        {
            IsSearching = false;
        }
    }

    /// <summary>
    /// Installs a package from the search after a confirmation that says Tunero did not review it: for the whole PC where
    /// the package offers that, else (only a per-user installer) for the signed-in user in winget's own window.
    /// </summary>
    [RelayCommand]
    private async Task InstallFoundAsync(WingetResultRow? row)
    {
        if (row is null || row.IsInstalling) return;
        if (_winget is null)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance.Format("Apps_FoundConfirmTitle", row.Name), Loc.Instance.Format("Apps_FoundConfirmText", row.Name, row.Package.Id),
                Loc.Instance["Apps_Install"])) return;
        var app = new AppEntry { Id = row.Package.Id, Name = row.Name, WingetScope = "machine" };
        var installed = false;
        row.IsInstalling = true;
        row.StateText = Loc.Instance["Apps_Installing"];
        var progress = new LiveOutput(text => SearchOutput = text, OutputMax).Progress;
        try
        {
            var winget = _winget;
            if (!await RunWorkAsync($"install {app.Id} (search)", async () =>
                {
                    var code = await Winget.InstallAsync(services.Context.Processes, winget, app, progress, CancellationToken.None);
                    if (code == Winget.NoApplicableInstaller && _wingetForUser is { } forUser)
                    {
                        // Only a per-user installer: it runs as the signed-in user, in winget's own window.
                        var path = Winget.InstallForUser(forUser, new AppEntry { Id = app.Id, Name = app.Name, Scope = AppScope.User, WingetScope = "user" }, services.Elevation);
                        row.StateText = path == DeElevatedLauncher.Path.Failed ? Loc.Instance.Format("Result_Error", "winget") : Loc.Instance["Apps_StartedForUser"];
                    }
                    else
                    {
                        installed = Winget.IsSuccess(code);
                        row.StateText = installed ? Loc.Instance["Apps_Installed"] : Loc.Instance.Format("Apps_Failed", $"0x{code:X8}");
                    }
                }))
                row.StateText = "";
        }
        finally
        {
            row.IsInstalling = false;
        }
        // A package of the reviewed list installed from the search shows as installed there too.
        if (installed) ReadProgramsAfterInstall();
    }

    [RelayCommand]
    private void OpenDriverPage(string? url)
    {
        if (url is not null) Owner.OpenLink(url);
    }
}
