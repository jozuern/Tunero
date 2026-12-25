using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Optimizer.App.Views;
using static Optimizer.App.Views.AccessAudit;

namespace Optimizer.App.Tests;

/// <summary>
/// The rules the smoke run holds every page, details pane and dialog to, and the headings and scrolling the keyboard uses.
/// Parts are laid out in a window that is never shown (without WS_VISIBLE).
/// </summary>
public sealed class AccessAuditTests
{
    private static Heard Stop(string name, string help = "", ListRow? row = null, string type = "Button") => new(type, name, help, 0, true, true, false, null, row);
    private static Heard Heading(string name, int level) => new("Text", name, "", level, false, false, false, null);

    [Fact]
    public void ACleanPartHasNoProblems() =>
        Assert.Empty(ProblemsOf([Heading("Tools", 1), Stop("Refresh"), Heading("Network", 2), Heading("DNS", 3), Stop("Run test"), Heading("Power", 2)], 1));

    [Fact]
    public void AStopNeedsANameAndSomethingToDo()
    {
        Assert.Contains("without a name", Assert.Single(ProblemsOf([Stop(" ")], 1)), StringComparison.Ordinal);
        Assert.Contains("does nothing", Assert.Single(ProblemsOf([Stop("A card") with { Acts = false }], 1)), StringComparison.Ordinal);
        // The picture of a report is there to be read out.
        Assert.Empty(ProblemsOf([Stop("Your result as a picture", type: "Image") with { Acts = false }], 1));
        Assert.Contains("type's name", Assert.Single(ProblemsOf([Stop("Optimizer.App.ViewModels.PowerRow")], 1)), StringComparison.Ordinal);
    }

    [Fact]
    public void TwoControlsMustNotSoundTheSame()
    {
        Assert.Contains("2 Tab stops", Assert.Single(ProblemsOf([Stop("Game"), Stop("Game")], 1)), StringComparison.Ordinal);
        // Told apart by what is read after the name, or by their kind
        Assert.Empty(ProblemsOf([Stop("Game", "Benchmark"), Stop("Game", "What limits my game?"), Stop("Game", type: "ComboBox")], 1));
    }

    /// <summary>"Remove" on every row needs the row's name; two tasks of the same name in different folders are the PC's own doing.</summary>
    [Fact]
    public void ARowsButtonNamesItsRow()
    {
        var list = new object();
        ListRow Row(string title) => new(list, new object(), title);
        Assert.Single(ProblemsOf([Stop("Remove", row: Row("Camera")), Stop("Remove", row: Row("Maps"))], 1));
        Assert.Empty(ProblemsOf([Stop("Turn off Updater", row: Row("Updater")), Stop("Turn off Updater", row: Row("Updater"))], 1));
        // Twice in the same row
        var one = Row("Updater");
        Assert.Single(ProblemsOf([Stop("Details", row: one), Stop("Details", row: one)], 1));
        // The same row in a list and in the filter over it
        Assert.Empty(ProblemsOf([Stop("Turbo", row: Row("Turbo")), Stop("Turbo", row: new ListRow(new object(), new object(), "Turbo"))], 1));
    }

    [Theory]
    [InlineData(1, "1,2,3,2", 0)]
    [InlineData(1, "1,3", 1)]
    [InlineData(1, "2,3", 1)]
    [InlineData(2, "2,3,2", 0)]
    public void HeadingLevelsFollowEachOther(int first, string levels, int problems) =>
        Assert.Equal(problems, ProblemsOf([.. levels.Split(',').Select(l => Heading("Level " + l, int.Parse(l, System.Globalization.CultureInfo.InvariantCulture)))], first).Count);

    [Fact]
    public void WhatIsOffIsAskedForItsReasonOnlyOnRequest()
    {
        var off = Stop("Uninstall") with { IsStop = false, IsOff = true };
        Assert.Empty(ProblemsOf([off], 1));
        Assert.Single(ProblemsOf([off], 1, off: true));
        Assert.Empty(ProblemsOf([off with { Help = "Choose a game first." }], 1, off: true));
    }

    [Fact]
    public void ItReadsTheLiveElements() => Host(
        () =>
        {
            var named = new Button { Content = "Scan" };
            var icon = new Button { Content = new Border() };
            var frame = new ContentControl { Focusable = true, Content = "Only a frame" };
            var hidden = new Button { Visibility = Visibility.Collapsed };
            return new StackPanel { Children = { Title("Page", 1), named, icon, frame, hidden } };
        },
        (root, _) =>
        {
            var problems = Problems(root);
            Assert.Equal(2, problems.Count);
            Assert.All(problems, p => Assert.Contains("without a name", p, StringComparison.Ordinal));
        });

    // ---- headings as places for the keyboard ----

    [Fact]
    public void HeadingsAreReachedInTheirOrder() => Host(
        () => new StackPanel { Children = { Title("Page", 1), new Button { Name = "First" }, Title("A", 2), new Button { Name = "Second" }, Title("B", 2) } },
        (root, _) =>
        {
            var parts = ((StackPanel)root).Children;
            var (page, first, a, second, b) = ((TextBlock)parts[0], parts[1], (TextBlock)parts[2], parts[3], (TextBlock)parts[4]);
            Assert.Equal([page, a, b], Headings.Of(root));
            Assert.Same(page, Headings.First(root));
            Assert.Same(page, Headings.Next(root, null, 1));
            Assert.Same(a, Headings.Next(root, first, 1));
            Assert.Same(a, Headings.Next(root, second, -1));
            Assert.Same(page, Headings.Next(root, a, -1));
            Assert.Null(Headings.Next(root, b, 1));
            Assert.Null(Headings.Next(root, page, -1));
        });

