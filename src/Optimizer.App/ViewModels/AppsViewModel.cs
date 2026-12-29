using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Install &amp; update: the reviewed app list with winget, any package from winget, the package managers and the
/// drivers. The installed programs come from Remove apps' view model (<see cref="ProgramsViewModel"/>), which this
/// page's load reads too.
/// </summary>
public sealed partial class AppsViewModel(IPageHost owner, AppServices services, IDialogs dialogs, PackageUpdates? packageRuns = null,
    ProgramsViewModel? programsPage = null) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Apps];

    /// <summary>The page installs programs, among them game launchers and the runtimes games need.</summary>
    protected override Optimizer.Core.Hardware.StaleParts WorkMakesStale => Optimizer.Core.Hardware.StaleParts.Current | Optimizer.Core.Hardware.StaleParts.Programs;

    /// <summary>
    /// The scan result gives the board maker for the driver update links, and the installed state of the catalog apps until
    /// the programs were read (<see cref="ProgramsViewModel.Installed"/>).
    /// </summary>
    protected override bool UsesProfile => true;

    /// <summary>The installed programs: the window's Remove apps view model, or one of this page's own where a test gives none.</summary>
    private readonly ProgramsViewModel _programs = programsPage ?? new ProgramsViewModel(owner, services, dialogs);

    /// <summary>Reads the drivers (a WMI query); tests give their own.</summary>
    internal Func<IReadOnlyList<DriverRow>> ReadDrivers { get; init; } = DriverInventory.Read;

    /// <summary>Reads the connected devices that do not work (the same list as the check A.problemDevices); tests give their own.</summary>
    internal Func<IReadOnlyList<ProblemDevice>> ReadProblemDevices { get; init; } = ProblemDevices.Read;

    /// <summary>The goal of the usage profile ("gaming", "everyday", ...), which orders the app categories; null: the catalog's order.</summary>
    internal Func<string?> UsageGoal { get; init; } = () => null;

    [ObservableProperty] private bool _isUpdatingAll;

    /// <summary>The packages winget can update, from the last "Check for updates" (null: not checked in this session).</summary>
    private IReadOnlyList<WingetUpgrade>? _upgrades;

    [ObservableProperty] private bool _isCheckingUpdates;

    /// <summary>"Updates available: 2", "All installed apps of the list are up to date", or why the check failed.</summary>
    [ObservableProperty] private string? _updatesText;

    /// <summary>
    /// Asks winget which installed packages have a newer version in its repository (it reads its catalog from Microsoft;
    /// started by the user, nothing is installed) and marks the list's apps: Update shows only on rows it found one for.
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
            await ReadLeftOutAsync(winget);
            ShowUpgrades();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"update check failed: {ex.Message}");
            UpdatesText = WingetText.Failed("Apps_CheckUpdatesFailed", ex);
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    private void ShowUpgrades()
    {
        if (_upgrades is { } upgrades)
            foreach (var row in Apps)
                row.ShowUpdate(upgrades.FirstOrDefault(u => string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)));
        UpdateUpgradesText();
    }

    /// <summary>The count line from what is still to update (also after one app was updated from its row).</summary>
    private void UpdateUpgradesText()
    {
        ShowUpgradeRows();
        if (_upgrades is not { } upgrades) return;
        var listed = Apps.Count(r => r.AvailableVersion is not null);
        // Update all also updates what winget installed outside this list: the count names both.
        UpdatesText = upgrades.Count == 0 ? Loc.Instance["Apps_NoUpdates"]
            : Loc.Instance.Format("Apps_UpdatesFound", upgrades.Count, listed);
    }

    /// <summary>
    /// Every package manager Update all may run, one after the other (<see cref="PackageUpdates"/>): winget, Chocolatey from
    /// its checked folder, Scoop and the Microsoft Store as the signed-in user. One question names them all. The Store's window
    /// opens only after a question of its own, which comes when its command line could not do it or did not finish.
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
        // The question names what winget leaves out: a pin can come from a terminal too, so it is read now. Without internet winget
        // tries its source for 10 to 20 seconds first, and the click seemed to do nothing: then the question names what is known.
        if (!_managerDemo && _winget is { } pinned && plan.Any(m => m.Kind == ManagerKind.Winget)) await ReadLeftOutAsync(pinned, LeftOutLimit);
        if (!dialogs.Ask(Loc.Instance["Apps_UpdateAllTitle"], PackageUpdates.ConfirmText(plan, [.. _leftOut.Select(p => p.Name)]), Loc.Instance["Apps_UpdateAll"])) return;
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
        var hasStore = plan.Any(m => m.Kind == ManagerKind.Store);
        StoreAnswer? store = null;
        try
        {
            // No Stop: ending a package manager in the middle of an installer can leave a program half updated.
            ran = await RunWorkAsync("update all apps", Loc.Instance["Work_UpdateApps"], async work =>
            {
                banner = work;
                output.AddRange(await PackageRuns.RunAllAsync(plan, output.Progress));
                if (hasStore) store = await PackageRuns.UpdateStoreAsync(output.Progress);
            }, slow: true);
        }
        finally
        {
            IsUpdatingAll = false;
            // A run may have updated some apps, so what the last check found no longer holds: no row offers Update until
            // the next check. A run that was refused (another change was running) changed nothing, so the check stays.
            if (ran && _upgrades is not null)
            {
                _upgrades = null;
                ShowUpgradeRows();
                UpdatesText = null;
                foreach (var row in Apps) row.ForgetUpdateCheck();
            }
        }
        // The new versions in Installed programs and the search.
        if (ran) ReadProgramsAfterInstall();
        if (ran && hasStore) output.AddRange(AfterStore(store ?? new(null)));
    }

    /// <summary>What the Store updated and what not, one line each; what it did not finish is a reason to offer its page.</summary>
    private List<string> AfterStore(StoreAnswer store)
    {
        var l = Loc.Instance;
        if (store.Offline) return [l["Apps_StoreOffline"]];
        var lines = new List<string>();
        void Say(string key, IReadOnlyList<string> apps)
        {
            if (apps.Count > 0) lines.Add(l.Format(key, string.Join(", ", apps)));
        }
        if (store.Run is { } run)
        {
            Say("Apps_StoreUpdated", run.Updated);
            // Opening the Store does not help with these: Windows updates no app that is running.
            Say("Apps_StoreRunning", run.Running);
            if (run.Left.Count == 0) return lines.Count > 0 ? lines : [l["Apps_StoreNone"]];
            Say("Apps_StoreNotFinished", run.Left);
        }
        else lines.Add(l["Apps_StoreUnknown"]);
        if (dialogs.Ask(l["Apps_StoreAskTitle"], $"{lines[^1]} {l["Apps_StoreAskText"]}", l["Apps_StoreAskOpen"])) lines.Add(PackageRuns.OpenStore());
        return lines;
    }

    /// <summary>How long the question waits for the names of what winget leaves out (0.4 to 2.4 s with internet).</summary>
    private static readonly TimeSpan LeftOutLimit = TimeSpan.FromSeconds(5);

    /// <summary>The lines an output box of this page keeps (install, update, Update all, Chocolatey); older ones go.</summary>
    private const int OutputMax = 40;

    // Elevated installs only use winget from the protected package folder; per-user installs run as the user and may use the alias.
    private string? _winget;
    private string? _wingetForUser;

    /// <summary>The two copies of winget a load would find (tests, which look for none on this PC).</summary>
    internal void UseWinget(string? trusted, string? forUser) => (_winget, _wingetForUser, _lookedForWinget) = (trusted, forUser, true);

    /// <summary>Installs an app as the signed-in user and waits for winget's exit code; tests give their own.</summary>
    internal Func<string, AppEntry, Task<int?>>? InstallAsUser { get; init; }

    /// <summary>Every app of the reviewed list, in the catalog's order.</summary>
    public ObservableCollection<AppRow> Apps { get; } = [];

    /// <summary>The apps the search and the category filter leave, categories in the order of the usage profile.</summary>
    public ObservableCollection<AppRow> ShownApps { get; } = [];

    public ObservableCollection<DriverItem> Drivers { get; } = [];

    [ObservableProperty] private string _output = "";
    [ObservableProperty] private bool _wingetMissing;

    private IReadOnlyList<DriverRow>? _drivers;

    /// <summary>Null when the device list could not be read: then nothing says that every device works.</summary>
    private IReadOnlyList<ProblemDevice>? _problemDevices;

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
        await _programs.ReadAgainAsync();
        await LoadDriversAsync();
    }

    /// <summary>Reads the drivers and builds their rows, the verdict above them or the reason they could not be read.</summary>
    internal async Task LoadDriversAsync()
    {
        if (_driverDemo is { } demo)
        {
            (_drivers, _problemDevices) = demo;
            ShowDrivers(_drivers);
            return;
        }
        var problems = ReadProblemDevicesAsync();
        (_drivers, _driversFailure) = await ReadDriversAsync();
        _problemDevices = await problems;
        ShowDrivers(_drivers);
    }

    private async Task<IReadOnlyList<ProblemDevice>?> ReadProblemDevicesAsync()
    {
        try
        {
            return await Task.Run(ReadProblemDevices);
        }
        catch (InvalidOperationException ex)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"device states not read: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The drivers, or none and why: a broken or slow WMI fails only this part. The app list stays, and a language switch
    /// does not read everything again for a list that failed.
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

    // A language switch builds the rows from the drivers already read.
    protected override Task RelabelAsync()
    {
        if (_drivers is null) return LoadAsync();
        ShowManagers();
        ShowApps();
        RelabelFilters();
        SayDriverUpdates(_driverUpdatesSay);
        ShowDrivers(_drivers);
        // A result being installed, or showing how its install went, keeps its row: the install writes to it.
        for (var i = 0; i < SearchResults.Count; i++)
            if (SearchResults[i] is { IsInstalling: false, StateText.Length: 0 } idle) SearchResults[i] = new WingetResultRow(idle.Package);
        if (!IsSearching && SearchResults.Count > 0) SearchNote = Loc.Instance.Format("Apps_SearchCount", SearchResults.Count);
        return Task.CompletedTask;
    }

    /// <summary>The rows of the reviewed list (internal for tests, which read no programs: the scan result's list is empty there).</summary>
    internal void ShowApps()
    {
        // From the first rows on, every read of the programs (Refresh on Remove apps, an uninstall) updates their installed state.
        if (!_followsPrograms)
        {
            _followsPrograms = true;
            _programs.InstalledRead += RefreshInstalled;
        }
        var lang = Lang;
        var programs = _programs.Installed ?? Owner.Profile?.Extras?.Programs ?? [];
        // A row whose install or update runs stays the same object: that run writes its progress and result to it.
        var running = new Dictionary<string, AppRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in Apps)
            if (r.IsInstalling) running[r.App.Id] = r;
        Apps.Clear();
        foreach (var a in CatalogData.Current.Apps.Apps)
            Apps.Add(running.TryGetValue(a.Id, out var busy) ? busy : NewRow(a, lang, a.IsInstalled(programs) || _installedHere.Contains(a.Id)));
        SelectedCount = Apps.Count(r => r.IsSelected);
        OnPropertyChanged(nameof(InstallSelectedText));
        foreach (var row in Apps) row.Icon = row.Installed ? _programs.IconOf(row.App) : null;
        ShowUpgrades();
        FilterApps();
    }

    private bool _followsPrograms;

    /// <summary>
    /// After a read of the programs: rows of the app list whose installed state changed (installed here, removed in
    /// Installed programs, or outside Tunero) follow it. Only those rows change; the rest keep their state lines, and a
    /// row whose install or update runs is left to that run.
    /// </summary>
    private void RefreshInstalled()
    {
        if (_programs.Installed is not { } programs) return;
        foreach (var row in Apps)
        {
            if (row.IsInstalling) continue;
            var now = row.App.IsInstalled(programs);
            row.Icon = now ? _programs.IconOf(row.App) : null;
            // Found by its pattern: from here on the read alone says whether the app is there.
            if (now) _installedHere.Remove(row.App.Id);
            else if (_installedHere.Contains(row.App.Id)) continue;
            if (now == row.Installed) continue;
            row.Installed = now;
            row.StateText = now ? Loc.Instance["Apps_Installed"] : "";
            if (now && _upgrades is { } upgrades) row.ShowUpdate(upgrades.FirstOrDefault(u => string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)));
        }
    }

    /// <summary>
    /// Apps winget installed from this page that no read of the programs has found yet. The catalog cannot detect every
    /// app (DirectX registers no program, and a pattern can miss the name an installer registers): the read that follows
    /// an install would turn such a row back to "not installed" a moment after winget reported success.
    /// </summary>
    private readonly HashSet<string> _installedHere = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>winget reported success for this row's app.</summary>
    internal void ShowInstalled(AppRow row)
    {
        _installedHere.Add(row.App.Id);
        row.Installed = true;
        row.StateText = Loc.Instance["Apps_Installed"];
    }

    /// <summary>
    /// winget installed these apps of the list outside this page (the first sign-in of the install media, PawnIO on
    /// Health): their rows show it, and the programs are read again. A read that runs now may have started before the
    /// install, so another one follows it.
    /// </summary>
    internal void InstalledElsewhere(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0) return;
        // Also for rows this page builds later.
        _installedHere.UnionWith(ids);
        foreach (var row in Apps.Where(r => ids.Contains(r.App.Id, StringComparer.OrdinalIgnoreCase))) ShowInstalled(row);
        if (_programs.Loading.IsCompleted) ReadProgramsAfterInstall();
        else _programs.ReloadAsync().Forget("programs after install");
    }

    // ---------------- finding an app in the reviewed list ----------------

    /// <summary>The one search field of the tab: it filters the reviewed list as the user types, and Search winget looks it up in all of winget.</summary>
    [ObservableProperty] private string _wingetQuery = "";

    partial void OnWingetQueryChanged(string value) => FilterApps();

    /// <summary>
    /// The category options in the new language. A box that gets options with other texts drops its selection with the
    /// old ones and writes null into the property it is bound to (the box stood empty and the list showed everything
    /// again): the choice is put back after the list.
    /// </summary>
    internal void RelabelFilters()
    {
        var category = AppCategory ?? "";
        OnPropertyChanged(nameof(AppCategories));
        AppCategory = category;
    }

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
        var board = Owner.Profile is { } pc ? Optimizer.Core.Docs.CommonParams.SupportPage(pc, CatalogData.Current) : null;
        DriversError = _driversFailure is { } failure ? Loc.Instance.Format("Drv_ReadFailed", failure) : null;
        Drivers.Clear();
        // First what does not work at all, whatever its class: a device without a driver has none and is in no list below.
        var problems = _problemDevices ?? [];
        foreach (var d in problems)
            Drivers.Add(DriverItem.Of(d) with
            {
                GroupHeader = Drivers.Count == 0 ? Loc.Instance["Drv_GroupProblem"] : null,
                GroupUrl = Drivers.Count == 0 && !string.IsNullOrEmpty(board) ? board : null,
                Page = this,
                DeviceId = d.InstanceId,
                NeedsDriver = d.HasNoDriver,
                Offer = _offers.GetValueOrDefault(d.InstanceId),
                CanGoBack = drivers.FirstOrDefault(r => r.DeviceId.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase)) is { } row && DriverOffers.CanGoBack(row),
            });
        drivers = drivers.Where(d => !problems.Any(p => p.InstanceId.Equals(d.DeviceId, StringComparison.OrdinalIgnoreCase))).ToList();
        var today = DateTime.Today;
        // One link per update source instead of one per driver: most chipset rows lead to the same Intel page. Sources
        // keep the order of their first driver; then the drivers without a known source, and last what is part of Windows.
        var groups = drivers.GroupBy(d => (Url: DriverInventory.UpdateUrl(d, board), Windows: DriverInventory.IsPartOfWindows(d)))
            .OrderBy(g => g.Key.Windows).ThenBy(g => g.Key.Url is null);
        foreach (var g in groups)
        {
            var first = true;
            foreach (var d in g)
            {
                var url = g.Key.Url;
                var days = d.AgeDays(today);
                var old = DriverItem.IsOld(days, d.Class);
                var offer = _offers.GetValueOrDefault(d.DeviceId);
                // "Check for an update" only as long as none was found.
                var (date, age) = g.Key.Windows ? ("", "") : DriverItem.Describe(d.Date, days, old && offer is null);
                Drivers.Add(new DriverItem(d.Device, Loc.Instance[$"DrvClass_{d.Class}"] is var c && c != $"DrvClass_{d.Class}" ? c : d.Class,
                    d.Provider ?? "", d.Version ?? "", date, age, old)
                {
                    GroupHeader = !first ? null : g.Key.Windows ? Loc.Instance["Drv_GroupWindows"] : GroupTitle(url),
                    GroupUrl = first ? url : null,
                    Page = this,
                    DeviceId = d.DeviceId,
                    Offer = offer,
                    CanGoBack = DriverOffers.CanGoBack(d),
                });
                first = false;
            }
        }
        ShowOtherDevices();
        DriversSummary = Summary(Drivers, _driversFailure is null && _problemDevices is not null);
    }

    /// <summary>
    /// One verdict for the tab: which devices do not work, else which graphics, network or audio drivers are older than two
    /// years (the rule that marks a row old), else that neither is the case. That last one needs both reads.
    /// </summary>
    internal static string? Summary(IReadOnlyCollection<DriverItem> drivers, bool read)
    {
        static string? Names(string key, IEnumerable<DriverItem> rows) =>
            rows.Select(d => d.Device).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } names ? Loc.Instance.Format(key, string.Join(", ", names)) : null;
        return Names("Drv_SummaryProblem", drivers.Where(d => d.IsProblem)) ?? (!read ? null : Names("Drv_SummaryOld", drivers.Where(d => d.Old)) ?? Loc.Instance["Drv_SummaryOk"]);
    }

    /// <summary>Who the update link leads to, for the group heading.</summary>
    private static string GroupTitle(string? url) =>
        url is null ? Loc.Instance["Drv_GroupOther"]
        : url.Contains("nvidia.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "NVIDIA")
        : url.Contains("amd.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "AMD")
        : url.Contains("intel.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "Intel")
        : Loc.Instance["Drv_GroupBoard"];

    // Both take any item of the list, not only app rows: scrolled to its end, WPF reuses a row's container for the links below
    // the rows and asks the row's commands about them, and a command typed to app rows throws then.
    [RelayCommand]
    private async Task InstallAsync(object? item)
    {
        if (item is not AppRow row) return;
        if ((row.PerUser ? _wingetForUser : _winget) is not { } found)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        row.IsInstalling = true;
        row.StateText = Loc.Instance["Apps_Installing"];
        var progress = new LiveOutput(text => Output = text, OutputMax).Progress;
        try
        {
            var installer = new AppInstaller(services, _winget ?? found, _wingetForUser, InstallAsUser);
            if (!await RunWorkAsync($"install {row.App.Id}", async () =>
                {
                    var result = await installer.InstallAsync(row.App, reviewed: true, progress);
                    if (result.State == AppInstallState.Installed) ShowInstalled(row);
                    else (row.Installed, row.StateText) = (false, result.Text);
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
    private async Task UpdateAppAsync(object? item)
    {
        if (item is not AppRow { CanUpdate: true } row) return;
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
                        : WingetText.Failed("Apps_UpdateFailed", code);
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
        if (_programs.Installed is not null) _programs.LoadProgramsAsync().Forget("programs after install");
    }

    [RelayCommand]
    private void OpenDriverPage(string? url)
    {
        if (url is not null) Owner.OpenLink(url);
    }
}
