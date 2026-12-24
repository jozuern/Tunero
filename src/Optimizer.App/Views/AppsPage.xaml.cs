using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class AppsPage : UserControl
{
    public AppsPage()
    {
        InitializeComponent();
        // The window sets the page's view model right after creating it.
        DataContextChanged += (_, _) => AppsList.ItemsSource = DataContext is MainViewModel vm ? AppsListItems.For(vm.Apps) : null;
    }

    /// <summary>"Leave out for good" and its way back move the row to the other list: the focus stays on the card.</summary>
    private void OnUpgradesCreated(object? sender, EventArgs e) => RowFocus.KeepWithin([(FrameworkElement)sender!]);
}
