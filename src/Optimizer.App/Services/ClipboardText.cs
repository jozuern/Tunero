using Optimizer.Core.Logging;

namespace Optimizer.App.Services;

/// <summary>
/// Puts text on the clipboard of the window's user. Another program can hold the clipboard for a moment (a clipboard
/// manager, a remote desktop session): then nothing is copied, which the caller tells the user (<c>Log_CopyFailed</c>),
/// so nobody pastes what was on the clipboard before.
/// </summary>
public static class ClipboardText
{
    /// <summary>False when the clipboard was busy and nothing was copied.</summary>
    public static bool TryCopy(string text)
    {
        try
        {
            System.Windows.Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            // COMException (CLIPBRD_E_CANT_OPEN) derives from ExternalException.
            Log.Info("ui", $"the clipboard was busy; nothing was copied ({ex.Message})");
            return false;
        }
    }
}
