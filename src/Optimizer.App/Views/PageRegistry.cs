using System.Windows.Input;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>The tabs of a page: how the window's code reads and sets the open one (the view model property its tab control is bound to).</summary>
/// <param name="Count">How many tabs there are, counted from 0.</param>
/// <param name="SearchTabs">
/// Which tab a search result opens, by the start of its string key, the first match ("" for all others); a key without a
/// match leaves the tab as it is.
/// </param>
public sealed record PageTabs(int Count, Func<MainViewModel, int> Get, Action<MainViewModel, int> Set, IReadOnlyList<(string KeyPrefix, int Tab)> SearchTabs)
{
    /// <summary>The tab with the tool or setting of this string key; null: whichever is open.</summary>
    public int? TabOf(string key) =>
        SearchTabs.Where(t => key.StartsWith(t.KeyPrefix, StringComparison.Ordinal)).Select(t => (int?)t.Tab).FirstOrDefault();
}

/// <summary>The count on a place's navigation item: the <see cref="MainViewModel"/> property with its text (null: no badge) and its color.</summary>
public sealed record PageBadge(string Property, InfoBadgeSeverity Severity);

/// <summary>
/// One page of the window and everything the rest of the app has to know about it. Every field is required, also where the
/// answer is null or "no": a new page that forgets one does not compile, and PageRegistryTests checks that the answers fit
/// together.
/// </summary>
public sealed record PageInfo(Page Id, Type View)
{
    /// <summary>The view models with data of their own that the page shows; none for a page that shows only the scan or the settings.</summary>
    public required Func<MainViewModel, IReadOnlyList<PageViewModel>> ViewModels { get; init; }

    /// <summary>What opening the page does, such as reading its own data the first time; null: nothing.</summary>
    public required Func<MainViewModel, Task>? Load { get; init; }

    /// <summary>What F5 reads again; null: a new scan.</summary>
    public required Func<MainViewModel, ICommand?>? Reload { get; init; }

    /// <summary>What is read in the background after the first scan (<see cref="MainViewModel.PreloadPagesAsync"/>); null: only when the page opens.</summary>
    public required Func<MainViewModel, PageViewModel>? Preload { get; init; }

    /// <summary>
    /// The place in the order pages are built ahead of their first visit (<see cref="MainWindow.BuildPagesAheadAsync()"/>) and
    /// read ahead, the ones opened most first; null: the page the window starts on.
    /// </summary>
    public required int? BuildAhead { get; init; }

    /// <summary>The page's view models build rows from the scan's result: a new one is handed to them (<see cref="PageViewModel.OnProfileChanged"/>).</summary>
    public required bool FollowsScan { get; init; }

    /// <summary>
    /// The parts of the last scan the page shows: opening it after a change elsewhere to one of them reads the PC again
    /// (<see cref="MainViewModel.MarkStale"/>). None: the page reads what it shows itself, or shows nothing that goes stale.
    /// </summary>
    public required StaleParts RereadsAfter { get; init; }

    public required PageTabs? Tabs { get; init; }

    /// <summary>Other names <c>--page</c> takes besides <see cref="Id"/>, such as those of pages that were merged into this one.</summary>
    public required IReadOnlyList<string> Aliases { get; init; }

