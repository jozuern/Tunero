using System.Text.Json.Serialization;

namespace Optimizer.Core.Measure;

/// <summary>
/// The numbers of one run. The first six are what every version of Tunero saved; the others are null in runs saved before
/// 2.0 and wherever PresentMon could not measure them.
/// </summary>
/// <param name="AverageFps">Frames the game made per second; frames a driver says it generated are not counted.</param>
/// <param name="OnePercentLowFps">The frame rate of the 99th percentile frame time: 99 of 100 frames are at least this fast.</param>
public sealed record FrameStats(int Frames, double Seconds, double AverageFps, double OnePercentLowFps, double P99FrameTimeMs, string? PresentMode)
{
    /// <summary>The same for 999 of 1000 frames; null below <see cref="FrameAnalysis.MinFramesForPointOne"/> frames, where it is one single frame.</summary>
    public double? PointOnePercentLowFps { get; init; }

    /// <summary>Frames that took far longer than those around them (<see cref="FrameAnalysis.CountSpikes"/>).</summary>
    public int? Spikes { get; init; }

    public double? LongestFrameMs { get; init; }

    /// <summary>Frames that reached the screen per second, generated ones included.</summary>
    public double? DisplayedFps { get; init; }

    /// <summary>Share of the frames that never reached the screen (0 to 1).</summary>
    public double? DroppedShare { get; init; }

    /// <summary>
    /// Share of generated frames, as far as the driver or the game marks them. 0 is no proof that frame generation is off:
    /// NVIDIA's marks nothing.
    /// </summary>
    public double? GeneratedShare { get; init; }

    /// <summary>Share of the time the graphics card worked for the game (0 to 1).</summary>
    public double? GpuBusyShare { get; init; }

    /// <summary>Share of the time the game spent outside the present call: its own work, and a frame limiter that waits inside the game.</summary>
    public double? CpuBusyShare { get; init; }

    /// <summary>Median latency in milliseconds; what it covers depends on <see cref="LatencySource"/>, so only equal sources compare.</summary>
    public double? LatencyMs { get; init; }

    /// <summary>One of <see cref="Measure.LatencySource"/>.</summary>
    public string? LatencySource { get; init; }

    /// <summary>What set the pace: one of <see cref="FrameLimit"/>; null when it could not be told.</summary>
    public string? Limit { get; init; }

    /// <summary>The frame rate the limit holds the game at, for the limits that have one.</summary>
    public double? LimitFps { get; init; }

    /// <summary>Share of the recording during which another program was in front (0 to 1); null when nobody looked.</summary>
    public double? BehindShare { get; init; }

    /// <summary>Share of the recording that is not in these numbers (0 to 1), because the game then drew into another swap chain.</summary>
    public double LeftOutShare { get; init; }

    /// <summary>Windows dropped some of the trace's events: frames can be missing.</summary>
    public bool LostEvents { get; init; }

    [JsonIgnore] public double? SpikesPerMinute => Spikes is { } s && Seconds > 0 ? s / Seconds * 60 : null;
}

/// <summary>What a latency covers. The values are stored with saved runs: they keep their names.</summary>
public static class LatencySource
{
    /// <summary>From the input to the frame on its way to the screen, reported by the game itself (Reflex markers).</summary>
    public const string Game = "game";

    /// <summary>From a key press or mouse movement to the frame that shows it. Not the time inside mouse and monitor.</summary>
    public const string Input = "input";

    /// <summary>From the start of the work on a frame until it is on the screen: the part of the latency every game shows.</summary>
    public const string Frame = "frame";
}

/// <summary>What set the pace of a run. The values are stored with saved runs: they keep their names.</summary>
public static class FrameLimit
{
    public const string GraphicsCard = "gpu";

    /// <summary>A frame limit at a known value: the driver's, or the monitor's refresh rate.</summary>
    public const string FrameCap = "cap";

    public const string VSync = "vsync";

    /// <summary>The frames came so evenly that a frame limit Tunero does not know is the likely reason.</summary>
    public const string Steady = "steady";

    /// <summary>The graphics card had time to spare: the processor, the memory or the game itself. Which one, these numbers do not say.</summary>
    public const string NotGraphicsCard = "notGpu";

    /// <summary>Between two answers, or changing during the run.</summary>
    public const string Unclear = "unclear";

    /// <summary>The run was held at a frame rate: a faster PC would not have shown a higher average.</summary>
    public static bool IsCap(string? limit) => limit is FrameCap or VSync or Steady;
}

/// <summary>Frame rates that can hold a game back on this PC.</summary>
/// <param name="RefreshHz">The refresh rates of the connected monitors.</param>
/// <param name="DriverCap">The frame limit set in the graphics driver.</param>
public sealed record KnownLimits(IReadOnlyList<double> RefreshHz, double? DriverCap)
{
    public static KnownLimits None { get; } = new([], null);
}

/// <summary>Turns the frames of a capture into the numbers of a run. Pure functions; the thresholds are Tunero's own.</summary>
public static class FrameAnalysis
{
    private const int MinFrames = 30;
    public const int MinFramesForPointOne = 1000;

