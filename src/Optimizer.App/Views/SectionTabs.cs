using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The tabs of a page that are sections of a place: their names stand over the page (<see cref="PageFrame"/>), here is only
/// the content of the open one (the template is in App.xaml). WPF's own peer reaches the content of a tab through the tab,
/// and without a row of tabs there is none: a screen reader found nothing on these pages. This one reads what shows.
/// </summary>
public class SectionTabs : TabControl
{
    static SectionTabs() => FocusableProperty.OverrideMetadata(typeof(SectionTabs), new FrameworkPropertyMetadata(false));

    protected override AutomationPeer OnCreateAutomationPeer() => new ContentPeer(this);

    private sealed class ContentPeer(SectionTabs owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(SectionTabs);
    }
}
