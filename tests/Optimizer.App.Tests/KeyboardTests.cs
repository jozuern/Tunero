using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using TableRow = Optimizer.App.Views.TableRow;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Page = Optimizer.App.ViewModels.Page;
using TextBlock = System.Windows.Controls.TextBlock;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>
/// The window by keyboard, on the real window (<see cref="RealWindow"/>): every key the app promises (Settings, Keyboard)
/// goes through the window's own handlers first, and the focus is never lost or taken from somebody.
/// </summary>
[Collection(nameof(RealWindowCollection))]
public sealed class KeyboardTests(RealWindow real)
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Extensions = "explorer.fileExtensions", Menu = "explorer.classicContextMenu";

    private void Open(Func<MainWindow, WindowFixture, Task> test, params string[] tweaks)
    {
        using var fixture = new WindowFixture(tweaks.Length > 0 ? tweaks : [Mouse, GameMode, Extensions, Menu]);
        real.Run(fixture, window => test(window, fixture));
    }

    private static DependencyObject? Focus => Keyboard.FocusedElement as DependencyObject;

    private static async Task GoTo(MainWindow window, WindowFixture fixture, Page page)
    {
        fixture.Vm.CurrentPage = page;
        if (page == Page.Tweaks) fixture.Vm.OpenAllTweakGroupsCommand.Execute(null);
        await Settle();
        Assert.Same(window.PageStart, Focus);
    }

    private static FrameworkElement View(MainWindow window, Page page) => (FrameworkElement)window.GetService(PageRegistry.Of(page).View)!;

    private static IEnumerable<T> Shown<T>(DependencyObject under) => Headings.Under(under).OfType<T>();

    private static TableRow Card(MainWindow window, string tweak) =>
        Shown<TableRow>(View(window, Page.Tweaks)).Single(c => c.DataContext is TweakItemViewModel t && t.Tweak.Id == tweak);

    /// <summary>The row's card has the focus and Enter opens it: the explanation takes the focus.</summary>
    private static async Task OpenDetails(MainWindow window, string tweak)
    {
        Card(window, tweak).Focus();
        await Press(Key.Enter);
        await Until(() => MarkdownFlow.Headings(window.DetailsViewer.Document).Count > 1, "the explanation");
        Assert.Same(window.DetailsViewer, Focus);
    }

    // ---- the keys ----

    [Fact]
    public void F6GoesRoundThePartsOfTheWindow() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await OpenDetails(window, Mouse);
        fixture.Vm.ShowResult("Done.");
        await Settle();
        List<MainWindow.WindowPart?> way = [];
        for (var i = 0; i < 5; i++)
        {
            await Press(Key.F6);
            way.Add(window.PartOf(Focus));
        }
        Assert.Equal([MainWindow.WindowPart.Result, MainWindow.WindowPart.Search, MainWindow.WindowPart.Navigation, MainWindow.WindowPart.Page, MainWindow.WindowPart.Details], way);
        way.Clear();
        for (var i = 0; i < 5; i++)
        {
            await Press(Key.F6, ModifierKeys.Shift);
            way.Add(window.PartOf(Focus));
        }
        Assert.Equal([MainWindow.WindowPart.Page, MainWindow.WindowPart.Navigation, MainWindow.WindowPart.Search, MainWindow.WindowPart.Result, MainWindow.WindowPart.Details], way);
    });

    [Fact]
    public void CtrlDownAndCtrlUpGoFromHeadingToHeadingOnAPage() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var headings = Headings.Of(View(window, Page.Settings));
        Assert.True(headings.Count > 2);
        foreach (var heading in headings.Skip(1))
        {
            await Press(Key.Down, ModifierKeys.Control);
            Assert.Same(heading, Focus);
        }
        await Press(Key.Down, ModifierKeys.Control);
        Assert.Same(headings[^1], Focus);
        foreach (var heading in headings.SkipLast(1).Reverse())
        {
            await Press(Key.Up, ModifierKeys.Control);
            Assert.Same(heading, Focus);
        }
    });

    /// <summary>A long list builds only the rows in view: the headings further down count as well.</summary>
    [Fact]
    public void CtrlDownReachesTheHeadingsFarDownInAList() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Apps);
        var list = Shown<ItemsControl>(View(window, Page.Apps)).Single(l => l.IsVisible && Headings.GetInRows(l));
        var groups = list.Items.OfType<AppRow>().Select(r => r.GroupHeader).OfType<string>().ToList();
        var built = Headings.Of(View(window, Page.Apps)).Select(h => h.Text).ToList();
        Assert.Contains(groups, g => !built.Contains(g));
        List<string> reached = [];
        for (DependencyObject? from = null; !ReferenceEquals(from, Focus);)
        {
            from = Focus;
            await Press(Key.Down, ModifierKeys.Control);
            if (!ReferenceEquals(from, Focus)) reached.Add(((TextBlock)Focus!).Text);
        }
        Assert.Equal(groups, reached.Where(groups.Contains));
    });

    /// <summary>
    /// The table was scrolled before: from the title the first group comes first, not the first one in view, and up from the
    /// last one comes every group before the title.
    /// </summary>
    [Fact]
    public void AScrolledTableHidesNoHeadingFromTheKeyboard() => Open(async (window, fixture) =>
    {
        fixture.Scan.Detect = null;
        fixture.Scan.States = SamplePc.States();
        await fixture.Vm.ScanAsync();
        await GoTo(window, fixture, Page.Tweaks);
        var groups = fixture.Vm.TweakRows.OfType<TweakGroupRow>().Select(string? (g) => g.Title).ToList();
        Assert.True(groups.Count > 2, $"{groups.Count} groups");
        var table = Shown<TableList>(View(window, Page.Tweaks)).Single();
        var viewer = Shown<ScrollViewer>(table).First();
        viewer.ScrollToEnd();
        await Settle();
        Assert.True(viewer.VerticalOffset > 0);

        string? Heading() => Focus switch { TextBlock t => t.Text, TableRow row => Headings.First(row)?.Text, _ => null };
        Assert.True(Headings.Focus(window.PageStart!));
        var title = Heading();
        var down = new List<string?>();
        for (var i = 0; i < groups.Count; i++)
        {
            await Press(Key.Down, ModifierKeys.Control);
            down.Add(Heading());
        }
        Assert.Equal(groups, down);
        var up = new List<string?>();
        for (var i = 0; i < groups.Count; i++)
        {
            await Press(Key.Up, ModifierKeys.Control);
            up.Add(Heading());
        }
        Assert.Equal([.. Enumerable.Reverse(groups).Skip(1), title], up);

        // Scrolled away by the wheel in between: it goes on from the row with the focus.
        await Press(Key.Down, ModifierKeys.Control);
        viewer.ScrollToEnd();
        await Settle();
        await Press(Key.Down, ModifierKeys.Control);
        Assert.Equal(groups[1], Heading());
    });

    /// <summary>The window gets the key before the text: it must not take it for a page without sections.</summary>
    [Fact]
    public void CtrlDownAndCtrlUpGoThroughAnExplanation() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await OpenDetails(window, Mouse);
        var text = window.DetailsViewer;
        var headings = MarkdownFlow.Headings(text.Document);
        foreach (var heading in headings.Where(h => h.ContentStart.CompareTo(text.CaretPosition) > 0))
        {
            await Press(Key.Down, ModifierKeys.Control);
            Assert.Same(heading, text.CaretPosition.Paragraph);
        }
        await Press(Key.Down, ModifierKeys.Control);
        Assert.Same(headings[^1], text.CaretPosition.Paragraph);
        await Press(Key.Up, ModifierKeys.Control);
        Assert.Same(headings[^2], text.CaretPosition.Paragraph);

        // From the buttons over the text into it, and on from a link in it
        text.CaretPosition = text.Document.ContentStart;
        window.WidthButton.Focus();
        await Press(Key.Down, ModifierKeys.Control);
        Assert.Same(text, Focus);
        Assert.Same(headings.First(h => h.ContentStart.CompareTo(text.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward)) > 0), text.CaretPosition.Paragraph);
        var link = MarkdownFlow.Links(text.Document)[^1];
        text.CaretPosition = link.ContentStart;
        link.Focus();
        await Press(Key.Up, ModifierKeys.Control);
        Assert.Same(text, Focus);
        Assert.Same(headings.Last(h => h.ContentStart.CompareTo(link.ContentStart) < 0), text.CaretPosition.Paragraph);
    });

    [Fact]
    public void CtrlFGoesToTheSearchAndEscClosesTheDetails() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await OpenDetails(window, Mouse);
        await Press(Key.F, ModifierKeys.Control);
        Assert.Same(window.SearchBox, Focus);
        await Press(Key.F6);
        await Press(Key.F6);
        await Press(Key.F6);
        Assert.Same(window.DetailsViewer, Focus);
        await Press(Key.Escape);
        Assert.Null(fixture.Vm.SelectedItem);
        Assert.Same(Card(window, Mouse), Focus);
    });

    [Fact]
    public void F5ReadsAgain() => Open(async (window, fixture) =>
    {
        var runs = fixture.Scan.Runs;
        fixture.Vm.CurrentPage = Page.Overview;
        await Press(Key.F5);
        await Until(() => fixture.Scan.Runs > runs && fixture.Vm.ScanInProgress.IsCompleted, "the scan");
    });

    /// <summary>The list of results covers the page: whoever leaves the search by keyboard closes it, as a click beside it does.</summary>
    [Fact]
    public void WhoLeavesTheSearchClosesItsResults() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        foreach (var leave in new[] { Key.F6, Key.Tab })
        {
            await Press(Key.F, ModifierKeys.Control);
            await Type("mouse");
            await Until(() => fixture.Vm.SearchResultsOpen, "the results");
            Assert.Same(window.SearchBox, Focus);
            await Press(leave);
            Assert.NotEqual(MainWindow.WindowPart.Search, window.PartOf(Focus));
            Assert.False(fixture.Vm.SearchResultsOpen);
            fixture.Vm.GlobalSearch = "";
        }
    });

    /// <summary>The same words again, or a click into the box that still holds them, bring back the results that an opened one closed.</summary>
    [Fact]
    public void TheSameWordsShowTheirResultsAgain() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await Press(Key.F, ModifierKeys.Control);
        await Type("mouse");
        await Until(() => fixture.Vm.SearchResultsOpen, "the results");
        await Press(Key.Enter);
        await Until(() => !fixture.Vm.SearchResultsOpen, "the opened result");

        await Press(Key.F, ModifierKeys.Control);
        await Type("mouse");
        Assert.Equal("mouse", window.SearchBox.Text);
        await Until(() => fixture.Vm.SearchResultsOpen, "the results of the same words");
        Assert.Same(window.SearchBox, Focus);

        // Enter right after the last letter opens the first one, and the list stays closed.
        await Press(Key.Enter);
        await Press(Key.F, ModifierKeys.Control);
        await Type("mouse");
        await Press(Key.Enter);
        await Until(() => !fixture.Vm.SearchResultsOpen, "the opened result");
        await Task.Delay(600);
        Assert.False(fixture.Vm.SearchResultsOpen);

        await Press(Key.F, ModifierKeys.Control);
        Assert.False(fixture.Vm.SearchResultsOpen);
        foreach (var click in new[] { System.Windows.UIElement.PreviewMouseLeftButtonDownEvent, System.Windows.UIElement.PreviewMouseLeftButtonUpEvent })
            window.SearchBox.RaiseEvent(new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = click });
        await Until(() => fixture.Vm.SearchResultsOpen, "the results after a click");
    });

    /// <summary>After an arrow key went into the results, further letters and Backspace still mean the search.</summary>
    [Fact]
    public void TypingGoesOnInTheSearchBoxFromTheResults() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await Press(Key.F, ModifierKeys.Control);
        await Type("mouse");
        await Until(() => fixture.Vm.SearchResultsOpen, "the results");
        await Press(Key.Down);
        await Until(() => Focus is System.Windows.Controls.ListBoxItem, "the first result");
        await Type("s");
        Assert.Equal(("mouses", 6), (window.SearchBox.Text, window.SearchBox.CaretIndex));
        Assert.Same(window.SearchBox, Focus);

        await Press(Key.Back);
        await Press(Key.Down);
        await Until(() => Focus is System.Windows.Controls.ListBoxItem, "the first result again");
        await Press(Key.Back);
        Assert.Equal("mous", window.SearchBox.Text);
        Assert.Same(window.SearchBox, Focus);
    });

    /// <summary>Esc on "What is this PC for?" is its Cancel; at a first start there is nothing to go back to.</summary>
    [Fact]
    public void EscCancelsTheQuestionWhatThePcIsFor() => Open(async (window, fixture) =>
    {
        await fixture.Vm.ScanAsync();
        fixture.Vm.ChangeGoalCommand.Execute(null);
        await Until(() => Focus is System.Windows.Controls.ListBoxItem, "the marked answer");
        var chosen = fixture.Vm.SelectedProfile!.Id;
        await Press(Key.Down);
        await Press(Key.Escape);
        Assert.Equal((false, chosen), (fixture.Vm.GoalOpen, fixture.Vm.SelectedProfile?.Id));
    });

    /// <summary>The way to a tweak far down the list opens its group and scrolls there, also in a table that was built just now and gets narrower as the details open.</summary>
    [Fact]
    public void AWayToATweakBringsItsRowIntoView() => Open(async (window, fixture) =>
    {
        fixture.Vm.FullView = true;
        await fixture.Vm.ScanAsync();
        var last = fixture.Vm.Tweaks[^1];
        Assert.True(fixture.Vm.Tweaks.Count > 60);
        fixture.Vm.ShowTweakCommand.Execute(last.Tweak.Id);
        await Until(() => fixture.Vm.SelectedItem is not null, "the details");
        await Settle();
        var table = Shown<TableList>(View(window, Page.Tweaks)).Single();
        var row = Assert.IsType<TableRow>(table.ItemContainerGenerator.ContainerFromItem(fixture.Vm.SelectedItem), exactMatch: false);
        Assert.InRange(row.TranslatePoint(new System.Windows.Point(), table).Y, 0, table.ActualHeight - row.ActualHeight);
        Assert.Equal("", fixture.Vm.TweakSearch);
    }, [.. TweakCatalog.Current.Visible.Where(t => !t.Id.StartsWith("network.dns", StringComparison.Ordinal)).Select(t => t.Id).Take(150)]);

    // ---- the focus stays with whoever has it ----

    /// <summary>The list is built again while somebody types into its search: the open explanation is the same one and takes nothing.</summary>
    [Fact]
    public void TypingBesideTheOpenDetailsKeepsTheKeyboard() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await OpenDetails(window, GameMode);
        var search = Shown<Wpf.Ui.Controls.TextBox>(View(window, Page.Tweaks)).First();
        search.Focus();
        await Type("game");
        await Until(() => fixture.Vm.TweakSearch == "game", "the filter");
        Assert.NotNull(fixture.Vm.SelectedItem);
        Assert.Same(search, Focus);
        await Type(" mode");
        Assert.Equal("game mode", search.Text);
        // The end of a scan builds every row again.
        await fixture.Vm.ScanAsync();
        await Settle();
        Assert.Same(search, Focus);
    });

    /// <summary>A button that is off while its work runs gets the focus back; until then Tab goes on from its place and F6 comes back to it.</summary>
    [Fact]
    public void AControlThatIsTurnedOffKeepsItsPlace() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var buttons = Shown<Wpf.Ui.Controls.Button>(View(window, Page.Settings)).Where(b => b.IsEnabled && b.IsTabStop).ToList();
        var button = buttons[1];
        button.Focus();
        await Press(Key.Tab);
        var next = Focus;
        await Press(Key.Tab, ModifierKeys.Shift);
        Assert.Same(button, Focus);
        button.IsEnabled = false;
        await Settle();
        button.IsEnabled = true;
        await Settle();
        Assert.Same(button, Focus);

        button.IsEnabled = false;
        await Settle();
        await Press(Key.Tab);
        Assert.Same(next, Focus);
        button.IsEnabled = true;
        await Settle();
        Assert.Same(next, Focus);
    });

    [Fact]
    public void WhatGoesAwayLeavesTheFocusAtTheHeadingAboveIt() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var view = View(window, Page.Settings);
        var button = Shown<Wpf.Ui.Controls.Button>(view).Last(b => b.IsEnabled && b.IsTabStop);
        var heading = Headings.Next(view, button, -1);
        Assert.NotSame(Headings.First(view), heading);
        button.Focus();
        await Press(Key.LeftShift);
        button.Visibility = Visibility.Collapsed;
        await Settle();
        Assert.Same(heading, Focus);
    });

    /// <summary>A control that is off now is still where somebody was: the next section is the one after it, and F6 back leads to the heading above it.</summary>
    [Fact]
    public void FromAControlThatIsOffTheKeysGoOnFromItsPlace() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var view = View(window, Page.Settings);
        var headings = Headings.Of(view);
        var button = Shown<Wpf.Ui.Controls.Button>(view).First(b => b.IsEnabled && b.IsTabStop && Headings.Next(view, b, -1) != headings[0] && Headings.Next(view, b, 1) is not null);
        var (above, below) = (Headings.Next(view, button, -1), Headings.Next(view, button, 1));
        button.Focus();
        await Press(Key.LeftShift);
        button.IsEnabled = false;
        await Settle();
        await Press(Key.Down, ModifierKeys.Control);
        Assert.Same(below, Focus);

        button.IsEnabled = true;
        button.Focus();
        await Press(Key.F, ModifierKeys.Control);
        button.IsEnabled = false;
        await Press(Key.F6);
        await Press(Key.F6);
        Assert.Same(above, Focus);
    });

    /// <summary>The switch of a row is off while its change runs, and the rows are built again after it.</summary>
    [Fact]
    public void ASwitchHasTheFocusAgainAfterItsChange() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        Wpf.Ui.Controls.ToggleSwitch Switch() => Shown<Wpf.Ui.Controls.ToggleSwitch>(Card(window, Mouse)).Single();
        Switch().Focus();
        Assert.Same(Switch(), Focus);
        await Press(Key.Space);
        await Until(() => fixture.App.Services.Store.Exists(Mouse), "the change");
        await fixture.Settled();
        await Settle();
        Assert.True(((TweakItemViewModel)Switch().DataContext).IsOn);
        Assert.Same(Switch(), Focus);
    });

    /// <summary>
    /// The confirmation is a window of its own. Closed, it gives the focus back to the switch, which is off by then because
    /// its change runs: the keys still reach the window meanwhile, and the switch has the focus again afterwards.
    /// </summary>
    [Fact]
    public void AfterAConfirmationTheKeysReachTheWindowAndTheSwitchHasTheFocusAgain() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        Wpf.Ui.Controls.ToggleSwitch Switch() => Shown<Wpf.Ui.Controls.ToggleSwitch>(Card(window, Mouse)).Single();
        fixture.App.Dialogs.Confirming = _ =>
        {
            AskOver(window);
            return new ConfirmResult(false);
        };
        foreach (var on in new[] { true, false })
        {
            Switch().Focus();
            await Press(Key.Space);
            await Until(() => fixture.App.Services.Store.Exists(Mouse) == on, on ? "the change" : "the undo");
            await fixture.Settled();
            await Settle();
            Assert.Same(Switch(), Focus);
            await Press(Key.F, ModifierKeys.Control);
            Assert.Same(window.SearchBox, Focus);
        }
    });

    /// <summary>The same for a button that stays off for longer: F6 answers, and Tab goes on from its place.</summary>
    [Fact]
    public void AfterAWindowOverAControlThatIsOffNowTheKeysGoOnFromItsPlace() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var button = Shown<Wpf.Ui.Controls.Button>(View(window, Page.Settings)).Where(b => b.IsEnabled && b.IsTabStop).ElementAt(1);
        button.Focus();
        await Press(Key.Tab);
        var next = Focus;
        await Press(Key.Tab, ModifierKeys.Shift);
        Assert.Same(button, Focus);
        button.IsEnabled = false;
        AskOver(window);
        await Settle();
        Assert.NotNull(Focus);
        await Press(Key.Tab);
        Assert.Same(next, Focus);
        await Press(Key.F6);
        Assert.Equal(MainWindow.WindowPart.Search, window.PartOf(Focus));
    });

    /// <summary>A window over the app's window, as a confirmation is, open until it has drawn itself.</summary>
    private static void AskOver(Window window)
    {
        var question = new Window { Owner = window, Width = 300, Height = 200, Content = new Button { Content = "Apply" } };
        question.ContentRendered += (_, _) => question.Dispatcher.BeginInvoke(question.Close, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        question.ShowDialog();
    }

    /// <summary>A list or a menu that closes gives the focus back to its button: nothing went away.</summary>
    [Fact]
    public void AClosedListLeavesTheFocusOnItsBox() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var box = Shown<ComboBox>(View(window, Page.Settings)).First();
        box.Focus();
        await Press(Key.F4);
        Assert.True(box.IsDropDownOpen);
        await Press(Key.Escape);
        Assert.False(box.IsDropDownOpen);
        Assert.Same(box, Focus);
    });

    /// <summary>WPF-UI opens the menu of its drop-down button for the mouse only: a key and a screen reader open it as well, and Escape leads back.</summary>
    [Theory]
    [InlineData("Enter")]
    [InlineData("Space")]
    [InlineData("screen reader")]
    public void AButtonWithAMenuOpensItWithoutTheMouse(string by) => Open(async (window, fixture) =>
    {
        // "Share result" on the Overview, where the window opens.
        var button = Shown<Wpf.Ui.Controls.DropDownButton>(window).First(b => b.IsVisible);
        var menu = (ContextMenu)button.Flyout!;
        button.Focus();
        if (by == "screen reader")
            ((System.Windows.Automation.Provider.IInvokeProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(button)
                .GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke();
        else await Press(Enum.Parse<Key>(by));
        await Settle();
        Assert.True(menu.IsOpen);
        Assert.Same(button, menu.PlacementTarget);
        menu.IsOpen = false;
        await Settle();
        Assert.Same(button, Focus);
    });

    /// <summary>"Ignore" hides itself once it was pressed: the explanation it belongs to is still open and has the focus.</summary>
    [Fact]
    public void IgnoreInTheDetailsKeepsTheFocusThere() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await OpenDetails(window, fixture.Vm.TweakRows.OfType<TweakItemViewModel>().First(t => t.OffersIgnore).Tweak.Id);
        var ignore = Shown<Wpf.Ui.Controls.Button>(window).Single(b => ReferenceEquals(b.Command, fixture.Vm.IgnoreCommand) && window.PartOf(b) == MainWindow.WindowPart.Details);
        ignore.Focus();
        await Press(Key.Enter);
        await Until(() => !ignore.IsVisible, "the button to go");
        await fixture.Settled();
        await Settle();
        Assert.NotNull(fixture.Vm.SelectedItem);
        Assert.Equal(MainWindow.WindowPart.Details, window.PartOf(Focus));
    });

    /// <summary>The rows are used again for others: the switch somebody left can stand for another tweak when they come back.</summary>
    [Fact]
    public void F6LeadsBackToTheRowAndNotToWhatTookItsPlace() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        var view = View(window, Page.Tweaks);
        var list = Shown<ScrollViewer>(view).First(v => v.CanContentScroll && v.ScrollableHeight > 0);
        TweakItemViewModel? first = null;
        var isReused = false;
        // Which rows the list uses for other tweaks depends on what follows them: a group's heading has a card of its own.
        for (var row = 0; row < 6 && !isReused; row++)
        {
            list.ScrollToTop();
            await Settle();
            var card = Shown<TableRow>(view).Where(c => c.DataContext is TweakItemViewModel).ElementAt(row);
            first = (TweakItemViewModel)card.DataContext;
            card.Focus();
            await Press(Key.F, ModifierKeys.Control);
            for (var i = 0; i < 10 && !isReused; i++)
            {
                list.ScrollToVerticalOffset(list.VerticalOffset + 200);
                await Settle();
                isReused = card is { IsVisible: true, DataContext: TweakItemViewModel other } && other != first;
            }
        }
        Assert.True(isReused);
        await Press(Key.F6);
        await Press(Key.F6);
        Assert.Equal(MainWindow.WindowPart.Page, window.PartOf(Focus));
        Assert.Equal(first!.Key, RowFocus.KeyOf(((FrameworkElement)Focus!).DataContext));
    }, [.. TweakCatalog.Current.Visible.Where(t => t.IsBatchSafe).Take(80).Select(t => t.Id)]);

    /// <summary>The place a search result leads to can come into being seconds later: whoever went on or scrolled meanwhile is left alone.</summary>
    [Theory]
    [InlineData("waits")]
    [InlineData("types")]
    [InlineData("scrolls")]
    public void APlaceThatComesLateTakesTheFocusOnlyFromWhoWaitsForIt(string user) => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        var view = View(window, Page.Settings);
        fixture.Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Setting, nameof(Page.Settings), "Late_Card", "A late card", "", 1, null), ""));
        await Settle();
        var title = Headings.First(view);
        Assert.Same(title, Focus);
        var list = Shown<ScrollViewer>(view).First(v => v.ScrollableHeight > 200);
        await Task.Delay(50);
        if (user == "types") await Press(Key.F, ModifierKeys.Control);
        if (user == "scrolls") list.ScrollToVerticalOffset(150);
        await Settle();
        var place = new TextBlock { Text = "A late card" };
        ((Panel)list.Content).Children.Add(place);
        await Task.Delay(400);
        await Settle();
        Assert.Same(user switch { "waits" => place, "types" => window.SearchBox, _ => title }, Focus);
        if (user == "scrolls") Assert.Equal(150, list.VerticalOffset);
    });

    // ---- the explanation while somebody reads it ----

    [Fact]
    public void AScanThatEndsLeavesTheReaderAlone() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        await OpenDetails(window, Mouse);
        var text = window.DetailsViewer;
        text.Selection.Select(text.Document.ContentStart, MarkdownFlow.Headings(text.Document)[1].ContentEnd);
        var marked = text.Selection.Text;
        await fixture.Vm.ScanAsync();
        await Settle();
        Assert.Equal(marked, text.Selection.Text);
        var link = MarkdownFlow.Links(text.Document)[0];
        link.Focus();
        await fixture.Vm.ScanAsync();
        await Settle();
        Assert.Same(link, Focus);
    });

    /// <summary>The pane was emptied for another row whose page takes longer, and counted as still showing the first one.</summary>
    [Fact]
    public void BackToARowWhileAnotherOnesPageIsBuiltShowsItsPage() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        using var ready = new ManualResetEventSlim();
        InspectorItem quick = new PageItem("quick", () => "The first page."), slow = new PageItem("slow", () => { ready.Wait(TimeSpan.FromSeconds(20)); return "The slow page."; });
        fixture.Vm.SelectedItem = quick;
        await Until(() => window.DetailsViewer.PlainText.Contains("The first page.", StringComparison.Ordinal), "the first page");
        fixture.Vm.SelectedItem = slow;
        await Settle();
        Assert.DoesNotContain("page", window.DetailsViewer.PlainText, StringComparison.Ordinal);
        fixture.Vm.SelectedItem = quick;
        await Settle();
        Assert.Contains("The first page.", window.DetailsViewer.PlainText, StringComparison.Ordinal);
        ready.Set();
        await slow.MarkdownAsync();
        await Settle();
        Assert.Contains("The first page.", window.DetailsViewer.PlainText, StringComparison.Ordinal);
    });

    private sealed class PageItem : InspectorItem
    {
        public PageItem(string key, Func<string> page) => (Key, Title, MarkdownFactory) = ($"test.{key}.{Guid.NewGuid()}", key, page);

        public override string Key { get; }
    }

    // ---- the bar about a run, under the page ----

    /// <summary>It took the page's place at the top, and everything jumped down for each switch that took half a second.</summary>
    [Fact]
    public void TheBarAboutARunMovesNothing() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        fixture.Vm.ShowResult("What was done before.");
        await Settle();
        // The page slides in for a moment when it opens: until it stands still, every text is still on its way. On a busy PC
        // two looks can fall between two pictures of the slide and see the same, so it has to stand still for several.
        var before = Places();
        for (int tries = 0, still = 0; tries < 80 && still < 5; tries++)
        {
            await Task.Delay(50);
            await Settle();
            var last = before;
            before = Places();
            still = before.Count == last.Count && before.All(b => last.TryGetValue(b.Key, out var y) && y.Equals(b.Value)) ? still + 1 : 0;
        }
        Assert.True(before.Count > 10, $"{before.Count} texts in view");
        using (fixture.Vm.Runner.Work.Begin("A long task", duration: Durations.Minutes))
        {
            await Until(() => window.Area.WorkBanner.IsVisible, "the bar");
            await Settle();
            var now = Places();
            Assert.All(before.Where(b => now.ContainsKey(b.Key)), b => Assert.Equal(b.Value, now[b.Key]));
            var top = Top(window.Area.WorkBanner);
            // At the bottom edge, under everything else that shows, the last result too.
            Assert.Equal(window.Body.ActualHeight, top + window.Area.WorkBanner.ActualHeight, 1.0);
            Assert.True(Top(window.ResultPane) + window.ResultPane.ActualHeight <= top, "the last result lies on the bar");
            // It keeps its height while its words come and go.
            var height = window.Area.WorkBanner.ActualHeight;
            fixture.Vm.Runner.Work.Begin("Another", new CancellationTokenSource()).Step(1, 3, "An item");
            await Settle();
            Assert.Equal(height, window.Area.WorkBanner.ActualHeight, 0.5);
        }

        static bool InScrollBar(DependencyObject? e)
        {
            for (; e is not null; e = System.Windows.Media.VisualTreeHelper.GetParent(e))
                if (e is System.Windows.Controls.Primitives.ScrollBar) return true;
            return false;
        }

        double Top(System.Windows.UIElement e) => e.TransformToAncestor(window.Body).Transform(default).Y;
        // The arrow at the lower end of a scroll bar belongs to the page's edge, which the bar takes its room from.
        Dictionary<System.Windows.Controls.TextBlock, double> Places() =>
            Shown<System.Windows.Controls.TextBlock>(window.Body).Where(t => t.ActualHeight > 0 && !InScrollBar(t) && !window.Area.WorkBanner.IsAncestorOf(t) && !window.ResultPane.IsAncestorOf(t)).ToDictionary(t => t, Top);
    });

    /// <summary>
    /// "Change the ticks, then choose Save as setup below the list" lay over Apply, Undo and Script, the bar it spoke of. The
    /// message stays above that bar, also when the bar comes later, and goes back down with it.
    /// </summary>
    [Fact]
    public void AResultStaysAboveTheBarForTickedRows() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        fixture.Vm.ShowResult("What was done before.");
        await Settle();
        var bar = Shown<TweakTableView>(View(window, Page.Tweaks)).Single().PickBar;
        Assert.False(bar.IsVisible);
        var low = Bottom(window.ResultPane);
        Assert.Equal(window.Body.ActualHeight - window.ResultPane.Margin.Bottom, low, 1.0);

        fixture.Vm.TweakRows.OfType<TweakItemViewModel>().First(t => t.CanPick).IsPicked = true;
        await Settle();
        Assert.True(bar.IsVisible && bar.ActualHeight > 20, "the bar for ticked rows");
        Assert.Equal(Top(bar) - 8, Bottom(window.ResultPane), 1.0);

        // Another page has no such bar, and coming back to this one shows it at once.
        await GoTo(window, fixture, Page.Settings);
        fixture.Vm.ShowResult("Something else.");
        await Settle();
        Assert.Equal(low, Bottom(window.ResultPane), 1.0);
        await GoTo(window, fixture, Page.Tweaks);
        fixture.Vm.ShowResult("Back again.");
        await Settle();
        Assert.True(Bottom(window.ResultPane) <= window.Body.ActualHeight - bar.ActualHeight, "the result lies on the bar again");

        fixture.Vm.ClearTweakPicksCommand.Execute(null);
        await Settle();
        Assert.Equal(low, Bottom(window.ResultPane), 1.0);

        double Top(System.Windows.UIElement e) => e.TransformToAncestor(window.Body).Transform(default).Y;
        double Bottom(FrameworkElement e) => Top(e) + e.ActualHeight;
    });

    /// <summary>
    /// A name to change, or an old search, is selected when its box takes the focus, so typing replaces it as everywhere in
    /// Windows. WPF-UI's box puts the caret at the end as it takes the focus: a selection made before that was gone.
    /// </summary>
    [Fact]
    public void ABoxWithTextIsSelectedWhenItTakesTheFocus() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        window.SearchBox.Text = "mouse";
        await Press(Key.F, ModifierKeys.Control);
        Assert.Equal("mouse", window.SearchBox.SelectedText);
        await Press(Key.F6);
        Assert.NotSame(window.SearchBox, Focus);
        await Press(Key.F6, ModifierKeys.Shift);
        Assert.Same(window.SearchBox, Focus);
        Assert.Equal("mouse", window.SearchBox.SelectedText);

        var dialog = new MessageWindow("Rename", "", "Cancel", "Rename") { Owner = window }.WithInput(new NameQuestion("Rename", null, "Name", "Work 2", "Rename", _ => new NameCheck(true)));
        dialog.Show();
        await Until(() => dialog.InputBox.IsFocused, "the box");
        await Settle();
        var selected = dialog.InputBox.SelectedText;
        dialog.Close();
        Assert.Equal("Work 2", selected);
    });

    /// <summary>The bar stands under the page: up from it comes the page's last heading, and down there is nothing more.</summary>
    [Fact]
    public void FromTheBarTheKeysGoBackToThePage() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        using var stop = new CancellationTokenSource();
        using (fixture.Vm.Runner.Work.Begin("A long task", stop))
        {
            await Until(() => fixture.Vm.Runner.Work.IsShown, "the banner");
            var button = Shown<Wpf.Ui.Controls.Button>(window.Area.WorkBanner).Single();
            button.Focus();
            await Press(Key.Down, ModifierKeys.Control);
            Assert.Same(button, Focus);
            // The last group's row, whose title is the heading.
            var last = fixture.Vm.TweakRows.OfType<TweakGroupRow>().Last();
            await Press(Key.Up, ModifierKeys.Control);
            Assert.Same(last, (Focus as TableRow)?.DataContext);
        }
    });

    /// <summary>
    /// The groups of a table are headings of the page: Ctrl with an arrow key goes from one to the next, from any row, and the
    /// row takes the focus, so the arrow keys go on from there. Up from the first comes the place's name.
    /// </summary>
    [Fact]
    public void CtrlDownGoesThroughTheGroupsOfATable() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Tweaks);
        string? Group() => ((Focus as TableRow)?.DataContext as TweakGroupRow)?.Key;
        var groups = fixture.Vm.TweakRows.OfType<TweakGroupRow>().Select(g => g.Key).ToList();
        Assert.True(groups.Count > 1);
        var seen = new List<string>();
        foreach (var _ in groups)
        {
            await Press(Key.Down, ModifierKeys.Control);
            seen.Add(Group() ?? "");
        }
        Assert.Equal(groups, seen);
        await Press(Key.Down);
        Assert.IsType<TweakItemViewModel>(((TableRow)Focus!).DataContext);
        await Press(Key.Up, ModifierKeys.Control);
        Assert.Equal(groups[^1], Group());
        foreach (var _ in groups) await Press(Key.Up, ModifierKeys.Control);
        Assert.Same(window.PageStart, Focus);
    });

    // ---- arrow keys in the navigation and in a row of tabs ----

    /// <summary>
    /// Tab stops once in the navigation and once in a row of tabs: without the arrow keys the other pages and tabs would be out
    /// of reach. The scroll viewer around them took these keys for itself.
    /// </summary>
    [Fact]
    public void TheArrowKeysGoThroughTheNavigation() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Settings);
        var items = window.Nav.MenuItems.OfType<Wpf.Ui.Controls.NavigationViewItem>().Concat(window.Nav.FooterMenuItems.OfType<Wpf.Ui.Controls.NavigationViewItem>()).Where(i => i.IsVisible).ToList();
        items[0].Focus();
        Assert.Equal(items.Skip(1).Append(items[^1]).Select(Name), await Reached(Key.Down, items.Count));
        Assert.Equal(items.AsEnumerable().Reverse().Skip(1).Append(items[0]).Select(Name), await Reached(Key.Up, items.Count));
        Assert.Equal([Name(items[^1])], await Reached(Key.End, 1));
        Assert.Equal([Name(items[0])], await Reached(Key.Home, 1));
        Assert.Equal(Page.Settings, fixture.Vm.CurrentPage);
    });

    [Fact]
    public void TheArrowKeysGoThroughARowOfTabs() => Open(async (window, fixture) =>
    {
        await GoTo(window, fixture, Page.Changes);
        var tabs = Shown<TabItem>(View(window, Page.Changes)).Where(t => t.IsVisible && t.IsEnabled).ToList();
        Assert.True(tabs.Count > 1);
        tabs[0].Focus();
        Assert.Equal(tabs.Skip(1).Append(tabs[0]).Select(Name), await Reached(Key.Right, tabs.Count));
        Assert.Equal([Name(tabs[^1])], await Reached(Key.Left, 1));
        Assert.True(tabs[^1].IsSelected);
        Assert.Equal([Name(tabs[0])], await Reached(Key.Home, 1));
        Assert.Equal([Name(tabs[^1])], await Reached(Key.End, 1));
    });

    private static string? Name(object? element) => element switch
    {
        HeaderedContentControl headered => headered.Header?.ToString(),
        ContentControl control => control.Content?.ToString(),
        _ => element?.ToString(),
    };

    /// <summary>What has the focus after each of so many presses of a key.</summary>
    private static async Task<List<string?>> Reached(Key key, int times)
    {
        List<string?> reached = [];
        for (var i = 0; i < times; i++)
        {
            await Press(key);
            reached.Add(Name(Focus));
        }
        return reached;
    }
}
