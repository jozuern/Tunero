using System.ComponentModel;
using System.Globalization;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Stability;

namespace Optimizer.Core.Startup;

/// <summary>One start of Windows as its own log has it.</summary>
/// <param name="At">When Windows began to start (UTC).</param>
public sealed record BootTime(DateTime At, TimeSpan Took)
{
    /// <summary>The two parts Windows splits it into (MainPathBootTime and BootPostBootTime); null when the event has none that add up to it.</summary>
    public (TimeSpan Main, TimeSpan After)? Parts { get; init; }
}

public enum BootTimesState
{
    /// <summary>The log could not be read: it needs administrator rights, or it is switched off.</summary>
    NotReadable,

    /// <summary>The log is readable and holds no start.</summary>
    NoneRecorded,

    Found,
}

/// <summary>The starts before and since entries were turned off on the Startup page.</summary>
/// <param name="Changes">How many entries were turned off or deleted since the first recorded start.</param>
/// <param name="First">When the first of them was turned off.</param>
/// <param name="Last">When the last of them was turned off: only starts after it count as since.</param>
/// <param name="Times">Both sides in seconds, with the interval of the difference (<see cref="RunComparer"/>, lower is better).</param>
public sealed record BootComparison(int Changes, DateTimeOffset First, DateTimeOffset Last, RunComparison Times);

/// <summary>
/// How long Windows took to start, from its own measurement: event 100 of the log
/// Microsoft-Windows-Diagnostics-Performance/Operational, field BootTime in milliseconds ("Windows has started up: Boot
/// Duration", provider manifest of Windows 11 build 26300). Only administrators can read the log. Windows does not promise
/// to record every start, and older Windows versions recorded mostly slow ones, so this is never called the average of all
/// starts, and an empty log says nothing about how fast the PC starts.
/// </summary>
public sealed record BootTimes(BootTimesState State, IReadOnlyList<BootTime> Starts)
{
    internal const string Channel = "Microsoft-Windows-Diagnostics-Performance/Operational";
    internal const string Filter = "*[System[Provider[@Name='Microsoft-Windows-Diagnostics-Performance'] and EventID=100]]";

    /// <summary>The most starts that are read; the comparison needs the ones before a change as well.</summary>
    private const int Most = 60;

    /// <summary>A longer value is a damaged event or a PC that waited for somebody, not a start.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    public static readonly BootTimes NotReadable = new(BootTimesState.NotReadable, []);

    /// <summary>The recorded starts, the oldest first. A start right after an update or the setup of Windows is left out: Windows marks it, and it takes longer.</summary>
    public static BootTimes Read(IEventLog log)
    {
        IReadOnlyList<LoggedEvent> events;
        try
        {
            events = log.Read(Channel, Filter, Most);
        }
        catch (Win32Exception ex)
        {
            Log.Debug("startup", $"start times not readable: {ex.Message}");
            return NotReadable;
        }
        var starts = events.Where(e => e.Id == 100 && !IsTrue(e.Text("BootIsRebootAfterInstall"))).Select(Start).OfType<BootTime>()
            .DistinctBy(s => s.At).OrderBy(s => s.At).ToList();
        return new BootTimes(starts.Count == 0 ? BootTimesState.NoneRecorded : BootTimesState.Found, starts);
    }

    private static BootTime? Start(LoggedEvent e)
    {
        if (e.Number("BootTime") is not { } ms || ms <= 0 || ms > Longest.TotalMilliseconds) return null;
        // The event itself is written minutes later, once Windows has settled.
        var at = DateTime.TryParse(e.Text("BootStartTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var began)
            && began <= e.Time && e.Time - began < TimeSpan.FromDays(1) ? began : e.Time;
        return new BootTime(at, TimeSpan.FromMilliseconds(ms))
        {
            Parts = e.Number("MainPathBootTime") is { } main and > 0 && e.Number("BootPostBootTime") is { } after and >= 0 && Math.Abs((double)main + after - ms) <= 1000
                ? (TimeSpan.FromMilliseconds(main), TimeSpan.FromMilliseconds(after)) : null,
        };
    }

    private static bool IsTrue(string? value) => value is "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The starts before the first of these changes and after the last one; starts in between belong to neither side. Null
    /// without a change that the recorded starts reach back to.
    /// </summary>
    public BootComparison? Since(IEnumerable<DateTimeOffset> turnedOff)
    {
        if (Starts.Count == 0) return null;
        var changes = turnedOff.Where(t => t.UtcDateTime > Starts[0].At).Order().ToList();
        if (changes.Count == 0) return null;
        var before = Starts.Where(s => s.At < changes[0].UtcDateTime).Select(s => s.Took.TotalSeconds).ToList();
        var after = Starts.Where(s => s.At > changes[^1].UtcDateTime).Select(s => s.Took.TotalSeconds).ToList();
        return new BootComparison(changes.Count, changes[0], changes[^1], RunComparer.Compare(before, after, higherIsBetter: false));
    }
}
