using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>How much of the app a place or a section belongs to: both views, or the full view only.</summary>
public enum ViewLevel { Simple, Full }

/// <summary>The entries of the navigation, in its order.</summary>
public enum Place
{
    Overview, Fix, Space, Apps, Startup, Tweaks, Games, Measure, ThisPc, Reinstall, Changes, Settings,
}

/// <summary>One part of a place: a page, or one tab of it.</summary>
/// <param name="NameKey">The string key of its name: over the page, in the search (<see cref="SearchIndex.PageEntries"/>) and in messages.</param>
/// <param name="Tab">The tab of the page; null: the whole page, which shows its own tabs if it has some.</param>
/// <param name="HintKey">The string key of the line under the title, for a page that shows one per tab (<see cref="MainViewModel.SectionHint"/>); null: the page has its own.</param>
/// <param name="HintMoreKey">What the info button after that line adds.</param>
public sealed record PlaceSection(string NameKey, Page Page, int? Tab, ViewLevel Level, string? HintKey = null, string? HintMoreKey = null)
{
    public string Name => Loc.Instance[NameKey];
}

/// <summary>An entry of the navigation: what somebody wants to do, with the parts that serve it.</summary>
/// <param name="Level">Full: the entry shows only in the full view; a link or the search still opens its sections.</param>
/// <param name="Footer">Below the list, always in view.</param>
/// <param name="LineBefore">In the full view a thin line stands above it, above the first one of the footer in both views.</param>
public sealed record PlaceInfo(Place Id, string NameKey, SymbolRegular Icon, ViewLevel Level, bool Footer, bool LineBefore, PageBadge? Badge, IReadOnlyList<PlaceSection> Sections)
{
    public string Name => Loc.Instance[NameKey];
}

/// <summary>
/// The navigation in one list. The pages and their tabs (<see cref="PageRegistry"/>) say how something is shown and read;
/// the places say where somebody finds it. Every page and every tab stands in exactly one section, so whatever opens a
/// page (the search, a link, a developer switch) leads to a place.
/// </summary>
public static class PlaceRegistry
{
    private const ViewLevel Simple = ViewLevel.Simple, Full = ViewLevel.Full;

