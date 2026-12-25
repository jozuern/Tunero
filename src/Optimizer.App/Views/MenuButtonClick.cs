using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// Opens the menu of a <see cref="DropDownButton"/> on every click. WPF-UI opens it when the mouse button goes up over the
/// button and never otherwise, so Enter, Space and a screen reader pressed it without anything happening.
/// </summary>
internal static class MenuButtonClick
{
    /// <summary>Once, for every such button of the app.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(DropDownButton), ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        // After a click with the mouse it is open already.
        if (sender is not DropDownButton { Flyout: ContextMenu { IsOpen: false } menu } button) return;
        menu.SetCurrentValue(FrameworkElement.MinWidthProperty, button.ActualWidth);
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
