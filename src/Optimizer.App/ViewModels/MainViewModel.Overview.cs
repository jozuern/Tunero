using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Stability;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The Overview: what is wrong, what to do now, whether it worked and what is new. Every count on the page and the badge
/// in the navigation come from one <see cref="OverviewNumbers"/>.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>So many notes show before "Show all": the page stays about what can be improved.</summary>
    internal const int FirstNotes = 3;

    internal OverviewNumbers Numbers { get; private set; } = OverviewNumbers.None;

    /// <summary>Another page or the search leads to a part of the Overview.</summary>
    public event EventHandler<OverviewPlace>? OverviewWanted;

    // The verdict card

    /// <summary>One bar per check, the problems first.</summary>
    [ObservableProperty] private IReadOnlyList<CheckBar> _checkBars = [];

    /// <summary>The counts over the lists; each shows only its results. They stay the same objects, so the focused one keeps the focus.</summary>
    public IReadOnlyList<ResultChip> Chips => field ??=
    [
        new(CheckResult.Problem, SymbolRegular.Warning16, StatusIcons.BrushKey("Problem"), "Dash_ChipProblems", ChipToggled),
        new(CheckResult.Note, SymbolRegular.Info16, StatusIcons.BrushKey("Info"), "Dash_ChipNotes", ChipToggled),
        new(CheckResult.Reading, SymbolRegular.Clock16, "TextFillColorSecondaryBrush", "Dash_ChipReading", ChipToggled),
        new(CheckResult.Unread, SymbolRegular.QuestionCircle16, "TextFillColorSecondaryBrush", "Dash_ChipUnread", ChipToggled),
        new(CheckResult.Passed, SymbolRegular.CheckmarkCircle16, StatusIcons.BrushKey("Ok"), "Dash_ChipPassed", ChipToggled),
    ];

    /// <summary>What a screen reader says for the row of bars: the counts.</summary>
    [ObservableProperty] private string _checksText = "";

    /// <summary>"Readiness for Gaming", over the number.</summary>
    [ObservableProperty] private string _readinessFor = "";

    /// <summary>The page's one primary action; null when there is nothing to do.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActions))]
    private string? _primaryText;

    /// <summary>The primary action is "Scan again", after a first scan that failed: the page's header leaves out its own.</summary>
    public bool PrimaryScans => _primary == PrimaryKind.Scan;

    /// <summary>The verdict card has a button: also "Scan again" after a failed first scan, when there is no result yet.</summary>
    public bool HasActions => HasScore || PrimaryText is not null;

    [ObservableProperty] private SymbolRegular _primaryIcon = SymbolRegular.Checkmark20;

    private enum PrimaryKind { None, Apply, FirstStep, Scan }

    private PrimaryKind _primary;

    /// <summary>A failed scan with an earlier result: the page says that the results are the ones from before.</summary>
    public string? ScanFailedNote => HasScore && ScanFailed ? Loc.Instance["Dash_VerdictFailedOld"] : null;

    /// <summary>The first scan, or one the user asked for: the card says what it reads. Not the quick rescan after a change.</summary>
    public bool ShowsScanProgress => IsScanning && !_state.IsRefresh;

    // The lists

    /// <summary>The problems no line of the checklist stands for.</summary>
    public ObservableCollection<FindingItemViewModel> OwnSteps { get; } = [];

    /// <summary>The notes that show: the first three, or all.</summary>
    public ObservableCollection<FindingItemViewModel> Notes { get; } = [];
    public ObservableCollection<FindingItemViewModel> Unread { get; } = [];

    /// <summary>With a count chosen: exactly its results, in place of the lists.</summary>
    public ObservableCollection<FindingItemViewModel> Filtered { get; } = [];

    [ObservableProperty] private bool _showAllNotes;
    [ObservableProperty] private string? _notesMoreText;
    [ObservableProperty] private bool _showUnread;
    [ObservableProperty] private string _unreadText = "";

    /// <summary>The count that is chosen; null: the whole page.</summary>
    [ObservableProperty] private CheckResult? _shownResult;
    [ObservableProperty] private string _shownResultText = "";

    /// <summary>Nothing is filtered and there is a result: the lists show.</summary>
    public bool ShowsLists => ShownResult is null && Profile is not null;

    /// <summary>The section with the checklist: something to apply, or lines that need a decision of their own.</summary>
    [ObservableProperty] private bool _hasChecklist;

    /// <summary>The problems a line of the plan solves, for the line's reason and its details.</summary>
    private readonly Dictionary<RecommendationLine, Finding> _solvedByLine = [];

    // Below the lists

    [ObservableProperty] private ResultCard? _resultCard;
    [ObservableProperty] private SinceCard? _since;
    [ObservableProperty] private NewsCard? _news;
    public ObservableCollection<FactTile> Tiles { get; } = [];

    private void CountResults()
    {
        var hidden = ProfileView.HiddenProblems(_state.Usage, IgnoredResults.Without(_state.Findings, _state.IgnoredKeys()));
        Numbers = new OverviewNumbers(_state.ProfiledFindings, _state.Plan, _state.Profiled, f => FixFor(f) is not null, hidden);
        Score = Numbers.Score;
        // The navigation shows the number the sentence says.
        OverviewBadge = Numbers.Improvements > 0 ? Numbers.Improvements.ToString() : null;
        var bars = Enum.GetValues<CheckResult>().SelectMany(r => Numbers.Of(r).Select(f => new CheckBar(f, r))).ToList();
        if (!bars.SequenceEqual(CheckBars)) CheckBars = bars;
        foreach (var chip in Chips)
        {
            chip.Count = Numbers.Of(chip.Result).Count;
            chip.Relabel();
        }
        ChecksText = string.Join(", ", Chips.Where(c => c.HasAny).Select(c => c.Text));
        // Nothing is left of what was chosen (the last problem is solved): the whole page again.
        if (ShownResult is { } shown && Numbers.Of(shown).Count == 0) ShownResult = null;
    }

    /// <summary>The parts of the page that take their rows from <see cref="Findings"/>.</summary>
    private void BuildGroups()
    {
        var rows = RowsByKey();
        Show(OwnSteps, Numbers.OwnSteps);
        Show(Notes, ShowAllNotes ? Numbers.Notes : Numbers.Notes.Take(FirstNotes));
        Show(Unread, Numbers.Unread);
        NotesMoreText = Numbers.Notes.Count <= FirstNotes ? null
            : ShowAllNotes ? Loc.Instance["Dash_NotesFewer"] : Loc.Instance.Format("Dash_NotesAll", Numbers.Notes.Count);
        UnreadText = Loc.Instance.Format("Dash_Unread", Numbers.Unread.Count);
        FillFiltered();

        void Show(ObservableCollection<FindingItemViewModel> target, IEnumerable<Finding> findings)
        {
            target.Clear();
            foreach (var f in findings) target.Add(rows.GetValueOrDefault(FindingItemViewModel.KeyOf(f)) ?? ResultRow(f));
        }
    }

    /// <summary>One row per result, whatever list it shows in: the open details mark it everywhere.</summary>
    private Dictionary<string, FindingItemViewModel> RowsByKey()
    {
        var rows = new Dictionary<string, FindingItemViewModel>(StringComparer.Ordinal);
        foreach (var row in Findings) rows.TryAdd(row.Key, row);
        return rows;
    }

    private void FillFiltered()
    {
        Filtered.Clear();
        if (ShownResult is not { } shown) return;
        ShownResultText = Loc.Instance.Format("Dash_ShownOnly", Chips.First(c => c.Result == shown).Text);
        var rows = RowsByKey();
        // Passed checks have no row until somebody asks for them.
        foreach (var f in Numbers.Of(shown)) Filtered.Add(rows.GetValueOrDefault(FindingItemViewModel.KeyOf(f)) ?? ResultRow(f));
    }

    private FindingItemViewModel ResultRow(Finding f) =>
        new(f, Loc.Instance.Language, FixFor(f), _state.Usage.Goal, _stepFacts) { ShownAgainText = ShownAgain(f) };

    private void ChipToggled(ResultChip chip)
    {
        if (chip.IsOn) ShownResult = chip.Result;
        else if (ShownResult == chip.Result) ShownResult = null;
    }

    partial void OnShownResultChanged(CheckResult? value)
    {
        foreach (var chip in Chips) chip.IsOn = chip.Result == value;
        FillFiltered();
        OnPropertyChanged(nameof(ShowsLists));
        // The list below changed while the focus stayed on the count.
        if (value is not null) _system.Say(ShownResultText);
    }

    [RelayCommand]
    private void ShowEverything() => ShownResult = null;

    [RelayCommand]
    private void ToggleNotes()
    {
        ShowAllNotes = !ShowAllNotes;
        BuildGroups();
    }

    [RelayCommand]
    private void ToggleUnread() => ShowUnread = !ShowUnread;

    /// <summary>A bar of the verdict card: the details of its check.</summary>
    [RelayCommand]
    private void OpenCheck(CheckBar? bar)
    {
        if (bar is not null) OpenResult(bar.Finding);
    }

    /// <summary>Opens a result's details beside the page, its row or, for a passed one that no list shows, the pane alone.</summary>
    private void OpenResult(Finding finding)
    {
        var key = FindingItemViewModel.KeyOf(finding);
        SelectedItem = Findings.Concat(Filtered).Append(GameAccess).FirstOrDefault(r => r?.Key == key) ?? ResultRow(finding);
    }

    /// <summary>
    /// The sentence of the verdict card: how many things there are to improve, and how many of them Tunero can do now. One
    /// list and one number: the page said "nothing found" while recommended changes stood further down.
    /// </summary>
    internal static string VerdictText(OverviewNumbers numbers)
    {
        var (all, applicable) = (numbers.Improvements, numbers.Applicable);
        if (all == 0) return Loc.Instance[numbers.Reading.Count > 0 ? "Dash_VerdictNoneYet" : numbers.Hidden > 0 ? "Dash_VerdictNoneProfile" : "Dash_VerdictNone"];
        // Something Tunero can do, but not before something else (administrator rights), or not together with the rest.
        var self = numbers.OwnSteps.Count == all;
        if (all == 1) return Loc.Instance[applicable == 1 ? "Dash_VerdictOne" : self ? "Dash_VerdictOneSelf" : "Dash_VerdictOneFirst"];
        return applicable switch
        {
            0 => Loc.Instance.Format(self ? "Dash_VerdictSelf" : "Dash_VerdictFirst", all),
            1 => Loc.Instance.Format("Dash_VerdictManyOne", all),
            _ when applicable == all => Loc.Instance.Format("Dash_VerdictAll", all),
            _ => Loc.Instance.Format("Dash_VerdictMany", all, applicable),
        };
    }

    /// <summary>
    /// "Problems: 3. Recommended settings: 3. Settings against the profile: 2." under "8 things to improve": the filters
    /// below count problems and notes, so the sentence looked like a wrong sum. Null where it counts problems only.
    /// </summary>
    internal static string? VerdictParts(OverviewNumbers numbers) => numbers.Improvements == numbers.Problems.Count ? null
        : string.Join(" ", new[] { ("Dash_ChipProblems", numbers.Problems.Count), ("Dash_PartRecommended", numbers.Recommended), ("Dash_PartAgainst", numbers.Against) }
            .Where(p => p.Item2 > 0).Select(p => Loc.Instance.Format(p.Item1, p.Item2) + "."));

    [ObservableProperty] private string? _verdictSum;

    /// <summary>The verdict, the score's explanation and the primary button, once the checklist is known.</summary>
    private void BuildVerdict()
    {
        var lang = Loc.Instance.Language;
        Verdict = VerdictText(Numbers);
        VerdictSum = VerdictParts(Numbers);
        var name = ProfileName(_state.Usage);
        ReadinessLine = Loc.Instance.Format("Dash_Readiness", name, Score);
        ReadinessFor = Loc.Instance.Format("Dash_ReadinessFor", name);
        ScoreHint = ScoreHintText(Numbers, Labels.Current.Get(lang, $"effect.{_state.Usage.Goal}"), lang);
        UpdatePrimary();
    }

    /// <summary>How the score comes about: every deduction with its points, what is not counted because it was not read, then the rule behind it.</summary>
    internal static string ScoreHintText(OverviewNumbers numbers, string goal, string lang)
    {
        var lines = numbers.Deductions.Select(p =>
        {
            var title = FindingItemViewModel.TitleOf(p.Finding, lang);
            return p.Points == 1 ? Loc.Instance.Format("Dash_ScorePartOne", title) : Loc.Instance.Format("Dash_ScorePart", title, p.Points);
        }).ToList();
        if (lines.Count == 0) lines.Add(Loc.Instance["Dash_ScoreNoParts"]);
        foreach (var (key, missing) in new[] { ("Dash_ScoreReading", numbers.Reading), ("Dash_ScoreUnread", numbers.Unread) })
            if (missing.Count > 0) lines.Add(Loc.Instance.Format(key, string.Join(", ", missing.Select(f => FindingItemViewModel.TitleOf(f, lang)).Distinct())));
        var gap = Environment.NewLine + Environment.NewLine;
        return string.Join(Environment.NewLine, lines) + gap + Loc.Instance.Format("Dash_ScoreHintGoal", goal) + gap + Loc.Instance.Format("Impact_LegendGoal", goal);
    }

    /// <summary>"Review and apply 4": the ticked lines. Without a line to apply, the first thing the user does.</summary>
    private void UpdatePrimary()
    {
        var ticked = Recommendations.Count(r => r.IsSelected);
        RecommendedButtonText = ticked > 0 ? Loc.Instance.Format("Rec_Button", ticked) : Loc.Instance["Rec_ButtonNone"];
        _primary = Profile is null ? ScanFailed && !IsScanning ? PrimaryKind.Scan : PrimaryKind.None
            : ShowsScanProgress || Numbers.Improvements == 0 ? PrimaryKind.None
            : Recommendations.Count > 0 ? PrimaryKind.Apply : PrimaryKind.FirstStep;
        PrimaryIcon = _primary switch
        {
            PrimaryKind.Scan => SymbolRegular.ArrowSync20,
            PrimaryKind.FirstStep => SymbolRegular.ArrowRight20,
            _ => SymbolRegular.Checkmark20,
        };
        PrimaryText = _primary switch
        {
            PrimaryKind.Apply => RecommendedButtonText,
            PrimaryKind.FirstStep => Loc.Instance["Rec_FirstStep"],
            PrimaryKind.Scan => Loc.Instance["Scan_Again"],
            _ => null,
        };
        OnPropertyChanged(nameof(PrimaryScans));
        TakePrimaryCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Only a change and a scan wait for a running change; showing something does not.</summary>
    private bool CanTakePrimary() => _primary switch
    {
        PrimaryKind.Apply => CanChange,
        PrimaryKind.Scan => CanScan(),
        _ => true,
    };

    [RelayCommand(CanExecute = nameof(CanTakePrimary))]
    private async Task TakePrimaryAsync()
    {
        switch (_primary)
        {
            case PrimaryKind.Apply:
                await ApplyRecommendedAsync();
                break;
            case PrimaryKind.Scan:
                await ScanAsync();
                break;
            case PrimaryKind.FirstStep:
                ShowFirstStep();
                break;
        }
    }

    /// <summary>The most important problem opens at its steps, or at the line that says what its fix needs first.</summary>
    private void ShowFirstStep()
    {
        ShownResult = null;
        if (Numbers.Problems.Count > 0 && OwnSteps.FirstOrDefault(r => r.Finding.Key == Numbers.Problems[0].Key) is { } first) ShowSteps(first);
        else if (RecommendationsExcluded.FirstOrDefault() is { } line) ShowPlanLine(line);
        else if (OwnSteps.FirstOrDefault() is { } step) ShowSteps(step);
        else if (AgainstProfile.FirstOrDefault() is { } against && _state.Profiled.FirstOrDefault(p => p.Tweak.Id == against.TweakId) is { } p) SelectedItem = PaneRow(p);
    }

    /// <summary>A line of the checklist: the problem it solves, or the recommended change itself, in the details.</summary>
    [RelayCommand]
    private void ShowPlanLine(RecommendationLine? line)
    {
        if (line is null) return;
        if (_solvedByLine.TryGetValue(line, out var finding)) OpenResult(finding);
        else if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == line.Tweak?.Id) is { } p) SelectedItem = PaneRow(p);
    }

    /// <summary>A line that is decided on its own: its change with its confirmation.</summary>
    [RelayCommand(CanExecute = nameof(CanApplyPlanLine))]
    private async Task ApplyPlanLineAsync(RecommendationLine? line)
    {
        if (line?.Tweak is not { } tweak) return;
        await FromOverviewAsync(() => Runner.InTurnAsync(() => RecommendationsExcluded.Any(l => l.Tweak?.Id == tweak.Id) ? Runner.ApplyAsync(tweak) : NothingLeftToDo()));
    }

    private bool CanApplyPlanLine(RecommendationLine? line) => CanChange;

    /// <summary>The four numbers under the lists, from what the scan read anyway.</summary>
    private void BuildTiles()
    {
        var tiles = Profile is { } profile ? FactTiles(profile, _backups.Count(b => b.LeftAt is null)) : [];
        if (tiles.SequenceEqual(Tiles)) return;
        Tiles.Clear();
        foreach (var tile in tiles) Tiles.Add(tile);
    }

    internal static IReadOnlyList<FactTile> FactTiles(HardwareProfile profile, int changes)
    {
        var t = Loc.Instance;
        string Missing(string part) => t[profile.IsBeingRead(part) ? "Dash_TileReading" : "Dash_TileUnread"];
        var system = profile.Storage?.Volumes.FirstOrDefault(v => v is { IsSystem: true, SizeBytes: > 0 });
        var programs = profile.Extras?.StartupPrograms?.Count;
        var timeline = StabilityTimeline.Build(profile.Extras);
        var crashes = timeline is null || timeline.Unread.Contains(StabilityKind.UnexpectedShutdown) ? (int?)null
            : Core.Findings.Checks.UnexpectedRestartCheck.IsOwnDoing(profile.Extras?.UnexpectedShutdowns) ? 0
            : timeline.Count(StabilityKind.StopError, StabilityKind.UnexpectedShutdown);
        return
        [
            system is null ? new(Page.Cleanup, t.Format("Dash_TileSpace", "C:"), Missing(ScanPart.Storage), "")
                : new(Page.Cleanup, t.Format("Dash_TileSpace", system.Root.TrimEnd('\\')), ByteSize.Format(system.FreeBytes),
                    t.Format("Dash_TileSpaceDetail", ByteSize.Format(system.SizeBytes)), 1 - (double)system.FreeBytes / system.SizeBytes),
            new(Page.Startup, t["Dash_TileStartup"], programs?.ToString() ?? Missing(ScanPart.Startup), t["Dash_TileStartupDetail"]),
            new(Page.Health, t["Dash_TileCrashes"], crashes?.ToString() ?? Missing(ScanPart.EventLogs), t["Dash_TileCrashesDetail"]),
            new(Page.Changes, t["Dash_TileChanges"], changes.ToString(), t["Dash_TileChangesDetail"]),
        ];
    }

    // Since the last visit

    private bool _sinceClosed;

    /// <summary>The card of a screenshot (<see cref="PreviewOverview"/>): a later rebuild leaves it alone.</summary>
    private bool _sinceMadeUp;

    /// <summary>What is different since the last visit; a quiet page when nothing is, and on the first one.</summary>
    private void BuildSince()
    {
        if (_sinceMadeUp) return;
        if (_sinceClosed || Profile is null || _state.Since is not { } since)
        {
            Since = null;
            return;
        }
        var shown = _state.ProfiledFindings.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var rows = VisitText.Rows(since, _state.Findings, f => shown.Contains(f.Key), new UpdateReport(
            _state.Drift.Count(d => d.WindowsUpdatedSince), Debloat.CameBack.Count,
            since.Lines.Where(l => l.Kind == Core.History.VisitChange.NewStartup).Sum(l => l.Names.Count), _state.UpdateNotice?.Backups ?? 0));
        // The same lines keep the focus where it is.
        if (rows.Count == 0) Since = null;
        else if (Since is null || !Since.Rows.SequenceEqual(rows)) Since = new SinceCard(VisitText.Title(since.Last, new DateTimeOffset(_system.Now())), rows);
    }

    /// <summary>The report on the update stands among the lines: the notice that says the same stays away.</summary>
    private bool SinceNamesUpdate => _state.Since?.Lines.Any(l => l.Kind == Core.History.VisitChange.Windows) == true;

    [RelayCommand]
    private void DismissSince()
    {
        _sinceClosed = true;
        Since = null;
    }

    [RelayCommand]
    private void OpenVisitRow(VisitRow? row)
    {
        if (row is null) return;
        if (row.FindingKey is { } key && _state.ProfiledFindings.FirstOrDefault(f => FindingItemViewModel.KeyOf(f) == key) is { } finding) OpenResult(finding);
        else if (row.Page is { } page) OpenPage(page);
    }

    // What's new

    /// <summary>The version that runs; a test sets another one.</summary>
    internal Version RunningVersion { get; set; } = AppInfo.Version;

    /// <summary>The news stay open because the user asked for them (Settings, About).</summary>
    private bool _newsWanted;

    private NewsVersion? OwnNews => _catalog.News.For(RunningVersion);

    /// <summary>Settings, About offers the news of this version.</summary>
    public bool HasNews => OwnNews is not null;

    /// <summary>Once after an update to a new version, not for a newcomer, whose new settings file has them as seen: everything is new to them.</summary>
    private void BuildNews()
    {
        if (OwnNews is not { } news || !_newsWanted && _settings.NewsSeenFor == news.Version)
        {
            News = null;
            return;
        }
        var lang = Loc.Instance.Language;
        var rows = news.Lines.Select(l => new NewsRow(l.Text[lang], Views.PageRegistry.Named(l.Page ?? "")?.Id)).ToList();
        if (News is null || !News.Rows.SequenceEqual(rows)) News = new NewsCard(Loc.Instance.Format("News_Title", news.Version), rows);
    }

    [RelayCommand]
    private void DismissNews()
    {
        _newsWanted = false;
        _settings.NewsSeenFor = OwnNews?.Version;
        // One of its lines says where the pages went.
        _settings.MovedPagesSeen = true;
        _settings.Save();
        BuildNews();
        BuildBanners();
    }

    [RelayCommand]
    private void ShowNews()
    {
        _newsWanted = true;
        BuildNews();
        BuildBanners();
        CurrentPage = Page.Overview;
        OverviewWanted?.Invoke(this, OverviewPlace.News);
    }

    // What the last changes came to

    /// <summary>The results before the change, to say what it solved: kept until the card is closed.</summary>
    /// <param name="Findings">Those the page showed: a problem the profile hides is not solved in front of the user.</param>
    private sealed record Before(AppliedChanges Done, IReadOnlyList<Finding> Findings, int Score, string Profile)
    {
        /// <summary>Null until the first scan that started after the change; open until one has read all that its problems rest on.</summary>
        public Outcome? Came { get; init; }
    }

    /// <summary>
    /// What the change came to. Read once: a problem the user solves by hand an hour later, with the points for it, is not the
    /// change's doing.
    /// </summary>
    /// <param name="Score">
    /// Null when another profile was chosen meanwhile (it weighs the same results differently), and while a part is missing: a
    /// check that is silent without it costs no points.
    /// </param>
    /// <param name="Open">A part that one of the problems rests on was not read: the next scan, or the part when it answers, decides.</param>
    private sealed record Outcome(IReadOnlyList<Finding> Solved, int? Score, bool Open);

    private Before? _before;

    /// <summary>The scan that runs started after the change of <see cref="_before"/>.</summary>
    private bool _scansOutcome;

    /// <summary>The card of a screenshot (<see cref="PreviewOverview"/>): its changes were never made.</summary>
    private bool _cardMadeUp;

    /// <summary>A change asked for on the Overview: its card says what came of it.</summary>
    private bool _fromOverview;

    /// <summary>The card tells the batch that ends now: the bar at the bottom would say it twice.</summary>
    private bool _cardTells;

    /// <summary>The card of the batch that ended last has not come into view yet: once, not after every later change while it is open.</summary>
    private bool _cardWanted;

    private void ShowCard()
    {
        if (_cardWanted && CardShows) OverviewWanted?.Invoke(this, OverviewPlace.Result);
        _cardWanted = false;
    }

    /// <summary>Changes that waited for the restart that has happened since.</summary>
    private IReadOnlyList<string> _inEffect = [];

    /// <summary>The card shows what the change that just ended came to, on the page that is open.</summary>
    private bool CardShows => ResultCard is not null && CurrentPage == Page.Overview;

    private async Task<bool> FromOverviewAsync(Func<Task<bool>> change)
    {
        _fromOverview = CurrentPage == Page.Overview;
        try
        {
            return await change();
        }
        finally
        {
            _fromOverview = false;
        }
    }

    private void OnApplied(AppliedChanges done)
    {
        // A single switch that did nothing has its line in the bar.
        if (!done.IsBatch && (!_fromOverview || done.Written.Count == 0)) return;
        _before = new Before(done, _state.ProfiledFindings, Score, _state.Usage.Id);
        _inEffect = [];
        _scansOutcome = false;
        _cardTells = _cardWanted = done.IsBatch && CurrentPage == Page.Overview;
        // The rescan that follows a change builds the card with what is solved, and shows it; without a change there is none.
        if (done.Written.Count > 0) return;
        BuildResultCard();
        ShowCard();
    }

    private void OnRunnerStatus(ResultMessage result)
    {
        // The sheet over the window says it, and to screen readers too; what the bar still says is about something older.
        if (result.InSheet) (_cardTells, ResultOpen) = (false, false);
        else if (_cardTells)
        {
            _cardTells = false;
            ResultOpen = false;
            _system.Say(result.Text);
        }
        else ShowResult(result.Text, result.Severity);
    }

    private void NoteOutcome()
    {
        if (!_scansOutcome || _before is not { Came: null or { Open: true } } before || _state.Profile is not { } pc) return;
        var open = before.Findings.Any(f => f.IsProblem && CheckNeeds.IsMissing(f.Id, pc));
        _before = before with
        {
            Came = new Outcome(ScanState.SolvedBy(before.Findings, _state.Findings, pc),
                before.Profile == _state.Usage.Id && !open ? Core.Findings.ReadinessScore.Compute(_state.ProfiledFindings) : null, open),
        };
    }

    /// <summary>A late part joined without a scan: only what a scan after the change left open is decided by it.</summary>
    private void NoteLateOutcome()
    {
        if (_before?.Came is { Open: true }) NoteOutcome();
    }

    /// <summary>
    /// The change was not undone since, here, on Changes or by Windows. The states are those of the last scan: before the
    /// first one after a change, and for what no list detects (a service, a startup entry), its backup says it, unless the
    /// scan found it no longer in place.
    /// </summary>
    private bool IsStillOn(string tweakId, bool scanned = true) =>
        _cardMadeUp || (scanned && TweakStatesNow.FirstOrDefault(s => s.Tweak.Id == tweakId) is { } status
            ? status is { IsOn: true, HasBackup: true }
            : _services.Store.Exists(tweakId) && !(scanned && _state.Drift.Concat(_state.Left).Any(d => d.Tweak.Id == tweakId)));

    private IEnumerable<TweakStatus> TweakStatesNow => _state.TweakStates.Concat(_state.DeviceStates);

    private void BuildResultCard()
    {
        var card = _before is { } before ? CardFor(before) : _inEffect.Count > 0 ? InEffectCard(_inEffect) : null;
        // Nothing is left of it: turned on again somewhere else it is no result of this page.
        if (card is null) (_before, _inEffect) = (null, []);
        if (card is null || ResultCard is null || card.Title != ResultCard.Title || !card.Lines.SequenceEqual(ResultCard.Lines)) ResultCard = card;
    }

    /// <summary>Null when all of it was undone.</summary>
    private ResultCard? CardFor(Before before)
    {
        var t = Loc.Instance;
        var written = before.Done.Written;
        var on = written.Where(w => IsStillOn(w.Id, before.Came is not null)).ToList();
        if (written.Count > 0 && on.Count == 0) return null;
        // A value that Windows does not use is written, but nothing was done with it: a line says so instead of the count.
        var applied = before.Done.Results.Where(r => r.Result.Outcome == ApplyOutcome.Applied && on.Contains(r.Tweak)).Select(r => r.Tweak).ToList();
        var lines = new List<CardLine>();
        var solved = before.Came is { } came && _state.Profile is { } pc ? ScanState.SolvedBy(came.Solved, _state.Findings, pc) : [];
        if (solved.Count > 0) Good(t.Format("Done_Solved", string.Join("; ", solved.Select(f => FindingItemViewModel.TitleOf(f, t.Language)).Distinct())));
        // Only while the page above shows this number: later it stands there for more than this change.
        if (before.Profile == _state.Usage.Id && before.Came?.Score == Score && before.Score != Score) Good(t.Format("Done_Readiness", Score, before.Score));
        var restart = applied.Where(w => w.Restart).ToList();
        if (restart.Count > 0) Info(t.Format("Done_Restart", Names(restart)), SymbolRegular.ArrowClockwise20);
        var signOut = applied.Where(w => w is { SignOut: true, Restart: false }).ToList();
        if (signOut.Count > 0) Info(t.Format("Done_SignOut", Names(signOut)), SymbolRegular.PersonArrowRight20);
        var inEffect = applied.Except(restart).Except(signOut).Select(w => (w, RatingOf(w, solved)));
        if (InGamingProfile && NoticeText(inEffect, t.Language) is { } notice) Info(t.Format("Done_Notice", notice), SymbolRegular.Eye20);
        foreach (var r in before.Done.Results.Where(r => !applied.Contains(r.Tweak) && (on.Contains(r.Tweak) || !written.Contains(r.Tweak))))
            Caution(ChangeRunner.ResultLine(r.Tweak, Runner.Title(r.Tweak), r.Result));
        if (before.Done.NotStarted > 0) Caution(t.Format("Done_NotStarted", before.Done.NotStarted));
        if (before.Done.BackupsNotUpdated) Caution(t["Result_BackupsNotUpdated"]);
        Info(Numbers.Improvements > 0 ? t.Format("Done_Left", Numbers.Improvements) : VerdictText(Numbers), SymbolRegular.Flag20);
        return new ResultCard(applied.Count switch
        {
            0 => t[on.Count > 0 ? "Done_TitleNoEffect" : "Done_TitleNone"], 1 => t["Done_TitleOne"], var n => t.Format("Done_Title", n),
        }, lines)
        {
            Restart = restart.Select(w => w.Id).ToList(), HasChanges = on.Count > 0, OffersMeasure = InGamingProfile && applied.Count > 0,
        };

        string Names(IEnumerable<TweakDefinition> tweaks) => string.Join("; ", tweaks.Select(Runner.Title));
        void Good(string text) => lines.Add(new CardLine(text, SymbolRegular.CheckmarkCircle20, StatusIcons.BrushKey("Ok")));
        void Info(string text, SymbolRegular icon) => lines.Add(new CardLine(text, icon, "TextFillColorSecondaryBrush"));
        void Caution(string text) => lines.Add(new CardLine(text, SymbolRegular.Warning20, StatusIcons.BrushKey("Problem")));
    }

    /// <summary>The rating the checklist gave the change: its own for this profile, or that of a problem it solved.</summary>
    private int RatingOf(TweakDefinition t, IEnumerable<Finding> solved) =>
        solved.Where(f => f.Fix?.Id == t.Id || t.Fixes.Contains(f.Id)).Select(f => f.Impact ?? 0)
            .Append(_state.Profiled.FirstOrDefault(p => p.Tweak.Id == t.Id)?.Impact ?? 0).Max();

    /// <summary>
    /// What the changes in effect can be noticed in, in the words of the rows; null when nothing can be promised. Only what
    /// the evidence carries counts: a disputed effect, or one rated below 2 for the profile, is nothing somebody sees.
    /// </summary>
    internal static string? NoticeText(IEnumerable<(TweakDefinition Tweak, int Rating)> inEffect, string lang)
    {
        var effects = inEffect.Where(c => c.Rating >= 2 && c.Tweak.Impact.Basis != "disputed").SelectMany(c => c.Tweak.Impact.Effect)
            .Where(e => e is not (Effect.None or Effect.Prerequisite)).Distinct().ToList();
        return effects.Count == 0 ? null : string.Join(", ", effects.Select(e => Labels.Current.Get(lang, $"effect.{e}")));
    }

    /// <summary>Null when all of them were undone since.</summary>
    private ResultCard? InEffectCard(IReadOnlyList<string> ids)
    {
        var on = ids.Where(id => IsStillOn(id)).Select(ResolveTweak).OfType<TweakDefinition>().ToList();
        return on.Count == 0 ? null
            : new(on.Count == 1 ? Loc.Instance["Done_InEffectOne"] : Loc.Instance.Format("Done_InEffect", on.Count),
                on.Select(t => new CardLine(Runner.Title(t), SymbolRegular.CheckmarkCircle20, StatusIcons.BrushKey("Ok"))).ToList())
            { HasChanges = true, OffersMeasure = InGamingProfile };
    }

    /// <summary>
    /// After every scan: which changes wait for a restart is kept for the next start, and the first full scan after one says
    /// which of them work now.
    /// </summary>
    private void NoteRestart()
    {
        if (!_recordsScans) return;
        var states = TweakStatesNow.ToList();
        var waiting = states.Where(s => s.State == TweakState.PendingRestart).Select(s => s.Tweak.Id).Distinct().Order(StringComparer.Ordinal).ToList();
        if (!_state.IsRefresh && _before is null)
        {
            var now = _settings.AwaitingRestart.Where(id => states.Any(s => s.Tweak.Id == id && s is { State: TweakState.Applied, HasBackup: true })).ToList();
            if (now.Count > 0) _inEffect = now;
        }
        if (waiting.SequenceEqual(_settings.AwaitingRestart)) return;
        _settings.AwaitingRestart = waiting;
        _settings.Save();
    }

    [RelayCommand]
    private void DismissResult()
    {
        _before = null;
        _inEffect = [];
        ResultCard = null;
        // The notice about the restart comes back when the card that said it is closed.
        BuildBanners();
    }

    /// <summary>A line of the checklist can change the frame rate, and the profile is for games: measuring comes before the changes.</summary>
    [ObservableProperty] private bool _offersMeasureFirst;

    /// <summary>From the checklist and from the card with what was applied to the benchmark: whether it helps is measured, not promised.</summary>
    [RelayCommand]
    private void Measure() => OpenCard("Bench_Title");

    /// <summary>From the Tweaks page: the profile is chosen on the Overview, and the picker takes the focus there.</summary>
    [RelayCommand]
    private void OpenOverview()
    {
        CurrentPage = Page.Overview;
        OverviewWanted?.Invoke(this, OverviewPlace.Profile);
    }

    /// <summary>From the search: what was the page "Manual checks" is a section here.</summary>
    private void ShowOwnSteps()
    {
        SelectedItem = null;
        ShownResult = null;
        CurrentPage = Page.Overview;
        OverviewWanted?.Invoke(this, OverviewPlace.OwnSteps);
    }
}
