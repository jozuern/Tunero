using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class PowerSettingView : UserControl
{
    private readonly HashSet<FrameworkElement> _kept = [];

    public PowerSettingView() => InitializeComponent();

    /// <summary>After a change its button is off or gone: the keyboard stays with this side and goes back to its box.</summary>
    private void Side_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement side && _kept.Add(side)) RowFocus.KeepWithin([side]);
    }
}
