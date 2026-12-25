using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace Optimizer.App.Services;

/// <summary>
/// Says a short text to screen readers (a UI Automation notification on the window in front: the main one, or a dialog over it): what changed without the focus
/// moving, such as the end of a scan, a job that started, the count of a filtered list or of search results. A text on
/// screen marked as a live region is announced only when its peer raises an event, so the app says these itself.
/// </summary>
public static class Announcer
{
    /// <summary>Announce <paramref name="text"/>; a newer announcement replaces one not yet spoken.</summary>
    public static void Say(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Application.Current is not { } app) return;
        if (!app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Say(text));
            return;
        }
        // No peer exists until a client such as Narrator asks for one: without a listener this costs nothing.
        if (!AutomationPeer.ListenerExists(AutomationEvents.Notification)) return;
        if ((app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? app.MainWindow) is not { IsLoaded: true } window || UIElementAutomationPeer.CreatePeerForElement(window) is not { } peer) return;
        peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, text, "Tunero.Announce");
    }
}