    /// <summary>Whether <paramref name="name"/> is this page's name or one of its aliases, in any case.</summary>
    public bool IsNamed(string name) => Aliases.Prepend(Id.ToString()).Contains(name, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Every page in one list: the view model, the search and the developer switches go by it. Where a page stands in the window says <see cref="PlaceRegistry"/>.</summary>
public static class PageRegistry
{
    private static readonly Func<MainViewModel, IReadOnlyList<PageViewModel>> NoData = _ => [];

    /// <summary>For a page that lists the results of the checks: any change can solve one.</summary>
    private const StaleParts Everything = StaleParts.Current | StaleParts.Programs | StaleParts.Outside;

    public static readonly IReadOnlyList<PageInfo> All =
    [
        new(Page.Overview, typeof(OverviewPage))
        {
            ViewModels = NoData, Load = null, Reload = null, Preload = null, BuildAhead = null,
            FollowsScan = false, RereadsAfter = Everything, Tabs = null,
            // Manual checks was a page of its own up to 1.x; its results are the Overview's second list.
            Aliases = ["Advisor"],
        },
        new(Page.Games, typeof(GamesPage))
        {
            ViewModels = vm => [vm.Games], Load = vm => vm.Games.EnsureLoadedAsync(), Reload = null,
            // Reads nothing itself: its rows come from the scan, built so the page is laid out with them ahead of its first
            // visit. Every rebuild of the window builds them again, so it does not follow the scan on its own.
            Preload = vm => vm.Games, BuildAhead = 7,
            FollowsScan = false, RereadsAfter = StaleParts.Programs,
            // The search names a card by its string key and a tweak by its id.
            Tabs = new(GamesViewModel.TabCount, vm => vm.GamesTab, (vm, tab) => vm.GamesTab = tab,
                [("Net_", GamesViewModel.TabDriver), ("nvidia.", GamesViewModel.TabDriver), ("device.", GamesViewModel.TabDriver), ("Games_", GamesViewModel.TabGames), ("Access_", GamesViewModel.TabGames), ("Trial_", GamesViewModel.TabGames)]),
            // Graphics & DNS up to 1.x: its graphics part is the second tab, its DNS part is on Tools.
            Aliases = ["Network"],
        },
        new(Page.Performance, typeof(PerformancePage))
        {
            ViewModels = vm => [vm.Performance], Load = vm => vm.Performance.EnsureLoadedAsync(), Reload = null, Preload = null, BuildAhead = 8,
            FollowsScan = true, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Tweaks, typeof(TweaksPage))
        {
            // The menu of the setups beside the filter
            ViewModels = NoData, Load = vm => vm.Setups.EnsureLoadedAsync(), Reload = null, Preload = null, BuildAhead = 1,
            FollowsScan = false, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Startup, typeof(StartupPage))
        {
            ViewModels = vm => [vm.Startup], Load = vm => vm.Startup.EnsureLoadedAsync(), Reload = vm => vm.Startup.ReloadCommand,
            Preload = vm => vm.Startup, BuildAhead = 2,
            FollowsScan = false, RereadsAfter = StaleParts.None,
            // The search picks the tab of a program itself (StartupViewModel.Reveal).
            Tabs = new(StartupViewModel.TabCount, vm => vm.Startup.SelectedTab, (vm, tab) => vm.Startup.SelectedTab = tab, []), Aliases = [],
        },
        new(Page.Debloat, typeof(DebloatPage))
        {
            // Remove apps also lists the installed programs, which the Programs view model reads.
            ViewModels = vm => [vm.Debloat, vm.Programs],
            Load = vm => Task.WhenAll(vm.Debloat.EnsureLoadedAsync(), vm.Programs.EnsureLoadedAsync()),
            Reload = vm => vm.DebloatTab == 1 ? vm.Programs.LoadProgramsCommand : vm.Debloat.ReloadCommand,
            // The programs are read ahead by Install & update, which needs them too.
            Preload = vm => vm.Debloat, BuildAhead = 4,
            FollowsScan = true, RereadsAfter = StaleParts.None,
            Tabs = new(2, vm => vm.DebloatTab, (vm, tab) => vm.DebloatTab = tab, [("Programs_", 1), ("", 0)]), Aliases = [],
        },
        new(Page.Cleanup, typeof(CleanupPage))
        {
            ViewModels = vm => [vm.Cleanup], Load = vm => vm.Cleanup.OpenAsync(), Reload = vm => vm.Cleanup.ReloadCommand,
            Preload = vm => vm.Cleanup, BuildAhead = 5,
            FollowsScan = false, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Storage, typeof(StoragePage))
        {
            // Opening reads only the drive list; F5 reads it again (an analysis runs only on Analyze). Nothing to read ahead.
            ViewModels = vm => [vm.Storage], Load = vm => vm.Storage.EnsureLoadedAsync(), Reload = vm => vm.Storage.ReloadCommand,
            Preload = null, BuildAhead = 12,
            FollowsScan = false, RereadsAfter = StaleParts.None,
            Tabs = new(StorageViewModel.TabCount, vm => vm.Storage.Tab, (vm, tab) => vm.Storage.Tab = tab,
                [("Storage_TabDuplicates", StorageViewModel.TabDuplicates), ("Storage_TabGrown", StorageViewModel.TabGrown)]),
            Aliases = [],
        },
        new(Page.Apps, typeof(AppsPage))
        {
            ViewModels = vm => [vm.Apps],
            Load = vm =>
            {
                vm.Apps.FollowUsage();   // the profile may have changed while the page was hidden (MainViewModel.Rebuild)
                return vm.Apps.EnsureLoadedAsync();
            },
            Reload = vm => vm.Apps.ReloadCommand, Preload = vm => vm.Apps, BuildAhead = 3,
            FollowsScan = true, RereadsAfter = StaleParts.None,
            Tabs = new(2, vm => vm.AppsTab, (vm, tab) => vm.AppsTab = tab, [("Drv_", 1), ("", 0)]), Aliases = [],
        },
        new(Page.Health, typeof(HealthPage))
        {
            ViewModels = vm => [vm.Health], Load = vm => vm.Health.EnsureLoadedAsync(), Reload = null, Preload = null, BuildAhead = 11,
            FollowsScan = true, RereadsAfter = Everything,
            Tabs = new(HealthViewModel.TabCount, vm => vm.HealthTab, (vm, tab) => vm.HealthTab = tab,
            [
                ("Health_Protection", HealthViewModel.TabProtection), ("Health_Disks", HealthViewModel.TabCondition),
                ("Health_Battery", HealthViewModel.TabCondition), ("Health_Days", HealthViewModel.TabStability),
            ]),
            Aliases = [],
        },
        new(Page.Tools, typeof(ToolsPage))
        {
            ViewModels = vm => [vm.Tools, vm.Network, vm.PowerSleep],
            Load = vm => Task.WhenAll(vm.Tools.EnsureLoadedAsync(), vm.Network.EnsureLoadedAsync(), vm.PowerSleep.EnsureLoadedAsync()),
            // The DNS servers in use are read after a scan, the lists of the other tabs on their own.
            Reload = vm => vm.ToolsTab switch
            {
                ToolsViewModel.TabNetwork => null,
                ToolsViewModel.TabPower => vm.PowerSleep.ReloadCommand,
                _ => vm.Tools.ReloadCommand,
            },
            // Not read ahead: its two DISM lists take about 12 seconds of processor time when elevated, too much to spend on
            // every start for a page that is opened rarely.
            Preload = null, BuildAhead = 14,
            FollowsScan = true, RereadsAfter = StaleParts.None,
            Tabs = new(ToolsViewModel.TabCount, vm => vm.ToolsTab, (vm, tab) => vm.ToolsTab = tab,
            [
                ("Feat_", ToolsViewModel.TabFeatures), ("Prio_", ToolsViewModel.TabPriorities),
                ("PowerSleep_", ToolsViewModel.TabPower),
                ("Net_", ToolsViewModel.TabNetwork), ("network.dns.", ToolsViewModel.TabNetwork),
                .. ToolsViewModel.NetworkFixes.Select(id => ($"Quick_{id}", ToolsViewModel.TabNetwork)),
                ("", ToolsViewModel.TabFixes),
            ]),
            Aliases = [],
        },
        new(Page.Services, typeof(ServicesPage))
        {
            ViewModels = vm => [vm.ServicesPage], Load = vm => vm.ServicesPage.EnsureLoadedAsync(), Reload = vm => vm.ServicesPage.ReloadCommand,
            Preload = vm => vm.ServicesPage, BuildAhead = 6,
            FollowsScan = false, RereadsAfter = StaleParts.None,
            Tabs = new(2, vm => vm.ServicesTab, (vm, tab) => vm.ServicesTab = tab, [("Task_", 1), ("", 0)]), Aliases = [],
        },
        new(Page.InstallMedia, typeof(InstallMediaPage))
        {
            ViewModels = vm => [vm.InstallMedia],
            // Opening builds the lists (regions, keyboards, apps); the catalog is read only on "Check for the newest version".
            Load = vm =>
            {
                vm.InstallMedia.PageShown();   // the free space may have changed since the page was last shown
                return vm.InstallMedia.EnsureLoadedAsync();
            },
            Reload = null, Preload = null, BuildAhead = 15,
            FollowsScan = false, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Changes, typeof(ChangesPage))
        {
            ViewModels = NoData,
            Load = vm =>
            {
                vm.BuildChanges();   // the log of this session goes on while the page is hidden
                vm.Changes.History.Reread();
                return Task.CompletedTask;
            },
            Reload = null, Preload = null, BuildAhead = 9,
            FollowsScan = false, RereadsAfter = StaleParts.None,
            Tabs = new(ChangesViewModel.TabCount, vm => vm.ChangesTab, (vm, tab) => vm.ChangesTab = tab,
                [("Past_", ChangesViewModel.TabHistory), ("Culprit_", ChangesViewModel.TabActive), ("Changes_UndoAll", ChangesViewModel.TabActive)]),
            Aliases = [],
        },
        new(Page.Hardware, typeof(HardwarePage))
        {
            ViewModels = NoData, Load = null, Reload = null, Preload = null, BuildAhead = 10,
            FollowsScan = false, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Settings, typeof(SettingsPage))
        {
            ViewModels = NoData, Load = null, Reload = null, Preload = null, BuildAhead = 13,
            FollowsScan = false, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.DriverDelays, typeof(DriverDelaysPage))
        {
            // Opening reads only the kept results; a measurement starts only on its button, so F5 has nothing to read again.
            ViewModels = vm => [vm.Delays], Load = vm => vm.Delays.EnsureLoadedAsync(), Reload = null, Preload = null, BuildAhead = 16,
            FollowsScan = false, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.PowerPlan, typeof(PowerPlanPage))
        {
            // Reading the plan takes half a second and nobody needs it before the page is open.
            ViewModels = vm => [vm.PowerPlan], Load = vm => vm.PowerPlan.EnsureLoadedAsync(), Reload = vm => vm.PowerPlan.RefreshCommand, Preload = null, BuildAhead = 17,
            FollowsScan = true, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Setups, typeof(SetupsPage))
        {
            ViewModels = vm => [vm.Setups], Load = vm => vm.Setups.EnsureLoadedAsync(), Reload = vm => vm.Setups.ReloadCommand, Preload = null, BuildAhead = 18,
            FollowsScan = true, RereadsAfter = StaleParts.None, Tabs = null, Aliases = [],
        },
        new(Page.Symptoms, typeof(SymptomsPage))
        {
            // The window hands the rows over after every scan (MainViewModel.BuildSymptoms). Second in the navigation, so built first.
            ViewModels = NoData, Load = null, Reload = null, Preload = null, BuildAhead = 0,
            FollowsScan = false, RereadsAfter = Everything, Tabs = null, Aliases = [],
        },
    ];

    /// <summary>The pages with a place in the order of building ahead, in that order.</summary>
    public static readonly IReadOnlyList<PageInfo> Ahead = All.Where(p => p.BuildAhead is not null).OrderBy(p => p.BuildAhead).ToList();

    public static PageInfo Of(Page page) => All.First(p => p.Id == page);

    /// <summary>The page <c>--page</c> names, by its name or an alias; null for any other text.</summary>
    public static PageInfo? Named(string? name) => name is null ? null : All.FirstOrDefault(p => p.IsNamed(name));

    /// <summary>The page shown by a view of this type; null for a type that is no page.</summary>
    public static PageInfo? ForView(Type view) => All.FirstOrDefault(p => p.View == view);
}
