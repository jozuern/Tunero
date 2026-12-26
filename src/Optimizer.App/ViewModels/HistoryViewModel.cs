using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Search;
using Optimizer.Core.Startup;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>One thing that happened, in the user's language.</summary>
public sealed record HistoryLine(string Text, bool Failed)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Text;
}

/// <summary>What was done in one go: when, by whom, and each thing.</summary>
public sealed partial class HistoryRunRow(string title, string? note, IReadOnlyList<HistoryLine> lines) : ObservableObject
{
    /// <summary>A longer run shows this many lines until it is opened.</summary>
    internal const int Folded = 6;

    public string Title { get; } = title;

    /// <summary>Who did it, when it was not the user in this window.</summary>
    public string? Note { get; } = note;
    public IReadOnlyList<HistoryLine> All { get; } = lines;

    public IReadOnlyList<HistoryLine> Lines => IsOpen || !IsLong ? All : All.Take(Folded).ToList();

    /// <summary>One line more would only be replaced by the button.</summary>
    public bool IsLong => All.Count > Folded + 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Lines), nameof(ToggleText), nameof(ToggleLabel))]
    private bool _isOpen;

    public string ToggleText => IsOpen ? Loc.Instance["Past_Less"] : Loc.Instance.Format("Past_All", All.Count);
    public string ToggleLabel => $"{ToggleText}, {Title}";

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    public override string ToString() => Title;
}

