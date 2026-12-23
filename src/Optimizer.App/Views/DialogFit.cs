using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// A dialog that sizes itself to its content (ConfirmWindow, MessageWindow) on a short screen: a 1080p laptop at 150 % has
/// 672 px above the taskbar. The part between title and footer is a scroll viewer in the row that takes what is left, so
/// limiting the window's height is all it needs: the buttons stay in view and the rest scrolls.
/// </summary>
internal static class DialogFit
{
    /// <summary>Kept free above and below a dialog at its tallest, together.</summary>
    private const double Gap = 48;

    /// <summary>
    /// Limits the dialog to the screen it opened on (next to the main window, not always the primary one) and moves it up
    /// when it reaches below that screen. Again after its content has grown. A dialog with a place of its own (developer
    /// runs, below the screen) keeps it.
    /// </summary>
    public static void ToWorkArea(Window window)
    {
        var area = ScreenWorkArea.Of(window);
        var limit = area.Height - Gap;
        if (limit <= 0) return;
        window.MaxHeight = Math.Min(window.MaxHeight, limit);
        window.UpdateLayout();
        if (window.WindowStartupLocation == WindowStartupLocation.Manual) return;
        if (window.Top + window.ActualHeight > area.Bottom) window.Top = Math.Max(area.Top, area.Bottom - window.ActualHeight);
    }

    /// <summary>
    /// Makes the scrolling part a Tab stop only while there is more than fits: it holds text, so without the stop a
    /// keyboard could not reach the lines below the fold before answering. Focused, it takes the arrow, Page and Home/End
    /// keys.
    /// </summary>
    public static void StopWhileScrolling(ScrollViewer content) => content.ScrollChanged += (_, e) =>
    {
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) content.Focusable = content.ScrollableHeight > 0;
    };
}
