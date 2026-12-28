using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Search;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// Where each kind of search result leads, and what the search says when nothing fits, through the window's real view model
/// on a fake PC. No window opens, no page of Windows Settings either.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SearchResultsTests : IDisposable
{
    private readonly WindowFixture _window = new();
    private readonly string _language = Loc.Instance.Language;

    private MainViewModel Vm => _window.Vm;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private async Task<SearchResultItem> FindAsync(string query, SearchKind kind)
    {
        Vm.GlobalSearch = query;
        await Vm.SearchDone;
        return Vm.SearchResults.First(r => r.Result.Kind == kind);
    }

    private async Task OpenAsync(string query, SearchKind kind) => Vm.OpenSearchResultCommand.Execute(await FindAsync(query, kind));

    [Theory]
    [InlineData("en", "services", Page.Services, "Startup")]
    [InlineData("en", "system info", Page.Hardware, "This PC")]
    [InlineData("en", "startup", Page.Startup, "Page")]
    [InlineData("de", "messen", Page.Performance, "Seite")]
    [InlineData("de", "bereinigen", Page.Cleanup, "Platz schaffen")]
    public void APageOpensByItsName(string language, string query, Page page, string place) => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage(language);
        var hit = await FindAsync(query, SearchKind.Page);
        Assert.Same(Vm.SearchResults[0], hit);
        // A place is a page; a part of one names its place.
        Assert.Equal((place, Views.PlaceRegistry.At(page).Place.Icon), (hit.Where, hit.Icon));
        Vm.OpenSearchResultCommand.Execute(hit);
        Assert.Equal(page, Vm.CurrentPage);
    });

    /// <summary>A check that was evaluated has the title of its result: "Memory integrity is on" stood over "Memory integrity is off."</summary>
    [Fact]
    public void AnEvaluatedCheckHasTheTitleOfItsResult() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        _window.Scan.Findings = _ => [new Optimizer.Core.Findings.Finding { Id = "A.virtualization", Kind = Optimizer.Core.Findings.FindingKind.Advisor, Status = Optimizer.Core.Findings.FindingStatus.Ok }];
        await Vm.ScanAsync();
        Assert.Equal("Hardware virtualization", (await FindAsync("hardware virtualization", SearchKind.Finding)).Title);
    });

    /// <summary>The window is told what the page was opened for, so the focus goes there; for a page as a whole, only that it opened.</summary>
    [Fact]
    public void AHitNamesItsPlaceOnThePage() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        var wanted = new List<SearchResult?>();
        Vm.PlaceWanted += (_, place) => wanted.Add(place);
        await OpenAsync("uninstall onedrive", SearchKind.Tool);
        Assert.Equal((Page.Debloat, "Debloat_OneDriveTitle"), (Vm.CurrentPage, Assert.Single(wanted)?.ItemId));
        await OpenAsync("services", SearchKind.Page);
        Assert.Equal(2, wanted.Count);
        Assert.Null(wanted[1]);
    });

    /// <summary>The result bar closes by itself after a few seconds, but not under somebody who reads it by keyboard.</summary>
    [Fact]
    public void TheResultBarWaitsWhileTheFocusIsInIt() => SingleThread.Run(() =>
    {
        Vm.ShowResult("Copied");
        Assert.True(Vm.ResultCounts);
        Vm.HoldResult(true);
        Assert.False(Vm.ResultCounts);
        // A new text while the focus is in it waits too.
        Vm.ShowResult("Saved");
        Assert.False(Vm.ResultCounts);
        Vm.HoldResult(false);
        Assert.True(Vm.ResultCounts);
        Vm.ResultOpen = false;
        Vm.HoldResult(true);
        Vm.HoldResult(false);
        return Task.CompletedTask;
    });

    [Fact]
    public void ATweakGroupOpensOnTheTweaksPage() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        await Vm.ScanAsync();
        Vm.TweakSearch = "mouse";
        var hit = await FindAsync("privacy", SearchKind.Page);
        Assert.Equal(Loc.Instance["Nav_Tweaks"], hit.Where);
        Vm.OpenSearchResultCommand.Execute(hit);
        Assert.Equal((Page.Tweaks, ""), (Vm.CurrentPage, Vm.TweakSearch));
    });

    /// <summary>
    /// A group far down the list was opened out of sight, and one that was open already did nothing at all: the page is told
    /// each time which group to bring into view.
    /// </summary>
    [Fact]
    public void EveryTweakGroupComesIntoView() => SingleThread.Run(async () =>
    {
        _window.Scan.Detect = _ => SamplePc.States().Select(s => s with { Recommended = false }).ToList();
        await Vm.ScanAsync();
        var wanted = new List<string>();
        Vm.TweakGroupWanted += (_, key) => wanted.Add(key);
        var entries = SearchIndex.PageEntries.Where(e => e.TitleKey.StartsWith("Tweaks_Section", StringComparison.Ordinal)).ToList();
        Assert.Equal(Optimizer.Core.Tweaks.TweakSections.All.Count + 1, entries.Count);   // and Edge
        foreach (var entry in entries)
        {
            var result = new SearchResultItem(new SearchResult(entry.Kind, entry.Page, entry.TitleKey, "", "", 1, null), "");
            var key = entry.TitleKey["Tweaks_Section".Length..].ToLowerInvariant();
            wanted.Clear();
            // Closed first, then open already.
            Vm.OpenSearchResultCommand.Execute(result);
            Vm.OpenSearchResultCommand.Execute(result);
            Assert.Equal([key, key], wanted);
            Assert.True(Vm.TweakRows.OfType<TweakGroupRow>().Single(g => g.Key == key).IsExpanded, key);
        }
        Assert.False(Vm.ResultOpen);
    });

    /// <summary>The page opened and nothing said why the group is not on it.</summary>
    [Fact]
    public void AGroupThatIsNotListedSaysSo() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture("input.mouseAccelOff");
        var vm = window.Vm;
        vm.TweakGroupWanted += (_, key) => Assert.Fail(key);
        var browser = new SearchResultItem(new SearchResult(SearchKind.Page, "Tweaks", "Tweaks_SectionBrowser", "", "", 1, null), "");
        // Before the first scan the page says that the scan is running.
        vm.OpenSearchResultCommand.Execute(browser);
        Assert.False(vm.ResultOpen);
        await vm.ScanAsync();
        foreach (var language in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(language);
            vm.OpenSearchResultCommand.Execute(browser);
            Assert.Equal((Page.Tweaks, true, Loc.Instance.Format("Tweaks_GroupNotListed", Loc.Instance["Tweaks_SectionBrowser"])), (vm.CurrentPage, vm.ResultOpen, vm.ResultText));
        }
    });

    /// <summary>What the simple view leaves out of a page: the search opened the page, and what it had promised was not there.</summary>
    [Fact]
    public void WhatOnlyTheFullViewHasSaysSo() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var snapshot = new SearchResultItem(new SearchResult(SearchKind.Tool, "Startup", "Startup_SaveSnapshot", "", "", 1, null), "");
        Vm.FullView = false;
        Vm.OpenSearchResultCommand.Execute(snapshot);
        Assert.Equal((Page.Overview, Loc.Instance["Search_SnapshotNeedsFull"]), (Vm.CurrentPage, Vm.ResultText));
        Vm.FullView = true;
        Vm.OpenSearchResultCommand.Execute(snapshot);
        Assert.Equal(Page.Startup, Vm.CurrentPage);
    });

    /// <summary>
    /// The title of a startup entry can be more than its name ("X (64-bit)", a task in plain words); its table finds it by the name.
    /// </summary>
    [Fact]
    public void AStartupEntryIsFoundByItsNameNotItsTitle() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.StartupEntry, "Startup", "Archive Menu", "Archive Menu (64-bit)", "", 1, null), ""));
        Assert.Equal((Page.Startup, "Archive Menu"), (Vm.CurrentPage, Vm.Startup.Programs.Search));
    });

    /// <summary>
    /// The card of a part this PC does not have is not on its page: the search opened the page and showed nothing. The entry
    /// stays, as somebody looks for it, and says why there is nothing to see.
    /// </summary>
    [Fact]
    public void APartThisPcDoesNotHaveSaysSo() => SingleThread.Run(async () =>
    {
        static SearchResultItem Entry(string page, string key) => new(new SearchResult(SearchKind.Tool, page, key, "", "", 1, null), "");
        var (battery, bios, driver) = (Entry("Health", "Health_Battery"), Entry("Tools", "Quick_BiosRestart"), Entry("Games", "Games_Profile"));

        // Nothing is known before the first scan: the page opens.
        Vm.OpenSearchResultCommand.Execute(bios);
        Assert.Equal((Page.Tools, false), (Vm.CurrentPage, Vm.ResultOpen));

        Pc(laptop: false, uefi: false, Vendor.Amd);
        await Vm.ScanAsync();
        foreach (var language in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(language);
            Vm.CurrentPage = Page.Overview;
            foreach (var (entry, text) in new[] { (battery, "Search_NoBatteryHere"), (bios, "Search_NoBiosRestartHere"), (driver, "Net_NoNvidiaText") })
            {
                Vm.ResultOpen = false;
                Vm.OpenSearchResultCommand.Execute(entry);
                Assert.Equal((Page.Overview, true), (Vm.CurrentPage, Vm.ResultOpen));
                Assert.StartsWith(Loc.Instance[text], Vm.ResultText, StringComparison.Ordinal);
            }
            // Without the restart the key of the board is what helps.
            Vm.OpenSearchResultCommand.Execute(bios);
            Assert.NotEqual("", Vm.Tools.Bios.OpenKey);
            Assert.EndsWith(Vm.Tools.Bios.OpenKey, Vm.ResultText, StringComparison.Ordinal);
        }

        Vm.ResultOpen = false;
        Pc(laptop: true, uefi: true, Vendor.Nvidia);
        await Vm.ScanAsync();
        foreach (var (entry, page) in new[] { (battery, Page.Health), (bios, Page.Tools), (driver, Page.Games) })
        {
            Vm.OpenSearchResultCommand.Execute(entry);
            Assert.Equal((page, false), (Vm.CurrentPage, Vm.ResultOpen));
        }

        void Pc(bool laptop, bool uefi, Vendor card) => _window.Scan.Hardware = p => p with
        {
            System = new SystemInfo("Example", "Example", [laptop ? 10 : 3], laptop, laptop, false),
            Firmware = TestData.Firmware() with { BoardManufacturer = "ASUSTeK COMPUTER INC.", BoardProduct = "ROG STRIX X870E-E GAMING WIFI", IsUefi = uefi },
            Gpus = [new GpuInfo("Example", card, "PCI", null, null, null, null, null, GpuKind.Discrete, null, null, null, 0, TriState.Unknown)],
        };
    });

    /// <summary>Its details say why it is not for this PC. The list of passed checks opened without it.</summary>
    [Fact]
    public void ACheckThatIsNotForThisHardwareOpensItsDetails() => SingleThread.Run(async () =>
    {
        _window.Scan.Findings = _ => [new Finding { Id = "F30.batteryWear", Kind = FindingKind.Finding, Status = FindingStatus.Unsupported }, SamplePc.Passed];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Tools;
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Finding, "Overview", "F30.batteryWear", "", "", 1, null), ""));
        Assert.Equal((Page.Overview, false), (Vm.CurrentPage, Vm.ChecksOpen));
        Assert.Equal("F30.batteryWear", Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
        // It stays open after the next scan, as a passed one does.
        await Vm.ScanAsync();
        Assert.Equal("F30.batteryWear", Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
    });

    /// <summary>Whether games with an anti-cheat start is no part of the Overview: the hit names Games and opens it with the details.</summary>
    [Fact]
    public void GameAccessOpensOnGames() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        _window.Scan.Findings = _ => [new Finding { Id = "G.access", Kind = FindingKind.GameAccess, Status = FindingStatus.Ok }];
        await Vm.ScanAsync();
        Vm.GlobalSearch = "secure boot";
        await Vm.SearchDone;
        var hit = Vm.SearchResults.First(r => r.Result.ItemId == "G.access");
        Assert.Equal(Loc.Instance["Nav_Games"], hit.Where);
        Vm.OpenSearchResultCommand.Execute(hit);
        Assert.Equal(Page.Games, Vm.CurrentPage);
        Assert.Equal("G.access", Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
        await Vm.ScanAsync();
        Assert.Equal("G.access", Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
    });

    /// <summary>
    /// The filter of the Tweaks page searches on the window's thread. After a language switch it built the whole index there;
    /// the index is built again in the background, as at the start.
    /// </summary>
    [Fact]
    public void ALanguageSwitchPreparesTheSearch() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        await Vm.ScanAsync();
        await Vm.SearchPrepared;
        var search = _window.App.Services.Search;
        Assert.NotEmpty(search.TweakIds("mouse"));
        var built = search.Built;
        Loc.Instance.SetLanguage("de");
        await Vm.SearchPrepared;
        Assert.Equal(built + 1, search.Built);
        Assert.NotEmpty(search.TweakIds("maus"));
        Assert.Equal(built + 1, search.Built);
    });

    /// <summary>A profile decides what is recommended: the search shows where to choose it and leaves the choice to the user.</summary>
    [Fact]
    public void AProfileIsShownAndNotChosen() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        await Vm.ScanAsync();
        var (chosen, asked) = (Vm.SelectedProfile, 0);
        Vm.OverviewWanted += (_, place) => asked += place == OverviewPlace.Profile ? 1 : 0;
        Vm.CurrentPage = Page.Tools;
        await OpenAsync("homeoffice", SearchKind.Setting);
        Assert.Equal((Page.Overview, 1, chosen), (Vm.CurrentPage, asked, Vm.SelectedProfile));
    });

    /// <summary>Windows has the switch: its page opens as the signed-in user, and Tunero stays where it is.</summary>
    [Fact]
    public void AWindowsSettingOnlyOpensItsPage() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        Vm.CurrentPage = Page.Tools;
        var hit = await FindAsync("night light", SearchKind.WindowsSetting);
        Assert.Equal(Loc.Instance["Search_WindowsSettings"], hit.Where);
        Vm.OpenSearchResultCommand.Execute(hit);
        Assert.Equal(["ms-settings:nightlight"], _window.Links);
        Assert.Equal((Page.Tools, false), (Vm.CurrentPage, Vm.SearchResultsOpen));
        Assert.Empty(_window.App.Services.Store.All());
    });

    [Fact]
    public void WhatIsNoMatchSaysSo() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        Vm.GlobalSearch = "telemtry";
        await Vm.SearchDone;
        Assert.Equal((Loc.Instance["Search_Closest"], false), (Vm.SearchNote, Vm.SearchEmpty));
        Assert.Equal("privacy.telemetryOff", Vm.SearchResults[0].Result.ItemId);

        Vm.GlobalSearch = "telemetry";
        await Vm.SearchDone;
        Assert.Null(Vm.SearchNote);

        Vm.GlobalSearch = "xqzt";
        await Vm.SearchDone;
        Assert.Equal((null, true, Loc.Instance["Search_Empty"]), (Vm.SearchNote, Vm.SearchEmpty, Vm.SearchEmptyText));
        Assert.Contains(Loc.Instance["Search_Empty"], _window.Said);

        Vm.GlobalSearch = @"HKLM\SOFTWARE\Example\Nobody\Knows";
        await Vm.SearchDone;
        Assert.Equal((true, Loc.Instance["Search_NoSuchValue"]), (Vm.SearchEmpty, Vm.SearchEmptyText));
    });

    /// <summary>What the app leaves out: the reason is the answer, so the list shows all of it.</summary>
    [Fact]
    public void ALeftOutTweakShowsItsWholeReason() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("de");
        var hit = await FindAsync("uac ausschalten", SearchKind.NotIncluded);
        Assert.True(hit.IsReason);
        Assert.Equal(CatalogData.Current.NotIncluded.Entries.Single(e => e.Id == "uacOff").Reason["de"], hit.Snippet);
        Assert.False((await FindAsync("mausbeschleunigung", SearchKind.Tweak)).IsReason);
    });

    /// <summary>A click shows the reason beside the open page, with the sources a link away, and a scan or another language leaves it there.</summary>
    [Fact]
    public void ALeftOutTweakOpensItsReasonInTheDetails() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Tools;
        await OpenAsync("disable uac", SearchKind.NotIncluded);
        var entry = CatalogData.Current.NotIncluded.Entries.Single(e => e.Id == "uacOff");
        var details = Assert.IsType<LeftOutDetails>(Vm.SelectedItem);
        Assert.Equal((Page.Tools, entry.Title["en"], Loc.Instance["Search_NotIncluded"]), (Vm.CurrentPage, details.Title, details.StatusText));
        var text = await details.MarkdownAsync();
        Assert.StartsWith(entry.Reason["en"], text, StringComparison.Ordinal);
        Assert.Contains($"]({CatalogData.Current.NotIncluded.Url})", text, StringComparison.Ordinal);
        await Vm.ScanAsync();
        Assert.Equal("uacOff", Assert.IsType<LeftOutDetails>(Vm.SelectedItem).Id);
        Loc.Instance.SetLanguage("de");
        Assert.Equal(entry.Title["de"], Assert.IsType<LeftOutDetails>(Vm.SelectedItem).Title);
    });

    /// <summary>The way to a tweak leaves the list whole: its group opens and its row comes into view. With its name in the search it looked as if there was nothing else.</summary>
    [Fact]
    public void ATweakOpensInTheWholeList() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        const string mouse = "input.mouseAccelOff";
        using var window = new WindowFixture(mouse, "gpu.gameMode", "explorer.fileExtensions");
        var vm = window.Vm;
        vm.FullView = true;
        await vm.ScanAsync();
        vm.TweakSearch = "nothing like this";
        Assert.Empty(vm.Tweaks);
        TweakItemViewModel? wanted = null;
        vm.TweakWanted += (_, row) => wanted = row;
        vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tweak, nameof(Page.Tweaks), mouse, "", "", 1, null), ""));
        Assert.Equal((Page.Tweaks, "", mouse), (vm.CurrentPage, vm.TweakSearch, wanted?.Tweak.Id));
        Assert.Same(wanted, vm.SelectedItem);
        Assert.Contains(wanted, vm.TweakRows);
        Assert.Equal(3, vm.Tweaks.Count);
    });

    /// <summary>The box on the Tweaks page knows the same words as the search of the whole app; a whole title shows that one tweak.</summary>
    [Fact]
    public void TheBoxOnTheTweaksPageKnowsTheSameWords() => SingleThread.Run(async () =>
    {
        const string mouse = "input.mouseAccelOff";
        using var window = new WindowFixture(mouse, "gpu.gameMode");
        Loc.Instance.SetLanguage("en");
        await window.Vm.ScanAsync();
        foreach (var words in new[] { "turn off mouse acceleration", @"HKEY_CURRENT_USER\Control Panel\Mouse\MouseSpeed" })
        {
            window.Vm.TweakSearch = words;
            Assert.Equal([mouse], window.Vm.Tweaks.Select(t => t.Tweak.Id));
        }
        window.Vm.TweakSearch = window.Vm.Tweaks[0].Title;
        Assert.Equal([mouse], window.Vm.Tweaks.Select(t => t.Tweak.Id));
    });
}
