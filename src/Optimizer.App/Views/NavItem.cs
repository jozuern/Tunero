using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Data;
using Optimizer.App.Services;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// A page in the navigation rail. WPF-UI's item reports itself to UI Automation without a pattern to act on (its peer is
/// a plain FrameworkElementAutomationPeer): Narrator could not tell which page is open, and Voice Access or another
/// assistive tool could not open a page by name. This one is a list item with Invoke and SelectionItem, as WinUI's own
/// NavigationViewItem is; both open the page the way a click does. A count in its badge (problems on the Overview, the
/// update on Settings) is its item status: the badge's number is drawn by its template, which UI Automation leaves out.
/// </summary>
public class NavItem : NavigationViewItem
{
    static NavItem() => DefaultStyleKeyProperty.OverrideMetadata(typeof(NavItem), new FrameworkPropertyMetadata(typeof(NavigationViewItem)));

    protected override AutomationPeer OnCreateAutomationPeer() => new NavItemPeer(this);

    /// <summary>The item of a page: its icon, its name in the current language and, for the pages that have one, its badge.</summary>
    internal static NavItem For(PageInfo page)
    {
        var item = new NavItem { TargetPageType = page.View, Icon = new SymbolIcon { Symbol = page.Icon } };
        item.SetBinding(ContentProperty, TrExtension.BindingTo(page.NameKey));
        if (page.Badge is { } count)
        {
            var badge = new InfoBadge { Severity = count.Severity };
            badge.SetBinding(InfoBadge.ValueProperty, new Binding(count.Property));
            badge.SetBinding(VisibilityProperty, new Binding(count.Property) { Converter = new NullToVisibilityConverter() });
            item.InfoBadge = badge;
        }
        return item;
    }

    /// <summary>Opens the page as a click does (ButtonBase.OnClick tells the NavigationView).</summary>
    private void Open() => OnClick();

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // The open page changed: screen readers hear it from the selection state.
        if (e.Property == IsActiveProperty && UIElementAutomationPeer.FromElement(this) is NavItemPeer peer)
            peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, (bool)e.OldValue, (bool)e.NewValue);
        if (e.Property == InfoBadgeProperty)
        {
            if (e.OldValue is InfoBadge old) Watch(old, false);
            if (e.NewValue is InfoBadge badge) Watch(badge, true);
            BadgeChanged(this, EventArgs.Empty);
        }
    }

    private static readonly System.ComponentModel.DependencyPropertyDescriptor BadgeValue =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(InfoBadge.ValueProperty, typeof(InfoBadge));

    private static readonly System.ComponentModel.DependencyPropertyDescriptor BadgeVisibility =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(InfoBadge));

    private void Watch(InfoBadge badge, bool on)
    {
        if (on)
        {
            BadgeValue.AddValueChanged(badge, BadgeChanged);
            BadgeVisibility.AddValueChanged(badge, BadgeChanged);
        }
        else
        {
            BadgeValue.RemoveValueChanged(badge, BadgeChanged);
            BadgeVisibility.RemoveValueChanged(badge, BadgeChanged);
        }
    }

    /// <summary>The badge's count while it shows; null without one.</summary>
    internal string? BadgeStatus => InfoBadge is InfoBadge { Visibility: Visibility.Visible } badge && badge.Value?.ToString() is { Length: > 0 } value ? value : null;

    private string? _status;

    /// <summary>A new count is announced to screen readers that follow the item's status.</summary>
    private void BadgeChanged(object? sender, EventArgs e)
    {
        var status = BadgeStatus;
        if (status == _status) return;
        var old = _status;
        _status = status;
        if (UIElementAutomationPeer.FromElement(this) is NavItemPeer peer)
            peer.RaisePropertyChangedEvent(AutomationElementIdentifiers.ItemStatusProperty, old ?? "", status ?? "");
    }

    private sealed class NavItemPeer(NavItem owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider, ISelectionItemProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

        protected override string GetClassNameCore() => nameof(NavItem);

        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Content as string ?? "";

        protected override string GetItemStatusCore() => owner.BadgeStatus ?? base.GetItemStatusCore();

        public override object? GetPattern(PatternInterface pattern) =>
            pattern is PatternInterface.Invoke or PatternInterface.SelectionItem ? this : base.GetPattern(pattern);

        public void Invoke()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            owner.Open();
        }

        public bool IsSelected => owner.IsActive;

        public IRawElementProviderSimple? SelectionContainer => null;

        public void Select() => Invoke();

        // One page is always open: another page is chosen with Select, nothing is added or removed.
        public void AddToSelection() => throw new InvalidOperationException();

        public void RemoveFromSelection() => throw new InvalidOperationException();
    }
}

/// <summary>
/// A group heading in the navigation rail ("Optimize"). WPF-UI's heading has no automation peer and its text is part of
/// its template, so without the ItemsControl's item wrapper (see the switch in Optimizer.App.csproj) screen readers
/// would not hear the groups at all. This one is a text element with the heading's text, marked as a heading by its
/// style, so Narrator can also jump from group to group.
/// </summary>
public class NavHeader : NavigationViewItemHeader
{
    static NavHeader() => DefaultStyleKeyProperty.OverrideMetadata(typeof(NavHeader), new FrameworkPropertyMetadata(typeof(NavigationViewItemHeader)));

    protected override AutomationPeer OnCreateAutomationPeer() => new NavHeaderPeer(this);

    private sealed class NavHeaderPeer(NavHeader owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(NavHeader);

        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Text ?? "";
    }
}
