using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Cleanup;

/// <summary>What <see cref="PreviousWindows.Remove"/> came to.</summary>
public enum PreviousWindowsOutcome
{
    /// <summary>The folder is gone.</summary>
    Removed,
    /// <summary>Disk Cleanup ran (or was ended after its time), and the folder is still there.</summary>
    StillThere,
    /// <summary>Not started: Disk Cleanup or its entry for previous installations is missing, or it could not be set up.</summary>
    NotAvailable,
    /// <summary>
    /// Not started: another drive has a Windows.old too. Disk Cleanup goes through every drive, and nobody agreed to that one.
    /// </summary>
    OtherDrive,
}

/// <summary>
/// Windows.old, the installation an upgrade or a new setup of Windows kept. Tunero only measures it. Windows removes it: with
/// Disk Cleanup and its entry for previous installations, as an administrator would by script (a numbered profile under
/// VolumeCaches, then cleanmgr /sagerun). The folder belongs to TrustedInstaller and SYSTEM, holds links into itself and is
/// what "Go back" needs, so it is never deleted file by file.
/// Sources: learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr (the switches),
/// learn.microsoft.com/troubleshoot/windows-server/backup-and-storage/automating-disk-cleanup-tool (StateFlagsNNNN),
/// support.microsoft.com "Delete your previous version of Windows" (ten days, no way back, administrators only).
/// </summary>
public static partial class PreviousWindows
{
    public const string CategoryId = "cleanup.previousWindows";
    public const string FolderName = "Windows.old";

    /// <summary>Disk Cleanup's list of what it can remove, and its entry for previous installations.</summary>
    public const string VolumeCaches = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";
    public const string Handler = "Previous Installations";

    /// <summary>The profile number tried first; any other entry that uses it moves on to the next one (Windows takes 0 to 9999).</summary>
    internal const int FirstProfile = 7391;

    /// <summary>A large folder on a hard disk takes long; Disk Cleanup shows its own progress window meanwhile.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(60);

    /// <summary>Beside the Windows folder: setup moves the old installation to the root of the same drive.</summary>
    public static string Folder(string windowsDir) => Path.Combine(Path.GetDirectoryName(windowsDir.TrimEnd('\\')) ?? windowsDir, FolderName);

    public static CleanupCategory Category(string windowsDir) =>
        new(CategoryId, [Folder(windowsDir)], DefaultSelected: false, WarningKey: "cleanup.warn.previousWindows") { RemovedByWindows = true };

