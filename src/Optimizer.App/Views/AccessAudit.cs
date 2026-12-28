using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// What a keyboard or screen reader user meets in a part of the window, read from the live elements: the smoke run goes
/// through every page, tab, details pane and dialog with it (<c>--smoke</c>), and <c>--tab-order</c> writes the same for one
/// page. It finds what no picture shows: a stop without a name, a stop that does nothing, a name that is a type's, two stops
/// nobody can tell apart, headings that skip a level.
/// </summary>
internal static class AccessAudit
{
    /// <summary>One element as UI Automation describes it.</summary>
    /// <param name="Level">The heading level, 0 for no heading.</param>
    /// <param name="Row">The row it is in; null outside of lists.</param>
    internal sealed record Heard(string Type, string Name, string Help, int Level, bool IsStop, bool Acts, bool IsOff, DependencyObject? Element, ListRow? Row = null)
    {
        public override string ToString() =>
            $"{Type} \"{Name}\"{(Element is null ? "" : $" ({Element.GetType().Name}{(Element is FrameworkElement { Name.Length: > 0 } f ? $" #{f.Name}" : "")})")}";
    }

    /// <summary>A row of a list and its first text, the name of what it shows.</summary>
    internal sealed record ListRow(object List, object Container, string Title);

    /// <summary>What is wrong in <paramref name="view"/>; empty when nothing is.</summary>
    /// <param name="firstLevel">The level its first heading has: 1 on a page, 2 in the details pane, which belongs to one.</param>
    /// <param name="off">Also the controls that are off and do not say why. Only for a look at one page: what is off depends on the PC and the rights.</param>
    public static IReadOnlyList<string> Problems(FrameworkElement view, int firstLevel = 1, bool off = false) => ProblemsOf(Read(view), firstLevel, off);

    /// <summary>The rules on what was read, apart from reading it.</summary>
    internal static IReadOnlyList<string> ProblemsOf(IReadOnlyList<Heard> heard, int firstLevel, bool off = false)
    {
        var problems = new List<string>();
        foreach (var h in heard)
        {
            if (h.IsStop && string.IsNullOrWhiteSpace(h.Name)) problems.Add($"a Tab stop without a name: {h}{Inside(h.Element)}");
            // A picture with words is a stop to read them (the picture of a report)
            else if (h is { IsStop: true, Acts: false, Type: not nameof(AutomationControlType.Image) }) problems.Add($"a Tab stop that does nothing: {h}{Inside(h.Element)}");
            if (off && h is { IsOff: true, Acts: true, Help: "" }) problems.Add($"off without a reason: {h}{Inside(h.Element)}");
            if (IsTypeName(h.Name) || IsTypeName(h.Help)) problems.Add($"a type's name is read out: {h}{Inside(h.Element)}");
        }
        // The same row in two lists (a filter over the lists repeats what they show) is the same thing twice; two of one list, or two controls, are not.
        foreach (var same in heard.Where(h => h is { IsStop: true, Name.Length: > 0 }).GroupBy(h => (h.Type, h.Name, h.Help, h.Row?.List)).Where(g => g.Count() > 1 && !AreNamesakes([.. g])))
            problems.Add($"{same.Count()} Tab stops that sound the same: {same.First()}{Inside(same.First().Element)}");
        var last = firstLevel - 1;
        foreach (var h in heard.Where(h => h.Level > 0))
        {
            if (h.Level > last + 1 || last < firstLevel && h.Level != firstLevel) problems.Add($"heading \"{h.Name}\" has level {h.Level} after level {last}");
            last = h.Level;
        }
        return problems;
    }

    /// <summary>Rows of two things that have the same name themselves (two scheduled tasks in different folders): the data is so, no label is missing.</summary>
    private static bool AreNamesakes(IReadOnlyList<Heard> same) =>
        same.All(h => h.Row is { Title.Length: > 0 }) && same.Select(h => h.Row!.Container).Distinct().Count() == same.Count && same.Select(h => h.Row!.Title).Distinct().Count() == 1;

    /// <summary>"Optimizer.App.ViewModels.PowerRow": a list item or a content without a text of its own is named after its type.</summary>
    internal static bool IsTypeName(string text) =>
        new[] { "Optimizer.", "Wpf.Ui.", "System.Windows.", "System.Collections." }.Any(start => text.StartsWith(start, StringComparison.Ordinal));

    /// <summary>Everything visible in <paramref name="view"/> that UI Automation knows or Tab stops at, in reading order.</summary>
    internal static IReadOnlyList<Heard> Read(FrameworkElement view)
    {
        var heard = new List<Heard>();
        var known = new HashSet<DependencyObject>();
        if (UIElementAutomationPeer.CreatePeerForElement(view) is { } root) Walk(root, heard, known);
        else foreach (var top in PeersUnder(view)) Add(top, heard, known);
        // A control without an automation peer is a stop all the same, with nothing to say.
        foreach (var stop in Stops(view).Where(s => !known.Contains(s))) heard.Add(new Heard("nothing", AutomationProperties.GetName(stop), "", 0, true, false, false, stop, RowOf(stop)));
        return heard;
    }

