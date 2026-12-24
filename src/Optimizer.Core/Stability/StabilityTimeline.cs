using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Stability;

public enum StabilityKind
{
    UnexpectedShutdown,
    StopError,
    HardwareError,
    GraphicsReset,
    GraphicsDriverError,
    DriveError,
    FileSystemError,
    ProgramCrash,
    ProgramHang,
    DriverBlocked,

    // Context: what changed on the PC
    WindowsUpdate,
    DriverInstall,
    TuneroChange,
    TuneroUndo,
}

/// <summary>
/// One line of the timeline: what happened on a day, once per kind, subject and code, with a count. Language-neutral: the
/// kind has its words in labels.json ("stability.kind.*").
/// </summary>
/// <param name="Time">The last time that day (UTC).</param>
/// <param name="Subject">The program, driver, device, drive letter, number of a disk, or update; a tweak id for a change of Tunero.</param>
/// <param name="Code">Stop code, driver version, KB number, or which kind of hardware or drive error it was (the enum's name).</param>
/// <param name="CloseToShutdown">Happened within the minutes before an unexpected shutdown. Close in time, never "the cause".</param>
public sealed record StabilityEntry(DateTime Time, StabilityKind Kind, string? Subject, string? Code, int Count, bool CloseToShutdown = false)
{
    public bool IsChange => Kind >= StabilityKind.WindowsUpdate;

    /// <summary>The label key of the kind.</summary>
    public string LabelKey => $"stability.kind.{char.ToLowerInvariant(Kind.ToString()[0])}{Kind.ToString()[1..]}";
}

/// <summary>A day of the user's calendar with its lines, newest first.</summary>
public sealed record StabilityDay(DateTime Date, IReadOnlyList<StabilityEntry> Entries);

/// <summary>The faults of the last 30 days day by day, with what changed on the PC in between.</summary>
/// <param name="Since">From when on Windows' System log has entries (UTC); null when unknown.</param>
/// <param name="Unread">Parts whose log could not be read, so that a missing line does not read as "nothing happened".</param>
public sealed record StabilityTimeline(IReadOnlyList<StabilityDay> Days, DateTime? Since, IReadOnlyList<StabilityKind> Unread)
{
    /// <summary>
    /// How long before the next start after a shutdown a fault still counts as close to it. Longer than the checks' rule,
    /// as this is only shown: people often turn a PC on again some minutes later.
    /// </summary>
    public static readonly TimeSpan CloseBy = TimeSpan.FromMinutes(15);

    /// <summary>How often a kind happened in all days.</summary>
    public int Count(params StabilityKind[] kinds) => Days.SelectMany(d => d.Entries).Where(e => kinds.Contains(e.Kind)).Sum(e => e.Count);

    /// <summary>Null when the event logs were not read at all.</summary>
    public static StabilityTimeline? Build(HardwareExtras? extras)
    {
        if (extras is null || extras is { UnexpectedShutdowns: null, Stability: null }) return null;
        var data = extras.Stability ?? new StabilityData();
        var shutdowns = extras.UnexpectedShutdowns;
        var lines = new List<StabilityEntry>();
        var unread = new List<StabilityKind>();

        void Faults<T>(IEnumerable<T>? events, StabilityKind kind, Func<T, StabilityEntry?> line)
        {
            if (events is null) unread.Add(kind);
            else lines.AddRange(events.Select(line).OfType<StabilityEntry>().Select(e => e with { CloseToShutdown = StabilityRules.BeforeShutdown(e.Time, shutdowns, CloseBy) }));
        }

        if (shutdowns is null) unread.Add(StabilityKind.UnexpectedShutdown);
        else
            lines.AddRange(shutdowns.Select(s => s.IsStopError
                ? new StabilityEntry(s.Time, StabilityKind.StopError, null, StopCodeCatalog.Format(s.BugcheckCode), 1)
                : new StabilityEntry(s.Time, StabilityKind.UnexpectedShutdown, null, null, 1)));
        Faults(data.HardwareErrors, StabilityKind.HardwareError, e => new(e.Time, StabilityKind.HardwareError, e.Device?.DisplayName, e.Part.ToString(), 1));
        // Several events of one fault are one line with one count.
        Faults(data.GraphicsEvents is { } g ? GraphicsIncident.From(g, data.ProgramFaults, shutdowns) : null, StabilityKind.GraphicsReset,
            i => new(i.Time, i.Confirmed ? StabilityKind.GraphicsReset : StabilityKind.GraphicsDriverError, i.Driver, null, 1));
        Faults(data.DriveEvents, StabilityKind.DriveError, e => e.Kind switch
        {
            // Written without any harm too, and Windows' own plan to look at a drive is no fault.
            DriveEventKind.PagingError or DriveEventKind.FileSystemScan => null,
            DriveEventKind.FileSystemDamage => new(e.Time, StabilityKind.FileSystemError, e.Volume, null, 1),
            _ => new(e.Time, StabilityKind.DriveError, e.Disk?.ToString(System.Globalization.CultureInfo.InvariantCulture), e.Kind.ToString(), 1),
        });
        Faults(data.ProgramFaults, StabilityKind.ProgramCrash, f => new(f.Time, f.Hang ? StabilityKind.ProgramHang : StabilityKind.ProgramCrash, f.Program, null, 1));
        Faults(data.RefusedDrivers?.Where(d => d.Refusal != DriverRefusal.WouldBlock), StabilityKind.DriverBlocked, d => new(d.Time, StabilityKind.DriverBlocked, d.DisplayName, null, 1));

        if (data.Changes is null) unread.Add(StabilityKind.WindowsUpdate);
        lines.AddRange((data.Changes ?? []).Select(c => new StabilityEntry(c.Time, c.Kind == SystemChangeKind.WindowsUpdate ? StabilityKind.WindowsUpdate : StabilityKind.DriverInstall, c.Subject, c.Code, 1)));
        lines.AddRange((extras.OwnChanges ?? []).Select(c => new StabilityEntry(c.Time, c.Undone ? StabilityKind.TuneroUndo : StabilityKind.TuneroChange, c.TweakId, null, 1)));

        var days = lines.GroupBy(e => e.Time.ToLocalTime().Date).OrderByDescending(d => d.Key)
            .Select(d => new StabilityDay(d.Key, d.GroupBy(e => (e.Kind, e.Subject, e.Code))
                .Select(g => g.MaxBy(e => e.Time)! with { Count = g.Count(), CloseToShutdown = g.Any(e => e.CloseToShutdown) })
                .OrderByDescending(e => e.Time).ThenBy(e => e.Kind).ToList())).ToList();
        return new StabilityTimeline(days, data.Since, unread);
    }
}
