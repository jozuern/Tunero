using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>
/// The dense list of the full view: one line per row, columns under a head that sorts, a box on each row for doing something
/// with several. One Tab stop for the heads and one for the rows: the arrow keys go from row to row, Tab goes into the row
/// they are on and then out of the list.
/// <list type="bullet">
/// <item>Space ticks the row, Shift with an arrow key or a click ticks everything in between, Ctrl+A every row.</item>
/// <item>Enter or a click opens the row; on a group's heading they open and close the group, as Left and Right do.</item>
/// <item>Ctrl with an arrow key goes to the next group, as to the next heading of any page (<see cref="Headings"/>).</item>
/// </list>
/// The rows are plain items of the page (<see cref="IPickRow"/> where they have a box, <see cref="IGroupRow"/> for headings);
/// the look is in App.xaml.
/// </summary>
public class TableList : ListBox
{

    public static readonly DependencyProperty HeadProperty = DependencyProperty.Register(nameof(Head), typeof(object), typeof(TableList));
    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(TableList));
    public static readonly DependencyProperty GroupCommandProperty = DependencyProperty.Register(nameof(GroupCommand), typeof(ICommand), typeof(TableList));
    public static readonly DependencyProperty PickGroupCommandProperty = DependencyProperty.Register(nameof(PickGroupCommand), typeof(ICommand), typeof(TableList));
    public static readonly DependencyProperty PickAllCommandProperty = DependencyProperty.Register(nameof(PickAllCommand), typeof(ICommand), typeof(TableList));

    public static readonly DependencyProperty OpenItemProperty = DependencyProperty.Register(nameof(OpenItem), typeof(object), typeof(TableList), new PropertyMetadata(null, (d, e) => ((TableList)d).OnOpenItemChanged(e.OldValue, e.NewValue)));

    /// <summary>The row whose details are open: it has a mark at its start.</summary>
    public object? OpenItem
    {
        get => GetValue(OpenItemProperty);
        set => SetValue(OpenItemProperty, value);
    }

    /// <summary>The columns with a width of their own; the one with the name takes the rest.</summary>
    public Collection<TableColumn> Columns { get; } = [];

    /// <summary>The heads of the columns (a Grid with the rows' column widths); they stay in place while the rows scroll.</summary>
    public object? Head
    {
        get => GetValue(HeadProperty);
        set => SetValue(HeadProperty, value);
    }

    /// <summary>Opens a row's details; its parameter is the row.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    /// <summary>Opens or closes a group; its parameter is the heading.</summary>
    public ICommand? GroupCommand
    {
        get => (ICommand?)GetValue(GroupCommandProperty);
        set => SetValue(GroupCommandProperty, value);
    }

    /// <summary>Ticks or clears a whole group; its parameter is the heading.</summary>
    public ICommand? PickGroupCommand
    {
        get => (ICommand?)GetValue(PickGroupCommandProperty);
        set => SetValue(PickGroupCommandProperty, value);
    }

    /// <summary>Ctrl+A.</summary>
    public ICommand? PickAllCommand
    {
        get => (ICommand?)GetValue(PickAllCommandProperty);
        set => SetValue(PickAllCommandProperty, value);
    }

    static TableList()
    {
        SelectionModeProperty.OverrideMetadata(typeof(TableList), new FrameworkPropertyMetadata(SelectionMode.Single));
        IsTextSearchEnabledProperty.OverrideMetadata(typeof(TableList), new FrameworkPropertyMetadata(true));
    }

    /// <summary>The row the next range starts at: the last one ticked or cleared by itself.</summary>
    private object? _anchor;

    protected override AutomationPeer OnCreateAutomationPeer() => new TablePeer(this);

    /// <summary>A list box tells a screen reader of its rows only: here the heads come first, they sort and tick all.</summary>
    private sealed class TablePeer(TableList table) : ListBoxAutomationPeer(table)
    {
        protected override List<AutomationPeer> GetChildrenCore()
        {
            var rows = base.GetChildrenCore() ?? [];
            return table.Head is UIElement head && new UIElementAutomationPeer(head).GetChildren() is { } heads ? [.. heads, .. rows] : rows;
        }
    }

    // ---- columns ----

    private static readonly ConcurrentDictionary<string, byte> OwnResources = [];

    /// <summary>
    /// The resource belongs to a table itself, as those of its columns. WPF looks it up once more for a row that the list takes
    /// out to use it again for another item, and finds nothing outside of the list: no row that shows lacks it.
    /// </summary>
    internal static bool IsOwnResource(string key) => OwnResources.ContainsKey(key);

    /// <summary>A column that needs more room on this PC than on others; from infinity on it has none at all.</summary>
    internal void SetFrom(string key, double from)
    {
        Columns.First(c => c.Key == key).From = from;
        LayOutColumns();
    }

    /// <summary>After a change of what the columns need (<see cref="TableColumn"/>): they come and go at the width the list has now.</summary>
    internal void LayOutColumns() => LayOutColumns(ActualWidth > 0 ? ActualWidth : double.MaxValue);

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        LayOutColumns(double.MaxValue);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (sizeInfo.WidthChanged) LayOutColumns(sizeInfo.NewSize.Width);
    }

    /// <summary>
    /// Every column's width and whether it shows, as resources of the list: "Impact" and "ImpactShown" for the column Impact.
    /// The heads and the rows, which are built and recycled while the list scrolls, take both from there. "ImpactHidden" is for
    /// what stands in the name's column instead while the column has no room, and "ImpactSpan" for what takes that room over (one
    /// column with it, two without).
    /// </summary>
    private void LayOutColumns(double width)
    {
        foreach (var column in Columns)
        {
            var shown = width >= column.From;
            if (Resources[column.Key + "Shown"] is Visibility now && now == Visibility.Visible == shown) continue;
            Resources[column.Key] = shown && column.IsStar ? new GridLength(column.Width, GridUnitType.Star) : new GridLength(shown ? column.Width : 0);
            Resources[column.Key + "Shown"] = shown ? Visibility.Visible : Visibility.Collapsed;
            Resources[column.Key + "Hidden"] = shown ? Visibility.Collapsed : Visibility.Visible;
            Resources[column.Key + "Span"] = shown ? 1 : 2;
        }
        foreach (var key in Resources.Keys.OfType<string>()) OwnResources.TryAdd(key, 0);
    }

    // ---- the row that is open ----

    private void OnOpenItemChanged(object? before, object? now)
    {
        if (before is not null && ItemContainerGenerator.ContainerFromItem(before) is TableRow old) old.IsOpen = false;
        if (now is not null && ItemContainerGenerator.ContainerFromItem(now) is TableRow row) row.IsOpen = true;
    }

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (element is TableRow row) row.IsOpen = ReferenceEquals(item, OpenItem);
    }

    // ---- keys ----

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        // Back out of the rows: what holds them is a Tab stop and would hand the focus to its row again.
        if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Shift && e.OriginalSource is ListBoxItem row && RowsOf(row) is { } rows) e.Handled = rows.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && PickAllCommand is { } all && e.OriginalSource is not TextBoxBase)
        {
            if (all.CanExecute(null)) all.Execute(null);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Only on the row itself: a key on a switch or a button in the row belongs to that.
        if (e.OriginalSource is not ListBoxItem container)
        {
            base.OnKeyDown(e);
            return;
        }
        if (ItemContainerGenerator.ItemFromContainer(container) is { } item && item != DependencyProperty.UnsetValue && OnRowKey(item, e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
        // From a row to a row: the list looks for the nearest thing that takes the focus, which can be a button in the row.
        if (Keyboard.FocusedElement is DependencyObject focused and not ListBoxItem && ContainerFromElement(this, focused) is ListBoxItem row) row.Focus();
    }

    /// <summary>What a key does on a row; false: the list's own meaning (Home, End, page up and down).</summary>
    internal bool OnRowKey(object item, Key key, ModifierKeys modifiers)
    {
        switch (key, modifiers)
        {
            case (Key.Space, ModifierKeys.None or ModifierKeys.Control):
                Pick(item, range: false);
                return true;
            case (Key.Space, ModifierKeys.Shift):
                Pick(item, range: true);
                return true;
            case (Key.Enter, ModifierKeys.None):
                Open(item);
                return true;
            case (Key.Right, ModifierKeys.None) when item is IGroupRow { IsExpanded: false }:
            case (Key.Left, ModifierKeys.None) when item is IGroupRow { IsExpanded: true }:
                Open(item);
                return true;
            case (Key.Up or Key.Down, ModifierKeys.None):
                FocusRow(Math.Clamp(Items.IndexOf(item) + (key == Key.Down ? 1 : -1), 0, Items.Count - 1));
                return true;
            case (Key.Up or Key.Down, ModifierKeys.Shift):
                return ExtendTo(Items.IndexOf(item), key == Key.Down ? 1 : -1);
            default:
                return false;
        }
    }

    private void Open(object item)
    {
        var command = item is IGroupRow ? GroupCommand : OpenCommand;
        if (command?.CanExecute(item) == true) command.Execute(item);
    }

    /// <summary>Shift with an arrow key: the row it starts from and the next one get the tick, and the focus goes along.</summary>
    private bool ExtendTo(int from, int step)
    {
        var to = from + step;
        if (from < 0 || to < 0 || to >= Items.Count) return true;
        if (Items[from] is IPickRow { CanPick: true } start) start.IsPicked = true;
        if (Items[to] is IPickRow { CanPick: true } end) end.IsPicked = true;
        _anchor ??= Items[from];
        SayPicked(Items[to]);
        FocusRow(to);
        return true;
    }

    // ---- ticks ----

    /// <summary>
    /// The tick of one row turned over, or with <paramref name="range"/> every row from the last one that was ticked to this one
    /// set to what that one is. On a heading: its whole group.
    /// </summary>
    internal void Pick(object item, bool range)
    {
        if (item is IGroupRow)
        {
            if (PickGroupCommand?.CanExecute(item) == true) PickGroupCommand.Execute(item);
            return;
        }
        if (item is not IPickRow row) return;
        var (from, to) = (_anchor is null ? -1 : Items.IndexOf(_anchor), Items.IndexOf(item));
        if (range && from >= 0 && to >= 0 && _anchor is IPickRow { IsPicked: var on })
        {
            for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                if (Items[i] is IPickRow { CanPick: true } between) between.IsPicked = on;
            SayPicked(item);
            return;
        }
        if (!row.CanPick) return;
        row.IsPicked = !row.IsPicked;
        _anchor = item;
        SayPicked(item);
    }

    /// <summary>The focus stays on the row, whose box has none: without this a screen reader would say nothing.</summary>
    private static void SayPicked(object item)
    {
        if (item is IPickRow { CanPick: true } row) Announcer.Say(Loc.Instance[row.IsPicked ? "Table_Picked" : "Table_NotPicked"]);
    }

    // ---- mouse ----

    private ListBoxItem? _pressed;

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        _pressed = e.OriginalSource is DependencyObject source ? ContainerFromElement(this, source) as ListBoxItem : null;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var pressed = _pressed;
        _pressed = null;
        base.OnMouseLeftButtonUp(e);
        // A click on a button, a switch or a box of the row is handled there and does not come here.
        if (e.Handled || e.OriginalSource is not DependencyObject source || ContainerFromElement(this, source) is not ListBoxItem container || container != pressed) return;
        if (ItemContainerGenerator.ItemFromContainer(container) is not { } item || item == DependencyProperty.UnsetValue) return;
        switch (Keyboard.Modifiers)
        {
            case ModifierKeys.None: Open(item); break;
            case ModifierKeys.Control: Pick(item, range: false); break;
            case ModifierKeys.Shift: Pick(item, range: true); break;
        }
    }

    // ---- the focus ----

    /// <summary>What the rows scroll in.</summary>
    private static ScrollContentPresenter? RowsOf(DependencyObject? row)
    {
        while (row is not null and not ScrollContentPresenter) row = VisualTreeHelper.GetParent(row);
        return row as ScrollContentPresenter;
    }

    /// <summary>Where the row with the focus stood: when it goes, the one that is at its place then comes after it.</summary>
    private int _focusedAt = -1;

    /// <summary>The focus comes to the list by Tab, or from the page: on to the row that had it last, else to the first one.</summary>
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (!IsBesideRows(e.NewFocus))
        {
            if (e.NewFocus is DependencyObject part && ContainerFromElement(this, part) is { } row) _focusedAt = ItemContainerGenerator.IndexFromContainer(row);
        }
        // The row with the focus is being taken out of the list, and WPF hands the focus on in the middle of that. To go to a row
        // now would lay the list out while its panel and its rows do not match: from then on it throws at every turn of the
        // wheel, shows no rows and hangs the window. So only once the change is through, and after RowFocus, which knows the row.
        else if (e.OldFocus is Visual old && PresentationSource.FromVisual(old) is null) Dispatcher.BeginInvoke(GoOnAfterChange, DispatcherPriority.Input);
        else FocusRow(Math.Max(SelectedIndex, 0));
    }

    /// <summary>The focus is on the list itself or on what its rows scroll in, not on a row.</summary>
    internal bool IsBesideRows(IInputElement? focus) => ReferenceEquals(focus, this) || focus is ScrollContentPresenter rows && RowFocus.IsWithin(rows, this);

    /// <summary>On to the row that is where the one with the focus was. Somebody who has scrolled away from it since is left where they are.</summary>
    private void GoOnAfterChange()
    {
        if (!IsBesideRows(Keyboard.FocusedElement) || Items.Count == 0) return;
        var at = Math.Clamp(_focusedAt, 0, Items.Count - 1);
        if (ItemContainerGenerator.ContainerFromIndex(at) is TableRow) FocusRow(at);
        else SelectedIndex = at;
    }

    /// <summary>The row an element is in, and its list; null outside a table.</summary>
    internal static (TableList List, TableRow Row)? RowOf(DependencyObject? element)
    {
        TableRow? row = null;
        for (var e = element; e is Visual; e = VisualTreeHelper.GetParent(e))
        {
            row ??= e as TableRow;
            if (e is TableList list) return row is null ? null : (list, row);
        }
        return null;
    }

    /// <summary>Scrolls to a row and gives it the focus (the list builds only the rows in view).</summary>
    internal void FocusRow(int index)
    {
        if (index < 0 || index >= Items.Count) return;
        SelectedIndex = index;
        ScrollIntoView(Items[index]);
        UpdateLayout();
        if (ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem row) row.Focus();
        else Dispatcher.BeginInvoke(() => (ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem)?.Focus(), DispatcherPriority.Loaded);
    }

    protected override DependencyObject GetContainerForItemOverride() => new TableRow();

    protected override bool IsItemItsOwnContainerOverride(object item) => item is TableRow;
}

