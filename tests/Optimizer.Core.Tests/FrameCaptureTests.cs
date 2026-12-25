using System.Globalization;
using Optimizer.Core.Measure;

namespace Optimizer.Core.Tests;

/// <summary>
/// PresentMon's file read into the numbers of a run. The files under Fixtures/presentmon carry the header PresentMon 2.6.0
/// writes and rows of a small model (60 each, not real captures), one per thing that can set the pace of a game.
/// </summary>
public class FrameCaptureTests
{
    private const string Header = "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,FrameType,TimeInMs,MsBetweenPresents,MsBetweenDisplayChange,MsUntilDisplayed,MsPCLatency,MsCPUBusy,MsGPUBusy,MsAllInputToPhotonLatency";

    private static FrameCapture Sample(string name) =>
        FrameCapture.Parse(File.ReadLines(Path.Combine(RepoPaths.Root, "tests", "Optimizer.Core.Tests", "Fixtures", "presentmon", $"sample-{name}.csv")))!;

    /// <summary>One row with the columns of <see cref="Header"/>.</summary>
    private static string Row(double time, double ms, string type = "Application", string until = "10", string pc = "NA", double cpu = 5, double gpu = 5, string input = "NA",
        string chain = "0x1", string between = "10") =>
        string.Create(CultureInfo.InvariantCulture, $"game.exe,7,{chain},DXGI,0,512,1,Hardware: Independent Flip,{type},{time},{ms},{between},{until},{pc},{cpu},{gpu},{input}");

