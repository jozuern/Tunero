using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Platform;
using AppLog = Optimizer.Core.Logging.Log;

namespace Optimizer.Core.Media;

/// <summary>What a build uses from the system: the tools, the download, the work folder and the log. Tests pass fakes.</summary>
public interface IMediaSteps
{
    IDism Dism { get; }
    IIsoWriter IsoWriter { get; }
    IIsoReader IsoReader { get; }

    /// <summary>Downloads the catalog file to <paramref name="target"/>, checked against its size and SHA-256 (<see cref="MediaDownload"/>).</summary>
    Task DownloadAsync(EsdFile file, string target, IProgress<(long Done, long Total)>? p, CancellationToken ct);

    /// <summary>
    /// Creates a new, locked work folder on the drive of <paramref name="outputIso"/> and returns it with its lock file
    /// already held, so no other Tunero ever sees it without one.
    /// </summary>
    WorkFolder NewWorkFolder(string outputIso);

    /// <summary>
    /// Deletes a work folder without following links: a folder that is itself a link is only unlinked, a folder that is not
    /// locked to Administrators and SYSTEM is refused (IOException), any path not named like a work folder too (ArgumentException).
    /// </summary>
    void DeleteWorkFolder(string folder);

    long FreeBytes(string path);

    /// <summary>The roots of the local fixed drives, where work folders are created.</summary>
    IEnumerable<string> LocalDrives();

    /// <summary>The work folders at the root of <paramref name="drive"/>.</summary>
    IEnumerable<string> LeftoverWorkFolders(string drive);

    /// <summary>
    /// The command lines of the dism.exe processes running now: empty when none runs, null when one runs but the command
    /// lines cannot be read. DISM outlives a killed build and goes on mounting or unmounting in its work folder
    /// (<see cref="MediaBuild.CleanLeftoversAsync"/>).
    /// </summary>
    IReadOnlyList<string>? DismCommandLines();

    /// <summary>
    /// Loads the SYSTEM hive file of a mounted image, read only, until the result is disposed (<see cref="OfflineSystemHive"/>).
    /// Throws IOException or UnauthorizedAccessException when it cannot be loaded.
    /// </summary>
    IOfflineHive LoadSystemHive(string file);

    /// <summary>
    /// Loads a hive file of the mounted install.wim (SYSTEM or SOFTWARE) for writing, until the result is disposed
    /// (<see cref="OfflineImageRegistry"/>). Throws IOException or UnauthorizedAccessException when it cannot be loaded.
    /// </summary>
    IWritableHive LoadWritableHive(string file);

    /// <summary>
    /// Unloads the hives no build holds: those of Tuneros no longer running and this process's given-up ones
    /// (<see cref="OfflineSystemHive.UnloadLeftovers"/>). Never throws.
    /// </summary>
    void UnloadLeftoverHives();

    /// <summary>
    /// Whether <paramref name="folder"/> may be resumed from or kept for that: named like a work folder, at the root of a
    /// local fixed drive, no link, owned by Administrators and locked to them and SYSTEM (as <see cref="DeleteWorkFolder"/>
    /// requires), so no other account can have changed what it holds. Never throws.
    /// </summary>
    bool IsTrustedWorkFolder(string folder);

    /// <summary>
    /// Why <paramref name="file"/> is not the Tunero.exe that runs now, or null when it is (<see cref="OwnExe"/>).
    /// <paramref name="startSha256"/> is what the running exe's path held when the build started.
    /// </summary>
    string? TuneroExeProblem(string file, string startSha256);

    /// <summary>Appends a line to the build's log. Never throws.</summary>
    void Log(string line);

    string LogPath { get; }
}

/// <summary>
/// The real steps: dism.exe, IMAPI2, virtdisk and Microsoft's download servers. The work folder is created at the root of
/// the output drive, which must be a local fixed drive, locked to Administrators and SYSTEM. Not covered by unit tests
/// beyond its folder listing and deletion; the VM test drives it.
/// </summary>
public sealed class MediaSteps : IMediaSteps
{
    private readonly Lock _gate = new();
    private readonly Func<DirectoryInfo, bool> _trusted;
    private readonly Func<string, bool> _lockFolder;

