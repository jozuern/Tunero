using System.Globalization;
using System.IO;
using System.Resources;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Search;
using static Optimizer.App.Tests.RealWindow;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App.Tests;

/// <summary>The navigation's places and the two views: what each view offers, where every page is found, and the way back.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class PlaceTests
{
    private static void With(bool full, Action<WindowFixture> test) => SingleThread.Run(async () =>
    {
        using var fixture = new WindowFixture("input.mouseAccelOff");
        fixture.Settings.FullView = full;
        await fixture.Vm.ScanAsync();
        test(fixture);
    });

    /// <summary>A page or a tab in no section could be opened by the search and stand under no name; one in two would have two.</summary>
    [Fact]
    public void EveryPageAndTabHasOnePlace()
    {
        var sections = PlaceRegistry.All.SelectMany(p => p.Sections).ToList();
        foreach (var page in PageRegistry.All)
        {
            var of = sections.Where(s => s.Page == page.Id).ToList();
            if (of is [{ Tab: null }]) continue;
            Assert.NotNull(page.Tabs);
            Assert.Equal(Enumerable.Range(0, page.Tabs.Count).Select(t => (int?)t), of.Select(s => s.Tab).Order());
        }
        foreach (var place in PlaceRegistry.All)
            foreach (var section in place.Sections) Assert.Equal((place, section), PlaceRegistry.At(section.Page, section.Tab));
        Assert.Equal(Enum.GetValues<Place>(), PlaceRegistry.All.Select(p => p.Id));
        // A place of the simple view has something to show there; one of the full view has nothing that belongs in the simple one.
        Assert.All(PlaceRegistry.All, p => Assert.Equal(p.Level == ViewLevel.Simple, p.Sections.Any(s => s.Level == ViewLevel.Simple)));
        Assert.Throws<ArgumentException>(() => PlaceRegistry.At(Page.Services, 7));
    }

    [Fact]
    public void NamesAreThereInBothLanguagesAndDifferInAPlace()
    {
        var strings = new ResourceManager("Optimizer.App.Resources.Strings", typeof(PlaceInfo).Assembly);
        foreach (var culture in new[] { CultureInfo.InvariantCulture, new CultureInfo("de") })
        {
            string Name(string key) => strings.GetResourceSet(culture, true, false)!.GetString(key) is { Length: > 0 } name ? name : throw new InvalidDataException($"{key} ({culture.Name})");
            Assert.Equal(PlaceRegistry.All.Count, PlaceRegistry.All.Select(p => Name(p.NameKey)).Distinct().Count());
            foreach (var place in PlaceRegistry.All) Assert.Equal(place.Sections.Count, place.Sections.Select(s => Name(s.NameKey)).Distinct().Count());
        }
    }

    [Fact]
    public void ANewFileStartsSimpleAndOneOfAnOlderVersionFull()
    {
        var folder = Directory.CreateTempSubdirectory("tunero-view").FullName;
        try
        {
            AppSettings Load(string? text)
            {
                var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".json");
                if (text is not null) File.WriteAllText(file, text);
                return AppSettings.Load(file);
            }
            Assert.False(Load(null).FullView);
            Assert.True(Load("""{ "Theme": "Dark" }""").FullView);
            // Whoever had the paths off up to 1.x still had every page.
            Assert.True(Load("""{ "TechnicalDetails": false }""").FullView);
            Assert.False(Load("""{ "FullView": false }""").FullView);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void EachViewHasItsPlaces() => With(full: false, fixture =>
    {
        Assert.Equal([Place.Overview, Place.Fix, Place.Space, Place.Apps, Place.Startup, Place.Tweaks, Place.Games, Place.Changes, Place.Settings], fixture.Vm.ShownPlaces.Select(p => p.Id));
        fixture.Vm.FullView = true;
        Assert.Equal(Enum.GetValues<Place>(), fixture.Vm.ShownPlaces.Select(p => p.Id));
        Assert.True(fixture.Settings.FullView);
    });

    /// <summary>How the backup's files lie on the drive and what a registry value is interests somebody in the full view.</summary>
    [Fact]
    public void TheChangesPageSpeaksPlainlyInTheSimpleView() => With(full: false, fixture =>
    {
        string[] Texts() => [fixture.Vm.ChangesHint, fixture.Vm.BackupsHint, fixture.Vm.NewAccountsHint];
        var plain = Texts();
        Assert.All(plain, t => Assert.DoesNotMatch("JSON|registry|Registrierung", t));
        var told = new List<string?>();
        fixture.Vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        fixture.Vm.FullView = true;
        Assert.All(Texts().Zip(plain), t => Assert.NotEqual(t.First, t.Second));
        Assert.All(new[] { "ChangesHint", "BackupsHint", "NewAccountsHint" }, name => Assert.Contains(name, told));
    });

    /// <summary>The window lists by hand which of its texts change with the language: one left out would stay in the old one until the view changes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryTextOfTheWindowFollowsTheLanguage(bool full) => With(full, fixture =>
    {
        var xaml = string.Concat(Directory.EnumerateFiles(Path.Combine(CommandLineVerbsTests.Root, "src", "Optimizer.App", "Views"), "*.xaml", SearchOption.AllDirectories).Select(File.ReadAllText));
        var shown = typeof(MainViewModel).GetProperties().Where(p => p.PropertyType == typeof(string) && Regex.IsMatch(xaml, $@"\b{p.Name}\b")).ToList();
        string?[] Texts() => [.. shown.Select(p => (string?)p.GetValue(fixture.Vm))];
        var before = Texts();
        var told = new HashSet<string?>();
        fixture.Vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        var language = Loc.Instance.Language;
        try
        {
            Loc.Instance.SetLanguage(language == "de" ? "en" : "de");
            var changed = shown.Zip(before, Texts()).Where(t => t.Second != t.Third).Select(t => t.First.Name).ToList();
            Assert.Contains(nameof(MainViewModel.BackupsHint), changed);
            Assert.Equal([], changed.Where(name => !told.Contains(name)));
        }
        finally
        {
            Loc.Instance.SetLanguage(language);
        }
    });

    /// <summary>A link or the search can open a place the simple navigation does not list: while it is open it stands there, marked.</summary>
    [Fact]
    public void TheOpenPlaceIsAlwaysInTheNavigation() => With(full: false, fixture =>
    {
        Assert.DoesNotContain(Place.Measure, fixture.Vm.ShownPlaces.Select(p => p.Id));
        fixture.Vm.CurrentPage = Page.Performance;
        Assert.Contains(fixture.Vm.CurrentPlace, fixture.Vm.ShownPlaces);
        Assert.Contains(Place.Measure, fixture.Vm.ShownPlaces.Select(p => p.Id));
        fixture.Vm.CurrentPage = Page.Overview;
        Assert.DoesNotContain(Place.Measure, fixture.Vm.ShownPlaces.Select(p => p.Id));
    });

    /// <summary>Somebody who chose the office goal and has no game is not asked to think about games; the full view has everything.</summary>
    [Fact]
    public void GamesShowsInTheSimpleViewOnlyWhereSomebodyPlays() => With(full: false, fixture =>
    {
        fixture.Vm.SetProfileForSession(fixture.Vm.ProfileOptions.First(o => o.Id == "office"));
        Assert.DoesNotContain(Place.Games, fixture.Vm.ShownPlaces.Select(p => p.Id));
        fixture.Vm.FullView = true;
        Assert.Contains(Place.Games, fixture.Vm.ShownPlaces.Select(p => p.Id));
    });

    [Fact]
    public void ASectionOfTheFullViewOpensInTheSimpleOneAndSaysSo() => With(full: false, fixture =>
    {
        var vm = fixture.Vm;
        vm.AppsTab = 1;
        vm.CurrentPage = Page.Apps;
        Assert.Equal((Place.Apps, "Drv_Title", true), (vm.CurrentPlace.Id, vm.CurrentSection.NameKey, vm.IsBeyondView));
        // Beside those of the simple view.
        Assert.Equal(["Programs_Title", "Section_WindowsApps", "Section_GetApps", "Drv_Title"], vm.Sections.Select(s => s.Section.NameKey));
        Assert.Null(vm.MoreInFullView);
        // A place of the full view shows all it has.
        vm.CurrentPage = Page.Hardware;
        Assert.Equal(PlaceRegistry.Of(Place.ThisPc).Sections, vm.Sections.Select(s => s.Section));
        vm.ShowFullViewCommand.Execute(null);
        Assert.False(vm.IsBeyondView);
        Assert.Equal(Page.Hardware, vm.CurrentPage);
    });

    /// <summary>
    /// What starts by itself: the simple view has the programs, the full one the tasks, the services and the drivers as well,
    /// each in one place. "Services" and "Services at start" were two before.
    /// </summary>
    [Fact]
    public void StartupHasOneSectionForEachKind() => With(full: false, fixture =>
    {
        var vm = fixture.Vm;
        vm.OpenPlace(Place.Startup);
        Assert.Equal("Section_StartPrograms", vm.CurrentSection.NameKey);
        Assert.False(vm.ShowsSections);
        Assert.Equal(["Section_StartPrograms"], PlaceRegistry.Of(Place.Startup).Sections.Where(s => s.Level == ViewLevel.Simple).Select(s => s.NameKey));
        vm.FullView = true;
        Assert.Equal(["Section_StartPrograms", "Section_Tasks", "Section_Services", "Section_StartDrivers", "Section_StartMore", "Section_StartTimes", "Prio_Title"], vm.Sections.Select(s => s.Section.NameKey));
        foreach (var section in vm.Sections)
        {
            vm.OpenSection(section.Section);
            Assert.Equal(section.Section.Page, vm.CurrentPage);
        }
        // Each table is open in exactly one of them.
        vm.OpenSection(vm.Sections[1].Section);
        Assert.Same(vm.ServicesPage.TaskTable, vm.OpenStartTable);
        vm.OpenSection(vm.Sections[2].Section);
        Assert.Same(vm.ServicesPage.ServiceTable, vm.OpenStartTable);
        vm.OpenSection(vm.Sections[3].Section);
        Assert.Same(vm.Startup.Drivers, vm.OpenStartTable);
    });

    /// <summary>What needs some knowledge of the matter is there in the full view only, in its place among the others.</summary>
    [Fact]
    public void DriverDelaysAndPowerPlanAreInTheFullView() => With(full: false, fixture =>
    {
        var vm = fixture.Vm;
        vm.OpenPlace(Place.Tweaks);
        Assert.DoesNotContain("Section_PowerPlan", vm.Sections.Select(s => s.Section.NameKey));
        Assert.Contains(Loc.Instance["Section_PowerPlan"], vm.MoreInFullView);
        vm.FullView = true;
        Assert.Equal(["Section_Tweaks", "PowerSleep_Title", "Section_Setups", "Section_PowerPlan"], vm.Sections.Select(s => s.Section.NameKey));
        // Measure as a whole is a place of the full view.
        Assert.Equal(ViewLevel.Full, PlaceRegistry.Of(Place.Measure).Level);
        vm.OpenPlace(Place.Measure);
        Assert.Equal(["Section_Speed", "Delays_Title"], vm.Sections.Select(s => s.Section.NameKey));
    });

    [Fact]
    public void TheSimpleViewNamesWhatItLeavesOut() => With(full: false, fixture =>
    {
        fixture.Vm.OpenPlace(Place.Apps);
        Assert.Contains(Loc.Instance["Feat_Title"], fixture.Vm.MoreInFullView);
        fixture.Vm.OpenPlace(Place.Space);
        Assert.Null(fixture.Vm.MoreInFullView);
        fixture.Vm.FullView = true;
        fixture.Vm.OpenPlace(Place.Apps);
        Assert.Null(fixture.Vm.MoreInFullView);
    });

    /// <summary>The switch can be used at any time: what is open stays open, with its details.</summary>
    [Fact]
    public void ChangingTheViewKeepsWhatIsOpen() => With(full: true, fixture =>
    {
        var vm = fixture.Vm;
        vm.ServicesTab = 1;
        vm.CurrentPage = Page.Services;
        vm.SelectedItem = vm.Tweaks.FirstOrDefault();
        var (section, item, opened) = (vm.CurrentSection, vm.SelectedItem, 0);
        vm.SectionOpened += (_, _) => opened++;
        vm.SimpleView = true;
        Assert.Equal((section, item, 0), (vm.CurrentSection, vm.SelectedItem, opened));
        Assert.True(vm.IsBeyondView);
    });

    /// <summary>Risky changes stay allowed as chosen, and the simple view offers none of them.</summary>
    [Fact]
    public void RiskyChangesNeedTheFullView() => With(full: true, fixture =>
    {
        fixture.Vm.EnableExpertForSession();
        Assert.True(fixture.Vm.ExpertMode);
        fixture.Vm.FullView = false;
        Assert.Equal((true, false), (fixture.Vm.AllowRisky, fixture.Vm.ExpertMode));
        fixture.Vm.FullView = true;
        Assert.True(fixture.Vm.ExpertMode);
    });

    [Fact]
    public void TheWayBackHasOneStepForEachPartThatWasOpen() => With(full: true, fixture =>
    {
        var vm = fixture.Vm;
        Assert.False(vm.GoBackCommand.CanExecute(null));
        // A link: the tab, then the page.
        vm.ToolsTab = ToolsViewModel.TabPriorities;
        vm.CurrentPage = Page.Tools;
        vm.ToolsTab = ToolsViewModel.TabFeatures;
        vm.Startup.SelectedTab = (int)StartupTab.Drivers;
        vm.CurrentPage = Page.Startup;
        List<string> back = [];
        while (vm.GoBackCommand.CanExecute(null))
        {
            vm.GoBackCommand.Execute(null);
            back.Add(vm.CurrentSection.NameKey);
        }
        Assert.Equal(["Feat_Title", "Prio_Title", "Nav_Dashboard"], back);
        Assert.Equal(Page.Overview, vm.CurrentPage);
    });

    [Fact]
    public void APlaceOpensAtTheSectionItWasLeftAt() => With(full: true, fixture =>
    {
        var vm = fixture.Vm;
        vm.OpenPlace(Place.Apps);
        Assert.Equal("Programs_Title", vm.CurrentSection.NameKey);
        vm.OpenSection(PlaceRegistry.Section("Drv_Title")!);
        vm.OpenPlace(Place.Space);
        vm.OpenPlace(Place.Apps);
        Assert.Equal("Drv_Title", vm.CurrentSection.NameKey);
        // Not one the simple view does not have.
        vm.OpenPlace(Place.Space);
        vm.FullView = false;
        vm.OpenPlace(Place.Apps);
        Assert.Equal("Programs_Title", vm.CurrentSection.NameKey);
    });

    /// <summary>A new list would build the row again, and the tab somebody is on by keyboard would lose the focus.</summary>
    [Fact]
    public void TheRowOfSectionsStaysTheSameInAPlace() => With(full: true, fixture =>
    {
        fixture.Vm.OpenPlace(Place.Apps);
        var row = fixture.Vm.Sections;
        fixture.Vm.OpenSection(PlaceRegistry.Section("Drv_Title")!);
        Assert.Same(row, fixture.Vm.Sections);
        Assert.Equal("Drv_Title", fixture.Vm.SelectedSection?.Section.NameKey);
    });

    /// <summary>Every place and every section is found by the name the navigation has for it.</summary>
    [Fact]
    public void TheSearchKnowsEveryPlaceAndSection()
    {
        var keys = SearchIndex.PageEntries.Select(e => (e.TitleKey, e.Page)).ToHashSet();
        Assert.Empty(PlaceRegistry.All.Select(p => (p.NameKey, p.Sections[0].Page.ToString())).Concat(PlaceRegistry.All.SelectMany(p => p.Sections).Select(s => (s.NameKey, s.Page.ToString()))).Except(keys));
        foreach (var entry in SearchIndex.PageEntries.Where(e => e.Kind == SearchKind.Page && !e.TitleKey.StartsWith("Tweaks_Section", StringComparison.Ordinal))) Assert.NotNull(PlaceRegistry.Section(entry.TitleKey));
    }

    [Theory]
    [InlineData("Section_Tasks", Page.Services, 1)]
    [InlineData("Place_ThisPc", Page.Health, 0)]
    [InlineData("Place_Apps", Page.Debloat, 1)]
    public void ASectionFoundBySearchOpens(string key, Page page, int tab) => With(full: false, fixture =>
    {
        fixture.Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Page, page.ToString(), key, Loc.Instance[key], "", 1, null), ""));
        Assert.Equal((page, tab), (fixture.Vm.CurrentPage, PageRegistry.Of(page).Tabs!.Get(fixture.Vm)));
    });

    /// <summary>A link that names a page and no tab leads to its first section: "Startup programs" opened Drivers when that was the last one open.</summary>
    [Fact]
    public void ALinkToAPageOpensItsFirstSection() => With(full: true, fixture =>
    {
        var vm = fixture.Vm;
        vm.OpenSection(PlaceRegistry.Section("Section_StartDrivers")!);
        vm.CurrentPage = Page.Overview;
        vm.OpenPageCommand.Execute(Page.Startup);
        Assert.Equal("Section_StartPrograms", vm.CurrentSection.NameKey);

        vm.OpenSection(PlaceRegistry.Section("Section_StartDrivers")!);
        vm.CurrentPage = Page.Overview;
        vm.RunActionCommand.Execute(new FindingItemViewModel(new Core.Findings.Finding { Id = "P.autostart", Kind = Core.Findings.FindingKinds.FromId("P.autostart"), Status = Core.Findings.FindingStatus.Info }, "en"));
        Assert.Equal((Page.Startup, "Section_StartPrograms"), (vm.CurrentPage, vm.CurrentSection.NameKey));

        // Where the first one is not what the link names, it says which: the drives of This PC.
        vm.RunActionCommand.Execute(new FindingItemViewModel(new Core.Findings.Finding { Id = "A.storageErrors", Variant = "defect", Kind = Core.Findings.FindingKinds.FromId("A.storageErrors"), Status = Core.Findings.FindingStatus.Problem }, "en"));
        Assert.Equal((Page.Health, "Section_Condition"), (vm.CurrentPage, vm.CurrentSection.NameKey));
        vm.OpenPlace(Place.Overview);
        vm.OpenCardCommand.Execute("Health_Disks");
        Assert.Equal((Page.Health, "Section_Condition"), (vm.CurrentPage, vm.CurrentSection.NameKey));
    });
}

