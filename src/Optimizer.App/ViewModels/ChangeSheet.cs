using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>Where a change is: asked for, being made, over.</summary>
public enum SheetState { Question, Running, Done }

/// <summary>What a row's mark says while the changes are made and afterwards.</summary>
public enum RowMark { None, Waiting, Running, Done, Skipped, Failed, Undone }

/// <summary>What the changed value still waits for.</summary>
public enum RowWait { None, Restart, SignOut }

/// <summary>A heading over rows that belong together ("Turned on", "Taken back").</summary>
public sealed record SheetGroup(string Title)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>
/// One change of a <see cref="ChangeSheet"/>: its tick while it is asked for, its mark while it is made, and what became of
/// it with its own Undo. One object from the question to the result, so the list never jumps.
/// </summary>
public sealed partial class SheetRow : ObservableObject
{
    private readonly MediaPickRow? _pick;
    private bool _ticked = true;

    /// <param name="pick">The row of a list with ticks of its own (<see cref="ResetChecklist"/>): the tick stands there.</param>
    public SheetRow(TweakDefinition tweak, string title, bool takesBack = false, MediaPickRow? pick = null)
    {
        (Tweak, Title, TakesBack, _pick) = (tweak, title, takesBack, pick);
        if (pick is null) return;
        pick.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsTicked));
            Ticked?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>The tick was set or taken away.</summary>
    internal event EventHandler? Ticked;

    public TweakDefinition Tweak { get; }
    public string Title { get; }

    /// <summary>The change is undone and not made.</summary>
    public bool TakesBack { get; }

    /// <summary>What people will notice, in everyday words; for an undo when the change was made.</summary>
    public string? Notice { get; init; }

    public IReadOnlyList<Badge> Tags { get; init; } = [];

    /// <summary>
    /// What such a change always asks on its own (it cannot be undone, Windows' start depends on it, an anti-cheat): the row
    /// starts without a tick, and the tick is the answer to this sentence.
    /// </summary>
    public string? Asks
    {
        get;
        init
        {
            field = value;
            if (value is not null) _ticked = false;
        }
    }

    /// <summary>Why the change cannot be made: listed, without a tick.</summary>
    public string? Blocked { get; init; }

    /// <summary>One more line under the row while it is asked for (why it is listed, that it asks once more).</summary>
    public string? Note { get; init; }

    /// <summary>The values now and the ones the change writes.</summary>
    public IReadOnlyList<ChangeLine> Values { get; init; } = [];

    /// <summary>The heading the row stands under; null for a list without groups.</summary>
    public string? Group { get; init; }

    public bool CanTick => Blocked is null && _pick is not { CanTick: false };

    public bool IsTicked
    {
        get => CanTick && (_pick?.IsChecked ?? _ticked);
        set
        {
            if (value == IsTicked || !CanTick) return;
            if (_pick is not null) _pick.IsChecked = value;
            else
            {
                _ticked = value;
                OnPropertyChanged();
                Ticked?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MarkText))]
    private RowMark _mark;

    /// <summary>What became of it, where the mark alone does not say it.</summary>
    [ObservableProperty] private string? _result;

    /// <summary>The words of Windows or of a tool about a failure, folded.</summary>
    [ObservableProperty] private string? _details;

    /// <summary>The change is in place and can be taken back from here.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffersUndo))]
    private bool _canUndo;

    /// <summary>The run it was part of has ended; before that an Undo would only wait for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffersUndo))]
    private bool _runIsOver;

    public bool OffersUndo => CanUndo && RunIsOver;

    [ObservableProperty] private RowWait _wait;

    /// <summary>The mark in words, for a screen reader and as its tooltip.</summary>
    public string MarkText => Mark == RowMark.None ? "" : Loc.Instance[$"Sheet_Mark{Mark}"];

    public string UndoLabel => Loc.Instance.Format("Changes_UndoName", Title);

    /// <summary>What a screen reader says after the title of the check box.</summary>
    public string HelpText => string.Join(" ", new[] { Blocked, Asks, Notice, Note, string.Join(", ", Tags.Select(t => t.Text)) }.Where(x => !string.IsNullOrEmpty(x)));

    // What screen readers announce for this item in a list.
    public override string ToString() => MarkText.Length == 0 ? Title : $"{Title}, {MarkText}";

    /// <summary>It did not fail and is not as wanted either: not started, blocked, without effect, or its way back was not noted.</summary>
    internal bool NeedsLook { get; private set; }

    /// <summary>Not started or blocked: the PC does not have it.</summary>
    internal bool IsLeftOut => NeedsLook && Mark == RowMark.Skipped;

    /// <summary>The change was applied, or was not, with what the engine said.</summary>
    internal void Ended(ApplyResult result)
    {
        var lang = Loc.Instance.Language;
        (Mark, Result, Details) = result.Outcome switch
        {
            ApplyOutcome.Applied => (RowMark.Done, null, null),
            ApplyOutcome.AppliedIneffective => (RowMark.Done, Loc.Instance["Sheet_RowNoEffect"], null),
            ApplyOutcome.NothingToDo => (RowMark.Skipped, Loc.Instance["Sheet_RowAlready"], null),
            ApplyOutcome.Blocked => (RowMark.Skipped, Loc.Instance.Format("Sheet_RowBlocked", string.Join(" ", (result.Blocks ?? []).Select(b => ChangeRunner.BlockText(b, lang)))), (string?)null),
            ApplyOutcome.NeedsRestorePointDecision => (RowMark.Skipped, Loc.Instance["Sheet_RowNotStarted"], null),
            // Nothing is broken only where the engine put everything back.
            _ when result.LeftChanged => (RowMark.Failed, Loc.Instance["Sheet_RowFailedPartly"], result.ErrorIn(lang)),
            _ => (RowMark.Failed, Loc.Instance["Sheet_RowFailed"], result.ErrorIn(lang)),
        };
        if (result.BackupNotUpdated) Result = Loc.Instance["Result_BackupNotUpdated"];
        NeedsLook = result.BackupNotUpdated || result.Outcome is ApplyOutcome.AppliedIneffective or ApplyOutcome.Blocked or ApplyOutcome.NeedsRestorePointDecision;
        var written = result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective;
        CanUndo = written && !TakesBack;
        Wait = !written ? RowWait.None : Tweak.Restart ? RowWait.Restart : Tweak.SignOut ? RowWait.SignOut : RowWait.None;
    }

    /// <summary>The change was undone, or could not be.</summary>
    internal void Ended(RevertResult result)
    {
        var lang = Loc.Instance.Language;
        // A value that already was the original again did not stay as somebody else set it: it is undone like the others.
        var kept = result.Stays > 0 ? Loc.Instance["Sheet_RowUndoKept"] : null;
        // Nothing went back: no tick, and the window does not call it undone.
        (Mark, Result, Details) = result.Kept ? (RowMark.Skipped, Loc.Instance["Sheet_RowUndoLeft"], null) : result.Success
            ? (TakesBack ? RowMark.Done : RowMark.Undone, kept ?? (TakesBack ? null : Loc.Instance["Sheet_RowUndone"]), null)
            : (RowMark.Failed, Loc.Instance["Sheet_RowUndoFailed"], string.Join("\n", result.Errors.Select(e => e.In(lang))));
        NeedsLook = result.Kept;
        CanUndo = !result.Success && !TakesBack;
        Wait = result.Restart ? RowWait.Restart : result.SignOut ? RowWait.SignOut : RowWait.None;
    }

    /// <summary>The user stopped before this one.</summary>
    internal void NotStarted() => (NeedsLook, Mark, Result) = (true, RowMark.Skipped, Loc.Instance["Sheet_RowNotStarted"]);
}

