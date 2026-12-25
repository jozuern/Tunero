using Optimizer.Core.Activity;
using Optimizer.Core.Tools;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>"Slow right now" and the log of the programs behind it, on made-up readings.</summary>
public sealed class SlowNowTests(ITestOutputHelper output)
{
    private const double Gb = 1024.0 * 1024 * 1024;
    private const int Own = 99;
    private static readonly DeviceKey Processor = new(DeviceKind.Processor, 0), Memory = new(DeviceKind.Memory, 0), DriveC = new(DeviceKind.Drive, 0), Card = new(DeviceKind.Gpu, 7);
    private static readonly DateTime Start = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static ProgramActivity Program(string image, double now, int pid = 10, bool ended = false) =>
        new(new ProgramIdentity(new ProgramKey(image), image, null, image, []), [new ProcessRef(pid, 1)], now, 0, 0, now, 0, null, ended);

    private static ActivityResult Reading(params (DeviceKey Device, ProgramActivity Program)[] use) =>
        new(use.GroupBy(u => u.Device).ToDictionary(g => g.Key, g => new DeviceActivity(g.Key, g.Select(u => u.Program).ToList(), 0, 0)), true, null);

    private static ActivityLog Log(params ActivityResult[] readings)
    {
        var log = new ActivityLog(Own);
        for (var i = 0; i < readings.Length; i++) log.Add(Start.AddSeconds(2 * i), readings[i]);
        return log;
    }

    private static SystemLoad Load(double available = 8, double commit = 10, double drive = 3, double? limit = 100, double use = 30, bool saver = false, double total = 16) =>
        new(total * Gb, available * Gb, commit * Gb, 20 * Gb, [new DriveLoad(0, "C:", drive), new DriveLoad(1, "D:", 0)]) { ProcessorLimit = limit, ProcessorUse = use, EnergySaver = saver };

    [Fact]
    public void ABusyButHealthyPcIsNotOverloaded()
    {
        // One reading at 100 % is a peak, not an overload.
        var report = SlowNow.Judge([Load(drive: 100), Load(), Load(), Load()], Log(Reading((Processor, Program("a.exe", 98))), Reading((Processor, Program("a.exe", 40))), Reading((Processor, Program("a.exe", 30)))));
        Assert.Empty(report.Causes);
        Assert.Equal(("C:", 27.25), (report.BusiestDrive!.Name, report.BusiestDrive.Busy));
        Assert.Equal(56, report.Processor!.Value, 1.0);
        Assert.Equal(8 * Gb, report.MemoryUsed);
        Assert.Empty(SlowNow.Judge([], Log()).Causes);
    }

    [Fact]
    public void FullMemoryNamesTheProgramWithTheMost()
    {
        var log = Log(Reading((Memory, Program("Memory Compression", 7 * Gb)), (Memory, Program("chrome.exe", 6.1 * Gb)), (Memory, Program("game.exe", 2 * Gb, 11))));
        var cause = Assert.Single(SlowNow.Judge([Load(available: 0.6)], log).Causes);
        Assert.Equal((SlowKind.Memory, "chrome.exe"), (cause.Kind, cause.Program!.Program.Name));
        Assert.Equal((15.4 * Gb, 16 * Gb, 6.1 * Gb), (cause.Value, cause.Total, cause.ProgramValue));
        // A tenth of 64 GB is plenty; nearly everything reserved is not.
        Assert.Empty(SlowNow.Judge([Load(available: 5, total: 64)], log).Causes);
        Assert.Equal(SlowKind.Commit, Assert.Single(SlowNow.Judge([Load(commit: 18.5)], log).Causes).Kind);
    }

