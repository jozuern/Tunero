using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>An entry of a filter's list.</summary>
public sealed record FilterOption<T>(string Text, T Value)
{
    // What screen readers announce for this item in a combo box.
    public override string ToString() => Text;
}

/// <summary>What does not work, as the picker offers it.</summary>
/// <param name="Symptom">Null for "Something else", which no change names.</param>
/// <param name="Picked">False for the entry the picker starts with.</param>
public sealed record SymptomChoice(Symptom? Symptom, bool Picked = true);

/// <summary>The heading of changes that were made together, or one by one on the same day.</summary>
public sealed record ChangeGroupRow(string Key, string Title, IReadOnlyList<ChangeRecordItem> Items, bool CanUndo)
{
    /// <summary>"Undo all 3": how many it takes back stands on the button.</summary>
    public string UndoText => Loc.Instance.Format("Sheet_UndoAll", Items.Count(i => i.CanUndo));

    public string UndoLabel => $"{UndoText}: {Title}";

    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>A backup file no undo can use, and why.</summary>
public sealed record UnreadableRow(string Title, string Reason, string File)
{
    public string OpenLabel => Loc.Instance.Format("Changes_UnreadableOpenName", Title);

    public override string ToString() => $"{Title}: {Reason}";
}

/// <summary>What the search for a cause shows and asks now.</summary>
public sealed record SearchCard(string Text)
{
    /// <summary>"Question 2 of about 6".</summary>
    public string? Progress { get; init; }

    /// <summary>What has to be done before the question can be answered: a restart, a new sign-in.</summary>
    public string? First { get; init; }
    public bool OffersRestart { get; init; }

    /// <summary>What is turned off now, by name.</summary>
    public string? Off { get; init; }
    public string? LeftOut { get; init; }

    /// <summary>"Is it gone?" with Yes and No.</summary>
    public bool Asks { get; init; }

    /// <summary>One is left: keep it off or turn it on again.</summary>
    public bool Found { get; init; }

    /// <summary>The main button of a step to repeat: one that was cut off, or changes that did not come on again.</summary>
    public string? RetryText { get; init; }

    /// <summary>At the end: undo for good what could not be turned on again.</summary>
    public bool OffersKeepOff { get; init; }
    public bool CanCancel { get; init; }

    public override string ToString() => Text;
}

/// <summary>A run that a crash or a power cut stopped.</summary>
public sealed record InterruptedCard(string Text, string NotDone, string? Done, bool OffersUndo);

/// <summary>
/// The tab Active of the Changes page: the changes Tunero made, by day and run, what to do when something does not work any
/// more (<see cref="CulpritSearch"/>), and a run that was cut off (<see cref="RunJournal"/>). <see cref="MainViewModel"/>
/// reads the backups and passes the rows.
/// </summary>
public sealed partial class ChangesViewModel : ObservableObject
{
    public const int TabActive = 0, TabHistory = 1, TabCount = 2;

    /// <summary>The search box shows when the list is longer than this.</summary>
    internal const int FilterFrom = 15;

    /// <summary>The symptoms people look for most, first; the others follow in the order of the enum.</summary>
    private static readonly Symptom[] First =
        [Symptom.Input, Symptom.Display, Symptom.Sound, Symptom.Network, Symptom.GameStart, Symptom.Notifications, Symptom.Printing, Symptom.Sleep];

    private readonly MainViewModel _window;
    private readonly AppServices _services;
    private readonly IDialogs _dialogs;
    private readonly WindowSystem _system;

    private IReadOnlyList<ChangeRecordItem> _records = [];
    private IReadOnlyList<UnreadableRow> _unreadable = [];
    private SearchState? _search;
    private InterruptedRun? _interrupted;
    private bool _relabels;

    internal ChangesViewModel(MainViewModel window, AppServices services, IDialogs dialogs, WindowSystem system)
    {
        _window = window;
        _services = services;
        _dialogs = dialogs;
        _system = system;
        History = new HistoryViewModel(window, services, dialogs, system);
        _problem = BuildSymptoms(null);
    }

