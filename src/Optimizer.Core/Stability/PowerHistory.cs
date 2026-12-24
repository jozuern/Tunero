using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Profiles;

namespace Optimizer.Core.Stability;

public enum PowerEventKind
{
    /// <summary>The power cable was plugged in or pulled out (Kernel-Power 105).</summary>
    Source,

    /// <summary>Modern Standby began or ended (Kernel-Power 506 and 507).</summary>
    StandbyStart,
    StandbyEnd,

    /// <summary>The PC went to sleep or hibernation, or woke from it (Kernel-Power 42 and 107).</summary>
    Sleep,
    Wake,

    /// <summary>Windows started or shut down (Kernel-General 12 and 13).</summary>
    Start,
    Stop,
}

/// <summary>One line of Windows' own record of a laptop's power, from the System log.</summary>
/// <param name="Time">UTC.</param>
public sealed record PowerEvent(DateTime Time, PowerEventKind Kind)
{
    /// <summary>On mains (true) or on battery; null when the event does not say.</summary>
    public bool? OnMains { get; init; }

    /// <summary>What was left in the battery and what a full charge held then, in mWh; null when the event has no plausible values.</summary>
    public long? RemainingMwh { get; init; }
    public long? FullMwh { get; init; }

    /// <summary><see cref="PowerEventKind.Wake"/>: the state it woke from (4 sleep, 5 hibernation).</summary>
    public int? FromState { get; init; }

    /// <summary>The state that was asked for (4 sleep, 5 hibernation, 6 shutdown).</summary>
    public int? TargetState { get; init; }
}

/// <summary>Time the PC was awake and on battery, from one reading of the charge to the next.</summary>
public sealed record BatterySession(DateTime Start, DateTime End, long DrainedMwh, long FullMwh)
{
    public double Hours => (End - Start).TotalHours;
}

/// <summary>What the PC took from the battery while it was awake.</summary>
/// <param name="FullMwh">What a full charge held on average in that time.</param>
public sealed record BatteryUse(double Watts, double Hours, long FullMwh)
{
    /// <summary>How long a full battery lasts at this rate.</summary>
    public TimeSpan Runtime => TimeSpan.FromHours(FullMwh / 1000.0 / Watts);

    public static BatteryUse? Of(IReadOnlyCollection<BatterySession> sessions)
    {
        var hours = sessions.Sum(s => s.Hours);
        var drained = sessions.Sum(s => s.DrainedMwh);
        return hours <= 0 || drained <= 0 ? null : new BatteryUse(drained / 1000.0 / hours, hours, (long)sessions.Average(s => s.FullMwh));
    }
}

public enum BatteryComparisonState
{
    /// <summary>No change of the last 30 days has to do with the battery.</summary>
    NoChange,

    /// <summary>The time before the change or since is shorter than <see cref="BeforeAndAfter.LeastDays"/> days.</summary>
    TooShort,

    /// <summary>Too few hours on battery on one side.</summary>
    TooLittleUse,
    Compared,
}

/// <summary>
/// Battery use before the last change made with Tunero that has to do with the battery, and since. The two numbers come
/// together in time, nothing more: brightness, programs and the battery's age change too, and every text that shows them says so.
/// </summary>
/// <param name="Changed">When (UTC); null without such a change.</param>
public sealed record BatteryComparison(BatteryComparisonState State, DateTime? Changed = null, bool Undone = false, string? TweakId = null, BatteryUse? Before = null, BatteryUse? After = null);

/// <summary>How often the PC woke from hibernation instead of sleep.</summary>
/// <param name="Days">How many days the log covers, at most <see cref="PowerHistory.WakeDays"/>.</param>
public sealed record WakeSummary(int FromHibernation, int All, int Days);

/// <summary>What sleep (Modern Standby) on battery cost, as a share of a full charge.</summary>
public sealed record StandbyLoss(double PercentPerHour, int Times, double Hours);

/// <summary>
/// What the System log says about the power of a laptop in the last 30 days, oldest first. Windows writes these lines
/// itself: nothing measures in the background, and nothing is asked of the battery.
/// </summary>
/// <param name="Since">From when on the list is whole (UTC); null when the log is empty.</param>
public sealed record PowerHistory(IReadOnlyList<PowerEvent> Events, DateTime? Since)
{
    /// <summary>Wakes further back say nothing about how the laptop is set now.</summary>
    public const int WakeDays = 14;

    /// <summary>Fewer hours on battery than this on one side say more about what was done in them than about the settings.</summary>
    public const double LeastHours = 5;

