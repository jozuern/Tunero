using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The navigation pane of a window that is too low for all pages scrolls. The item of the open page stays in view there:
/// opened by the search or a link, or in a window made smaller, it was somewhere under the footer. The same for the item
/// the arrow keys are on. What the user scrolls away with the wheel stays away until then.
/// </summary>
internal static class NavScroll
{
    /// <summary>Where the pane has to be scrolled to for an item to be in view as a whole; the offset it has when it is.</summary>
    internal static double OffsetFor(double top, double height, double offset, double viewport)
    {
        if (top < offset || height > viewport) return Math.Max(0, top);
        return top + height > offset + viewport ? top + height - viewport : offset;
    }

    /// <summary>Scrolls <paramref name="viewer"/> no further than needed to show <paramref name="item"/>.</summary>
    internal static void Show(ScrollViewer viewer, FrameworkElement item)
    {
        if (!item.IsVisible || item.ActualHeight <= 0 || viewer.ViewportHeight <= 0 || !viewer.IsAncestorOf(item)) return;
        var top = item.TransformToAncestor(viewer).Transform(new Point(0, 0)).Y + viewer.VerticalOffset;
        var to = OffsetFor(top, item.ActualHeight, viewer.VerticalOffset, viewer.ViewportHeight);
        if (Math.Abs(to - viewer.VerticalOffset) > 0.5) viewer.ScrollToVerticalOffset(to);
    }

    /// <summary>For the smoke run: the pane, and whether an item in it shows as a whole.</summary>
    internal static ScrollViewer? Pane(NavigationView nav) => nav.Template?.FindName("PART_ScrollViewer", nav) as ScrollViewer;

    internal static bool Shows(ScrollViewer viewer, FrameworkElement item) =>
        !viewer.IsAncestorOf(item) || item.TransformToAncestor(viewer).Transform(new Point(0, 0)).Y is var top && top > -1 && top + item.ActualHeight < viewer.ViewportHeight + 1;

    /// <summary>Follows the open page and the keyboard focus from now on, and every change of the room: the window's size, the text size, the pane folded or opened, its headings.</summary>
    /// <param name="open">The item of the open page.</param>
    /// <returns>Call it when another page opened.</returns>
    internal static Action Follow(NavigationView nav, Func<FrameworkElement?> open)
    {
        nav.ApplyTemplate();
        if (Pane(nav) is not { } viewer) return () => { };
        // WPF-UI's own bar here fades out when nothing moves: nobody saw that there are more pages below. The pages' bar stays.
        viewer.SetResourceReference(FrameworkElement.StyleProperty, typeof(ScrollViewer));
        // The bar lies over the items: in the open pane they end before it, so it does not touch the count at the Overview.
        var content = viewer.Content as FrameworkElement;
        var margin = content?.Margin ?? default;
        void MakeRoom()
        {
            var room = nav.IsPaneOpen && viewer.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 8 : 0;
            if (content is not null) content.Margin = new Thickness(margin.Left, margin.Top, margin.Right + room, margin.Bottom);
        }
        void ShowOpen()
        {
            if (open() is { } item) Show(viewer, item);
        }
        viewer.ScrollChanged += (_, e) =>
        {
            // After the layout that changed the room, which can still go on (the pane folds, its headings give way).
            if (!ReferenceEquals(e.OriginalSource, viewer)) return;
            MakeRoom();
            if (e.ViewportHeightChange != 0 || e.ExtentHeightChange != 0) viewer.Dispatcher.BeginInvoke(ShowOpen, DispatcherPriority.Loaded);
        };
        viewer.GotKeyboardFocus += (_, e) =>
        {
            for (var at = e.NewFocus as DependencyObject; at is Visual && !ReferenceEquals(at, viewer); at = VisualTreeHelper.GetParent(at))
                if (at is NavigationViewItem item) Show(viewer, item);
        };
        MakeRoom();
        viewer.Dispatcher.BeginInvoke(ShowOpen, DispatcherPriority.Loaded);
        return ShowOpen;
    }
}
