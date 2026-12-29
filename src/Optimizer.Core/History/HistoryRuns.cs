namespace Optimizer.Core.History;

/// <summary>What a record is, for the filter of the Changes page.</summary>
public enum HistoryKind { Scan, Change, Undo, Reapply, Cleanup, AppRemoved, ProgramUninstalled, Driver, QuickFix, Updated }

/// <summary>Which records to list. The days are the reader's local days, both included; null leaves that side open.</summary>
public sealed record HistoryFilter(DateOnly? From = null, DateOnly? To = null, IReadOnlySet<HistoryKind>? Kinds = null)
{
    internal bool Includes(HistoryRecord r)
    {
        var day = DateOnly.FromDateTime(r.Time.LocalDateTime);
        return (From is null || day >= From) && (To is null || day <= To) && (Kinds is null || Kinds.Contains(HistoryRuns.KindOf(r)));
    }
}

/// <summary>What was done in one go, or one scan or update of Tunero (<see cref="Id"/> null).</summary>
/// <param name="Records">The run's records the filter leaves, in the order they happened.</param>
public sealed record HistoryRun(string? Id, IReadOnlyList<HistoryRecord> Records)
{
    public DateTimeOffset Started => Records[0].Time;
    public HistorySource? Source => (Records[0] as ActionRecord)?.Source;
    public string? Account => Records[0].Account;
}

/// <summary>The history as the Changes page lists it: by run, the latest first.</summary>
public static class HistoryRuns
{
    public static HistoryKind KindOf(HistoryRecord record) => record switch
    {
        ScanRecord => HistoryKind.Scan,
        ChangeRecord => HistoryKind.Change,
        UndoRecord => HistoryKind.Undo,
        ReapplyRecord => HistoryKind.Reapply,
        CleanupRecord => HistoryKind.Cleanup,
        AppRemovedRecord => HistoryKind.AppRemoved,
        ProgramUninstalledRecord => HistoryKind.ProgramUninstalled,
        DriverRecord => HistoryKind.Driver,
        QuickFixRecord => HistoryKind.QuickFix,
        UpdatedRecord => HistoryKind.Updated,
        _ => throw new ArgumentOutOfRangeException(nameof(record), record.GetType().Name, null),
    };

    public static IReadOnlyList<HistoryRun> From(IEnumerable<HistoryRecord> records, HistoryFilter? filter = null)
    {
        var runs = new List<HistoryRun>();
        var known = new Dictionary<string, List<HistoryRecord>>(StringComparer.Ordinal);
        foreach (var r in records.Where(r => filter?.Includes(r) ?? true).OrderBy(r => r.Time))
        {
            var id = r is ActionRecord { Run.Length: > 0 } a ? a.Run : null;
            if (id is not null && known.TryGetValue(id, out var run))
            {
                run.Add(r);
                continue;
            }
            var list = new List<HistoryRecord> { r };
            if (id is not null) known[id] = list;
            runs.Add(new HistoryRun(id, list));
        }
        runs.Reverse();
        return runs;
    }
}
