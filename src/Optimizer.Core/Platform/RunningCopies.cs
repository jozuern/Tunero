using System.Runtime.InteropServices;

namespace Optimizer.Core.Platform;

/// <summary>
/// Whether another Tunero process uses the data folder, whatever its exe is called ("Tunero (1).exe", a renamed copy) and
/// in whichever session: every elevated process holds a file in the admin-only data folder open with sharing while it
/// runs, and a start that cannot open it without sharing knows another one runs. Windows closes the file when a process
/// ends, so a crash never leaves it taken. What it decides: whether the start may empty the tools' TEMP folder
/// (<see cref="ProcessHardening.UseTempFolder"/>), which another copy's DISM or installer may still be using, and whether
/// an uninstall may remove the data folder (<see cref="Holders"/>).
/// </summary>
public static class RunningCopies
{
    public static string DefaultFile => Path.Combine(DataPaths.Root, "running.lock");

    /// <summary>
    /// Joins the running copies for this process's lifetime: keep the returned file open until the process ends (null when
    /// the file could not be opened). <paramref name="othersRun"/> says whether another process held it at this moment; when
    /// the file cannot be read it is true, so nothing is emptied on a guess.
    /// </summary>
    public static FileStream? Join(out bool othersRun, string? file = null) => Join(out othersRun, file, beforeRetry: null);

    /// <summary>
    /// <see cref="Join(out bool, string?)"/>; <paramref name="beforeRetry"/> runs each time the shared open fails and is
    /// tried again, so a test can let the other copy end its check at that moment instead of after a guessed delay.
    /// </summary>
    internal static FileStream? Join(out bool othersRun, string? file, Action? beforeRetry)
    {
        file ??= DefaultFile;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using (new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) othersRun = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            othersRun = true;
        }
        // Another start may hold it without sharing for the moment of its own check.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (IOException) when (attempt < 25)
            {
                beforeRetry?.Invoke();
                Thread.Sleep(20);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logging.Log.Warn("app", $"running copies file not held: {ex.Message}");
                return null;
            }
        }
    }

    /// <summary>
    /// The ids of the processes that hold the file open now, this one included when it joined: Windows' Restart Manager
    /// names them, which trying the file could not (this process and the first one of its start hold it too). Empty when it
    /// cannot tell.
    /// </summary>
    public static IReadOnlyList<int> Holders(string? file = null)
    {
        file ??= DefaultFile;
        var error = RmStartSession(out var session, 0, new char[33]);
        if (error != 0) return Unknown(error);
        try
        {
            error = RmRegisterResources(session, 1, [file], 0, null, 0, null);
            if (error != 0) return Unknown(error);
            // A process can join between the two calls that ask for the count and then for the list.
            for (var attempt = 0; attempt < 5; attempt++)
            {
                uint count = 0;
                error = RmGetList(session, out var needed, ref count, null, out _);
                if (error == 0) return [];
                if (error != ErrorMoreData) return Unknown(error);
                var list = new RmProcessInfo[needed];
                count = needed;
                error = RmGetList(session, out needed, ref count, list, out _);
                if (error == 0) return list.Take((int)count).Select(p => (int)p.ProcessId).ToList();
                if (error != ErrorMoreData) return Unknown(error);
            }
            return Unknown(error);
        }
        finally
        {
            _ = RmEndSession(session);
        }
    }

    private static IReadOnlyList<int> Unknown(int error)
    {
        Logging.Log.Warn("app", $"running copies not listed: error {error}");
        return [];
    }

    private const int ErrorMoreData = 234;

    /// <summary>RM_PROCESS_INFO with its RM_UNIQUE_PROCESS (process id and start time) laid out in it.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RmProcessInfo
    {
        public uint ProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME StartTime;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint SessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, int flags, [Out] char[] sessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, uint fileCount, string[] files, uint applicationCount, IntPtr[]? applications, uint serviceCount, string[]? services);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcessInfo[]? list, out uint rebootReasons);
}
