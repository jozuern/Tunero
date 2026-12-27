using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>Every tweak in one dense table: search, chips, filters, sorting, and a bar for what is ticked.</summary>
public partial class TweakTableView : UserControl
{
    public TweakTableView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old)
            {
                old.TweakGroupWanted -= OnGroupWanted;
                old.TweakWanted -= OnTweakWanted;
            }
            if (e.NewValue is not MainViewModel now) return;
            now.TweakGroupWanted += OnGroupWanted;
            now.TweakWanted += OnTweakWanted;
        };
    }

    /// <summary>The search, a symptom or another page leads to a group: after the page is laid out its heading goes to the top of the table and takes the focus.</summary>
    private void OnGroupWanted(object? sender, string key) => Dispatcher.BeginInvoke(() =>
    {
        if (Table.Items.OfType<TweakGroupRow>().FirstOrDefault(g => g.Key == key) is not { } group) return;
        RowFocus.ShowAtTop(Table, group);
        Table.FocusRow(Table.Items.IndexOf(group));
    }, DispatcherPriority.ContextIdle);

    /// <summary>The same for one tweak. The details that open beside the table make it narrower, so its rows are laid out again first.</summary>
    private void OnTweakWanted(object? sender, TweakItemViewModel row) => Dispatcher.BeginInvoke(() =>
    {
        if (!Table.Items.Contains(row)) return;
        Table.SelectedItem = row;
        Table.ScrollIntoView(row);
    }, DispatcherPriority.ContextIdle);

    /// <summary>The link goes with the click: the focus moves to the search it belongs to.</summary>
    private void HiddenMatches_Click(object sender, RoutedEventArgs e) => SearchBox.Focus();
}