    [Fact]
    public void ABusyDriveNamesItsProgramWhenOneIsKnown()
    {
        var cause = Assert.Single(SlowNow.Judge([Load(drive: 99), Load(drive: 95)], Log(Reading((DriveC, Program("OneDrive.exe", 40e6))), Reading((DriveC, Program("OneDrive.exe", 20e6))))).Causes);
        Assert.Equal((SlowKind.Drive, "C:", 97, "OneDrive.exe", 30e6), (cause.Kind, cause.Drive, cause.Value, cause.Program!.Program.Name, cause.ProgramValue));
        Assert.Null(Assert.Single(SlowNow.Judge([Load(drive: 99)], Log(Reading())).Causes).Program);
        // Plugged in while Tunero watched: no average yet.
        var stick = Load() with { Drives = [new DriveLoad(4, "E:", 100)] };
        Assert.Empty(SlowNow.Judge([Load(), stick], Log(Reading())).Causes);
    }

    /// <summary>Tunero's own work counts neither as load nor as a program.</summary>
    [Fact]
    public void TuneroNeverBlamesItself()
    {
        var own = SlowNow.Judge([Load()], Log(Reading((Processor, Program("Tunero.exe", 60, Own)), (Processor, Program("a.exe", 30)))));
        Assert.Empty(own.Causes);
        Assert.Equal(30, own.Processor);
        var busy = Assert.Single(SlowNow.Judge([Load()], Log(Reading((Processor, Program("Tunero.exe", 5, Own)), (Processor, Program("a.exe", 50)), (Processor, Program("b.exe", 40))))).Causes);
        Assert.Equal((SlowKind.Processor, 90, "a.exe", 50), (busy.Kind, busy.Value, busy.Program!.Program.Name, busy.ProgramValue));
    }

    /// <summary>What a program did before it ended is part of the average, and it is the one to name.</summary>
    [Fact]
    public void AProgramThatEndedMeanwhileStillCounts()
    {
        var readings = Enumerable.Range(0, 9).Select(_ => Reading((Processor, Program("cl.exe", 97)), (Processor, Program("a.exe", 1, 11)))).Append(Reading((Processor, Program("cl.exe", 0, ended: true)), (Processor, Program("a.exe", 1, 11))));
        var report = SlowNow.Judge([Load(use: 95)], Log([.. readings]));
        var cause = Assert.Single(report.Causes);
        Assert.Equal((SlowKind.Processor, "cl.exe", true), (cause.Kind, cause.Program!.Program.Name, cause.Program.Ended));
        Assert.Equal(88.3, report.Processor!.Value, 0.1);
        Assert.Equal(report.Processor, cause.Value);
    }

    /// <summary>Nobody could read the programs or the graphics engines: unknown, or Windows' own counter, but never 0 %.</summary>
    [Fact]
    public void WhatWasNotReadIsUnknownNotZero()
    {
        var none = SlowNow.Judge([Load(use: 40), Load(use: 60)], Log());
        Assert.Equal((50, null), (none.Processor, none.Gpu));
        Assert.Equal(SlowKind.Processor, Assert.Single(SlowNow.Judge([Load(use: 130)], Log()).Causes) is { Program: null, Value: 100 } busy ? busy.Kind : default);
        Assert.Null(SlowNow.Judge([Load() with { ProcessorUse = null }], Log()).Processor);
        Assert.Equal((null, null), (SlowNow.Judge([], Log()).Processor, SlowNow.Judge([], Log()).Gpu));
        // No program uses the card: that is 0 %. Without its counters it is not.
        Assert.Equal(0, SlowNow.Judge([Load()], Log(Reading((Processor, Program("a.exe", 5))))).Gpu);
        Assert.Null(SlowNow.Judge([Load()], Log(Reading((Processor, Program("a.exe", 5))) with { GpuAvailable = false })).Gpu);
    }

