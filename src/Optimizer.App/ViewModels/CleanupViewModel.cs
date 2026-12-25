using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

// ---------------- Cleanup ----------------

public sealed partial class CleanupRow(CleanupCategory category, string lang) : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;

    public CleanupCategory Category { get; } = category;
    public string Title { get; } = Labels.Current.Get(lang, category.Id);
    public string? Warning { get; } = category.WarningKey is { } k ? Labels.Current.Get(lang, k) : null;

    [ObservableProperty] private bool _selected = category.DefaultSelected;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HelpText))]
    private string _sizeText = "";

    /// <summary>What a screen reader adds to the check box's name: the size and the warning ("removed for good").</summary>
    public string HelpText => string.Join(" ", new[] { SizeText.Length > 0 ? SizeText.TrimEnd('.') + "." : "", Warning ?? "" }.Where(x => x.Length > 0));
    [ObservableProperty] private long _bytes;

    /// <summary>Its size as a share of the largest category's, 0 to 1, for the bar beside it (after <see cref="CleanupViewModel"/> sorted the rows).</summary>
    [ObservableProperty] private double _share;

    /// <summary>
    /// Where the user can look before ticking it: the Recycle Bin and the previous Windows hold files of their own. Null for
    /// the other categories, which hold only what programs wrote.
    /// </summary>
    public string? LookText { get; } = category.Id == CleanupEngine.RecycleBinId ? Loc.Instance["Cleanup_LookBin"]
        : category.RemovedByWindows ? Loc.Instance["Cleanup_LookPrevious"] : null;

    /// <summary>The last size reading (kept for a language switch, which builds the rows again).</summary>
    public CleanupScan? Scan { get; private set; }

    /// <summary>
    /// The exact folders (with the file pattern where only some files go, like thumbcache_*.db): the ones found on this
    /// PC once measured, every place the category looks before that or when none of them exists.
    /// </summary>
    [ObservableProperty]
    private string _foldersText = FoldersOf(category, category.Roots);

    public void SetScan(CleanupScan scan)
    {
        Scan = scan;
        Bytes = scan.Bytes;
        // "157 MB in 1,566 files", as on the Storage page. Windows.old: "about", what Windows frees can differ.
        SizeText = scan.Bytes == 0 && scan.Files == 0 ? Loc.Instance["Cleanup_Nothing"]
            : Category.RemovedByWindows ? Loc.Instance.Format("Cleanup_SizeAbout", CleanupViewModel.Size(scan.Bytes))
            : scan.Files == 1 ? Loc.Instance.Format("Cleanup_SizeOne", CleanupViewModel.Size(scan.Bytes))
            : Loc.Instance.Format("Cleanup_Size", CleanupViewModel.Size(scan.Bytes), scan.Files);
        IsEmpty = scan.Bytes == 0 && scan.Files == 0;
        FoldersText = FoldersOf(Category, scan.ExistingRoots.Count > 0 ? scan.ExistingRoots : Category.Roots);
    }

    private static string FoldersOf(CleanupCategory c, IEnumerable<string> roots) =>
        string.Join("\n", roots.Select(r => c.Pattern == "*" ? r : System.IO.Path.Combine(r, c.Pattern)));

    /// <summary>Nothing to clean in this category: its check box shows unticked and greyed out.</summary>
    [ObservableProperty] private bool _isEmpty;

    /// <summary>
    /// What the check box shows: an empty category has nothing to delete, so it shows unticked (and cannot be ticked)
    /// instead of ticked but greyed out. The choice itself stays for when the category fills up again.
    /// </summary>
    public bool Checked
    {
        get => Selected && !IsEmpty;
        set => Selected = value;
    }

    partial void OnSelectedChanged(bool value) => OnPropertyChanged(nameof(Checked));

    partial void OnIsEmptyChanged(bool value) => OnPropertyChanged(nameof(Checked));
}

