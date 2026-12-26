using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tweaks;

public enum RunKind { Apply, Undo }

public sealed record PlannedChange(string TweakId)
{
    /// <summary>For its title, as in the history (<see cref="History.TweakRecord"/>).</summary>
    public string? Page { get; init; }
    public string? Subject { get; init; }

    /// <summary>JSON of the definition of a change built at run time (<see cref="TweakBackup.Definition"/>), to finish the run.</summary>
    public string? Definition { get; init; }

    /// <summary>The number the user chose for it (<see cref="ApplyOptions.Values"/>); null when none was named.</summary>
    public long? Value { get; init; }
}

/// <summary>A run of changes as it is stored while it goes on (run.json).</summary>
public sealed class RunState
{
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;
    public string? Owner { get; init; }
    public RunKind Kind { get; init; }
    public DateTimeOffset Started { get; init; } = DateTimeOffset.Now;

    /// <summary>The setup the changes belong to (<see cref="ApplyOptions.Setup"/>).</summary>
    public string? Setup { get; init; }
    public List<PlannedChange> Changes { get; init; } = [];

    /// <summary>The changes before this place are finished, the one at it was being made.</summary>
    public int Done { get; set; }
}

/// <summary>A run that a crash or a power loss cut off: what of it is done and what is not.</summary>
public sealed record InterruptedRun(RunKind Kind, DateTimeOffset Started, IReadOnlyList<PlannedChange> Done, IReadOnlyList<PlannedChange> NotDone)
{
    /// <summary>The one it was cut off in: part of it may be written. Counted in <see cref="NotDone"/> too.</summary>
    public PlannedChange? HalfDone { get; init; }

    /// <summary>The setup that asked for the changes, for <see cref="ApplyOptions.Setup"/> when the run is finished.</summary>
    public string? Setup { get; init; }

    /// <summary>The numbers of the changes that are not done, for <see cref="ApplyOptions.Values"/> when the run is finished.</summary>
    public IReadOnlyDictionary<string, long> Values => NotDone.Where(c => c.Value is not null).DistinctBy(c => c.TweakId).ToDictionary(c => c.TweakId, c => c.Value!.Value, StringComparer.Ordinal);

    public int Total => Done.Count + NotDone.Count;
}

/// <summary>
/// Notes on the disk which changes a run wants to make and where it is, and removes the note when the run ends, however it
/// ends. A note that is still there at the next start tells that Tunero or the PC stopped in the middle.
/// </summary>
public static class RunJournal
{
    public const string FileName = "run.json", InterruptedFileName = "run-interrupted.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>The note of one run. A note that cannot be written never stops the run.</summary>
    internal sealed class Entry(BackupStore store, RunState state) : IDisposable
    {
        /// <summary>The change at <paramref name="done"/> starts now.</summary>
        public void Step(int done)
        {
            if (done == state.Done) return;
            state.Done = done;
            Write();
        }

        public void Write() => Try(() => store.SaveState(FileName, JsonSerializer.Serialize(state, Json)));

        public void Dispose() => Try(() => store.ClearState(FileName));
    }

    /// <summary>
    /// The note of a run that starts. The caller holds the change lock, so a note that is there already is of a run that was
    /// cut off, and no window has asked about it yet.
    /// </summary>
    /// <param name="values">The numbers of an apply (<see cref="ApplyOptions.Values"/>).</param>
    /// <param name="setup">The setup it belongs to (<see cref="ApplyOptions.Setup"/>).</param>
    internal static Entry Begin(BackupStore store, RunKind kind, IEnumerable<TweakDefinition> tweaks, Func<string, bool> inCatalog, IReadOnlyDictionary<string, long>? values = null,
        string? setup = null)
    {
        SetAside(store);
        var entry = new Entry(store, new RunState
        {
            Owner = store.UserSid, Kind = kind, Setup = setup,
            Changes = tweaks.Select(t => new PlannedChange(t.Id)
            {
                Page = t.DocId == t.Id ? null : t.DocId, Subject = t.Subject,
                Definition = inCatalog(t.Id) ? null : JsonSerializer.Serialize(t, TweakCatalog.JsonOptions),
                Value = values is not null && values.TryGetValue(t.Id, out var number) ? number : t.HasChosenValue ? t.WrittenValue : null,
            }).ToList(),
        });
        entry.Write();
        return entry;
    }

    /// <summary>
    /// The run that was cut off, null when there is none. Only while no other Tunero makes changes: its run is not cut off.
    /// The note moves aside, so the next run does not write over it.
    /// </summary>
    internal static InterruptedRun? Interrupted(BackupStore store)
    {
        SetAside(store);
        RunState? state = null;
        Try(() => state = store.ReadState(InterruptedFileName) is { } json ? JsonSerializer.Deserialize<RunState>(json, Json) : null);
        if (state is not { Format: <= RunState.CurrentFormat } run) return null;
        // Another account's own changes are not to be seen from here: it is told when it opens Tunero.
        if (run.Owner is { } owner && store.UserSid is { } sid && !owner.Equals(sid, StringComparison.OrdinalIgnoreCase)) return null;

        var done = new List<PlannedChange>();
        var open = new List<PlannedChange>();
        PlannedChange? half = null;
        for (var i = 0; i < run.Changes.Count; i++)
        {
            var change = run.Changes[i];
            var backup = BackupOf(change.TweakId);
            if (run.Kind == RunKind.Undo)
            {
                (backup is null ? done : open).Add(change);
                if (backup is not null && i == run.Done) half = change;
                continue;
            }
            var written = backup is not null && backup.LastApplied >= run.Started && backup.Entries.Exists(e => e.Applied is not null);
            if (written) done.Add(change);
            else if (i >= run.Done) open.Add(change);
            // Finished without a backup of this run: it was in place already or could not be applied, and was said so then.
            if (!written && i == run.Done && backup is not null) half = change;
        }
        if (open.Count > 0) return new InterruptedRun(run.Kind, run.Started, done, open) { HalfDone = half, Setup = run.Setup };
        Dismiss(store);
        return null;

        TweakBackup? BackupOf(string id)
        {
            try
            {
                return store.Get(id);
            }
            catch (BackupUnreadableException)
            {
                return null;
            }
        }
    }

    private static void SetAside(BackupStore store) => Try(() =>
    {
        if (store.ReadState(FileName) is not { } json) return;
        store.SaveState(InterruptedFileName, json);
        store.ClearState(FileName);
    });

    /// <summary>The user decided what happens with it.</summary>
    internal static void Dismiss(BackupStore store) => Try(() => store.ClearState(InterruptedFileName));

    private static void Try(Action io)
    {
        try
        {
            io();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Log.Warn("journal", ex.Message);
        }
    }
}
