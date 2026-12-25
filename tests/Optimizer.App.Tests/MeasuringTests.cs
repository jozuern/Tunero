using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Activity;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>The Performance page's graphs, the cooling test and "Slow right now", on fakes: nothing is loaded, read or ended.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class MeasuringTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tunero-measuring-" + Guid.NewGuid().ToString("N"));
    private readonly FakePageHost _host = new() { CurrentPage = Optimizer.App.ViewModels.Page.Performance };
    private readonly FakeDialogs _dialogs = new() { Answer = true };
    private readonly List<string> _said = [];
    private DateTime _now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private sealed class FakeSensors(float temperature, float distance) : ISensorSource
    {
        public bool Closed;
        public IReadOnlyList<SensorReading> Read()
        {
            Assert.False(Closed);
            return [new("/cpu/0", "Core i7", "Cpu", "CPU Package", "Temperature", temperature, temperature), new("/cpu/0", "Core i7", "Cpu", "CPU Core #1 Distance to TjMax", "Temperature", distance, distance)];
        }
        public void Dispose() => Closed = true;
    }

    private sealed class FakeSampler : IThrottleSampler
    {
        public ThrottleSample Sample() => new(DateTime.UtcNow, 100, 130, 99, []);
        public void Dispose() { }
    }

    private sealed class FakeLoad : IDisposable
    {
        public bool Ended;
        public void Dispose() => Ended = true;
    }

    private readonly List<FakeLoad> _loads = [];

    private PerformanceViewModel Page(FakeSensors? sensors = null, Func<TimeSpan, CancellationToken, Task>? wait = null, Func<string, bool>? copy = null) => new(_host, _dialogs, null, new FakeToolRunner())
    {
        Benchmark = new BenchmarkViewModel(_host, _dialogs, new FakeToolRunner()) { BenchFolder = _folder, ListWindows = () => [] },
        PawnIoInstalled = () => sensors is not null,
        OpenSensors = () => sensors ?? throw new InvalidOperationException("no sensors here"),
        ThrottleFolder = _folder,
        OpenSampler = () => new FakeSampler(),
        LoadProcessor = _ =>
        {
            _loads.Add(new FakeLoad());
            return _loads[^1];
        },
        WaitSecond = wait ?? ((_, ct) => ct.IsCancellationRequested ? Task.FromCanceled(ct) : Task.CompletedTask),
        RescanAfterThrottle = false,
        Clock = () => _now,
        Say = _said.Add,
        CopyText = copy ?? (_ => true),
    };

    // ---------------- Live readings ----------------

    private static SensorReading Load(float value) => new("/cpu/0", "Ryzen", "Cpu", "CPU Total", "Load", value, 90);
    private static SensorReading Power(float value, float max) => new("/cpu/0", "Ryzen", "Cpu", "CPU Package", "Power", value, max);

    /// <summary>Two minutes of values on scales that never zoom in, and the time away from the page is a gap.</summary>
    [Fact]
    public void ATileKeepsTwoMinutesOnAFixedScale()
    {
        var page = Page();
        for (var i = 0; i < 70; i++)
        {
            page.ShowSensorReadings([Load(i), Power(60, 88)]);
            _now += TimeSpan.FromSeconds(2);
        }
        var (load, power) = (page.SensorGroups[0].Tiles[0], page.SensorGroups[0].Tiles[1]);
        Assert.Equal((Sparkline.Points, 10, 69), (load.History.Count, load.History[0], load.History[^1]));
        Assert.Equal((0, 100, 88), (load.ScaleMin, load.ScaleMax, power.ScaleMax));

        _now += TimeSpan.FromSeconds(20);
        page.ShowSensorReadings([Load(5), Power(60, 120)]);
        Assert.Equal(10, load.History.Count(double.IsNaN));
        Assert.Equal((Sparkline.Points, 120), (load.History.Count, power.ScaleMax));

        // A drive that was plugged in builds the cards again; the graph goes on.
        page.ShowSensorReadings([Load(6), Power(60, 120), new("/ssd/1", "Stick", "Storage", "Used Space", "Load", 10, 10)]);
        Assert.Equal([5, 6], page.SensorGroups[0].Tiles[0].History.TakeLast(2));
    }

    [Fact]
    public void TheLineEndsAtTheRightEdgeAndBreaksAtAGap()
    {
        var lines = Sparkline.Lines([0, 50, double.NaN, 200], 0, 100, 590, 40);
        Assert.Equal(2, lines.Count);
        Assert.Equal([560.0, 570.0], lines[0].Select(p => p.X));
        Assert.Equal([40.0, 20.0], lines[0].Select(p => p.Y));
        Assert.Equal(new System.Windows.Point(590, 0), Assert.Single(lines[1]));
        Assert.Empty(Sparkline.Lines([], 0, 100, 176, 40));
        // A finished recording fills the width, however many values it has.
        Assert.Equal([0.0, 295.0, 590.0], Assert.Single(Sparkline.Lines([1, 2, 3], 0, 100, 590, 40, 3)).Select(p => p.X));
        Assert.Equal(590, Assert.Single(Assert.Single(Sparkline.Lines([1], 0, 100, 590, 40, 1))).X);
    }

    /// <summary>The header of a card says its values to a screen reader, and Copy readings gives all of them.</summary>
    [Fact]
    public void TheReadingsAreThereAsText()
    {
        var copied = "";
        var page = Page(copy: t => { copied = t; return true; });
        page.CopyReadingsCommand.Execute(null);
        Assert.Equal("", copied);
        page.ShowSensorReadings([Load(12), Power(62, 88)]);
        Assert.Equal("Load 12 %, Peak 90 %. Power 62.0 W, Peak 88.0 W.", page.SensorGroups[0].SpokenText);
        page.CopyReadingsCommand.Execute(null);
        Assert.Contains("Ryzen", copied);
        Assert.Contains("CPU Package: 62.0 W (Peak 88.0 W)", copied);
        Assert.Contains(_host.Results, r => r.Text == Loc.Instance["Sensors_Copied"]);
    }

    // ---------------- The cooling test ----------------

    private Task RunCoolingAsync(PerformanceViewModel page)
    {
        page.OwnLoad = true;
        page.ThrottleSeconds = 60;
        return page.ToggleThrottleCommand.ExecuteAsync(null);
    }

    [Fact]
    public void ACoolingTestAsksRunsAndSaysWhatItSaw() => SingleThread.Run(async () =>
    {
        var sensors = new FakeSensors(82, 18);
        var page = Page(sensors);
        await RunCoolingAsync(page);
        Assert.Single(_dialogs.Asked);
        Assert.True(Assert.Single(_loads).Ended);
        Assert.True(sensors.Closed);
        Assert.StartsWith(Loc.Instance.Format("Throttle_OwnKeepsUp", "82", "18"), page.ThrottleResult);
        Assert.Equal(page.ThrottleResult, Assert.Single(_said));
        Assert.Equal((true, 82), Assert.Single(HealthStore.LoadThrottles(_folder)) is var saved ? (saved.OwnLoad, saved.CpuMaxTempC) : default);
        Assert.Empty(page.EarlierThrottles);

        // Again, without the driver: the one before is in the list and compared with.
        page = Page();
        await RunCoolingAsync(page);
        Assert.Contains(Loc.Instance["Throttle_OwnNoTemperature"], page.ThrottleResult);
        Assert.Contains("82 °C", page.ThrottleResult.Split('\n')[1]);
        Assert.Contains("82 °C", Assert.Single(page.EarlierThrottles).Text);
    });

    [Fact]
    public void WithoutAYesNothingIsLoaded() => SingleThread.Run(async () =>
    {
        _dialogs.Answer = false;
        await RunCoolingAsync(Page());
        Assert.Empty(_loads);
        Assert.False(Directory.Exists(_folder));
    });

    [Fact]
    public void AtTheLimitTheTestEndsAndSaysSo() => SingleThread.Run(async () =>
    {
        var page = Page(new FakeSensors(100, 0));
        await RunCoolingAsync(page);
        Assert.StartsWith(Loc.Instance.Format("Throttle_OwnAtLimit", "100", 4), page.ThrottleResult);
        Assert.True(_loads[0].Ended);
    });

    /// <summary>Stop and another page end the load at once; the button stays the same one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLoadEndsWithStopAndWithThePage(bool stop) => SingleThread.Run(async () =>
    {
        var page = Page(wait: (_, ct) => Task.Delay(Timeout.Infinite, ct));
        var run = RunCoolingAsync(page);
        await SingleThread.Until(() => _loads.Count == 1, "the load");
        Assert.Equal(Loc.Instance["Common_Stop"], page.ThrottleButtonText);
        if (stop) await page.ToggleThrottleCommand.ExecuteAsync(null);
        else page.PageShown(false);
        await run;
        Assert.True(_loads[0].Ended);
        Assert.Equal((Loc.Instance["Throttle_Start"], Loc.Instance["Throttle_OwnTooShort"]), (page.ThrottleButtonText, page.ThrottleResult));
    });

    private static ThrottleResult Cooling(double? hottest = null, double? distance = null, int samples = 60, double? lowest = 100) =>
        new(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero), samples, 0, lowest, 1, new Dictionary<string, double>(), null) { OwnLoad = true, CpuMaxTempC = hottest, CpuLimitDistanceC = distance };

    private static string Text(string key, params object?[] args) => Loc.Instance.Format(key, args);

    /// <summary>A cooler needs minutes to warm up: a test that was stopped keeps its readings and says nothing about it.</summary>
    [Fact]
    public void AStoppedCoolingTestKeepsItsReadingsWithoutAVerdict() => SingleThread.Run(async () =>
    {
        var waited = 0;
        PerformanceViewModel page = null!;
        page = Page(new FakeSensors(82, 18), wait: (_, ct) =>
        {
            if (++waited == 13) page.ToggleThrottleCommand.Execute(null);
            return ct.IsCancellationRequested ? Task.FromCanceled(ct) : Task.CompletedTask;
        });
        await RunCoolingAsync(page);
        Assert.StartsWith(Text("Throttle_OwnStopped", 12) + " " + Text("Throttle_OwnHottest", "82"), page.ThrottleResult);
        Assert.DoesNotContain("keeps up:", page.ThrottleResult);
        Assert.Equal(page.ThrottleResult, Assert.Single(_said));
        Assert.True(Assert.Single(HealthStore.LoadThrottles(_folder)).StoppedEarly);

        // In the list it is told apart from a finished one, and the next test is not compared with it.
        page = Page(new FakeSensors(80, 20));
        await RunCoolingAsync(page);
        Assert.Contains(Text("Throttle_RowOwnStopped", 12, "0 %", "82 °C"), Assert.Single(page.EarlierThrottles).Text);
        Assert.DoesNotContain("\n", page.ThrottleResult);
    });

    /// <summary>"Keeps up" needs a distance the sensors can tell from none.</summary>
    [Fact]
    public void AtTheLimitForAMomentIsNotKeepingUp()
    {
        Assert.StartsWith(Text("Throttle_OwnTouchedLimit", "100"), PerformanceViewModel.Describe(Cooling(100, 0), null, false));
        Assert.StartsWith(Text("Throttle_OwnTouchedLimit", "99"), PerformanceViewModel.Describe(Cooling(99, 1), null, false));
        Assert.StartsWith(Text("Throttle_OwnKeepsUp", "98", "2"), PerformanceViewModel.Describe(Cooling(98, 2), null, false));
    }

    /// <summary>What Windows did not report is no "0 %" and no "did not slow down".</summary>
    [Fact]
    public void AMissingCounterIsSaidNotJudged()
    {
        var unread = Cooling(lowest: null) with { CpuBusyShare = 0, CpuUnread = true };
        var text = PerformanceViewModel.Describe(unread, unread, false);
        Assert.StartsWith(Text("Throttle_OwnUnread"), text);
        Assert.DoesNotContain(Text("Throttle_OwnNoLimit"), text);
        Assert.DoesNotContain("0 %", text);
        // The temperature was read, so the cooler can still be judged by it.
        Assert.StartsWith(Text("Throttle_OwnKeepsUp", "80", "20"), PerformanceViewModel.Describe(unread with { CpuMaxTempC = 80, CpuLimitDistanceC = 20 }, null, false));

        var game = unread with { OwnLoad = false, CpuBusyShare = 0.9 };
        text = PerformanceViewModel.Describe(game, game, false);
        Assert.StartsWith(Text("Throttle_Verdict_Unread"), text);
        Assert.DoesNotContain(Text("Throttle_Verdict_Ok"), text);
        Assert.DoesNotContain("0 %", text);
        // A hot graphics card is found all the same.
        var hot = game with { GpuReasonShare = new Dictionary<string, double> { [ThrottleReason.Thermal] = 0.5, [ThrottleReason.PowerLimit] = 0 } };
        Assert.StartsWith(Text("Throttle_Verdict_Bad"), PerformanceViewModel.Describe(hot, null, false));
    }

    /// <summary>The load may not end before the test: its last seconds would be those of an idle processor.</summary>
    [Fact]
    public void TheLoadIsAllowedToOutlastTheLongestTest() => SingleThread.Run(async () =>
    {
        TimeSpan? allowed = null;
        var page = new PerformanceViewModel(_host, _dialogs, null, new FakeToolRunner())
        {
            Benchmark = new BenchmarkViewModel(_host, _dialogs, new FakeToolRunner()) { BenchFolder = _folder, ListWindows = () => [] },
            PawnIoInstalled = () => false, ThrottleFolder = _folder, OpenSampler = () => new FakeSampler(), WaitSecond = (_, _) => Task.CompletedTask,
            LoadProcessor = longest => { allowed = longest; return new FakeLoad(); }, RescanAfterThrottle = false, Clock = () => _now, Say = _said.Add,
        };
        await RunCoolingAsync(page);
        Assert.True(allowed > TimeSpan.FromSeconds(page.DurationOptions.Max() + 30));
        Assert.True(allowed <= TimeSpan.FromMinutes(10));
    });

    [Fact]
    public void AFailedCheckIsAnnounced() => SingleThread.Run(async () =>
    {
        var page = new PerformanceViewModel(_host, _dialogs, null, new FakeToolRunner())
        {
            Benchmark = new BenchmarkViewModel(_host, _dialogs, new FakeToolRunner()) { BenchFolder = _folder, ListWindows = () => [] },
            ThrottleFolder = _folder, OpenSampler = () => throw new InvalidOperationException("no counters"), RescanAfterThrottle = false, Clock = () => _now, Say = _said.Add,
        };
        await page.ToggleThrottleCommand.ExecuteAsync(null);
        Assert.Equal(Text("Result_Error", "no counters"), page.ThrottleResult);
        Assert.Equal(page.ThrottleResult, Assert.Single(_said));
    });

    // ---------------- Slow right now ----------------

    private sealed class FakeSystemLoad(double available) : ISystemLoadSource
    {
        private const double Gb = 1024.0 * 1024 * 1024;
        public SystemLoad Read() => new(16 * Gb, available * Gb, 5 * Gb, 20 * Gb, [new DriveLoad(0, "C:", 4)]);
        public void Dispose() { }
    }

    private static ActivityResult Uses(string image) => new(new Dictionary<DeviceKey, DeviceActivity>
    {
        [new(DeviceKind.Memory, 0)] = new(new(DeviceKind.Memory, 0), [new ProgramActivity(new ProgramIdentity(new ProgramKey(image), image, null, image, []), [new ProcessRef(10, 1)], 6.0 * 1024 * 1024 * 1024, 0, 0, 1, 1, null, false)], 0, 0),
    }, true, null);

    private int _readings, _closed;
    private readonly List<int> _terminated = [];

    private SlowNowViewModel Slow(double available, string image = "chrome.exe", Func<TimeSpan, CancellationToken, Task>? wait = null)
    {
        var actions = new ActivityActions(_dialogs, _host, (pid, _) => { _terminated.Add(pid); return (true, 0); }, p => ProgramDetails.Build(p, _ => false, _ => throw new NotSupportedException(), 1), _ => { }, _ => { });
        return new SlowNowViewModel(actions, () => Task.CompletedTask, () => { Interlocked.Increment(ref _readings); return Uses(image); }, _ => { }, () => _closed++)
        {
            OpenLoad = () => new FakeSystemLoad(available),
            Wait = wait ?? ((_, _) => Task.CompletedTask),
            Say = _said.Add,
        };
    }

    [Fact]
    public void AnIdlePcHearsThatNothingIsOverloaded() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 9);
        await slow.ToggleCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance["Slow_Nothing"], ""), (slow.Verdict, slow.Status));
        Assert.Contains("7 GB", slow.Numbers.Replace(".0", ""));
        Assert.Contains("C:", slow.Numbers);
        Assert.Empty(slow.Causes);
        Assert.Equal((11, 1), (_readings, _closed)); // one to start the counters, ten that count
        Assert.StartsWith(slow.Verdict, Assert.Single(_said));
    });

    [Fact]
    public void AFullMemoryNamesTheProgramAndCanEndIt() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 0.6);
        await slow.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Slow_FoundOne"], slow.Verdict);
        var row = Assert.Single(slow.Causes);
        Assert.Contains("chrome.exe", row.Program);
        Assert.True(row.CanEnd);
        _dialogs.Answer = false;
        await slow.EndTaskCommand.ExecuteAsync(row);
        Assert.Empty(_terminated);
        _dialogs.Answer = true;
        await slow.EndTaskCommand.ExecuteAsync(row);
        Assert.Equal([10], _terminated);
        Assert.False(row.CanEnd);
    });

    [Fact]
    public void WindowsOwnWorkIsExplainedAndNotEnded() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 0.6, image: "TiWorker.exe");
        await slow.ToggleCommand.ExecuteAsync(null);
        var row = Assert.Single(slow.Causes);
        Assert.False(row.CanEnd);
        Assert.Equal($"{Loc.Instance["Activity_Note_TiWorker"]} {Loc.Instance["Slow_LetFinish"]}", row.Advice);
    });

    [Fact]
    public void AStoppedCheckGivesNoVerdict() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 0.6, wait: (_, ct) => Task.Delay(Timeout.Infinite, ct));
        var run = slow.ToggleCommand.ExecuteAsync(null);
        await SingleThread.Until(() => _readings == 1, "the first reading");
        Assert.Equal(Loc.Instance["Common_Stop"], slow.ButtonText);
        slow.Leave();
        await run;
        Assert.Equal((Loc.Instance["Slow_Stopped"], false, 1), (slow.Verdict, slow.IsRunning, _closed));
        Assert.Empty(slow.Causes);
        Assert.Equal(slow.Verdict, Assert.Single(_said));
    });

    [Fact]
    public void AFailedSlowCheckIsAnnounced() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 9);
        slow.OpenLoad = () => throw new InvalidOperationException("no counters");
        await slow.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(Text("Result_Error", "no counters"), slow.Verdict);
        Assert.Equal(slow.Verdict, Assert.Single(_said));
    });

    /// <summary>A part Windows did not report is named as that, not shown as 0 %, and "nothing" then only covers what was read.</summary>
    [Fact]
    public void WhatWasNotReadIsNotZero() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 9);
        await slow.ShowAsync(new SlowReport([], null, 7.0 * (1 << 30), 16.0 * (1 << 30), new DriveLoad(0, "C:", 4), null), null);
        Assert.Equal(Text("Slow_NothingRead"), slow.Verdict);
        Assert.Contains("processor " + Text("Throttle_NotReported"), slow.Numbers);
        Assert.Contains("graphics card " + Text("Throttle_NotReported"), slow.Numbers);
        Assert.DoesNotContain("0 %", slow.Numbers);
        await slow.ShowAsync(new SlowReport([], 12, 7.0 * (1 << 30), 16.0 * (1 << 30), new DriveLoad(0, "C:", 4), 0), null);
        Assert.Equal(Text("Slow_Nothing"), slow.Verdict);
        Assert.Contains("processor 12 %", slow.Numbers);
        Assert.Contains("graphics card 0 %", slow.Numbers);
    });

    /// <summary>A program that ended while Tunero watched is named as the reason, and there is nothing left to end.</summary>
    [Fact]
    public void AnEndedProgramIsNamedWithoutAButton() => SingleThread.Run(async () =>
    {
        var slow = Slow(available: 9);
        var program = new ProgramActivity(new ProgramIdentity(new ProgramKey("cl.exe"), "cl.exe", null, "cl.exe", []), [new ProcessRef(10, 1)], 0, 0, 0, 0, 0, null, true);
        await slow.ShowAsync(new SlowReport([new SlowCause(SlowKind.Processor, 86, 100, program, 86)], 86, 7.0 * (1 << 30), 16.0 * (1 << 30), null, 0), null);
        var row = Assert.Single(slow.Causes);
        Assert.Contains("cl.exe", row.Program);
        Assert.Equal((false, Text("Slow_Ended")), (row.CanEnd, row.Advice));
    });
}