    public MediaSteps() : this(null)
    {
    }

    /// <param name="trusted">Tests only: replaces the check that a folder is owned by Administrators and locked.</param>
    /// <param name="lockFolder">Tests only: replaces <see cref="SecureFolder.Lock"/> (which needs administrator rights).</param>
    internal MediaSteps(Func<DirectoryInfo, bool>? trusted, Func<string, bool>? lockFolder = null)
    {
        _trusted = trusted ?? (d => SecureFolder.IsOwnedByAdmins(d) && SecureFolder.IsLocked(d));
        _lockFolder = lockFolder ?? SecureFolder.Lock;
    }

    public IDism Dism { get; } = new DismTool();
    public IIsoWriter IsoWriter { get; } = new IsoWriter();
    public IIsoReader IsoReader { get; } = new IsoReader();

    public string LogPath { get; } = Path.Combine(DataPaths.Logs, $"media-{DateTime.Now:yyyyMMdd-HHmmss}.log");

    public async Task DownloadAsync(EsdFile file, string target, IProgress<(long Done, long Total)>? p, CancellationToken ct)
    {
        using var download = new MediaDownload();
        await download.DownloadAsync("esd", file.Url, target, file.Size, Convert.FromHexString(file.Sha256), p, ct);
    }

    public WorkFolder NewWorkFolder(string outputIso) => NewWorkFolder(outputIso, null);

    /// <param name="root">Tests only: the folder that stands in for the output drive's root.</param>
    internal WorkFolder NewWorkFolder(string outputIso, string? root)
    {
        string full;
        try
        {
            full = Path.GetFullPath(outputIso);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new MediaBuildException(MediaStage.Download, $"{outputIso} is not a usable path.", key: MediaFailureKeys.OutputInvalid, inner: ex);
        }
        if (!TrustedPath.IsOnLocalFixedDrive(full))
            throw new MediaBuildException(MediaStage.Download, $"{full} is not on a local fixed drive.", key: MediaFailureKeys.OutputNotLocal);
        var folder = Path.Combine(root ?? Path.GetPathRoot(full)!, MediaBuild.WorkFolderPrefix + RandomNumberGenerator.GetHexString(8, lowercase: true));
        if (Path.Exists(folder)) throw new MediaBuildException(MediaStage.Download, $"{folder} already exists.", key: MediaFailureKeys.WorkFolderFailed);
        // Lock creates the missing folder with only Administrators and SYSTEM allowed in one step, so no other account can
        // add anything to it, and refuses a folder that someone else created at that name in the meantime.
        if (!_lockFolder(folder) || !SafeDelete.HasNoLinks(folder) || !_trusted(new DirectoryInfo(folder)))
        {
            RemoveEmpty(folder);
            throw new MediaBuildException(MediaStage.Download, $"{folder} could not be created and locked.", key: MediaFailureKeys.WorkFolderFailed);
        }
        try
        {
            // The lock file exists before anyone else can see the folder as a work folder without a running build.
            return WorkFolder.Hold(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RemoveEmpty(folder);
            throw new MediaBuildException(MediaStage.Download, $"The lock file in {folder} could not be created: {ex.Message}", key: MediaFailureKeys.WorkFolderFailed, inner: ex);
        }
    }

    /// <summary>
    /// Removes a fresh folder that could not be made a work folder: only when it is empty or a link (a non-recursive delete
    /// removes nothing else), since it may not be locked and so not trusted. Anything left is logged.
    /// </summary>
    private static void RemoveEmpty(string folder)
    {
        try
        {
            if (Path.Exists(folder)) Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("media", $"{folder} could not be removed: {ex.Message}");
        }
    }

    /// <summary>
    /// Any user can create a folder at a drive root with a work folder's name and change what is inside it while a delete
    /// recurses (a subfolder swapped for a junction). So only a folder that is owned by Administrators and locked to them
    /// and SYSTEM, where no one else can change anything, is deleted with its content; a link is only unlinked.
    /// </summary>
    public void DeleteWorkFolder(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd('\\');
        if (!MediaBuild.IsWorkFolderName(Path.GetFileName(full))) throw new ArgumentException($"{folder} is not a Tunero work folder.", nameof(folder));
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(full);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            // Removes the link itself, never its target.
            if ((attributes & FileAttributes.Directory) != 0) Directory.Delete(full);
            else File.Delete(full);
            return;
        }
        if ((attributes & FileAttributes.Directory) == 0 || !_trusted(new DirectoryInfo(full)))
            throw new IOException($"{full} is not a folder locked to Administrators and SYSTEM; left in place.");
        SecureFolder.DeleteTree(full);
    }

