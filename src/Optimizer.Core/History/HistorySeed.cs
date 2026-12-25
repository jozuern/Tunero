using Optimizer.Core.Backup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.History;

/// <summary>
/// The first lines of a history on a PC where Tunero was used before it kept one: the changes and undos the backups still
/// know. Without them the history would claim that nothing happened before. Failed changes, scans and removed apps of that
/// time are not in the backups, and neither are the changes of another account that are still in place: its own start
/// brings them (<see cref="HistoryStore.Start"/>).
/// </summary>
public static class HistorySeed
{
    /// <summary>Changes closer together than this were applied (or undone) in one go; older backups do not say it.</summary>
    private static readonly TimeSpan OneRun = TimeSpan.FromMinutes(1);

    /// <param name="resolve">The definition of a backup's tweak, for its title (<see cref="TweakEngine.Resolve(TweakBackup)"/>).</param>
    public static IReadOnlyList<HistoryRecord> Read(BackupStore backups, Func<TweakBackup, TweakDefinition?> resolve)
    {
        var records = new List<TweakRecord>();
        foreach (var b in backups.All()) records.Add(Record(new ChangeRecord { Tweak = b.TweakId }, b, b.Created));
        foreach (var (b, undone) in backups.Archived())
        {
            // A change that failed and was rolled back went to the same folder: it was never in place.
            if (b.Entries.All(e => e.Applied is null)) continue;
            records.Add(Record(new ChangeRecord { Tweak = b.TweakId }, b, b.Created));
            records.Add(Record(new UndoRecord { Tweak = b.TweakId }, b, undone < b.Created ? b.LastApplied : undone));
        }
        var ordered = records.OrderBy(r => r.Time).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var sameRun = i > 0 && ordered[i - 1].GetType() == ordered[i].GetType() && ordered[i - 1].Account == ordered[i].Account && ordered[i].Time - ordered[i - 1].Time <= OneRun;
            ordered[i] = ordered[i] with { Run = sameRun ? ordered[i - 1].Run : Guid.NewGuid().ToString("N") };
        }
        return ordered;

        TweakRecord Record(TweakRecord record, TweakBackup b, DateTimeOffset at)
        {
            var t = resolve(b);
            return record with
            {
                Time = at,
                App = b.AppVersion,
                Windows = b.AppliedOnVersion ?? (b.WindowsBuild > 0 ? b.WindowsBuild.ToString(System.Globalization.CultureInfo.InvariantCulture) : ""),
                Account = HistoryRecorder.AccountOf(b.Owner),
                Source = HistorySource.Backups,
                Page = HistoryRecorder.PageOf(t),
                Subject = HistoryRecorder.SubjectOf(t),
            };
        }
    }
}
