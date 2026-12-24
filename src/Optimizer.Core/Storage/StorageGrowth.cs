namespace Optimizer.Core.Storage;

public enum GrowthKind
{
    /// <summary>The folder was there before, and its size changed.</summary>
    Changed,
    /// <summary>Not in the earlier list: new, or below its <see cref="DriveSnapshot.Floor"/> then.</summary>
    New,
    /// <summary>In the earlier list and no longer on the drive.</summary>
    Gone,
    /// <summary>What a folder changed by beyond the rows below it: files directly in it and many small changes.</summary>
    Rest,
}

/// <param name="Path">From the drive root ("Users\me\Videos"); empty for the root itself (only as <see cref="GrowthKind.Rest"/>).</param>
/// <param name="Entry">The folder in the new tree; -1 when it is gone.</param>
/// <param name="Before">Its size then; 0 for a new one, although it can have been a little under the floor.</param>
public sealed record GrowthRow(string Path, int Entry, long Before, long Now, long Change, GrowthKind Kind);

/// <summary>
/// What changed on a drive since a stored analysis, as folders that do not overlap: the deepest one that explains a change, not
/// every folder above it as well. The rows add up to the change of the whole drive, less what is too small to show.
/// </summary>
public static class StorageGrowth
{
    /// <summary>A smaller change is no row.</summary>
    public const long MinChange = 100L << 20;

    /// <summary>
    /// Two analyses can be compared when they read the same drive the same way: the file table sees what a folder walk may not
    /// open, and the difference would look like growth.
    /// </summary>
    public static bool Comparable(DriveSnapshot before, DiskTree now) =>
        before.Reader == now.Reader && before.Root.Equals(now.RootPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>The rows, largest growth first and largest loss last.</summary>
    public static IReadOnlyList<GrowthRow> Compare(DriveSnapshot before, DiskTree now, long minChange = MinChange)
    {
        var rows = Walk(before.Tree, now.Root, "", 0).Rows;
        return rows.OrderByDescending(r => r.Change).ToList();

        // The rows below a folder, and how much of its change needs no further row (they explain it, or nobody can tell).
        (List<GrowthRow> Rows, long Explained) Walk(SnapshotFolder then, int entry, string path, int depth)
        {
            var rows = new List<GrowthRow>();
            var change = now.Size(entry) - then.Bytes;
            long explained = 0;
            if (depth < DriveSnapshot.MaxDepth)
            {
                // By assignment: a folder with case-sensitive names can hold two that differ only in that.
                var old = new Dictionary<string, SnapshotFolder>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in then.Folders ?? []) old[f.Name] = f;
                for (var k = 0; k < now.ChildCount(entry); k++)
                {
                    var c = now.Child(entry, k);
                    if (!now.IsFolder(c) || (now.Flags(c) & EntryFlags.ReparsePoint) != 0) continue;
                    var childPath = path.Length == 0 ? now.Name(c) : path + "\\" + now.Name(c);
                    if (old.Remove(now.Name(c), out var was))
                    {
                        if (was.Unread || (now.Flags(c) & EntryFlags.Unreadable) != 0)
                        {
                            explained += now.Size(c) - was.Bytes;
                            continue;
                        }
                        var below = Walk(was, c, childPath, depth + 1);
                        rows.AddRange(below.Rows);
                        explained += below.Explained;
                    }
                    // With a floor near this size the folder may only have crossed it: that stays in the rest.
                    else if (now.Size(c) >= Math.Max(minChange, 2 * before.Floor))
                    {
                        rows.Add(new GrowthRow(childPath, c, 0, now.Size(c), now.Size(c), GrowthKind.New));
                        explained += now.Size(c);
                    }
                }
                foreach (var gone in old.Values.Where(f => !f.Unread && f.Bytes >= minChange))
                {
                    rows.Add(new GrowthRow(path.Length == 0 ? gone.Name : path + "\\" + gone.Name, -1, gone.Bytes, 0, -gone.Bytes, GrowthKind.Gone));
                    explained -= gone.Bytes;
                }
            }
            var rest = change - explained;
            var whole = new GrowthRow(path, entry, then.Bytes, now.Size(entry), change, GrowthKind.Changed);
            // Many folders in it changed a little each: one row for the folder says more than all of theirs.
            if (path.Length > 0 && rows.Count > 4 && Math.Abs(change) >= minChange && rows.All(r => Math.Sign(r.Change) == Math.Sign(change))
                && rows.Max(r => Math.Abs(r.Change)) * 5 < Math.Abs(change))
                return ([whole], change);
            if (Math.Abs(rest) < minChange) return (rows, explained);
            rows.Add(rows.Count == 0 && path.Length > 0 && explained == 0 ? whole : whole with { Change = rest, Kind = GrowthKind.Rest });
            return (rows, change);
        }
    }
}