    /// <summary>A shorter time off is Windows turning the screen off and on again, not a sleep anybody waits for.</summary>
    private static readonly TimeSpan LeastSleep = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan LeastSession = TimeSpan.FromMinutes(5), LongestSession = TimeSpan.FromHours(24);

    internal const int MostEvents = 4000;

    internal const string Filter = "*[System[(Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=42 or EventID=105 or EventID=107 or EventID=506 or EventID=507)"
        + " or Provider[@Name='Microsoft-Windows-Kernel-General'] and (EventID=12 or EventID=13)) and " + StabilityReader.Recent + "]]";

    public static PowerHistory Read(IEventLog log, DateTime? now = null)
    {
        const string system = "System";
        var found = log.Read(system, Filter, MostEvents);
        // A list that is full begins at its oldest event, not at the start of the log.
        var month = (now ?? DateTime.UtcNow).AddDays(-StabilityReader.Days);
        var from = found.Count >= MostEvents ? found.Min(e => e.Time) : log.Oldest(system) is { } oldest ? oldest > month ? oldest : month : (DateTime?)null;
        return new PowerHistory(found.Select(Of).OfType<PowerEvent>().OrderBy(e => e.Time).ToList(), from);
    }

    internal static PowerEvent? Of(LoggedEvent e) => (e.Id, e.Provider) switch
    {
        (12, _) => new PowerEvent(e.Time, PowerEventKind.Start),
        (13, _) => new PowerEvent(e.Time, PowerEventKind.Stop),
        (42, _) => new PowerEvent(e.Time, PowerEventKind.Sleep) { TargetState = (int?)e.Number("TargetState") },
        (107, _) => new PowerEvent(e.Time, PowerEventKind.Wake) { TargetState = (int?)e.Number("TargetState"), FromState = (int?)e.Number("WakeFromState") },
        (105, _) => Charged(new PowerEvent(e.Time, PowerEventKind.Source) { OnMains = Flag(e.Text("AcOnline")) }, e.Number("RemainingCapacity"), e.Number("FullChargeCapacity")),
        (506, _) => Charged(new PowerEvent(e.Time, PowerEventKind.StandbyStart), e.Number("BatteryRemainingCapacityOnEnter"), e.Number("BatteryFullChargeCapacityOnEnter")),
        (507, _) => Charged(new PowerEvent(e.Time, PowerEventKind.StandbyEnd) { OnMains = Flag(e.Text("PowerStateAc")) },
            e.Number("BatteryRemainingCapacityOnExit"), e.Number("BatteryFullChargeCapacityOnExit")),
        _ => null,
    };

    private static bool? Flag(string? text) => text?.ToUpperInvariant() switch
    {
        "TRUE" or "1" => true,
        "FALSE" or "0" => false,
        _ => null,
    };

    /// <summary>Unknown values are written as 0 or as the largest number there is: a full charge above 1000 Wh is no laptop's.</summary>
    private static PowerEvent Charged(PowerEvent e, long? remaining, long? full) =>
        full is > 0 and < 1_000_000 && remaining is >= 0 && remaining <= full * 11 / 10 ? e with { RemainingMwh = remaining, FullMwh = full } : e;

    /// <summary>
    /// The times awake on battery: from pulling the cable or waking up to the next sleep or the cable. Whatever happens in
    /// between that cannot be followed (a shutdown, hibernation, a start) ends the time without counting it.
    /// </summary>
    public IReadOnlyList<BatterySession> Sessions()
    {
        var list = new List<BatterySession>();
        PowerEvent? start = null;
        foreach (var e in Events)
        {
            switch (e.Kind)
            {
                // Some laptops report the same state twice: the time goes on.
                case PowerEventKind.Source when e.OnMains == false:
                    start ??= e;
                    break;
                case PowerEventKind.StandbyEnd when e.OnMains == false:
                    start = e;
                    break;
                case PowerEventKind.StandbyStart or PowerEventKind.Source when start is not null:
                    if (Session(start, e) is { } session) list.Add(session);
                    start = null;
                    break;
                default:
                    start = null;
                    break;
            }
        }
        return list;
    }

    private static BatterySession? Session(PowerEvent start, PowerEvent end) =>
        start is { RemainingMwh: { } from, FullMwh: { } full } && end.RemainingMwh is { } to && to <= from && end.Time - start.Time is var time && time >= LeastSession && time <= LongestSession
            ? new BatterySession(start.Time, end.Time, from - to, full) : null;

    /// <summary>What the laptop took from the battery while awake; null with less than <see cref="LeastHours"/> hours.</summary>
    public BatteryUse? Use() => BatteryUse.Of(Sessions()) is { } use && use.Hours >= LeastHours ? use : null;