    /// <summary>The check <see cref="DeleteWorkFolder"/> makes before it deletes content, plus the place: the root of a local fixed drive.</summary>
    public bool IsTrustedWorkFolder(string folder)
    {
        try
        {
            var full = Path.GetFullPath(folder).TrimEnd('\\');
            if (!MediaBuild.IsWorkFolderName(Path.GetFileName(full)) || !TrustedPath.IsOnLocalFixedDrive(full)) return false;
            if (!string.Equals(Path.GetDirectoryName(full), Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)) return false;
            if (SafeDelete.AttributesAndTag(full) is not { } found
                || (found.Attributes & (uint)FileAttributes.Directory) == 0 || (found.Attributes & (uint)FileAttributes.ReparsePoint) != 0) return false;
            return SafeDelete.HasNoLinks(full) && _trusted(new DirectoryInfo(full));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                                       or InvalidOperationException or System.Security.SecurityException)
        {
            return false;
        }
    }

    public string? TuneroExeProblem(string file, string startSha256) => OwnExe.Problem(file, startSha256);

    public long FreeBytes(string path) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;

    public IOfflineHive LoadSystemHive(string file) => OfflineSystemHive.Load(file);

    public IWritableHive LoadWritableHive(string file) => OfflineImageRegistry.Load(file);

    public void UnloadLeftoverHives() => OfflineSystemHive.UnloadLeftovers();

    /// <summary>
    /// Looks for dism.exe by name first (cheap) and reads the command lines from WMI only when one runs. Elevated, WMI
    /// gives every process's command line; when the query fails, or gives a dism.exe without one, the result is null
    /// (logged) and the cleanup leaves the leftovers for the next start.
    /// </summary>
    public IReadOnlyList<string>? DismCommandLines()
    {
        var running = Process.GetProcessesByName("dism");
        foreach (var p in running) p.Dispose();
        if (running.Length == 0) return [];
        try
        {
            var lines = Hardware.Wmi.Query("SELECT CommandLine FROM Win32_Process WHERE Name = 'dism.exe'")
                .Select(row => row.GetValueOrDefault("CommandLine") as string)
                .ToList();
            if (lines.All(l => l is not null)) return lines.OfType<string>().ToList();
            AppLog.Warn("media", "WMI gave a running DISM process without its command line");
            return null;
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or TimeoutException or UnauthorizedAccessException)
        {
            AppLog.Warn("media", "the command lines of the running DISM processes could not be read: " + ex.Message);
            return null;
        }
    }

    public IEnumerable<string> LocalDrives() =>
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToList();

    public IEnumerable<string> LeftoverWorkFolders(string drive)
    {
        try
        {
            return new DirectoryInfo(drive)
                .EnumerateDirectories(MediaBuild.WorkFolderPrefix + "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true })
                .Where(d => MediaBuild.IsWorkFolderName(d.Name))
                .Select(d => d.FullName)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }

    /// <summary>
    /// Appends to media-yyyyMMdd-HHmmss.log in the data folder's logs. Like the app log it writes only once the data folder
    /// is secured (and never in tests).
    /// </summary>
    public void Log(string line)
    {
        if (!AppLog.FileEnabled) return;
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A log that cannot be written must not break the build.
        }
    }
}
