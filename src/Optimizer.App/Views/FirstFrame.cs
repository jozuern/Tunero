using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Optimizer.App.Services;

namespace Optimizer.App.Views;

/// <summary>
/// Every new window is painted again after its first frame. WPF sometimes loses that frame: in the test VM the first
/// confirmation of a start stayed an empty dark box in 1 of 5 starts, until something else in it was drawn. An app that
/// draws all the time never shows this, but here nothing is drawn while nothing changes. Where the frame got lost, the
/// graphics were still busy for up to half a second, and a paint right after it got lost too in 1 of 30 starts: two more
/// follow when that is over.
/// </summary>
internal static class FirstFrame
{
    /// <summary>The waits before each paint: right after the first frame, a quarter of a second and one second after it.</summary>
    private static readonly int[] WaitsMs = [0, 250, 750];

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
        PaintAsync(window).Forget("paint after the first frame");
    }

    private static async Task PaintAsync(Window window)
    {
        foreach (var wait in WaitsMs)
        {
            if (wait > 0) await Task.Delay(wait);
            // Zero once the window is closed.
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            // Windows then asks the window to paint, and WPF presents what it has already drawn: nothing is laid out again.
            InvalidateRect(handle, IntPtr.Zero, false);
        }
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InvalidateRect(IntPtr window, IntPtr area, [MarshalAs(UnmanagedType.Bool)] bool erase);
}
