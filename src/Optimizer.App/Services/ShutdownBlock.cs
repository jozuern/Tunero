using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Wpf.Ui.Controls;

namespace Optimizer.App.Services;

/// <summary>
/// Holds a sign-out or shutdown while a command line run (CommandLineVerbs) changes the PC: a small window that names the
/// reason with ShutdownBlockReasonCreate and refuses the query while it exists; Windows then lists Tunero with the reason
/// among the apps it waits for. It has to be visible: Windows does not let an app without a visible window cancel the end
/// of the session and ends it instead, even with a reason (Microsoft, "Shutdown Changes for Windows Vista"; the hidden
/// window this used before was signed out at once in the VM). It opens in the corner of the screen without taking the
/// focus, and closes when the run ends. Create and dispose it on the UI thread: the reason belongs to the thread that
/// created the window.
/// </summary>
internal sealed class ShutdownBlock : IDisposable
{
    private const int QueryEndSession = 0x0011; // WM_QUERYENDSESSION
    private const double ScreenMargin = 16;

    private readonly FluentWindow _window;
    private readonly HwndSource _source;
    private readonly bool _reasonSet;
    private bool _disposed;

    public ShutdownBlock(string reason)
    {
        _window = new FluentWindow
        {
            Title = "Tunero",
            Width = 400,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowActivated = false,
            ShowInTaskbar = true,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ExtendsContentIntoTitleBar = true,
            WindowBackdropType = WindowBackdropType.Mica,
            Content = Body(reason),
        };
        _window.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        // The run owns the window: closing it would let a sign-out end the run halfway.
        _window.Closing += (_, e) => e.Cancel = !_disposed;
        _window.Loaded += (_, _) => PlaceInCorner();
        var handle = new WindowInteropHelper(_window).EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        _source.AddHook(Refuse);
        _reasonSet = ShutdownBlockReasonCreate(handle, reason);
        if (!_reasonSet) Optimizer.Core.Logging.Log.Warn("app", $"no shutdown reason set: error {Marshal.GetLastPInvokeError()}");
        _window.Show();
    }

    /// <summary>The window, for the tests.</summary>
    internal IntPtr Handle => _source.Handle;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_reasonSet) ShutdownBlockReasonDestroy(_source.Handle);
        _source.RemoveHook(Refuse);
        _window.Close();
    }

    // Title bar without maximize and help, the reason, and a bar that shows the run is going on.
    private static Grid Body(string reason)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var titleBar = new TitleBar { Title = "Tunero", ShowMaximize = false, ShowHelp = false };
        grid.Children.Add(titleBar);
        var panel = new StackPanel { Margin = new Thickness(24, 0, 24, 24) };
        var text = new Wpf.Ui.Controls.TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap, FontTypography = FontTypography.Body };
        text.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        panel.Children.Add(text);
        panel.Children.Add(new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Margin = new Thickness(0, 16, 0, 0) });
        Grid.SetRow(panel, 1);
        grid.Children.Add(panel);
        return grid;
    }

    private void PlaceInCorner()
    {
        var area = SystemParameters.WorkArea;
        _window.Left = area.Right - _window.ActualWidth - ScreenMargin;
        _window.Top = area.Bottom - _window.ActualHeight - ScreenMargin;
    }

    // FALSE to the query: Windows waits and shows the reason. The window lives only as long as the run.
    private static IntPtr Refuse(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != QueryEndSession) return IntPtr.Zero;
        handled = true;
        return IntPtr.Zero;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShutdownBlockReasonCreate(IntPtr window, string reason);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShutdownBlockReasonDestroy(IntPtr window);
}
