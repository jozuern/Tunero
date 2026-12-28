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
/// The Overview: whether something needs the user, what to do now, whether it worked and what is new. The sentence at the top is
/// the sum of the list "To do" under it (MainViewModel.Todo.cs); every count on the page and the badge in the navigation come
/// from one <see cref="OverviewNumbers"/>.
/// </summary>
public sealed partial class MainViewModel
{
    internal OverviewNumbers Numbers { get; private set; } = OverviewNumbers.None;

    /// <summary>Another page or the search leads to a part of the Overview.</summary>
    public event EventHandler<OverviewPlace>? OverviewWanted;

    /// <summary>The Overview at one of its parts. The question what the PC is for stands in place of all of them: it goes, unless a first start waits for its answer.</summary>
    private void Want(OverviewPlace place)
    {
        if (GoalChanges) EndGoal();
        OverviewWanted?.Invoke(this, place);
    }

    // The sentence at the top

    /// <summary>The page's one primary action; null when there is nothing Tunero can do.</summary>
    [ObservableProperty] private string? _primaryText;

    /// <summary>The primary action is "Scan again", after a first scan that failed: the page's header leaves out its own.</summary>
    public bool PrimaryScans => _primary == PrimaryKind.Scan;

    [ObservableProperty] private SymbolRegular _primaryIcon = SymbolRegular.Checkmark20;

    private enum PrimaryKind { None, Apply, Scan }

    private PrimaryKind _primary;

    /// <summary>A failed scan with an earlier result: the page says that the results are the ones from before.</summary>
    public string? ScanFailedNote => HasResult && ScanFailed ? Loc.Instance["Dash_VerdictFailedOld"] : null;

    /// <summary>The first scan, or one the user asked for: the card says what it reads. Not the quick rescan after a change.</summary>
    public bool ShowsScanProgress => IsScanning && !_state.IsRefresh;

    private bool FirstScanFailed => Profile is null && ScanFailed && !IsScanning;

    /// <summary>The color of the card's picture: a problem of this PC, that all is well, or neither while that is not known.</summary>
    public Views.Tone VerdictTone => FirstScanFailed ? Views.Tone.Caution
        : !HasResult ? Views.Tone.Neutral
        : Numbers.NeedsYou > 0 ? Views.Tone.Caution
        : Numbers.Reading.Count > 0 ? Views.Tone.Neutral : Views.Tone.Success;

    public SymbolRegular VerdictSymbol => VerdictTone switch
    {
        Views.Tone.Caution => SymbolRegular.Warning24,
        Views.Tone.Success => SymbolRegular.CheckmarkCircle24,
        _ => HasResult ? SymbolRegular.Clock24 : SymbolRegular.Search24,
    };

    /// <summary>One line under the sentence: what else there is, what to do about it, or how old the result is.</summary>
    public string? VerdictLine => FirstScanFailed ? Loc.Instance["Scan_Failed"]
        : !HasResult ? null
        : ScanFailedNote ?? VerdictContext(Numbers) ?? (LastScanText.Length > 0 ? LastScanText : null);

    /// <summary>Under the line: what the scan reads right now, or the parts that have not answered yet.</summary>
    public string? VerdictNote => ShowsScanProgress ? ScanStatus : StillReadingText;

    partial void OnScanStatusChanged(string value) => OnPropertyChanged(nameof(VerdictNote));
    partial void OnLastScanTextChanged(string value) => OnPropertyChanged(nameof(VerdictLine));

    /// <summary>There is a result, and nothing stands in front of it: the lists show.</summary>
    public bool ShowsLists => Profile is not null && !GoalOpen;

    private void CountResults()
    {
        var hidden = ProfileView.HiddenProblems(_state.Usage, IgnoredResults.Without(_state.Findings, _state.IgnoredKeys()));
        Numbers = new OverviewNumbers(_state.ProfiledFindings, _state.Plan, _state.Profiled, f => FixFor(f) is not null, hidden, f => _state.SettledOf(f) is not null);
        // The navigation shows the number the sentence says.
        OverviewBadge = Numbers.NeedsYou > 0 ? Numbers.NeedsYou.ToString() : null;
        CountChecks();
    }

