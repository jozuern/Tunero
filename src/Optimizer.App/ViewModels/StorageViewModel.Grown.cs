using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Storage;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// "What grew": the open analysis against an earlier one of the same drive. A full drive always shows the same large folders;
/// the question of a second visit is which of them took the space since.
/// </summary>
public sealed partial class StorageViewModel
{
    /// <summary>More rows than this are no answer; the smaller changes are counted.</summary>
    private const int MaxGrown = 100;

    /// <summary>The kept analyses; the tests pass no services, or their own store.</summary>
    internal SnapshotStore? Snapshots { get; init; } = services?.Snapshots;

    /// <summary>Off for runs of a developer switch: their analyses are not the user's.</summary>
    internal bool KeepAnalyses { get; init; } = true;

    public ObservableCollection<GrownRow> Grown { get; } = [];

    /// <summary>The totals of both analyses, or why there is nothing to compare.</summary>
    [ObservableProperty] private string? _grownText;

    /// <summary>"Smaller changes that are not listed: 12"; null for none.</summary>
    [ObservableProperty] private string? _grownMoreText;

    /// <summary>The earlier analyses to compare with, newest first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEarlier))]
    private IReadOnlyList<FilterOption> _earlierAnalyses = [];

    public bool HasEarlier => EarlierAnalyses.Count > 0;

    /// <summary>Something is kept that can be deleted.</summary>
    [ObservableProperty] private bool _hasKept;

    private bool _grownFilled;

    /// <summary>What the last tab says about itself: what is compared and what is kept.</summary>
    public string GrownHint => Loc.Instance.Format("Storage_GrownHint", SnapshotStore.Keep);

    /// <summary>The analysis to compare with, by its file. The box writes null while its options change: that is no choice.</summary>
    public string? EarlierChoice
    {
        get => _shown?.ComparedWith?.Path;
        set
        {
            if (value is null || _shown is not { } shown || value == EarlierChoice || shown.Earlier.FirstOrDefault(e => e.File.Path == value).File is not { } file) return;
            shown.ComparedWith = file;
            FillGrown();
            Announcer.Say(GrownText);
        }
    }

    /// <summary>Reads what the drive's earlier analyses found, then stores this one. On a worker thread.</summary>
    private void FindEarlierAndStore(Analysis result)
    {
        result.Free = FreeSpaceOf(result.Root);
        if (Snapshots is not { } store) return;
        // A cloned disk carries the volume number of the original: the letter has to be the same too.
        var all = store.List(result.Root).Select(f => (File: f, Content: store.Read(f)!)).Where(e => e.Content is not null && Same(e.Content.Root, result.Root)).ToList();
        result.Earlier = all.Where(e => StorageGrowth.Comparable(e.Content, result.Tree)).ToList();
        result.OnlyOtherReader = all.Count > 0 && result.Earlier.Count == 0;
        result.ComparedWith = DefaultEarlier(result)?.File;
        result.Kept = KeepAnalyses && store.Save(DriveSnapshot.Of(result.Tree, result.At, result.Free));
    }

    /// <summary>
    /// The newest one from an earlier day: twice in one evening the question is still what grew since the last time. Else the
    /// newest one.
    /// </summary>
    private static (SnapshotFile File, DriveSnapshot Content)? DefaultEarlier(Analysis result)
    {
        if (result.Earlier.Count == 0) return null;
        var before = result.Earlier.Where(e => e.File.Time.LocalDateTime.Date < result.At.LocalDateTime.Date).ToList();
        return before.Count > 0 ? before[0] : result.Earlier[0];
    }

    /// <summary>The developer switch --storage-since: compares the open result with another folder as if that were its earlier state.</summary>
    public async Task CompareWithFolderAsync(string folder)
    {
        if (_shown is not { } shown) return;
        var earlier = await _scan(folder, null, CancellationToken.None);
        var file = new SnapshotFile(folder, shown.At.AddDays(-70));
        shown.Earlier = [(file, DriveSnapshot.Of(earlier, file.Time, null, minFloor: 1) with { Root = shown.Root, Reader = shown.Tree.Reader })];
        shown.ComparedWith = file;
        ResetGrown();
        FillTab();
    }

