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

public sealed partial class MediaBuild
{
    /// <summary>
    /// Removes what killed or crashed builds left: images still mounted in a work folder are discarded (remounted first
    /// where DISM needs that, also after a restart of the PC: <see cref="DiscardMountsAsync"/>), then the work folders at
    /// the root of every local fixed drive are deleted. A folder whose lock file is held (a build that still
    /// runs, in this or another Tunero) is left alone with its mount, and so is a folder whose image stays mounted.
    /// Without leftovers this only lists the mounted images and changes nothing. Never throws: DISM failures are logged
    /// (without the list of mounted images nothing is deleted) and a stop ends it quietly.
    /// <para>
    /// DISM is not ended with a killed build: it goes on mounting (or unmounting) in the work folder for minutes, while
    /// <c>/Get-MountedImageInfo</c> does not list that mount yet, and a delete would then reach into it. So the cleanup
    /// first waits for every dism.exe whose command line names a work folder no running build holds, up to
    /// <see cref="DismWaitLimit"/>; a folder whose DISM is still busy after that is left alone for the next start, and so
    /// is every leftover while a dism.exe runs whose command line cannot be read. DISM is never ended.
    /// </para>
    /// <para>
    /// After a hard restart of the PC DISM can list no mount at all while the mount folder still holds the image, and a
    /// delete is then refused inside it (VM 4b, 2026-10-20: "No mounted images found.", /Remount-Image refused, a manual
    /// /Cleanup-Mountpoints unmounted it). So when a leftover's mount folder is not empty although DISM lists no mount in
    /// the folder, or when a delete is refused while a mount folder is not empty, /Cleanup-Mountpoints runs (unless it ran
    /// in this cleanup already, also for a discard) and the list is read again before anything is deleted; a folder whose
    /// image is listed then is discarded or kept as above.
    /// </para>
    /// <para>
    /// A saved build (a trusted folder whose checkpoint reads and is younger than <see cref="MediaCheckpoint.KeptFor"/>) has
    /// its mounts discarded like any leftover but is kept for <see cref="ResumeAsync"/>; an older one is deleted. Without
    /// <paramref name="keepSaved"/> (--build-media, which has no Resume) saved builds are deleted like any leftover.
    /// </para>
    /// </summary>
    public async Task CleanLeftoversAsync(CancellationToken ct, bool keepSaved = true)
    {
        try
        {
            await CleanLeftoversCoreAsync(ct, keepSaved);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            AppLog.Info("media", "cleanup after an earlier build stopped");
        }
        catch (Exception ex) when (ex is DismException or IOException or UnauthorizedAccessException)
        {
            Warn(steps, "Cleanup after an earlier build failed: " + ex.Message);
        }
    }