/// <summary>A column of a <see cref="TableList"/>.</summary>
public sealed class TableColumn
{
    /// <summary>The name of its two resources: the width, and with "Shown" behind it the visibility.</summary>
    public string Key { get; set; } = "";

    /// <summary>0 for a part of another column that gives way in a narrow list, as the tags behind a name do.</summary>
    public double Width { get; set; }

    /// <summary>The width is a share of what the other columns leave, as the name's own ("*").</summary>
    public bool IsStar { get; set; }

    /// <summary>The narrowest list that has room for it; infinity: it does not show at all.</summary>
    public double From { get; set; }
}

/// <summary>A row of a <see cref="TableList"/>. Tab goes into the row that is current, and past all others.</summary>
public class TableRow : ListBoxItem
{
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(TableRow));

    /// <summary>Its details are open.</summary>
    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }
}

/// <summary>
/// The box at the start of a row. It does not turn over by itself: the list does it, with Shift for a range
/// (<see cref="TableList.Pick"/>), and the box follows its row. A screen reader's own click comes the same way.
/// </summary>
public class PickBox : CheckBox
{
    static PickBox() => DefaultStyleKeyProperty.OverrideMetadata(typeof(PickBox), new FrameworkPropertyMetadata(typeof(CheckBox)));

    protected override void OnToggle()
    {
        DependencyObject? up = this;
        while (up is not null and not TableList) up = VisualTreeHelper.GetParent(up);
        if (up is TableList list && DataContext is { } item) list.Pick(item, Keyboard.Modifiers == ModifierKeys.Shift);
    }
}

