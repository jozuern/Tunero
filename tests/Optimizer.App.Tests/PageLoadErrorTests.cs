using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>
/// Pages are read ahead in the background. A load that fails there (WMI cancels a query now and then) says nothing on the
/// page the user looks at, and the page reads again when it opens; a failure on the open page names that page.
/// </summary>
public sealed class PageLoadErrorTests
{
    private sealed class FailingPage(IPageHost owner, params Page[] shownOn) : PageViewModel(owner)
    {
        public int Loads { get; private set; }
        public bool Fail { get; set; } = true;

        protected override IReadOnlyList<Page> ShownOn => shownOn.Length > 0 ? shownOn : [Page.Services];

        protected override Task LoadAsync()
        {
            Loads++;
            return Fail ? Task.FromException(new InvalidOperationException("Call cancelled")) : Task.CompletedTask;
        }
    }

    [Fact]
    public async Task AFailedLoadInTheBackgroundSaysNothingElsewhereAndReadsAgainWhenOpened()
    {
        var host = new FakePageHost { CurrentPage = Page.Cleanup };
        var page = new FailingPage(host);

        await page.EnsureLoadedAsync();
        Assert.Empty(host.Results);

        page.Fail = false;
        host.CurrentPage = Page.Services;
        await page.EnsureLoadedAsync();
        Assert.Equal(2, page.Loads);
        Assert.Empty(host.Results);

        // Loaded now: opening the page again reads nothing.
        await page.EnsureLoadedAsync();
        Assert.Equal(2, page.Loads);
    }

    [Fact]
    public async Task AFailureOnTheOpenPageNamesThePage()
    {
        var host = new FakePageHost { CurrentPage = Page.Services };
        var page = new FailingPage(host);

        await page.EnsureLoadedAsync();

        var (text, severity) = Assert.Single(host.Results);
        Assert.Equal(Wpf.Ui.Controls.InfoBarSeverity.Error, severity);
        Assert.Equal(Loc.Instance.Format("Page_LoadFailed", PlaceRegistry.NameOf(PlaceRegistry.At(Page.Services)), "Call cancelled"), text);
    }

    /// <summary>
    /// A view model shown on two pages (Install &amp; update also lists the programs of Remove apps): the error names the page
    /// the user has open, not the first of the two.
    /// </summary>
    [Fact]
    public async Task AFailureNamesTheOpenPageOfTwo()
    {
        var host = new FakePageHost { CurrentPage = Page.Debloat };
        var page = new FailingPage(host, Page.Apps, Page.Debloat);

        await page.EnsureLoadedAsync();

        var (text, _) = Assert.Single(host.Results);
        Assert.Equal(Loc.Instance.Format("Page_LoadFailed", PlaceRegistry.NameOf(PlaceRegistry.At(Page.Debloat)), "Call cancelled"), text);
    }
}
