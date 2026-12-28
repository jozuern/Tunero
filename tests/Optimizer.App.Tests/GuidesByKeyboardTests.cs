using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Hardware;
using Optimizer.Core.Search;
using Page = Optimizer.App.ViewModels.Page;
using TextBlock = System.Windows.Controls.TextBlock;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>
/// "What do you notice?" and "Before and after" on the real window: by keyboard alone the focus follows the steps, and every
/// part has a name for a screen reader.
/// </summary>
[Collection(nameof(RealWindowCollection))]
public sealed class GuidesByKeyboardTests(RealWindow real)
{
    private void Open(Func<MainWindow, WindowFixture, Task> test)
    {
        using var fixture = new WindowFixture("gpu.gameMode", "gpu.windowedOptimizations", "explorer.fileExtensions");
        fixture.Vm.Performance.Benchmark.BenchFolder = Path.Combine(Path.GetTempPath(), "tunero-none-" + Guid.NewGuid().ToString("N"));
        fixture.Vm.Performance.Benchmark.ListWindows = () => [new GameProcess("game.exe", "Game")];
        real.Run(fixture, window => test(window, fixture));
    }

    private static FrameworkElement View(MainWindow window, Page page) => (FrameworkElement)window.GetService(PageRegistry.Of(page).View)!;
    private static IEnumerable<T> Shown<T>(DependencyObject under) => Headings.Under(under).OfType<T>();
    private static DependencyObject? Focus => Keyboard.FocusedElement as DependencyObject;

    /// <summary>
    /// The smoke run reads page after page in the same window. WPF keeps what it told about a part's content, and where no
    /// other program listens (a build server) it never asked again: every page after the first had nothing but unknown stops.
    /// </summary>
    [Fact]
    public void TheCheckReadsThePageThatIsOpenNow() => Open(async (window, fixture) =>
    {
        foreach (var page in new[] { Page.Overview, Page.Games, Page.Tweaks, Page.Symptoms })
        {
            fixture.Vm.CurrentPage = page;
            await Settle();
            var heard = AccessAudit.Read(window.Area);
            Assert.Contains(heard, h => h.Element is { } e && View(window, page).IsAncestorOf(e));
            Assert.DoesNotContain(heard, h => h.Type == "nothing");
        }
    });