    /// <param name="battery">The profile whose list says which tweaks have to do with the battery.</param>
    public BatteryComparison Compare(IReadOnlyList<OwnChange>? changes, UsageProfile? battery, DateTime now)
    {
        var last = changes?.Where(c => battery?.Entry(c.TweakId)?.Impact is not (null or 0)).MaxBy(c => c.Time);
        if (last is null) return new BatteryComparison(BatteryComparisonState.NoChange);
        // Several changes at once count from the first to the last: only the time before all of them and after all of them.
        var first = changes!.Where(c => battery?.Entry(c.TweakId)?.Impact is not (null or 0) && last.Time - c.Time < TimeSpan.FromDays(1)).Min(c => c.Time);
        var result = new BatteryComparison(BatteryComparisonState.TooShort, last.Time, last.Undone, last.TweakId);
        // An earlier change of the same kind would sit in the middle of "before".
        var earlier = changes!.Where(c => c.Time < first && battery?.Entry(c.TweakId)?.Impact is not (null or 0)).Select(c => (DateTime?)c.Time).Max();
        if (Since is not { } since) return result;
        var from = earlier is { } e && e > since ? e : since;
        if ((first - from).TotalDays < BeforeAndAfter.LeastDays || (now - last.Time).TotalDays < BeforeAndAfter.LeastDays) return result;
        var sessions = Sessions();
        var before = BatteryUse.Of(sessions.Where(s => s.Start >= from && s.End <= first).ToList());
        var after = BatteryUse.Of(sessions.Where(s => s.Start >= last.Time).ToList());
        return before is { Hours: >= LeastHours } && after is { Hours: >= LeastHours }
            ? result with { State = BatteryComparisonState.Compared, Before = before, After = after }
            : result with { State = BatteryComparisonState.TooLittleUse };
    }

    /// <summary>How the laptop woke in the last two weeks; null when it never did.</summary>
    public WakeSummary? Wakes(DateTime now)
    {
        if (Since is not { } since) return null;
        var from = now.AddDays(-WakeDays);
        if (since > from) from = since;
        int hibernation = 0, sleep = 0;
        for (var i = 0; i < Events.Count; i++)
        {
            var e = Events[i];
            if (e.Time < from) continue;
            // Target 6 is a shutdown: a start with fast startup reads the hibernation file too, and is no wake.
            if (e is { Kind: PowerEventKind.Wake, FromState: 5, TargetState: 5 }) hibernation++;
            else if (e is { Kind: PowerEventKind.Wake, FromState: >= 1 and <= 4 }) sleep++;
            else if (e.Kind == PowerEventKind.StandbyEnd && StandbyBegin(i) is { } begin && e.Time - begin.Time >= LeastSleep && !GoesOnToHibernate(i)) sleep++;
        }
        var all = hibernation + sleep;
        return all == 0 ? null : new WakeSummary(hibernation, all, Math.Max(1, (int)Math.Round((now - from).TotalDays)));
    }

    /// <summary>What sleep on battery costs; null below three times or ten hours, and on laptops without Modern Standby (Windows does not write it down there).</summary>
    public StandbyLoss? Loss()
    {
        double share = 0, hours = 0;
        var times = 0;
        for (var i = 1; i < Events.Count; i++)
        {
            if (Events[i] is not { Kind: PowerEventKind.StandbyEnd, OnMains: false, RemainingMwh: { } to } end) continue;
            // Only when nothing came between the two: a cable plugged in for an hour would hide what the sleep cost.
            if (Events[i - 1] is not { Kind: PowerEventKind.StandbyStart, RemainingMwh: { } from, FullMwh: { } full } begin || to > from) continue;
            if (end.Time - begin.Time < LeastSleep) continue;
            share += (double)(from - to) / full;
            hours += (end.Time - begin.Time).TotalHours;
            times++;
        }
        return times < 3 || hours < 10 ? null : new StandbyLoss(share / hours * 100, times, hours);
    }

    private PowerEvent? StandbyBegin(int end)
    {
        for (var i = end - 1; i >= 0; i--)
        {
            if (Events[i].Kind == PowerEventKind.StandbyStart) return Events[i];
            if (Events[i].Kind != PowerEventKind.Source) return null;
        }
        return null;
    }

    /// <summary>Windows leaves Modern Standby to hibernate: nobody opened the lid.</summary>
    private bool GoesOnToHibernate(int end) =>
        end + 1 < Events.Count && Events[end + 1] is { Kind: PowerEventKind.Sleep, TargetState: 5 } next && next.Time - Events[end].Time < TimeSpan.FromMinutes(2);
}