    public HistoryViewModel History { get; }

    private ChangeRunner Runner => _window.Runner;

    /// <summary>The headings, the changes under them and the backups that cannot be read.</summary>
    public ObservableCollection<object> Rows { get; } = [];

    [ObservableProperty] private string _filter = "";

    public bool ShowsFilter => _records.Count > FilterFrom || Filter.Length > 0;
    public bool NoMatch => Rows.Count == 0 && _records.Count > 0 && MatchText is null;
    public bool IsEmpty => _records.Count == 0 && _unreadable.Count == 0;
    public bool CanUndoAll => _records.Count > 0;

    /// <summary>
    /// The changes made last: the whole newest run, or the one change made alone after it. Empty when that is everything
    /// there is, which Undo all takes back.
    /// </summary>
    private IReadOnlyList<ChangeRecordItem> _last = [];

    /// <summary>
    /// "Undo the last 8 changes", or null while there is nothing to tell apart from Undo all, and during a search for a cause:
    /// the last ones may be off for the test.
    /// </summary>
    public string? UndoLastText => _search is not null ? null : _last.Count switch { 0 => null, 1 => Loc.Instance["Changes_UndoLastOne"], var n => Loc.Instance.Format("Changes_UndoLast", n) };

    internal static IReadOnlyList<ChangeRecordItem> Last(IReadOnlyList<ChangeRecordItem> records)
    {
        var undoable = records.Where(r => r.CanUndo).ToList();
        if (undoable.MaxBy(r => r.Time) is not { } newest) return [];
        var last = newest.RunId is { } run ? undoable.Where(r => r.RunId == run).ToList() : [newest];
        return last.Count < undoable.Count ? last : [];
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task UndoLastAsync()
    {
        var tweaks = _last.Select(i => _window.ResolveTweak(i.TweakId)).OfType<TweakDefinition>().ToList();
        if (tweaks is [var one]) await Runner.UndoAsync(one, sayLeft: true);
        else if (tweaks.Count > 0) await Runner.UndoBatchAsync(tweaks, Loc.Instance["Changes_UndoLastTitle"]);
    }

    /// <summary>The rows of the page, newest change first.</summary>
    internal void Show(IReadOnlyList<ChangeRecordItem> records, IReadOnlyList<UnreadableRow> unreadable)
    {
        (_records, _unreadable, _last) = (records, unreadable, Last(records));
        OnPropertyChanged(nameof(UndoLastText));
        Fill();
    }

    /// <summary>What the files beside the backups say: a search that runs, a run that was cut off.</summary>
    internal void ShowRunning(SearchState? search, InterruptedRun? interrupted)
    {
        (_search, _interrupted) = (search, interrupted);
        ShowCards();
    }

    /// <summary>The language changed: the texts built here follow.</summary>
    internal void Relabel()
    {
        var picked = BuildSymptoms(Problem.Value);
        _relabels = true;
        // The combo box takes the new list first and loses its selection with the old one, then gets it back. The rows are
        // built again after this (BuildChanges).
        OnPropertyChanged(nameof(Symptoms));
        Problem = picked;
        _relabels = false;
        ShowCards();
        History.Relabel();
    }

    /// <summary>The other view names the changes in the other words: the cards are built here, the rows show both.</summary>
    internal void ViewChanged() => ShowCards();

    internal void GateChanged()
    {
        foreach (var command in new IRelayCommand[]
                 {
                     UndoGroupCommand, UndoLastCommand, StartSearchCommand, AnswerGoneCommand, AnswerStillThereCommand, CancelSearchCommand, RetrySearchCommand, KeepOffCommand,
                     TurnOnCommand, FinishRunCommand, UndoRunCommand, LeaveRunCommand,
                 })
            command.NotifyCanExecuteChanged();
    }

    private bool CanChange => _window.CanChange;

    // ---------------- the list ----------------

    partial void OnFilterChanged(string value)
    {
        Fill();
        _system.Say(NoMatch ? Loc.Instance["List_NoMatch"] : Loc.Instance.Format("Changes_FilterCount", Rows.OfType<ChangeRecordItem>().Count()));
    }

    private void Fill()
    {
        var q = Filter.Trim();
        var lang = Loc.Instance.Language;
        var shown = _records.Where(r => Matches(r, q) && (!Problem.Value.Picked || Problem.Value.Symptom is not { } s || r.CanAffect.Contains(s))).ToList();
        MatchText = !Problem.Value.Picked ? null
            : Problem.Value.Symptom is null ? Loc.Instance["Culprit_OtherText"]
            : shown.Count == 0 ? Loc.Instance["Culprit_NoMatch"]
            : Loc.Instance.Format("Culprit_Match", shown.Count);
        Rows.Clear();
        foreach (var group in Groups(shown, _system.Now()))
        {
            Rows.Add(group);
            foreach (var row in group.Items) Rows.Add(row);
        }
        if (_unreadable.Count > 0 && q.Length == 0 && !Problem.Value.Picked)
        {
            Rows.Add(new ChangeGroupRow("unreadable", Loc.Instance["Changes_Unreadable"], [], CanUndo: false));
            foreach (var row in _unreadable) Rows.Add(row);
        }
        foreach (var name in new[] { nameof(ShowsFilter), nameof(NoMatch), nameof(IsEmpty), nameof(CanUndoAll) }) OnPropertyChanged(name);

        bool Matches(ChangeRecordItem r, string text) => text.Length == 0 || r.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || r.PlainTitle.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || r.IsGone && $"{r.StateText} {r.ResetText}".Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || r.Tweak is { } t && SearchEngine.TweakWords(t).Exists(w => w.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            || r.CanAffect.Any(s => Labels.Current.Get(lang, $"symptom.{s}").Contains(text, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// The changes under their headings: those made in one go together, and the ones made one by one under their day. A
    /// heading for each of eight switches turned on after another would only repeat the time.
    /// </summary>
    internal static IReadOnlyList<ChangeGroupRow> Groups(IReadOnlyList<ChangeRecordItem> records, DateTime now)
    {
        var together = records.Where(r => r.RunId is not null).GroupBy(r => r.RunId!).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        return records.OrderByDescending(r => r.Time)
            .GroupBy(r => r.RunId is { } run && together.Contains(run) ? "run:" + run : $"day:{r.Time:yyyy-MM-dd}")
            .Select(g =>
            {
                var items = g.ToList();
                // The first change of a run is when it began.
                var title = g.Key.StartsWith("run:", StringComparison.Ordinal)
                    ? Loc.Instance.Format("Changes_GroupRun", VisitText.When(items[^1].Time, now), items.Count)
                    : Loc.Instance.Format(items.Count == 1 ? "Changes_GroupDayOne" : "Changes_GroupDay", VisitText.Day(items[0].Time, now), items.Count);
                return new ChangeGroupRow(g.Key, VisitText.Capitalized(title), items, items.Count(i => i.CanUndo) > 1);
            }).ToList();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task UndoGroupAsync(ChangeGroupRow group)
    {
        var tweaks = group.Items.Where(i => i.CanUndo).Select(i => _window.ResolveTweak(i.TweakId)).OfType<TweakDefinition>().ToList();
        await Runner.UndoBatchAsync(tweaks, Loc.Instance["Changes_UndoGroupTitle"]);
    }

    /// <summary>The explanation of a change in the details pane beside the list, so the place in it is kept.</summary>
    [RelayCommand]
    private async Task ShowDetailsAsync(ChangeRecordItem record)
    {
        if (_window.ResolveTweak(record.TweakId) is not { } t) return;
        await _window.ShowDetailsOfAsync(t);
    }

    // ---------------- something is not working ----------------

    public IReadOnlyList<FilterOption<SymptomChoice>> Symptoms { get; private set; } = [];

    [ObservableProperty] private FilterOption<SymptomChoice> _problem;

    /// <summary>What the picked symptom found; null while none is picked.</summary>
    [ObservableProperty] private string? _matchText;

    private FilterOption<SymptomChoice> BuildSymptoms(SymptomChoice? selected)
    {
        var lang = Loc.Instance.Language;
        Symptoms =
        [
            new(Loc.Instance["Culprit_Pick"], new SymptomChoice(null, Picked: false)),
            .. First.Concat(Enum.GetValues<Symptom>().Except(First)).Select(s => new FilterOption<SymptomChoice>(Labels.Current.Get(lang, $"symptom.{s}"), new SymptomChoice(s))),
            new(Loc.Instance["Culprit_Other"], new SymptomChoice(null)),
        ];
        return Symptoms.FirstOrDefault(s => s.Value == selected) ?? Symptoms[0];
    }

    partial void OnProblemChanged(FilterOption<SymptomChoice> value)
    {
        if (value is null || _relabels) return;
        Fill();
        _system.Say(MatchText);
    }

    [ObservableProperty] private SearchCard? _card;
    [ObservableProperty] private InterruptedCard? _interruptedCard;

    /// <summary>The picker is there while no search runs and there is something to search.</summary>
    public bool ShowsPicker => Card is null && _records.Count > 0;

    /// <summary>What the Overview says about a search that runs and a run that was cut off.</summary>
    internal IEnumerable<Banner> Banners()
    {
        if (_interrupted is { } run)
            yield return new Banner(Loc.Instance.Format("Banner_Interrupted", run.Done.Count, run.Total), true)
                { ActionText = Loc.Instance["Drift_ShowChanges"], Action = _window.OpenChangesCommand, ActionIcon = SymbolRegular.History20 };
        if (_search is { } search)
            yield return new Banner(search.Switching ? Loc.Instance["Banner_SearchCutOff"] : Loc.Instance.Format("Banner_Search", search.OffNow.Count()), true)
                { ActionText = Loc.Instance["Banner_SearchGo"], Action = _window.OpenChangesCommand, ActionIcon = SymbolRegular.Search20 };
    }

    private void ShowCards()
    {
        Card = _search is null ? null : CardOf(_search);
        InterruptedCard = _interrupted is null ? null : CardOf(_interrupted);
        OnPropertyChanged(nameof(ShowsPicker));
        OnPropertyChanged(nameof(UndoLastText));
    }

    private SearchCard CardOf(SearchState s)
    {
        var t = Loc.Instance;
        if (CulpritSearch.IsOfAnotherAccount(s, _services.Store)) return new SearchCard(t["Culprit_OtherAccount"]);
        if (s.Switching) return new SearchCard(t["Culprit_CutOff"]) { RetryText = t["Culprit_Continue"], CanCancel = true };
        var (restart, signOut) = new CulpritSearch(_services.Engine).Waits(s);
        var failed = s.Failed.Count == 0 ? null : string.Join("; ", s.Items.Where(i => s.Failed.ContainsKey(i.TweakId)).Select(TitleOf));
        var card = s.Phase switch
        {
            SearchPhase.AllOff => new SearchCard(t.Format("Culprit_AllOff", s.OffNow.Count())) { Asks = true },
            SearchPhase.Halving => new SearchCard(t.Format("Culprit_Halving", s.OffNow.Count())) { Asks = true },
            SearchPhase.Found => new SearchCard(t.Format(s.Suspects.Count == 1 ? "Culprit_Found" : "Culprit_FoundMany", Names(s.Items.Where(i => s.Suspects.Contains(i.TweakId))))) { Found = true },
            _ => new SearchCard(t.Format("Culprit_NotOnAgain", string.Join("; ", s.Items.Where(i => !i.On).Select(i => WithReason(TitleOf(i), s.Failed.GetValueOrDefault(i.TweakId))))))
                { RetryText = t["Culprit_Retry"], OffersKeepOff = true },
        };
        return card with
        {
            CanCancel = card.Asks,
            Progress = card.Asks ? t.Format("Culprit_Question", s.Answered + 1, s.Answered + Math.Max(1, s.QuestionsLeft)) : null,
            First = !card.Asks ? null : restart ? t["Culprit_RestartFirst"] : signOut ? t["Culprit_SignOutFirst"] : null,
            OffersRestart = restart && card.Asks,
            Off = card.Asks ? Names(s.OffNow) : null,
            LeftOut = string.Join(" ", new[]
            {
                failed is null || s.Phase == SearchPhase.Ending ? null : t.Format("Culprit_StaysOff", failed),
                LeftOutText(s.LeftOut),
            }.OfType<string>()) is { Length: > 0 } text ? text : null,
        };
    }

    private string? LeftOutText(IReadOnlyList<LeftOutChange> left) => left.Count == 0 ? null
        : Loc.Instance.Format("Culprit_LeftOut", string.Join("; ", left.Select(l =>
            WithReason(TitleOf(l.TweakId, l.Page, l.Subject), l.Error ?? Loc.Instance[$"Culprit_LeftOut{l.Reason}"]))));

    private static string WithReason(string title, string? why) => why is { Length: > 0 } ? $"{title} ({why.TrimEnd('.')})" : title;

    private string TitleOf(PausedChange c) => TitleOf(c.TweakId, c.Page, c.Subject);

    private string TitleOf(PlannedChange c) => TitleOf(c.TweakId, c.Page, c.Subject);

    private string TitleOf(string id, string? page, string? subject) =>
        (Runner.FullView() ? null : PlainTexts.Of(id, Loc.Instance.Language)?.Title) ?? ChangeRunner.StoredTitle(id, page, subject, Loc.Instance.Language);

    private string Names(IEnumerable<PausedChange> changes) => string.Join("; ", changes.Select(TitleOf));

    /// <summary>Asks with every change it turns off, then turns them off.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task StartSearchAsync()
    {
        var symptom = Problem.Value.Symptom;
        var (plan, lines, bootCritical) = await Task.Run(() =>
        {
            var plan = new CulpritSearch(_services.Engine).Plan(symptom);
            var backups = _services.Store.All().ToDictionary(b => b.TweakId, StringComparer.Ordinal);
            var lines = plan.Items.SelectMany(i => backups.TryGetValue(i.TweakId, out var b)
                ? _services.Engine.Saved(b).Select(l => l with { Target = $"{TitleOf(i)}\n{l.Target}" }) : []).ToList();
            return (plan, lines, plan.Items.Exists(i => _services.Engine.Resolve(i.TweakId)?.IsBootCritical == true));
        });
        if (plan.Items.Count == 0)
        {
            _window.ShowResult(Joined(Loc.Instance["Culprit_NothingToTest"], LeftOutText(plan.LeftOut)));
            return;
        }
        var warnings = new List<string>();
        if (bootCritical) warnings.Add(Labels.Current.Get(Loc.Instance.Language, "undo.bootCritical"));
        if (LeftOutText(plan.LeftOut) is { } left) warnings.Add(left);
        var badges = new List<Badge> { new(Loc.Instance.Format("Rec_Count", plan.Items.Count), false) };
        if (plan.Items.Exists(i => i.Restart)) badges.Add(new(Labels.Current.Get(Loc.Instance.Language, "badge.restart"), false));
        else if (plan.Items.Exists(i => i.SignOut)) badges.Add(new(Labels.Current.Get(Loc.Instance.Language, "badge.signOut"), false));
        if (_dialogs.ConfirmApply(new ConfirmRequest(Loc.Instance["Culprit_StartTitle"], Loc.Instance["Culprit_StartText"], lines, badges, warnings, null, true)
            {
                Items = plan.Items.Select(i => new ConfirmItem(TitleOf(i))).ToList(), Primary = Loc.Instance["Culprit_StartGo"], Footer = Loc.Instance["Culprit_StartFooter"],
            }) is null) return;
        await StepAsync((search, progress) => search.Start(symptom, progress));
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task AnswerGoneAsync() => AnswerAsync(gone: true);

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task AnswerStillThereAsync() => AnswerAsync(gone: false);

    private async Task AnswerAsync(bool gone)
    {
        // An answer about values Windows does not use yet would lead to the wrong change.
        if (Card is { OffersRestart: true } && !_dialogs.Ask(Loc.Instance["Culprit_AnswerEarlyTitle"], Loc.Instance["Culprit_RestartFirst"], Loc.Instance["Culprit_AnswerEarly"])) return;
        await StepAsync((search, progress) => search.Answer(gone, progress));
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task CancelSearchAsync() => StepAsync((search, progress) => search.Cancel(progress));

    /// <summary>A step that was cut off, or the changes that did not come on again, once more.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task RetrySearchAsync() => StepAsync((search, progress) => search.Continue(progress));

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task KeepOffAsync() => StepAsync((search, progress) => search.KeepOff(progress));

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task TurnOnAsync() => StepAsync((search, progress) => search.TurnOn(progress));

    private async Task StepAsync(Func<CulpritSearch, IProgress<BatchStep>, SearchStep> run)
    {
        var before = _search;
        SearchStep? step = null;
        var started = false;
        await Runner.RunExclusiveAsync("search for a cause", Loc.Instance["Work_Search"], async work =>
        {
            started = true;
            var progress = new Progress<BatchStep>(s => work.Step(s.Done, s.Total, s.Tweak is { } t ? Runner.Title(t) : null));
            step = await _services.Session.SearchAsync(search => run(search, progress));
        });
        if (!started) return;
        if (step is not null)
        {
            ShowRunning(step.State, _interrupted);
            if (step.End is { } end) _window.ShowResult(EndText(end, step, before), end == SearchEnd.NothingToTest ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
            else if (Card is { } card) _system.Say(Joined(card.Text, card.First));
        }
        // Also after an error: the file says how far the step came.
        Runner.NotifyChanged(null);
    }

    private string EndText(SearchEnd end, SearchStep step, SearchState? before)
    {
        var t = Loc.Instance;
        var names = Names(step.Culprits);
        var failed = step.Undone.Where(u => !u.Result.Success).Select(u => (u.Tweak, u.Result)).ToList();
        var text = end switch
        {
            SearchEnd.NotTunero => before is { LeftOut.Count: > 0 } ? Joined(t["Culprit_EndNotTested"], LeftOutText(before.LeftOut)) : t["Culprit_EndNotTunero"],
            SearchEnd.KeptOff => failed.Count > 0 ? ChangeRunner.UndoAllIncompleteText(new UndoAllOutcome(step.Undone)) : t.Format("Culprit_EndKeptOff", names),
            SearchEnd.TurnedOn => t.Format("Culprit_EndTurnedOn", names),
            SearchEnd.NothingToTest => t["Culprit_NothingToTest"],
            _ => t["Culprit_EndCancelled"],
        };
        return ChangeRunner.ToFinish(text, step.Restart, step.SignOut);
    }

    private static string Joined(params string?[] parts) => string.Join(" ", parts.OfType<string>());

    // ---------------- a run that was cut off ----------------

    private InterruptedCard CardOf(InterruptedRun run)
    {
        var open = run.NotDone.Select(c => c == run.HalfDone ? Loc.Instance.Format("Interrupted_Half", TitleOf(c)) : TitleOf(c));
        var undo = run.Kind == RunKind.Undo;
        return new InterruptedCard(
            undo && run.Setup is { } setup ? Loc.Instance.Format("Interrupted_Switch", setup, VisitText.When(run.Started.LocalDateTime, _system.Now()), run.Done.Count, run.Total)
                : Loc.Instance.Format(undo ? "Interrupted_Undo" : "Interrupted_Apply", VisitText.When(run.Started.LocalDateTime, _system.Now()), run.Done.Count, run.Total),
            Loc.Instance.Format("Interrupted_NotDone", string.Join("; ", open)),
            run.Done.Count == 0 ? null : Loc.Instance.Format("Interrupted_Done", string.Join("; ", run.Done.Select(TitleOf))),
            !undo && (run.Done.Count > 0 || run.HalfDone is not null));
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task FinishRunAsync()
    {
        if (_interrupted is not { } run) return;
        // Cut off while it took back the setup before: the rest of the switch is the rest of that and all of the new one.
        if (run is { Kind: RunKind.Undo, Setup: { } name } && await Task.Run(() => CommandLineApply.SetupNamed(name, _services)) is { } setup)
        {
            if (await SwitchToAsync(setup)) await DropRunAsync();
            return;
        }
        var tweaks = run.NotDone.Select(Definition).OfType<TweakDefinition>().ToList();
        var title = Loc.Instance["Interrupted_FinishTitle"];
        bool went;
        if (tweaks.Count == 0) went = true;
        else if (run.Kind == RunKind.Undo) went = (await Runner.UndoBatchAsync(tweaks, title)).Count > 0;
        // With the numbers and the setup the run was started with. A change whose tick is taken away is decided too.
        else
        {
            went = (await Runner.ApplyTickedAsync(tweaks, title, Loc.Instance["Interrupted_FinishText"], new ApplyOptions { Values = run.Values, Setup = run.Setup })).Decided;
            // The second half of a switch: since its first half no setup is in use.
            if (went && run.Setup is { } switched) await Task.Run(() => NoteFinished(switched));
        }
        if (went) await DropRunAsync();
    }

    private void NoteFinished(string setup)
    {
        if (CommandLineApply.SetupNamed(setup, _services) is not null && new Optimizer.Core.Setups.SetupStore(_services.Store, _services.Catalog).Current is null) _services.Session.NoteSwitched(setup);
    }

    /// <summary>True when the PC is on the setup afterwards; not after a Cancel or a stop.</summary>
    private Task<bool> SwitchToAsync(Optimizer.Core.Setups.Setup setup) => Runner.InTurnAsync(async () =>
    {
        var facts = _window.Facts;
        var plan = await Task.Run(() => Optimizer.Core.Setups.SetupPlan.Read(setup, _services.Engine, _services.Catalog, facts));
        return await Runner.SwitchSetupAsync(plan) is { Applied.Stopped: false } || plan.IsEmpty;
    });

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task UndoRunAsync()
    {
        if (_interrupted is not { } run) return;
        var tweaks = (run.HalfDone is { } half ? run.Done.Append(half) : run.Done).Select(Definition).OfType<TweakDefinition>().ToList();
        if ((await Runner.UndoBatchAsync(tweaks, Loc.Instance["Interrupted_UndoTitle"])).Count > 0) await DropRunAsync();
    }

    /// <summary>Nothing is changed; the run is no longer mentioned.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task LeaveRunAsync() => DropRunAsync();

    private async Task DropRunAsync()
    {
        await Task.Run(_services.Session.DismissInterruptedRun);
        ShowRunning(_search, null);
        _window.CardsChanged();
    }

    private TweakDefinition? Definition(PlannedChange change)
    {
        if (_window.ResolveTweak(change.TweakId) is { } known) return known;
        try
        {
            return change.Definition is { } json ? System.Text.Json.JsonSerializer.Deserialize<TweakDefinition>(json, TweakCatalog.JsonOptions) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
