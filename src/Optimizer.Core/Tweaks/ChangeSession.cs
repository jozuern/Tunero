using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.History;

namespace Optimizer.Core.Tweaks;

/// <summary>What to do when Windows cannot create the restore point a change asks for.</summary>
public enum RestorePointChoice { Enable, Continue, Cancel }

/// <summary>A set applied together: every result, and the counts the result line reports.</summary>
public sealed record BatchOutcome(IReadOnlyList<BatchItemResult> Results)
{
    /// <summary>No restore point and the change did not go on: nothing was changed.</summary>
    public bool StoppedForRestorePoint => Results.Any(r => r.Result.Outcome == ApplyOutcome.NeedsRestorePointDecision);

    public int Applied => Results.Count(r => r.Result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective);
    public int Failed => Results.Count(r => r.Result.Outcome == ApplyOutcome.Failed);
    public int Skipped => Results.Count - Applied - Failed;
    public bool BackupsNotUpdated => Results.Any(r => r.Result.BackupNotUpdated);

    /// <summary>Stop was pressed: the changes after the last result were not started.</summary>
    public bool Stopped { get; init; }

    public static readonly BatchOutcome Cancelled = new([]);
}

/// <summary>Undo of every change: each tweak with its result, and the counts.</summary>
public sealed record UndoAllOutcome(IReadOnlyList<(TweakDefinition Tweak, RevertResult Result)> Results)
{
    public int Undone => Results.Count(r => r.Result is { Success: true, Kept: false });
    public int Failed => Results.Count(r => !r.Result.Success);
    public bool Restart => Results.Any(r => r.Result.Restart);
    public bool SignOut => Results.Any(r => r.Result.SignOut);
}

/// <summary>
/// A change of <see cref="ChangeSession"/> was started outside <see cref="ChangeSession.ExclusiveAsync"/> while another
/// Tunero held the change lock: nothing was changed.
/// </summary>
public sealed class ChangeBusyException() : InvalidOperationException("Another Tunero is changing this PC, so nothing was changed.");

/// <summary>
/// The PC as a scan sees it: the facts that decide what fits (without the ignored results), the state of each tweak, and
/// every result, ignored ones too (<see cref="Recommendations.ForProfile"/> removes those).
/// </summary>
public sealed record PcSnapshot(Facts Facts, IReadOnlyList<TweakStatus> States, IReadOnlySet<string> Applied, IReadOnlyList<Finding> Findings)
{
    /// <summary>The hardware the scan read (the guards of the app removal list need it).</summary>
    public Hardware.HardwareProfile? Profile { get; init; }

    /// <summary>The keys of the results the user ignores (<see cref="IgnoredResults.Key"/>), left out of <see cref="Facts"/>.</summary>
    public IReadOnlyCollection<string> Ignored { get; init; } = [];

    /// <summary>The ids of the changes somebody turned back and the user leaves so (<see cref="Backup.TweakBackup.LeftAt"/>).</summary>
    public IReadOnlySet<string> Left { get; init; } = new HashSet<string>();

    /// <summary>The changes the user undid (<see cref="History.TakenBack"/>).</summary>
    public IReadOnlyDictionary<string, DateTimeOffset> TakenBack { get; init; } = new Dictionary<string, DateTimeOffset>();
}