    private void ResetGrown()
    {
        _grownFilled = false;
        Grown.Clear();
        GrownText = null;
        GrownMoreText = null;
        EarlierAnalyses = [];
    }

    private void FillGrown()
    {
        ResetGrown();
        if (_shown is not { } shown) return;
        _grownFilled = true;
        var l = Loc.Instance;
        OnPropertyChanged(nameof(GrownHint));
        HasKept = Snapshots?.Any() == true;
        EarlierAnalyses = shown.Earlier.Select(e => new FilterOption(e.File.Path, e.File.Time.LocalDateTime.ToString("g", CultureInfo.CurrentCulture))).ToList();
        OnPropertyChanged(nameof(EarlierChoice));
        var drive = shown.Root.TrimEnd('\\');
        if (shown.Earlier.FirstOrDefault(e => e.File == shown.ComparedWith) is not { Content: { } before } earlier)
        {
            GrownText = shown.OnlyOtherReader ? l.Format("Storage_GrownOtherReader", drive) : shown.Kept ? l.Format("Storage_GrownFirst", drive) : l["Storage_GrownNotKept"];
            return;
        }
        var tree = shown.Tree;
        var change = tree.Size(tree.Root) - before.Tree.Bytes;
        var when = VisitText.When(earlier.File.Time.LocalDateTime, Now().LocalDateTime);
        GrownText = Math.Abs(change) < StorageGrowth.MinChange ? l.Format("Storage_GrownSame", when)
            : l.Format(change > 0 ? "Storage_GrownSumMore" : "Storage_GrownSumLess", CleanupViewModel.Size(Math.Abs(change)), when);
        if (before.Free is { } then && shown.Free is { } now) GrownText += " " + l.Format("Storage_GrownFree", CleanupViewModel.Size(then), CleanupViewModel.Size(now));

        var all = StorageGrowth.Compare(before, tree);
        var largest = all.OrderByDescending(r => Math.Abs(r.Change)).Take(MaxGrown).ToList();
        var most = largest.Count > 0 ? Math.Abs(largest[0].Change) : 1;
        foreach (var r in largest.OrderByDescending(r => r.Change)) Grown.Add(GrownRow.Of(r, shown.Root, before.Floor, (double)Math.Abs(r.Change) / most));
        GrownMoreText = all.Count > MaxGrown ? l.Format("Storage_GrownMoreRows", all.Count - MaxGrown)
            : all.Count == 0 ? l.Format("Storage_GrownNothing", CleanupViewModel.Size(StorageGrowth.MinChange)) : null;
    }

    /// <summary>Shows a grown folder where it can be looked into, opened or moved to the Recycle Bin.</summary>
    [RelayCommand]
    private void ShowGrown(GrownRow row)
    {
        if (Tree is not { } tree || row.Entry <= tree.Root) return;
        Tab = TabFolders;
        SelectedEntry = row.Entry;
        OpenFolder(row.Entry);
        AnalysisShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Deletes the kept analyses of every drive; the open one is no longer kept either.</summary>
    [RelayCommand]
    private async Task DeleteAnalysesAsync()
    {
        if (Snapshots is not { } store) return;
        if (!dialogs.Ask(Loc.Instance["Storage_ForgetTitle"], Loc.Instance["Storage_ForgetText"], Loc.Instance["Storage_ForgetButton"])) return;
        var ok = await Task.Run(store.DeleteAll);
        foreach (var r in _results.Values)
        {
            r.Earlier = [];
            r.ComparedWith = null;
            r.OnlyOtherReader = false;
            r.Kept = false;
        }
        FillGrown();
        BuildTiles();
        Owner.ShowResult(Loc.Instance[ok ? "Storage_ForgetDone" : "Storage_ForgetFailed"], ok ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }
}
