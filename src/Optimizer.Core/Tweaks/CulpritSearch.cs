using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tweaks;

public enum SearchPhase
{
    /// <summary>Every change is off: is the problem gone?</summary>
    AllOff,

    /// <summary>One half of the suspects is off, everything else on: is the problem gone?</summary>
    Halving,

    /// <summary>One change is left. It is off, everything else is on again.</summary>
    Found,

    /// <summary>The search is over, but a change could not be turned on again (<see cref="SearchState.Failed"/>).</summary>
    Ending,
}

public enum SearchEnd
{
    /// <summary>The problem stayed with every change off.</summary>
    NotTunero,

    /// <summary>The user stopped: everything is as before the search.</summary>
    Cancelled,

    /// <summary>The change it found was undone.</summary>
    KeptOff,

    /// <summary>The change it found is on again.</summary>
    TurnedOn,

    /// <summary>No change could be turned off.</summary>
    NothingToTest,
}

/// <summary>Why a change stays on during the search.</summary>
public enum LeftOutReason
{
    /// <summary>Undo cannot bring everything back, so turning it off and on again would not either.</summary>
    NoWayBack,

    /// <summary>Windows needs minutes for it, each time.</summary>
    TakesMinutes,

    /// <summary>Its values are not in place, so it cannot be the cause.</summary>
    NotInPlace,

    /// <summary>Its backup cannot be read or used.</summary>
    Unreadable,

    /// <summary>Turning it off failed (<see cref="LeftOutChange.Error"/>).</summary>
    Failed,
}

/// <summary>One value of a change that a search turns off and on.</summary>
public sealed class PausedEntry
{
    public required string TargetKey { get; init; }

    /// <summary>A copy of the backup's original and applied value; the backup itself is not touched.</summary>
    public required StoredValue Original { get; init; }
    public required StoredValue Applied { get; init; }

    /// <summary>The value right before the search.</summary>
    public required StoredValue Before { get; init; }
    public required string Action { get; init; }

    /// <summary>Turned on again by running the action; else by writing <see cref="Before"/>.</summary>
    public bool Applies { get; init; }
}

/// <summary>A change that takes part in a search.</summary>
public sealed class PausedChange
{
    public required string TweakId { get; init; }

    /// <summary>For its title, as in the history (<see cref="History.TweakRecord"/>).</summary>
    public string? Page { get; init; }
    public string? Subject { get; init; }

    public bool Restart { get; init; }
    public bool SignOut { get; init; }
    public List<PausedEntry> Entries { get; init; } = [];

    /// <summary>When it was applied: turned off from the newest to the oldest, and on the other way round.</summary>
    public DateTimeOffset Order { get; init; }

    /// <summary>Changes of one group are turned off together: they write the same value or exclude each other.</summary>
    public int Group { get; set; }

    public bool On { get; set; }

    /// <summary>When it was last switched; null before the first time.</summary>
    public DateTimeOffset? Switched { get; set; }

    /// <summary>For a change with <see cref="Restart"/>: whether the running Windows had it in effect at <see cref="Switched"/>.</summary>
    public bool WasInEffect { get; set; }

    /// <summary>What was switched is not in effect yet, because Windows takes it over only when it starts.</summary>
    public bool WaitsForBoot(DateTimeOffset boot) => Restart && Switched is { } at && boot < at && WasInEffect != On;

    internal void Flip(bool on, DateTimeOffset boot)
    {
        if (Switched is { } at && boot >= at) WasInEffect = On;
        (On, Switched) = (on, DateTimeOffset.Now);
    }
}

public sealed record LeftOutChange(string TweakId, LeftOutReason Reason)
{
    public string? Page { get; init; }
    public string? Subject { get; init; }
    public string? Error { get; init; }
}

/// <summary>A search as it is stored between its steps (culprit-search.json): it goes on after a restart or a crash.</summary>
public sealed class SearchState
{
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;