/// <summary>
/// The steps every change takes, for the window and the command line alike: apply one tweak or a set, and when Windows
/// cannot make the restore point, ask <c>decide</c> (a dialog in the window, a switch on the command line), turn System
/// Protection on if chosen and try again; undo one tweak or all. What differs between the two is only how a decision is
/// made and how a result is shown.
/// <para>
/// The session owns the cross-process change lock (<see cref="Platform.IChangeLock"/>), so two copies of Tunero never
/// change the PC at the same time and no entry point can skip it: every change of the session holds it. A caller that
/// asks or reads before the change (the confirmation, the scan of a command line run) wraps all of it in
/// <see cref="ExclusiveAsync"/>, and the changes inside use that hold. A change started outside one takes the lock for
/// itself and throws <see cref="ChangeBusyException"/> when another Tunero holds it.
/// </para>
/// <para>
/// The session also writes the history: a hold is one run (<see cref="HistoryRecorder.BeginRun"/>), every result in it is
/// recorded with the run's id, and the backups of its changes carry the same id.
/// </para>
/// </summary>
/// <param name="history">Null: nothing is recorded (tests that are not about the history).</param>
public sealed class ChangeSession(TweakEngine engine, IRestorePoints restorePoints, Platform.IChangeLock changeLock, HistoryRecorder? history = null)
{
    private readonly HistoryRecorder _history = history ?? new HistoryRecorder(null, "", "");

    // True in the flow that holds the lock and in the tasks it starts (AsyncLocal flows into awaits and Task.Run, never
    // back out or into a flow that started elsewhere): a change inside it uses the hold instead of taking the lock again,
    // which the lock file would refuse even in the same process. The hold is an object, not a flag: a task that goes on
    // after the change (the rescan it starts) keeps its own copy of the value and has to see that the hold has ended.
    private readonly AsyncLocal<Hold?> _hold = new();

    private sealed class Hold
    {
        public volatile bool Active = true;

        /// <summary>The note of the switch of setups that goes on in this hold, over several runs (<see cref="SwitchSetupAsync"/>).</summary>
        public volatile RunJournal.Entry? Switch;

        /// <summary>The switch is complete, stopped or given up: its note goes.</summary>
        public void EndSwitch()
        {
            Switch?.Dispose();
            Switch = null;
        }
    }

    private bool IsHolding => _hold.Value is { Active: true };

    /// <summary>
    /// Runs <paramref name="work"/> as the only change on this PC: takes the lock, waiting up to <paramref name="wait"/>
    /// for another Tunero (a window, a command line run, another account), and releases it when the work ends. False,
    /// without running the work, when the other one did not finish in time. Inside a hold the work simply runs.
    /// </summary>
    public async Task<bool> ExclusiveAsync(Func<Task> work, TimeSpan wait = default)
    {
        if (IsHolding)
        {
            await work();
            return true;
        }
        using var held = wait > TimeSpan.Zero ? await Task.Run(() => changeLock.TryAcquire(wait)) : changeLock.TryAcquire(wait);
        if (held is null) return false;
        using var run = _history.BeginRun();
        var hold = new Hold();
        _hold.Value = hold;
        try
        {
            await work();
            return true;
        }
        finally
        {
            hold.EndSwitch();
            hold.Active = false;
            _hold.Value = null;
        }
    }

    /// <summary>
    /// Records what a scan found of the changes (<see cref="TweakEngine.CheckDrift"/>): the ones still in place after a Windows
    /// update, so a later reset is not blamed on that update, and the ones found gone for the first time, so a later update is
    /// not blamed for them. Writes backups, so only under the lock: inside a hold, or when no other Tunero holds it right now;
    /// else false and the next scan records them.
    /// </summary>
    public bool NoteDrift(IReadOnlyCollection<string> kept, IReadOnlyList<DriftItem> gone)
    {
        var news = gone.Where(d => d.Backup.GoneOnVersion is null).Select(d => d.Tweak.Id).ToList();
        if (kept.Count + news.Count == 0) return true;
        if (IsHolding)
        {
            engine.NoteDrift(kept, news);
            return true;
        }
        using var held = changeLock.TryAcquire(TimeSpan.Zero);
        if (held is null) return false;
        engine.NoteDrift(kept, news);
        return true;
    }

    /// <summary>
    /// The user leaves these changes as they are after somebody turned them back, or wants to be told about them again
    /// (<paramref name="left"/> false). Under the lock like <see cref="NoteDrift"/>, and allowed while a search for a cause
    /// runs: no value on the PC changes. Returns the ids it could record it for.
    /// </summary>
    public Task<IReadOnlyList<string>> SetLeftAsync(IReadOnlyCollection<string> ids, bool left) => Locked(() => Task.Run(() => engine.SetLeft(ids, left)));

