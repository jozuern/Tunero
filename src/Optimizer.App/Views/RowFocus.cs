using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>
/// Keeps the keyboard focus on the row someone works with, by the row's key: a rebuild of the lists (after every
/// change and every scan) creates new rows, and the focused one disappeared, so the next Tab started at the search box
/// again. The part that had the focus (the card, its switch, its check box) is found again by its type.
/// </summary>
internal static class RowFocus
{
    /// <summary>Where the keyboard focus was: the row's key and the type of the focused control.</summary>
    public readonly record struct Mark(string Key, Type Part);

    /// <summary>The row and part that has the keyboard focus inside <paramref name="scope"/>, if it is on a row.</summary>
    public static Mark? Capture(DependencyObject scope)
    {
        if (Keyboard.FocusedElement is not FrameworkElement focused || !IsWithin(focused, scope)) return null;
        return KeyOf(focused.DataContext) is { } key ? new Mark(key, focused.GetType()) : null;
    }

    /// <summary>Focuses the control of the same type on the row with the same key, when one is in view.</summary>
    public static bool Restore(DependencyObject scope, Mark mark)
    {
        var target = Find(scope, e => e.GetType() == mark.Part && e.Focusable && e.IsVisible && KeyOf(e.DataContext) == mark.Key)
            ?? Find(scope, e => e is ClickCard && e.IsVisible && KeyOf(e.DataContext) == mark.Key);
        if (target is null) return false;
        target.BringIntoView();
        return target.Focus();
    }

    /// <summary>
    /// For a page that reads its own list again (Services &amp; tasks, Startup): when the rows are replaced and the focus
    /// went with them, it goes to the same row, or after a delete to the row that took its place. A focus the user moved
    /// elsewhere (the search box, whose text filters the list) stays there.
    /// </summary>
    public static void Keep(ItemsControl list)
    {
        (Mark Mark, int Index)? last = null;
        list.GotKeyboardFocus += (_, e) =>
        {
            if (e.NewFocus is FrameworkElement f && KeyOf(f.DataContext) is { } key) last = (new Mark(key, f.GetType()), list.Items.IndexOf(f.DataContext));
        };
        list.LostKeyboardFocus += (_, e) =>
        {
            // A control that is turned off while a change runs, or goes with its row, passes the focus to what it is in.
            if (!Orphaned(e.NewFocus, e.OldFocus as DependencyObject)) last = null;
        };
        var waiting = false;
        ((INotifyCollectionChanged)list.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Reset || last is null || waiting) return;
            waiting = true;
            // The page fills the list in the same step: after it, once the new rows can be laid out.
            list.Dispatcher.BeginInvoke(() =>
            {
                waiting = false;
                if (last is not { } was || !Orphaned(Keyboard.FocusedElement, list)) return;
                var at = IndexAfter(list.Items.Cast<object>().Select(KeyOf).ToList(), was.Mark.Key, was.Index);
                if (at < 0) return;
                FocusRow(list, at, was.Mark.Part);
            }, DispatcherPriority.Loaded);
        };
    }

    /// <summary>
    /// Where the focus goes in the new rows: the row with the same key, else the one at the old place (after a delete), or
    /// the last when there are fewer. -1: no row to go to.
    /// </summary>
    internal static int IndexAfter(IReadOnlyList<string?> keys, string key, int index)
    {
        for (var i = 0; i < keys.Count; i++)
            if (keys[i] == key) return i;
        return index < 0 ? -1 : Math.Min(index, keys.Count - 1);
    }

    /// <summary>
    /// The focus is nowhere, on a control that is gone, or only on something <paramref name="element"/> is in (WPF moves it
    /// there a moment after a control went or was turned off).
    /// </summary>
    private static bool Orphaned(IInputElement? focus, DependencyObject? element) =>
        focus is not DependencyObject now || now is UIElement { IsVisible: false } || element is not null && !ReferenceEquals(now, element) && IsWithin(element, now);

    /// <summary>Scrolls to the row (the list creates only the rows in view) and focuses its control of the type, else its first one.</summary>
    private static void FocusRow(ItemsControl list, int index, Type part)
    {
        if (Panel(list) is { } panel) panel.BringIndexIntoViewPublic(index);
        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row) return;
        var target = Find(row, e => e.GetType() == part && e.Focusable && e.IsVisible && e.IsEnabled);
        if (target is not null) target.Focus();
        else row.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private static VirtualizingPanel? Panel(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as VirtualizingPanel ?? Panel(child)) is { } panel) return panel;
        }
        return null;
    }

    /// <summary>The key of a row's data: the details pane's items, the groups of the Tweaks page, services, and startup entries and tasks.</summary>
    public static string? KeyOf(object? data) => data switch
    {
        InspectorItem i => i.Key,
        TweakGroupRow g => "group:" + g.Key,
        ServiceRowVm s => "service:" + s.Name,
        StartupRow r => "startup:" + r.Entry.Key,
        _ => null,
    };

    private static bool IsWithin(DependencyObject element, DependencyObject scope)
    {
        for (var e = element; e is not null; e = e is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (ReferenceEquals(e, scope)) return true;
        return false;
    }

    private static FrameworkElement? Find(DependencyObject root, Func<FrameworkElement, bool> match)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && match(fe)) return fe;
            if (Find(child, match) is { } found) return found;
        }
        return null;
    }
}
