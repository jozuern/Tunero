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

    /// <summary>More options of a task row opens its menu under the button, as on the Startup page.</summary>
    private void OnMoreOptions(object sender, RoutedEventArgs e) => StartupPage.OpenMenu(sender as FrameworkElement);
}