    /// <summary>One change of the session under the lock: the caller's hold, or the lock taken for this change alone.</summary>
    private async Task<T> Locked<T>(Func<Task<T>> change)
    {
        T result = default!;
        if (!await ExclusiveAsync(async () => result = await change())) throw new ChangeBusyException();
        return result;
    }

    /// <summary>Applies one tweak. Null when <paramref name="decide"/> cancelled at the restore point question.</summary>
    public Task<ApplyResult?> ApplyAsync(TweakDefinition t, Facts facts, ApplyOptions options, Func<RestorePointChoice> decide) => Locked(async () =>
    {
        var result = await Run(options);
        if (result.Outcome != ApplyOutcome.NeedsRestorePointDecision) return result;
        return await AfterDecision(options, decide) is { } again ? await Run(again) : null;

        Task<ApplyResult> Run(ApplyOptions o) => Task.Run(async () =>
        {
            using var journal = Journal(RunKind.Apply, [t], o);
            return (await Recorded(async inRun => [(t, await engine.ApplyAsync(t, facts, inRun))], o))[0].Result;
        });
    });

    // ---------------- a run that is cut off ----------------

    /// <summary>
    /// The note of a run (<see cref="RunJournal"/>): gone when the run ends, there at the next start when it did not. What
    /// belongs to the switch that is going on is noted there; anything else means that the rest of the switch was given up.
    /// </summary>
    private RunJournal.Part Journal(RunKind kind, IReadOnlyCollection<TweakDefinition> tweaks, ApplyOptions? options = null)
    {
        if (_hold.Value is { Switch: { } going } hold)
        {
            if (going.PartOf(kind, [.. tweaks.Select(t => t.Id)]) is { } part) return part;
            hold.EndSwitch();
        }
        return Begin(kind, tweaks, options).Whole;
    }

    private RunJournal.Entry Begin(RunKind kind, IReadOnlyCollection<TweakDefinition> tweaks, ApplyOptions? options, IReadOnlyCollection<TweakDefinition>? next = null) =>
        RunJournal.Begin(engine.Store, kind, tweaks, id => TweakCatalog.Current.Get(id) is not null, options?.Values, options?.Setup, next);

    private static StepNote Journaled(RunJournal.Part journal, IProgress<BatchStep>? progress) => new(journal, progress);

    /// <summary>Writes each step into the note before it starts, on the thread that makes the change.</summary>
    private sealed class StepNote(RunJournal.Part journal, IProgress<BatchStep>? inner) : IProgress<BatchStep>
    {
        public void Report(BatchStep value)
        {
            journal.Step(value.Done);
            inner?.Report(value);
        }
    }

    /// <summary>
    /// The last run when a crash or a power loss cut it off; null when it ended, or while another Tunero makes changes (that
    /// run goes on). Asked at the window's start, before its own first change.
    /// </summary>
    public InterruptedRun? InterruptedRun()
    {
        using var held = IsHolding ? null : changeLock.TryAcquire(TimeSpan.Zero);
        return held is null && !IsHolding ? null : RunJournal.Interrupted(engine.Store);
    }

    /// <summary>The user finished, undid or left what was cut off.</summary>
    public void DismissInterruptedRun() => RunJournal.Dismiss(engine.Store);

    // ---------------- the search for a cause ----------------

    /// <summary>
    /// One step of the search (<see cref="CulpritSearch"/>) under the lock. The history gets only the change it undoes in the
    /// end: turning changes off and on for a test is no change.
    /// </summary>
    public Task<SearchStep> SearchAsync(Func<CulpritSearch, SearchStep> step) => Locked(() => Task.Run(() =>
    {
        var result = step(new CulpritSearch(engine));
        if (result.Undone.Count > 0) _history.Undone(result.Undone);
        return result;
    }));

