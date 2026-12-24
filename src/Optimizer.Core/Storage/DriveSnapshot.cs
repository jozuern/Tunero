using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Storage;

/// <summary>A folder as an analysis found it: its size and number of files with everything below it.</summary>
/// <param name="Folders">The folders in it that are large enough to be kept, largest first; null for none.</param>
public sealed record SnapshotFolder(string Name, long Bytes, int Files, IReadOnlyList<SnapshotFolder>? Folders = null)
{
    /// <summary>The analysis could not look into it: its size says nothing, then or now.</summary>
    public bool Unread { get; init; }
}

/// <summary>
/// What one analysis of a drive leaves behind, so that a later one can say what grew: the sizes of its larger folders. No file
/// names, and nothing deeper than <see cref="MaxDepth"/> levels.
/// </summary>
/// <param name="Floor">Folders below this size are not listed.</param>
/// <param name="Free">Free space of the drive at that time; null when it was not known.</param>
public sealed record DriveSnapshot(int Format, DateTimeOffset Time, string Root, ScanReader Reader, long Floor, long? Free, SnapshotFolder Tree)
{
    public const int CurrentFormat = 1;
    public const int MaxDepth = 6;

    /// <summary>The smallest folder kept, and how many: with more the smallest ones go and <see cref="Floor"/> rises.</summary>
    public const long MinFloor = 10L << 20;
    public const int MaxFolders = 5000;

    public static DriveSnapshot Of(DiskTree tree, DateTimeOffset time, long? free, int maxFolders = MaxFolders, long minFloor = MinFloor)
    {
        // Largest first in every folder, so a walk ends at the first child that is too small.
        var sizes = new List<long>();
        Collect(tree.Root, 0);
        var floor = minFloor;
        if (sizes.Count > maxFolders)
        {
            sizes.Sort();
            floor = sizes[^maxFolders];
        }
        return new DriveSnapshot(CurrentFormat, time, tree.RootPath, tree.Reader, floor, free, Build(tree.Root, 0));

        void Collect(int folder, int depth)
        {
            if (depth == MaxDepth) return;
            for (var k = 0; k < tree.ChildCount(folder); k++)
            {
                var c = tree.Child(folder, k);
                if (tree.Size(c) < minFloor) break;
                if (!tree.IsFolder(c)) continue;
                sizes.Add(tree.Size(c));
                Collect(c, depth + 1);
            }
        }

        SnapshotFolder Build(int folder, int depth)
        {
            List<SnapshotFolder>? inside = null;
            if (depth < MaxDepth)
                for (var k = 0; k < tree.ChildCount(folder); k++)
                {
                    var c = tree.Child(folder, k);
                    if (!tree.IsFolder(c) || (tree.Flags(c) & EntryFlags.ReparsePoint) != 0) continue;
                    // One that could not be read is kept at any size: read the next time, it would look like it grew from nothing.
                    if (tree.Size(c) < floor && (tree.Flags(c) & EntryFlags.Unreadable) == 0) continue;
                    (inside ??= []).Add(Build(c, depth + 1));
                }
            return new SnapshotFolder(folder == tree.Root ? "" : tree.Name(folder), tree.Size(folder), tree.Files(folder), inside)
            {
                Unread = (tree.Flags(folder) & EntryFlags.Unreadable) != 0,
            };
        }
    }
}

/// <summary>A stored analysis in the list to choose from; its content is read only when it is compared.</summary>
public sealed record SnapshotFile(string Path, DateTimeOffset Time);

/// <summary>
/// The stored analyses, one file each under "storage" in the data folder, by volume serial number (a drive letter can move to
/// another disk). Folder names are personal, so there are few and the user can delete them all: at most
/// <see cref="Keep"/> per drive and none older than <see cref="MaxAge"/>. Nothing here throws: a comparison is a convenience.
/// </summary>
/// <param name="secure">Elevated: the files belong to Administrators like the history, and one that does not is not read.</param>
/// <param name="volumeOf">The volume serial number of a drive root; null when it has none. Tests give their own.</param>
public sealed class SnapshotStore(string folder, bool secure, Func<string, uint?>? volumeOf = null, Func<DateTimeOffset>? now = null)
{
    public const int Keep = 6;
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(400);

    /// <summary>Far above what <see cref="DriveSnapshot.MaxFolders"/> folders take: a larger file is not one of these.</summary>
    private const long MaxFileBytes = 20L << 20;

    private const string TimeFormat = "yyyyMMdd-HHmmss";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Func<string, uint?> _volumeOf = volumeOf ?? Volumes.SerialNumber;