public sealed partial class CleanupViewModel(IPageHost owner, AppServices services, IDialogs dialogs) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Cleanup];

    public ObservableCollection<CleanupRow> Rows { get; } = [];

    [ObservableProperty] private string _totalText = "";

    /// <summary>
    /// The folders of this PC, their sizes and the deleting; tests give their own, so none of them measures or cleans anything here.
    /// </summary>
    internal Func<IReadOnlyList<CleanupCategory>> ReadCategories { get; init; } = () => CleanupEngine.Categories(services.ProfilePath, services.UserSid);
    internal Func<CleanupCategory, CleanupScan> Scan { get; init; } = c => CleanupEngine.Scan(c);
    internal Func<CleanupCategory, CleanupResult> Clean { get; init; } = c => CleanupEngine.Clean(c);

    /// <summary>Has Windows remove the previous installation in this folder (<see cref="PreviousWindows.Remove"/>).</summary>
    internal Func<string, PreviousWindowsOutcome> RemovePrevious { get; init; } = folder =>
        PreviousWindows.Remove(services.Context.Registry, services.Context.Processes, folder, PreviousWindows.OnOtherDrives(folder));

    public static string Size(long bytes) => Optimizer.Core.Platform.ByteSize.Format(bytes);

    protected override async Task LoadAsync()
    {
        var elsewhere = ReadElsewhereAsync();
        await ReadSystemDriveAsync();
        // The categories look up folders (and the Windows folder's size), so off the UI thread like the sizes.
        var categories = await Task.Run(ReadCategories);
        var rows = BuildRows(categories);
        // The folders are measured side by side; each row shows its size as soon as it is known.
        await Task.WhenAll(rows.Select(async row => row.SetScan(await Task.Run(() => Scan(row.Category)))));
        SortBySize();
        UpdateTotal();
        UpdateEmptyText();
        await elsewhere;
    }

    /// <summary>
    /// Opening the page: the first time it reads the sizes. Later it counts the Recycle Bin again: files go there all the time,
    /// from Storage and Installed programs too, and a bin that was empty then could not be ticked.
    /// </summary>
    public async Task OpenAsync()
    {
        var load = EnsureLoadedAsync();
        var loaded = load.IsCompleted;
        await load;
        if (loaded) await CountAgainAsync(Rows.Where(r => r.Category.Id == CleanupEngine.RecycleBinId).ToList());
    }

    private async Task CountAgainAsync(IReadOnlyList<CleanupRow> rows)
    {
        await Task.WhenAll(rows.Select(async row => row.SetScan(await Task.Run(() => Scan(row.Category)))));
        SortBySize();
        UpdateTotal();
        UpdateEmptyText();
    }

    // A language switch builds the rows again with the sizes already measured.
    protected override Task RelabelAsync()
    {
        if (Rows.Count == 0 || Rows.Any(r => r.Scan is null)) return LoadAsync();
        var scans = Rows.Select(r => r.Scan!).ToList();
        var rows = BuildRows(Rows.Select(r => r.Category).ToList());
        for (var i = 0; i < rows.Count; i++) rows[i].SetScan(scans[i]);
        SortBySize();
        RelabelSpace();
        UpdateTotal();
        UpdateEmptyText();
        return Task.CompletedTask;
    }

    /// <summary>"Nothing to clean in: Windows Update downloads, Windows error reports": the empty categories in one line.</summary>
    [ObservableProperty] private string? _emptyText;

    /// <summary>Once every size is known: the biggest categories first (moved, not rebuilt, so ticks stay as they are).</summary>
    private void SortBySize()
    {
        var ordered = Rows.OrderByDescending(r => r.Bytes).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var at = Rows.IndexOf(ordered[i]);
            if (at != i) Rows.Move(at, i);
            ordered[i].Share = ordered[0].Bytes > 0 ? (double)ordered[i].Bytes / ordered[0].Bytes : 0;
        }
    }

    private void UpdateEmptyText()
    {
        var empty = Rows.Where(r => r.IsEmpty).Select(r => r.Title).ToList();
        EmptyText = empty.Count == 0 ? null : Loc.Instance.Format("Cleanup_EmptyList", string.Join(", ", empty));
    }

    /// <summary>New rows in the current language; a row the user ticked or cleared keeps that choice (also after cleaning).</summary>
    private List<CleanupRow> BuildRows(IReadOnlyList<CleanupCategory> categories)
    {
        var lang = Lang;
        var selected = Rows.GroupBy(r => r.Category.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Selected, StringComparer.Ordinal);
        Rows.Clear();
        foreach (var c in categories)
            Rows.Add(new CleanupRow(c, lang) { Selected = selected.TryGetValue(c.Id, out var on) ? on : c.DefaultSelected });
        return Rows.ToList();
    }

    /// <summary>The total of the ticked categories, and whether Clean selected has anything to do (after every change of either).</summary>
    private void UpdateTotal()
    {
        TotalText = Loc.Instance.Format("Cleanup_Total", Size(Rows.Where(r => r.Selected).Sum(r => r.Bytes)), Size(Rows.Sum(r => r.Bytes)));
        UpdateGoal();
        CleanCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(NeedsATick));
    }

    [RelayCommand]
    private void SelectionChanged()
    {
        UpdateTotal();
        // The new total shows beside the Clean button, out of the way of the boxes: say it.
        Announcer.Say(string.Join(" ", new[] { TotalText + ".", GoalText }.Where(t => t is not null)));
    }

    /// <summary>Something with a size is ticked: otherwise the button is off beside "Selected: 0 KB", which says why.</summary>
    private bool CanClean() => Rows.Any(r => r.Selected && r.Bytes > 0);

    /// <summary>Why it is off, when a tick would turn it on. With nothing to clean at all, or no size known yet, the page says so itself.</summary>
    public bool NeedsATick => !CanClean() && Rows.Any(r => r.Bytes > 0);

    /// <summary>
    /// What the confirmation lists: each category with its size, then the folders it empties, whatever the technical
    /// details switch shows on the page (Settings promises them in every confirmation). An empty line between categories.
    /// </summary>
    internal static string ConfirmList(IEnumerable<CleanupRow> rows) =>
        string.Join("\n\n", rows.Select(r => $"{r.Title}: {Size(r.Bytes)}\n{r.FoldersText}"));

    /// <summary>
    /// The question before deleting. The Recycle Bin and the previous Windows hold what the user made: they come first, with
    /// how much of it is in there, and the sentence that no document or picture is touched is said only without them.
    /// </summary>
    internal static string ConfirmText(IReadOnlyList<CleanupRow> rows)
    {
        var l = Loc.Instance;
        var list = ConfirmList(rows);
        var bin = rows.FirstOrDefault(r => r.Category.Id == CleanupEngine.RecycleBinId);
        var previous = rows.FirstOrDefault(r => r.Category.RemovedByWindows);
        if (bin is null && previous is null) return l.Format("Cleanup_ConfirmText", list);
        var parts = new List<string>();
        if (bin?.Scan is { } inBin)
            parts.Add(l.Format("Cleanup_ConfirmBin", (inBin.Files, inBin.Media) switch
            {
                (1, 0) => l["Cleanup_BinOne"],
                (1, _) => l["Cleanup_BinOneMedia"],
                (var n, 0) => l.Format("Cleanup_BinFiles", n),
                (var n, 1) => l.Format("Cleanup_BinFilesOneMedia", n),
                var (n, media) => l.Format("Cleanup_BinFilesMedia", n, media),
            }));
        if (previous is not null)
        {
            parts.Add(l["Cleanup_ConfirmPrevious"]);
            if (previous.Scan?.OwnFiles is > 0 and var own) parts.Add(own == 1 ? l["Cleanup_ConfirmPreviousOwnOne"] : l.Format("Cleanup_ConfirmPreviousOwn", own));
        }
        parts.Add(l["Cleanup_ConfirmRest"]);
        parts.Add(list);
        return string.Join("\n\n", parts);
    }

    /// <summary>What to say about the previous Windows when it is still there; null when it is gone.</summary>
    private static string? PreviousNote(PreviousWindowsOutcome outcome) => outcome switch
    {
        PreviousWindowsOutcome.StillThere => Loc.Instance["Cleanup_PreviousStillThere"],
        PreviousWindowsOutcome.NotAvailable => Loc.Instance["Cleanup_PreviousNotAvailable"],
        PreviousWindowsOutcome.OtherDrive => Loc.Instance["Cleanup_PreviousOtherDrive"],
        _ => null,
    };

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        if (RefusedAsBusy()) return;
        // What the user made is gone for good afterwards, so the question names what is there now, not when the page was read.
        var own = Rows.Where(r => r.Selected && (r.Category.Id == CleanupEngine.RecycleBinId || r.Category.RemovedByWindows)).ToList();
        if (own.Count > 0)
        {
            // The previous Windows takes a while to count.
            IsLoading = own.Exists(r => r.Category.RemovedByWindows);
            try
            {
                await CountAgainAsync(own);
            }
            finally
            {
                IsLoading = false;
            }
            if (RefusedAsBusy()) return;
        }
        // The previous Windows last: Disk Cleanup can take many minutes, and Stop before it leaves it alone.
        var selected = Rows.Where(r => r.Selected && r.Bytes > 0).OrderBy(r => r.Category.RemovedByWindows).ToList();
        if (selected.Count == 0)
        {
            Announcer.Say(TotalText);
            return;
        }
        if (!dialogs.Ask(Loc.Instance["Cleanup_ConfirmTitle"], ConfirmText(selected), Loc.Instance["Cleanup_Clean"])) return;
        long freed = 0;
        var skipped = 0;
        string? note = null;
        var cleaned = new List<string>();
        // Stop ends it after the category that runs.
        using var stop = new CancellationTokenSource();
        await RunWorkAsync("cleanup", Loc.Instance["Work_Cleanup"], async work =>
        {
            foreach (var (r, i) in selected.Select((r, i) => (r, i)))
            {
                if (stop.IsCancellationRequested) break;
                work.Step(i, selected.Count, r.Title);
                if (r.Category.RemovedByWindows)
                {
                    var (outcome, left) = await Task.Run(() =>
                    {
                        var end = RemovePrevious(r.Category.Roots[0]);
                        return (end, end == PreviousWindowsOutcome.StillThere ? Scan(r.Category).Bytes : end == PreviousWindowsOutcome.Removed ? 0 : r.Bytes);
                    });
                    note = PreviousNote(outcome);
                    if (left >= r.Bytes) continue;
                    freed += r.Bytes - left;
                    cleaned.Add(r.Category.Id);
                    continue;
                }
                var result = await Task.Run(() => Clean(r.Category));
                freed += result.FreedBytes;
                skipped += result.Skipped;
                cleaned.Add(r.Category.Id);
            }
            if (cleaned.Count > 0) await Task.Run(() => services.History.CleanedUp(freed, cleaned));
            // Nothing else was cleaned: only why the previous Windows is still there.
            var done = cleaned.Count > 0 || note is null ? Loc.Instance.Format("Cleanup_Done", Size(freed), skipped) : null;
            Owner.ShowResult(string.Join(" ", new[] { done, note }.Where(t => t is not null)),
                note is null ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
        }, stop);
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ComponentCleanupAsync()
    {
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance["Cleanup_ComponentTitle"], Durations.WithServicingSentence(Loc.Instance["Cleanup_ComponentText"]), Loc.Instance["Cleanup_RunClean"])) return;
        await RunWorkAsync("component store cleanup", async () =>
        {
            var (code, output) = await Task.Run(() => CleanupEngine.ComponentStoreCleanup(services.Context.Processes));
            if (code == 0) await Task.Run(() => services.History.CleanedUp(null, OtherAreas.ComponentStore));
            ShowToolResult(code, output, "Cleanup_ComponentDone");
        }, duration: Durations.Servicing);
    }

    /// <summary>In the result bar and by name, as the main cleanup reports; a failure with the tool's last line, or its exit code.</summary>
    private void ShowToolResult(int code, string output, string doneKey)
    {
        if (code == 0) Owner.ShowResult(Loc.Instance[doneKey], Wpf.Ui.Controls.InfoBarSeverity.Success);
        else
            Owner.ShowResult(Loc.Instance.Format("Result_Error", output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? code.ToString()),
                Wpf.Ui.Controls.InfoBarSeverity.Error);
    }

    [RelayCommand]
    private async Task DeliveryOptimizationCleanupAsync()
    {
        // Like every other cleanup: what is deleted is said once before it happens.
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance["Cleanup_DoTitle"], Loc.Instance["Cleanup_DoHint"], Loc.Instance["Cleanup_RunClean"])) return;
        await RunWorkAsync("delivery optimization cleanup", async () =>
        {
            var (code, output) = await Task.Run(() => CleanupEngine.DeliveryOptimizationCleanup(services.Context.Processes));
            if (code == 0) await Task.Run(() => services.History.CleanedUp(null, OtherAreas.DeliveryOptimization));
            ShowToolResult(code, output, "Cleanup_DoDone");
        });
    }
}
