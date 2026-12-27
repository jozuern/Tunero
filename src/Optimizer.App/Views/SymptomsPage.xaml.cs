using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>"What do you notice?": tiles, and the list for the chosen one in their place (<see cref="SymptomsViewModel"/>).</summary>
public partial class SymptomsPage : UserControl
{
    public SymptomsPage()
    {
        InitializeComponent();
        // Every scan and every change builds the rows of the open list again.
        RowFocus.Keep(ResultList, () => BackButton.Focus());
        RowFocus.Keep(FirstList, () => BackButton.Focus());
        RowFocus.Keep(ChangeList, () => BackButton.Focus());
        RowFocus.Keep(MoreList, () => BackButton.Focus());
        RowFocus.Keep(MeasureList, () => BackButton.Focus());
        RowFocus.Keep(LaterList, () => BackButton.Focus());
        // With nothing ticked any more the button is off after its run: the way back is the next thing to press.
        RowFocus.KeepWithin([MadeBar, ApplyButton]);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel { Symptoms: { } old })
            {
                old.Opened -= OnOpened;
                old.Closed -= OnClosed;
                old.GroupWanted -= OnGroupWanted;
            }
            if (e.NewValue is not MainViewModel { Symptoms: { } now }) return;
            now.Opened += OnOpened;
            now.Closed += OnClosed;
            now.GroupWanted += OnGroupWanted;
        };
    }

    /// <summary>The list starts at its top, with the way back in the keyboard's reach.</summary>
    private void OnOpened(object? sender, EventArgs e) => Later(() =>
    {
        GuideScroll.ScrollToTop();
        BackButton.Focus();
    });

    /// <summary>Back at the tiles, the keyboard is on the one that was open.</summary>
    private void OnClosed(object? sender, string id) => Later(() => Tile(t => t.Id == id)?.Focus());

    /// <summary>A group a link leads to: at the top of the page, with the keyboard on its first tile.</summary>
    private void OnGroupWanted(object? sender, string group) => Later(() =>
    {
        if (GroupList.Items.OfType<SymptomGroupRow>().FirstOrDefault(g => g.Id == group) is not { } row || GroupList.ItemContainerGenerator.ContainerFromItem(row) is not FrameworkElement part) return;
        // The focus first: it scrolls as well, but only until the tile is in view at the lower edge.
        Tile(t => t.Id == row.Tiles[0].Id)?.Focus();
        part.BringIntoView(new Rect(0, 0, part.ActualWidth, ActualHeight));
    });

    private ChoiceTile? Tile(Func<SymptomTile, bool> wanted) => Descendants(GroupList).OfType<ChoiceTile>().FirstOrDefault(t => t.DataContext is SymptomTile tile && wanted(tile));

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child)) yield return below;
        }
    }

    /// <summary>Once the page is in the window and the rows are laid out.</summary>
    private void Later(Action step) => Dispatcher.BeginInvoke(() =>
    {
        UpdateLayout();
        step();
    }, DispatcherPriority.ContextIdle);
}
