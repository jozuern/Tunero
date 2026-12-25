using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Search;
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
    [InlineData("en", "services", Page.Services)]
    [InlineData("en", "system info", Page.Hardware)]
    [InlineData("de", "leistung", Page.Performance)]
    [InlineData("de", "bereinigen", Page.Cleanup)]
    public void APageOpensByItsName(string language, string query, Page page) => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage(language);
        var hit = await FindAsync(query, SearchKind.Page);
        Assert.Same(Vm.SearchResults[0], hit);
        Assert.Equal((Loc.Instance["Search_Page"], Views.PageRegistry.Of(page).Icon), (hit.Where, hit.Icon));
        Vm.OpenSearchResultCommand.Execute(hit);
        Assert.Equal(page, Vm.CurrentPage);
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

    /// <summary>The box on the Tweaks page knows the same words as the search of the whole app; a whole title shows that one tweak.</summary>
    [Fact]
    public void TheBoxOnTheTweaksPageKnowsTheSameWords() => SingleThread.Run(async () =>
    {
        const string mouse = "input.mouseAccelOff";
        using var window = new WindowFixture(mouse, "gpu.gameMode");
        Loc.Instance.SetLanguage("en");
        await window.Vm.ScanAsync();
        window.Vm.TweakViewMode = TweakView.Applicable;
        foreach (var words in new[] { "turn off mouse acceleration", @"HKEY_CURRENT_USER\Control Panel\Mouse\MouseSpeed" })
        {
            window.Vm.TweakSearch = words;
            Assert.Equal([mouse], window.Vm.Tweaks.Select(t => t.Tweak.Id));
        }
        window.Vm.TweakSearch = window.Vm.Tweaks[0].Title;
        Assert.Equal([mouse], window.Vm.Tweaks.Select(t => t.Tweak.Id));
    });
}
