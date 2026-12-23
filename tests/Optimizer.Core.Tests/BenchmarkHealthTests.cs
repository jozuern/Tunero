using System.Diagnostics;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Debloat;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

[Collection(GlobalStateCollection.Name)]
public class BenchmarkHealthTests
{
    private static IEnumerable<string> Csv(params double[] ms) =>
        ["Application,ProcessID,PresentMode,MsBetweenPresents", .. ms.Select(m => $"game.exe,1,Hardware: Independent Flip,{m.ToString(System.Globalization.CultureInfo.InvariantCulture)}")];

    /// <summary>
    /// Saved runs come back per game, case aside; a file holding another game's runs (copied by hand) or broken JSON counts
    /// as none, and a name PresentMon could not take gets no file at all.
    /// </summary>
    [Fact]
    public void BenchmarkRunsAreSavedPerGame()
    {
        var dir = TestFolders.Create("bench");
        try
        {
            var stats = new FrameStats(6000, 60, 100, 70, 14.3, null);
            BenchmarkStore.Save(dir, new SavedBenchmark("Game.exe", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), [new SavedRun("A", DateTime.UtcNow, stats)]));
            BenchmarkStore.Save(dir, new SavedBenchmark("other.exe", new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), [new SavedRun("B", DateTime.UtcNow, stats)]));
            Assert.Equal(stats, Assert.Single(BenchmarkStore.Load(dir, "GAME.EXE")!.Runs).Stats);
            Assert.Equal("other.exe", BenchmarkStore.Latest(dir)!.Game);

            File.Copy(Path.Combine(dir, "bench-other.exe.json"), Path.Combine(dir, "bench-third.exe.json"));
            Assert.Null(BenchmarkStore.Load(dir, "third.exe"));
            File.WriteAllText(Path.Combine(dir, "bench-other.exe.json"), "{ broken");
            Assert.Null(BenchmarkStore.Load(dir, "other.exe"));
            Assert.Equal("Game.exe", BenchmarkStore.Latest(dir)!.Game);

