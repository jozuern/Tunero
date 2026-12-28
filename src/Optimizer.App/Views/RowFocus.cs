using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.ViewModels;
using Optimizer.Core.Tools;

namespace Optimizer.App.Views;

/// <summary>
/// Keeps the keyboard focus on the row someone works with, by the row's key: a rebuild of the lists (after every
/// change and every scan) creates new rows, and the focused one disappeared, so the next Tab started at the search box
/// again. The part that had the focus (the card, its switch, its check box) is found again by its type.
/// </summary>
internal static class RowFocus
{
    /// <summary>
    /// Where the keyboard focus was: the row's key, the type of the focused control, and its AutomationId where a row has
    /// several of a type (Details, Values and Undo of a change).
    /// </summary>
    public readonly record struct Mark(string Key, Type Part, string Id = "")
    {
        internal static Mark Of(string key, FrameworkElement focused) => new(key, focused.GetType(), IdOf(focused));

        internal bool IsPart(FrameworkElement e) => e.GetType() == Part && IdOf(e) == Id;

        private static string IdOf(FrameworkElement e) => System.Windows.Automation.AutomationProperties.GetAutomationId(e) ?? "";
    }

    /// <summary>The row and part that has the keyboard focus inside <paramref name="scope"/>, if it is on a row.</summary>
    /// <param name="place">The control that had it and is off now, instead of what WPF gave the focus to.</param>
    public static Mark? Capture(DependencyObject scope, DependencyObject? place = null)
    {
        if ((place ?? Keyboard.FocusedElement as DependencyObject) is not FrameworkElement focused || !IsWithin(focused, scope)) return null;
        return KeyOf(focused.DataContext) is { } key ? Mark.Of(key, focused) : null;
    }

    /// <summary>Focuses the control of the same type on the row with the same key, when one is in view.</summary>
    public static bool Restore(DependencyObject scope, Mark mark)
    {
        var target = Find(scope, e => mark.IsPart(e) && e.Focusable && e.IsVisible && KeyOf(e.DataContext) == mark.Key)
            ?? Find(scope, e => e is ClickCard or TableRow && e.IsVisible && KeyOf(e.DataContext) == mark.Key);
        if (target is null) return false;
        target.BringIntoView();
        return target.Focus();
    }

    /// <summary>The same for a row that can be out of view: its list goes back to it (a list builds only the rows in view).</summary>
    public static bool Show(DependencyObject scope, Mark mark)
    {
        if (Restore(scope, mark)) return true;
        if (Find(scope, e => e is ItemsControl { IsVisible: true } l && l.Items.Cast<object>().Any(i => KeyOf(i) == mark.Key)) is not ItemsControl list) return false;
        FocusRow(list, list.Items.Cast<object>().ToList().FindIndex(i => KeyOf(i) == mark.Key), mark);
        return list.IsKeyboardFocusWithin;
    }