    /// <summary>The account that started it (its SID): changes of its own settings can be turned on again only there.</summary>
    public string? Owner { get; init; }
    public DateTimeOffset Started { get; init; } = DateTimeOffset.Now;

    /// <summary>What does not work; null for something else.</summary>
    public Symptom? Symptom { get; init; }

    public SearchPhase Phase { get; set; }

    /// <summary>The questions answered so far.</summary>
    public int Answered { get; set; }

    /// <summary>A step is being carried out. Found like this on the disk, it was cut off.</summary>
    public bool Switching { get; set; }

    public List<PausedChange> Items { get; init; } = [];

    /// <summary>The changes the answers so far leave as the cause.</summary>
    public List<string> Suspects { get; set; } = [];

    /// <summary>The changes that are to be off after the current step.</summary>
    public List<string> Target { get; set; } = [];

    public List<LeftOutChange> LeftOut { get; init; } = [];

    /// <summary>Why a change is not on although it should be, by its id.</summary>
    public Dictionary<string, string> Failed { get; init; } = [];

    /// <summary>How the search ended, in <see cref="SearchPhase.Ending"/>.</summary>
    public SearchEnd? End { get; set; }

    [JsonIgnore]
    public IEnumerable<PausedChange> OffNow => Items.Where(i => !i.On);

    /// <summary>The questions still to come, the one asked now included, at most.</summary>
    [JsonIgnore]
    public int QuestionsLeft => Phase switch
    {
        SearchPhase.AllOff => 1 + Halvings(Items),
        SearchPhase.Halving => Halvings(Items.Where(i => Suspects.Contains(i.TweakId))),
        _ => 0,
    };

    internal static int Halvings(IEnumerable<PausedChange> items) =>
        items.Select(i => i.Group).Distinct().Count() is > 1 and var groups ? (int)Math.Ceiling(Math.Log2(groups)) : 0;

    public bool WaitsForRestart(DateTimeOffset boot) => Items.Exists(i => i.WaitsForBoot(boot));

    /// <summary>A change switched since <paramref name="boot"/> takes effect at the next sign-in. Windows does not say when that was.</summary>
    public bool WaitsForSignOut(DateTimeOffset boot) => Items.Exists(i => i.SignOut && i.Switched is { } at && boot < at && i.Switched >= LastStep);

    /// <summary>When the last step began.</summary>
    public DateTimeOffset LastStep { get; set; } = DateTimeOffset.Now;
}

/// <summary>What a step led to: the state to go on from, or null and how the search ended.</summary>
public sealed record SearchStep(SearchState? State, SearchEnd? End = null)
{
    /// <summary>A change it undid for good needs a restart before it is out of effect; or one turned on again does.</summary>
    public bool Restart { get; init; }
    public bool SignOut { get; init; }

    /// <summary>The changes this ended with (found), for the result.</summary>
    public IReadOnlyList<PausedChange> Culprits { get; init; } = [];

    /// <summary>The changes undone for good, for the history.</summary>
    public IReadOnlyList<(TweakDefinition Tweak, RevertResult Result)> Undone { get; init; } = [];
}

/// <summary>
/// Finds the change a problem came together with: turns every change off, and if the problem is gone, halves them until one
/// is left. The state is on the disk before and after every step, so the search survives a restart and a crash. The backups
/// stay untouched, so the first originals cannot be lost, and cancelling ends in the state before the search.
/// <see cref="ChangeSession.SearchAsync"/> runs the steps under the change lock.
/// </summary>
public sealed class CulpritSearch(TweakEngine engine)
{
    public const string FileName = "culprit-search.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private BackupStore Store => engine.Store;

    /// <summary>The search on the disk; null when none runs or the file cannot be read (the backups still have every original then).</summary>
    public static SearchState? Load(BackupStore store)
    {
        try
        {
            if (store.ReadState(FileName) is not { } json) return null;
            return JsonSerializer.Deserialize<SearchState>(json, Json) is { Format: <= SearchState.CurrentFormat } state ? state : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Log.Warn("search", $"state not readable: {ex.Message}");
            return null;
        }
    }

