using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>The order and the ticks of a table, without a window.</summary>
public sealed class TableRowsTests
{
    private sealed record Thing(string Name, int? Size, string Group = "");

    private static readonly Thing[] Things = [new("b", 2), new("C", 1), new("a", null), new("d", 2)];

    private static object? Value(Thing thing, string key) => key == "name" ? thing.Name : thing.Size;

    private static string Order(TableSort sort) => string.Concat(sort.Order(Things, Value).Select(t => t.Name));

    [Fact]
    public void AColumnSortsUpThenDownThenNotAtAll()
    {
        var sort = new TableSort();
        Assert.Equal("bCad", Order(sort));
        sort.By("name");
        Assert.Equal("abCd", Order(sort));
        sort.By("name");
        Assert.Equal("dCba", Order(sort));
        sort.By("name");
        Assert.Null(sort.Key);
        Assert.Equal("bCad", Order(sort));
    }

    [Fact]
    public void ANumberSortsFromTheLargestAndWhatHasNoneStaysLast()
    {
        var sort = new TableSort();
        sort.By("size", largestFirst: true);
        // b and d are equal: they keep the order they had, in both directions
        Assert.Equal("bdCa", Order(sort));
        sort.By("size", largestFirst: true);
        Assert.Equal("Cbda", Order(sort));
        sort.By("name");
        Assert.Equal(("name", false), (sort.Key, sort.Descending));
    }

    [Fact]
    public void EachChangeOfTheOrderIsSaidOnce()
    {
        var sort = new TableSort();
        var said = 0;
        sort.Changed += (_, _) => said++;
        sort.Clear();
        sort.By("name");
        sort.Clear();
        Assert.Equal(2, said);
    }

    [Fact]
    public void TicksSurviveNewRowsAndGoWithTheirRow()
    {
        var picks = new PickSet();
        var said = 0;
        picks.Changed += (_, _) => said++;
        picks.Set("Steam", true);
        picks.Set("Steam", true);
        picks.Set("Epic", true);
        Assert.Equal((2, 2), (picks.Count, said));
        // the list was read again: other upper and lower case is the same program, and Epic is gone
        picks.KeepOnly(["STEAM", "Discord"]);
        Assert.True(picks.Has("steam"));
        Assert.False(picks.Has("Epic"));
        Assert.Equal((1, 3), (picks.Count, said));
        picks.Clear();
        Assert.Equal(0, picks.Count);
    }

    [Theory]
    [InlineData(0, false, "Impact_None")]
    [InlineData(-1, false, "Impact_None")]
    [InlineData(1, false, "Impact_Small")]
    [InlineData(2, false, "Impact_Noticeable")]
    [InlineData(3, false, "Impact_Considerable")]
    [InlineData(4, false, "Impact_Large")]
    [InlineData(5, false, "Impact_VeryLarge")]
    [InlineData(3, true, "Impact_Disputed")]
    [InlineData(0, true, "Impact_None")]
    public void TheImpactHasAWord(int rating, bool disputed, string key)
    {
        Assert.Equal(key, ImpactNames.KeyOf(rating, disputed));
        Assert.NotEqual(key, ImpactNames.Of(rating, disputed));
    }
}

