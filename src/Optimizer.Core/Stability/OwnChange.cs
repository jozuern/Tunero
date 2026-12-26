using System.Globalization;
using Optimizer.Core.Backup;
using Optimizer.Core.History;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Stability;

/// <summary>A change Tunero made or undid, from its backups: context for the faults, and Tunero is a suspect like any other.</summary>
/// <param name="Time">UTC.</param>
public sealed record OwnChange(DateTime Time, string TweakId, bool Undone)
{
    /// <summary>The page with its title, when that is not the id's own.</summary>
    public string? Page { get; init; }

    /// <summary>What a shared page is about here: the service, the startup entry, the game.</summary>
    public string? Subject { get; init; }
}

public static class OwnChanges
{
    /// <summary>The changes of the last 30 days that the backup store still knows, newest first. Undone ones count with both times.</summary>
    /// <param name="resolve">
    /// The definition of a backup's tweak (<see cref="TweakEngine.Resolve(TweakBackup)"/>): once a change built for this PC is
    /// undone, only its archived backup still knows its name.
    /// </param>
    public static IReadOnlyList<OwnChange> Read(BackupStore store, Func<TweakBackup, TweakDefinition?>? resolve = null, DateTime? now = null)
    {
        var since = (now ?? DateTime.UtcNow).AddDays(-StabilityReader.Days);
        var list = new List<OwnChange>();
        foreach (var b in store.All()) Applied(b);
        foreach (var (b, undone) in store.Archived())
        {
            // A change that failed and was rolled back went to the same folder: it was never in place.
            if (b.Entries.All(e => e.Applied is null)) continue;
            Applied(b);
            if (undone.UtcDateTime >= since) list.Add(Change(b, undone, undone: true));
        }
        // The task that applies reset changes again is no setting of Windows.
        return list.Where(c => c.TweakId != ReapplyTask.TweakId).OrderByDescending(c => c.Time).ToList();

        void Applied(TweakBackup b)
        {
            if (b.Created.UtcDateTime >= since) list.Add(Change(b, b.Created));
            // Applied again later, with other values or after an update reset it: that is a change too.
            if (b.LastApplied - b.Created > TimeSpan.FromMinutes(1) && b.LastApplied.UtcDateTime >= since) list.Add(Change(b, b.LastApplied));
        }

        OwnChange Change(TweakBackup b, DateTimeOffset at, bool undone = false)
        {
            var t = resolve?.Invoke(b);
            return new OwnChange(at.UtcDateTime, b.TweakId, undone) { Page = HistoryRecorder.PageOf(t), Subject = HistoryRecorder.SubjectOf(t) };
        }
    }
}

/// <summary>
/// How often something happened before the last changes made with Tunero and since. Only when both spans are at least a week
/// long: a day without a crash after a change says nothing. The order in time is a hint and no proof, and every text that
/// shows these numbers says so.
/// </summary>
/// <param name="Changed">Local day of the last changes.</param>
/// <param name="Undone">The last of them was an undo.</param>
public sealed record BeforeAndAfter(DateTime Changed, int Before, int DaysBefore, int After, int DaysAfter, bool Undone = false)
{
    public const int LeastDays = 7;

    /// <summary>It never happened before the changes and has happened since, and they are still in place: undoing them is a test.</summary>
    public bool OnlySince => !Undone && Before == 0 && After > 0;

    /// <param name="times">When it happened (UTC).</param>
    /// <param name="since">From when on all of them were read (UTC; <see cref="StabilityData.StartOf"/>).</param>
    public static BeforeAndAfter? Compare(IEnumerable<DateTime> times, IReadOnlyList<OwnChange>? changes, DateTime? since, DateTime now)
    {
        if (changes is not { Count: > 0 } || since is not { } start) return null;
        var (last, _, undone) = changes.MaxBy(c => c.Time)!;
        int before = (int)(last - start).TotalDays, after = (int)(now - last).TotalDays;
        if (before < LeastDays || after < LeastDays) return null;
        var all = times.Where(t => t >= start).ToList();
        return new BeforeAndAfter(last.ToLocalTime().Date, all.Count(t => t < last), before, all.Count(t => t >= last), after, undone);
    }

    /// <summary>The numbers as a fact value ("0 in the 12 days before 2026-12-05, 4 in the 18 days since").</summary>
    public string Fact() => Docs.Labels.Compose("beforeAndAfter", Text(Before), Text(DaysBefore), Changed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Text(After), Text(DaysAfter));

    private static string Text(int n) => n.ToString(CultureInfo.InvariantCulture);
}