    /// <summary>A heading takes the focus when it is led there, but Tab does not stop at it; the line below is read with it.</summary>
    [Fact]
    public void AHeadingTakesTheFocusWithoutBecomingATabStop() => Host(
        () => new StackPanel { Children = { Title("Fixes", 2), new TextBlock { Text = "Try them from top to bottom." }, new Button { Content = "Flush" } } },
        (root, _) =>
        {
            var heading = Headings.Of(root)[0];
            Assert.True(Headings.Focus(heading));
            Assert.False(KeyboardNavigation.GetIsTabStop(heading));
            Assert.Equal("Try them from top to bottom.", AutomationProperties.GetHelpText(heading));
        });

    // ---- the item of the open page in a low navigation pane ----

    [Theory]
    [InlineData(0, 32, 0, 100, 0)]        // in view: nothing moves
    [InlineData(68, 32, 0, 100, 0)]       // just in view at the end
    [InlineData(80, 32, 0, 100, 12)]      // cut off at the end: up to its lower edge
    [InlineData(300, 32, 0, 100, 232)]
    [InlineData(20, 32, 40, 100, 20)]     // above: down to its upper edge
    [InlineData(50, 120, 0, 100, 50)]     // taller than the pane: its start
    public void AnItemComesIntoViewAndNoFurther(double top, double height, double offset, double viewport, double expected) =>
        Assert.Equal(expected, NavScroll.OffsetFor(top, height, offset, viewport));

    [Fact]
    public void TheOpenItemIsScrolledFullyIntoView() => Host(
        () =>
        {
            var items = new StackPanel();
            for (var i = 0; i < 12; i++) items.Children.Add(new Border { Height = 32 });
            return new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        },
        (root, settle) =>
        {
            var viewer = (ScrollViewer)root;
            var items = ((StackPanel)viewer.Content).Children.Cast<FrameworkElement>().ToList();
            void Open(int item)
            {
                NavScroll.Show(viewer, items[item]);
                settle();
                var top = items[item].TransformToAncestor(viewer).Transform(new Point(0, 0)).Y;
                Assert.InRange(top, 0, viewer.ViewportHeight - 32);
            }
            Open(1);
            Assert.Equal(0, viewer.VerticalOffset);
            Open(11);
            Assert.Equal(viewer.ScrollableHeight, viewer.VerticalOffset, 0.5);
            var before = viewer.VerticalOffset;
            Open(10);
            Assert.Equal(before, viewer.VerticalOffset);
            Open(0);
            Assert.Equal(0, viewer.VerticalOffset);
        });

    /// <summary>The mark around the control with the focus (InsideFocusVisual in App.xaml) has its colors in the light, the dark and the four contrast themes.</summary>
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC1")]
    [InlineData("HC2")]
    [InlineData("HCBlack")]
    [InlineData("HCWhite")]
    public void TheFocusMarkHasItsColorsInEveryTheme(string theme) => Host(() => new Border(), (_, _) =>
    {
        var brushes = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Wpf.Ui;component/Resources/Theme/{theme}.xaml", UriKind.Absolute) };
        Assert.True(brushes.Contains("FocusStrokeColorOuterBrush"));
        Assert.True(brushes.Contains("FocusStrokeColorInnerBrush"));
    });

    // ---- why a control is off ----

    [Theory]
    [InlineData("Choose a game first.", "Needs rights.", false, "Needs rights.")]
    [InlineData("Choose a game first.", "Needs rights.", true, "Choose a game first.")]
    [InlineData(null, "Needs rights.", true, null)]
    [InlineData("", null, false, null)]
    public void TheMissingRightsAreTheFirstReason(string? text, string? admin, bool elevated, string? expected) => Assert.Equal(expected, WhyOff.Reason(text, admin, elevated));

    [Fact]
    public void AControlSaysWhyItIsOffOnlyWhileItIs() => Host(
        () => new StackPanel { Children = { new Button { Content = "Capture", IsEnabled = false }, new Button { Content = "Own", IsEnabled = false, ToolTip = "Its own" } } },
        (root, _) =>
        {
            var (capture, own) = ((Button)((StackPanel)root).Children[0], (Button)((StackPanel)root).Children[1]);
            foreach (var button in new[] { capture, own }) WhyOff.SetText(button, "Choose a game first.");
            Assert.Equal("Choose a game first.", Read(root).Single(h => h.Name == "Capture" && h.Type == "Button").Help);
            Assert.Equal("Its own", own.ToolTip);
            capture.IsEnabled = own.IsEnabled = true;
            Assert.Null(capture.ToolTip);
            Assert.Equal("Its own", own.ToolTip);
            capture.IsEnabled = false;
            WhyOff.SetText(capture, "Another reason.");
            Assert.Equal("Another reason.", capture.ToolTip);
            // Off for something else than the reason: a game is chosen, and the recording runs.
            WhyOff.SetWhen(capture, false);
            Assert.Null(capture.ToolTip);
            WhyOff.SetWhen(capture, true);
            Assert.Equal("Another reason.", capture.ToolTip);
        });

    private static TextBlock Title(string text, int level)
    {
        var title = new TextBlock { Text = text };
        AutomationProperties.SetHeadingLevel(title, (AutomationHeadingLevel)level);
        return title;
    }

    private static void Host(Func<FrameworkElement> content, Action<FrameworkElement, Action> test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var root = content();
                using var source = new HwndSource(new HwndSourceParameters("test") { WindowStyle = 0, Width = 300, Height = 200 }) { RootVisual = root };
                void Settle() => Dispatcher.CurrentDispatcher.Invoke(root.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Settle();
                test(root, Settle);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