    /// <summary>
    /// Named after what somebody wants to do, not after the tool that does it: first what is wrong, then room and apps, then
    /// what Windows does by itself, and last what only the full view has. In the footer the way back from every change is
    /// always in view, without a count: a number that never goes away reads as something to fix.
    /// </summary>
    public static readonly IReadOnlyList<PlaceInfo> All =
    [
        new(Place.Overview, "Nav_Dashboard", SymbolRegular.Home24, Simple, Footer: false, LineBefore: false,
            new(nameof(MainViewModel.OverviewBadge), InfoBadgeSeverity.Caution),
            [new("Nav_Dashboard", Page.Overview, null, Simple)]),
        new(Place.Fix, "Place_Fix", SymbolRegular.Wrench24, Simple, Footer: false, LineBefore: false, null,
        [
            new("Section_Symptoms", Page.Symptoms, null, Simple, "Section_SymptomsHint"),
            new("Section_Repairs", Page.Tools, ToolsViewModel.TabFixes, Simple, "Section_RepairsHint"),
            new("Section_Network", Page.Tools, ToolsViewModel.TabNetwork, Full, "Section_NetworkHint"),
        ]),
        new(Place.Space, "Place_Space", SymbolRegular.Broom24, Simple, Footer: false, LineBefore: true, null,
        [
            new("Section_Cleanup", Page.Cleanup, null, Simple),
            new("Section_Storage", Page.Storage, null, Simple),
        ]),
        new(Place.Apps, "Place_Apps", SymbolRegular.Apps24, Simple, Footer: false, LineBefore: false, null,
        [
            new("Programs_Title", Page.Debloat, 1, Simple, "Programs_Hint", "Programs_HintMore"),
            new("Section_WindowsApps", Page.Debloat, 0, Simple, "Debloat_Hint"),
            new("Section_GetApps", Page.Apps, 0, Simple, "Apps_Hint"),
            new("Drv_Title", Page.Apps, 1, Full, "Drv_Hint"),
            new("Feat_Title", Page.Tools, ToolsViewModel.TabFeatures, Full, "Feat_Hint"),
        ]),
        new(Place.Startup, "Nav_Startup", SymbolRegular.Rocket24, Simple, Footer: false, LineBefore: true, null,
        [
            new("Section_StartPrograms", Page.Startup, (int)StartupTab.SignIn, Simple, "Section_StartProgramsHint", "Startup_HintMore"),
            new("Section_Tasks", Page.Services, ServicesViewModel.TabTasks, Full, "Section_TasksHint", "Task_Hint"),
            new("Section_Services", Page.Services, ServicesViewModel.TabServices, Full, "Svc_Hint", "Svc_Rules"),
            new("Section_StartDrivers", Page.Startup, (int)StartupTab.Drivers, Full, "Section_StartDriversHint", "Startup_DriversHint"),
            new("Section_StartMore", Page.Startup, (int)StartupTab.Advanced, Full, "Section_StartMoreHint", "Startup_AdvancedHint"),
            new("Section_StartTimes", Page.Startup, (int)StartupTab.BootTimes, Full, "Section_StartTimesHint", null),
            new("Prio_Title", Page.Tools, ToolsViewModel.TabPriorities, Full, "Prio_Hint", "Prio_HintMore"),
        ]),
        new(Place.Tweaks, "Nav_Tweaks", SymbolRegular.Options24, Simple, Footer: false, LineBefore: false, null,
        [
            new("Section_Tweaks", Page.Tweaks, null, Simple),
            new("PowerSleep_Title", Page.Tools, ToolsViewModel.TabPower, Simple, "PowerSleep_Hint"),
            new("Section_Setups", Page.Setups, null, Full),
            new("Section_PowerPlan", Page.PowerPlan, null, Full),
        ]),
        new(Place.Games, "Nav_Games", SymbolRegular.Games24, Simple, Footer: false, LineBefore: false, null,
        [
            new("Nav_Games", Page.Games, GamesViewModel.TabGames, Simple, "Games_Hint", "Games_HintMore"),
            new("Section_GraphicsDriver", Page.Games, GamesViewModel.TabDriver, Full, "Section_GraphicsDriverHint"),
        ]),
        new(Place.Measure, "Place_Measure", SymbolRegular.TopSpeed24, Full, Footer: false, LineBefore: true, null,
        [
            new("Section_Speed", Page.Performance, null, Full),
            new("Delays_Title", Page.DriverDelays, null, Full),
        ]),
        new(Place.ThisPc, "Place_ThisPc", SymbolRegular.Desktop24, Full, Footer: false, LineBefore: false, null,
        [
            new("Health_Stability", Page.Health, HealthViewModel.TabStability, Full),
            new("Health_Protection", Page.Health, HealthViewModel.TabProtection, Full),
            new("Section_Condition", Page.Health, HealthViewModel.TabCondition, Full),
            new("Section_Hardware", Page.Hardware, null, Full),
        ]),
        new(Place.Reinstall, "Nav_InstallMedia", SymbolRegular.UsbStick24, Full, Footer: false, LineBefore: false, null,
            [new("Nav_InstallMedia", Page.InstallMedia, null, Full)]),
        new(Place.Changes, "Nav_Changes", SymbolRegular.History24, Simple, Footer: true, LineBefore: true, null,
            [new("Nav_Changes", Page.Changes, null, Simple)]),
        new(Place.Settings, "Nav_Settings", SymbolRegular.Settings24, Simple, Footer: true, LineBefore: false,
            // A new version is available: the update is under Settings > Updates.
            new(nameof(MainViewModel.SettingsBadge), InfoBadgeSeverity.Attention),
            [new("Nav_Settings", Page.Settings, null, Simple)]),
    ];

    public static PlaceInfo Of(Place place) => All[(int)place];

    /// <summary>
    /// The place and the section that show this page with this tab. Without a tab, or for a page that stands as a whole: the
    /// first section that shows a part of it.
    /// </summary>
    public static (PlaceInfo Place, PlaceSection Section) At(Page page, int? tab = null)
    {
        foreach (var place in All)
            foreach (var section in place.Sections)
                if (section.Page == page && (tab is null || section.Tab is null || section.Tab == tab)) return (place, section);
        throw new ArgumentException($"no place shows {page}, tab {tab}");
    }

    /// <summary>The section a string key names, by its own name or, for the first one, by its place's; null for any other key.</summary>
    public static PlaceSection? Section(string? nameKey) =>
        All.SelectMany(p => p.Sections).FirstOrDefault(s => s.NameKey == nameKey) ?? All.FirstOrDefault(p => p.NameKey == nameKey)?.Sections[0];

    /// <summary>"Startup, Services": the place and its section, or only the place where it has one name for both.</summary>
    public static string NameOf((PlaceInfo Place, PlaceSection Section) at) =>
        at.Place.Sections.Count == 1 || at.Place.Name == at.Section.Name ? at.Place.Name : $"{at.Place.Name}, {at.Section.Name}";

    /// <summary>The place with this name (<c>--page</c>), in any case; null for any other text.</summary>
    public static PlaceInfo? Named(string? name) => name is null ? null : All.FirstOrDefault(p => string.Equals(p.Id.ToString(), name, StringComparison.OrdinalIgnoreCase));
}
