using System.Windows.Automation;
using System.Windows.Automation.Peers;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The Storage page's path bar, which screen readers can read. WPF-UI's BreadcrumbBar has no automation peer, so it was a
/// Tab stop without a name or a type. This one is no Tab stop (Left in the folder list goes up, as the bar does with a
/// click) and reports itself as a text named after the shown folder: "Shown folder: C:\ > Users > Petra".
/// </summary>
public class FolderCrumbBar : BreadcrumbBar
{
    public FolderCrumbBar()
    {
        // WPF-UI's look: a derived type does not get the style keyed by the base type.
        SetResourceReference(StyleProperty, typeof(BreadcrumbBar));
        Focusable = false;
        IsTabStop = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(FolderCrumbBar owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(FolderCrumbBar);

        protected override string GetNameCore()
        {
            var label = AutomationProperties.GetName(owner);
            var path = string.Join(" > ", owner.Items.OfType<FolderCrumb>().Select(c => c.Name));
            return path.Length == 0 ? label : $"{label}: {path}";
        }

        // The crumbs are drawing: the name says the whole path.
        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}
