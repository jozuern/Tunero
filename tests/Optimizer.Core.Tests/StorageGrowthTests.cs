using Optimizer.Core.Storage;

namespace Optimizer.Core.Tests;

/// <summary>What grew on a drive since a stored analysis. The trees are built in memory; the store writes to a temp folder.</summary>
public sealed class StorageGrowthTests : IDisposable
{
    private const long Gb = 1L << 30, Mb = 1L << 20;
    private static readonly DateTimeOffset Day = new(2026, 10, 12, 14, 5, 0, TimeSpan.Zero);

    private readonly string _root = TestFolders.Create("growth");

    public void Dispose() => TestFolders.Delete(_root);

    /// <summary>A tree from files with their sizes; the folders come from the paths.</summary>
    private static DiskTree Tree(params (string Path, long Bytes)[] files) => Tree(ScanReader.FileTable, [], files);

    private static DiskTree Tree(ScanReader reader, string[] unread, params (string Path, long Bytes)[] files)
    {
        var b = new DiskTree.Builder(@"C:\");
        var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [""] = b.Root };
        int Folder(string path)
        {
            if (folders.TryGetValue(path, out var known)) return known;
            var flags = unread.Contains(path) ? EntryFlags.Unreadable : EntryFlags.None;
            return folders[path] = b.AddFolder(Folder(Path.GetDirectoryName(path) ?? ""), Path.GetFileName(path), default, flags);
        }
        foreach (var u in unread) Folder(u);
        foreach (var (path, bytes) in files) b.AddFile(Folder(Path.GetDirectoryName(path) ?? ""), Path.GetFileName(path), bytes, default, EntryFlags.None);
        return b.Build(reader, TimeSpan.Zero);
    }

    private static List<(string Path, long Change, GrowthKind Kind)> Rows(DiskTree before, DiskTree now) =>
        StorageGrowth.Compare(DriveSnapshot.Of(before, Day, null), now).Select(r => (r.Path, r.Change, r.Kind)).ToList();

    /// <summary>The recording folder is named, not Users, the account and Videos above it as well.</summary>
    [Fact]
    public void TheDeepestFolderThatExplainsItIsNamed()
    {
        var before = Tree((@"Users\me\Videos\OBS\a.mkv", 10 * Gb), (@"Users\me\AppData\x.bin", 5 * Gb), (@"Windows\y.bin", 20 * Gb));
        var now = Tree((@"Users\me\Videos\OBS\a.mkv", 10 * Gb), (@"Users\me\Videos\OBS\b.mkv", 150 * Gb), (@"Users\me\AppData\x.bin", 5 * Gb), (@"Windows\y.bin", 20 * Gb));
        Assert.Equal([(@"Users\me\Videos\OBS", 150 * Gb, GrowthKind.Changed)], Rows(before, now));
        var row = Assert.Single(StorageGrowth.Compare(DriveSnapshot.Of(before, Day, null), now));
        Assert.Equal((10 * Gb, 160 * Gb), (row.Before, row.Now));
        Assert.Equal(@"C:\Users\me\Videos\OBS", now.FullPath(row.Entry));
    }

    /// <summary>A new folder is one row at its top, a deleted one too, and what lies beside them is a row of its own.</summary>
    [Fact]
    public void NewAndDeletedFoldersAndTheRest()
    {
        var before = Tree((@"Games\Old\data\a.pak", 40 * Gb), (@"Games\Keep\b.pak", 30 * Gb), (@"Games\readme.txt", 1));
        var now = Tree((@"Games\New\data\deep\c.pak", 80 * Gb), (@"Games\Keep\b.pak", 30 * Gb), (@"Games\setup.exe", 2 * Gb), ("pagefile.sys", 200 * Mb));
        Assert.Equal(
        [
            (@"Games\New", 80 * Gb, GrowthKind.New),
            ("Games", 2 * Gb - 1, GrowthKind.Rest),
            ("", 200 * Mb, GrowthKind.Rest),
            (@"Games\Old", -40 * Gb, GrowthKind.Gone),
        ], Rows(before, now));
    }

