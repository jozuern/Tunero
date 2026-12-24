using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Tests;

/// <summary>The throttle check's run and the cooling test, on fakes: nothing waits and the processor stays idle.</summary>
public sealed class ThrottleRunTests
{
    private sealed class FakeSampler : IThrottleSampler
    {
        public int Taken;
        public ThrottleSample Sample() => new(DateTime.UtcNow, 100, Taken++ < 10 ? 140 : 120, 99, []);
        public void Dispose() { }
    }

    private sealed class FakeLoad : IDisposable
    {
        public bool Ended;
        public void Dispose() => Ended = true;
    }

    private static ThrottleRun Run(FakeSampler sampler, FakeLoad? load, params ProcessorHeat?[] heats)
    {
        var next = 0;
        return new ThrottleRun(sampler)
        {
            LoadProcessor = load is null ? null : () => load,
            ReadHeat = () => Task.FromResult(heats.Length == 0 ? null : heats[Math.Min(next++, heats.Length - 1)]),
            Wait = (_, ct) => ct.IsCancellationRequested ? Task.FromCanceled(ct) : Task.CompletedTask,
        };
    }

    [Fact]
    public async Task ACoolingTestThatStaysBelowTheLimitRunsToTheEnd()
    {
        var load = new FakeLoad();
        var result = await Run(new FakeSampler(), load, new(70, 30), new(84, 16), new(82, 18)).RunAsync(60, null, default);
        Assert.True(load.Ended);
        Assert.Equal((60, true, false), (result.Samples, result.OwnLoad, result.StoppedAtLimit));
        Assert.Equal((84, 16), (result.CpuMaxTempC, result.CpuLimitDistanceC));
        Assert.Equal((140, 120), (result.CpuSpeedStart, result.CpuSpeedEnd));
        Assert.True(result.CpuJudged);
    }

    /// <summary>One reading at the limit is the first moment of a load; two in a row end it.</summary>
    [Fact]
    public async Task TheLoadEndsAtTheLimitTemperature()
    {
        var load = new FakeLoad();
        var result = await Run(new FakeSampler(), load, new(100, 0), new(97, 3), new(99, 1), new(100, 0)).RunAsync(120, null, default);
        Assert.Equal((8, true, true), (result.Samples, result.StoppedAtLimit, load.Ended));
        Assert.Null(result.CpuSpeedStart); // start and end would be the same seconds
    }

    [Fact]
    public async Task AGameIsNotStoppedByATemperature()
    {
        var result = await Run(new FakeSampler(), null, new ProcessorHeat(100, 0)).RunAsync(20, null, default);
        Assert.Equal((20, false, false), (result.Samples, result.OwnLoad, result.StoppedAtLimit));
        Assert.Null(result.CpuSpeedStart);
    }

    [Fact]
    public async Task StopEndsTheLoadAndKeepsWhatWasMeasured()
    {
        using var cancel = new CancellationTokenSource();
        var load = new FakeLoad();
        var sampler = new FakeSampler();
        var run = new ThrottleRun(sampler)
        {
            LoadProcessor = () => load,
            Wait = (_, ct) =>
            {
                if (sampler.Taken == 12) cancel.Cancel();
                return ct.IsCancellationRequested ? Task.FromCanceled(ct) : Task.CompletedTask;
            },
        };
        var result = await run.RunAsync(120, null, cancel.Token);
        Assert.Equal((12, true), (result.Samples, load.Ended));
        Assert.Null(result.CpuMaxTempC);
    }

    [Fact]
    public async Task AFailedReadingEndsTheLoadToo()
    {
        var load = new FakeLoad();
        var run = new ThrottleRun(new FakeSampler()) { LoadProcessor = () => load, Wait = (_, _) => Task.CompletedTask, ReadHeat = () => throw new InvalidOperationException() };
        await Assert.ThrowsAsync<InvalidOperationException>(() => run.RunAsync(10, null, default));
        Assert.True(load.Ended);
    }