    /// <summary>Another Windows account started it and has to end it.</summary>
    public static bool IsOfAnotherAccount(SearchState state, BackupStore store) =>
        state.Owner is { } owner && store.UserSid is { } sid && !owner.Equals(sid, StringComparison.OrdinalIgnoreCase);

    /// <summary>What has to happen before the question can be answered, for the changes the last step switched.</summary>
    public (bool Restart, bool SignOut) Waits(SearchState state) => (state.WaitsForRestart(engine.BootTime()), state.WaitsForSignOut(engine.BootTime()));

    private void Save(SearchState state) => Store.SaveState(FileName, JsonSerializer.Serialize(state, Json));

    /// <summary>What a search would turn off and what it would leave out. Reads the values, so not on the UI thread.</summary>
    public SearchState Plan(Symptom? symptom)
    {
        var state = new SearchState { Owner = Store.UserSid, Symptom = symptom };
        var read = Store.ReadAll();
        var tweaks = new Dictionary<string, TweakDefinition>(StringComparer.Ordinal);
        foreach (var backup in read.Own)
        {
            // Tunero's own: neither changes how Windows behaves for this account.
            if (backup.TweakId is TweakEngine.RestorePointFrequencyTweak or ReapplyTask.TweakId) continue;
            var t = engine.Resolve(backup);
            if (t is not null && TweakEngine.WritesDefaultProfile(t)) continue;
            LeftOutChange LeaveOut(LeftOutReason why) => new(backup.TweakId, why) { Page = t is null || t.DocId == t.Id ? null : t.DocId, Subject = t?.Subject };
            if (t is null)
            {
                state.LeftOut.Add(LeaveOut(LeftOutReason.Unreadable));
                continue;
            }
            if (t.Reversibility != Reversibility.Reversible || t.TakesMinutes)
            {
                state.LeftOut.Add(LeaveOut(t.TakesMinutes ? LeftOutReason.TakesMinutes : LeftOutReason.NoWayBack));
                continue;
            }
            var change = engine.Snapshot(backup, t, out var complete);
            if (!complete) state.LeftOut.Add(LeaveOut(LeftOutReason.Unreadable));
            else if (change is null) state.LeftOut.Add(LeaveOut(LeftOutReason.NotInPlace));
            else
            {
                state.Items.Add(change);
                tweaks[t.Id] = t;
            }
        }
        foreach (var file in read.Unreadable) state.LeftOut.Add(new LeftOutChange(file.TweakId, LeftOutReason.Unreadable));
        // What the problem points to first, then the newest: the first half that is tested is the likelier one.
        state.Items.Sort((a, b) => (Matches(b), b.Order).CompareTo((Matches(a), a.Order)));
        Group(state.Items, tweaks);
        return state;

        bool Matches(PausedChange c) => symptom is { } s && tweaks[c.TweakId].CanAffect.Contains(s);
    }