    /// <summary>A screen reader that is there from the start finds each page's own controls after the page opens, not those of the page before.</summary>
    [Fact]
    public void AScreenReaderFindsThePageThatIsOpenNow() => Open(async (window, fixture) =>
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var buttons = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
        foreach (var page in new[] { Page.Overview, Page.Games, Page.Symptoms })
        {
            fixture.Vm.CurrentPage = page;
            await Settle();
            var found = await FromOutside(() => AutomationElement.FromHandle(handle).FindAll(TreeScope.Descendants, buttons).Cast<AutomationElement>().Select(b => b.Current.Name).ToList());
            // Asked only now: the check's own look would bring WPF's answers up to date.
            var own = AccessAudit.Read(window.Area).Where(h => h is { Type: "Button", IsStop: true, Name.Length: > 0, Element: { } e } && View(window, page).IsAncestorOf(e)).Select(h => h.Name).ToList();
            Assert.NotEmpty(own);
            Assert.Empty(own.Except(found));
        }
    });

    /// <summary>A symptom opens with Enter and the way back has the focus; back at the tiles it is on the one that was open.</summary>
    [Fact]
    public void ASymptomOpensAndClosesByKeyboard() => Open(async (window, fixture) =>
    {
        fixture.Vm.CurrentPage = Page.Symptoms;
        await Settle();
        var tile = Shown<ChoiceTile>(View(window, Page.Symptoms)).First();
        var id = ((SymptomTile)tile.DataContext).Id;
        tile.Focus();
        await Press(Key.Enter);
        await Until(() => fixture.Vm.Symptoms.Guide is not null && Focus is Button, "the list of the symptom");
        Assert.True(View(window, Page.Symptoms).IsAncestorOf(Focus!));
        await Press(Key.Enter);
        await Until(() => fixture.Vm.Symptoms.Guide is null && Focus is ChoiceTile, "the tiles");
        Assert.Equal(id, ((SymptomTile)((FrameworkElement)Focus!).DataContext).Id);
    });

    /// <summary>Each step of the test takes the focus to its heading; closed again it is on the button that starts it.</summary>
    [Fact]
    public void TheTestLeadsTheFocusFromStepToStep() => Open(async (window, fixture) =>
    {
        fixture.Vm.CurrentPage = Page.Games;
        await Settle();
        var test = Shown<BeforeAfterView>(View(window, Page.Games)).Single();
        test.StartButton.Focus();
        await Press(Key.Enter);
        await Until(() => ReferenceEquals(Focus, test.StepHeading), "the heading of the first step");
        Assert.Equal(Loc.Instance["Trial_Setup"], test.StepHeading.Text);

        // Somebody who went elsewhere stays there.
        window.PageStart!.Focus();
        fixture.Vm.Games.BeforeAfter!.CloseCommand.Execute(null);
        await Settle();
        Assert.Same(window.PageStart, Focus);
        fixture.Vm.Games.BeforeAfter.StartCommand.Execute(null);
        await Settle();
        Assert.Same(window.PageStart, Focus);

        var close = Shown<Button>(test).Single(b => b.IsVisible && b.Command == fixture.Vm.Games.BeforeAfter.CloseCommand);
        close.Focus();
        await Press(Key.Enter);
        await Until(() => ReferenceEquals(Focus, test.StartButton), "the button that starts the test");
    });

    /// <summary>A step comes into view with what is under its heading: its buttons are what goes on.</summary>
    [Fact]
    public void AStepOfTheTestIsInViewWithItsButtons() => Open(async (window, fixture) =>
    {
        window.Height = 720;
        fixture.Vm.CurrentPage = Page.Games;
        await Settle();
        var page = View(window, Page.Games);
        var test = Shown<BeforeAfterView>(page).Single();
        test.StartButton.Focus();
        await Press(Key.Enter);
        await Until(() => ReferenceEquals(Focus, test.StepHeading), "the heading of the first step");
        await Settle();
        var close = Shown<Button>(test).Single(b => b.IsVisible && b.Command == fixture.Vm.Games.BeforeAfter!.CloseCommand);
        Assert.InRange(test.StepHeading.TranslatePoint(new Point(), page).Y, 0, page.ActualHeight);
        Assert.InRange(close.TranslatePoint(new Point(0, close.ActualHeight), page).Y, 0, page.ActualHeight);
    });

    /// <summary>A list builds only the rows in view: a search result about the last row, below forty games, gets there all the same.</summary>
    [Fact]
    public void TheSearchReachesTheRowBelowManyGames() => Open(async (window, fixture) =>
    {
        fixture.Scan.Hardware = p => p with
        {
            Software = new SoftwareInfo([], [], []) { Games = [.. Enumerable.Range(1, 40).Select(i => new InstalledGame($"Game {i}", "Steam", $@"D:\Games\{i}", $@"D:\Games\{i}\game{i}.exe"))] },
        };
        await fixture.Vm.ScanAsync();
        fixture.Vm.CurrentPage = Page.Games;
        await Settle();
        fixture.Vm.CurrentPage = Page.Overview;
        await Settle();
        var title = Loc.Instance["Games_Facts"];
        fixture.Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tool, nameof(Page.Games), "Games_Facts", title, "", 1, null), ""));
        await Until(() => window.LandedOn == title, "the row of the search result");
        Assert.IsType<GameFeaturesRow>(((FrameworkElement)Focus!).DataContext);
    });

    /// <summary>Every state of both guides, in both views: names, headings in their order, nothing that sounds like its neighbor.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryStateCanBeHeard(bool full) => Open(async (window, fixture) =>
    {
        fixture.Vm.FullView = full;
        fixture.Vm.CurrentPage = Page.Games;
        await Settle();
        foreach (var step in new[] { "closed", "setup", "change", "ready", "result", "stopped" })
        {
            if (step != "closed") fixture.Vm.Games.BeforeAfter!.ShowDemo(step);
            await Settle();
            foreach (var part in Shown<Expander>(Shown<BeforeAfterView>(View(window, Page.Games)).Single()).Where(e => e.IsVisible)) part.IsExpanded = true;
            await Settle();
            Hear(step);
        }

        fixture.Vm.CurrentPage = Page.Symptoms;
        await Settle();
        Hear("tiles");
        foreach (var id in fixture.Vm.Symptoms.Groups.SelectMany(g => g.Tiles).Select(t => t.Id).ToList())
        {
            fixture.Vm.OpenSymptoms(id);
            await Settle();
            Hear(id);
        }
        fixture.Vm.CurrentPage = Page.Tools;
        await Settle();
        Hear("repairs");

        void Hear(string state)
        {
            // The app's start hands the name of an expander on to its header, which is what has the focus.
            foreach (var part in Shown<Expander>(window.Area)) ExpanderToggle.Bind(part);
            // Without a screen reader nothing tells the parts that were heard before what is new in them.
            UIElementAutomationPeer.FromElement(window.Area)?.ResetChildrenCache();
            foreach (var part in Shown<UIElement>(window.Area)) UIElementAutomationPeer.FromElement(part)?.ResetChildrenCache();
            var problems = AccessAudit.Problems(window.Area, 1);
            Assert.True(problems.Count == 0, $"{state}: {string.Join("; ", problems)}");
        }
    });

    /// <summary>The sections of the two places in each view.</summary>
    [Theory]
    [InlineData(false, "Section_Symptoms,Section_Repairs", "Nav_Games")]
    [InlineData(true, "Section_Symptoms,Section_Repairs,Section_Network", "Nav_Games,Section_GraphicsDriver")]
    public void ThePlacesHaveTheirSections(bool full, string fix, string games) => Open(async (_, fixture) =>
    {
        fixture.Vm.FullView = full;
        await Settle();
        Assert.Equal((fix, games), (Sections(Page.Symptoms), Sections(Page.Games)));

        string Sections(Page page)
        {
            fixture.Vm.CurrentPage = page;
            return string.Join(",", fixture.Vm.Sections.Select(s => s.Section.NameKey));
        }
    });
}