    /// <summary>One row per result, whatever list it shows in: the open details mark it everywhere.</summary>
    private Dictionary<string, FindingItemViewModel> RowsByKey()
    {
        var rows = new Dictionary<string, FindingItemViewModel>(StringComparer.Ordinal);
        foreach (var row in Findings) rows.TryAdd(row.Key, row);
        return rows;
    }

    private FindingItemViewModel ResultRow(Finding f) =>
        new(f, Loc.Instance.Language, FixFor(f), _state.Usage.Goal, _stepFacts, _state.SettledOf(f)) { ShownAgainText = ShownAgain(f) };

    /// <summary>Opens a result's details beside the page, its row or, for a passed one that no list shows, the pane alone.</summary>
    private void OpenResult(Finding finding)
    {
        var key = FindingItemViewModel.KeyOf(finding);
        SelectedItem = Findings.Concat(Checks).Append(GameAccess).FirstOrDefault(r => r?.Key == key) ?? ResultRow(finding);
    }

    /// <summary>
    /// The sentence at the top: how many things need the user, else what Tunero can improve, else that there is nothing to do.
    /// It is the sum of the list under it: "2 things to improve" next to a number that said all was well confused everybody.
    /// </summary>
    internal static string VerdictText(OverviewNumbers numbers)
    {
        var t = Loc.Instance;
        // What is still being read can add to it: neither "the rest" nor "nothing" is known yet.
        var soFar = numbers.Reading.Count > 0;
        // Nor is it for a check that came to no result: "the rest is fine" stood over "4 without a result".
        var end = soFar ? "SoFar" : numbers.Unread.Count > 0 ? "Unread" : "";
        if (numbers.NeedsYou > 0) return Counted("Dash_NeedYou" + end, numbers.NeedsYou);
        if (numbers.Settings.Count > 0) return Counted("Dash_CanImprove" + end, numbers.Settings.Count);
        if (numbers.UpToYou.Count > 0) return Counted("Dash_UpToYou" + end, numbers.UpToYou.Count);
        if (end.Length > 0) return t["Dash_Nothing" + end];
        return t[numbers.Hidden > 0 ? "Dash_NothingForGoal" : "Dash_Nothing"];
    }

    /// <summary>What else there is, or what to do about it; null when there is nothing to do.</summary>
    internal static string? VerdictContext(OverviewNumbers numbers) => numbers switch
    {
        { NeedsYou: > 0, Settings.Count: var n and > 0 } => Counted("Dash_AlsoImprove", n),
        { NeedsYou: > 0 } => Loc.Instance["Dash_SeeList"],
        { Settings.Count: > 0 } => Loc.Instance["Dash_ShownFirst"],
        { UpToYou.Count: > 0 } => Loc.Instance["Dash_UpToYouHint"],
        _ => null,
    };

    /// <summary>A text with a number, which has words of its own for one.</summary>
    private static string Counted(string key, int count) => count == 1 ? Loc.Instance[key + "One"] : Loc.Instance.Format(key, count);

    /// <summary>The sentence and the primary button, once the plan is known.</summary>
    private void BuildVerdict()
    {
        Verdict = VerdictText(Numbers);
        // The same sentence can stand over another line.
        NotifyResult();
    }

    /// <summary>"Improve 3 settings": the ticked lines of the row for them.</summary>
    private void UpdatePrimary()
    {
        var ticked = Recommendations.Count(r => r.IsSelected);
        RecommendedButtonText = ticked > 0 ? Counted("Rec_Improve", ticked) : Loc.Instance["Rec_ButtonNone"];
        _primary = FirstScanFailed ? PrimaryKind.Scan
            : HasResult && Recommendations.Count > 0 ? PrimaryKind.Apply : PrimaryKind.None;
        PrimaryIcon = _primary == PrimaryKind.Scan ? SymbolRegular.ArrowSync20 : SymbolRegular.Sparkle20;
        PrimaryText = _primary switch
        {
            PrimaryKind.Apply => RecommendedButtonText,
            PrimaryKind.Scan => Loc.Instance["Scan_Again"],
            _ => null,
        };
        OnPropertyChanged(nameof(PrimaryScans));
        TakePrimaryCommand.NotifyCanExecuteChanged();
    }

