using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>
/// One table of the place Startup (<see cref="StartTable"/>): programs, tasks, services, drivers or the other places. The
/// same search, filters, table and bar for each; which columns show, and from which width on, is told here.
/// </summary>
/// <remarks>A Grid and no UserControl: what folds in a short window (<see cref="HeadFold"/>) is looked for in the whole page.</remarks>
public partial class StartSection : Grid
{
    private StartTable? _table;

    public StartSection()
    {
        InitializeComponent();
        RowFocus.Keep(Table);
        DataContextChanged += (_, e) => Show(e.NewValue as StartTable);
    }

    private void Show(StartTable? table)
    {
        if (_table is not null) PropertyChangedEventManager.RemoveHandler(_table, OnTableChanged, "");
        _table = table;
        if (table is null) return;
        PropertyChangedEventManager.AddHandler(table, OnTableChanged, "");
        SetColumns(table);
    }

    private void OnTableChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_table is { } table && e.PropertyName is nameof(StartTable.HasImpact) or nameof(StartTable.HasVirusTotal)) SetColumns(_table);
    }

    /// <summary>A column of a table: its width, or its share of what is left, and the narrowest table with room for it.</summary>
    private readonly record struct Wide(StartColumn Column, double Width, double From, bool IsStar = false);

    /// <summary>
    /// The columns of each table, by what somebody looks for there: a service's start type and the switch of a program stay
    /// longest, what only an expert reads comes when there is room. The name's share is 1: enough for a usual name with its tag.
    /// </summary>
    private static Wide[] ColumnsOf(StartTable table) => table.Tab switch
    {
        StartupTab.SignIn =>
        [
            new(StartColumn.About, 1.1, 860, IsStar: true), new(StartColumn.Publisher, 170, 1240), new(StartColumn.State, 80, 740), new(StartColumn.Start, 170, 1420),
            new(StartColumn.Impact, 118, 520), new(StartColumn.Signature, 110, 1120), new(StartColumn.On, 96, 0),
        ],
        StartupTab.Tasks =>
        [
            new(StartColumn.About, 1.2, 1480, IsStar: true), new(StartColumn.Publisher, 170, 1040), new(StartColumn.Start, 0.6, 600, IsStar: true), new(StartColumn.Last, 136, 860),
            new(StartColumn.Next, 136, 960), new(StartColumn.Place, 0.6, 1220, IsStar: true), new(StartColumn.Signature, 110, 1340), new(StartColumn.On, 96, 0),
        ],
        StartupTab.Services =>
        [
            new(StartColumn.About, 1, 860, IsStar: true), new(StartColumn.Publisher, 170, 1100), new(StartColumn.State, 80, 600), new(StartColumn.Start, 186, 0),
            new(StartColumn.Place, 170, 1400), new(StartColumn.Signature, 110, 980),
        ],
        StartupTab.Drivers =>
        [
            new(StartColumn.Publisher, 0.7, 520, IsStar: true), new(StartColumn.State, 80, 660), new(StartColumn.Start, 150, 0), new(StartColumn.Place, 180, 880), new(StartColumn.Signature, 110, 980),
        ],
        _ =>
        [
            new(StartColumn.About, 1, 1080, IsStar: true), new(StartColumn.Publisher, 170, 700), new(StartColumn.Place, 220, 460), new(StartColumn.Signature, 110, 860), new(StartColumn.On, 96, 0),
        ],
    };

    private void SetColumns(StartTable table)
    {
        var shown = ColumnsOf(table).ToDictionary(c => c.Column.ToString());
        shown[nameof(StartColumn.VirusTotal)] = new Wide(StartColumn.VirusTotal, 130, 560);
        foreach (var column in Table.Columns)
        {
            // The one that is no column of its own, only a width from which on the tags stand beside the name.
            if (column.Key == "Tags") continue;
            var known = column.Key switch
            {
                nameof(StartColumn.Impact) => table.HasImpact,
                nameof(StartColumn.VirusTotal) => table.HasVirusTotal,
                _ => true,
            };
            if (known && shown.TryGetValue(column.Key, out var wide)) (column.Width, column.IsStar, column.From) = (wide.Width, wide.IsStar, wide.From);
            else column.From = double.PositiveInfinity;
        }
        Table.LayOutColumns();
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StartLine line } button) StartMenu.Open(button, line);
    }

    /// <summary>The right mouse button, the menu key and Shift+F10 on a row open what its More button opens.</summary>
    private void Table_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (TableList.RowOf(e.OriginalSource as DependencyObject) is not { Row: { DataContext: StartLine line } row }) return;
        // From the keyboard there is no place of the pointer.
        StartMenu.Open(row, line, atPointer: e.CursorLeft >= 0);
    }

    private void OnSetStart(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement button && _table is { } table) StartMenu.OpenStartTypes(button, table);
    }

    /// <summary>The link goes with the click: the focus moves to the search it belongs to.</summary>
    private void ShowAll_Click(object sender, RoutedEventArgs e) => SearchBox.Focus();
}
