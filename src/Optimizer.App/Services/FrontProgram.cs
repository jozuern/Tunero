using System.IO;
using System.Runtime.InteropServices;
using Optimizer.Core.Activity;

namespace Optimizer.App.Services;

/// <summary>Which program the window in front belongs to: a game in the background is throttled, and its frames say nothing.</summary>
internal static class FrontProgram
{
    /// <summary>
    /// The exe name; null when Windows does not say (no window, a protected process) or when the window is only the frame
    /// around a Store app, which belongs to Windows and not to the app in it.
    /// </summary>
    public static string? Name()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return null;
        if (GetWindowThreadProcessId(window, out var process) == 0 || process == 0) return null;
        return Path.GetFileName(ProcessSnapshotReader.ImagePath((int)process)) is { Length: > 0 } exe && !exe.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ? exe : null;
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