    /// <summary>The same folder on the other fixed drives (a second Windows, an old system disk).</summary>
    public static IReadOnlyList<string> OnOtherDrives(string folder)
    {
        var own = Path.GetPathRoot(folder);
        var found = new List<string>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady || string.Equals(d.RootDirectory.FullName, own, StringComparison.OrdinalIgnoreCase)) continue;
                var other = Path.Combine(d.RootDirectory.FullName, FolderName);
                if (Directory.Exists(other)) found.Add(other);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        return found;
    }

    /// <summary>
    /// Has Windows remove the folder and waits for it. The profile (one value, on the entry for previous installations only)
    /// exists while Disk Cleanup runs and is taken back in any case.
    /// </summary>
    /// <param name="others">What <see cref="OnOtherDrives"/> found: with anything in it nothing is started.</param>
    /// <param name="exists">Whether the folder is there; null: the disk is asked. Tests give their own.</param>
    public static PreviousWindowsOutcome Remove(IRegistryRoots registry, IProcessRunner processes, string folder, IReadOnlyList<string> others, Func<string, bool>? exists = null)
    {
        exists ??= Directory.Exists;
        if (!exists(folder)) return PreviousWindowsOutcome.Removed;
        if (others.Count > 0)
        {
            Log.Warn("cleanup", $"{folder} left to Windows Settings, there is another one: {string.Join(", ", others)}");
            return PreviousWindowsOutcome.OtherDrive;
        }
        if (FreeProfile(registry) is not { } profile) return PreviousWindowsOutcome.NotAvailable;
        var value = StateFlags(profile);
        try
        {
            using var handler = registry.Open(Hive.Machine, $@"{VolumeCaches}\{Handler}", writable: true);
            if (handler is null) return PreviousWindowsOutcome.NotAvailable;
            try
            {
                handler.SetValue(value, 2, RegistryValueKind.DWord);
                var (code, _) = processes.Run("cleanmgr.exe", $"/sagerun:{profile}", Limit);
                Log.Info("cleanup", "Disk Cleanup ended", new { code, left = exists(folder) });
            }
            finally
            {
                handler.DeleteValue(value, throwOnMissingValue: false);
            }
        }
        catch (TimeoutException ex)
        {
            Log.Warn("cleanup", $"{folder}: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or Win32Exception or InvalidOperationException)
        {
            Log.Warn("cleanup", $"Disk Cleanup not started for {folder}: {ex.Message}");
            return PreviousWindowsOutcome.NotAvailable;
        }
        return exists(folder) ? PreviousWindowsOutcome.StillThere : PreviousWindowsOutcome.Removed;
    }

    internal static string StateFlags(int profile) => $"StateFlags{profile:0000}";

    /// <summary>
    /// A profile number no other entry uses, so that Disk Cleanup removes this folder and nothing else; null when the entry
    /// for previous installations is missing or the list cannot be read in full. A value this app left there after a crash
    /// does not count: it asks for the same thing.
    /// </summary>
    internal static int? FreeProfile(IRegistryRoots registry)
    {
        try
        {
            using var caches = registry.Open(Hive.Machine, VolumeCaches, writable: false);
            if (caches is null) return null;
            var names = caches.GetSubKeyNames();
            if (!names.Contains(Handler, StringComparer.OrdinalIgnoreCase)) return null;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names.Where(n => !n.Equals(Handler, StringComparison.OrdinalIgnoreCase)))
            {
                using var key = caches.OpenSubKey(name);
                if (key is null) return null;
                used.UnionWith(key.GetValueNames());
            }
            for (var n = FirstProfile; n <= 9999; n++)
                if (!used.Contains(StateFlags(n))) return n;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warn("cleanup", $"Disk Cleanup's list not readable: {ex.Message}");
            return null;
        }
    }

    /// <summary>The size of the folder, and how many files lie in the places people keep their own in.</summary>
    /// <param name="Bytes">Each file once, however many names it has: the component store lists most Windows files twice.</param>
    /// <param name="OwnFiles">
    /// Files under Users in Desktop, Documents, Downloads, Music, Pictures and Videos. After an upgrade these were moved to
    /// the new Windows; after a setup that kept nothing they are the only copy.
    /// </param>
    public readonly record struct Contents(long Bytes, int Files, int OwnFiles);

    private static readonly string[] OwnFolders = ["Desktop", "Documents", "Downloads", "Music", "Pictures", "Videos"];

    /// <summary>
    /// Reads names and sizes only, opens no file and enters no link. What this account may not list is left out, so the sum
    /// can be lower than what is freed.
    /// </summary>
    public static Contents Measure(string root)
    {
        long bytes = 0;
        int files = 0, own = 0;
        var seen = new HashSet<long>();
        // Depth 1: Users, 2: the account, 3: the folder in it.
        var stack = new Stack<(string Path, int Depth, bool Users, bool Own)>([(ExtendedPath(root), 0, false, false)]);
        while (stack.Count > 0)
        {
            var (path, depth, users, isOwn) = stack.Pop();
            foreach (var e in List(path))
            {
                if ((e.Attributes & (uint)FileAttributes.ReparsePoint) != 0 && (e.Attributes & (uint)FileAttributes.Directory) != 0) continue;
                if ((e.Attributes & (uint)FileAttributes.Directory) != 0)
                {
                    stack.Push((path + "\\" + e.Name, depth + 1,
                        depth == 0 ? e.Name.Equals("Users", StringComparison.OrdinalIgnoreCase) : users,
                        isOwn || (depth == 2 && users && OwnFolders.Contains(e.Name, StringComparer.OrdinalIgnoreCase))));
                    continue;
                }
                // FAT and some network drives give no file number.
                if (e.Id != 0 && !seen.Add(e.Id)) continue;
                bytes += e.Size;
                files++;
                if (isOwn && !e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) && !e.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) own++;
            }
        }
        return new Contents(bytes, files, own);
    }

    private static string ExtendedPath(string path)
    {
        var full = Path.GetFullPath(path).TrimEnd('\\');
        return full.StartsWith(@"\\", StringComparison.Ordinal) ? full : @"\\?\" + full;
    }

    private readonly record struct Entry(string Name, uint Attributes, long Size, long Id);

    /// <summary>The entries of one folder with their file numbers; none when it cannot be listed.</summary>
    private static List<Entry> List(string path)
    {
        var list = new List<Entry>();
        using var handle = CreateFileW(path, FileListDirectory, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) return list;
        var buffer = new byte[64 * 1024];
        while (GetFileInformationByHandleEx(handle, FileIdBothDirectoryInfo, buffer, buffer.Length))
        {
            // FILE_ID_BOTH_DIR_INFO: the offset of the next entry, then fixed fields up to the name at 104.
            for (var at = 0; ;)
            {
                var next = BitConverter.ToInt32(buffer, at);
                var name = System.Text.Encoding.Unicode.GetString(buffer, at + 104, BitConverter.ToInt32(buffer, at + 60));
                if (name is not ("." or ".."))
                    list.Add(new Entry(name, BitConverter.ToUInt32(buffer, at + 56), BitConverter.ToInt64(buffer, at + 40), BitConverter.ToInt64(buffer, at + 96)));
                if (next == 0) break;
                at += next;
            }
        }
        return list;
    }

    private const uint FileListDirectory = 0x1, ShareAll = 0x7, OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const int FileIdBothDirectoryInfo = 10;

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, [Out] byte[] info, int size);
}
