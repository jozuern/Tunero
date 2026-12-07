using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class OverviewPage : UserControl
{
    public OverviewPage() => InitializeComponent();

    /// <summary>"To check or change by hand": the Manual checks page lists what Tunero cannot change itself.</summary>
    private void Advisor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.CurrentPage = ViewModels.Page.Advisor;
    }

    /// <summary>The info button after the score: a click or a tap opens its tooltip (how the score is counted), a second one closes it.</summary>
    private void ScoreHelp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { ToolTip: ToolTip tip } button) return;
        tip.PlacementTarget = button;
        tip.IsOpen = !tip.IsOpen;
    }
}
