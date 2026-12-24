using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Optimizer.Core.Logging;

namespace Optimizer.App.Services;

/// <summary>A key that reaches Tunero while a game is in front; tests press their own.</summary>
internal interface IStartKey
{
    /// <summary>
    /// Takes the first free one of Ctrl+Alt+F9, F10 and F11 for this app and returns its number (9 to 11); null when other
    /// programs have all three. <paramref name="pressed"/> runs on the UI thread.
    /// </summary>
    int? Take(Action pressed);

    /// <summary>Gives the key back; nothing happens without one.</summary>
    void Release();
}

/// <summary>
/// The start key as a Windows hot key of the main window. As long as it is taken no other program gets the combination, the
/// game included: the benchmark takes it only while it waits for it. Used on the UI thread, which owns the window.
/// </summary>
internal sealed class StartKey : IStartKey
{
    private const int HotKeyMessage = 0x0312; // WM_HOTKEY, wParam: the id below
    private const int Id = 0x7E51;
    private const uint Alt = 0x1, Control = 0x2, NoRepeat = 0x4000;
    private const uint F1 = 0x70;

    private HwndSource? _source;
    private Action? _pressed;

    public int? Take(Action pressed)
    {
        Release();
        if (Application.Current?.MainWindow is not { } window || HwndSource.FromHwnd(new WindowInteropHelper(window).Handle) is not { } source) return null;
        // F12 stays out: Windows keeps it for debuggers.
        foreach (var number in new[] { 9, 10, 11 })
        {
            if (!RegisterHotKey(source.Handle, Id, Control | Alt | NoRepeat, F1 + (uint)number - 1))
            {
                Log.Info("benchmark", $"start key F{number} not available: error {Marshal.GetLastPInvokeError()}");
                continue;
            }
            _source = source;
            _pressed = pressed;
            source.AddHook(OnMessage);
            return number;
        }
        return null;
    }

    public void Release()
    {
        if (_source is not { } source) return;
        source.RemoveHook(OnMessage);
        // A window that is gone took its hot keys along.
        if (!source.IsDisposed) UnregisterHotKey(source.Handle, Id);
        _source = null;
        _pressed = null;
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != HotKeyMessage || wParam != Id) return IntPtr.Zero;
        handled = true;
        _pressed?.Invoke();
        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
