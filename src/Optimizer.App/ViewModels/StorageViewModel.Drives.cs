using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Storage;
using Optimizer.Core.Tools;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The drives the page starts with and their analyses. Each analyzed drive keeps its result until it is closed, analyzed again,
/// or the app ends, so two drives can be compared by going back and forth instead of reading each one again.
/// </summary>
public sealed partial class StorageViewModel
{
    /// <summary>
    /// What an analysis may not offer: protected roots (Windows, programs, game libraries of that PC scan) and kept
    /// folders (drive roots, profiles, Desktop and the like), read once per analysis and normalized once for the
    /// per-row check (<see cref="RecycleRules.CheckNormalized"/>). <see cref="Above"/>: a cloud folder or another reparse
    /// point at or above an analyzed folder, which holds every entry (<see cref="RecycleRules.CheckAbove"/>).
    /// </summary>
    private sealed record RecycleScope(IReadOnlyList<string> Protected, IReadOnlyCollection<string> Kept, string[] ProtectedNormalized,
        string[] KeptNormalized, RecycleBlock? Above);

    /// <summary>One analysis with all that was found out about it.</summary>
    private sealed class Analysis(string root, DiskTree tree, RecycleScope rules, DateTimeOffset at)
    {
        public string Root { get; } = root;
        public DiskTree Tree { get; } = tree;
        public RecycleScope Rules { get; } = rules;
        public DateTimeOffset At { get; } = at;

        /// <summary>
        /// The path checks of the tree, by path and kind. They read the disk (long names, folder attributes), so a file list
        /// runs them on a worker thread before its rows are added (<see cref="RowsBuilt"/>), and the lists built again after a
        /// removal or a language switch find them here. Touched on the UI thread only; the move checks every item again anyway.
        /// </summary>
        public Dictionary<(string Path, bool Folder), RecycleBlock?> Blocks { get; } = new();

        /// <summary>The duplicates and, for each of their paths, its entry in the tree.</summary>
        public IReadOnlyList<DuplicateGroup> Groups { get; set; } = [];
        public Dictionary<string, int> GroupEntries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Searched { get; set; }

        /// <summary>Free space of the drive when it was read; null for a folder, or when Windows did not say.</summary>
        public long? Free { get; set; }

        /// <summary>The earlier analyses of this drive that can be compared with it, newest first.</summary>
        public IReadOnlyList<(SnapshotFile File, DriveSnapshot Content)> Earlier { get; set; } = [];

        /// <summary>There are earlier ones, all read in another way (<see cref="StorageGrowth.Comparable"/>).</summary>
        public bool OnlyOtherReader { get; set; }

        /// <summary>It was stored for a later comparison.</summary>
        public bool Kept { get; set; }

        /// <summary>The earlier analysis the last tab compares with; null for none.</summary>
        public SnapshotFile? ComparedWith { get; set; }
    }

    /// <summary>The analyses by drive root.</summary>
    private readonly Dictionary<string, Analysis> _results = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The one the tabs show; null: the drives show.</summary>
    private Analysis? _shown;

    private IReadOnlyList<DuplicateGroup> Groups => _shown?.Groups ?? [];

    /// <summary>
    /// How many files and folders the kept analyses hold together; above that the oldest one goes, never the open one or the
    /// newest. An entry takes about 100 bytes, most of it the name: three million are some 300 MB.
    /// </summary>
    internal int MaxEntries { get; init; } = 3_000_000;

    /// <summary>The fixed drives; tests give their own.</summary>
    internal Func<IReadOnlyList<DriveRow>> ListDrives { get; init; } = ReadDrives;

    internal Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.Now;

    /// <summary>The drives as the page shows them before a result.</summary>
    public ObservableCollection<DriveTile> Tiles { get; } = [];

    /// <summary>More than one drive: two tiles side by side, and all can be analyzed in one go.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffersAll))]
    private bool _hasSeveralDrives;

    /// <summary>The drives show, and there are several.</summary>
    public bool OffersAll => HasSeveralDrives && NoResult;

