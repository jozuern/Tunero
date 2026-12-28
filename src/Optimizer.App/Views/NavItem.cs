using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Data;
using Optimizer.App.Services;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// A place in the navigation. WPF-UI's item reports itself to UI Automation without a pattern to act on (its peer is
/// a plain FrameworkElementAutomationPeer): Narrator could not tell which page is open, and Voice Access or another
/// assistive tool could not open a page by name. This one is a list item with Invoke and SelectionItem, as WinUI's own
/// NavigationViewItem is; both open the page the way a click does. A count in its badge (problems on the Overview, the
/// update on Settings) is its item status: the badge's number is drawn by its template, which UI Automation leaves out.
/// </summary>
public class NavItem : NavigationViewItem
{
    static NavItem() => DefaultStyleKeyProperty.OverrideMetadata(typeof(NavItem), new FrameworkPropertyMetadata(typeof(NavigationViewItem)));

    protected override AutomationPeer OnCreateAutomationPeer() => new NavItemPeer(this);

    internal PlaceInfo Place { get; private init; } = null!;

    /// <summary>The item of a place: its icon, its name in the current language and, for those that have one, its badge.</summary>
    internal static NavItem For(PlaceInfo place)
    {
        var item = new NavItem { Place = place, Icon = new SymbolIcon { Symbol = place.Icon } };
        item.SetBinding(ContentProperty, TrExtension.BindingTo(place.NameKey));
        // WPF-UI's item takes its corners from here and has none by default: the open page's fill was a sharp box.
        item.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(4));
        if (place.Badge is { } count)
        {
            var badge = new InfoBadge { Severity = count.Severity };
            badge.SetBinding(InfoBadge.ValueProperty, new Binding(count.Property));
            badge.SetBinding(VisibilityProperty, new Binding(count.Property) { Converter = new NullToVisibilityConverter() });
            item.InfoBadge = badge;
        }
        return item;
    }

    /// <summary>Opens the place as a click does (the window listens to Click).</summary>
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
