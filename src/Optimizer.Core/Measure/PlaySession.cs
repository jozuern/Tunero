using System.Diagnostics;
using Optimizer.Core.Activity;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Measure;

/// <summary>
/// The PC's own counter in milliseconds: the time line of a play check. PresentMon writes its frames with it and Tunero's
/// readings are taken by it, so a slow frame finds the reading that covers it without any clock being set right.
/// </summary>
public static class PlayClock
{
    public static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
}

/// <summary>What the PC did in the time since the reading before it. Null is "not known", never 0.</summary>
/// <param name="Time">When it was taken, on the <see cref="PlayClock"/>.</param>
public sealed record PlayReading(double Time)
{
    /// <summary>
    /// The other programs that did something worth a word (<see cref="PlayReader.Trim"/>), without the game, Tunero and
    /// PresentMon; null when the programs could not be read.
    /// </summary>
    public ActivityResult? Programs { get; init; }

    /// <summary>All programs together and the ones besides the game, in percent of the whole processor.</summary>
    public double? Processor { get; init; }
    public double? OtherPrograms { get; init; }

    public SystemLoad? Load { get; init; }
    public ThrottleSample? Limits { get; init; }

    /// <summary>What all programs use of the own memory of the card the game runs on, and how much it has, in bytes.</summary>
    public double? GraphicsMemory { get; init; }
    public double? GraphicsMemoryTotal { get; init; }

    /// <summary>The game was in front; null when Windows does not say.</summary>
    public bool? InFront { get; init; }
}

/// <summary>Some seconds of frames in a few numbers.</summary>
/// <param name="Start">On the <see cref="PlayClock"/>, as <paramref name="End"/>.</param>
/// <param name="Fps">Frames the game made per second.</param>
/// <param name="Limit">One of <see cref="FrameLimit"/>; null when it could not be told.</param>
public sealed record PlayStretch(double Start, double End, int Frames, double Fps, string? Limit = null, double? LimitFps = null)
{
    /// <summary>The driver or the game marked generated frames in it, so the graphics card's share says nothing about the game's frames.</summary>
    public bool Generated { get; init; }

    public double Seconds => (End - Start) / 1000;
}

/// <summary>A frame that took far longer than those around it (<see cref="FrameAnalysis.FindSpikes"/>).</summary>
/// <param name="Time">When it was handed over, on the <see cref="PlayClock"/>.</param>
/// <param name="Usual">What the frames around it took.</param>
public sealed record PlaySpike(double Time, double Ms, double Usual)
{
    /// <summary>The middle of the frame: it began long before it was handed over.</summary>
    public double Middle => Time - Ms / 2;
}

/// <summary>
/// The frames of a play check, reduced as soon as a part of it is recorded: six hours at 144 FPS are three million
/// frames, of which the verdict needs the pace of every few seconds and the spikes.
/// </summary>
/// <param name="Lost">Windows dropped some of the trace's events: frames can be missing.</param>
public sealed record PlayFrames(IReadOnlyList<PlayStretch> Stretches, IReadOnlyList<PlaySpike> Spikes, double LongestMs, bool Lost = false)
{
    /// <summary>The time that is not in here (<see cref="FrameCapture.LeftOutMs"/>).</summary>
    public double LeftOutMs { get; init; }

    public static PlayFrames Of(FrameCapture capture, KnownLimits limits, TimeSpan stretch, bool lost = false)
    {
        var frames = FrameAnalysis.Timeline(capture);
        if (frames.Count == 0) return new PlayFrames([], [], 0, lost);
        var spikes = FrameAnalysis.FindSpikes([.. frames.Select(f => f.Ms)]).Select(s => new PlaySpike(frames[s.Index].Time, frames[s.Index].Ms, s.Usual)).ToList();
        var (first, length) = (frames[0].Time, stretch.TotalMilliseconds);
        int Part(double time) => (int)((time - first) / length);
        var own = frames.ToLookup(f => Part(f.Time));
        var stretches = new List<PlayStretch>();
        foreach (var part in capture.Frames.Where(f => f.Time >= first).GroupBy(f => Part(f.Time!.Value)))
        {
            var (count, took) = (own[part.Key].Count(), own[part.Key].Sum(f => f.Ms));
            if (count == 0) continue;
            var (start, samples) = (first + part.Key * length, part.ToList());
            var stats = FrameAnalysis.Summarize(new FrameCapture(samples, capture.PresentMode), limits);
            stretches.Add(new PlayStretch(start, start + length, count, count * 1000 / took, stats?.Limit, stats?.LimitFps) { Generated = samples.Any(f => f.Generated) });
        }
        return new PlayFrames(stretches, spikes, frames.Max(f => f.Ms), lost) { LeftOutMs = capture.LeftOutMs };
    }

    /// <summary>This part and the one recorded after it.</summary>
    public PlayFrames With(PlayFrames next) =>
        new([.. Stretches, .. next.Stretches], [.. Spikes, .. next.Spikes], Math.Max(LongestMs, next.LongestMs), Lost || next.Lost) { LeftOutMs = LeftOutMs + next.LeftOutMs };
}

/// <summary>One play check as it was recorded: the frames of the game and what the PC did meanwhile, on one time line.</summary>
/// <param name="Started">The moment <paramref name="StartTime"/> in Coordinated Universal Time.</param>
/// <param name="StartTime">On the <see cref="PlayClock"/>.</param>
public sealed record PlaySession(string Game, DateTime Started, double StartTime, PlayFrames Frames, IReadOnlyList<PlayReading> Readings)
{
    public DateTime At(double time) => Started.AddMilliseconds(time - StartTime);
}