    /// <summary>"Analyzed today at 14:05. Files may have changed since." beside a result.</summary>
    [ObservableProperty] private string? _analyzedText;

    /// <summary>
    /// An analysis that was started for one drive now shows. The page moves the focus from the button that started it (which is
    /// gone) to the first folder.
    /// </summary>
    public event EventHandler? AnalysisShown;

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>In or below the Windows.old of the system drive, which the Cleanup page can have removed.</summary>
    private static bool IsPreviousWindows(string path)
    {
        var folder = PreviousWindows.Folder(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        return Same(path, folder) || path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- the drives ----------------

    /// <summary>The tiles from the drive list and the analyses, in the current language.</summary>
    private void BuildTiles()
    {
        HasSeveralDrives = Drives.Count > 1;
        Tiles.Clear();
        foreach (var d in Drives)
        {
            var tile = new DriveTile(d, primary: Drives.Count == 1) { DiskText = DiskText(d.Root), IsReading = IsAnalyzing && Same(d.Root, AnalyzingRoot) };
            if (_results.GetValueOrDefault(d.Root) is { } r)
                tile.SetResult(AnalyzedLine(r), LargestLine(r.Tree), SinceLine(r));
            Tiles.Add(tile);
        }
        // Opened before the first PC scan was done: it knows the names of the disks.
        if (Owner.Profile is null) NameDisksAsync().Forget("disk names on the Storage page");
    }

    private async Task NameDisksAsync()
    {
        await Owner.ScanInProgress;
        foreach (var t in Tiles) t.DiskText ??= DiskText(t.Root);
    }

    /// <summary>"Samsung SSD 990 PRO 1TB (SSD, NVMe)"; null while no scan has named the disk, or when it is not certain which one it is.</summary>
    private string? DiskText(string root)
    {
        if (Owner.Profile?.Storage is not { } storage || storage.Volumes.FirstOrDefault(v => Same(v.Root, root)) is not { } volume || storage.DiskOf(volume) is not { } disk) return null;
        return Labels.Current.Value(Lang, Optimizer.Core.Findings.FactValues.Disk(disk.FriendlyName, disk.MediaType, disk.BusType));
    }

    private string AnalyzedAt(Analysis r) => Loc.Instance.Format("Storage_AnalyzedAt", VisitText.When(r.At.LocalDateTime, Now().LocalDateTime));

    private string AnalyzedLine(Analysis r)
    {
        var files = r.Tree.Files(r.Tree.Root);
        return Loc.Instance.Format(files == 1 ? "Storage_TileAnalyzedOne" : "Storage_TileAnalyzed", VisitText.When(r.At.LocalDateTime, Now().LocalDateTime), CleanupViewModel.Size(r.Tree.Size(r.Tree.Root)), files);
    }

    /// <summary>"Largest folders: Users 320 GB, Games 120 GB, Windows 40 GB"; null for a drive without folders.</summary>
    private static string? LargestLine(DiskTree tree)
    {
        var folders = Enumerable.Range(0, tree.ChildCount(tree.Root)).Select(k => tree.Child(tree.Root, k))
            .Where(c => tree.IsFolder(c) && (tree.Flags(c) & EntryFlags.ReparsePoint) == 0 && tree.Size(c) > 0).Take(3).ToList();
        return folders.Count == 0 ? null : Loc.Instance.Format("Storage_TileLargest", string.Join(", ", folders.Select(c => $"{tree.Name(c)} {CleanupViewModel.Size(tree.Size(c))}")));
    }

    /// <summary>"The files take 38 GB more than on December 3"; null without an earlier analysis or when hardly anything changed.</summary>
    private string? SinceLine(Analysis r)
    {
        if (DefaultEarlier(r) is not { } earlier) return null;
        var change = r.Tree.Size(r.Tree.Root) - earlier.Content.Tree.Bytes;
        return Math.Abs(change) < StorageGrowth.MinChange ? null
            : Loc.Instance.Format(change > 0 ? "Storage_TileMore" : "Storage_TileLess", CleanupViewModel.Size(Math.Abs(change)), VisitText.Day(earlier.File.Time.LocalDateTime, Now().LocalDateTime));
    }

    private static long? FreeSpaceOf(string root)
    {
        try
        {
            return new DriveInfo(root).TotalFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    // ---------------- analyzing ----------------

    /// <summary>The drive of the picker, again.</summary>
    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private Task AnalyzeAsync() => SelectedDrive is { } drive ? AnalyzeRootsAsync([drive.Root], drives: true) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private Task AnalyzeDriveAsync(DriveTile tile)
    {
        SelectedDrive = tile.Drive;
        return AnalyzeAsync();
    }

    /// <summary>Every drive, one after the other (two at once would only slow a hard disk down), with one Stop for all.</summary>
    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private Task AnalyzeAllAsync() => AnalyzeRootsAsync(Drives.Select(d => d.Root).ToList(), drives: true);

    /// <summary>Analyzes a folder instead of a drive (the --storage-scan developer switch and tests).</summary>
    public Task AnalyzeFolderAsync(string folder) => AnalyzeRootsAsync([folder], drives: false);

    /// <param name="drives">
    /// Drives of the list: the result is kept with its drive, and one alone shows when the picker still has that drive (the drive
    /// list can be read again meanwhile). Several stay on their tiles.
    /// </param>
    private async Task AnalyzeRootsAsync(IReadOnlyList<string> roots, bool drives)
    {
        // One analysis at a time; not while duplicates are hashed from the tree it would replace or files are recycled.
        if (!CanAnalyze || roots.Count == 0) return;
        // Game folders come from the PC scan; without it they could be offered for deletion.
        if (Owner.Profile?.Software is not { } software)
        {
            Owner.ShowResult(Loc.Instance["Storage_WaitForScan"], InfoBarSeverity.Warning);
            return;
        }
        using var stop = new CancellationTokenSource();
        var failed = new List<string>();
        var done = 0;
        IsAnalyzing = true;
        try
        {
            for (var i = 0; i < roots.Count; i++)
            {
                var root = roots[i];
                Reading(root);
                var title = roots.Count == 1 ? Loc.Instance["Work_StorageScan"] : Loc.Instance.Format("Work_StorageScanOf", root.TrimEnd('\\'), i + 1, roots.Count);
                Analysis result;
                try
                {
                    // Only reads: no change gate, but the banner (with Stop) like every long run. The result before stays until
                    // the new one is complete, so a stopped analysis leaves the page as it was.
                    using var work = Owner.Runner.Work.Begin(title, stop);
                    result = await AnalyzeOneAsync(root, drives, software, work, stop.Token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The page stays usable with the result before (a root that vanished, a reader that failed), and the other drives are read.
                    Log.Error("storage", "analysis failed", ex);
                    failed.Add(roots.Count == 1 ? ex.Message : $"{root.TrimEnd('\\')} {ex.Message}");
                    continue;
                }
                done++;
                if (drives && !Drives.Any(d => Same(d.Root, root)))
                {
                    Log.Info("storage", "analysis dropped, the drive is gone");
                    continue;
                }
                if (drives) Keep(result);
                if (roots.Count > 1 || (drives && !Same(SelectedDrive?.Root, root)))
                {
                    // Analyzed again behind its open result: that shows the new one.
                    if (_shown is { } old && Same(old.Root, root)) Show(result);
                    BuildTiles();
                    continue;
                }
                Show(result);
                BuildTiles();
                // Nothing else says that it is done: the banner closes and the page shows other things.
                Announcer.Say(Loc.Instance.Format("Storage_Finished", ResultText));
                AnalysisShown?.Invoke(this, EventArgs.Empty);
            }
            if (failed.Count > 0) Owner.ShowResult(Loc.Instance.Format("Result_Error", string.Join("\n", failed)), InfoBarSeverity.Error);
            else if (roots.Count > 1) Owner.ShowResult(Loc.Instance.Format("Storage_AllFinished", done), InfoBarSeverity.Success);
        }
        catch (OperationCanceledException)
        {
            Owner.ShowResult(Loc.Instance["Storage_Stopped"]);
        }
        finally
        {
            Reading(null);
            IsAnalyzing = false;
        }
    }

    private void Reading(string? root)
    {
        AnalyzingRoot = root;
        foreach (var t in Tiles) t.IsReading = Same(t.Root, root);
    }

    private async Task<Analysis> AnalyzeOneAsync(string root, bool drive, SoftwareInfo software, WorkProgress.Scope work, CancellationToken stop)
    {
        // Read for every analysis: a scan since the page opened may have found a new library, a profile may be new.
        var session = services;
        var rules = await Task.Run(() =>
        {
            var protectedRoots = StorageAnalyzer.ProtectedRoots(software.GameLibraryPaths.Concat(software.OtherGameFolders));
            // The signed-in user's folders too, not only those of the account the app runs as (the tests pass no services).
            var kept = RecycleRules.KeptFolders(session?.SessionKnownFolders());
            return new RecycleScope(protectedRoots, kept, RecycleRules.NormalizeAll(protectedRoots), RecycleRules.NormalizeAll(kept),
                RecycleRules.CheckAbove(root));
        }, CancellationToken.None);
        var progress = new Progress<ScanProgress>(p => work.Report(p.Percent, Loc.Instance.Format("Storage_Progress", p.Files, CleanupViewModel.Size(p.Bytes))));
        var tree = await _scan(root, progress, stop);
        Log.Info("storage", "analysis done", new { reader = tree.Reader.ToString(), files = tree.Files(tree.Root), lost = tree.Lost, ms = (long)tree.Elapsed.TotalMilliseconds });
        var result = new Analysis(root, tree, rules, Now());
        // IsAnalyzing still holds everything off that would change the tree.
        if (drive) await Task.Run(() => FindEarlierAndStore(result), CancellationToken.None);
        return result;
    }

    /// <summary>The result of a drive, instead of its last one. With too much in memory the oldest of the others go.</summary>
    private void Keep(Analysis result)
    {
        _results[result.Root] = result;
        foreach (var old in _results.Values.Where(r => !ReferenceEquals(r, result) && !ReferenceEquals(r, _shown)).OrderBy(r => r.At).ToList())
        {
            if (_results.Values.Sum(r => (long)r.Tree.Count) <= MaxEntries) return;
            Log.Info("storage", $"the analysis of {old.Root} is dropped to save memory");
            _results.Remove(old.Root);
        }
    }

    // ---------------- between the drives and a result ----------------

    private bool CanShow(DriveTile? tile) => !IsBusy && !IsWorking;

    [RelayCommand(CanExecute = nameof(CanShow))]
    private void ShowDrive(DriveTile tile)
    {
        if (_results.GetValueOrDefault(tile.Root) is not { } result) return;
        SelectedDrive = tile.Drive;
        Show(result);
        AnalysisShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Back to the drives; the result stays with its drive.</summary>
    [RelayCommand]
    private void ShowDrives()
    {
        Show(null);
        BuildTiles();
    }

    /// <summary>Lets go of an analysis: the one of a tile, or without one that is shown.</summary>
    [RelayCommand(CanExecute = nameof(CanShow))]
    private void CloseResult(DriveTile? tile)
    {
        if ((tile?.Root ?? _shown?.Root) is not { } root) return;
        _results.Remove(root);
        if (Same(_shown?.Root, root)) Show(null);
        BuildTiles();
    }

    /// <summary>Another result, or none: every list drawn from the one before goes, and the open tab builds its rows again.</summary>
    private void Show(Analysis? result)
    {
        _shown = result;
        Tree = result?.Tree;
        ResultText = result is null ? null : Summary(result.Tree);
        AnalyzedText = result is null ? null : AnalyzedAt(result);
        Duplicates.Clear();
        DuplicatesSearched = result?.Searched == true;
        DuplicatesText = null;
        if (DuplicatesSearched) ShowDuplicates();
        RefreshFromTree(keepTypes: false);
    }
}
