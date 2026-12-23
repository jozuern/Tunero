using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// The mouse wheel over a closed drop-down scrolls the page, as in Windows Settings. WPF's own ComboBox takes the next entry
/// while it has the keyboard focus: after choosing a profile, turning the wheel to read on moved the profile along with
/// every notch and saved it. An open list keeps the wheel.
/// </summary>
internal static class ComboBoxWheel
{
    /// <summary>Once at start, for every drop-down of the app.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewMouseWheel));

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ComboBox { IsDropDownOpen: false } box || VisualTreeHelper.GetParent(box) is not UIElement parent) return;
        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = box });
    }
}