/// <summary>
/// The tab History of the Changes page: what Tunero did on this PC, the latest first (<see cref="HistoryRuns"/>), filtered by
/// date, kind and text, and saved as a list. Read when the tab opens.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    /// <summary>Two years of runs are more cards than a window lays out quickly: this many at a time.</summary>
    internal const int Step = 40;

    private readonly MainViewModel _window;
    private readonly AppServices _services;
    private readonly IDialogs _dialogs;
    private readonly WindowSystem _system;

    private IReadOnlyList<HistoryRecord> _records = [];
    private List<HistoryRun> _runs = [];
    private int _shown = Step;
    private bool _wasRead, _relabels;

    internal HistoryViewModel(MainViewModel window, AppServices services, IDialogs dialogs, WindowSystem system)
    {
        _window = window;
        _services = services;
        _dialogs = dialogs;
        _system = system;
        (Periods, Kinds) = (BuildPeriods(), BuildKinds());
        (_period, _kind) = (Periods[0], Kinds[0]);
    }

    public ObservableCollection<HistoryRunRow> Rows { get; } = [];

    /// <summary>The days back a filter goes; null: everything.</summary>
    public IReadOnlyList<FilterOption<int?>> Periods { get; private set; }

    /// <summary>What to list; null: everything that was done, without the scans, which would bury it.</summary>
    public IReadOnlyList<FilterOption<HistoryKind?>> Kinds { get; private set; }

    [ObservableProperty] private FilterOption<int?> _period;
    [ObservableProperty] private FilterOption<HistoryKind?> _kind;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isLoading;

    /// <summary>Nothing to list although nobody chose a filter: no records, or only scans, which the first choice leaves out.</summary>
    public bool IsEmpty => _wasRead && !IsLoading && Rows.Count == 0 && (_records.Count == 0 || Period.Value is null && Kind.Value is null && string.IsNullOrWhiteSpace(Search));
    public bool NoMatch => _wasRead && !IsLoading && Rows.Count == 0 && !IsEmpty;
    public bool HasMore => _runs.Count > _shown;
    public bool CanExport => Rows.Count > 0;

    private static IReadOnlyList<FilterOption<int?>> BuildPeriods() =>
        new int?[] { null, 1, 7, 30, 365 }.Select(d => new FilterOption<int?>(Loc.Instance[d is null ? "Past_AnyTime" : $"Past_Days{d}"], d)).ToList();

    private static IReadOnlyList<FilterOption<HistoryKind?>> BuildKinds() =>
        Enum.GetValues<HistoryKind>().OrderBy(k => k == HistoryKind.Scan).Select(k => (HistoryKind?)k).Prepend(null)
            .Select(k => new FilterOption<HistoryKind?>(Loc.Instance[k is null ? "Past_KindDone" : $"Past_Kind{k}"], k)).ToList();

    partial void OnPeriodChanged(FilterOption<int?> value) => Refilter(value);
    partial void OnKindChanged(FilterOption<HistoryKind?> value) => Refilter(value);
    partial void OnSearchChanged(string value) => Refilter(value);

    private void Refilter(object? value)
    {
        if (value is null || _relabels || !_wasRead) return;
        _shown = Step;
        Fill();
        _system.Say(NoMatch ? Loc.Instance["List_NoMatch"] : Loc.Instance.Format("Past_Count", _runs.Count));
    }

    internal async Task LoadAsync()
    {
        IsLoading = !_wasRead;
        try
        {
            var read = await Task.Run(_services.History.Read);
            if (!_preview) _records = read;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("history", $"not readable: {ex.Message}");
            _window.ShowResult(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
        }
        finally
        {
            (_wasRead, IsLoading) = (true, false);
        }
        Fill();
    }

    /// <summary>Developer aid for screenshots: these records instead of the ones on the disk.</summary>
    internal void Preview(IReadOnlyList<HistoryRecord> records)
    {
        (_preview, _records, _wasRead) = (true, records, true);
        Fill();
    }

    private bool _preview;

    /// <summary>The page opened or something changed: the tab reads again when it is in view, else when it opens.</summary>
    internal void Reread()
    {
        if (_window is { CurrentPage: Page.Changes, ChangesTab: ChangesViewModel.TabHistory }) LoadAsync().Forget("the history");
    }

    internal void Relabel()
    {
        var (days, kind) = (Period.Value, Kind.Value);
        (Periods, Kinds) = (BuildPeriods(), BuildKinds());
        _relabels = true;
        // The combo boxes take the new lists first and lose their selection with the old one, then get it back.
        OnPropertyChanged(nameof(Periods));
        OnPropertyChanged(nameof(Kinds));
        (Period, Kind) = (Periods.First(p => p.Value == days), Kinds.First(k => k.Value == kind));
        _relabels = false;
        if (_wasRead) Fill();
    }

    private void Fill()
    {
        var today = DateOnly.FromDateTime(_system.Now());
        IReadOnlySet<HistoryKind> kinds = Kind.Value is { } one ? new HashSet<HistoryKind> { one } : Enum.GetValues<HistoryKind>().Where(k => k != HistoryKind.Scan).ToHashSet();
        var filter = new HistoryFilter(From: Period.Value is { } days ? today.AddDays(1 - days) : null, Kinds: kinds);
        var words = SearchEngine.Normalize(Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lang = Loc.Instance.Language;
        _runs = HistoryRuns.From(_records.Where(r => Matches(r)), filter).ToList();
        Rows.Clear();
        foreach (var run in _runs.Take(_shown)) Rows.Add(Row(run, lang));
        foreach (var name in new[] { nameof(IsEmpty), nameof(NoMatch), nameof(HasMore), nameof(CanExport) }) OnPropertyChanged(name);

        bool Matches(HistoryRecord r)
        {
            if (words.Length == 0) return true;
            var text = SearchEngine.Normalize(HistoryText.Of(r, lang));
            return Array.TrueForAll(words, w => text.Contains(w, StringComparison.Ordinal));
        }
    }

    private HistoryRunRow Row(HistoryRun run, string lang) => new(
        VisitText.Capitalized(VisitText.When(run.Started.LocalDateTime, _system.Now())),
        string.Join(" ", new[] { HistoryText.Source(run.Source), HistoryText.Account(run.Account, _services.History.Account) }.OfType<string>()) is { Length: > 0 } note ? note : null,
        run.Records.Select(r => new HistoryLine(HistoryText.Of(r, lang), HistoryText.Failed(r))).ToList());

    [RelayCommand]
    private void ShowMore()
    {
        var lang = Loc.Instance.Language;
        foreach (var run in _runs.Skip(_shown).Take(Step)) Rows.Add(Row(run, lang));
        _shown += Step;
        OnPropertyChanged(nameof(HasMore));
    }

    /// <summary>Saves what the filters leave, also what is not shown yet, as a CSV file in the UI language.</summary>
    [RelayCommand]
    private async Task ExportAsync()
    {
        if (_runs.Count == 0) return;
        var name = $"Tunero-History-{Environment.MachineName}-{_system.Now():yyyy-MM-dd}.csv";
        if (_dialogs.PickSaveFile(name, Loc.Instance["Startup_ExportFileType"], ".csv") is not { } path) return;
        var lang = Loc.Instance.Language;
        var records = _runs.SelectMany(r => r.Records).ToList();
        var csv = HistoryText.Csv(records, lang, StartupExport.SeparatorFor(Loc.Regional));
        try
        {
            await Task.Run(() => SafeDelete.WriteReplacing(path, csv, byteOrderMark: true));
            _window.ShowResult(Loc.Instance.Format("Startup_Exported", records.Count, Path.GetFileName(path)), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _window.ShowResult(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
        }
    }
}