            BenchmarkStore.Save(dir, new SavedBenchmark("..\\evil.exe", DateTime.UtcNow, [new SavedRun("A", DateTime.UtcNow, stats)]));
            Assert.Equal(3, Directory.GetFiles(dir).Length);
            BenchmarkStore.Delete(dir, "game.exe");
            Assert.Null(BenchmarkStore.Load(dir, "game.exe"));
        }
        finally
        {
            TestFolders.Delete(dir);
        }
    }

    [Fact]
    public void PresentMonStats()
    {
        var times = Enumerable.Repeat(10.0, 990).Concat(Enumerable.Repeat(30.0, 10)).ToArray();
        var s = PresentMon.Parse(Csv(times))!;
        Assert.Equal(1000, s.Frames);
        Assert.Equal(1000 / 10.2, s.AverageFps, 3);      // 10.2 s for 1000 frames
        Assert.InRange(s.OnePercentLowFps, 33.3, 100.0); // p99 lies at the edge of the slow frames
        Assert.Equal("Hardware: Independent Flip", s.PresentMode);
        Assert.Null(PresentMon.Parse(Csv(16.6, 16.6)));  // too few frames
        Assert.True(PresentMon.IsSafeProcessName("cs2.exe"));
        Assert.False(PresentMon.IsSafeProcessName("x.exe\" --output_file C:\\Windows\\a"));
    }

    /// <summary>The header PresentMon 2.6.0 writes with --v1_metrics (from the vendored exe): lowercase "msBetweenPresents".</summary>
    [Fact]
    public void PresentMonV1HeaderOfTheVendoredBuildIsRead()
    {
        const string header = "Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents,AllowsTearing,PresentMode";
        Assert.Contains("--v1_metrics", PresentMon.Arguments("game.exe", "out.csv", 10));
        var rows = Enumerable.Range(0, 100).Select(i => $"game.exe,1,0x1,DXGI,0,0,0,{i},0.1,10.0,0,Hardware: Independent Flip");
        var s = PresentMon.Parse([header, .. rows])!;
        Assert.Equal(100, s.Frames);
        Assert.Equal(100.0, s.AverageFps, 3);
        Assert.Equal("Hardware: Independent Flip", s.PresentMode);
    }

    [Fact]
    public void BenchmarkComparisonNeedsSeparatedRanges()
    {
        FrameStats R(double fps) => new(1000, 10, fps, fps * 0.7, 1000 / (fps * 0.7), null);
        Assert.Equal(Comparison.NotEnoughRuns, PresentMon.Compare([R(100), R(101)], [R(110), R(111), R(112)]).Result);
        Assert.Equal(Comparison.NoMeasurableDifference, PresentMon.Compare([R(100), R(104), R(102)], [R(103), R(106), R(105)]).Result);
        var better = PresentMon.Compare([R(100), R(101), R(102)], [R(108), R(109), R(110)]);
        Assert.Equal(Comparison.Better, better.Result);
        Assert.Equal(7.9, better.ChangePercent, 1); // (109 - 101) / 101
    }

    [Fact]
    public void PresentMonResourceMatchesItsHash()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pco-pm-" + Guid.NewGuid().ToString("N"));
        try
        {
            var exe = PresentMon.Extract(dir);
            Assert.True(File.Exists(exe));
            Assert.Equal(exe, PresentMon.Extract(dir)); // second call keeps the verified file
        }
        finally
        {
            TestFolders.Delete(dir);
        }
    }

    [Fact]
    public void ThrottleSummaryCountsOnlyBusySamples()
    {
        var now = DateTime.UtcNow;
        ThrottleSample S(double limit, double util, ulong reasons = 0) =>
            new(now, limit, 100, util, [new Interop.Nvml.Sample("RTX", 70, 1800, 99, 200, 4, 16, 4, reasons)]);
        var samples = new List<ThrottleSample>();
        samples.AddRange(Enumerable.Range(0, 8).Select(_ => S(100, 90)));
        samples.AddRange(Enumerable.Range(0, 2).Select(_ => S(80, 95, Interop.Nvml.ReasonSwThermal)));
        samples.AddRange(Enumerable.Range(0, 10).Select(_ => S(50, 5))); // idle: ignored for CPU
        var r = ThrottleMonitor.Summarize(samples);
        Assert.Equal(0.2, r.CpuLimitedShare, 3);
        Assert.Equal(80, r.CpuLowestLimit);
        Assert.True(r.CpuThrottled);
        Assert.Equal(0.1, r.GpuReasonShare["thermal"], 3);
        Assert.False(r.GpuThermal); // exactly 10 % is not above the threshold
    }

    /// <summary>
    /// The reason names are the keys of a saved throttle.json: they keep their values, NVML reports only these, and a
    /// summary with NVIDIA samples has a share for each of them.
    /// </summary>
    [Fact]
    public void ThrottleReasonsKeepTheKeysOfSavedResults()
    {
        Assert.Equal(["powerLimit", "thermal", "powerBrake", "hardwareSlowdown"], ThrottleReason.All);
        Assert.Equal([ThrottleReason.PowerLimit, ThrottleReason.Thermal, ThrottleReason.PowerBrake],
            Interop.Nvml.LimitingReasons(Interop.Nvml.ReasonSwPowerCap | Interop.Nvml.ReasonHwThermal | Interop.Nvml.ReasonHwPowerBrake | Interop.Nvml.ReasonHwSlowdown));
        Assert.Equal([ThrottleReason.HardwareSlowdown], Interop.Nvml.LimitingReasons(Interop.Nvml.ReasonHwSlowdown | Interop.Nvml.ReasonGpuIdle));
        var sample = new ThrottleSample(DateTime.UtcNow, 100, 100, 90, [new Interop.Nvml.Sample("RTX", 70, 1800, 99, 200, 4, 16, 4, Interop.Nvml.ReasonHwSlowdown)]);
        var r = ThrottleMonitor.Summarize([sample]);
        Assert.Equal(ThrottleReason.All.Order(), r.GpuReasonShare.Keys.Order());
        Assert.True(r.GpuSlowdown);
    }

    private static HardwareProfile P(HardwareExtras extras, bool laptop = false) => new()
    {
        Os = TestData.Os(),
        Extras = extras,
        System = laptop ? new SystemInfo("x", "y", [10], true, true, false) : null,
    };

    /// <summary>The last throttle check survives a restart of the app; a damaged file reads as none.</summary>
    [Fact]
    public void ThrottleResultIsSavedAndReadBack()
    {
        var folder = TestFolders.Create("health");
        try
        {
            Assert.Null(HealthStore.LoadThrottle(folder));
            var result = new ThrottleResult(new DateTimeOffset(2026, 10, 11, 12, 0, 0, TimeSpan.Zero), 120, 0.4, 72, 0.8, new Dictionary<string, double> { ["thermal"] = 0.1 }, 76);
            HealthStore.SaveThrottle(folder, result);
            var read = HealthStore.LoadThrottle(folder)!;
            Assert.Equal((result.Measured, result.Samples, result.CpuLimitedShare), (read.Measured, read.Samples, read.CpuLimitedShare));
            Assert.False(File.Exists(Path.Combine(folder, "throttle.json.tmp")));
            File.WriteAllText(Path.Combine(folder, "throttle.json"), "{\"Measured\":");
            Assert.Null(HealthStore.LoadThrottle(folder));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    [Fact]
    public void StorageAndHealthFindingsRender()
    {
        var throttle = new ThrottleResult(DateTimeOffset.Now, 120, 0.4, 72, 0.8, new Dictionary<string, double> { ["thermal"] = 0, ["powerLimit"] = 0.9 }, 76);
        var f23 = new ThrottleCheck().Evaluate(P(new HardwareExtras { LastThrottle = throttle }, laptop: true), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Problem, "cpu"), (f23.Status, f23.Variant));
        AssertRenders(f23);
        var gpuPowerOnly = throttle with { CpuLimitedShare = 0 };
        var gpuPower = new ThrottleCheck().Evaluate(P(new HardwareExtras { LastThrottle = gpuPowerOnly }), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Ok, "gpuPower"), (gpuPower.Status, gpuPower.Variant)); // normal under full load
        // The processor was not busy enough to be judged: half the check is missing, and "passed" would hide that.
        var gpuPowerIdleCpu = new ThrottleCheck().Evaluate(P(new HardwareExtras { LastThrottle = gpuPowerOnly with { CpuBusyShare = 0.05 } }), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Info, "noLoad"), (gpuPowerIdleCpu.Status, gpuPowerIdleCpu.Variant));
        Assert.Empty(new ThrottleCheck().Evaluate(P(new HardwareExtras()), CatalogData.Current));

        // A game on many cores keeps total utility below 50 %: no busy samples, so no verdict on the processor.
        var idleCpu = throttle with { CpuLimitedShare = 0, CpuBusyShare = 0.05, GpuReasonShare = new Dictionary<string, double>() };
        var noLoad = new ThrottleCheck().Evaluate(P(new HardwareExtras { LastThrottle = idleCpu }), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Info, "noLoad"), (noLoad.Status, noLoad.Variant));
        AssertRenders(noLoad);
        // An external power brake (power supply) is a fault, not the normal power limit.
        var brake = throttle with { CpuLimitedShare = 0, GpuReasonShare = new Dictionary<string, double> { ["thermal"] = 0, ["powerLimit"] = 0, ["powerBrake"] = 0.3, ["hardwareSlowdown"] = 0 } };
        var slowdown = new ThrottleCheck().Evaluate(P(new HardwareExtras { LastThrottle = brake }), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Problem, "gpuSlowdown"), (slowdown.Status, slowdown.Variant));
        AssertRenders(slowdown);

        var disks = new[] { new DiskHealth("Samsung SSD 970 EVO Plus", DiskMedia.Ssd, DiskBus.Nvme, DiskHealthStatus.Healthy, 40, 70, 93, 0, 0, 12000), new DiskHealth("ST2000", DiskMedia.Hdd, DiskBus.Sata, DiskHealthStatus.Unhealthy, 35, 50, null, 10, 2, 40000) };
        var f28 = new DiskHealthCheck().Evaluate(P(new HardwareExtras { DiskHealth = disks }), CatalogData.Current).ToList();
        Assert.All(f28, f => Assert.Equal(FindingStatus.Problem, f.Status));
        Assert.False(f28[0].Critical);
        Assert.True(f28[1].Critical);
        f28.ForEach(AssertRenders);
        Assert.Equal("ST2000 (HDD, SATA)", Labels.Current.Value("en", f28[1].Facts[0].Value));
        // A drive health read that failed or timed out is one unknown result, not a missing check.
        var unread = new DiskHealthCheck().Evaluate(P(new HardwareExtras { DiskHealth = [], DiskHealthUnread = true }), CatalogData.Current).ToList();
        Assert.Equal(FindingStatus.Unknown, Assert.Single(unread).Status);

        var f16 = new StartupCountCheck().Evaluate(P(new HardwareExtras { StartupPrograms = Enumerable.Range(1, 9).Select(i => $"App {i}").ToList() }), CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Info, f16.Status);
        AssertRenders(f16);

        var sample = new[] { new ProcessCpu("MsMpEng", 1, 0.12, 1), new ProcessCpu("OneDrive", 2, 0.06, 1), new ProcessCpu("dwm", 3, 0.2, 1), new ProcessCpu("tiny", 4, 0.01, 1) };
        var f11 = new BackgroundCpuCheck().Evaluate(P(new HardwareExtras { BackgroundCpu = sample }), CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Info, f11.Status);
        Assert.Equal("MsMpEng, OneDrive", f11.Params["names"]);
        Assert.Equal("yes", f11.Params["defender"]);
        AssertRenders(f11);
    }

    [Fact]
    public void ToolOutputKeepsOneLinePerProgress()
    {
        var lines = new List<string>();
        foreach (var l in new[]
                 {
                     "Beginning verification phase of system scan.", "Verification 1% complete.", "Verification 1% complete.",
                     "Verification 57% complete.", "Verification 100% complete.", "Windows Resource Protection did not find any integrity violations.",
                     "[=          2.0%            ]", "[==========100.0%==========]", "The operation completed successfully.",
                     "Überprüfung 3 % abgeschlossen.", "Überprüfung 4 % abgeschlossen.", "Fortschritt: 5 %", "Überprüfung 6 % abgeschlossen.",
                 })
            Optimizer.Core.Platform.OutputLines.Add(lines, l);
        Assert.Equal(new[]
        {
            "Beginning verification phase of system scan.", "Verification 100% complete.", "Windows Resource Protection did not find any integrity violations.",
            "[==========100.0%==========]", "The operation completed successfully.",
            "Überprüfung 4 % abgeschlossen.", "Fortschritt: 5 %", "Überprüfung 6 % abgeschlossen.", // a different progress line is kept
        }, lines);

        var capped = new List<string>();
        for (var i = 0; i < 5; i++) Optimizer.Core.Platform.OutputLines.Add(capped, $"line {i}", max: 3);
        Assert.Equal(new[] { "line 2", "line 3", "line 4" }, capped);
    }

    /// <summary>
    /// DISM writes the OEM code page to a redirected pipe (third audit L-D8, checked on German Windows): "Ausführen"
    /// arrives as 0x81 for the ü, which UTF-8 turns into a replacement character. Code pages 437 (English) and 850
    /// (German) both use 0x81, 0x94 and 0xE1 for ü, ö and ß.
    /// </summary>
    [Fact]
    public void DismOutputIsReadInTheOemCodePage()
    {
        var cp = Optimizer.Core.Platform.ToolEncoding.Oem.CodePage;
        if (cp is not (437 or 850)) return;
        byte[] dism = [0x41, 0x75, 0x73, 0x66, 0x81, 0x68, 0x72, 0x65, 0x6E, 0x20, 0x65, 0x72, 0x68, 0x94, 0x68, 0x74, 0x65, 0x20, 0xE1];
        Assert.Equal("Ausführen erhöhte ß", Optimizer.Core.Platform.ToolEncoding.Oem.GetString(dism));
    }

    /// <summary>
    /// A program the tool started keeps the output pipe open after the tool ended (an installer starting the updated app):
    /// the run ends with the tool, not with that program. Only cmd.exe and ping to the loopback address run.
    /// </summary>
    [Fact]
    public async Task AToolEndsAlthoughAProgramItStartedKeepsTheOutputOpen()
    {
        var before = Optimizer.Core.Platform.ProcessLauncher.OutputGrace;
        Optimizer.Core.Platform.ProcessLauncher.OutputGrace = TimeSpan.FromSeconds(1);
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var exit = await Optimizer.Core.Platform.ProcessLauncher.RunStreamingAsync(Cmd("/c start /b ping -n 20 127.0.0.1"), null, null, CancellationToken.None);
            Assert.Equal(0, exit);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
        }
        finally
        {
            Optimizer.Core.Platform.ProcessLauncher.OutputGrace = before;
        }
    }

    /// <summary>
    /// Stop ends the tool and returns only once it has exited, so a cleanup after a stopped DISM does not race the tool
    /// (still holding a mounted image or files). No process runs: the kill of a process that never started is logged and
    /// passed over, and the "exited" signal is the test's own.
    /// </summary>
    [Fact]
    public async Task StopReturnsOnlyAfterTheToolHasExited()
    {
        using var notStarted = new Process();
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = Optimizer.Core.Platform.ProcessLauncher.KillAndWaitAsync(notStarted, exited.Task);
        await Task.Delay(300);
        Assert.False(stop.IsCompleted, "the stop returned before the tool had exited");
        exited.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static ProcessStartInfo Cmd(string arguments) => Optimizer.Core.Platform.ProcessLauncher.Info("cmd.exe", arguments, capture: System.Text.Encoding.UTF8);

    private sealed class Lines : IProgress<string>
    {
        public List<string> All { get; } = [];

        public void Report(string value)
        {
            lock (All) All.Add(value);
        }
    }

    /// <summary>Each line arrives while the tool runs, trimmed and without empty lines; the exit code comes back. Only cmd.exe runs.</summary>
    [Fact]
    public async Task TheRunnerStreamsEachLineAndReturnsTheExitCode()
    {
        var lines = new Lines();
        var exit = await Optimizer.Core.Platform.ProcessLauncher.RunStreamingAsync(Cmd("/c echo one& echo.& echo   two  & exit /b 3"), lines, TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.Equal(3, exit);
        Assert.Equal(["one", "two"], lines.All);
    }

    /// <summary>
    /// A time limit and a Stop both end the whole process tree, not only the tool: a program the tool started (DismHost
    /// for dism, an installer for winget) must not run on. The batch file starts a second cmd that would write a marker
    /// after about three seconds; the run is ended after one. Only cmd.exe and ping to the loopback address run, in a temp folder.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TimeoutAndStopEndTheWholeProcessTree(bool timeout)
    {
        var folder = TestFolders.Create("tree");
        try
        {
            var batch = Path.Combine(folder, "tree.cmd");
            File.WriteAllText(batch, string.Join("\r\n",
                "@echo off",
                "cd /d \"%~dp0\"",
                "start /b cmd /c \"ping -n 4 127.0.0.1 >nul & echo done>marker.txt\"",
                "echo started",
                "ping -n 30 127.0.0.1 >nul", ""));
            var lines = new Lines();
            using var stop = new CancellationTokenSource();
            if (!timeout) stop.CancelAfter(TimeSpan.FromSeconds(1));
            var watch = Stopwatch.StartNew();
            var run = Optimizer.Core.Platform.ProcessLauncher.RunStreamingAsync(Cmd($"/c \"{batch}\""), lines, timeout ? TimeSpan.FromSeconds(1) : null, stop.Token);
            if (timeout) await Assert.ThrowsAsync<TimeoutException>(() => run);
            else await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"took {watch.Elapsed}");
            Assert.Contains("started", lines.All);

            // Past the time the started cmd would have written its marker.
            var rest = TimeSpan.FromSeconds(5) - watch.Elapsed;
            if (rest > TimeSpan.Zero) await Task.Delay(rest);
            Assert.False(File.Exists(Path.Combine(folder, "marker.txt")), "a program the tool started kept running");
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A Stop pressed before the start starts nothing.</summary>
    [Fact]
    public async Task AStopBeforeTheStartRunsNothing()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Optimizer.Core.Platform.ProcessLauncher.RunStreamingAsync(Cmd("/c echo never"), null, null, stop.Token));
    }

    [Theory]
    [InlineData("Fan", 0f, 0f, true)]            // an empty fan header
    [InlineData("Fan", 0f, null, true)]
    [InlineData("Fan", 0f, 1450f, false)]        // stopped at idle after it turned: stays
    [InlineData("Fan", 900f, 900f, false)]
    [InlineData("Temperature", 0f, 0f, true)]    // a temperature input with no probe
    [InlineData("Temperature", -128f, -128f, true)]
    [InlineData("Temperature", 41f, 55f, false)]
    [InlineData("Load", 0f, 0f, false)]          // 0 % load is a real reading
    [InlineData("Power", 0f, 0f, false)]
    public void EmptySensors(string type, float value, float? max, bool empty) =>
        Assert.Equal(empty, new SensorReading("id", "Board", "SuperIO", "Fan #1", type, value, max).IsEmpty);

    /// <summary>
    /// The sensor library lists the limits of an NVMe drive and of a memory module as temperatures beside the measured one.
    /// The hottest value of a tile must not be the limit.
    /// </summary>
    [Theory]
    [InlineData("Composite Temperature", "Temperature", false)]
    [InlineData("Temperature", "Temperature", false)]
    [InlineData("Temperature 2", "Temperature", false)]
    [InlineData("DIMM #1", "Temperature", false)]
    [InlineData("Warning Temperature", "Temperature", true)]
    [InlineData("Critical Temperature", "Temperature", true)]
    [InlineData("Temperature Sensor Resolution", "Temperature", true)]
    [InlineData("Thermal Sensor Low Limit", "Temperature", true)]
    [InlineData("Thermal Sensor High Limit", "Temperature", true)]
    [InlineData("Thermal Sensor Critical Low Limit", "Temperature", true)]
    [InlineData("Thermal Sensor Critical High Limit", "Temperature", true)]
    [InlineData("Power Limit", "Power", false)]
    public void TemperatureLimitsAreNoReadings(string sensor, string type, bool limit) =>
        Assert.Equal(limit, new SensorReading("id", "Samsung SSD 990 PRO 2TB", "Storage", sensor, type, 82, 82).IsLimit);
}
