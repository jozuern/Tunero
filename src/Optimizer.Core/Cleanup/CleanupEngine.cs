using System.Globalization;
using System.IO.Enumeration;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Cleanup;

/// <summary>What a cleanup category deletes and how careful it has to be.</summary>
public sealed record CleanupCategory(
    string Id,
    IReadOnlyList<string> Roots,
    string Pattern = "*",
    bool Recursive = true,
    TimeSpan? MinAge = null,
    bool DefaultSelected = true,
    string? WarningKey = null,
    bool RemoveRoots = false)
{
    /// <summary>Windows deletes it (<see cref="PreviousWindows.Remove"/>); <see cref="CleanupEngine.Clean"/> refuses it.</summary>
    public bool RemovedByWindows { get; init; }
}

/// <param name="Files">In the Recycle Bin without its index files: what the user deleted, not twice as many.</param>
public sealed record CleanupScan(CleanupCategory Category, long Bytes, int Files, IReadOnlyList<string> ExistingRoots)
{
    /// <summary>The bytes by drive root ("C:\"): emptying the Recycle Bin of D: makes no room on C:.</summary>
    public IReadOnlyDictionary<string, long> ByDrive { get; init; } = new Dictionary<string, long>();

    public long BytesOn(string driveRoot) => ByDrive.FirstOrDefault(d => d.Key.Equals(driveRoot, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>Recycle Bin: the pictures and videos in it, told by their extension.</summary>
    public int Media { get; init; }

    /// <summary>Previous Windows: files in its users' Documents, Pictures and the like (<see cref="PreviousWindows.Contents"/>).</summary>
    public int OwnFiles { get; init; }
}

public sealed record CleanupResult(string CategoryId, long FreedBytes, int Deleted, int Skipped);

/// <summary>
/// Disk cleanup. Every category is scanned first (sizes shown), and only the selected ones are deleted.
/// Never follows reparse points (junctions, symbolic links, mount points), skips files in use and, for temp folders,
/// files younger than a day (installers may still need them). Paths are resolved for the signed-in user, not the
/// elevated account.
/// </summary>
public static class CleanupEngine
{
    public static readonly TimeSpan TempMinAge = TimeSpan.FromHours(24);

    /// <summary>
    /// Crash reports and dumps stay as long as the stability checks look back: they are what says why a program or Windows
    /// crashed, and a cleanup would delete them on exactly the PC that needs them.
    /// </summary>
    public static readonly TimeSpan CrashEvidenceAge = TimeSpan.FromDays(Stability.StabilityReader.Days);

    public const string RecycleBinId = "cleanup.recycleBin";

    /// <summary>Categories for this PC. <paramref name="profilePath"/> is the session user's profile folder.</summary>
    public static IReadOnlyList<CleanupCategory> Categories(string? profilePath, string? userSid, string? windowsDir = null, DateTime? now = null)
    {
        var win = windowsDir ?? Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var local = profilePath is null ? null : Path.Combine(profilePath, @"AppData\Local");
        var list = new List<CleanupCategory>
        {
            new("cleanup.windowsTemp", [Path.Combine(win, "Temp")], MinAge: TempMinAge, WarningKey: "cleanup.warn.temp"),
            new("cleanup.updateDownloads", [Path.Combine(win, @"SoftwareDistribution\Download")], MinAge: TimeSpan.FromDays(3), WarningKey: "cleanup.warn.updateDownloads"),
            new("cleanup.errorReports", [Path.Combine(programData, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(programData, @"Microsoft\Windows\WER\ReportQueue")],
                MinAge: CrashEvidenceAge, WarningKey: "cleanup.warn.errorReports"),
            new("cleanup.memoryDumps", [Path.Combine(win, "Minidump")], MinAge: CrashEvidenceAge, DefaultSelected: false, WarningKey: "cleanup.warn.memoryDumps"),
            new("cleanup.memoryDumpFile", [win], Pattern: "MEMORY.DMP", Recursive: false, MinAge: CrashEvidenceAge, DefaultSelected: false, WarningKey: "cleanup.warn.memoryDumpFile"),
            // The folders Windows Update repair renamed instead of deleting (Tools); Windows built new ones. Removed whole.
            new("cleanup.updateRepairLeftovers", UpdateRepairLeftovers(win, (now ?? DateTime.Now).AddDays(-RepairLeftoverDays)),
                DefaultSelected: false, WarningKey: "cleanup.warn.updateRepairLeftovers", RemoveRoots: true),
            PreviousWindows.Category(win),
        };
        if (local is not null)
        {
            list.Add(new("cleanup.userTemp", [Path.Combine(local, "Temp")], MinAge: TempMinAge, WarningKey: "cleanup.warn.temp"));
            list.Add(new("cleanup.thumbnails", [Path.Combine(local, @"Microsoft\Windows\Explorer")], Pattern: "thumbcache_*.db", Recursive: false,
                WarningKey: "cleanup.warn.thumbnails"));
            list.Add(new("cleanup.crashDumps", [Path.Combine(local, "CrashDumps")], MinAge: CrashEvidenceAge, WarningKey: "cleanup.warn.crashDumps"));
            list.Add(new("cleanup.browserCache",
            [
                .. ChromiumCaches(Path.Combine(local, @"Microsoft\Edge\User Data")),
                .. ChromiumCaches(Path.Combine(local, @"Google\Chrome\User Data")),
                .. ChromiumCaches(Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data")),
                .. FirefoxCaches(local),
            ], DefaultSelected: false, WarningKey: "cleanup.warn.browser"));
            // Shader caches: deleting them makes games recompile shaders (stutter on the next start). Never preselected.
            list.Add(new("cleanup.shaderCaches",
            [
                Path.Combine(local, "D3DSCache"),
                Path.Combine(local, @"NVIDIA\DXCache"),
                Path.Combine(local, @"NVIDIA\GLCache"),
                Path.Combine(local, @"AMD\DxCache"),
                Path.Combine(local, @"AMD\DxcCache"),
                Path.Combine(local, @"AMD\VkCache"),
                Path.Combine(local, @"Intel\ShaderCache"),
            ], DefaultSelected: false, WarningKey: "cleanup.warn.shaders"));
        }
        if (userSid is not null)
            list.Add(new(RecycleBinId, DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin", userSid)).ToList(), DefaultSelected: false, WarningKey: "cleanup.warn.recycleBin"));
        return list;
    }

    /// <summary>How long the folders of an update repair are kept, in case the repair has to be checked or undone by hand.</summary>
    public const int RepairLeftoverDays = 7;

    /// <summary>
    /// SoftwareDistribution.old-yyyyMMdd-HHmmss and System32\catroot2.old-yyyyMMdd-HHmmss (the names UpdateRepair gives
    /// them) from before <paramref name="olderThan"/>, read from the date in the name.
    /// </summary>
    internal static IReadOnlyList<string> UpdateRepairLeftovers(string win, DateTime olderThan)
    {
        var list = new List<string>();
        foreach (var (folder, name) in new[] { (win, "SoftwareDistribution"), (Path.Combine(win, "System32"), "catroot2") })
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var dir in Directory.EnumerateDirectories(folder, name + ".old-*"))
                {
                    var stamp = Path.GetFileName(dir)[(name.Length + 5)..];
                    if (DateTime.TryParseExact(stamp, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) && when < olderThan)
                        list.Add(dir);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("cleanup", $"{folder} not readable: {ex.Message}");
            }
        }
        return list;
    }

    /// <summary>
    /// The caches of every profile of a browser built on Chromium: "Default", "Profile 1" and so on, and the one of its guest
    /// window. The other folders in User Data belong to the browser itself and stay.
    /// </summary>
    private static IEnumerable<string> ChromiumCaches(string userData)
    {
        if (!Directory.Exists(userData)) return [];
        try
        {
            return Directory.GetDirectories(userData).Where(d => IsProfile(Path.GetFileName(d)))
                .SelectMany(d => new[] { Path.Combine(d, "Cache"), Path.Combine(d, "Code Cache") }).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        static bool IsProfile(string name) =>
            name.Equals("Default", StringComparison.OrdinalIgnoreCase) || name.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase)
            || (name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) && int.TryParse(name["Profile ".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }

    private static IEnumerable<string> FirefoxCaches(string local)
    {
        var profiles = Path.Combine(local, @"Mozilla\Firefox\Profiles");
        if (!Directory.Exists(profiles)) return [];
        try
        {
            return Directory.GetDirectories(profiles).Select(p => Path.Combine(p, "cache2"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Roots that exist and are real folders all the way up: a user can replace %LOCALAPPDATA%\Temp (or a parent such as
    /// %LOCALAPPDATA%\NVIDIA) with a junction to a folder they could not delete from, and this process runs elevated.
    /// </summary>
    private static IEnumerable<string> SafeRoots(CleanupCategory c)
    {
        foreach (var root in c.Roots.Where(Directory.Exists))
        {
            if (SafeDelete.HasNoLinks(root)) yield return root;
            else Log.Warn("cleanup", $"{c.Id}: skipped {root}, it is or lies under a junction or symbolic link");
        }
    }

    public static CleanupScan Scan(CleanupCategory c, DateTime? now = null)
    {
        long bytes = 0;
        int files = 0, media = 0, own = 0;
        var byDrive = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var roots = SafeRoots(c).ToList();
        foreach (var root in roots)
        {
            long inRoot = 0;
            if (c.RemovedByWindows)
            {
                var found = PreviousWindows.Measure(root);
                inRoot = found.Bytes;
                files += found.Files;
                own += found.OwnFiles;
            }
            else
                foreach (var f in Files(root, c, now ?? DateTime.UtcNow))
                {
                    inRoot += f.Length;
                    if (c.Id == RecycleBinId)
                    {
                        if (IsBinIndex(f, root)) continue;
                        if (Storage.FileTypes.GroupOf(f.Extension) is Storage.FileGroup.Images or Storage.FileGroup.Video) media++;
                    }
                    files++;
                }
            bytes += inRoot;
            var drive = Path.GetPathRoot(root) ?? root;
            byDrive[drive] = byDrive.GetValueOrDefault(drive) + inRoot;
        }
        return new CleanupScan(c, bytes, files, roots) { ByDrive = byDrive, Media = media, OwnFiles = own };
    }

    /// <summary>The bin keeps each deleted item as $R and a random name, and beside it $I and the same name: where it came from and when.</summary>
    private static bool IsBinIndex(FileInfo f, string root) =>
        f.Name.StartsWith("$I", StringComparison.OrdinalIgnoreCase) && string.Equals(f.DirectoryName, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    public static CleanupResult Clean(CleanupCategory c, DateTime? now = null)
    {
        if (c.RemovedByWindows) throw new InvalidOperationException($"{c.Id} is removed by Windows, not by deleting its files");
        long freed = 0;
        int deleted = 0, skipped = 0;
        var utcNow = now ?? DateTime.UtcNow;
        foreach (var root in SafeRoots(c))
        {
            foreach (var f in Files(root, c, utcNow).ToList())
            {
                try
                {
                    var length = f.Length;
                    // Through a handle, after checking it still resolves to this path (a folder may have been swapped
                    // for a junction since the scan). The entry itself, not its path as text: that would name another
                    // file when the name ends in a dot or a space.
                    SafeDelete.DeleteEntry(f);
                    freed += length;
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++; // in use or protected: leave it
                }
            }
            if (c.Recursive) RemoveEmptyDirectories(root, c.MinAge, utcNow);
            if (c.RemoveRoots)
                try
                {
                    SafeDelete.DeleteEmptyDirectory(root);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warn("cleanup", $"{root} not removed: {ex.Message}");
                }
        }
        Log.Info("cleanup", c.Id, new { freed, deleted, skipped });
        return new CleanupResult(c.Id, freed, deleted, skipped);
    }

    /// <summary>Files of a category. Directories that are reparse points are never entered, file links are never touched.</summary>
    public static IEnumerable<FileInfo> Files(string root, CleanupCategory c, DateTime utcNow)
    {
        var top = new DirectoryInfo(root);
        var stack = new Stack<DirectoryInfo>([top]);
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false };
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            List<FileSystemInfo> entries;
            try
            {
                entries = dir.EnumerateFileSystemInfos("*", options).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (var e in entries)
            {
                if ((e.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (e is DirectoryInfo sub)
                {
                    if (c.Recursive) stack.Push(sub);
                    continue;
                }
                if (e is not FileInfo file || !FileSystemName.MatchesSimpleExpression(c.Pattern, file.Name)) continue;
                // desktop.ini gives folders like the Recycle Bin their look; Windows needs it there. Deeper down it belongs to
                // a deleted folder and goes with it.
                if (dir == top && file.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if (c.MinAge is { } age && utcNow - Newest(file) < age) continue;
                yield return file;
            }
        }
    }

    private static DateTime Newest(FileInfo f) => new[] { f.LastWriteTimeUtc, f.CreationTimeUtc }.Max();

    /// <summary>
    /// Removes the folders a cleanup left empty below the root; the root itself stays. With <paramref name="minAge"/> a
    /// folder created more recently stays as its files do: a running installer or program may have just made it and not
    /// written to it yet. Its creation time counts, since the deletes above have just changed its last write time.
    /// </summary>
    private static void RemoveEmptyDirectories(string root, TimeSpan? minAge, DateTime utcNow)
    {
        var dirs = new List<DirectoryInfo>();
        var stack = new Stack<DirectoryInfo>([new DirectoryInfo(root)]);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            dirs.Add(d);
            try
            {
                foreach (var sub in d.EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
                    if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(sub);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        foreach (var d in Enumerable.Reverse(dirs))
        {
            if (string.Equals(d.FullName.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (minAge is { } age && utcNow - d.CreationTimeUtc < age) continue;
                if (!d.EnumerateFileSystemInfos().Any()) SafeDelete.DeleteEntry(d);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Component store cleanup (superseded Windows components) through DISM; can take several minutes.</summary>
    public static (int ExitCode, string Output) ComponentStoreCleanup(IProcessRunner processes) =>
        processes.Run("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /NoRestart", TimeSpan.FromMinutes(60));

    /// <summary>Delivery Optimization cache through its documented cmdlet.</summary>
    public static (int ExitCode, string Output) DeliveryOptimizationCleanup(IProcessRunner processes) =>
        processes.Run(PowerShellScript.Exe, PowerShellScript.Command("Delete-DeliveryOptimizationCache -Force"), TimeSpan.FromMinutes(5));
}
