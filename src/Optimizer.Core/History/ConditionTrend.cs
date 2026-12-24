using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.History;

/// <summary>An earlier value of something that wears out, from the oldest scan that has it.</summary>
/// <param name="Since">When that scan was.</param>
public sealed record EarlierValue(DateTimeOffset Since, long Value);

/// <summary>How the battery and the drives changed over the scans in the history: read back, nothing is measured for it.</summary>
public static class ConditionTrend
{
    /// <summary>Over a shorter time the difference is mostly how the battery and the drive estimate it.</summary>
    public const int LeastDays = 30;

    /// <summary>What a full charge held at the first scan of this battery, in mWh; null when that is less than a month ago or not known.</summary>
    public static EarlierValue? Battery(IEnumerable<HistoryRecord> history, BatteryHealth? battery, DateTimeOffset now) =>
        battery is null ? null
        : First(history, now, s => s.Facts.Battery is { } b && b.New == battery.DesignedMwh ? b.Full : null);

    /// <summary>How much of a drive's rated writes was used at its first scan, in percent. Drives of the same name cannot be told apart.</summary>
    public static EarlierValue? Wear(IEnumerable<HistoryRecord> history, string drive, int? wearNow, DateTimeOffset now) =>
        // Wear never goes back: a lower value now is another drive of the same name.
        wearNow is not { } today ? null
        : First(history, now, s => s.Facts.Drives?.Where(d => d.Name == drive).ToList() is [{ Wear: { } wear }] ? wear : null) is { } first && first.Value <= today ? first : null;

    private static EarlierValue? First(IEnumerable<HistoryRecord> history, DateTimeOffset now, Func<ScanRecord, long?> value) =>
        history.OfType<ScanRecord>().OrderBy(s => s.Time).Select(s => value(s) is { } v ? new EarlierValue(s.Time, v) : null).FirstOrDefault(v => v is not null) is { } first
        && (now - first.Since).TotalDays >= LeastDays ? first : null;
}
