using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Optimizer.App.Views;

public partial class FirstStartView : UserControl
{
    private bool _installHadFocus;

    public FirstStartView()
    {
        InitializeComponent();
        // Install is turned off while it runs and loses the keyboard with that: when it could not go ahead, the keyboard is back on it.
        InstallButton.IsEnabledChanged += (_, e) =>
        {
            if (e.NewValue is false) _installHadFocus = InstallButton.IsKeyboardFocused;
            else if (_installHadFocus) Dispatcher.BeginInvoke(() => InstallButton.Focus(), DispatcherPriority.Input);
        };
    }

    /// <summary>The card goes with its answer: the keyboard goes on with the control that follows it, not at the top of the window.</summary>
    private void Answered_Click(object sender, RoutedEventArgs e)
    {
        if (!Offer.IsKeyboardFocusWithin) return;
        Offer.MoveFocus(new TraversalRequest(FocusNavigationDirection.Last));
        (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }
}
