using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Optimizer.App.Views;

/// <summary>
/// Every new window is painted once more after its first frame. WPF sometimes loses that frame: in the test VM the first
/// confirmation of a start stayed an empty dark box in 1 of 5 starts, until something else in it was drawn. An app that
/// draws all the time never shows this, but here nothing is drawn while nothing changes.
/// </summary>
internal static class FirstFrame
{
    private static bool _registered;

    /// <summary>Once at start, for every window of the app.</summary>
    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded));
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window && ReferenceEquals(sender, e.OriginalSource)) window.ContentRendered += PaintAgain;
    }

    private static void PaintAgain(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        window.ContentRendered -= PaintAgain;
        // Windows then asks the window to paint, and WPF presents what it has already drawn: nothing is laid out again.
        InvalidateRect(new WindowInteropHelper(window).Handle, IntPtr.Zero, false);
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InvalidateRect(IntPtr window, IntPtr area, [MarshalAs(UnmanagedType.Bool)] bool erase);
}
