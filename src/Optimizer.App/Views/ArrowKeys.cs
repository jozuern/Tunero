using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Optimizer.App.Views;

/// <summary>
/// The arrow keys, Home and End in the navigation and in a row of tabs, which are one Tab stop each. WPF would move the focus
/// itself, but both stand in a scroll viewer: with WPF-UI's template, whose content presenter has no name, that one takes these
/// keys for scrolling, and the other pages and tabs were out of the keyboard's reach.
/// </summary>
internal static class ArrowKeys
{
    /// <summary>On the panel of a row of tabs: Left and Right go around in it.</summary>
    public static readonly DependencyProperty TabRowProperty = DependencyProperty.RegisterAttached("TabRow", typeof(bool), typeof(ArrowKeys), new PropertyMetadata(false, (d, _) =>
    {
        if (d is Panel row) row.KeyDown += (_, e) => Move(row.Children.OfType<UIElement>(), e, Key.Left, Key.Right, around: true);
    }));

    public static bool GetTabRow(DependencyObject o) => (bool)o.GetValue(TabRowProperty);
    public static void SetTabRow(DependencyObject o, bool value) => o.SetValue(TabRowProperty, value);

    /// <summary>Gives the focus to the item before or after the one that has it, or to the first or last.</summary>
    /// <param name="around">After the last comes the first again.</param>
    internal static void Move(IEnumerable<UIElement> all, KeyEventArgs e, Key back, Key forward, bool around = false)
    {
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        var items = all.Where(i => i is { IsVisible: true, IsEnabled: true, Focusable: true }).ToList();
        // Only from an item itself: a key in something inside of it is not meant for the row.
        var at = items.FindIndex(i => ReferenceEquals(i, e.OriginalSource));
        if (at < 0) return;
        var to = e.Key == back ? at - 1 : e.Key == forward ? at + 1 : e.Key == Key.Home ? 0 : e.Key == Key.End ? items.Count - 1 : -2;
        if (to == -2) return;
        if (around) to = (to + items.Count) % items.Count;
        if (to >= 0 && to < items.Count) items[to].Focus();
        e.Handled = true;
    }
}
