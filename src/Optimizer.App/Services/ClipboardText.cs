using Optimizer.Core.Logging;

namespace Optimizer.App.Services;

/// <summary>
/// Puts text on the clipboard of the window's user. Another program can hold the clipboard for a moment (a clipboard
/// manager, a remote desktop session): then nothing is copied, which the caller tells the user (<c>Log_CopyFailed</c>),
/// so nobody pastes what was on the clipboard before.
/// </summary>
public static class ClipboardText
{
    /// <summary>The break opportunity a shown path has after each backslash: nothing to see, and nobody's to copy.</summary>
    public const string Break = "\u200B";

    public static string WithoutBreaks(string text) => text.Replace(Break, "", StringComparison.Ordinal);

    /// <summary>False when the clipboard was busy and nothing was copied.</summary>
    public static bool TryCopy(string text) => Try(() => System.Windows.Clipboard.SetText(text));

    /// <summary>The same for a picture.</summary>
    public static bool TryCopy(System.Windows.Media.Imaging.BitmapSource picture) => Try(() => System.Windows.Clipboard.SetImage(picture));

    private static bool Try(Action copy)
    {
        try
        {
            copy();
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