    /// <summary>
    /// Applies a set with one restore point. <see cref="BatchOutcome.Cancelled"/> when <paramref name="decide"/> cancelled;
    /// <see cref="BatchOutcome.StoppedForRestorePoint"/> when even after the decision no restore point came of it.
    /// <paramref name="stop"/> ends it before the next change (<see cref="BatchOutcome.Stopped"/>).
    /// </summary>
    public Task<BatchOutcome> ApplyBatchAsync(IReadOnlyList<TweakDefinition> tweaks, Facts facts, ApplyOptions options,
        Func<RestorePointChoice> decide, IProgress<BatchStep>? progress = null, CancellationToken stop = default)
    {
        if (tweaks.Count == 0) return Task.FromResult(BatchOutcome.Cancelled);
        return Locked(async () =>
        {
            var results = await Run(options);
            if (!results.Any(r => r.Result.Outcome == ApplyOutcome.NeedsRestorePointDecision)) return Outcome(results);
            // Nothing was changed yet: a cancel ends here like a cancelled confirmation.
            if (await AfterDecision(options, decide) is not { } again) return BatchOutcome.Cancelled;
            return Outcome(await Run(again));
        });

        Task<IReadOnlyList<BatchItemResult>> Run(ApplyOptions o) => Task.Run(async () =>
        {
            IReadOnlyList<BatchItemResult> results = [];
            using var journal = Journal(RunKind.Apply, tweaks, o);
            await Recorded(async inRun =>
            {
                results = await engine.ApplyBatchAsync(tweaks, facts, inRun, Journaled(journal, progress), stop);
                return results.Select(r => (r.Tweak, r.Result)).ToList();
            }, o);
            return results;
        });

        BatchOutcome Outcome(IReadOnlyList<BatchItemResult> results) => new(results) { Stopped = results.Count < tweaks.Count && stop.IsCancellationRequested };
    }

    /// <summary>Applies with the run's id in the options and records the results.</summary>
    private async Task<IReadOnlyList<(TweakDefinition Tweak, ApplyResult Result)>> Recorded(
        Func<ApplyOptions, Task<IReadOnlyList<(TweakDefinition, ApplyResult)>>> apply, ApplyOptions options)
    {
        var run = _history.RunId;
        var firstOfSession = engine.RestorePointPending;
        var results = await apply(options with { RunId = run, Reapplies = _history.Reapplies });
        // Before the session's first change the engine lifts Windows' limit of one restore point a day, a change of its own
        // that no result mentions: it is listed and undone like the others, so the history has it too.
        if (firstOfSession && RestorePointLimit(run) is { } limit) _history.Applied([(limit, new ApplyResult(ApplyOutcome.Applied, []))], again: false);
        _history.Applied(results, _history.Reapplies);
        return results;
    }