    /// <summary>One folder grew while another in the same place shrank: both show, although nothing changed in sum.</summary>
    [Fact]
    public void GrowthIsNotHiddenByALossBesideIt()
    {
        var before = Tree((@"Data\a\1", 50 * Gb), (@"Data\b\1", 50 * Gb));
        var now = Tree((@"Data\a\1", 80 * Gb), (@"Data\b\1", 20 * Gb));
        Assert.Equal([(@"Data\a", 30 * Gb, GrowthKind.Changed), (@"Data\b", -30 * Gb, GrowthKind.Changed)], Rows(before, now));
    }

    /// <summary>Forty shader folders that grew a little each read as their parent, whether each is large enough for a row or not.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(150)]
    public void ManySmallChangesAreTheirFolder(int megabytesEach)
    {
        (string, long)[] Files(long each) => [.. Enumerable.Range(0, 40).Select(i => ($@"Cache\{i:00}\x.bin", each)), (@"Other\y.bin", Gb)];
        var rows = Rows(Tree(Files(50 * Mb)), Tree(Files((50 + megabytesEach) * Mb)));
        Assert.Equal([("Cache", 40 * megabytesEach * Mb, GrowthKind.Changed)], rows);
    }

    /// <summary>Changes below 100 MB are no rows, and a drive on which nothing changed has none.</summary>
    [Fact]
    public void SmallChangesAreLeftOut()
    {
        var before = Tree((@"a\1", 5 * Gb), (@"b\1", 5 * Gb));
        Assert.Empty(Rows(before, before));
        Assert.Empty(Rows(before, Tree((@"a\1", 5 * Gb + 60 * Mb), (@"b\1", 5 * Gb), (@"c\1", 30 * Mb))));
    }

    /// <summary>A folder that could be read only one of the two times neither grew nor shrank: nobody knows.</summary>
    [Fact]
    public void AFolderThatCouldNotBeReadIsNoGrowth()
    {
        var closed = Tree(ScanReader.Folders, [@"Users\other"], (@"Users\me\1", 5 * Gb));
        var open = Tree(ScanReader.Folders, [], (@"Users\me\1", 5 * Gb), (@"Users\other\2", 90 * Gb));
        Assert.Empty(Rows(closed, open));
        Assert.Empty(Rows(open, closed));
    }

