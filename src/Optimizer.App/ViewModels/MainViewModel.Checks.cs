using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Findings;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The checks on the Overview: one line in the simple view ("50 of 58 checks are fine") that opens them, and in the full view one
/// bar per check, the counts as filters and the results they leave.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>So many results show before "Show all": the page stays about what there is to do.</summary>
    internal const int FirstChecks = 5;

    /// <summary>One bar per check, the problems first.</summary>
    [ObservableProperty] private IReadOnlyList<CheckBar> _checkBars = [];

    /// <summary>"50 of 58 checks are fine, 3 are worth a look."; also what a screen reader says for the row of bars.</summary>
    [ObservableProperty] private string _checksText = "";

    private const string AllChecks = "all";

    private static readonly CheckResult[] FilterOrder = [CheckResult.Problem, CheckResult.Note, CheckResult.Reading, CheckResult.Unread, CheckResult.Passed];

    /// <summary>All of them, or those with one result.</summary>
    public ChipRow CheckFilter => field ??= new ChipRow([AllChecks, .. FilterOrder.Select(KeyOf)], () =>
    {
        _allChecks = false;
        FillChecks();
    });

    private static string KeyOf(CheckResult result) => result.ToString();

    /// <summary>The results of the chosen filter, the first few or all of them.</summary>
    public ObservableCollection<FindingItemViewModel> Checks { get; } = [];

    /// <summary>"Show all 41", or "Show fewer"; null when all of them show anyway.</summary>
    [ObservableProperty] private string? _checksMoreText;

    private bool _allChecks;

    /// <summary>The first result chose where the filters stand.</summary>
    private bool _checksChosen;

    /// <summary>The simple view shows the checks after a click on its line.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChecks), nameof(ChecksLinkText))]
    private bool _checksOpen;

    public bool ShowsChecks => FullView || ChecksOpen;

    public string ChecksLinkText => Loc.Instance[ChecksOpen ? "Checks_Hide" : "Checks_ShowAll"];

    [RelayCommand]
    private void ToggleChecks()
    {
        ChecksOpen = !ChecksOpen;
        // They stand below the link, on most screens under the window's lower edge.
        if (ChecksOpen) Want(OverviewPlace.Checks);
    }

    [RelayCommand]
    private void ToggleAllChecks()
    {
        _allChecks = !_allChecks;
        FillChecks();
    }

    private void CountChecks()
    {
        var bars = Enum.GetValues<CheckResult>().SelectMany(r => Numbers.Of(r).Select(f => new CheckBar(f, r))).ToList();
        if (!bars.SequenceEqual(CheckBars)) CheckBars = bars;
        ChecksText = ChecksLine(Numbers);
        CheckFilter.Show(AllChecks, Loc.Instance["Checks_All"], Numbers.Checks);
        foreach (var result in FilterOrder) CheckFilter.Show(KeyOf(result), Loc.Instance[$"Checks_{result}"], Numbers.Of(result).Count, hideEmpty: true);
        OnPropertyChanged(nameof(ChecksLinkText));
        if (_checksChosen || Profile is null) return;
        // The problems stand in "To do" already: what is worth a look comes first here.
        _checksChosen = true;
        if (Numbers.Notes.Count > 0) CheckFilter.Key = KeyOf(CheckResult.Note);
    }

    /// <summary>How many checks are fine, and what is the matter with the others: only the last group is a problem, and "To do" names those.</summary>
    internal static string ChecksLine(OverviewNumbers numbers) => string.Join(", ", new[]
    {
        Loc.Instance.Format("Checks_Fine", numbers.Passed.Count, numbers.Checks),
        Part("Checks_PartNotes", numbers.Notes.Count), Part("Checks_PartReading", numbers.Reading.Count), Part("Checks_PartUnread", numbers.Unread.Count),
    }.OfType<string>()) + ".";

    private static string? Part(string key, int count) => count == 0 ? null : Loc.Instance.Format(key, count);

    /// <summary>The rows of the chosen filter. Passed checks have no row until somebody asks for them.</summary>
    private void FillChecks()
    {
        Checks.Clear();
        ChecksMoreText = null;
        if (Profile is null) return;
        var chosen = CheckFilter.Key == AllChecks ? FilterOrder.SelectMany(Numbers.Of).ToList() : Numbers.Of(Enum.Parse<CheckResult>(CheckFilter.Key));
        if (chosen.Count == 0 && CheckFilter.Key != AllChecks)
        {
            // Nothing is left of what was chosen (the last note is gone): all of them again, which fills the list.
            CheckFilter.Key = AllChecks;
            CountChecks();
            return;
        }
        var rows = RowsByKey();
        foreach (var f in _allChecks ? chosen : chosen.Take(FirstChecks)) Checks.Add(rows.GetValueOrDefault(FindingItemViewModel.KeyOf(f)) ?? ResultRow(f));
        if (chosen.Count > FirstChecks) ChecksMoreText = _allChecks ? Loc.Instance["Dash_NotesFewer"] : Loc.Instance.Format("Todo_ShowAll", chosen.Count);
    }

    /// <summary>The checks with one result (the search, --results); null: all of them.</summary>
    internal void ShowChecks(CheckResult? result)
    {
        ChecksOpen = _checksChosen = true;
        CheckFilter.Key = result is { } r ? KeyOf(r) : AllChecks;
        _allChecks = true;
        FillChecks();
    }

    /// <summary>A bar of the row: the details of its check.</summary>
    [RelayCommand]
    private void OpenCheck(CheckBar? bar)
    {
        if (bar is not null) OpenResult(bar.Finding);
    }
}
