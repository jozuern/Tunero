using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Stability;

/// <summary>
/// Counting rules the stability checks share. Windows writes several events for one fault, so faults close together count
/// once, and a day is a day on the user's clock. How many of a kind make a note or a problem is our own judgment: no maker
/// names such numbers, and each check's page says what ours are.
/// </summary>
public static class StabilityRules
{
    /// <summary>Faults followed by an unexpected shutdown within this time count as close to it. The shutdown's time is that of the next start.</summary>
    public static readonly TimeSpan CloseToShutdown = TimeSpan.FromMinutes(5);

    /// <summary>
    /// One time per fault, newest first: events that follow each other within <paramref name="gap"/> belong together. The
    /// time is that of the first event.
    /// </summary>
    public static IReadOnlyList<DateTime> Incidents(IEnumerable<DateTime> times, TimeSpan gap)
    {
        var incidents = new List<DateTime>();
        DateTime? last = null;
        foreach (var t in times.Order())
        {
            if (last is null || t - last > gap) incidents.Add(t);
            last = t;
        }
        incidents.Reverse();
        return incidents;
    }

    /// <summary>The most on one day of the user's calendar.</summary>
    public static int MostPerDay(IEnumerable<DateTime> times) => times.GroupBy(t => t.ToLocalTime().Date).Select(g => g.Count()).DefaultIfEmpty(0).Max();

    /// <summary>On how many days.</summary>
    public static int DaysWith(IEnumerable<DateTime> times) => times.Select(t => t.ToLocalTime().Date).Distinct().Count();

    public static bool BeforeShutdown(DateTime time, IReadOnlyList<UnexpectedShutdown>? shutdowns, TimeSpan? within = null) =>
        shutdowns?.Any(s => s.Time >= time && s.Time - time <= (within ?? CloseToShutdown)) == true;

    public static bool OnDayOfShutdown(DateTime time, IReadOnlyList<UnexpectedShutdown>? shutdowns) =>
        shutdowns?.Any(s => s.Time.ToLocalTime().Date == time.ToLocalTime().Date) == true;

    /// <summary>
    /// Windows updates and driver installs of the week before something began, newest first, at most three; the newest update
    /// is one of them, since the page has a step for it. Only when it was quiet for a week before that and what was read
    /// covers it: otherwise nobody can say that it began then.
    /// </summary>
    /// <param name="since">From when on everything of this kind was read (<see cref="StabilityData.StartOf"/>).</param>
    public static IReadOnlyList<SystemChange> InstalledBefore(DateTime first, IReadOnlyList<SystemChange>? changes, DateTime? since)
    {
        if (changes is null || since is not { } start || (first - start).TotalDays < BeforeAndAfter.LeastDays) return [];
        var all = changes.Where(c => c.Time <= first && (first - c.Time).TotalDays <= BeforeAndAfter.LeastDays).DistinctBy(c => (c.Subject, c.Code)).ToList();
        return all.FindIndex(c => c.Kind == SystemChangeKind.WindowsUpdate) is >= 3 and var update ? [all[0], all[1], all[update]] : all.Take(3).ToList();
    }
}

/// <summary>One graphics fault: everything Windows and the driver logged about it within two minutes.</summary>
/// <param name="Confirmed">
/// The picture was really gone or a program went down with it: Windows reset the card, found no picture, or a program
/// crashed or the PC went off at that moment. Without that there is only a driver error whose meaning NVIDIA does not publish.
/// </param>
public sealed record GraphicsIncident(DateTime Time, bool Confirmed, bool BeforeShutdown, string? Driver)
{
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(2);

    public static IReadOnlyList<GraphicsIncident> From(IEnumerable<GraphicsEvent> events, IReadOnlyList<ProgramFault>? programs, IReadOnlyList<UnexpectedShutdown>? shutdowns)
    {
        // A report the user asked for says that the user saw a black screen, not that Windows did.
        var faults = events.Where(e => e.Kind != GraphicsEventKind.ReportedByUser).OrderBy(e => e.Time).ToList();
        var list = new List<GraphicsIncident>();
        for (var i = 0; i < faults.Count;)
        {
            var from = i++;
            while (i < faults.Count && faults[i].Time - faults[i - 1].Time <= Gap) i++;
            var group = faults[from..i];
            var off = StabilityRules.BeforeShutdown(group[^1].Time, shutdowns);
            var confirmed = off || group.Any(e => e.Kind != GraphicsEventKind.DriverError)
                || programs?.Any(p => !p.Hang && group.Any(e => (p.Time - e.Time).Duration() <= Gap)) == true;
            list.Add(new GraphicsIncident(group[0].Time, confirmed, off, group.Select(e => e.Driver).FirstOrDefault(d => d is not null)));
        }
        list.Reverse();
        return list;
    }
}
