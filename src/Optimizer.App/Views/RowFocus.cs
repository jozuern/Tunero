using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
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

    /// <summary>The key of a row's data: the details pane's items and the groups of the Tweaks page.</summary>
    public static string? KeyOf(object? data) => data switch
    {
        InspectorItem i => i.Key,
        TweakGroupRow g => "group:" + g.Key,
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
