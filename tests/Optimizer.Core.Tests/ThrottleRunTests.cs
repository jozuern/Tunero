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
        Assert.Equal((60, true, false, false), (result.Samples, result.OwnLoad, result.StoppedAtLimit, result.StoppedEarly));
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
        Assert.Equal((12, true, true), (result.Samples, load.Ended, result.StoppedEarly));
        Assert.Null(result.CpuMaxTempC);
    }

    /// <summary>Reading every sensor can take a while. The test then has fewer readings, but it never measures beyond its load.</summary>
    [Fact]
    public async Task TheTestEndsWithItsTimeAndNotWithItsReadings()
    {
        var clock = TimeSpan.Zero;
        var load = new FakeLoad();
        var run = new ThrottleRun(new FakeSampler())
        {
            LoadProcessor = () => load,
            Wait = (_, _) => { clock += TimeSpan.FromSeconds(1); return Task.CompletedTask; },
            ReadHeat = () => { clock += TimeSpan.FromSeconds(1); return Task.FromResult<ProcessorHeat?>(new(80, 20)); },
            Clock = () => clock,
        };
        var progress = new List<int>();
        var result = await run.RunAsync(300, new Now(p => progress.Add(p.Seconds)), default);
        Assert.Equal((200, 300, false), (result.Samples, result.Seconds, result.StoppedEarly));
        Assert.Equal(TimeSpan.FromSeconds(300), clock);
        Assert.Equal(300, progress[^1]);
    }

    private sealed class Now(Action<ThrottleProgress> report) : IProgress<ThrottleProgress>
    {
        public void Report(ThrottleProgress value) => report(value);
    }

    /// <summary>The PC slept: the processor cooled down meanwhile, so what comes after says nothing about the load before.</summary>
    [Fact]
    public async Task APauseOfThePcEndsACoolingTestWithoutAVerdict()
    {
        TimeSpan clock;
        ThrottleRun Sleeping(Func<IDisposable>? load)
        {
            clock = TimeSpan.Zero;
            var waits = 0;
            return new ThrottleRun(new FakeSampler())
            {
                LoadProcessor = load, Clock = () => clock,
                Wait = (_, _) => { clock += TimeSpan.FromSeconds(++waits == 31 ? 600 : 1); return Task.CompletedTask; },
            };
        }
        var load = new FakeLoad();
        var cooling = await Sleeping(() => load).RunAsync(120, null, default);
        Assert.Equal((30, 30, true, true), (cooling.Samples, cooling.Seconds, cooling.StoppedEarly, load.Ended));
        // A game goes on after it, and the time asleep is no time of the check.
        var game = await Sleeping(null).RunAsync(120, null, default);
        Assert.Equal((120, 120, false), (game.Samples, game.Seconds, game.StoppedEarly));
    }

    /// <summary>A driver that does not answer must neither hold the load nor the Stop button.</summary>
    [Fact]
    public async Task ATemperatureThatNeverComesHoldsNothingUp()
    {
        var asked = 0;
        var load = new FakeLoad();
        var run = new ThrottleRun(new FakeSampler())
        {
            LoadProcessor = () => load, Wait = (_, _) => Task.CompletedTask, HeatTimeout = TimeSpan.FromMilliseconds(20),
            ReadHeat = () => { asked++; return new TaskCompletionSource<ProcessorHeat?>().Task; },
        };
        var result = await run.RunAsync(30, null, default);
        Assert.Equal((30, 1, true), (result.Samples, asked, load.Ended));
        Assert.Null(result.CpuMaxTempC);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        var stopped = await new ThrottleRun(new FakeSampler())
        {
            LoadProcessor = () => load, Wait = (_, _) => Task.CompletedTask, ReadHeat = () => new TaskCompletionSource<ProcessorHeat?>().Task,
        }.RunAsync(30, null, cancel.Token).WaitAsync(TimeSpan.FromSeconds(4));
        Assert.True(stopped.StoppedEarly);
    }

    /// <summary>A counter that is not there is no "0 % limited": the processor's half of the check is then unknown.</summary>
    [Fact]
    public void WithoutTheCountersTheProcessorIsUnknown()
    {
        static ThrottleResult Of(double? limit, double? use, int known = 0) => ThrottleMonitor.Summarize([.. Enumerable.Range(0, 60)
            .Select(i => new ThrottleSample(DateTime.UtcNow, i < known ? 70 : limit, 100, use, []))]);
        foreach (var unread in new[] { Of(null, null), Of(null, 90), Of(100, null), Of(null, 90, known: 5) })
        {
            Assert.Equal((false, false, false), (unread.CpuKnown, unread.CpuJudged, unread.CpuThrottled));
            var finding = F23(new HardwareExtras { LastThrottle = unread });
            Assert.Equal((FindingStatus.Unknown, null), (finding.Status, finding.Variant));
            Assert.Equal("@unknown", finding.Facts.Single(f => f.LabelKey == "fact.cpuLimitedShare").Value);
            foreach (var lang in Optimizer.Core.Docs.DocStore.Languages)
            {
                var page = Optimizer.Core.Docs.DocStore.RenderFinding(Optimizer.Core.Docs.DocStore.Get(finding.Id, lang)!, finding, Optimizer.Core.Docs.Labels.Current);
                Assert.Contains(lang == "en" ? "could not read whether the processor" : "nicht lesen, ob", page, StringComparison.Ordinal);
                // A scan reads the saved check: only another check can bring an answer.
                Assert.Contains(lang == "en" ? "missing again" : "wieder fehlt", page, StringComparison.Ordinal);
                Assert.DoesNotContain(lang == "en" ? "Scan again later" : "Scanne später noch einmal", page, StringComparison.Ordinal);
            }
        }
        // Where some readings have the value, only those count.
        var most = Of(100, 90);
        Assert.True(most.CpuJudged);
        Assert.Equal(0.5, ThrottleMonitor.Summarize([.. Enumerable.Range(0, 60).Select(i => new ThrottleSample(DateTime.UtcNow, i % 3 == 0 ? null : i % 3 == 1 ? 70 : 100, 100, 90, []))]).CpuLimitedShare, 3);
        // A result of an earlier version says it with the lowest limit that is missing.
        Assert.False((most with { CpuLowestLimit = null }).CpuJudged);
        // Too little load is something else, and stays so.
        Assert.Equal((FindingStatus.Info, "noLoad"), F23(new HardwareExtras { LastThrottle = Of(100, 10) }) is var idle ? (idle.Status, idle.Variant!) : default);
    }

    private static Finding F23(HardwareExtras extras) => Assert.Single(new ThrottleCheck().Evaluate(
        new HardwareProfile { Os = TestData.Os(), Firmware = TestData.Firmware(), Extras = extras }, CatalogData.Current));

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

    /// <summary>
    /// What one kind of check found stays until a finished check of the same kind no longer finds it. A cooling test that was
    /// stopped says nothing at all, and one that ended at the limit temperature is no pass.
    /// </summary>
    [Fact]
    public void AProblemStaysUntilAFinishedCheckOfTheSameKindClearsIt()
    {
        static ThrottleResult R(int daysAgo, bool own, bool limited, bool stopped = false, bool atLimit = false) =>
            new(DateTimeOffset.Now.AddDays(-daysAgo), 60, limited ? 0.6 : 0, limited ? 70 : 100, 0.9, new Dictionary<string, double>(), null) { OwnLoad = own, StoppedEarly = stopped, StoppedAtLimit = atLimit };
        static string Of(params ThrottleResult[] newestFirst)
        {
            var judged = HealthStore.Judged(newestFirst, ThrottleCheck.MaxAge);
            return judged.Last is null ? "none" : F23(new HardwareExtras { LastThrottle = judged.Last, PreviousThrottle = judged.Previous, LastGameThrottle = judged.Game }).Status.ToString();
        }
        ThrottleResult game = R(3, false, true), cooling = R(3, true, true);
        Assert.Equal("Problem", Of(game));
        Assert.Equal("Problem", Of(R(1, true, false, stopped: true), game));
        Assert.Equal("Problem", Of(R(1, true, false), game));
        Assert.Equal("Problem", Of(R(1, false, false, stopped: true), game));
        Assert.Equal("Ok", Of(R(1, false, false), game));
        Assert.Equal("Problem", Of(R(1, true, false, stopped: true), cooling));
        Assert.Equal("Problem", Of(R(1, true, false, atLimit: true), cooling));
        Assert.Equal("Problem", Of(R(1, false, false), cooling));
        Assert.Equal("Ok", Of(R(1, true, false), cooling));
        // A stopped check with a game still counts when it is all there is, and when it found something.
        Assert.Equal("Ok", Of(R(1, false, false, stopped: true)));
        Assert.Equal("Problem", Of(R(1, false, true, stopped: true), R(2, false, false)));
        // Nothing to go by: the Performance page alone shows these.
        Assert.Equal("none", Of(R(1, true, true, stopped: true)));
        Assert.Equal("none", Of(R(1, true, false, atLimit: true)));
        Assert.Equal("none", Of());
        // After a month an old problem no longer stands against a newer check.
        Assert.Equal("Ok", Of(R(1, true, false), R(40, false, true)));

        // Compared is never with a test that was stopped, and a stopped one is not compared.
        Assert.Same(cooling, HealthStore.Before([R(1, true, false), R(2, true, false, stopped: true), cooling]));
        Assert.Null(HealthStore.Before([R(1, true, false, stopped: true), cooling]));
    }

    /// <summary>A cooling test loads the processor alone, and only NVIDIA cards report their limits: no word of a card that was not looked at.</summary>
    [Theory]
    [InlineData("en", "the graphics card reported no limit", "That check says nothing about the graphics card")]
    [InlineData("de", "die Grafikkarte hat keine Grenze gemeldet", "Über die Grafikkarte sagt dieser Test nichts")]
    public void TheGraphicsCardIsNamedOnlyWhereItWasJudged(string lang, string reported, string nothing)
    {
        string Page(ThrottleResult last, ThrottleResult? game)
        {
            var finding = F23(new HardwareExtras { LastThrottle = last, LastGameThrottle = game });
            Assert.Equal(FindingStatus.Ok, finding.Status);
            return Optimizer.Core.Docs.DocStore.RenderFinding(Optimizer.Core.Docs.DocStore.Get(finding.Id, lang)!, finding, Optimizer.Core.Docs.Labels.Current);
        }
        var none = new Dictionary<string, double>();
        var cool = new Dictionary<string, double> { [ThrottleReason.Thermal] = 0, [ThrottleReason.PowerLimit] = 0 };
        // NVML answers during a cooling test too, about a card with nothing to do.
        var own = Result(0, true) with { GpuReasonShare = cool };
        foreach (var (page, judged) in new[] { (Page(own, null), false), (Page(Result(0, false) with { GpuReasonShare = none }, null), false), (Page(own, Result(5, false) with { GpuReasonShare = cool }), true) })
        {
            Assert.Equal(judged, page.Contains(reported, StringComparison.Ordinal));
            Assert.Equal(!judged, page.Contains(nothing, StringComparison.Ordinal));
        }
        Assert.Equal("@unknown", F23(new HardwareExtras { LastThrottle = own }).Facts.Single(f => f.LabelKey == "fact.gpuThermalShare").Value);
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