    /// <summary>Frames of the given lengths, one after the other.</summary>
    private static FrameStats? Stats(IEnumerable<double> times, KnownLimits? limits = null, Func<double, int, string>? row = null)
    {
        var clock = 1000.0;
        var rows = times.Select((ms, i) =>
        {
            clock += ms;
            return row is null ? Row(clock, ms) : row(ms, i).Replace("@", clock.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }).ToList();
        return FrameAnalysis.Summarize(FrameCapture.Parse([Header, .. rows])!, limits ?? KnownLimits.None);
    }

    [Theory]
    [InlineData("gpu", 62.279, 59.119, 0.9920, 0.3878, FrameLimit.GraphicsCard, null)]
    [InlineData("cpu", 85.529, 78.802, 0.4378, 0.9820, FrameLimit.NotGraphicsCard, null)]
    [InlineData("cap", 59.992, 59.871, 0.3191, 0.9874, FrameLimit.FrameCap, 60.0)]
    [InlineData("vsync", 59.957, 58.491, 0.3189, 0.2894, FrameLimit.VSync, 60.0)]
    public void TheSamplesGiveTheirNumbersAndWhatSetThePace(string name, double average, double low, double gpu, double cpu, string limit, double? fps)
    {
        var stats = FrameAnalysis.Summarize(Sample(name), new KnownLimits([60], null))!;
        Assert.Equal(60, stats.Frames);
        Assert.Equal(average, stats.AverageFps, 0.001);
        Assert.Equal(low, stats.OnePercentLowFps, 0.001);
        Assert.Equal(gpu, stats.GpuBusyShare!.Value, 0.0001);
        Assert.Equal(cpu, stats.CpuBusyShare!.Value, 0.0001);
        Assert.Equal((limit, fps), (stats.Limit, stats.LimitFps));
        Assert.Null(stats.PointOnePercentLowFps); // the slowest of 60 frames is no 0.1 %
        Assert.Equal(LatencySource.Frame, stats.LatencySource);
        Assert.Equal(0, stats.GeneratedShare);
    }

    /// <summary>
    /// The same capped game without a known limit is only "very even", a driver limit is found by its value, and a frame rate
    /// that happens to lie at the refresh rate is no limit while the frame times scatter.
    /// </summary>
    [Fact]
    public void ALimitIsNamedOnlyWithReason()
    {
        var unknown = FrameAnalysis.Summarize(Sample("cap"), new KnownLimits([144], null))!;
        Assert.Equal(FrameLimit.Steady, unknown.Limit);
        Assert.Equal(60, unknown.LimitFps!.Value, 0.1);
        Assert.Equal((FrameLimit.FrameCap, 60.0), FrameAnalysis.Summarize(Sample("cap"), new KnownLimits([144], 60)) is { } driver ? (driver.Limit!, driver.LimitFps!.Value) : default);
        Assert.Equal(FrameLimit.NotGraphicsCard, FrameAnalysis.Summarize(Sample("cpu"), new KnownLimits([86], null))!.Limit);
        Assert.True(FrameLimit.IsCap(FrameLimit.Steady));
        Assert.False(FrameLimit.IsCap(FrameLimit.GraphicsCard));

        // One long hitch in a capped run does not make it uneven.
        var hitch = Stats([.. Enumerable.Repeat(10.0, 500), 300, .. Enumerable.Repeat(10.0, 500)])!;
        Assert.Equal((FrameLimit.Steady, 1), (hitch.Limit, hitch.Spikes));
        // A card without numbers (PresentMon writes 0) is not an idle card.
        var unread = Stats(Enumerable.Repeat(10.0, 100), row: (ms, _) => Row(0, ms, gpu: 0).Replace(",0,10,10,10,", ",@,10,10,10,", StringComparison.Ordinal))!;
        Assert.Equal((null, null), (unread.Limit, unread.GpuBusyShare));
    }

    /// <summary>NA is missing, not 0; a cut-off last line, foreign rows and a second swap chain cost nothing else.</summary>
    [Fact]
    public void DamagedAndForeignRowsAreLeftOut()
    {
        var rows = Enumerable.Range(0, 100).Select(i => Row(1000 + i * 10, 10, until: i % 10 == 0 ? "NA" : "12.5"));
        var overlay = Enumerable.Range(0, 40).Select(i => Row(1000 + i * 25, 25, chain: "0x2"));
        var capture = FrameCapture.Parse(["\uFEFF" + Header, .. rows, .. overlay, "", "game.exe,7,0x1,DXGI,0", "game.exe,7,0x1,DXGI,0,512,1,Hardware: Independent Flip,Application,2000,NA,1,1,NA,1,1,NA", "game.exe,7,0x1,DXGI,0,512,1,x,Application,9000,7000,1,1,NA,1,1,NA"])!;
        Assert.Equal(100, capture.Frames.Count);
        var stats = FrameAnalysis.Summarize(capture, KnownLimits.None)!;
        Assert.Equal(100, stats.AverageFps, 0.001);
        Assert.Equal(0.1, stats.DroppedShare!.Value, 0.001);
        Assert.Equal(90, stats.DisplayedFps!.Value, 0.001);
        Assert.Equal("Hardware: Independent Flip", stats.PresentMode);
        Assert.Null(FrameCapture.Parse([]));
        Assert.Null(FrameCapture.Parse(["Application,ProcessID", "game.exe,1"]));
        Assert.Null(FrameAnalysis.Summarize(FrameCapture.Parse([Header])!, KnownLimits.None));
    }

    /// <summary>
    /// A game makes its swap chain again when the resolution changes: the parts follow each other and are one recording. What
    /// runs beside them (an overlay) or belongs to another program of that name is not in it, and the time only they cover is known.
    /// </summary>
    [Fact]
    public void SwapChainsThatFollowEachOtherAreOneRecording()
    {
        static IEnumerable<string> Chain(string name, double from, double seconds, double ms = 10, int process = 7) => Enumerable.Range(1, (int)(seconds * 1000 / ms))
            .Select(i => Row(from * 1000 + i * ms, ms, chain: name).Replace("game.exe,7,", $"game.exe,{process},", StringComparison.Ordinal));
        static FrameCapture Parse(params IEnumerable<string>[] chains) => FrameCapture.Parse([Header, .. chains.SelectMany(c => c)])!;

        // The larger part comes last, and the time goes on in order.
        var capture = Parse(Chain("0x1", 0, 20), Chain("0x2", 20.5, 40), Chain("0x3", 0, 60, 25));
        // In the half second between them only the overlay was there.
        Assert.Equal((6000, 500), (capture.Frames.Count, Math.Round(capture.LeftOutMs)));
        Assert.Equal(capture.Frames.Select(f => f.Time).Order(), capture.Frames.Select(f => f.Time));
        var stats = FrameAnalysis.Summarize(capture, KnownLimits.None)!;
        Assert.Equal((100, 0, 0.01), (Math.Round(stats.AverageFps, 3), stats.Spikes, Math.Round(stats.LeftOutShare, 2)));
        // Generated frames are timed by the clock: the half second between the chains is no frame either.
        capture = capture with { Frames = [.. capture.Frames.SelectMany(f => new[] { f, f with { Generated = true, StartsChain = false } })] };
        Assert.Equal(10, FrameAnalysis.Summarize(capture, KnownLimits.None)!.LongestFrameMs!.Value, 0.001);

        // Side by side for a while: they are two pictures, and a third of the time is only in the smaller one.
        capture = Parse(Chain("0x1", 0, 40), Chain("0x2", 30, 30));
        Assert.Equal((4000, 20_000), (capture.Frames.Count, Math.Round(capture.LeftOutMs)));
        Assert.Equal(1 / 3.0, FrameAnalysis.Summarize(capture, KnownLimits.None)!.LeftOutShare, 0.01);
        Assert.Equal(20_000, PlayFrames.Of(capture, KnownLimits.None, TimeSpan.FromSeconds(3)) is var frames ? Math.Round(frames.With(frames).LeftOutMs / 2) : 0);
        // A launcher with the name of the game is not the game.
        capture = Parse(Chain("0x1", 0, 20, process: 8), Chain("0x1", 20, 40));
        Assert.Equal((4000, 20_000), (capture.Frames.Count, Math.Round(capture.LeftOutMs)));
    }

    /// <summary>
    /// Generated frames count for the screen, not for the game: whether the driver repeats the row of the frame before or
    /// hands over a frame of its own, the game made 100 frames per second here.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GeneratedFramesAreNotTheGames(bool ownPresent)
    {
        var rows = Enumerable.Range(0, 200).SelectMany(i => new[]
        {
            Row(1000 + i * 10, ownPresent ? 5 : 10),
            Row(1000 + i * 10 + (ownPresent ? 5 : 0), ownPresent ? 5 : 10, "AMD AFMF", cpu: 0, gpu: 0),
        });
        var stats = FrameAnalysis.Summarize(FrameCapture.Parse([Header, .. rows])!, new KnownLimits([100], null))!;
        Assert.Equal(100, stats.AverageFps, 0.001);
        Assert.Equal(200, stats.DisplayedFps!.Value, 2.0);
        Assert.Equal(0.5, stats.GeneratedShare!.Value, 0.001);
        Assert.Null(stats.Limit);
    }

    /// <summary>The game's own latency counts first, then that of the inputs, then the time a frame takes; a handful of inputs is no median.</summary>
    [Fact]
    public void TheLatencySaysWhatItCovers()
    {
        FrameStats Run(string pc, Func<int, string> input) => FrameAnalysis.Summarize(FrameCapture.Parse([Header, .. Enumerable.Range(0, 100).Select(i => Row(1000 + i * 10, 10, pc: pc, input: input(i)))])!, KnownLimits.None)!;
        Assert.Equal((20.0, LatencySource.Game), Run("20", _ => "30") is { } game ? (game.LatencyMs!.Value, game.LatencySource) : default);
        Assert.Equal((30.0, LatencySource.Input), Run("NA", i => i % 2 == 0 ? "30" : "NA") is { } input ? (input.LatencyMs!.Value, input.LatencySource) : default);
        Assert.Equal((15.0, LatencySource.Frame), Run("NA", i => i < 5 ? "30" : "NA") is { } frame ? (frame.LatencyMs!.Value, frame.LatencySource) : default);
    }

    /// <summary>
    /// A spike is measured against the frames around it: a slow scene is no row of spikes, a hitch of a second is one, and
    /// at several hundred FPS a frame of twice the length is none.
    /// </summary>
    [Fact]
    public void SpikesAreMeasuredAgainstTheirSurroundings()
    {
        static IEnumerable<double> Even(double ms, int count) => Enumerable.Repeat(ms, count);
        Assert.Equal(0, FrameAnalysis.CountSpikes([.. Even(10, 300), .. Even(25, 200)]));
        Assert.Equal(1, FrameAnalysis.CountSpikes([.. Even(10, 300), 1200, .. Even(10, 300)]));
        Assert.Equal(3, FrameAnalysis.CountSpikes([25, .. Even(10, 300), 25, .. Even(10, 300), 25]));
        Assert.Equal(4, FrameAnalysis.CountSpikes([.. Even(10, 300), .. Even(40, 4), .. Even(10, 300)])); // four slow frames in a row
        Assert.Equal(0, FrameAnalysis.CountSpikes([.. Even(10, 300), 19, .. Even(10, 300)]));
        Assert.Equal(0, FrameAnalysis.CountSpikes([.. Even(2, 1000), 5, .. Even(2, 1000)]));
        Assert.Equal(1, FrameAnalysis.CountSpikes([.. Even(2, 1000), 6.5, .. Even(2, 1000)]));
        Assert.Equal(0, FrameAnalysis.CountSpikes([]));
    }

    /// <summary>The first second goes, by the file's clock or, in a file without one, by the frame times.</summary>
    [Fact]
    public void TheBeginningIsDropped()
    {
        string[] slowStart = [.. Enumerable.Range(0, 10).Select(i => Row(5000 + i * 100, 100)), .. Enumerable.Range(0, 200).Select(i => Row(6000 + i * 10, 10))];
        Assert.Equal(100, FrameAnalysis.Summarize(FrameCapture.Parse([Header, .. slowStart])!.Without(PresentMon.Beginning), KnownLimits.None)!.AverageFps, 0.001);
        var noClock = FrameCapture.Parse(["Application,MsBetweenPresents", .. Enumerable.Repeat("game.exe,100", 10), .. Enumerable.Repeat("game.exe,10", 200)])!;
        Assert.Equal(200, noClock.Without(PresentMon.Beginning).Frames.Count);
        Assert.Empty(FrameCapture.Parse([Header, Row(1000, 10)])!.Without(PresentMon.Beginning).Frames);
    }

    [Fact]
    public void LongRunsHaveAPointOnePercentLow()
    {
        var stats = Stats([.. Enumerable.Repeat(10.0, 1990), .. Enumerable.Repeat(40.0, 10)])!;
        Assert.Equal(25, stats.PointOnePercentLowFps!.Value, 0.001);
        Assert.Equal(40, stats.LongestFrameMs);
        Assert.Equal(100, stats.OnePercentLowFps, 0.001);
        Assert.Equal(6 / stats.Seconds * 60, (stats with { Spikes = 6 }).SpikesPerMinute!.Value, 0.001);
    }
}