    [Fact]
    public void TheHeatComesFromTheProcessorsSensorsOnly()
    {
        static SensorReading Reading(string sensor, float? value, string hardware = "Cpu", string type = "Temperature") => new("/x/0", "x", hardware, sensor, type, value, value);
        Assert.Equal(new ProcessorHeat(81, 17), ProcessorHeat.From([Reading("CPU Core #1", 81), Reading("CPU Core #2", 60), Reading("CPU Core #1 Distance to TjMax", 19), Reading("CPU Core #2 Distance to TjMax", 17), Reading("GPU Core", 90, "GpuNvidia"), Reading("CPU Total", 100, type: "Load")]));
        var amd = ProcessorHeat.From([Reading("Core (Tctl/Tdie)", 95)])!;
        Assert.Equal((null, true), (amd.LimitDistanceC, amd.AtLimit));
        Assert.False(new ProcessorHeat(96, 4).AtLimit); // its own limit counts before Tunero's line
        // Without the driver the library lists the sensors with nothing in them.
        Assert.Null(ProcessorHeat.From([Reading("CPU Core #1", 0), Reading("CPU Core #2", null)]));
    }

    /// <summary>One thread for a moment: the load ends by itself when nobody stops it, and at once when it is stopped.</summary>
    [Fact]
    public void TheLoadEndsByItself()
    {
        using var load = new ProcessorLoad(TimeSpan.FromMilliseconds(30), threads: 1);
        Assert.True(SpinWait.SpinUntil(() => !load.IsRunning, TimeSpan.FromSeconds(10)));
        var stopped = new ProcessorLoad(TimeSpan.FromMinutes(1), threads: 1);
        stopped.Dispose();
        Assert.False(stopped.IsRunning);
    }

    private static ThrottleResult Result(int daysAgo, bool own) => new(DateTimeOffset.Now.AddDays(-daysAgo), 120, 0, 100, 0.9,
        new Dictionary<string, double> { [ThrottleReason.Thermal] = own ? 0 : 0.6, [ThrottleReason.PowerLimit] = 0 }, own ? 40 : 88) { OwnLoad = own, CpuMaxTempC = own ? 82 : null };

    [Fact]
    public void ACheckIsComparedWithOneOfTheSameLoad()
    {
        var game = Result(3, false);
        var cooling = Result(2, true);
        Assert.Same(game, HealthStore.Before([Result(1, false), cooling, game]));
        Assert.Null(HealthStore.Before([Result(1, true), game]));
        Assert.Null(HealthStore.Before([]));
    }

    /// <summary>A cooling test after a hot graphics card in a game must not make that finding disappear.</summary>
    [Fact]
    public void ACoolingTestKeepsWhatAGameShowedAboutTheGraphicsCard()
    {
        Finding F23(ThrottleResult last, ThrottleResult? game) => Assert.Single(new ThrottleCheck().Evaluate(
            new HardwareProfile { Os = TestData.Os(), Firmware = TestData.Firmware(), Extras = new HardwareExtras { LastThrottle = last, LastGameThrottle = game } }, CatalogData.Current));
        var finding = F23(Result(0, true), Result(5, false));
        Assert.Equal((FindingStatus.Problem, "gpuThermal"), (finding.Status, finding.Variant));
        Assert.Contains(finding.Facts, f => f.LabelKey == "fact.gpuMeasuredAt");
        Assert.Contains(finding.Facts, f => f is { LabelKey: "fact.cpuMaxTemp", Value: "82 °C" });
        Assert.Equal(FindingStatus.Ok, F23(Result(0, true), Result(60, false)).Status);
        Assert.Equal(FindingStatus.Ok, F23(Result(0, true), null).Status);
        // The link under load comes from the check with the game.
        var extras = new HardwareExtras { LastThrottle = Result(0, true), LastGameThrottle = Result(5, false) };
        Assert.Same(extras.LastGameThrottle, extras.GraphicsThrottle);
    }
}
