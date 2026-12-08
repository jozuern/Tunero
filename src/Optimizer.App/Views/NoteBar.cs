using System.Windows.Automation;
using System.Windows.Automation.Peers;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// An info bar whose title and message reach screen readers. WPF-UI's InfoBar has no automation peer and draws both
/// texts in TextBlocks that sit straight in its template, which WPF reports as neither control nor content elements:
/// Narrator skipped why a change is blocked, the anti-cheat warning in the confirmation and every other bar message.
/// This one reports itself as a text element named after its title and message. Its look comes from the
/// <c>v:NoteBar</c> style in App.xaml, based on WPF-UI's InfoBar style.
/// </summary>
public class NoteBar : InfoBar
{
    protected override AutomationPeer OnCreateAutomationPeer() => new NoteBarPeer(this);

    /// <summary>The name a screen reader announces: an explicit AutomationProperties.Name, else title and message.</summary>
    internal static string SpokenName(string? explicitName, string? title, string? message) =>
        !string.IsNullOrWhiteSpace(explicitName) ? explicitName
            : string.Join(" ", new[] { title, message }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()));

    private sealed class NoteBarPeer(NoteBar owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(NoteBar);

        protected override string GetNameCore() => SpokenName(AutomationProperties.GetName(owner), owner.Title, owner.Message);

        protected override bool IsOffscreenCore() => !owner.IsOpen || base.IsOffscreenCore();
    }
}
