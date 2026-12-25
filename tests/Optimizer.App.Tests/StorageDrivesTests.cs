using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Storage;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// The start of the Storage page with several drives, and what grew since an earlier analysis. The drives, their trees and
/// the clock are made up; the kept analyses go to the fixture's temp folder. No drive of this PC is read.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class StorageDrivesTests : IDisposable
{
    private const long Gb = 1L << 30;

    private readonly AppFixture _app = new();
    private readonly Dictionary<string, Func<DiskTree>> _content = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DriveRow> _drives = [new(@"C:\", 500 * Gb, 100 * Gb), new(@"D:\", 2000 * Gb, 30 * Gb), new(@"E:\", 1000 * Gb, 900 * Gb)];
    private readonly List<string> _read = [];
    private DateTimeOffset _now = new(2026, 12, 3, 16, 6, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 3, 16, 6, 0)));

    public StorageDrivesTests()
    {
        Fill(@"C:\", (@"Users\me\Videos\a.mkv", 40 * Gb), (@"Windows\b.dll", 20 * Gb), ("pagefile.sys", 9 * Gb));
        Fill(@"D:\", (@"Games\x.pak", 700 * Gb));
        Fill(@"E:\", ("note.txt", 1));
    }

    public void Dispose() => _app.Dispose();

    private void Fill(string root, params (string Path, long Bytes)[] files) => _content[root] = () => Tree(root, ScanReader.FileTable, files);

    private static DiskTree Tree(string root, ScanReader reader, params (string Path, long Bytes)[] files)
    {
        var b = new DiskTree.Builder(root);
        var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [""] = b.Root };
        int Folder(string path) => folders.TryGetValue(path, out var known) ? known
            : folders[path] = b.AddFolder(Folder(System.IO.Path.GetDirectoryName(path) ?? ""), System.IO.Path.GetFileName(path), default, EntryFlags.None);
        foreach (var (path, bytes) in files) b.AddFile(Folder(System.IO.Path.GetDirectoryName(path) ?? ""), System.IO.Path.GetFileName(path), bytes, default, EntryFlags.None);
        return b.Build(reader, TimeSpan.FromSeconds(2));
    }

    private StorageViewModel Page(bool keep = true, int maxEntries = 1000) => new(_app.Host, _app.Services, _app.Dialogs, (root, _, ct) =>
    {
        ct.ThrowIfCancellationRequested();
        _read.Add(root);
        return Task.FromResult(_content[root]());
    }, _ => throw new InvalidOperationException("nothing is recycled here"), appData: false)
    {
        ListDrives = () => _drives,
        Now = () => _now,
        Snapshots = new SnapshotStore(System.IO.Path.Combine(_app.Services.Store.Root, "storage"), secure: false, root => root[0], () => _now),
        KeepAnalyses = keep,
        MaxEntries = maxEntries,
    };

    private static DriveTile Tile(StorageViewModel page, string name) => page.Tiles.Single(t => t.Name == name);

    [Fact]
    public Task ThePageStartsWithTheDrives() => Run(async () =>
    {
        _app.Host.Profile = _app.Host.Profile! with
        {
            Storage = new StorageInfo([new PhysicalDisk(0, "Samsung SSD 990 PRO", DiskMedia.Ssd, DiskBus.Nvme, 600 * Gb, default, false)], [new Volume(@"C:\", "", 500 * Gb, 100 * Gb, 0, true)]),
        };
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.Empty(_read);
        Assert.Equal(["C:", "D:", "E:"], page.Tiles.Select(t => t.Name));
        Assert.Equal(["Samsung SSD 990 PRO (SSD, NVMe)", null, null], page.Tiles.Select(t => t.DiskText));
        // 30 of 2,000 GB free: almost full, as the check on the Overview says it.
        Assert.Equal([false, true, false], page.Tiles.Select(t => t.Drive.IsLow));
        Assert.All(page.Tiles, t => Assert.Equal((false, ControlAppearance.Secondary), (t.HasResult, t.AnalyzeAppearance)));
        Assert.True(page.OffersAll);

        // One drive: its button is the page's main one, and there is no "all".
        _drives.RemoveRange(1, 2);
        await page.ReloadAsync();
        Assert.False(page.OffersAll);
        Assert.Equal(ControlAppearance.Primary, Assert.Single(page.Tiles).AnalyzeAppearance);
    });

    /// <summary>The second drive does not throw the first one's analysis away: going back shows it again, unread.</summary>
    [Fact]
    public Task AnalysesStaySideBySide() => Run(async () =>
    {
        var page = Page();
        await page.EnsureLoadedAsync();
        var shown = 0;
        page.AnalysisShown += (_, _) => shown++;
        await page.AnalyzeDriveCommand.ExecuteAsync(Tile(page, "C:"));
        var first = page.Tree;
        Assert.NotNull(first);
        Assert.Equal((@"C:\", 1), (page.SelectedDrive?.Root, shown));
        Assert.Equal(Loc.Instance.Format("Storage_AnalyzedAt", Loc.Instance.Format("When_TodayAt", "4:06 PM")), page.AnalyzedText);

        page.ShowDrivesCommand.Execute(null);
        Assert.Null(page.Tree);
        Assert.True(page.OffersAll);
        Assert.True(Tile(page, "C:").HasResult);
        Assert.Equal(Loc.Instance.Format("Storage_TileLargest", $"Users {CleanupViewModel.Size(40 * Gb)}, Windows {CleanupViewModel.Size(20 * Gb)}"), Tile(page, "C:").LargestText);
        await page.AnalyzeDriveCommand.ExecuteAsync(Tile(page, "D:"));
        Assert.NotSame(first, page.Tree);

        // The picker beside a result: an analyzed drive shows its result, another one the drives.
        page.SelectedDrive = page.Drives[0];
        Assert.Same(first, page.Tree);
        page.SelectedDrive = page.Drives[2];
        Assert.Null(page.Tree);
        page.ShowDriveCommand.Execute(Tile(page, "D:"));
        Assert.Equal(@"D:\", page.Tree?.RootPath);
        Assert.Equal([@"C:\", @"D:\"], _read);

        // Closed from its tile: gone, and the open one stays open.
        page.CloseResultCommand.Execute(Tile(page, "C:"));
        Assert.False(Tile(page, "C:").HasResult);
        Assert.Equal(@"D:\", page.Tree?.RootPath);
        page.CloseResultCommand.Execute(null);
        Assert.Null(page.Tree);
        Assert.All(page.Tiles, t => Assert.False(t.HasResult));
    });

    /// <summary>All drives, one after the other: one that fails is named and does not end the rest, and the drives stay on screen.</summary>
    [Fact]
    public Task AllDrivesAreReadInOneGo() => Run(async () =>
    {
        _content[@"D:\"] = () => throw new System.IO.IOException("broken");
        var page = Page();
        await page.EnsureLoadedAsync();
        await page.AnalyzeAllCommand.ExecuteAsync(null);
        Assert.Equal([@"C:\", @"D:\", @"E:\"], _read);
        Assert.Null(page.Tree);
        Assert.Equal([true, false, true], page.Tiles.Select(t => t.HasResult));
        Assert.Equal((Loc.Instance.Format("Result_Error", "D: broken"), InfoBarSeverity.Error), Assert.Single(_app.Host.Results));
        Assert.Null(page.AnalyzingRoot);

        Fill(@"D:\", (@"Games\x.pak", 700 * Gb));
        _app.Host.Results.Clear();
        await page.AnalyzeAllCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance.Format("Storage_AllFinished", 3), InfoBarSeverity.Success), Assert.Single(_app.Host.Results));
        Assert.All(page.Tiles, t => Assert.True(t.HasResult));
    });

    /// <summary>Stop ends the whole row of drives and keeps what is done.</summary>
    [Fact]
    public Task OneStopEndsAllDrives() => Run(async () =>
    {
        _content[@"D:\"] = () => throw new OperationCanceledException();
        var page = Page();
        await page.EnsureLoadedAsync();
        await page.AnalyzeAllCommand.ExecuteAsync(null);
        Assert.Equal([@"C:\", @"D:\"], _read);
        Assert.Equal([true, false, false], page.Tiles.Select(t => t.HasResult));
        Assert.Equal(Loc.Instance["Storage_Stopped"], Assert.Single(_app.Host.Results).Text);
        Assert.True(page.CanAnalyze);
    });

    /// <summary>Too many entries in memory: the oldest analysis goes, never the newest or the open one.</summary>
    [Fact]
    public Task TheOldestAnalysisGoesWhenMemoryRunsLow() => Run(async () =>
    {
        // C: has 8 entries, D: 3, E: 2.
        var page = Page(maxEntries: 6);
        await page.EnsureLoadedAsync();
        await page.AnalyzeAllCommand.ExecuteAsync(null);
        Assert.Equal([false, true, true], page.Tiles.Select(t => t.HasResult));
    });

    /// <summary>
    /// The second visit: the folder that took the space is named, with its size then and now, and the button shows it in the
    /// folder list. The analysis of the same day does not hide the one from autumn.
    /// </summary>
    [Fact]
    public Task TheNextAnalysisSaysWhatGrew() => Run(async () =>
    {
        var autumn = _now;
        var page = Page();
        await page.EnsureLoadedAsync();
        await page.AnalyzeDriveCommand.ExecuteAsync(Tile(page, "C:"));
        page.Tab = StorageViewModel.TabGrown;
        Assert.Equal(Loc.Instance.Format("Storage_GrownFirst", "C:"), page.GrownText);
        Assert.False(page.HasEarlier);
        Assert.True(page.HasKept);
        Assert.Null(page.EarlierChoice);

        // Twenty days later, twice.
        Fill(@"C:\", (@"Users\me\Videos\a.mkv", 40 * Gb), (@"Users\me\Videos\OBS\b.mkv", 150 * Gb), (@"Windows\b.dll", 20 * Gb), ("pagefile.sys", 9 * Gb));
        _now = autumn.AddDays(20);
        await page.AnalyzeCommand.ExecuteAsync(null);
        _now = _now.AddHours(1);
        await page.AnalyzeCommand.ExecuteAsync(null);
        // The tab stays open and fills again.
        Assert.StartsWith(Loc.Instance.Format("Storage_GrownSumMore", CleanupViewModel.Size(150 * Gb), VisitText.When(autumn.LocalDateTime, _now.LocalDateTime)), page.GrownText);
        var row = Assert.Single(page.Grown);
        Assert.Equal(("OBS", @"C:\Users\me\Videos\OBS", true, true), (row.Name, row.Path, row.Grew, row.CanShow));
        Assert.Equal(Loc.Instance.Format("Storage_GrownNew", CleanupViewModel.Size(DriveSnapshot.MinFloor), CleanupViewModel.Size(150 * Gb)), row.Details);
        Assert.Equal(Loc.Instance.Format("Storage_GrownMore", CleanupViewModel.Size(150 * Gb)), row.ChangeText);
        Assert.Equal(2, page.EarlierAnalyses.Count);
        Assert.Equal(page.EarlierAnalyses[1].Key, page.EarlierChoice);

        // Compared with an hour ago: nothing.
        page.EarlierChoice = null;
        Assert.Single(page.Grown);
        page.EarlierChoice = page.EarlierAnalyses[0].Key;
        Assert.Empty(page.Grown);
        Assert.Equal(Loc.Instance.Format("Storage_GrownNothing", CleanupViewModel.Size(StorageGrowth.MinChange)), page.GrownMoreText);
        page.EarlierChoice = page.EarlierAnalyses[1].Key;

        page.ShowGrownCommand.Execute(page.Grown[0]);
        Assert.Equal((StorageViewModel.TabFolders, "OBS"), (page.Tab, page.SelectedRow?.Name));

        page.ShowDrivesCommand.Execute(null);
        Assert.Equal(Loc.Instance.Format("Storage_TileMore", CleanupViewModel.Size(150 * Gb), VisitText.Day(autumn.LocalDateTime, _now.LocalDateTime)), Tile(page, "C:").SinceText);
    });

    /// <summary>With and without administrator rights a drive is read in two ways, which do not see the same files.</summary>
    [Fact]
    public Task AnAnalysisReadAnotherWayIsNotCompared() => Run(async () =>
    {
        var page = Page();
        await page.EnsureLoadedAsync();
        await page.AnalyzeDriveCommand.ExecuteAsync(Tile(page, "D:"));
        _content[@"D:\"] = () => Tree(@"D:\", ScanReader.Folders, (@"Games\x.pak", 900 * Gb));
        await page.AnalyzeCommand.ExecuteAsync(null);
        page.Tab = StorageViewModel.TabGrown;
        Assert.Equal(Loc.Instance.Format("Storage_GrownOtherReader", "D:"), page.GrownText);
        Assert.Empty(page.Grown);
    });

    /// <summary>The kept analyses can be deleted where they are used; "no" keeps them.</summary>
    [Fact]
    public Task TheKeptAnalysesCanBeDeleted() => Run(async () =>
    {
        var page = Page();
        await page.EnsureLoadedAsync();
        await page.AnalyzeDriveCommand.ExecuteAsync(Tile(page, "C:"));
        page.Tab = StorageViewModel.TabGrown;
        _app.Dialogs.Answer = false;
        await page.DeleteAnalysesCommand.ExecuteAsync(null);
        Assert.True(page.HasKept);
        _app.Dialogs.Answer = true;
        await page.DeleteAnalysesCommand.ExecuteAsync(null);
        Assert.False(page.HasKept);
        Assert.Equal(Loc.Instance["Storage_GrownNotKept"], page.GrownText);
        Assert.Equal((Loc.Instance["Storage_ForgetDone"], InfoBarSeverity.Success), _app.Host.Results[^1]);
        // The result itself stays open.
        Assert.NotNull(page.Tree);
    });

    /// <summary>A run of a developer switch (screenshots) and a single folder leave nothing behind.</summary>
    [Fact]
    public Task OnlyTheUsersOwnAnalysesAreKept() => Run(async () =>
    {
        var page = Page(keep: false);
        await page.EnsureLoadedAsync();
        await page.AnalyzeDriveCommand.ExecuteAsync(Tile(page, "C:"));
        Assert.False(page.Snapshots!.Any());
        page = Page();
        await page.EnsureLoadedAsync();
        await page.AnalyzeFolderAsync(@"C:\");
        Assert.NotNull(page.Tree);
        Assert.False(page.Snapshots!.Any());
        page.Tab = StorageViewModel.TabGrown;
        Assert.Equal(Loc.Instance["Storage_GrownNotKept"], page.GrownText);
    });

    private static Task Run(Func<Task> test)
    {
        SingleThread.Run(test);
        return Task.CompletedTask;
    }
}