    [Fact]
    public void OnlyTheSameDriveReadTheSameWayIsCompared()
    {
        var table = DriveSnapshot.Of(Tree(("a", Gb)), Day, null);
        Assert.True(StorageGrowth.Comparable(table, Tree(("a", Gb))));
        Assert.False(StorageGrowth.Comparable(table, Tree(ScanReader.Folders, [], ("a", Gb))));
        Assert.False(StorageGrowth.Comparable(table with { Root = @"D:\" }, Tree(("a", Gb))));
    }

    /// <summary>Six levels, folders only, none below the floor; with too many of them the floor rises.</summary>
    [Fact]
    public void ASnapshotHoldsLargerFoldersOnly()
    {
        var tree = Tree((@"1\2\3\4\5\6\7\deep.bin", Gb), (@"small\x.bin", 5 * Mb), (@"big\movie.mkv", 3 * Gb), (@"middle\y.bin", 2 * Gb));
        var all = DriveSnapshot.Of(tree, Day, 7);
        Assert.Equal(["big", "middle", "1"], all.Tree.Folders!.Select(f => f.Name));
        Assert.Equal((DriveSnapshot.MinFloor, 7L, tree.Size(tree.Root), 4), (all.Floor, all.Free!.Value, all.Tree.Bytes, all.Tree.Files));
        var f = all.Tree.Folders![2];
        for (var level = 2; level <= 6; level++) f = Assert.Single(f.Folders!);
        Assert.Equal("6", f.Name);
        Assert.Null(f.Folders);
        Assert.Null(all.Tree.Folders![0].Folders);

        var two = DriveSnapshot.Of(tree, Day, null, maxFolders: 2);
        Assert.Equal(["big", "middle"], two.Tree.Folders!.Select(x => x.Name));
        Assert.True(two.Floor is > Gb and <= 2 * Gb);
    }

    // ---------------- the store ----------------

    private SnapshotStore Store(DateTimeOffset now) =>
        new(Path.Combine(_root, "storage"), secure: false, root => root.StartsWith('N') ? null : root[0], () => now);

    [Fact]
    public void StoredAnalysesComeBackPerDrive()
    {
        var tree = Tree((@"Users\Jürgen\Videos\a.mkv", 10 * Gb));
        var store = Store(Day);
        Assert.False(store.Any());
        Assert.Empty(store.List(@"C:\"));
        Assert.True(store.Save(DriveSnapshot.Of(tree, Day, 5 * Gb)));
        Assert.True(store.Save(DriveSnapshot.Of(tree, Day, null) with { Root = @"D:\" }));
        // A drive without a serial number is left out.
        Assert.False(store.Save(DriveSnapshot.Of(tree, Day, null) with { Root = @"N:\" }));

        var file = Assert.Single(store.List(@"C:\"));
        Assert.Equal(Day, file.Time);
        var read = Assert.IsType<DriveSnapshot>(store.Read(file));
        Assert.Equal((Day, @"C:\", ScanReader.FileTable, 5 * Gb), (read.Time, read.Root, read.Reader, read.Free!.Value));
        Assert.Equal("Jürgen", read.Tree.Folders![0].Folders![0].Name);
        Assert.Empty(StorageGrowth.Compare(read, tree));
        // The names of files are not in it.
        Assert.DoesNotContain("a.mkv", File.ReadAllText(file.Path));

        Assert.True(store.Any());
        Assert.True(store.DeleteAll());
        Assert.False(store.Any());
        Assert.Empty(store.List(@"D:\"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"format\":1}")]
    [InlineData("{\"format\":2,\"root\":\"C:\\\\\",\"tree\":{\"name\":\"\"}}")]
    [InlineData("{\"format\":1,\"root\":\"C:\\\\\",\"tree\":{\"name\":\"\",\"folders\":[null]}}")]
    public void ADamagedOrNewerFileIsNotCompared(string content)
    {
        var store = Store(Day);
        store.Save(DriveSnapshot.Of(Tree(("a", Gb)), Day, null));
        var file = Assert.Single(store.List(@"C:\"));
        File.WriteAllText(file.Path, content);
        Assert.Null(store.Read(file));
        File.Delete(file.Path);
        Assert.Null(store.Read(file));
    }

    /// <summary>Elevated, a file that does not belong to Administrators was planted by someone else.</summary>
    [Fact]
    public void AnElevatedRunReadsOnlyItsOwnFiles()
    {
        Store(Day).Save(DriveSnapshot.Of(Tree(("a", Gb)), Day, null));
        var secured = new SnapshotStore(Path.Combine(_root, "storage"), secure: true, root => root[0], () => Day);
        var file = Assert.Single(secured.List(@"C:\"));
        if (!Optimizer.Core.Backup.SecureFolder.IsOwnedByAdmins(file.Path)) Assert.Null(secured.Read(file));
    }

    /// <summary>Six stay: the newest, the oldest and a spread between them, so one evening of analyses does not push out the spring.</summary>
    [Fact]
    public void TheStoredAnalysesAreThinnedOut()
    {
        DateTimeOffset[] times = [Day, Day.AddMonths(2), .. Enumerable.Range(0, 8).Select(i => Day.AddMonths(4).AddMinutes(10 * i))];
        var last = times[^1];
        var store = Store(last);
        foreach (var t in times) store.Save(DriveSnapshot.Of(Tree(("a", Gb)), t, null));
        var kept = store.List(@"C:\").Select(f => f.Time).ToList();
        Assert.Equal(SnapshotStore.Keep, kept.Count);
        Assert.Equal(last, kept[0]);
        Assert.Contains(Day, kept);
        Assert.Contains(Day.AddMonths(2), kept);

        // More than about a year old: gone with the next analysis.
        Store(Day.AddDays(401)).Save(DriveSnapshot.Of(Tree(("a", Gb)), Day.AddDays(401), null));
        Assert.DoesNotContain(Day, Store(last).List(@"C:\").Select(f => f.Time));
    }
}
