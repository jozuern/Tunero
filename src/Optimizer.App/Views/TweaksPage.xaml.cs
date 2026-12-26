using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class TweaksPage : UserControl
{
    /// <summary>Below this the search box, the view, the impact filter with its info button and the Filter button do not fit on one line (German, details pane open).</summary>
    private const double OneLineWidth = 880;

    public TweaksPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.TweakGroupWanted -= OnGroupWanted;
            if (e.NewValue is MainViewModel now) now.TweakGroupWanted += OnGroupWanted;
        };
    }

    /// <summary>The search, a symptom or another page leads to a group: after the page is laid out its heading goes to the top of the list and takes the focus.</summary>
    private void OnGroupWanted(object? sender, string key) => Dispatcher.BeginInvoke(() =>
    {
        if (TweakList.Items.OfType<TweakGroupRow>().FirstOrDefault(g => g.Key == key) is { } group) RowFocus.ShowAtTop(TweakList, group);
    }, DispatcherPriority.ContextIdle);

    /// <summary>The link goes with the click: the focus moves to the search it belongs to.</summary>
    private void HiddenMatches_Click(object sender, RoutedEventArgs e) => SearchBox.Focus();

    private void FilterRow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = FilterRow.ActualWidth < OneLineWidth;
        Grid.SetRow(Filters, narrow ? 1 : 0);
        Grid.SetColumn(Filters, narrow ? 0 : 1);
        Grid.SetColumnSpan(SearchBox, narrow ? 2 : 1);
        Filters.Margin = new Thickness(0, narrow ? 8 : 0, 0, -8);   // each part has 8 px under it, for the next line
        SearchBox.Margin = new Thickness(0, 0, narrow ? 0 : 16, 0);
    }

    /// <summary>
    /// The counts keep the line beside the buttons while they need at most two lines there; otherwise (German, details
    /// pane open) the buttons go under them, left aligned, so the counts do not break into a narrow column.
    /// </summary>
    private void ListRow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // The row's parts side by side, each measured at its own width.
        var text = ListInfo.Children.OfType<UIElement>().Where(c => c.Visibility == Visibility.Visible).Sum(c => c.DesiredSize.Width);
        var below = GoBelow(text, ListRow.ActualWidth, ListActions.DesiredSize.Width, ListActions.Margin);
        if (below == (DockPanel.GetDock(ListActions) == Dock.Bottom)) return;
        DockPanel.SetDock(ListActions, below ? Dock.Bottom : Dock.Right);
        ListActions.HorizontalAlignment = below ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        ListActions.Margin = below ? UnderCounts : BesideCounts;
    }

    internal static readonly Thickness UnderCounts = new(0, 8, 0, 0), BesideCounts = new(16, 0, 0, 0);

    /// <summary>
    /// The counts against the width they get beside the buttons; a little room is lost where they wrap between their parts. The
    /// buttons count without their margin, which differs in the two places: with it each place asked for the other one at some
    /// widths, and the window hung in a layout that never ended.
    /// </summary>
    internal static bool GoBelow(double counts, double row, double buttons, Thickness margin) =>
        counts > 1.8 * (row - (buttons - margin.Left - margin.Right) - BesideCounts.Left);
}