    /// <summary>With fewer frames that carry an input, the median says little.</summary>
    private const int MinInputFrames = 30;

    /// <summary>The graphics card was busy for practically the whole time.</summary>
    private const double GpuLimited = 0.95;

    /// <summary>The graphics card clearly had time to spare.</summary>
    private const double GpuIdle = 0.90;

    /// <summary>How close a frame rate must be to a known limit.</summary>
    private const double NearLimit = 0.02;

    /// <summary>Spread of the frame times (<see cref="Spread"/>) that only a limiter reaches.</summary>
    private const double SteadySpread = 0.015;

    /// <summary>Spread up to which a frame rate at the monitor's refresh rate is taken for a limit and not for chance.</summary>
    private const double RefreshSpread = 0.03;

    /// <summary>A spike takes at least this much longer than the frames around it (<see cref="FindSpikes"/>).</summary>
    private const double SpikeMs = 4;

    /// <summary>
    /// The numbers of a run; null with fewer than 30 frames. Average FPS = frames / time; 1 % low = the FPS of the 99th
    /// percentile frame time (the frame time that 1 % of the frames are slower than).
    /// </summary>
    public static FrameStats? Summarize(FrameCapture capture, KnownLimits limits)
    {
        var all = capture.Frames;
        var generated = all.Count(f => f.Generated);
        var own = generated == 0 ? all : all.Where(f => !f.Generated).ToList();
        var times = FrameTimes(own, generated > 0);
        if (times.Count < MinFrames) return null;
        var total = times.Sum();
        var sorted = times.Order().ToList();
        var p99 = Percentile(sorted, 0.99);
        double? point = times.Count >= MinFramesForPointOne ? 1000 / Percentile(sorted, 0.999) : null;
        var gpu = Share(own.Sum(f => f.GpuBusy ?? 0), total);
        // PresentMon's display times are missing for some games (old overlays, a trace without display events): not measured.
        var displayed = all.Count(f => f.UntilDisplayed is not null);
        var (latency, source) = Latency(own);
        var (limit, limitFps) = LimitOf(own, sorted, gpu, generated > 0, limits);
        return new FrameStats(times.Count, total / 1000, times.Count / (total / 1000), 1000 / p99, p99, capture.PresentMode)
        {
            PointOnePercentLowFps = point,
            Spikes = CountSpikes(times),
            LongestFrameMs = sorted[^1],
            DisplayedFps = displayed == 0 ? null : displayed / (total / 1000),
            DroppedShare = displayed == 0 ? null : 1 - (double)displayed / all.Count,
            GeneratedShare = displayed == 0 && generated == 0 ? null : (double)generated / all.Count,
            GpuBusyShare = gpu,
            CpuBusyShare = Share(own.Sum(f => f.CpuBusy ?? 0), total),
            LatencyMs = latency,
            LatencySource = source,
            Limit = limit,
            LimitFps = limitFps,
            LeftOutShare = capture.LeftOutMs / (capture.LeftOutMs + total),
        };
    }

    /// <summary>
    /// The time between the frames the game made. With generated frames in between, the file's own column counts from the
    /// generated one before (or repeats a value), so the distance is taken from the clock.
    /// </summary>
    private static List<double> FrameTimes(IReadOnlyList<FrameSample> own, bool generatedBetween) => [.. Timeline(own, generatedBetween).Select(f => f.Ms)];

    /// <summary>The same with the moment each frame was handed over (null in a file without a clock).</summary>
    private static IEnumerable<(double? Time, double Ms)> Timeline(IReadOnlyList<FrameSample> own, bool generatedBetween)
    {
        if (!generatedBetween || own.Any(f => f.Time is null)) return own.Where(f => f.BetweenPresents > 0).Select(f => (f.Time, f.BetweenPresents));
        return own.Zip(own.Skip(1)).Where(f => !f.Second.StartsChain).Select(f => (f.Second.Time, Ms: f.Second.Time!.Value - f.First.Time!.Value)).Where(f => f.Ms is > 0 and < 5000);
    }

    /// <summary>The frames the game made itself, each with the moment it was handed over and the time it took. Without those of a file that has no clock.</summary>
    public static IReadOnlyList<(double Time, double Ms)> Timeline(FrameCapture capture)
    {
        var own = capture.Frames.Where(f => !f.Generated).ToList();
        return [.. Timeline(own, own.Count < capture.Frames.Count).Where(f => f.Time is not null).Select(f => (f.Time!.Value, f.Ms))];
    }

    /// <summary>A share of the run; null when nothing was measured. The graphics share can come out a little above 1 with hardware-accelerated GPU scheduling.</summary>
    private static double? Share(double part, double total) => part <= 0 ? null : Math.Min(1, part / total);

