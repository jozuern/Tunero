using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>"How much to show": the simple or the full view (<see cref="ViewModels.MainViewModel.FullView"/>), at the bottom of the navigation and in Settings.</summary>
public partial class ViewSwitch : UserControl
{
    public ViewSwitch() => InitializeComponent();
}