    private static void Walk(AutomationPeer peer, List<Heard> heard, HashSet<DependencyObject> known)
    {
        // WPF keeps the children it once told and asks again only while another program (a screen reader) reads the window:
        // without one, on a build server, the page before would be read again and again.
        peer.ResetChildrenCache();
        // A list can report a change of itself while it is read; the next page reads it again.
        foreach (var child in peer.GetChildren() ?? []) Add(child, heard, known);
    }

    private static void Add(AutomationPeer peer, List<Heard> heard, HashSet<DependencyObject> known)
    {
        var element = OwnerOf(peer);
        if (element is UIElement { IsVisible: false } or ScrollBar) return;
        if (element is not null) known.Add(element);
        heard.Add(new Heard(peer.GetAutomationControlType().ToString(), peer.GetName() ?? "", peer.GetHelpText() ?? "", LevelOf(peer), element is not null && IsStop(element),
            Acts(peer), !peer.IsEnabled(), element, element is not null && IsStop(element) ? RowOf(element) : null));
        Walk(peer, heard, known);
    }

    private static DependencyObject? OwnerOf(AutomationPeer peer) => peer switch
    {
        UIElementAutomationPeer { Owner: var ui } => ui,
        ContentElementAutomationPeer { Owner: var content } => content,
        // A tab or a row of a list box: the peer belongs to the item, the focus to its container.
        ItemAutomationPeer { ItemsControlAutomationPeer.Owner: ItemsControl list, Item: var item } => list.ItemContainerGenerator.ContainerFromItem(item),
        _ => null,
    };

    /// <summary>A panel has no peer of its own: the peers of what is in it.</summary>
    private static IEnumerable<AutomationPeer> PeersUnder(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement ui && UIElementAutomationPeer.CreatePeerForElement(ui) is { } peer) yield return peer;
            else foreach (var deeper in PeersUnder(child)) yield return deeper;
        }
    }

    private static int LevelOf(AutomationPeer peer) => peer.GetHeadingLevel() is var level and not AutomationHeadingLevel.None ? (int)level : 0;

    private static bool IsStop(DependencyObject element) => element switch
    {
        UIElement ui => ui is { Focusable: true, IsEnabled: true, IsVisible: true } && KeyboardNavigation.GetIsTabStop(ui),
        Hyperlink link => link.Focusable && link.IsEnabled && KeyboardNavigation.GetIsTabStop(link),
        _ => false,
    };

    /// <summary>The visible stops of the visual tree; not the parts of a scroll bar, which the keyboard has keys for.</summary>
    private static IEnumerable<DependencyObject> Stops(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { IsVisible: false } or ScrollBar) continue;
            // What a table's rows scroll in hands the focus on to the current row (TableList)
            if (IsStop(child) && child is not ScrollContentPresenter) yield return child;
            foreach (var deeper in Stops(child)) yield return deeper;
        }
    }

    /// <summary>Something can be done with it: pressed, switched, chosen, opened, typed into, moved, or read by lines.</summary>
    private static bool Acts(AutomationPeer peer) =>
        new[]
        {
            PatternInterface.Invoke, PatternInterface.Toggle, PatternInterface.SelectionItem, PatternInterface.Selection, PatternInterface.ExpandCollapse,
            PatternInterface.Value, PatternInterface.RangeValue, PatternInterface.Text, PatternInterface.Scroll, PatternInterface.Transform,
        }.Any(p => peer.GetPattern(p) is not null);

    private static ListRow? RowOf(DependencyObject element)
    {
        for (var e = element is Visual ? element : LogicalTreeHelper.GetParent(element); e is not null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (ItemsControl.ItemsControlFromItemContainer(e) is { } list)
                return new ListRow(list, e, Headings.Under(e).OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => t.Any(char.IsLetterOrDigit)) ?? "");
        return null;
    }

    /// <summary>The nearest things around an element that say where it is: named parts and the row's data.</summary>
    private static string Inside(DependencyObject? element)
    {
        var parts = new List<string>();
        for (var e = element; e is not null && parts.Count < 3; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (!ReferenceEquals(e, element) && e is FrameworkElement f && (f.Name.Length > 0 && !f.Name.StartsWith("PART_", StringComparison.Ordinal) || f is UserControl))
                parts.Add(f.Name.Length > 0 ? f.Name : f.GetType().Name);
        if (element is FrameworkElement { DataContext: { } data } && data.GetType().Name is var row and not nameof(ViewModels.MainViewModel)) parts.Insert(0, row);
        return parts.Count == 0 ? "" : $" in {string.Join(" < ", parts)}";
    }
}
