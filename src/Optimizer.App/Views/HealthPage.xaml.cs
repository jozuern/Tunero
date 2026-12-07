using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class HealthPage : UserControl
{
    public HealthPage() => InitializeComponent();

    /// <summary>The benchmark's game list reads the running programs again each time it opens (step 1: start the game, then pick it).</summary>
    private void Games_DropDownOpened(object? sender, EventArgs e)
    {
        if ((DataContext as MainViewModel)?.Health.RefreshProcessesCommand is { } refresh && refresh.CanExecute(null)) refresh.Execute(null);
    }
}