    private async Task CleanLeftoversCoreAsync(CancellationToken ct, bool keepSaved)
    {
        if (await WaitForDismAsync(ct) is not { } busy) return;
        var mounted = await steps.Dism.MountedImagesAsync(ct);
        var folders = new List<string>();
        void Add(string? folder)
        {
            if (folder is not null && !folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) folders.Add(folder);
        }
        foreach (var image in mounted) Add(WorkFolderOf(image.Dir));
        foreach (var folder in LeftoverFolders()) Add(folder);
        if (folders.Count == 0) return;

        steps.Log("Cleaning up after an earlier build: " + string.Join(", ", folders));
        foreach (var running in folders.Where(IsHeldByABuild).ToList())
        {
            steps.Log($"{running} belongs to a build that is still running; left alone");
            folders.Remove(running);
        }
        foreach (var working in folders.Where(f => busy.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList())
        {
            Warn(steps, $"{working} left alone: DISM still works in it after {DismWaitLimit.TotalMinutes:0} minutes; the next start tries again");
            folders.Remove(working);
        }
        // A saved build (a trusted folder with a checkpoint younger than 14 days) loses its mounts like any leftover but stays
        // for Resume; an older or untrusted one is deleted like any leftover.
        var saved = keepSaved ? folders.Where(f => SavedBuild(f) is not null).ToList() : [];
        // A SYSTEM hive a killed build left loaded holds a file of its mounted boot.wim open: unloaded first, or the discard fails.
        steps.UnloadLeftoverHives();
        // What DISM lists as mounted, read again after each cleanup of its mount points, which a pass runs at most once.
        var still = mounted;
        var cleanedUp = false;
        async Task CleanUpOnceAsync(IEnumerable<string> why)
        {
            foreach (var line in why) steps.Log(line + ": cleaning up DISM mount points");
            still = await CleanUpMountPointsAsync(steps, ct);
            cleanedUp = true;
        }
        static string NoMountListed(string folder) => $"No mount listed for {folder}, but its mount folder is not empty";

        var lost = folders.Where(f => !mounted.Any(m => IsInside(m.Dir, f)) && HasMountContent(f)).ToList();
        if (lost.Count > 0) await CleanUpOnceAsync(lost.Select(NoMountListed));
        var ours = still.Where(m => folders.Any(f => IsInside(m.Dir, f))).ToList();
        LogMounts(steps, ours);
        if (ours.Count > 0)
        {
            still = (await DiscardMountsAsync(steps, ours, async dir =>
            {
                try
                {
                    await LoggedAsync(steps, DismArgs.Unmount(dir, commit: false), () => steps.Dism.UnmountAsync(dir, false, null, ct));
                    return true;
                }
                catch (DismException ex)
                {
                    AppLog.Warn("media", $"leftover image at {dir} could not be discarded: {ex.Message}");
                    return false;
                }
            }, cleanUpAlways: true, ct))!;
            cleanedUp = true;
            LogMounts(steps, still.Where(m => folders.Any(f => IsInside(m.Dir, f))));
        }
        foreach (var folder in folders)
        {
            if (StillMounted(folder)) continue;
            if (saved.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                // Resume and Discard need empty mount folders: what /Cleanup-Mountpoints left there, with no image listed in
                // the folder any more, goes (a leftover in the same state is deleted as a whole).
                if (HasMountContent(folder))
                {
                    if (!cleanedUp)
                    {
                        await CleanUpOnceAsync([NoMountListed(folder)]);
                        if (StillMounted(folder)) continue;
                    }
                    if (EmptyMountFolders(folder) is { } error)
                    {
                        Warn(steps, $"{folder} kept, but it cannot be resumed: its mount folder could not be emptied ({error.Message})");
                        continue;
                    }
                }
                steps.Log($"{folder} kept: a saved build can resume from it");
                continue;
            }
            var refused = TryDelete(folder);
            // Refused while a mount folder has content: an image that DISM did not list may still be mounted there.
            if (!cleanedUp && (refused is IOException or UnauthorizedAccessException) && HasMountContent(folder))
            {
                await CleanUpOnceAsync([$"Deleting {folder} was refused while its mount folder is not empty"]);
                if (StillMounted(folder)) continue;
                refused = TryDelete(folder);
            }
            if (refused is not null) Warn(steps, $"{folder} left in place: {refused.Message}");
        }

        bool StillMounted(string folder)
        {
            if (!still.Any(m => IsInside(m.Dir, folder))) return false;
            Warn(steps, $"{folder} kept: an image is still mounted in it");
            return true;
        }

        Exception? EmptyMountFolders(string folder)
        {
            try
            {
                foreach (var name in new[] { MountFolder, BootMountFolder })
                {
                    var dir = Path.Combine(folder, name);
                    if (!Directory.Exists(dir) || !SafeDelete.HasNoLinks(dir)) continue;
                    SecureFolder.DeleteTree(dir);
                    steps.Log($"Emptied {dir}: DISM lists no image in it");
                }
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ex;
            }
        }

        Exception? TryDelete(string folder)
        {
            try
            {
                steps.DeleteWorkFolder(folder);
                steps.Log("Deleted " + folder);
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return ex;
            }
        }
    }

    /// <summary>
    /// True when the mount folder or the boot.wim mount folder of <paramref name="folder"/> has an entry: an image may be
    /// mounted there that DISM does not list. Reads one entry at most and follows no link: a mount folder that is a link,
    /// or lies in one, is not looked into (DeleteWorkFolder only unlinks it). A mount folder that cannot be read counts as
    /// not empty, which only leads to /Cleanup-Mountpoints.
    /// </summary>
    private static bool HasMountContent(string folder)
    {
        foreach (var name in new[] { MountFolder, BootMountFolder })
        {
            var dir = Path.Combine(folder, name);
            if (!SafeDelete.HasNoLinks(dir)) continue;
            try
            {
                if (Directory.EnumerateFileSystemEntries(dir, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).Any()) return true;
            }
            catch (DirectoryNotFoundException)
            {
                // No mount folder (yet): nothing to look at.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Waits until no dism.exe works in a leftover work folder any more, or <see cref="DismWaitLimit"/> has passed; returns
    /// the folders DISM still works in then (empty when it ended). A folder counts when a dism.exe's command line names it,
    /// unless a running build holds it (its own DISM). DISM mounts only into a work folder that exists, so the folders at
    /// the drive roots are all it can name. Null when a dism.exe runs whose command line cannot be read: any leftover may
    /// be its, so this start leaves them all alone (logged) and the next one tries again.
    /// </summary>
    private async Task<IReadOnlyList<string>?> WaitForDismAsync(CancellationToken ct)
    {
        var leftovers = LeftoverFolders();
        var clock = Stopwatch.StartNew();
        var busy = DismBusyFolders(leftovers);
        if (busy is null) return Unreadable();
        if (busy.Count == 0) return [];
        steps.Log("Waiting for DISM to finish with " + string.Join(", ", busy));
        while (true)
        {
            if (clock.Elapsed >= DismWaitLimit) return busy;
            ct.ThrowIfCancellationRequested();
            await Task.Delay(DismPollDelay, ct);
            busy = DismBusyFolders(leftovers);
            if (busy is null) return Unreadable();
            if (busy.Count == 0)
            {
                steps.Log($"DISM finished after {clock.Elapsed.TotalSeconds:0} s");
                return [];
            }
        }

        IReadOnlyList<string>? Unreadable()
        {
            var alone = leftovers.Where(f => !IsHeldByABuild(f)).ToList();
            if (alone.Count > 0)
                Warn(steps, $"Left alone: {string.Join(", ", alone)} (DISM runs, but its command line cannot be read; the next start tries again)");
            return null;
        }
    }

    /// <summary>The leftovers that a running dism.exe names and no running build holds; null when DISM runs unreadable.</summary>
    private List<string>? DismBusyFolders(IReadOnlyList<string> leftovers)
    {
        if (steps.DismCommandLines() is not { } lines) return null;
        return leftovers.Where(f => lines.Any(line => Names(line, f)) && !IsHeldByABuild(f)).ToList();
    }

    /// <summary>Whether <paramref name="commandLine"/> names <paramref name="folder"/> or a path in it, without case.</summary>
    private static bool Names(string commandLine, string folder)
    {
        for (var at = commandLine.IndexOf(folder, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = commandLine.IndexOf(folder, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + folder.Length;
            var before = at == 0 ? ' ' : commandLine[at - 1];
            var after = end == commandLine.Length ? ' ' : commandLine[end];
            if ((char.IsWhiteSpace(before) || before is '"' or ':' or '=') && (char.IsWhiteSpace(after) || after is '\\' or '"')) return true;
        }
        return false;
    }

    /// <summary>
    /// True when the folder's lock file exists and cannot be opened: a running build holds it. A lock file that is a link,
    /// or lies in one, is never opened (the folder may be anyone's): such a folder is no Tunero build, and
    /// DeleteWorkFolder then only unlinks or refuses it.
    /// </summary>
    private static bool IsHeldByABuild(string folder)
    {
        var lockFile = Path.Combine(folder, LockFileName);
        if (!SafeDelete.HasNoLinks(lockFile)) return false;
        try
        {
            using var _ = new FileStream(lockFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Held open, or not readable: leave it rather than risk a build's files.
            return true;
        }
    }

    private static bool IsInside(string path, string folder) =>
        string.Equals(path.TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Runs one DISM command and writes its command line and exit code to the build log.</summary>
    private static async Task<T> LoggedAsync<T>(IMediaSteps steps, string arguments, Func<Task<T>> call)
    {
        steps.Log("dism " + arguments);
        try
        {
            var result = await call();
            steps.Log("dism exit code 0");
            return result;
        }
        catch (DismException ex)
        {
            var code = DismOutput.ErrorCode(ex.Output) is { } c ? $" (error 0x{c:x8})" : "";
            var output = ex.Output.ReplaceLineEndings(" ").Trim();
            steps.Log($"dism exit code {ex.ExitCode}{code}: {(output.Length > 600 ? output[^600..] : output)}");
            throw;
        }
        catch (OperationCanceledException)
        {
            steps.Log("dism stopped");
            throw;
        }
    }

    private static Task LoggedAsync(IMediaSteps steps, string arguments, Func<Task> call) =>
        LoggedAsync(steps, arguments, async () =>
        {
            await call();
            return true;
        });

    private static void LogMounts(IMediaSteps steps, IEnumerable<MountedImage> mounts)
    {
        foreach (var m in mounts) steps.Log($"Mounted image {m.Dir}: status {m.Status ?? "not shown"}");
    }

    /// <summary>
    /// Discards the mounted images of a work folder (<paramref name="discard"/> logs and never throws), with Microsoft's
    /// steps for a mount that cannot simply be discarded ("To delete a working directory" in WinPE: Mount and Customize,
    /// learn.microsoft.com/windows-hardware/manufacture/desktop/winpe-mount-and-customize): /Remount-Image, then
    /// /Unmount-Image /Discard, then /Cleanup-Mountpoints. An image whose Status is not Ok is remounted first: "Needs
    /// Remount" follows a restart of the PC while it was mounted (Take Inventory of an Image or Component Using DISM), and
    /// /Cleanup-Mountpoints does not delete images that /Remount-Image can recover (DISM Image Management Command-Line
    /// Options, .../dism-image-management-command-line-options-s14). Any other image is remounted only when its discard
    /// fails, and discarded again. /Cleanup-Mountpoints runs when a discard failed, or always with
    /// <paramref name="cleanUpAlways"/>; then the images DISM still lists are returned (a DismException of that list goes
    /// to the caller: without it nothing may be deleted). Null when every image was discarded and nothing more ran.
    /// </summary>
    private static async Task<IReadOnlyList<MountedImage>?> DiscardMountsAsync(IMediaSteps steps, IReadOnlyList<MountedImage> mounts,
        Func<string, Task<bool>> discard, bool cleanUpAlways, CancellationToken ct)
    {
        var failed = false;
        foreach (var mount in mounts)
        {
            // Each step is tried even when the one before failed, as Microsoft's list says: "Try each of the following steps".
            if (mount.NeedsRecovery)
            {
                await RemountAsync(steps, mount.Dir, ct);
                if (!await discard(mount.Dir)) failed = true;
                continue;
            }
            if (await discard(mount.Dir)) continue;
            if (await RemountAsync(steps, mount.Dir, ct) && await discard(mount.Dir)) continue;
            failed = true;
        }
        if (!failed && !cleanUpAlways) return null;
        return await CleanUpMountPointsAsync(steps, ct);
    }

    /// <summary>
    /// /Cleanup-Mountpoints (a failure is only logged), then the images DISM lists now. A DismException of that list goes to
    /// the caller: without it nothing may be deleted.
    /// </summary>
    private static async Task<IReadOnlyList<MountedImage>> CleanUpMountPointsAsync(IMediaSteps steps, CancellationToken ct)
    {
        try
        {
            await LoggedAsync(steps, DismArgs.CleanupMountpoints(), () => steps.Dism.CleanupMountpointsAsync(ct));
        }
        catch (DismException ex)
        {
            AppLog.Warn("media", $"DISM cleanup of mount points failed: {ex.Message}");
        }
        return await LoggedAsync(steps, DismArgs.MountedImageInfo(), () => steps.Dism.MountedImagesAsync(ct));
    }

    /// <summary>/Remount-Image for one image, logged; false when DISM fails.</summary>
    private static async Task<bool> RemountAsync(IMediaSteps steps, string dir, CancellationToken ct)
    {
        try
        {
            await LoggedAsync(steps, DismArgs.Remount(dir), () => steps.Dism.RemountAsync(dir, ct));
            return true;
        }
        catch (DismException ex)
        {
            AppLog.Warn("media", $"image at {dir} could not be remounted: {ex.Message}");
            return false;
        }
    }
}