/// <summary>
/// The head of a column that sorts: a click sorts by it, another turns the order round, a third goes back to the groups
/// (<see cref="TableSort"/>). Screen readers hear the order with the name.
/// </summary>
public class SortHead : Button
{
    public static readonly DependencyProperty SortProperty = DependencyProperty.Register(nameof(Sort), typeof(TableSort), typeof(SortHead), new PropertyMetadata(null, (d, e) => ((SortHead)d).OnSortChanged(e)));
    public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(nameof(Key), typeof(string), typeof(SortHead), new PropertyMetadata("", (d, _) => ((SortHead)d).Update()));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(SortHead), new PropertyMetadata("", (d, _) => ((SortHead)d).Update()));
    private static readonly DependencyPropertyKey ArrowKey = DependencyProperty.RegisterReadOnly(nameof(Arrow), typeof(SortArrow), typeof(SortHead), new PropertyMetadata(SortArrow.None));
    public static readonly DependencyProperty ArrowProperty = ArrowKey.DependencyProperty;

    public TableSort? Sort
    {
        get => (TableSort?)GetValue(SortProperty);
        set => SetValue(SortProperty, value);
    }

    /// <summary>What the page sorts by (<see cref="TableSort.Key"/>).</summary>
    public string Key
    {
        get => (string)GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The first click sorts from the largest: for impact, time and size.</summary>
    public bool LargestFirst { get; set; }

    public SortArrow Arrow => (SortArrow)GetValue(ArrowProperty);

    private void OnSortChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is TableSort old) System.ComponentModel.PropertyChangedEventManager.RemoveHandler(old, OnOrder, "");
        if (e.NewValue is TableSort now) System.ComponentModel.PropertyChangedEventManager.AddHandler(now, OnOrder, "");
        Update();
    }

    private void OnOrder(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        var arrow = Sort is not { } sort || sort.Key != Key ? SortArrow.None : sort.Descending ? SortArrow.Down : SortArrow.Up;
        SetValue(ArrowKey, arrow);
        AutomationProperties.SetName(this, arrow == SortArrow.None ? Text
            : $"{Text}, {Loc.Instance[arrow == SortArrow.Up ? "Table_SortedUp" : "Table_SortedDown"]}");
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (Sort is not { } sort) return;
        sort.By(Key, LargestFirst);
        Announcer.Say(AutomationProperties.GetName(this));
    }
}

public enum SortArrow { None, Up, Down }
