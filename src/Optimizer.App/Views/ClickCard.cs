using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// A card that does something when clicked (opens the details, opens a group). WPF-UI's card reports itself to UI
/// Automation as a plain pane without the Invoke pattern: Narrator said "pane", and Voice Access or another assistive
/// tool could not click it by name. This one is a button with Invoke, which runs the card's command. A card that opens a
/// group (<see cref="IsExpanded"/> set) also says whether the group is open.
/// </summary>
public class ClickCard : CardControl
{
    static ClickCard() => DefaultStyleKeyProperty.OverrideMetadata(typeof(ClickCard), new FrameworkPropertyMetadata(typeof(CardControl)));

    public static readonly DependencyProperty IsExpandedProperty =
        DependencyProperty.Register(nameof(IsExpanded), typeof(bool?), typeof(ClickCard), new PropertyMetadata(null, OnIsExpandedChanged));

    /// <summary>Whether the group this card heads is open; null for a card that heads none.</summary>
    public bool? IsExpanded
    {
        get => (bool?)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    private static void OnIsExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // A card reused for another group changes too, but only a screen reader that is on it reads the event.
        if (e is { OldValue: bool before, NewValue: bool now } && UIElementAutomationPeer.FromElement((ClickCard)d) is { } peer)
            peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, StateOf(before), StateOf(now));
    }

    private static ExpandCollapseState StateOf(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    protected override AutomationPeer OnCreateAutomationPeer() => new ClickCardPeer(this);

    private sealed class ClickCardPeer(ClickCard owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider, IExpandCollapseProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => nameof(ClickCard);

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Invoke || pattern == PatternInterface.ExpandCollapse && owner.IsExpanded is not null ? this : base.GetPattern(pattern);

        public ExpandCollapseState ExpandCollapseState => owner.IsExpanded is { } open ? StateOf(open) : ExpandCollapseState.LeafNode;

        public void Expand()
        {
            if (owner.IsExpanded == false) Invoke();
        }

        public void Collapse()
        {
            if (owner.IsExpanded == true) Invoke();
        }

        public void Invoke()
        {
            if (!IsEnabled()) throw new System.Windows.Automation.ElementNotEnabledException();
            if (owner.Command is { } command && command.CanExecute(owner.CommandParameter)) command.Execute(owner.CommandParameter);
        }
    }
}
