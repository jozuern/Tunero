using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class ToolsPage : UserControl
{
    public ToolsPage()
    {
        InitializeComponent();
        RowFocus.Keep(PowerList);
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is MainViewModel { Network: { } network }) network.Connection.StepEnded += ConnectionStep_Ended;
        };
    }

    // The connection check's next step turns its button off while it runs, and after a change the button goes with the old
    // result: the focus goes back to it, or to Check again. Somebody who went elsewhere meanwhile stays there.

    private bool _stepPressed;

    private void ConnectionStep_Click(object sender, RoutedEventArgs e) => _stepPressed = true;

    private void ConnectionStep_Ended(object? sender, EventArgs e)
    {
        if (!_stepPressed) return;
        _stepPressed = false;
        // Once the bindings have hidden the button or turned it on again.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            var elsewhere = Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true } focused and not Window && !focused.IsAncestorOf(CheckConnection);
            if (IsVisible && !elsewhere) (ConnectionStep.IsVisible ? ConnectionStep : CheckConnection).Focus();
        });
    }
}
