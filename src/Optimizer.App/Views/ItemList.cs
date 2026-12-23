using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The app's list of items: an ItemsControl whose rows screen readers can enter. WPF's own peer reports every row as a
/// data item named by ToString() and without children, because the row's container (a ContentPresenter) has no peer:
/// the switches and buttons in a row were missing from UI Automation (Narrator's scan mode, Voice Access; found in the
/// VM). This peer lists what the rows show, from the visual tree. Not a Tab stop itself: the controls in the rows are.
/// </summary>
public class ItemList : ItemsControl
{
    static ItemList() => FocusableProperty.OverrideMetadata(typeof(ItemList), new FrameworkPropertyMetadata(false));

    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this);

    /// <summary>
    /// Room after the last item of a virtualized list, scrolled with it. A margin around the ItemsPresenter would not do:
    /// the panel does the scrolling, so it only made the list's window smaller and left a strip below it.
    /// </summary>
    public static readonly DependencyProperty EndSpaceProperty = DependencyProperty.RegisterAttached("EndSpace", typeof(double), typeof(ItemList), new PropertyMetadata(0.0));

    public static double GetEndSpace(DependencyObject d) => (double)d.GetValue(EndSpaceProperty);
    public static void SetEndSpace(DependencyObject d, double value) => d.SetValue(EndSpaceProperty, value);

    /// <summary>The container of the last item while it is built; a recycled container gives the room back.</summary>
    private FrameworkElement? _last;

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (Items.Count > 0 && ReferenceEquals(item, Items[^1])) MarkLast(element as FrameworkElement);
        else if (ReferenceEquals(element, _last)) MarkLast(null);
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        if (ReferenceEquals(element, _last)) MarkLast(null);
        base.ClearContainerForItemOverride(element, item);
    }

    protected override void OnItemsChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);
        if (GetEndSpace(this) > 0) MarkLast(Items.Count == 0 ? null : ItemContainerGenerator.ContainerFromIndex(Items.Count - 1) as FrameworkElement);
    }

    private void MarkLast(FrameworkElement? container)
    {
        if (GetEndSpace(this) is not (> 0 and var space) || ReferenceEquals(container, _last)) return;
        _last?.ClearValue(MarginProperty);
        _last = container;
        if (container is not null) container.Margin = new Thickness(0, 0, 0, space);
    }

    /// <summary>
    /// A grouped list (Remove apps): WPF's group peer asks the list for an items peer to build its rows and finds none,
    /// so every group came out empty (found in the VM). Each group gets a peer that reads its header and rows from the
    /// visual tree, as the list does; one per group, so a screen reader sees the same element each time.
    /// </summary>
    private sealed class ListPeer(ItemList owner) : FrameworkElementAutomationPeer(owner)
    {
        private readonly ConditionalWeakTable<GroupItem, GroupPeer> _groups = [];

        protected override List<AutomationPeer>? GetChildrenCore() =>
            base.GetChildrenCore()?.Select(p => p is GroupItemAutomationPeer { Owner: GroupItem g } ? _groups.GetValue(g, x => new GroupPeer(x)) : p).ToList();
    }

    private sealed class GroupPeer(GroupItem owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override string GetClassNameCore() => nameof(GroupItem);
        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } n ? n : (Owner as GroupItem)?.Content is System.Windows.Data.CollectionViewGroup g ? g.Name?.ToString() ?? "" : "";
    }
}