    /// <summary>A change and a scan wait for a running change.</summary>
    private bool CanTakePrimary() => _primary == PrimaryKind.Scan ? CanScan() : CanChange;

    [RelayCommand(CanExecute = nameof(CanTakePrimary))]
    private Task TakePrimaryAsync() => _primary switch
    {
        PrimaryKind.Apply => ApplyRecommendedAsync(),
        PrimaryKind.Scan => ScanAsync(),
        _ => Task.CompletedTask,
    };

    // The numbers of this PC (full view)

    public ObservableCollection<FactTile> Tiles { get; } = [];

    /// <summary>From what the scan read anyway.</summary>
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
        // A number that is not known says so instead of a zero.
        string Missing(string part) => t[profile.IsBeingRead(part) ? "Dash_TileReading" : "Dash_TileUnread"];
        var system = profile.Storage?.Volumes.FirstOrDefault(v => v is { IsSystem: true, SizeBytes: > 0 });
        var programs = profile.Extras?.StartupPrograms?.Count;
        var timeline = StabilityTimeline.Build(profile.Extras);
        var crashes = timeline is null || timeline.Unread.Contains(StabilityKind.UnexpectedShutdown) ? (int?)null
            : Core.Findings.Checks.UnexpectedRestartCheck.IsOwnDoing(profile.Extras?.UnexpectedShutdowns) ? 0
            : timeline.Count(StabilityKind.StopError, StabilityKind.UnexpectedShutdown);
        return
        [
            system is null ? new(Page.Cleanup, SymbolRegular.HardDrive20, t.Format("Dash_TileSpace", "C:"), Missing(ScanPart.Storage), null)
                : new(Page.Cleanup, SymbolRegular.HardDrive20, t.Format("Dash_TileSpace", system.Root.TrimEnd('\\')), ByteSize.Format(system.FreeBytes),
                    t.Format("Dash_TileSpaceDetail", ByteSize.Format(system.SizeBytes)), 1 - system.FreeFraction,
                    system.FreeFraction < CatalogData.Current.Storage.LowFreeSpaceFraction),
            new(Page.Startup, SymbolRegular.Rocket20, t["Dash_TileStartup"], programs?.ToString() ?? Missing(ScanPart.Startup), programs is null ? null : t["Dash_TileStartupDetail"]),
            new(Page.Health, SymbolRegular.Power20, t["Dash_TileCrashes"], crashes?.ToString() ?? Missing(ScanPart.EventLogs), crashes is null ? null : t["Dash_TileCrashesDetail"]),
            new(Page.Changes, SymbolRegular.History20, t["Dash_TileChanges"], changes.ToString(), t["Dash_TileChangesDetail"]),
        ];
    }

    // Since the last visit

    [ObservableProperty] private SinceCard? _since;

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

    [ObservableProperty] private NewsCard? _news;

    /// <summary>The card shows its rows: at first it is one line.</summary>
    [ObservableProperty] private bool _newsOpen;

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
        var rows = news.Lines.Select(l => new NewsRow(l.Title[lang], l.Text[lang], Views.PageRegistry.Named(l.Page)!.Id)).ToList();
        if (News is null || !News.Rows.SequenceEqual(rows)) News = new NewsCard(Loc.Instance.Format("News_Title", news.Version), news.Summary[lang], rows);
    }

    [RelayCommand]
    private void ToggleNews() => NewsOpen = !NewsOpen;

    [RelayCommand]
    private void DismissNews()
    {
        _newsWanted = NewsOpen = false;
        _settings.NewsSeenFor = OwnNews?.Version;
        // Who has read what is new needs no second note about the pages that moved.
        _settings.MovedPagesSeen = true;
        _settings.Save();
        BuildNews();
        BuildBanners();
    }

    [RelayCommand]
    private void ShowNews()
    {
        _newsWanted = NewsOpen = true;
        BuildNews();
        BuildBanners();
        CurrentPage = Page.Overview;
        Want(OverviewPlace.News);
    }

    // What the last changes came to

    [ObservableProperty] private ResultCard? _resultCard;

    /// <summary>The results before the change, to say what it solved: kept until the card is closed.</summary>
    /// <param name="Findings">Those the page showed: a problem the profile hides is not solved in front of the user.</param>
    private sealed record Before(AppliedChanges Done, IReadOnlyList<Finding> Findings)
    {
        /// <summary>Null until the first scan that started after the change; open until one has read all that its problems rest on.</summary>
        public Outcome? Came { get; init; }
    }

    /// <summary>
    /// What the change came to. Read once: a problem the user solves by hand an hour later is not the change's doing.
    /// </summary>
    /// <param name="Open">A part that one of the problems rests on was not read: the next scan, or the part when it answers, decides.</param>
    private sealed record Outcome(IReadOnlyList<Finding> Solved, bool Open);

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
        if (_cardWanted && CardShows) Want(OverviewPlace.Result);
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
        _before = new Before(done, _state.ProfiledFindings);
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
        _before = before with { Came = new Outcome(ScanState.SolvedBy(before.Findings, _state.Findings, pc), open) };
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
        if (solved.Count > 0) Good(t.Format("Done_Solved", string.Join("; ", solved.Select(NameOf).Distinct())));
        var restart = applied.Where(w => w.Restart).ToList();
        if (restart.Count > 0) Info(t.Format("Done_Restart", Names(restart)), SymbolRegular.ArrowClockwise20);
        var signOut = applied.Where(w => w is { SignOut: true, Restart: false }).ToList();
        if (signOut.Count > 0) Info(t.Format("Done_SignOut", Names(signOut)), SymbolRegular.PersonArrowRight20);
        var inEffect = applied.Except(restart).Except(signOut).Select(w => (w, RatingOf(w, solved)));
        if (InGamingProfile && NoticeText(inEffect, t.Language) is { } notice) Info(t.Format("Done_Notice", notice), SymbolRegular.Eye20);
        foreach (var r in before.Done.Results.Where(r => !applied.Contains(r.Tweak) && (on.Contains(r.Tweak) || !written.Contains(r.Tweak))))
            Caution(FailedLine(r) ?? ChangeRunner.ResultLine(r.Tweak, NameOf(r.Tweak), r.Result));
        if (before.Done.NotStarted > 0) Caution(t.Format("Done_NotStarted", before.Done.NotStarted));
        if (before.Done.BackupsNotUpdated) Caution(t["Result_BackupsNotUpdated"]);
        return new ResultCard(applied.Count switch
        {
            0 => t[on.Count > 0 ? "Done_TitleNoEffect" : "Done_TitleNone"], 1 => t["Done_TitleOne"], var n => t.Format("Done_Title", n),
        }, lines)
        {
            Restart = restart.Select(w => w.Id).ToList(), HasChanges = on.Count > 0, OffersMeasure = InGamingProfile && applied.Count > 0,
        };

        string Names(IEnumerable<TweakDefinition> tweaks) => string.Join("; ", tweaks.Select(NameOf));
        // A reason in words is worth reading here; a bare code is not (it stands in the confirmation and in the log).
        string? FailedLine(BatchItemResult r) => r.Result is not { Outcome: ApplyOutcome.Failed, LeftChanged: false } ? null
            : $"{t.Format("Done_Failed", NameOf(r.Tweak))} {(r.Result.ErrorIn(t.Language) is { } why && why.Contains(' ', StringComparison.Ordinal) ? why : "")}".TrimEnd();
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
                on.Select(t => new CardLine(NameOf(t), SymbolRegular.CheckmarkCircle20, StatusIcons.BrushKey("Ok"))).ToList())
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

    /// <summary>From the checklist and from the card with what was applied to the benchmark: whether it helps is measured, not promised.</summary>
    [RelayCommand]
    private void Measure() => OpenCard("Bench_Title");

    /// <summary>From the Tweaks page: what this PC is for is chosen on the Overview, and the question opens there.</summary>
    [RelayCommand]
    private void OpenOverview()
    {
        CurrentPage = Page.Overview;
        ChangeGoal();
    }

    /// <summary>From the search: what was the page "Manual checks" is a section here.</summary>
    private void ShowOwnSteps()
    {
        SelectedItem = null;
        CurrentPage = Page.Overview;
        Want(OverviewPlace.Todo);
    }
}
