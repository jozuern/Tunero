using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Optimizer.App.Views;

/// <summary>
/// The work area (the screen without the taskbar) of the monitor a window is on. <see cref="SystemParameters.WorkArea"/>
/// is the primary monitor's: on a second monitor below or beside it, a window fitted to that moved onto the primary one
/// or was cut to its height.
/// </summary>
internal static class ScreenWorkArea
{
    /// <summary>The --work-area of a developer run: its dialogs fit into this height instead of this screen's.</summary>
    internal static double? HeightForShots { get; set; }

    /// <summary>
    /// In device-independent pixels, as the window's Top and Height are; the primary monitor's while the window has no
    /// handle yet or Windows does not answer.
    /// </summary>
    public static Rect Of(Window window)
    {
        if (HeightForShots is { } height) return new Rect(0, 0, SystemParameters.WorkArea.Width, height);
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || PresentationSource.FromVisual(window)?.CompositionTarget is not { } target) return SystemParameters.WorkArea;
        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return SystemParameters.WorkArea;
        var toDips = target.TransformFromDevice;
        var area = new Rect(toDips.Transform(new Point(info.Work.Left, info.Work.Top)), toDips.Transform(new Point(info.Work.Right, info.Work.Bottom)));
        return area.Width > 0 && area.Height > 0 ? area : SystemParameters.WorkArea;
    }

    /// <summary>
    /// Fits the size, minimum and place of a window that is about to show into the work area: a 1080p laptop at 150 % has
    /// about 1280 x 672 DIP, less than the default size and the minimum height, so the footer and the result bar would sit
    /// behind the taskbar. Where even the smaller window would not fit, it opens maximized.
    /// WPF has centered the window with the size of its XAML by then. One that gets smaller here is centered again: otherwise
    /// its title bar stays above the screen (by 72 DIP at 1920 x 1080 and 125 %), out of reach of the mouse, and a maximized
    /// window goes there when it is restored. A window with a place of its own (developer runs, below the screen) keeps it.
    /// </summary>
    public static void Fit(Window window, Rect area)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        window.MinWidth = Math.Min(window.MinWidth, area.Width);
        window.MinHeight = Math.Min(window.MinHeight, area.Height);
        var smaller = window.Width > area.Width || window.Height > area.Height;
        window.Width = Math.Min(window.Width, area.Width);
        window.Height = Math.Min(window.Height, area.Height);
        if (window.WindowStartupLocation == WindowStartupLocation.Manual) return;
        if (smaller)
        {
            window.Left = area.Left + (area.Width - window.Width) / 2;
            window.Top = area.Top + (area.Height - window.Height) / 2;
        }
        if (area.Width < 1040 || area.Height < 720) window.WindowState = WindowState.Maximized;
    }

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor;
        public Bounds Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
