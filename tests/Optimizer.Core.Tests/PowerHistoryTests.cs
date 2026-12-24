using Optimizer.Core.Catalog;
using Optimizer.Core.Profiles;
using Optimizer.Core.Stability;

namespace Optimizer.Core.Tests;

/// <summary>What the lines Windows writes about a laptop's power say, and above all when they say nothing.</summary>
public class PowerHistoryTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
    private const long Full = 50_000;

    private static UsageProfile Battery => CatalogData.Current.Profiles.Profiles.Single(p => p.Id == "battery");

    private static PowerEvent E(PowerEventKind kind, DateTime at, bool? mains = null, long? left = null) =>
        new(at, kind) { OnMains = mains, RemainingMwh = left, FullMwh = left is null ? null : Full };

    private static LoggedEvent Logged(int id, params (string Name, string Value)[] fields) =>
        new("Microsoft-Windows-Kernel-Power", id, Now, fields.ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase), fields.Select(f => f.Value).ToList(), []);

    /// <summary>One day on battery: cable out at 8, screen off after <paramref name="hours"/> at <paramref name="watts"/>, cable in at 20.</summary>
    private static IEnumerable<PowerEvent> Day(DateTime day, double hours, double watts)
    {
        var start = day.Date.AddHours(8);
        var left = 48_000 - (long)(hours * watts * 1000);
        yield return E(PowerEventKind.Source, start, false, 48_000);
        yield return E(PowerEventKind.StandbyStart, start.AddHours(hours), null, left);
        yield return E(PowerEventKind.StandbyEnd, start.AddHours(12), false, left - 500);
        yield return E(PowerEventKind.Source, start.AddHours(12).AddMinutes(1), true, left - 500);
    }

    [Fact]
    public void TheSavedEventsAreUnderstood()
    {
        var unplugged = PowerHistory.Of(Logged(105, ("AcOnline", "false"), ("RemainingCapacity", "52000"), ("FullChargeCapacity", "70000")));
        Assert.Equal((PowerEventKind.Source, false, 52000L, 70000L), (unplugged!.Kind, unplugged.OnMains, unplugged.RemainingMwh, unplugged.FullMwh));
        var start = PowerHistory.Of(Logged(506, ("Reason", "12"), ("BatteryRemainingCapacityOnEnter", "52000"), ("BatteryFullChargeCapacityOnEnter", "70000")));
        Assert.Equal((PowerEventKind.StandbyStart, 52000L), (start!.Kind, start.RemainingMwh));
        var end = PowerHistory.Of(Logged(507, ("PowerStateAc", "0"), ("BatteryRemainingCapacityOnExit", "50800"), ("BatteryFullChargeCapacityOnExit", "70000")));
        Assert.Equal((PowerEventKind.StandbyEnd, false, 50800L), (end!.Kind, end.OnMains, end.RemainingMwh));
        var wake = PowerHistory.Of(Logged(107, ("TargetState", "5"), ("EffectiveState", "5"), ("WakeFromState", "5")));
        Assert.Equal((PowerEventKind.Wake, 5, 5), (wake!.Kind, wake.FromState, wake.TargetState));
    }

    /// <summary>"Unknown" is written as 0 or as the largest number, and old versions of the event have no capacity at all.</summary>
    [Theory]
    [InlineData("4294967295", "4294967295")]
    [InlineData("0", "0")]
    [InlineData("90000", "50000")]
    public void ImplausibleCapacitiesAreLeftOut(string left, string full)
    {
        var e = PowerHistory.Of(Logged(105, ("AcOnline", "true"), ("RemainingCapacity", left), ("FullChargeCapacity", full)));
        Assert.Equal((true, null, null), (e!.OnMains, e.RemainingMwh, e.FullMwh));
        Assert.Null(PowerHistory.Of(Logged(105, ("AcOnline", "true")))!.FullMwh);
    }

    [Fact]
    public void OnlyUnbrokenTimesOnBatteryCount()
    {
        var t = Now.AddDays(-1).Date;
        var history = new PowerHistory(
        [
            // Two hours at 8 W, reported twice as on battery.
            E(PowerEventKind.Source, t, false, 48_000), E(PowerEventKind.Source, t.AddHours(1), false, 40_000), E(PowerEventKind.StandbyStart, t.AddHours(2), null, 32_000),
            // Awake again, then shut down: how long it ran is not known.
            E(PowerEventKind.StandbyEnd, t.AddHours(3), false, 31_500), E(PowerEventKind.Stop, t.AddHours(4)), E(PowerEventKind.Start, t.AddHours(9)),
            E(PowerEventKind.Source, t.AddHours(10), true, 20_000),
            // On mains.
            E(PowerEventKind.StandbyStart, t.AddHours(11), null, 48_000), E(PowerEventKind.StandbyEnd, t.AddHours(12), true, 50_000), E(PowerEventKind.StandbyStart, t.AddHours(13), null, 50_000),
            // Two minutes say nothing.
            E(PowerEventKind.StandbyEnd, t.AddHours(14), false, 49_000), E(PowerEventKind.StandbyStart, t.AddHours(14).AddMinutes(2), null, 48_900),
        ], t);
        var session = Assert.Single(history.Sessions());
        Assert.Equal((2.0, 16_000L), (session.Hours, session.DrainedMwh));
        var use = BatteryUse.Of([session])!;
        Assert.Equal((8.0, 6.25), (use.Watts, use.Runtime.TotalHours));
        // Two hours are too few for a number.
        Assert.Null(history.Use());
    }

    private static PowerHistory Month(Func<DateTime, double> watts, double hours = 2) =>
        new(Enumerable.Range(1, 29).Reverse().SelectMany(d => Day(Now.AddDays(-d), hours, watts(Now.AddDays(-d)))).ToList(), Now.AddDays(-30));

    [Fact]
    public void BeforeAndAfterNeedsTwoLongEnoughSpans()
    {
        OwnChange Change(int daysAgo, string id = "battery.boostOffDc", bool undone = false) => new(Now.Date.AddDays(-daysAgo), id, undone);
        var changed = Now.Date.AddDays(-12);
        var history = Month(d => d < changed ? 10 : 8);

        var compared = history.Compare([Change(12)], Battery, Now);
        Assert.Equal((BatteryComparisonState.Compared, "battery.boostOffDc"), (compared.State, compared.TweakId));
        Assert.Equal((10.0, 8.0), (Math.Round(compared.Before!.Watts, 1), Math.Round(compared.After!.Watts, 1)));
        Assert.Equal((5.0, 6.2), (Math.Round(compared.Before.Runtime.TotalHours, 1), Math.Round(compared.After.Runtime.TotalHours, 1)));

        // Another subject, no change, a fresh change and a change at the start of the log: no number.
        Assert.Equal(BatteryComparisonState.NoChange, history.Compare([Change(12, "explorer.fileExtensions")], Battery, Now).State);
        Assert.Equal(BatteryComparisonState.NoChange, history.Compare(null, Battery, Now).State);
        Assert.Equal(BatteryComparisonState.TooShort, history.Compare([Change(3)], Battery, Now).State);
        Assert.Equal(BatteryComparisonState.TooShort, history.Compare([Change(27)], Battery, Now).State);
        // A second change in the week before the last one: neither side is "before".
        Assert.Equal(BatteryComparisonState.TooShort, history.Compare([Change(12), Change(15, "power.balancedPlan")], Battery, Now).State);
        // Ten minutes a day are no basis.
        Assert.Equal(BatteryComparisonState.TooLittleUse, Month(_ => 10, 0.17).Compare([Change(12)], Battery, Now).State);
        Assert.True(history.Compare([Change(12, undone: true)], Battery, Now).Undone);
    }

    [Fact]
    public void WakesTellHibernationFromSleepAndFromAStart()
    {
        PowerEvent Wake(int days, int from, int target) => new(Now.AddDays(-days), PowerEventKind.Wake) { FromState = from, TargetState = target };
        var standby = Now.AddDays(-2);
        var hibernated = Now.AddDays(-1);
        var history = new PowerHistory(
        [
            Wake(20, 5, 5), // too long ago
            Wake(10, 5, 5), Wake(9, 4, 4),
            Wake(8, 5, 6), // a start with fast startup
            E(PowerEventKind.StandbyStart, standby), E(PowerEventKind.StandbyEnd, standby.AddHours(5)),
            E(PowerEventKind.StandbyStart, standby.AddHours(6)), E(PowerEventKind.StandbyEnd, standby.AddHours(6).AddMinutes(1)), // the screen went off and on
            // Sleep that went on to hibernation is one wake, from hibernation.
            E(PowerEventKind.StandbyStart, hibernated), E(PowerEventKind.StandbyEnd, hibernated.AddHours(3)), new(hibernated.AddHours(3).AddSeconds(5), PowerEventKind.Sleep) { TargetState = 5 },
            new(hibernated.AddHours(9), PowerEventKind.Wake) { FromState = 5, TargetState = 5 },
        ], Now.AddDays(-30));
        Assert.Equal(new WakeSummary(2, 4, 14), history.Wakes(Now));
        Assert.Null(new PowerHistory([], Now.AddDays(-30)).Wakes(Now));
        // A log that begins three days ago does not speak of two weeks.
        Assert.Equal(new WakeSummary(1, 2, 3), (history with { Since = Now.AddDays(-3) }).Wakes(Now));
    }

    [Fact]
    public void StandbyLossNeedsSeveralNights()
    {
        var history = Month(_ => 8);
        var loss = history.Loss()!;
        // 500 of 50,000 mWh in the ten hours of each night.
        Assert.Equal((0.1, 29), (Math.Round(loss.PercentPerHour, 2), loss.Times));
        Assert.Null((history with { Events = history.Events.Take(8).ToList() }).Loss());
    }

    [Fact]
    public void AFullListBeginsAtItsOldestEvent()
    {
        var log = new FakeEventLog { Start = Now.AddDays(-90) };
        Assert.Equal(Now.AddDays(-30), PowerHistory.Read(log, Now).Since);
        log.Results[PowerHistory.Filter] = Enumerable.Range(0, PowerHistory.MostEvents).Select(i => Logged(42, ("TargetState", "4")) with { Time = Now.AddMinutes(-i) }).ToList();
        var history = PowerHistory.Read(log, Now);
        Assert.Equal(history.Events[0].Time, history.Since);
        Assert.True(history.Events[0].Time < history.Events[^1].Time);
    }
}