    private static (double? Ms, string? Source) Latency(IReadOnlyList<FrameSample> frames)
    {
        double? Median(Func<FrameSample, double?> value)
        {
            var values = frames.Select(value).OfType<double>().Order().ToList();
            return values.Count >= MinInputFrames ? Percentile(values, 0.5) : null;
        }
        if (Median(f => f.PcLatency) is { } game) return (game, LatencySource.Game);
        if (Median(f => f.InputLatency) is { } input) return (input, LatencySource.Input);
        return Median(f => f.UntilDisplayed + f.CpuBusy) is { } frame ? (frame, LatencySource.Frame) : (null, null);
    }

    /// <summary>
    /// What set the pace. No source gives numbers for this and none says that these columns alone tell a limiter from a
    /// slow processor, so a limit is only named at a known frame rate or with frame times as even as only a limiter makes them.
    /// </summary>
    private static (string? Limit, double? Fps) LimitOf(IReadOnlyList<FrameSample> frames, IReadOnlyList<double> sorted, double? gpu, bool generated, KnownLimits limits)
    {
        // With generated frames the graphics share no longer describes the game's frames.
        if (gpu is not { } share || generated) return (null, null);
        if (share >= GpuLimited) return (FrameLimit.GraphicsCard, null);
        if (share >= GpuIdle) return (FrameLimit.Unclear, null);
        var fps = 1000 / Percentile(sorted, 0.5);
        bool Near(double limit) => limit > 0 && Math.Abs(fps - limit) <= limit * NearLimit;

        // V-Sync first: at the refresh rate a frame limit and V-Sync look the same but for what the game asked Windows for.
        var synced = frames.Count(f => f.SyncInterval >= 1) > frames.Count / 2 && frames.Count(f => f.AllowsTearing == true) < frames.Count / 2;
        if (synced && limits.RefreshHz.SelectMany(hz => new[] { hz, hz / 2, hz / 3, hz / 4 }).FirstOrDefault(Near) is > 0 and var tied) return (FrameLimit.VSync, tied);
        if (limits.DriverCap is { } cap && Near(cap)) return (FrameLimit.FrameCap, cap);
        var spread = Spread(sorted);
        if (spread <= RefreshSpread && limits.RefreshHz.FirstOrDefault(Near) is > 0 and var refresh) return (FrameLimit.FrameCap, refresh);
        return spread <= SteadySpread ? (FrameLimit.Steady, fps) : (FrameLimit.NotGraphicsCard, null);
    }

    /// <summary>
    /// How far the middle half of the frame times lies apart, scaled so that it equals standard deviation divided by mean
    /// for evenly scattered values. The plain standard deviation would call a capped run uneven for one single hitch.
    /// </summary>
    internal static double Spread(IReadOnlyList<double> sorted) =>
        (Percentile(sorted, 0.75) - Percentile(sorted, 0.25)) / 1.349 / Percentile(sorted, 0.5);

    /// <summary>
    /// Tunero's own rule for a spike: a frame that takes more than twice as long as is usual in the half second before it
    /// and in the half second after it (the median of each), and at least 4 ms longer. Compared with both sides, a slow
    /// scene is not one long row of spikes, and its first frames are none either; the 4 ms keep differences out that nobody
    /// sees at several hundred FPS.
    /// </summary>
    /// <returns>The place of each spike in the list, and what was usual around it.</returns>
    public static IReadOnlyList<(int Index, double Usual)> FindSpikes(IReadOnlyList<double> frameTimes)
    {
        const double side = 500;
        var starts = new double[frameTimes.Count];
        for (var i = 1; i < starts.Length; i++) starts[i] = starts[i - 1] + frameTimes[i - 1];
        // The frames on each side, kept in order of length while the frame looked at moves along the run.
        List<double> before = [], after = [];
        static void Add(List<double> sorted, double time)
        {
            var at = sorted.BinarySearch(time);
            sorted.Insert(at < 0 ? ~at : at, time);
        }
        static void Remove(List<double> sorted, double time) => sorted.RemoveAt(sorted.BinarySearch(time));
        var spikes = new List<(int, double)>();
        int first = 0, next = 0;
        for (var i = 0; i < frameTimes.Count; i++)
        {
            for (; next < frameTimes.Count && (next <= i || starts[next] <= starts[i] + frameTimes[i] + side); next++) Add(after, frameTimes[next]);
            Remove(after, frameTimes[i]);
            for (; first < i && starts[first] + frameTimes[first] < starts[i] - side; first++) Remove(before, frameTimes[first]);
            // At the start and the end of the run there is one side only.
            var usual = before.Count == 0 ? Percentile(after, 0.5) : after.Count == 0 ? Percentile(before, 0.5) : Math.Max(Percentile(before, 0.5), Percentile(after, 0.5));
            if (frameTimes[i] > usual * 2 && frameTimes[i] >= usual + SpikeMs) spikes.Add((i, usual));
            Add(before, frameTimes[i]);
        }
        return spikes;
    }

    public static int CountSpikes(IReadOnlyList<double> frameTimes) => FindSpikes(frameTimes).Count;

    /// <summary>Between two values the result is interpolated.</summary>
    public static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) return double.NaN;
        var rank = p * (sorted.Count - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }
}
