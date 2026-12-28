using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Optimizer.App.Services;

/// <summary>
/// What a run without the window prints. Tunero is a window program, so Windows gives it no console: it joins the one it was
/// started from, and only for the moment it writes. Whoever belongs to a console ends with Ctrl+C there and when the terminal
/// is closed, and a run that changes the PC must not be cut off halfway. Output a script takes ("| ConvertFrom-Json",
/// "> list.txt") goes to its pipe or file. Without either, as after a double click or from a task, nothing is printed.
/// </summary>
internal static class CliConsole
{
    private const int Output = -11;
    private const uint Parent = uint.MaxValue;
    private static readonly TimeSpan LastOutput = TimeSpan.FromSeconds(2);

    /// <summary>A pipe or a file takes the output. Read at the start: later the number of a missing handle can belong to another one.</summary>
    private static bool _taken;

    /// <summary>First thing of a command line run.</summary>
    public static void Open()
    {
        var handle = GetStdHandle(Output);
        _taken = Takes(handle);
        // A program this run starts would hold the script's pipe open, and the script would wait for that program too.
        if (_taken) SetHandleInformation(handle, 1 /* HANDLE_FLAG_INHERIT */, 0);
    }

    /// <summary>A file, a pipe or the null device ("> NUL"), and not the screen: that is a device as well.</summary>
    internal static bool Takes(IntPtr handle) => GetFileType(handle) switch
    {
        1 or 3 => true, // FILE_TYPE_DISK, FILE_TYPE_PIPE
        2 => NtQueryVolumeInformationFile(handle, out _, out var device, Marshal.SizeOf<DeviceInformation>(), 4 /* FileFsDeviceInformation */) == 0 && device.Type == 0x15 /* FILE_DEVICE_NULL */,
        _ => false,
    };

    public static void Write(string text)
    {
        var taken = GetStdHandle(Output);
        var joined = AttachConsole(Parent);
        // After Lend this process is in the console already, and stays in it.
        var inConsole = joined || Marshal.GetLastPInvokeError() == 5; // ERROR_ACCESS_DENIED
        try
        {
            if (_taken)
            {
                // Joining a console can replace the handle. The console is still of use: its code page is the one the script reads with.
                SetStdHandle(Output, taken);
                using var stream = Console.OpenStandardOutput();
                stream.Write(Console.OutputEncoding.GetBytes(text + "\r\n"));
                return;
            }
            if (!inConsole) return;
            var screen = CreateFileW("CONOUT$", 0xC0000000 /* GENERIC_READ | GENERIC_WRITE */, 3, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0, IntPtr.Zero);
            if (screen == new IntPtr(-1)) return;
            // The shell has not waited for a window program: its next prompt is on this line already.
            foreach (var part in ("\r\n" + text + "\r\n").Chunk(8000)) WriteConsoleW(screen, part, part.Length, out _, IntPtr.Zero);
            CloseHandle(screen);
        }
        catch (IOException)
        {
            // The script closed its end of the pipe ("| Select-Object -First 5"): the run itself is done.
        }
        finally
        {
            if (joined) FreeConsole();
            if (_taken) SetStdHandle(Output, taken);
        }
    }

    /// <summary>
    /// Before the second process of a single-file start, which does the work: it joins the console of this one, which therefore
    /// stays in it, and what a script takes goes through a pipe. Ctrl+C then ends only this process, which waits, not the one
    /// that changes the PC.
    /// </summary>
    public static void Lend(ProcessStartInfo second)
    {
        var taken = GetStdHandle(Output);
        AttachConsole(Parent);
        if (!_taken) return;
        SetStdHandle(Output, taken);
        second.RedirectStandardOutput = true;
    }

    /// <summary>Waits for the second process and passes on what it prints.</summary>
    public static void WaitFor(Process second)
    {
        using var stream = second.StartInfo.RedirectStandardOutput ? Console.OpenStandardOutput() : null;
        var copy = stream is null ? null : new OutputCopy(second.StandardOutput.BaseStream, stream);
        second.WaitForExit();
        try
        {
            copy?.Finish(LastOutput);
        }
        catch (AggregateException)
        {
            // The script closed its end.
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInformation
    {
        public uint Type;
        public uint Characteristics;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatus
    {
        public IntPtr Status;
        public IntPtr Information;
    }

    [DllImport("ntdll.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NtQueryVolumeInformationFile(IntPtr handle, out IoStatus status, out DeviceInformation information, int length, int informationClass);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool AttachConsole(uint processId);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetStdHandle(int which);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetStdHandle(int which, IntPtr handle);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetFileType(IntPtr handle);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool WriteConsoleW(IntPtr console, char[] text, int length, out int written, IntPtr reserved);
}