    /// <summary>
    /// For a page that reads its own list again (Services &amp; tasks, Startup): when the rows are replaced and the focus
    /// went with them, it goes to the same row, or after a delete to the row that took its place. A focus the user moved
    /// elsewhere (the search box, whose text filters the list) stays there. <paramref name="whenEmpty"/> runs when no row
    /// is left to take it, with <paramref name="sameOnly"/> also when only the row itself is gone.
    /// </summary>
    public static void Keep(ItemsControl list, Action? whenEmpty = null, bool sameOnly = false)
    {
        (Mark Mark, int Index)? last = null;
        list.GotKeyboardFocus += (_, e) =>
        {
            if (e.NewFocus is FrameworkElement f && KeyOf(f.DataContext) is { } key) last = (Mark.Of(key, f), IndexOf(list, f));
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
                if (last is not { } was || !Orphaned(Keyboard.FocusedElement, list) && !(list is TableList table && table.IsBesideRows(Keyboard.FocusedElement))) return;
                var at = IndexAfter(list.Items.Cast<object>().Select(KeyOf).ToList(), was.Mark.Key, sameOnly ? -1 : was.Index);
                if (at >= 0) FocusRow(list, at, was.Mark);
                else whenEmpty?.Invoke();
            }, DispatcherPriority.Loaded);
        };
    }

    /// <summary>
    /// For cards whose buttons are others after each step (the search for a cause): when the focused one is gone or was
    /// turned off while the step ran, the focus goes to the first button the cards have after it.
    /// </summary>
    public static void KeepWithin(IReadOnlyList<FrameworkElement> cards)
    {
        var inside = false;
        foreach (var card in cards)
        {
            card.GotKeyboardFocus += (_, _) => inside = true;
            card.LostKeyboardFocus += (_, e) =>
            {
                if (!Orphaned(e.NewFocus, e.OldFocus as DependencyObject)) inside = cards.Any(c => e.NewFocus is DependencyObject to && IsWithin(to, c));
            };
        }
        PropertyChangedEventManager.AddHandler(Services.ChangeGate.Instance, (_, _) =>
        {
            if (!inside || !Services.ChangeGate.Instance.CanChange) return;
            cards[0].Dispatcher.BeginInvoke(() =>
            {
                if (!inside || !Orphaned(Keyboard.FocusedElement, cards[0])) return;
                if (cards.FirstOrDefault(c => c.IsVisible) is { } card) card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }, DispatcherPriority.Loaded);
        }, nameof(Services.ChangeGate.CanChange));
    }

    /// <summary>The row a control is on; also when it stands for a part of the row (a setting's battery side).</summary>
    private static int IndexOf(ItemsControl list, FrameworkElement focused) => list.Items.IndexOf(focused.DataContext) is >= 0 and var at ? at
        : ItemsControl.ContainerFromElement(list, focused) is { } row ? list.ItemContainerGenerator.IndexFromContainer(row) : -1;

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

    /// <summary>The focus can go to a part of <paramref name="page"/> without taking it from somebody: it is nowhere, or still on what they pressed for it.</summary>
    internal static bool IsFree(IInputElement? focus, DependencyObject page, UIElement pressed) => ReferenceEquals(focus, pressed) || Orphaned(focus, page);

    /// <summary>Scrolls to the row (the list creates only the rows in view) and focuses its control of the type, else its first one.</summary>
    private static void FocusRow(ItemsControl list, int index, Mark? mark)
    {
        if (Panel(list) is { } panel) panel.BringIndexIntoViewPublic(index);
        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row) return;
        // A table's row takes the focus itself.
        if (list is TableList table && (mark is not { } part || part.IsPart(row)))
        {
            table.FocusRow(index);
            return;
        }
        bool Usable(FrameworkElement e) => e.Focusable && e.IsVisible && e.IsEnabled;
        // The same part of the row first: after Undo its button is gone, and the box beside it is the place to go on.
        var target = mark is not { } was ? null
            : Find(row, e => was.IsPart(e) && Usable(e) && KeyOf(e.DataContext) == was.Key)
            ?? Find(row, e => e is Control && Usable(e) && KeyOf(e.DataContext) == was.Key && KeyOf(row.DataContext) != was.Key)
            ?? Find(row, e => was.IsPart(e) && Usable(e));
        if (target is not null) target.Focus();
        else row.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    /// <summary>Scrolls to an item of the list and gives its first control the focus (a row that was just added).</summary>
    public static void Show(ItemsControl list, object item)
    {
        if (list.Items.IndexOf(item) is >= 0 and var index) FocusRow(list, index, null);
    }

    /// <summary>The row with the focus was scrolled out of view (by the wheel): the list goes back to it.</summary>
    internal static void BringBack(ItemsControl list, DependencyObject focused)
    {
        if (ItemsControl.ContainerFromElement(list, focused) is not { } row || list.ItemContainerGenerator.IndexFromContainer(row) is not (>= 0 and var index)) return;
        Panel(list)?.BringIndexIntoViewPublic(index);
        list.UpdateLayout();
    }

    /// <summary>The same for a heading: it goes to the top of the list, with what is under it in view.</summary>
    public static void ShowAtTop(ItemsControl list, object item)
    {
        Show(list, item);
        if (list.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement row) row.BringIntoView(new Rect(0, 0, row.ActualWidth, list.ActualHeight));
    }

    /// <summary>Scrolls to an item the list has not built because it is out of view. False: there is none.</summary>
    internal static bool Build(ItemsControl list, Func<object, bool> wanted)
    {
        if (Panel(list) is not { } panel) return false;
        var index = list.Items.Cast<object>().ToList().FindIndex(i => wanted(i));
        if (index < 0 || list.ItemContainerGenerator.ContainerFromIndex(index) is not null) return false;
        panel.BringIndexIntoViewPublic(index);
        list.UpdateLayout();
        return true;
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

    /// <summary>The key of a row's data: the details pane's items, the rows of the Overview's "To do" and the changes in it, the lines of a symptom, the groups of the Tweaks page, services, startup entries and tasks, and the power settings.</summary>
    public static string? KeyOf(object? data) => data switch
    {
        InspectorItem i => i.Key,
        RecommendationLine { Tweak: { } t } => "plan:" + t.Id,
        TodoRow t => t.Key,
        SymptomResultRow s => s.Row.Key,
        SymptomStepRow s => "symptom:" + s.Id,
        SymptomChangeRow s => "symptom:" + s.Tweak.Id,
        TweakSetRow s => s.Tweak.Key,
        TweakGroupRow g => "group:" + g.Key,
        StartLine l => "start:" + l.Key,
        StartGroup g => "start:group:" + g.Key,
        ChangeRecordItem c => "change:" + c.TweakId,
        ChangeGroupRow g => "changes:" + g.Key,
        UnreadableRow u => "backup:" + u.File,
        GameRow g => g.Key,
        SetupRow s => "setup:" + s.Name,
        PowerRow p => "power:" + p.Kind,
        Banner b => "banner:" + b.Text,
        PowerSide p => PowerChoices.IdFor(p.Choice.Kind, p.Choice.Battery),
        _ => null,
    };

    internal static bool IsWithin(DependencyObject element, DependencyObject scope)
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