/// <summary>
/// Everything one change, or several at once, need from the question to the result, for one window that stays the same
/// (Views/ConfirmWindow): the rows with their ticks, how far it is, what came of it, and what to do next. The runner
/// (<see cref="ChangeRunner"/>) drives it; without a window (tests) nothing waits for anybody.
/// </summary>
public sealed partial class ChangeSheet : ObservableObject
{
    /// <summary>From this many rows on, one check box ticks or clears all of them.</summary>
    internal const int SelectAllFrom = 4;

    private readonly bool _undoes;
    private TaskCompletionSource? _closed;

    public ChangeSheet(IReadOnlyList<SheetRow> rows, bool isBatch, bool undoes = false)
    {
        (Rows, IsBatch, _undoes) = (rows, isBatch, undoes);
        foreach (var row in rows) row.Ticked += (_, _) => TicksChanged();
    }

    public IReadOnlyList<SheetRow> Rows { get; }

    /// <summary>Several changes behind one answer, each with its tick. A single one has its name in the title instead.</summary>
    public bool IsBatch { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQuestion), nameof(IsRunning), nameof(IsDone), nameof(ShowsUndo))]
    [NotifyCanExecuteChangedFor(nameof(UndoRowCommand), nameof(UndoAllCommand))]
    private SheetState _state;

    public bool IsQuestion => State == SheetState.Question;
    public bool IsRunning => State == SheetState.Running;
    public bool IsDone => State == SheetState.Done;

    /// <summary>The exact values are open: from the start in the full view, after a click in the simple one.</summary>
    [ObservableProperty] private bool _showsValues;

    // ---------------- the question ----------------

    /// <summary>"This will look different afterwards: taskbar." Null when Windows looks the same.</summary>
    public string? Looks { get; init; }

    /// <summary>Apps that were removed and that no undo brings back; with where to get them.</summary>
    public string? Gone { get; init; }

    /// <summary>The words of the main button for the ticks; null: how many settings are changed.</summary>
    public Func<string>? GoText { get; init; }

    /// <summary>Going on without a single tick means something too (leaving all of them as they are).</summary>
    public bool GoesWithoutTicks { get; init; }

    public IReadOnlyList<SheetRow> Ticked => Rows.Where(r => r.IsTicked).ToList();
    public IReadOnlyList<SheetRow> NotTicked => Rows.Where(r => !r.IsTicked).ToList();

    public string? Primary => GoText is { } text ? text() : !IsBatch ? null : (Ticked.Count, _undoes) switch
    {
        (0, _) => Loc.Instance["Sheet_GoNone"],
        (1, false) => Loc.Instance["Sheet_GoOne"],
        (var n, false) => Loc.Instance.Format("Sheet_Go", n),
        (1, true) => Loc.Instance["Sheet_GoUndoOne"],
        (var n, true) => Loc.Instance.Format("Sheet_GoUndo", n),
    };

    public bool CanGo => GoesWithoutTicks || Ticked.Count > 0;

    public bool OffersAll => IsBatch && Rows.Count(r => r.CanTick) >= SelectAllFrom;

    /// <summary>"3 of 5 ticked".</summary>
    public string TickedText => Loc.Instance.Format("Sheet_Ticked", Ticked.Count, Rows.Count);

    /// <summary>
    /// One tick for all; half when some are ticked. It ticks no row that has a question of its own (<see cref="SheetRow.Asks"/>):
    /// that answer is the user's, row by row.
    /// </summary>
    public bool? AllTicked
    {
        get => Rows.All(r => !r.IsTicked) ? false : Rows.All(r => r.IsTicked || !r.CanTick) ? true : null;
        set
        {
            // A click on a half tick says false, on an empty one true.
            var on = value == true;
            foreach (var row in Rows.Where(r => r.CanTick && (!on || r.Asks is null))) row.IsTicked = on;
            TicksChanged();
        }
    }

    private void TicksChanged()
    {
        foreach (var name in new[] { nameof(Primary), nameof(CanGo), nameof(TickedText), nameof(AllTicked) }) OnPropertyChanged(name);
    }

    // ---------------- the run ----------------

    [ObservableProperty] private string _runningTitle = "";

    /// <summary>"3 of 12"; null before the first one and for a single change.</summary>
    [ObservableProperty] private string? _count;

    /// <summary>What happens now beside the rows: the restore point.</summary>
    [ObservableProperty] private string? _detail;
    [ObservableProperty] private double _value;
    [ObservableProperty] private bool _isIndeterminate;
    [ObservableProperty] private string? _duration;

    /// <summary>Stop ends the run after the change that is being made; null when the work cannot stop half-way.</summary>
    [ObservableProperty] private IRelayCommand? _stopCommand;

    /// <summary>The ticked changes are being made; the others leave the list.</summary>
    /// <param name="only">The ticked ones that are made here, when some of them get a confirmation of their own afterwards.</param>
    internal void Begin(string title, IRelayCommand? stop = null, IReadOnlyCollection<TweakDefinition>? only = null)
    {
        (RunningTitle, StopCommand, IsIndeterminate, Value) = (title, stop, true, 0);
        foreach (var row in Ticked.Where(r => only?.Contains(r.Tweak) != false)) row.Mark = RowMark.Waiting;
        State = SheetState.Running;
    }

    /// <summary>One change starts, and the one before it has ended.</summary>
    internal void Step(BatchStep step)
    {
        if (!IsRunning) return;
        if (step.Applied is { } applied) RowOf(applied.Tweak)?.Ended(applied.Result);
        if (step.Undone is { } undone) RowOf(undone.Tweak)?.Ended(undone.Result);
        if (step.Tweak is { } t && RowOf(t) is { Mark: RowMark.Waiting } row) row.Mark = RowMark.Running;
        Detail = step.RestorePoint ? Loc.Instance["Work_RestorePoint"] : null;
        Duration = step.Tweak is { } slow ? Durations.For(slow) : null;
        var (done, total) = (Shown.Count(r => r.Mark is RowMark.Done or RowMark.Skipped or RowMark.Failed), Shown.Count);
        IsIndeterminate = step.RestorePoint || total < 2;
        Value = total == 0 ? 0 : 100.0 * done / total;
        Count = total < 2 || step.RestorePoint ? null : Loc.Instance.Format("Work_Count", Math.Min(done + 1, total), total);
    }

    internal SheetRow? RowOf(TweakDefinition t) => Rows.FirstOrDefault(r => r.Tweak.Id == t.Id);

    // ---------------- the result ----------------

    [ObservableProperty] private string _headline = "";

    /// <summary>The line under the headline: what to look at, or why nothing was changed.</summary>
    [ObservableProperty] private string? _doneText;

    /// <summary>Something did not work or was not done.</summary>
    [ObservableProperty] private bool _hasTrouble;

    /// <summary>All of it worked. Neither of the two: there was nothing to change.</summary>
    [ObservableProperty] private bool _isGood;

    /// <summary>"These take effect after a restart: ..."; null when all of it works now.</summary>
    [ObservableProperty] private string? _waitText;
    [ObservableProperty] private bool _offersRestart;
    [ObservableProperty] private bool _offersSignOut;

    /// <summary>A setup was switched to: its name stands in the headline.</summary>
    public string? Setup { get; init; }

    /// <summary>All of it is about settings that get better, not about a choice such as a DNS server or a value set back.</summary>
    public bool Improves { get; init; }

    /// <summary>Restarts Windows after a question; null where that is not offered.</summary>
    public Action? Restart { get; init; }

    /// <summary>Signs out after a question; null where that is not offered (Tunero runs as another account than the one signed in).</summary>
    public Action? SignOut { get; init; }

    /// <summary>Takes back these rows; set by the runner.</summary>
    internal Func<IReadOnlyList<SheetRow>, Task>? Undo { get; set; }

    /// <summary>The rows that were part of it: a row without a tick was left out and is not in the result.</summary>
    public IReadOnlyList<SheetRow> Shown => IsQuestion ? Rows : Rows.Where(r => r.Mark != RowMark.None).ToList();

    /// <summary>The same for the result: what did not work or not as wanted stands first, so nobody has to look for it among forty, then what had nothing to do.</summary>
    public IReadOnlyList<SheetRow> Results => [.. Shown.OrderBy(r => r.Mark == RowMark.Failed ? 0 : r.NeedsLook ? 1 : r.Mark == RowMark.Skipped ? 2 : 3)];

    private List<SheetRow> Undoable => Rows.Where(r => r.CanUndo).ToList();

    public bool ShowsUndo => IsDone && Undoable.Count > 1;

    public string UndoAllText => Loc.Instance.Format("Sheet_UndoAll", Undoable.Count);

    /// <summary>An error stopped the run in the middle; its words are folded.</summary>
    [ObservableProperty] private string? _errorDetails;

    private string? _error;

    /// <summary>An error nobody expected: what was changed until then is on the Changes page, and the rows say as far as is known.</summary>
    internal void Fail(string details)
    {
        (_error, ErrorDetails) = (Loc.Instance["Sheet_Error"], details);
        Finish();
    }

    /// <summary>It is over: what became of every row stands in it. Rows nobody got to were stopped before.</summary>
    /// <param name="nothing">Why not one of them was tried; null when they were.</param>
    internal void Finish(string? nothing = null)
    {
        if (IsDone) return;
        foreach (var row in Rows.Where(r => r.Mark is RowMark.Waiting or RowMark.Running)) row.NotStarted();
        foreach (var row in Rows) row.RunIsOver = true;
        (StopCommand, IsIndeterminate, Detail) = (null, false, null);
        // The words first: whoever sees the new state reads them.
        Judge(nothing);
        State = SheetState.Done;
    }

    private void Judge(string? nothing = null)
    {
        var shown = Rows.Where(r => r.Mark != RowMark.None).ToList();
        var done = shown.Count(r => r.Mark == RowMark.Done);
        var undone = shown.Count(r => r.Mark == RowMark.Undone);
        var failed = shown.Count(r => r.Mark == RowMark.Failed);
        var open = shown.Count(r => r.Mark is RowMark.Failed or RowMark.Skipped);
        var look = shown.Exists(r => r.NeedsLook);
        // Neither changed nor missing: "185 of 186 settings changed" sent people looking for a fault.
        var already = _undoes || failed > 0 || look ? [] : shown.Where(r => r.Mark == RowMark.Skipped).ToList();
        var t = Loc.Instance;
        HasTrouble = failed > 0 || look || nothing is not null || _error is not null;
        IsGood = !HasTrouble && done + undone > 0;
        Headline =
            _error is not null ? t["Sheet_DoneFailed"]
            : nothing is not null ? t["Sheet_DoneNothing"]
            : done + undone == 0 ? t[failed > 0 ? "Sheet_DoneFailed" : "Sheet_DoneNothing"]
            : done == 0 ? Count("Sheet_DoneUndone", undone)
            // Only with all of it in place: not after a stop, a block or an undo from here.
            : Setup is not null && failed == 0 && undone == 0 && !shown.Exists(r => r.IsLeftOut) ? t.Format("Sheet_DoneSetup", Setup)
            : _undoes ? open == 0 ? Count("Sheet_DoneUndone", done) : t.Format("Sheet_DoneUndoneSome", done, shown.Count)
            : open > already.Count ? t.Format("Sheet_DoneSome", done, shown.Count)
            : Count(Improves ? "Sheet_DoneImproved" : "Sheet_DoneChanged", done);
        DoneText = _error ?? nothing ?? (done + undone == 0 ? null : failed > 0 ? t["Sheet_FailedFirst"] : look && shown.Count > 1 ? t["Sheet_LookFirst"]
            : already.Count == 1 ? t.Format("Sheet_AlreadyOne", already[0].Title) : already.Count > 1 ? t.Format("Sheet_AlreadyMany", already.Count) : null);

        var restart = shown.Where(r => r.Wait == RowWait.Restart).ToList();
        var signOut = restart.Count > 0 ? [] : shown.Where(r => r.Wait == RowWait.SignOut).ToList();
        // A restart ends the session too, so it covers both.
        var waits = restart.Count > 0 ? [.. shown.Where(r => r.Wait != RowWait.None)] : signOut;
        var wait = restart.Count > 0 ? "Sheet_WaitRestart" : "Sheet_WaitSignOut";
        // The one change of the window stands above by name already.
        WaitText = waits.Count == 0 ? null : shown.Count == 1 ? t[wait + "One"] : t.Format(wait, string.Join("; ", waits.Select(r => r.Title)));
        // Not over something nobody notices before the restart.
        if (DoneText is null && WaitText is null && !_undoes && shown.Any(r => r is { Mark: RowMark.Done, Notice: not null, TakesBack: false })) DoneText = t["Sheet_WillNotice"];
        (OffersRestart, OffersSignOut) = (restart.Count > 0 && Restart is not null, signOut.Count > 0 && SignOut is not null);
        OnPropertyChanged(nameof(UndoAllText));

        static string Count(string key, int n) => n == 1 ? Loc.Instance[key + "One"] : Loc.Instance.Format(key, n);
    }

    /// <summary>What the window says aloud when the result comes up, and again after an undo from there.</summary>
    public string Outcome => string.Join(" ", new[] { Headline + ".", DoneText, WaitText }.Where(x => x is not null));

    /// <summary>A line about an undo from here that did not run (another change was faster).</summary>
    [ObservableProperty] private string? _message;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoRowCommand), nameof(UndoAllCommand))]
    private bool _undoRuns;

    /// <summary>Not while the changes are made: the one Undo would wait for is the run itself.</summary>
    private bool CanUndoNow => IsDone && !UndoRuns;

    [RelayCommand(CanExecute = nameof(CanUndoNow))]
    private Task UndoRowAsync(SheetRow row) => TakeBackAsync([row]);

    /// <summary>All of this run, the last change first, as Undo all does.</summary>
    [RelayCommand(CanExecute = nameof(CanUndoNow))]
    private Task UndoAllAsync() => TakeBackAsync([.. Enumerable.Reverse(Undoable)]);

    private async Task TakeBackAsync(IReadOnlyList<SheetRow> rows)
    {
        if (Undo is not { } undo || rows.Count == 0) return;
        var before = rows.Select(r => (Row: r, r.Mark)).ToList();
        (UndoRuns, Message) = (true, null);
        foreach (var row in rows) (row.Mark, row.CanUndo) = (RowMark.Running, false);
        try
        {
            await undo(rows);
        }
        finally
        {
            // One that did not run is in place as before, with its button.
            foreach (var (row, mark) in before.Where(b => b.Row.Mark == RowMark.Running)) (row.Mark, row.CanUndo) = (mark, true);
            UndoRuns = false;
            Judge();
            foreach (var name in new[] { nameof(ShowsUndo), nameof(Outcome) }) OnPropertyChanged(name);
        }
    }

    // ---------------- the window ----------------

    /// <summary>A window shows the sheet: the result stands there, and the bar of the main window stays quiet about it.</summary>
    public bool IsShown => _closed is { Task.IsCompleted: false };

    /// <summary>Ends when the window is closed; at once without one.</summary>
    public Task Closed => _closed?.Task ?? Task.CompletedTask;

    /// <summary>The runner wants the window gone: nothing was changed and there is nothing to say.</summary>
    internal event EventHandler? CloseAsked;

    internal void Open() => _closed ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void NoteClosed() => _closed?.TrySetResult();

    internal void Close()
    {
        CloseAsked?.Invoke(this, EventArgs.Empty);
        NoteClosed();
    }
}