    private DateTimeOffset Now => now?.Invoke() ?? DateTimeOffset.Now;

    /// <summary>The stored analyses of the drive, newest first.</summary>
    public IReadOnlyList<SnapshotFile> List(string root) => _volumeOf(root) is { } volume ? Files(volume) : [];

    /// <summary>Any drive has a stored analysis.</summary>
    public bool Any() => Files(null).Count > 0;

    private List<SnapshotFile> Files(uint? volume)
    {
        try
        {
            if (!Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder, (volume is { } v ? $"{v:X8}" : "????????") + "-*.json")
                .Select(f => (File: f, Time: TimeOf(f))).Where(f => f.Time is not null)
                .Select(f => new SnapshotFile(f.File, f.Time!.Value)).OrderByDescending(f => f.Time).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("storage", $"stored analyses not listed: {ex.Message}");
            return [];
        }
    }

    private static DateTimeOffset? TimeOf(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Length == 9 + TimeFormat.Length && DateTime.TryParseExact(name[9..], TimeFormat, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var utc)
            ? new DateTimeOffset(utc, TimeSpan.Zero).ToLocalTime() : null;
    }

    /// <summary>The stored analysis; null when it is missing, damaged, from a newer version or not this app's.</summary>
    public DriveSnapshot? Read(SnapshotFile file)
    {
        try
        {
            var info = new FileInfo(file.Path);
            if (!info.Exists || info.Length > MaxFileBytes) return null;
            if (secure && !SecureFolder.IsOwnedByAdmins(file.Path))
            {
                Log.Warn("storage", $"{file.Path} is not owned by Administrators or SYSTEM, so it is not read");
                return null;
            }
            var snapshot = JsonSerializer.Deserialize<DriveSnapshot>(File.ReadAllText(file.Path), Json);
            return snapshot is { Format: DriveSnapshot.CurrentFormat, Tree: not null, Root: not null } && Complete(snapshot.Tree, 0) ? snapshot : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException)
        {
            Log.Warn("storage", $"stored analysis not readable: {ex.Message}");
            return null;
        }
    }

    // The nullable annotations are checked for properties, not inside lists.
    private static bool Complete(SnapshotFolder f, int depth) =>
        f is { Name: not null } && depth <= DriveSnapshot.MaxDepth && (f.Folders is null || f.Folders.All(c => c is not null && Complete(c, depth + 1)));

    /// <summary>Stores an analysis and thins out the drive's older ones. False (logged) when that was not possible.</summary>
    public bool Save(DriveSnapshot snapshot)
    {
        if (_volumeOf(snapshot.Root) is not { } volume) return false;
        try
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $"{volume:X8}-{snapshot.Time.UtcDateTime.ToString(TimeFormat, System.Globalization.CultureInfo.InvariantCulture)}.json");
            DurableFile.WriteAllText(file, JsonSerializer.Serialize(snapshot, Json), Secure);
            foreach (var old in Surplus(Files(volume), Now)) File.Delete(old.Path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warn("storage", $"analysis not stored: {ex.Message}");
            return false;
        }
    }

    private void Secure(string file)
    {
        if (secure && !SecureFolder.IsOwnedByAdmins(file)) SecureFolder.MakeOwnedByAdmins(file);
    }

    /// <summary>
    /// What goes: everything too old, then, as long as there are too many, the one whose neighbors in time lie closest
    /// together. So the newest and the oldest stay, and ten analyses of one evening do not push out the one from spring.
    /// </summary>
    internal static IReadOnlyList<SnapshotFile> Surplus(IReadOnlyList<SnapshotFile> newestFirst, DateTimeOffset now)
    {
        var gone = newestFirst.Where(f => now - f.Time > MaxAge).ToList();
        var kept = newestFirst.Except(gone).ToList();
        while (kept.Count > Keep)
        {
            var closest = Enumerable.Range(1, kept.Count - 2).MinBy(i => kept[i - 1].Time - kept[i + 1].Time);
            gone.Add(kept[closest]);
            kept.RemoveAt(closest);
        }
        return gone;
    }

    /// <summary>Deletes every stored analysis of every drive. False (logged) when one of them stayed.</summary>
    public bool DeleteAll()
    {
        var ok = true;
        foreach (var f in Files(null))
        {
            try
            {
                File.Delete(f.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("storage", $"{f.Path} not deleted: {ex.Message}");
                ok = false;
            }
        }
        return ok;
    }
}
