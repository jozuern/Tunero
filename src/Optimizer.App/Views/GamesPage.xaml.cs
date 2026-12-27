using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class GamesPage : UserControl
{
    public GamesPage()
    {
        InitializeComponent();
        // The page and its view model both live as long as the window.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is MainViewModel { Games: { } games }) games.PropertyChanged += Games_PropertyChanged;
        };
    }

    /// <summary>A game was added, or the one next to a removed game: into view, with the focus.</summary>
    private void Games_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(GamesViewModel.ShownRow) || sender is not GamesViewModel { ShownRow: { } row }) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RowFocus.Show(GameList, row));
    }

    /// <summary>Scrolled out of view, the parts above the games stay built: what was typed or chosen in them would go with them, and the search leads to them.</summary>
    private void GameList_CleanUpVirtualizedItem(object sender, CleanUpVirtualizedItemEventArgs e)
    {
        if (e.Value is GamesTopRow) e.Cancel = true;
    }

    /// <summary>The Undo button went with the change it undid: the focus goes to the choice beside it, if it was on the button.</summary>
    private void Undo_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && sender is FrameworkElement { IsKeyboardFocused: true, Tag: UIElement { IsVisible: true } next }) next.Focus();
    }
}