    [Fact]
    public void AHeldProcessorAndEnergySaverComeLastAndThreeAreEnough()
    {
        Assert.Equal((SlowKind.ProcessorHeld, 55), Assert.Single(SlowNow.Judge([Load(limit: 50), Load(limit: 60)], Log()).Causes) is var held ? (held.Kind, held.Value) : default);
        // At idle the counter says nothing, and a processor that is not read is no finding.
        Assert.Empty(SlowNow.Judge([Load(limit: 50, use: 3)], Log()).Causes);
        Assert.Empty(SlowNow.Judge([Load(limit: null)], Log()).Causes);
        Assert.Equal(SlowKind.EnergySaver, Assert.Single(SlowNow.Judge([Load(saver: true)], Log()).Causes).Kind);
        var all = SlowNow.Judge([Load(available: 0.5, drive: 99, limit: 50, saver: true)], Log(Reading((Processor, Program("a.exe", 95)), (Card, Program("a.exe", 97)))));
        Assert.Equal([SlowKind.Memory, SlowKind.Drive, SlowKind.Processor], all.Causes.Select(c => c.Kind));
        Assert.Equal(97, all.Gpu);
    }

    [Theory]
    [InlineData("0 C: D:", 2.0, 0, "C: D:", 98.0)]
    [InlineData("3", 100.0, 3, "", 0.0)]
    [InlineData("1 E:", 130.0, 1, "E:", 0.0)]
    public void DriveCountersAreNamedByNumberAndLetters(string instance, double idle, int disk, string name, double busy) =>
        Assert.Equal(new DriveLoad(disk, name, busy), DriveLoad.Parse(instance, idle));

    [Fact]
    public void TheSumOfAllDrivesIsNoDrive() => Assert.Null(DriveLoad.Parse("_Total", 50));

    /// <summary>Clearly busier than on its own average: a program that is busy all the time never is, and Tunero is left out.</summary>
    [Fact]
    public void TheReadingsInWhichAProgramWasBusierThanUsualAreListed()
    {
        ActivityResult Tick(double sync) => Reading((Processor, Program("sync.exe", sync)), (Processor, Program("game.exe", 50, 11)), (Processor, Program("Tunero.exe", sync, Own)));
        var busy = Assert.Single(Log(Tick(0), Tick(0), Tick(12), Tick(0), Tick(0), Tick(10), Tick(0), Tick(11)).BusyReadings());
        Assert.Equal("sync.exe", busy.Program.Name);
        Assert.Equal([false, false, true, false, false, true, false, true], busy.Busy);
        // A drive counts as well, from 5 MB per second on.
        busy = Assert.Single(Log(Reading((DriveC, Program("a.exe", 40e6)), (DriveC, Program("b.exe", 4e6))), Reading(), Reading(), Reading()).BusyReadings());
        Assert.Equal(("a.exe", 1), (busy.Program.Name, busy.Busy.Count(b => b)));
        Assert.Empty(Log().BusyReadings());
    }

    [Fact]
    public void TheLogForgetsTheOldestReadingsAndKeepsWhatEndedProgramsUsed()
    {
        var log = new ActivityLog(Own, capacity: 2);
        foreach (var now in new[] { 90.0, 10, 20 }) log.Add(Start, Reading((Processor, Program("a.exe", now))));
        Assert.Equal((2, 15), (log.Count, Assert.Single(log.Averages(Processor)).Average));
        log.Add(Start, Reading((Processor, Program("a.exe", 0, ended: true))));
        Assert.Equal((10, true), Assert.Single(log.Averages(Processor)) is var ended ? (ended.Average, ended.Program.Ended) : default);
    }

    /// <summary>Read-only: the counters of this PC have values that can be.</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public async Task TheCountersOfThisPcAreRead()
    {
        using var reader = new SystemLoadReader();
        await Task.Delay(1000);
        var load = reader.Read();
        output.WriteLine($"{load} drives: {string.Join(", ", load.Drives)}");
        Assert.InRange(load.MemoryAvailable, 1, load.MemoryTotal);
        Assert.InRange(load.Commit, 1, load.CommitLimit);
        Assert.All(load.Drives, d => Assert.InRange(d.Busy, 0, 100));
    }
}