    /// <summary>The restore point limit when <paramref name="run"/> lifted it, else null.</summary>
    private TweakDefinition? RestorePointLimit(string run)
    {
        try
        {
            return engine.Store.Get(TweakEngine.RestorePointFrequencyTweak) is { } b && b.RunId == run ? engine.Resolve(b) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The options for the second try after the restore point decision; null for Cancel.</summary>
    private async Task<ApplyOptions?> AfterDecision(ApplyOptions options, Func<RestorePointChoice> decide)
    {
        var choice = decide();
        if (choice == RestorePointChoice.Cancel) return null;
        if (choice == RestorePointChoice.Enable) await Task.Run(() => restorePoints.Enable());
        return options with { ContinueWithoutRestorePoint = choice == RestorePointChoice.Continue };
    }

    /// <summary>
    /// The re-apply task's run (<see cref="ReapplyTask"/>): the changes the Overview lists as reset by a Windows update
    /// that "Apply again" offers (no Expert, boot-critical or anti-cheat sensitive change), applied again in one go. A
    /// change reset without an update (the user turned it back in Windows) stays as it is, so does one the user left as it is
    /// (<see cref="DriftItem.LeftAsIs"/>), one that went when Windows
    /// was set back (<see cref="DriftItem.WindowsSetBack"/>: the user may have gone back because of it), and one that conflicts
    /// with another change of this app, by the check the apply itself makes (<see cref="TweakEngine.ConflictingWithAnotherChange"/>:
    /// one registry value, one service, one side of a power setting, or a declared conflict): the apply would refuse it at
    /// every sign-in. The same goes for one this PC or this Windows version no longer gets (<see cref="DriftItem.Blocked"/>).
    /// A restore point is made when Windows can; without one the run goes on, since the user chose these
    /// changes before and nobody is there to ask. <see cref="BatchOutcome.Cancelled"/> when nothing was reset.
    /// </summary>
    public Task<BatchOutcome> ReapplyResetAsync(PcSnapshot pc) => Locked(async () =>
    {
        // What the search has turned off is not reset, and nothing may change under it.
        if (engine.SearchRuns) return BatchOutcome.Cancelled;
        using var run = _history.BeginRun(reapply: true);
        var known = pc.States.ToDictionary(s => s.Tweak.Id, s => s.State, StringComparer.Ordinal);
        var reset = await Task.Run(() =>
        {
            var kept = new List<string>();
            var drift = engine.CheckDrift(pc.Facts, known, kept);
            engine.NoteDrift(kept, drift.Where(d => d.Backup.GoneOnVersion is null).Select(d => d.Tweak.Id));
            if (drift.Count(d => d.WindowsSetBack && !d.LeftAsIs) is > 0 and var setBack) Logging.Log.Info("drift", "Windows was set back: left alone", new { changes = setBack });
            var candidates = drift.Where(d => d is { WindowsUpdatedSince: true, LeftAsIs: false, Blocked: null } && d.Tweak.IsBatchSafe).Select(d => d.Tweak).ToList();
            var conflicting = candidates.Count == 0 ? new HashSet<string>() : engine.ConflictingWithAnotherChange(candidates, pc.Facts);
            return candidates.Where(t => !conflicting.Contains(t.Id)).ToList();
        });
        if (reset.Count == 0) return BatchOutcome.Cancelled;
        return await ApplyBatchAsync(reset, pc.Facts, new ApplyOptions { ContinueWithoutRestorePoint = true }, () => RestorePointChoice.Continue);
    });

    /// <summary>
    /// Registers a re-apply task of an earlier version anew, in the form that no longer runs with the user's environment
    /// (<see cref="ReapplyTask"/>). Only when the user has the task on and it starts <paramref name="exe"/>; one that is
    /// gone or starts another copy stays as it is, and so does one the user changed and left that way. True when it was renewed. The backup keeps its first original, so undo
    /// removes the task as before. Without a restore point: the user's choice does not change, only how the task runs.
    /// </summary>
    public Task<bool> RenewReapplyTaskAsync(string exe, string userSid) => Locked(() => Task.Run(async () =>
    {
        if (engine.Store.Get(ReapplyTask.TweakId) is not { LeftAt: null }) return false;
        if (engine.Context.Tasks.ExportXml(ReapplyTask.TaskPath(userSid)) is not { } xml || !ReapplyTask.IsOlderForm(xml, exe, userSid)) return false;
        var result = await engine.ApplyAsync(ReapplyTask.Definition(exe, userSid), new Facts(), new ApplyOptions { WithoutRestorePoint = true });
        Logging.Log.Info("reapply", "task of an earlier version registered anew", new { outcome = result.Outcome.ToString(), result.Error });
        return result.Outcome == ApplyOutcome.Applied;
    }));

    public Task<RevertResult> UndoAsync(TweakDefinition t) => Locked(() => Task.Run(() =>
    {
        // Without a backup nothing is undone, and nothing is recorded.
        using var journal = Journal(RunKind.Undo, [t]);
        return Undo(t);
    }));

    private RevertResult Undo(TweakDefinition t)
    {
        var changed = engine.Store.Exists(t.Id);
        var search = new CulpritSearch(engine);
        var result = search.UndoOff(t.Id) ?? engine.Revert(t);
        if (changed) _history.Undone([(t, result)]);
        search.Reconcile();
        return result;
    }

    /// <summary>Undoes a set as one run, in the given order (the newest change first).</summary>
    /// <param name="stop">Ends it before the next undo: the changes after the last result stay as they are.</param>
    public Task<UndoAllOutcome> UndoSetAsync(IReadOnlyList<TweakDefinition> tweaks, IProgress<BatchStep>? progress = null, CancellationToken stop = default) => Locked(() => Task.Run(() =>
    {
        using var journal = Journal(RunKind.Undo, tweaks);
        var steps = Journaled(journal, progress);
        var results = new List<(TweakDefinition, RevertResult)>();
        engine.Context.NotStarted.Clear();
        foreach (var t in tweaks)
        {
            if (stop.IsCancellationRequested) break;
            steps.Report(new BatchStep(results.Count, tweaks.Count, t) { Undone = results.Count == 0 ? null : results[^1] });
            results.Add((t, Undo(t)));
        }
        engine.StartWhatWaited();
        return new UndoAllOutcome(results);
    }));

    /// <summary>The reason of a switch that Windows made no restore point for (<see cref="Setups.SetupOutcome.Refused"/>).</summary>
    public const string NoRestorePointBlock = "block.noRestorePoint";

    /// <summary>
    /// Switches to a setup as one run: undoes what a setup turned on and this one does not have, then applies what belongs
    /// together (<see cref="ImportPlan.Together"/>). The changes that need a confirmation of their own
    /// (<see cref="ImportPlan.OneByOne"/>) are applied by the caller with <see cref="ApplyAsync"/> and
    /// <see cref="ApplyOptions.Setup"/>, best inside the same <see cref="ExclusiveAsync"/>; the plan passed here has only those
    /// that will be, and with any of them the caller says when all is done (<see cref="NoteSwitched"/>). The question about the
    /// restore point comes before the first undo, so a Cancel leaves everything as it was. All of it has one note
    /// (<see cref="RunJournal"/>): a switch that is cut off, at whatever place, is known at the next start with what it has not
    /// done, and is finished by switching to the setup.
    /// </summary>
    public Task<Setups.SetupOutcome> SwitchSetupAsync(Setups.SetupPlan plan, Facts facts, ApplyOptions options, Func<RestorePointChoice> decide,
        IProgress<BatchStep>? progress = null, CancellationToken stop = default) => Locked(async () =>
    {
        // The apply would be refused anyway, and an undo on its own is half a switch.
        if (engine.SearchRuns) return Setups.SetupOutcome.Nothing with { Refused = new Block(TweakEngine.SearchBlock) };
        options = options with { Setup = plan.Setup.Name };
        if (plan.Apply.Together.Count + plan.Apply.OneByOne.Count > 0 && !await RestorePointReady(options))
        {
            if (await AfterDecision(options, decide) is not { } again) return Setups.SetupOutcome.Nothing with { Cancelled = true };
            options = again;
            if (!await RestorePointReady(options)) return Setups.SetupOutcome.Nothing with { Refused = new Block(NoRestorePointBlock) };
        }
        List<TweakDefinition> turnsOn = [.. plan.Apply.Together, .. plan.Apply.OneByOne];
        var hold = _hold.Value!;
        hold.EndSwitch();
        if (plan.Undo.Count + turnsOn.Count > 0)
            hold.Switch = await Task.Run(() => plan.Undo.Count > 0 ? Begin(RunKind.Undo, plan.Undo, options, turnsOn) : Begin(RunKind.Apply, turnsOn, options));
        // What the setup before turned on goes; until this one is complete, none is in use.
        Setups.SetupStore.NoteLeft(engine.Store, plan.Setup.Name);
        var undone = plan.Undo.Count == 0 ? new UndoAllOutcome([]) : await UndoSetAsync(plan.Undo, progress, stop);
        var applied = undone.Results.Count < plan.Undo.Count ? new BatchOutcome([]) { Stopped = true }
            : plan.Apply.Together.Count == 0 ? new BatchOutcome([]) : await ApplyBatchAsync(plan.Apply.Together, facts, options, decide, progress, stop);
        if (applied.Stopped) hold.EndSwitch();
        else if (plan.Apply.OneByOne.Count == 0) NoteSwitched(plan.Setup.Name);
        Logging.Log.Info("setups", $"switched to \"{plan.Setup.Name}\"", new { undone = undone.Undone, applied = applied.Applied, failed = undone.Failed + applied.Failed });
        return new Setups.SetupOutcome(undone, applied);

        async Task<bool> RestorePointReady(ApplyOptions o)
        {
            var ready = false;
            await Task.Run(() => Recorded(async inRun =>
            {
                ready = await engine.PrepareRestorePointAsync(facts, inRun);
                return [];
            }, o));
            return ready;
        }
    });

    /// <summary>A switch is complete, with the changes that have a confirmation of their own: this setup is the one in use.</summary>
    public void NoteSwitched(string setup)
    {
        Setups.SetupStore.NoteCurrent(engine.Store, setup);
        _hold.Value?.EndSwitch();
    }

    public Task<UndoAllOutcome> UndoAllAsync(IProgress<BatchStep>? progress = null) => Locked(async () => new UndoAllOutcome(await Task.Run(() =>
    {
        using var journal = Journal(RunKind.Undo, engine.Store.All().Select(engine.Resolve).OfType<TweakDefinition>().ToList());
        var search = new CulpritSearch(engine);
        var results = engine.RevertAll(Journaled(journal, progress), t => search.UndoOff(t.Id));
        _history.Undone(results);
        search.Reconcile();
        Setups.SetupStore.NoteCurrent(engine.Store, null);
        return results;
    })));

    /// <summary>The scan the window runs, without the window: findings, facts and the state of every visible tweak.</summary>
    /// <param name="ignored">The results the user ignores (<see cref="IgnoredResults.Key"/>): left out of the facts, as in the window, and kept in <see cref="PcSnapshot.Ignored"/>.</param>
    /// <param name="ignoredSteps">How bad they were when they were ignored: one that got worse counts again, as in the window.</param>
    public static async Task<PcSnapshot> ScanAsync(CatalogData catalog, TweakCatalog tweaks, TweakEngine engine, Actions.IRegistryRoots registry,
        Func<IReadOnlyDictionary<string, string>?> bcd, IReadOnlyCollection<string>? ignored = null, IReadOnlyDictionary<string, IgnoredStep>? ignoredSteps = null)
    {
        var visible = tweaks.Visible.ToList();
        var scan = await new ScanService(catalog, registry, bcd, engine, visible).RunAsync();
        ignored = IgnoredResults.StillIgnored(scan.Findings, ignored ?? [], ignoredSteps);
        var facts = FactsBuilder.Build(scan.Profile, scan.Findings, catalog, registry, ignored);
        var states = await Task.Run(() => engine.DetectAll(visible, facts));
        var applied = states.Where(s => s.State is TweakState.Applied or TweakState.PendingRestart).Select(s => s.Tweak.Id).ToHashSet(StringComparer.Ordinal);
        var left = engine.Store.All().Where(b => b.LeftAt is not null).Select(b => b.TweakId).ToHashSet(StringComparer.Ordinal);
        return new PcSnapshot(facts, states, applied, scan.Findings) { Profile = scan.Profile, Ignored = ignored, Left = left };
    }
}
