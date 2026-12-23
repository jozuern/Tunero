using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

// ---------------- Cleanup ----------------

public sealed partial class CleanupRow(Optimizer.Core.Cleanup.CleanupCategory category, string lang) : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;

    public Optimizer.Core.Cleanup.CleanupCategory Category { get; } = category;
    public string Title { get; } = Labels.Current.Get(lang, category.Id);
    public string? Warning { get; } = category.WarningKey is { } k ? Labels.Current.Get(lang, k) : null;

    [ObservableProperty] private bool _selected = category.DefaultSelected;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HelpText))]
    private string _sizeText = "";

    /// <summary>What a screen reader adds to the check box's name: the size and the warning ("removed for good").</summary>
    public string HelpText => string.Join(" ", new[] { SizeText.Length > 0 ? SizeText.TrimEnd('.') + "." : "", Warning ?? "" }.Where(x => x.Length > 0));
    [ObservableProperty] private long _bytes;

    /// <summary>The last size reading (kept for a language switch, which builds the rows again).</summary>
    public Optimizer.Core.Cleanup.CleanupScan? Scan { get; private set; }

    /// <summary>
    /// The exact folders (with the file pattern where only some files go, like thumbcache_*.db): the ones found on this
    /// PC once measured, every place the category looks before that or when none of them exists.
    /// </summary>
    [ObservableProperty]
    private string _foldersText = FoldersOf(category, category.Roots);

    public void SetScan(Optimizer.Core.Cleanup.CleanupScan scan)
    {
        Scan = scan;
        Bytes = scan.Bytes;
        // "157 MB in 1,566 files", as on the Storage page
        SizeText = scan.Bytes == 0 && scan.Files == 0 ? Loc.Instance["Cleanup_Nothing"]
            : scan.Files == 1 ? Loc.Instance.Format("Cleanup_SizeOne", CleanupViewModel.Size(scan.Bytes))
            : Loc.Instance.Format("Cleanup_Size", CleanupViewModel.Size(scan.Bytes), scan.Files);
        IsEmpty = scan.Bytes == 0 && scan.Files == 0;
        FoldersText = FoldersOf(Category, scan.ExistingRoots.Count > 0 ? scan.ExistingRoots : Category.Roots);
    }

    private static string FoldersOf(Optimizer.Core.Cleanup.CleanupCategory c, IEnumerable<string> roots) =>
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

    public static string Size(long bytes) => Optimizer.Core.Platform.ByteSize.Format(bytes);

    protected override async Task LoadAsync()
    {
        // The categories look up folders (and the Windows folder's size), so off the UI thread like the sizes.
        var profilePath = services.ProfilePath;
        var userSid = services.UserSid;
        var categories = await Task.Run(() => Optimizer.Core.Cleanup.CleanupEngine.Categories(profilePath, userSid));
        var rows = BuildRows(categories);
        // The folders are measured side by side; each row shows its size as soon as it is known.
        await Task.WhenAll(rows.Select(async row => row.SetScan(await Task.Run(() => Optimizer.Core.Cleanup.CleanupEngine.Scan(row.Category)))));
        UpdateTotal();
        UpdateEmptyText();
        SortBySize();
    }

    // A language switch builds the rows again with the sizes already measured.
    protected override Task RelabelAsync()
    {
        if (Rows.Count == 0 || Rows.Any(r => r.Scan is null)) return LoadAsync();
        var scans = Rows.Select(r => r.Scan!).ToList();
        var rows = BuildRows(Rows.Select(r => r.Category).ToList());
        for (var i = 0; i < rows.Count; i++) rows[i].SetScan(scans[i]);
        UpdateTotal();
        UpdateEmptyText();
        SortBySize();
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
        }
    }

    private void UpdateEmptyText()
    {
        var empty = Rows.Where(r => r.IsEmpty).Select(r => r.Title).ToList();
        EmptyText = empty.Count == 0 ? null : Loc.Instance.Format("Cleanup_EmptyList", string.Join(", ", empty));
    }

    /// <summary>New rows in the current language; a row the user ticked or cleared keeps that choice (also after cleaning).</summary>
    private List<CleanupRow> BuildRows(IReadOnlyList<Optimizer.Core.Cleanup.CleanupCategory> categories)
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
        TotalText = Loc.Instance.Format("Cleanup_Total", Size(Rows.Where(r => r.Selected).Sum(r => r.Bytes)));
        CleanCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void SelectionChanged()
    {
        UpdateTotal();
        // The new total shows beside the Clean button, out of the way of the boxes: say it.
        Announcer.Say(TotalText);
    }

    /// <summary>Something with a size is ticked: otherwise the button is off beside "Selected: 0 KB", which says why.</summary>
    private bool CanClean() => Rows.Any(r => r.Selected && r.Bytes > 0);

    /// <summary>
    /// What the confirmation lists: each category with its size, then the folders it empties, whatever the technical
    /// details switch shows on the page (Settings promises them in every confirmation). An empty line between categories.
    /// </summary>
    internal static string ConfirmList(IEnumerable<CleanupRow> rows) =>
        string.Join("\n\n", rows.Select(r => $"{r.Title}: {Size(r.Bytes)}\n{r.FoldersText}"));

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        var selected = Rows.Where(r => r.Selected && r.Bytes > 0).ToList();
        if (selected.Count == 0 || RefusedAsBusy()) return;
        var list = ConfirmList(selected);
        if (!dialogs.Ask(Loc.Instance["Cleanup_ConfirmTitle"], Loc.Instance.Format("Cleanup_ConfirmText", list), Loc.Instance["Cleanup_Clean"])) return;
        long freed = 0;
        var skipped = 0;
        var cleaned = new List<string>();
        // Stop ends it after the category that runs.
        using var stop = new CancellationTokenSource();
        await RunWorkAsync("cleanup", Loc.Instance["Work_Cleanup"], async work =>
        {
            foreach (var (r, i) in selected.Select((r, i) => (r, i)))
            {
                if (stop.IsCancellationRequested) break;
                work.Step(i, selected.Count, r.Title);
                var result = await Task.Run(() => Optimizer.Core.Cleanup.CleanupEngine.Clean(r.Category));
                freed += result.FreedBytes;
                skipped += result.Skipped;
                cleaned.Add(r.Category.Id);
            }
            if (cleaned.Count > 0) await Task.Run(() => services.History.CleanedUp(freed, cleaned));
            Owner.ShowResult(Loc.Instance.Format("Cleanup_Done", Size(freed), skipped), Wpf.Ui.Controls.InfoBarSeverity.Success);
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
            var (code, output) = await Task.Run(() => Optimizer.Core.Cleanup.CleanupEngine.ComponentStoreCleanup(services.Context.Processes));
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
            var (code, output) = await Task.Run(() => Optimizer.Core.Cleanup.CleanupEngine.DeliveryOptimizationCleanup(services.Context.Processes));
            if (code == 0) await Task.Run(() => services.History.CleanedUp(null, OtherAreas.DeliveryOptimization));
            ShowToolResult(code, output, "Cleanup_DoDone");
        });
    }
}
