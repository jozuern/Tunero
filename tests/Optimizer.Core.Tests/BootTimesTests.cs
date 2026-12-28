using Optimizer.Core.Actions;
using Optimizer.Core.Measure;
using Optimizer.Core.Stability;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

/// <summary>How long Windows took to start (event 100 of Diagnostics-Performance) and the setting that opens apps again, from made-up events and the registry sandbox.</summary>
public class BootTimesTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 7, 0, 0, DateTimeKind.Utc);

    /// <summary>An event 100 written two minutes after Windows began to start.</summary>
    private static LoggedEvent Start(DateTime began, string ms, string afterInstall = "false")
    {
        var written = began.AddMinutes(2);
        return LoggedEvent.Parse($"""
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='Microsoft-Windows-Diagnostics-Performance'/><EventID>100</EventID>
            <Level>4</Level><TimeCreated SystemTime='{written:yyyy-MM-ddTHH:mm:ss.fffffffZ}'/><EventRecordID>1</EventRecordID><Channel>{BootTimes.Channel}</Channel><Computer>PC</Computer></System>
            <EventData><Data Name='BootStartTime'>{began:yyyy-MM-ddTHH:mm:ss.fffffffZ}</Data><Data Name='BootTime'>{ms}</Data><Data Name='BootIsRebootAfterInstall'>{afterInstall}</Data></EventData></Event>
            """) ?? throw new InvalidDataException("the made-up event");
    }

    private static BootTimes Read(params LoggedEvent[] events) => BootTimes.Read(new FakeEventLog { Results = { [BootTimes.Filter] = [.. events] } });

    [Fact]
    public void TheEventGivesTheTimeAndWhenWindowsBegan()
    {
        var times = Read(FakeEventLog.Load("diagperf-100.constructed"));
        Assert.Equal(BootTimesState.Found, times.State);
        var start = Assert.Single(times.Starts);
        Assert.Equal(TimeSpan.FromMilliseconds(34857), start.Took);
        Assert.Equal(new DateTime(2026, 12, 20, 17, 58, 10, DateTimeKind.Utc), start.At, TimeSpan.FromSeconds(1));
        Assert.Equal(DateTimeKind.Utc, start.At.Kind);
        Assert.Equal((TimeSpan.FromMilliseconds(12657), TimeSpan.FromMilliseconds(22200)), start.Parts);
        // An event without the two parts, or with some that do not add up, still has its time.
        Assert.Null(Assert.Single(Read(Start(Day, "40000")).Starts).Parts);
    }

    /// <summary>Without administrator rights the log cannot be read, which is not the same as no recorded start.</summary>
    [Fact]
    public void NotReadableAndNothingRecordedAreTold()
    {
        Assert.Equal(BootTimesState.NotReadable, BootTimes.Read(new FakeEventLog { Fails = { BootTimes.Filter } }).State);
        Assert.Equal(BootTimesState.NoneRecorded, Read().State);
    }

    /// <summary>The oldest first; the start after an installation, a value that makes no sense and a repeated event are left out.</summary>
    [Fact]
    public void OnlyOrdinaryStartsCount()
    {
        var times = Read(Start(Day.AddDays(3), "30000"), Start(Day.AddDays(2), "90000", afterInstall: "true"), Start(Day.AddDays(1), "0"), Start(Day.AddDays(1), "abc"),
            Start(Day.AddDays(1), "7200000"), Start(Day, "40000"), Start(Day, "40000"));
        Assert.Equal([40, 30], times.Starts.Select(s => s.Took.TotalSeconds));
        Assert.Equal(BootTimesState.NoneRecorded, Read(Start(Day, "90000", afterInstall: "true")).State);
    }

    /// <summary>Starts between the first and the last change belong to neither side; a change from before the first recorded start says nothing.</summary>
    [Fact]
    public void StartsAreComparedBeforeTheFirstAndAfterTheLastChange()
    {
        var events = new List<LoggedEvent>();
        for (var i = 0; i < 5; i++) events.Add(Start(Day.AddDays(i), $"{60000 + i * 100}"));
        events.Add(Start(Day.AddDays(5.5), "50000")); // between the two changes
        for (var i = 7; i < 12; i++) events.Add(Start(Day.AddDays(i), $"{40000 + i * 100}"));
        var times = Read([.. events]);

        Assert.Null(times.Since([]));
        Assert.Null(times.Since([new DateTimeOffset(Day.AddDays(-3))]));

        var c = times.Since([new DateTimeOffset(Day.AddDays(6)), new DateTimeOffset(Day.AddDays(-3)), new DateTimeOffset(Day.AddDays(5))])!;
        Assert.Equal((2, new DateTimeOffset(Day.AddDays(5)), new DateTimeOffset(Day.AddDays(6))), (c.Changes, c.First, c.Last));
        Assert.Equal((5, 5, Comparison.Better), (c.Times.BeforeRuns, c.Times.AfterRuns, c.Times.Result));

        // One start since the change is no comparison.
        Assert.Equal(Comparison.NotEnoughRuns, times.Since([new DateTimeOffset(Day.AddDays(10.5))])!.Times.Result);
    }

    [Fact]
    public void AppsComeBackOnlyWhenTheUserTurnedItOn()
    {
        using var r = new SandboxRegistry();
        Assert.False(RestartApps.IsOn(r));
        RegistryValue.Write(r, Hive.User, StartupScanner.Winlogon, "RestartApps", "dword", "0");
        Assert.False(RestartApps.IsOn(r));
        RegistryValue.Write(r, Hive.User, StartupScanner.Winlogon, "RestartApps", "dword", "1");
        Assert.True(RestartApps.IsOn(r));
    }
}
