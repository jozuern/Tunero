using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The bar at the end of a table with what the ticked rows can get. It tells the window when it shows, so that the message
/// about the last action stays above it (<see cref="MainWindow"/>): the message lay over the very buttons it spoke of.
/// </summary>
public class ActionBar : Border
{
    public static readonly RoutedEvent ShownEvent = EventManager.RegisterRoutedEvent("Shown", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ActionBar));

    public ActionBar() => IsVisibleChanged += (_, e) =>
    {
        if (e.NewValue is true) RaiseEvent(new RoutedEventArgs(ShownEvent, this));
    };
}