/// <summary>A table in a window of its own (<see cref="RealWindow"/>): its keys, its Tab stops and what a screen reader finds.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed partial class TableListTests(RealWindow real)
{
    private sealed partial class Row(string name, bool canPick = true) : ObservableObject, IPickRow
    {
        public string RowName => name;
        public string? RowHelp => $"{name} is a row";
        public bool CanPick => canPick;
        public string? PickNote => canPick ? null : "Not this one";
        public string PickLabel => $"Select {name}";
        [ObservableProperty] private bool _isPicked;
    }

    private sealed partial class Group : ObservableObject, IGroupRow
    {
        public string RowName => "Programs";
        public string? RowHelp => null;
        [ObservableProperty] private bool _isExpanded = true;
        // As the rows' ones: the table's template binds them for every row
        public bool IsPicked => false;
    }

    private readonly ObservableCollection<object> _rows = [];
    private readonly List<object?> _opened = [], _grouped = [], _groupPicked = [];
    private readonly TableSort _sort = new();
    private TableList _table = null!;
    private Button _before = null!, _after = null!;

    private static FrameworkElementFactory Cell(Type type, int column, string? width = null)
    {
        var cell = new FrameworkElementFactory(type);
        cell.SetValue(Grid.ColumnProperty, column);
        if (width is not null) cell.SetResourceReference(UIElement.VisibilityProperty, width + "Shown");
        return cell;
    }

    /// <summary>A button, the table with three columns (box, name, a button that gives way on a narrow page) and a button.</summary>
    private FrameworkElement Content(int more = 0)
    {
        _rows.Add(new Group());
        foreach (var (name, can) in new[] { ("Apple", true), ("Banana", true), ("Cherry", false), ("Date", true), ("Elder", true) }) _rows.Add(new Row(name, can));
        for (var i = 0; i < more; i++) _rows.Add(new Row($"More {i}"));

        var line = new FrameworkElementFactory(typeof(DockPanel));
        var box = new FrameworkElementFactory(typeof(PickBox));
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding("IsPicked") { Mode = BindingMode.OneWay });
        box.SetBinding(UIElement.IsEnabledProperty, new Binding("CanPick") { FallbackValue = false });
        var act = Cell(typeof(Button), 0, "Act");
        act.SetValue(ContentControl.ContentProperty, "Open");
        act.SetValue(DockPanel.DockProperty, Dock.Right);
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding("RowName"));
        line.AppendChild(box);
        line.AppendChild(act);
        line.AppendChild(text);

        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new SortHead { Sort = _sort, Key = "name", Text = "Name" });
        head.Children.Add(new SortHead { Sort = _sort, Key = "size", Text = "Size", LargestFirst = true });

        _table = new TableList
        {
            Head = head, ItemsSource = _rows, ItemTemplate = new DataTemplate { VisualTree = line },
            OpenCommand = new RelayCommand<object>(_opened.Add), GroupCommand = new RelayCommand<object>(_grouped.Add), PickGroupCommand = new RelayCommand<object>(_groupPicked.Add),
            PickAllCommand = new RelayCommand(() =>
            {
                foreach (var row in _rows.OfType<Row>().Where(r => r.CanPick)) row.IsPicked = true;
            }),
            Columns = { new TableColumn { Key = "Act", Width = 80, From = 500 } },
        };
        _before = new Button { Content = "Before" };
        _after = new Button { Content = "After" };
        var page = new Grid();
        foreach (var part in new FrameworkElement[] { _before, _table, _after })
        {
            page.RowDefinitions.Add(new RowDefinition { Height = part == _table ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow(part, page.Children.Add(part));
        }
        return page;
    }

    private static object? Focused => Keyboard.FocusedElement;

    private string Where() => Focused switch
    {
        TableRow row => ((ITableRow)row.DataContext).RowName,
        SortHead head => $"head {head.Text}",
        PickBox => "box",
        Button b when b == _before || b == _after => (string)b.Content,
        Button => "button",
        var other => other?.GetType().Name ?? "nothing",
    };

    private string Picked => string.Concat(_rows.OfType<Row>().Where(r => r.IsPicked).Select(r => r.RowName[0]));

    [Fact]
    public void TabGoesThroughTheHeadsTheCurrentRowAndOut() => real.Run(() => Content(), async () =>
    {
        _before.Focus();
        List<string> way = [];
        for (var i = 0; i < 4; i++)
        {
            await Press(Key.Tab);
            way.Add(Where());
        }
        Assert.Equal(["head Name", "Programs", "button", "After"], way);
        // From the row the arrow keys go to its neighbors, and Tab then goes into that one
        _table.FocusRow(1);
        await Press(Key.Down);
        Assert.Equal("Banana", Where());
        way.Clear();
        for (var i = 0; i < 3; i++)
        {
            await Press(Key.Tab);
            way.Add(Where());
        }
        Assert.Equal(["box", "button", "After"], way);
        way.Clear();
        for (var i = 0; i < 5; i++)
        {
            await Press(Key.Tab, ModifierKeys.Shift);
            way.Add(Where());
        }
        Assert.Equal(["button", "box", "Banana", "head Name", "Before"], way);
        // Back again: the row that was current still is
        await Press(Key.Tab);
        await Press(Key.Right);
        Assert.Equal("head Size", Where());
        await Press(Key.Tab);
        Assert.Equal("Banana", Where());
    });

    /// <summary>A scroll bar takes its width from the rows: with heads as wide as the list, every one stood right of its column.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(400)]
    public void TheHeadsAreAsWideAsTheRows(int more) => real.Run(() => Content(more), async () =>
    {
        _table.FocusRow(1);
        await Settle();
        var row = (TableRow)Focused!;
        Assert.Equal(row.ActualWidth - row.Padding.Left - row.Padding.Right, ((FrameworkElement)_table.Head!).ActualWidth, 1);
    });

    [Fact]
    public void ARowOutOfSightGetsTheFocusBack() => real.Run(() => Content(more: 400), async () =>
    {
        _table.FocusRow(1);
        await Press(Key.End);
        Assert.Equal("More 399", Where());
        _before.Focus();
        _table.ScrollIntoView(_rows[0]);
        await Settle();
        Assert.Null(_table.ItemContainerGenerator.ContainerFromIndex(405));
        await Press(Key.Tab);
        await Press(Key.Tab);
        Assert.Equal("More 399", Where());
    });

    /// <summary>
    /// The row with the focus goes: turned off under a filter, or every row is read again. WPF hands its focus on in the middle of
    /// taking the row out. The list went to another row at once and laid itself out for that, while its own books were half
    /// changed: from then on it threw errors at the turn of the wheel, showed no rows, and in the end the window hung (2.0.19).
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ARowThatGoesTakesNothingWithIt(bool all, bool onItsButton) => real.Run(() => Content(more: 400), async () =>
    {
        _table.FocusRow(8);
        if (onItsButton) Headings.Under((TableRow)Focused!).OfType<Button>().First().Focus();
        Assert.Equal(onItsButton ? "button" : "More 2", Where());
        var (changing, laidOut) = (false, false);
        _table.LayoutUpdated += (_, _) => laidOut |= changing;
        changing = true;
        if (all) _rows.Clear();
        else _rows.RemoveAt(8);
        changing = false;
        Assert.False(laidOut, "the list was laid out in the middle of the change");
        if (all) for (var i = 0; i < 60; i++) _rows.Add(new Row($"New {i}"));
        await Settle();
        // On with the row that is at its place now, not from the top again.
        Assert.Equal(all ? "New 8" : "More 3", Where());
        var viewer = Headings.Under(_table).OfType<ScrollViewer>().First();
        viewer.ScrollToEnd();
        await Settle();
        Assert.Contains(Headings.Under(_table).OfType<TableRow>().Where(r => r.IsVisible), r => ReferenceEquals(r.DataContext, _rows[^1]));
    });

    [Fact]
    public void SpaceTicksAndShiftTicksARange() => real.Run(() => Content(), async () =>
    {
        _table.FocusRow(1);
        await Press(Key.Space);
        Assert.Equal("A", Picked);
        await Press(Key.Down);
        await Press(Key.Down);
        // Cherry cannot be ticked
        await Press(Key.Space);
        Assert.Equal("A", Picked);
        await Press(Key.Down);
        Assert.Equal("Date", Where());
        await Press(Key.Space, ModifierKeys.Shift);
        Assert.Equal("ABD", Picked);
        await Press(Key.Down, ModifierKeys.Shift);
        Assert.Equal(("ABDE", "Elder"), (Picked, Where()));
        await Press(Key.Space);
        Assert.Equal("ABD", Picked);
        await Press(Key.A, ModifierKeys.Control);
        Assert.Equal("ABDE", Picked);
        Assert.Empty(_opened);
    });

    /// <summary>Windows sends Escape as a character too: to the search by typing every name started with it, and the focus went to the first row.</summary>
    [Fact]
    public void EscapeStaysOnTheRowAndLettersFindOne() => real.Run(() => Content(), async () =>
    {
        _table.FocusRow(3);
        await Press(Key.Escape);
        await Type("\u001b");
        Assert.Equal("Cherry", Where());
        await Type("e");
        Assert.Equal("Elder", Where());
    });

    /// <summary>The same on a closed drop-down chose its first entry: a setting changed with a key that never changes one.</summary>
    [Theory]
    [InlineData("\u001b")]
    [InlineData("\r")]
    public void AKeyThatIsNoLetterLeavesADropDownAsItIs(string key)
    {
        ComboBox? box = null;
        real.Run(() => box = new ComboBox { ItemsSource = new[] { "One", "Two", "Three" }, SelectedIndex = 2 }, async () =>
        {
            box!.Focus();
            await Type(key);
            Assert.Equal("Three", box.SelectedItem);
            await Type("o");
            Assert.Equal("One", box.SelectedItem);
        });
    }

    [Fact]
    public void ARangeTakesTheStateOfTheRowItStartsAt() => real.Run(() => Content(), async () =>
    {
        foreach (var row in _rows.OfType<Row>().Where(r => r.CanPick)) row.IsPicked = true;
        _table.FocusRow(2);
        await Press(Key.Space);
        _table.FocusRow(5);
        await Press(Key.Space, ModifierKeys.Shift);
        Assert.Equal("A", Picked);
    });

    [Fact]
    public void EnterOpensARowAndLeftAndRightFoldAGroup() => real.Run(() => Content(), async () =>
    {
        _table.FocusRow(1);
        await Press(Key.Enter);
        Assert.Equal(_rows[1], Assert.Single(_opened));
        _table.FocusRow(0);
        await Press(Key.Right);
        Assert.Empty(_grouped);
        await Press(Key.Left);
        await Press(Key.Enter);
        Assert.Equal(2, _grouped.Count);
        await Press(Key.Space);
        Assert.Equal(_rows[0], Assert.Single(_groupPicked));
        Assert.Single(_opened);
    });

    [Fact]
    public void AKeyInARowBelongsToWhatHasTheFocusThere() => real.Run(() => Content(), async () =>
    {
        _table.FocusRow(2);
        await Press(Key.Tab);
        Assert.Equal("box", Where());
        await Press(Key.Space);
        Assert.Equal("B", Picked);
        await Press(Key.Enter);
        Assert.Empty(_opened);
    });

    [Fact]
    public void AColumnGivesWayOnANarrowPageAndTheOpenRowIsMarked() => real.Run(() => Content(), async () =>
    {
        TableRow Container(int i) => (TableRow)_table.ItemContainerGenerator.ContainerFromIndex(i);
        Assert.Equal((new GridLength(80), Visibility.Visible), ((GridLength)_table.FindResource("Act"), (Visibility)_table.FindResource("ActShown")));
        Application.Current.MainWindow!.Width = 400;
        await Settle();
        Assert.Equal((new GridLength(0), Visibility.Collapsed), ((GridLength)_table.FindResource("Act"), (Visibility)_table.FindResource("ActShown")));
        _table.FocusRow(2);
        await Press(Key.Tab);
        await Press(Key.Tab);
        Assert.Equal("After", Where());

        _table.OpenItem = _rows[2];
        Assert.True(Container(2).IsOpen);
        _table.OpenItem = _rows[3];
        Assert.Equal((false, true), (Container(2).IsOpen, Container(3).IsOpen));
    });

    [Fact]
    public void AHeadSortsAndSaysTheOrder() => real.Run(() => Content(), async () =>
    {
        _before.Focus();
        await Press(Key.Tab);
        var head = Assert.IsType<SortHead>(Focused);
        Assert.Equal("Name", AutomationProperties.GetName(head));
        await Press(Key.Space);
        Assert.Equal((SortArrow.Up, $"Name, {Loc.Instance["Table_SortedUp"]}"), (head.Arrow, AutomationProperties.GetName(head)));
        await Press(Key.Right);
        await Press(Key.Space);
        Assert.Equal(SortArrow.None, head.Arrow);
        Assert.Equal(SortArrow.Down, ((SortHead)Focused!).Arrow);
    });

    /// <summary>A list box tells a screen reader of its rows only: the heads, which sort, were nowhere to be found.</summary>
    [Fact]
    public void AScreenReaderFindsTheHeadsBeforeTheRows() => real.Run(() => Content(), async () =>
    {
        await Settle();
        var heard = AccessAudit.Read(_table);
        Assert.Equal(["Name", "Size", "Programs", "Apple"], heard.Where(h => h.Element is SortHead or TableRow).Take(4).Select(h => h.Name));
        Assert.All(heard.Where(h => h.Element is SortHead), h => Assert.Equal(("Button", true, true), (h.Type, h.IsStop, h.Acts)));
        // What hands the focus on to the current row is no stop of its own.
        Assert.DoesNotContain(heard, h => h.Element is ScrollContentPresenter);
    });

    /// <summary>
    /// The list takes rows out of the window to use them again, and WPF reports the columns' widths missing for each: those the
    /// smoke run leaves out, and any other resource that is missing it reports.
    /// </summary>
    [Fact]
    public void ARowTakenOutForAnotherItemMissesOnlyTheColumns() => real.Run(() => Content(more: 400), async () =>
    {
        var messages = new Messages();
        PresentationTraceSources.Refresh();
        var source = PresentationTraceSources.ResourceDictionarySource;
        var level = source.Switch.Level;
        source.Listeners.Add(messages);
        source.Switch.Level = SourceLevels.Warning;
        try
        {
            await Settle();
            _table.ScrollIntoView(_rows[^1]);
            await Settle();
            _table.ScrollIntoView(_rows[0]);
            await Settle();
        }
        finally
        {
            source.Switch.Level = level;
            source.Listeners.Remove(messages);
        }
        Assert.Contains("Resource not found; ResourceKey='ActShown'", messages.All);
        Assert.Empty(messages.All.Select(BindingMessages.Problem).OfType<string>());
        Assert.NotNull(BindingMessages.Problem("Resource not found; ResourceKey='AktShown'"));
    });

    private sealed class Messages : TraceListener
    {
        public List<string> All { get; } = [];

        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? message) => All.Add(message ?? "");

        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? format, params object?[]? args) =>
            All.Add(args is { Length: > 0 } && format is not null ? string.Format(format, args) : format ?? "");

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }
    }

    [Fact]
    public void AScreenReaderFindsTheRowsByNameAndTypingAWayToThem() => real.Run(() => Content(), async () =>
    {
        var row = (TableRow)_table.ItemContainerGenerator.ContainerFromIndex(4);
        Assert.Equal(("Date", "Date is a row"), (AutomationProperties.GetName(row), AutomationProperties.GetHelpText(row)));
        _table.FocusRow(1);
        await Type("el");
        Assert.Equal("Elder", Where());
    });
}