/// <summary>The same in the real window: the items, the row of sections and the keys.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class PlaceWindowTests(RealWindow real)
{
    private void Open(bool full, Func<MainWindow, WindowFixture, Task> test)
    {
        using var fixture = new WindowFixture("input.mouseAccelOff");
        fixture.Settings.FullView = full;
        real.Run(fixture, window => test(window, fixture));
    }

    private static List<Place> Items(MainWindow window) => [.. window.PlaceItems.Where(i => i.IsVisible).Select(i => i.Place.Id)];

    private static Place? Marked(MainWindow window) => window.PlaceItems.SingleOrDefault(i => i.IsActive)?.Place.Id;

    [Fact]
    public void TheNavigationFollowsTheView() => Open(full: false, async (window, fixture) =>
    {
        Assert.Equal(fixture.Vm.ShownPlaces.Select(p => p.Id), Items(window));
        Assert.Equal(Place.Overview, Marked(window));
        fixture.Vm.FullView = true;
        await Settle();
        Assert.Equal(Enum.GetValues<Place>(), Items(window));
    });

    /// <summary>Tools has parts in four places: a click opens the right one, and only its item is marked.</summary>
    [Fact]
    public void AClickOpensThePlaceAndKeepsTheFocus() => Open(full: true, async (window, fixture) =>
    {
        var fix = window.PlaceItems.Single(i => i.Place.Id == Place.Fix);
        fix.Focus();
        fix.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, fix));
        await Settle();
        Assert.Equal((Page.Symptoms, Place.Fix), (fixture.Vm.CurrentPage, Marked(window)));
        Assert.Same(fix, Keyboard.FocusedElement);
        Assert.True(window.Area.PlaceTitle.IsVisible);
        Assert.Equal(PlaceRegistry.Of(Place.Fix).Name, window.Area.PlaceTitle.Text);
        fixture.Vm.OpenSection(PlaceRegistry.Section("Feat_Title")!);
        await Settle();
        Assert.Equal((Page.Tools, Place.Apps), (fixture.Vm.CurrentPage, Marked(window)));
    });

    /// <summary>Under a place's name the page does not say its own title a second time; a place with one part has only that one.</summary>
    [Fact]
    public void ThePageHasOneTitle() => Open(full: false, async (window, fixture) =>
    {
        foreach (var full in new[] { false, true })
        {
            fixture.Vm.FullView = full;
            foreach (var section in PlaceRegistry.All.SelectMany(p => p.Sections))
            {
                fixture.Vm.OpenSection(section);
                await Settle();
                var titles = Headings.Of(window.Area).Where(t => System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level1).ToList();
                Assert.True(titles.Count == 1, $"{section.NameKey}, full view {full}: {string.Join(", ", titles.Select(t => t.Text))}");
                Assert.Same(titles[0], window.PageStart);
                Assert.Equal(fixture.Vm.CurrentPlace.Name, titles[0].Text);
            }
        }
    });

    [Fact]
    public void CtrlAndADigitOpensThePlacesInTheirOrder() => Open(full: false, async (window, fixture) =>
    {
        foreach (var (place, at) in fixture.Vm.ShownPlaces.Take(9).Select((p, i) => (p, i)).Reverse())
        {
            await Press(Key.D1 + at, ModifierKeys.Control);
            Assert.Equal(place, fixture.Vm.CurrentPlace);
            Assert.Same(window.PageStart, Keyboard.FocusedElement);
        }
    });

    /// <summary>Along the row of sections by keyboard: the page changes under it and the focus stays on the tab.</summary>
    [Fact]
    public void TheArrowKeysGoThroughTheSections() => Open(full: true, async (window, fixture) =>
    {
        fixture.Vm.OpenPlace(Place.Apps);
        await Settle();
        window.Area.OpenTab!.Focus();
        foreach (var section in PlaceRegistry.Of(Place.Apps).Sections.Skip(1))
        {
            await Press(Key.Right);
            Assert.Equal(section, fixture.Vm.CurrentSection);
            Assert.Same(window.Area.OpenTab, Keyboard.FocusedElement);
        }
    });
}