    /// <summary>Changes that write one value or exclude each other get one group, in the order of the first of them.</summary>
    private static void Group(List<PausedChange> items, Dictionary<string, TweakDefinition> tweaks)
    {
        for (var i = 0; i < items.Count; i++) items[i].Group = i;
        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                if (items[i].Group == items[j].Group || !Together(items[i], items[j])) continue;
                var (keep, drop) = (Math.Min(items[i].Group, items[j].Group), Math.Max(items[i].Group, items[j].Group));
                foreach (var item in items.Where(x => x.Group == drop)) item.Group = keep;
            }
        }

        bool Together(PausedChange a, PausedChange b) =>
            TargetOverlap.Conflict(tweaks[a.TweakId], tweaks[b.TweakId]) || a.Entries.Exists(x => b.Entries.Exists(y => y.TargetKey == x.TargetKey));
    }

    /// <summary>Turns everything off and asks the first question.</summary>
    public SearchStep Start(Symptom? symptom, IProgress<BatchStep>? progress = null)
    {
        if (Load(Store) is { } running) return new SearchStep(running);
        var state = Plan(symptom);
        if (state.Items.Count == 0) return new SearchStep(null, SearchEnd.NothingToTest);
        state.Suspects = Ids(state.Items);
        Log.Info("search", "started", new { changes = state.Items.Count, leftOut = state.LeftOut.Count });
        return Move(state, SearchPhase.AllOff, state.Items, progress);
    }

    /// <summary>The answer to "Is it gone?".</summary>
    public SearchStep Answer(bool gone, IProgress<BatchStep>? progress = null)
    {
        if (Current() is not { } state) return new SearchStep(null, SearchEnd.Cancelled);
        if (state.Switching || state.Phase is not (SearchPhase.AllOff or SearchPhase.Halving)) return new SearchStep(state);
        state.Answered++;
        Log.Info("search", "answer", new { gone, state.Phase, suspects = state.Suspects.Count });
        if (state.Phase == SearchPhase.AllOff && !gone) return Finish(state, SearchEnd.NotTunero, progress);
        // By what is really off: a change that could not be turned on again was off in this test too.
        state.Suspects = Ids(state.Items.Where(i => state.Suspects.Contains(i.TweakId) && i.On != gone));
        return state.Suspects.Count == 0 ? Finish(state, SearchEnd.Cancelled, progress) : Narrow(state, progress);
    }

    /// <summary>The next half off and everything else on, or the one that is left.</summary>
    private SearchStep Narrow(SearchState state, IProgress<BatchStep>? progress)
    {
        var suspects = state.Items.Where(i => state.Suspects.Contains(i.TweakId)).ToList();
        var groups = suspects.Select(i => i.Group).Distinct().ToList();
        if (groups.Count == 1) return Move(state, SearchPhase.Found, suspects, progress);
        var half = groups.Take((groups.Count + 1) / 2).ToHashSet();
        return Move(state, SearchPhase.Halving, suspects.Where(i => half.Contains(i.Group)), progress);
    }

    /// <summary>Stops: everything goes on again, as before the search.</summary>
    public SearchStep Cancel(IProgress<BatchStep>? progress = null) =>
        Current() is { } state ? Finish(state, state.End ?? SearchEnd.Cancelled, progress) : new SearchStep(null, SearchEnd.Cancelled);

    /// <summary>Goes on with a step that was cut off, or tries once more what could not be turned on.</summary>
    public SearchStep Continue(IProgress<BatchStep>? progress = null) =>
        Current() is not { } state ? new SearchStep(null, SearchEnd.Cancelled)
        : state.Switching || state.Failed.Count > 0 ? Move(state, state.Phase, state.Items.Where(i => state.Target.Contains(i.TweakId)), progress) : new SearchStep(state);

    /// <summary>The found change goes on again too.</summary>
    public SearchStep TurnOn(IProgress<BatchStep>? progress = null) =>
        Current() is { } state ? Finish(state, SearchEnd.TurnedOn, progress) : new SearchStep(null, SearchEnd.Cancelled);

    /// <summary>
    /// Undoes for good what is off at the end: the change that was found, or the ones that could not be turned on again.
    /// </summary>
    public SearchStep KeepOff(IProgress<BatchStep>? progress = null)
    {
        if (Current() is not { } state) return new SearchStep(null, SearchEnd.Cancelled);
        if (state.Switching || state.Phase is not (SearchPhase.Found or SearchPhase.Ending)) return new SearchStep(state);
        var found = state.Phase == SearchPhase.Found;
        var culprits = state.Items.Where(i => state.Suspects.Contains(i.TweakId)).ToList();
        var off = found ? culprits : state.OffNow.ToList();
        var undone = off.Select(i => (engine.Resolve(i.TweakId) ?? new TweakDefinition
        {
            Id = i.TweakId, Category = "Retired", Docs = i.Page, Subject = i.Subject, Hidden = true, Actions = [],
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        }, Result: engine.LeaveOff(i))).ToList();
        var end = found ? SearchEnd.KeptOff : state.End ?? SearchEnd.Cancelled;
        // One of the others could not be turned on again: that is still to be decided.
        var open = state.OffNow.Except(off).Any();
        var step = new SearchStep(open ? state : null, open ? null : end)
        {
            Undone = undone, Culprits = culprits, Restart = undone.Exists(u => u.Result.Restart) || state.WaitsForRestart(engine.BootTime()),
            SignOut = state.WaitsForSignOut(engine.BootTime()),
        };
        if (open)
        {
            state.Items.RemoveAll(off.Contains);
            (state.Phase, state.End, state.Suspects, state.Target) = (SearchPhase.Ending, end, [], []);
            Save(state);
        }
        else End(end);
        return step;
    }

    /// <summary>
    /// The state without what was undone since, one by one on the page or all: the changes that are gone, and of a change
    /// whose undo stopped halfway the values that went back. The backup no longer has the originals of those, so the search
    /// must not write to them again. Null when the search is over, or belongs to another account, whose backups are not to be
    /// seen from here.
    /// </summary>
    private SearchState? Current()
    {
        if (Load(Store) is not { } state || IsOfAnotherAccount(state, Store)) return null;
        var before = state.Items.Sum(i => i.Entries.Count);
        foreach (var item in state.Items)
            if (KeysInBackup(item.TweakId) is { } keys) item.Entries.RemoveAll(e => !keys.Contains(e.TargetKey));
        if (state.Items.Sum(i => i.Entries.Count) == before) return state;

        var gone = state.Items.Where(i => i.Entries.Count == 0).Select(i => i.TweakId).ToHashSet(StringComparer.Ordinal);
        state.Items.RemoveAll(i => gone.Contains(i.TweakId));
        state.Suspects.RemoveAll(gone.Contains);
        state.Target.RemoveAll(gone.Contains);
        foreach (var id in gone) state.Failed.Remove(id);
        // What it looked for, or found, was undone: there is no question left, only what is off to turn on again.
        if (state.Phase != SearchPhase.Ending && state.Suspects.Count == 0) (state.Phase, state.End, state.Target) = (SearchPhase.Ending, SearchEnd.Cancelled, []);
        if (state.Items.Count == 0 || state is { Phase: SearchPhase.Ending, Switching: false } && !state.OffNow.Any())
        {
            End(state.End ?? SearchEnd.Cancelled);
            return null;
        }
        Save(state);
        return state;
    }

    /// <summary>The values the backup of a change still has an original of; null when it cannot be read now, which says nothing.</summary>
    private HashSet<string>? KeysInBackup(string tweakId)
    {
        try
        {
            return Store.Get(tweakId)?.Entries.Select(e => e.TargetKey).ToHashSet(StringComparer.Ordinal) ?? [];
        }
        catch (BackupUnreadableException)
        {
            return null;
        }
    }

    /// <summary>
    /// An undo outside the search, of a change it has turned off: its values are back already, so only the search knows that
    /// the running Windows may still use it until a restart. Null when the change is not off for the search.
    /// </summary>
    internal RevertResult? UndoOff(string tweakId) =>
        Load(Store) is { Switching: false } state && !IsOfAnotherAccount(state, Store) && state.Items.Find(i => i.TweakId == tweakId && !i.On) is { } off
            ? engine.LeaveOff(off) : null;

    /// <summary>After an undo outside the search: writes down what of it is left, and ends it when nothing is.</summary>
    internal void Reconcile()
    {
        try
        {
            Current();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The undo is done. Every step of the search looks again before it writes anything.
            Log.Warn("search", $"state not updated after an undo: {ex.Message}");
        }
    }

    private SearchStep Finish(SearchState state, SearchEnd end, IProgress<BatchStep>? progress)
    {
        state.End = end;
        return Move(state, SearchPhase.Ending, [], progress);
    }

    /// <summary>Switches to exactly <paramref name="off"/>, and writes down before and after what is being done.</summary>
    private SearchStep Move(SearchState state, SearchPhase phase, IEnumerable<PausedChange> off, IProgress<BatchStep>? progress)
    {
        // Cut off before: which changes were switched by then is not known, so each is written.
        var all = state.Switching;
        state.Target = Ids(off);
        (state.Phase, state.Switching, state.LastStep) = (phase, true, DateTimeOffset.Now);
        state.Failed.Clear();
        Save(state);

        var target = state.Target.ToHashSet(StringComparer.Ordinal);
        var turnOff = state.Items.Where(i => target.Contains(i.TweakId) && (all || i.On)).OrderByDescending(i => i.Order).ToList();
        var turnOn = state.Items.Where(i => !target.Contains(i.TweakId) && (all || !i.On)).OrderBy(i => i.Order).ToList();
        var done = 0;
        foreach (var (item, on) in turnOff.Select(i => (i, false)).Concat(turnOn.Select(i => (i, true))))
        {
            progress?.Report(new BatchStep(done++, turnOff.Count + turnOn.Count, engine.Resolve(item.TweakId)));
            var error = engine.Switch(item, on);
            if (error is null)
            {
                if (item.On != on || all) item.Flip(on, engine.BootTime());
                if (on) engine.NoteTurnedOn(item);
            }
            else if (on)
            {
                item.On = false;
                state.Failed[item.TweakId] = error;
            }
            else
            {
                item.On = true;
                state.LeftOut.Add(new LeftOutChange(item.TweakId, LeftOutReason.Failed) { Page = item.Page, Subject = item.Subject, Error = error });
            }
        }
        // What cannot be turned off cannot be tested.
        var stuck = state.LeftOut.Where(l => l.Reason == LeftOutReason.Failed).Select(l => l.TweakId).ToHashSet(StringComparer.Ordinal);
        if (state.Items.RemoveAll(i => i.On && target.Contains(i.TweakId) && stuck.Contains(i.TweakId)) > 0) state.Suspects.RemoveAll(stuck.Contains);
        engine.FlushRegistry();
        state.Switching = false;
        return Settle(state, progress);
    }

    private SearchStep Settle(SearchState state, IProgress<BatchStep>? progress)
    {
        if (state.Phase == SearchPhase.Ending)
        {
            if (state.Failed.Count > 0)
            {
                Save(state);
                return new SearchStep(state);
            }
            var end = state.End ?? SearchEnd.Cancelled;
            var step = new SearchStep(null, end)
            {
                Restart = state.WaitsForRestart(engine.BootTime()), SignOut = state.WaitsForSignOut(engine.BootTime()),
                Culprits = state.Items.Where(i => state.Suspects.Contains(i.TweakId)).ToList(),
            };
            End(end);
            return step;
        }
        if (state.Suspects.Count == 0 || state.Items.Count == 0) return Finish(state, SearchEnd.NothingToTest, progress);
        if (state.Phase == SearchPhase.Halving)
        {
            var suspects = state.Items.Where(i => state.Suspects.Contains(i.TweakId)).ToList();
            // None of the other half came back on: these cannot be told apart, so the search ends with all of them.
            if (suspects.TrueForAll(i => !i.On)) state.Phase = SearchPhase.Found;
            // None of this half went off (each failed, so none is a suspect now): the next half.
            else if (suspects.TrueForAll(i => i.On)) return Narrow(state, progress);
        }
        Save(state);
        return new SearchStep(state);
    }

    private void End(SearchEnd end)
    {
        Store.ClearState(FileName);
        Log.Info("search", "ended", new { end });
    }

    private static List<string> Ids(IEnumerable<PausedChange> items) => items.Select(i => i.TweakId).ToList();
}
