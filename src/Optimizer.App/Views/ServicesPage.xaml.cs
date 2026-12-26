using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class ServicesPage : UserControl
{
    public ServicesPage()
    {
        InitializeComponent();
        RowFocus.Keep(ServiceList);
        RowFocus.Keep(TaskList);
    }

    /// <summary>The link goes with the click: the focus moves to the search it belongs to.</summary>
    private void HiddenMatches_Click(object sender, RoutedEventArgs e) => (TaskSearch.IsVisible ? TaskSearch : ServiceSearch).Focus();

    /// <summary>More options of a task row opens its menu under the button, as on the Startup page.</summary>
    private void OnMoreOptions(object sender, RoutedEventArgs e) => StartupPage.OpenMenu(sender as FrameworkElement);
}
