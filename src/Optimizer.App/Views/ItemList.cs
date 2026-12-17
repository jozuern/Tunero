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
