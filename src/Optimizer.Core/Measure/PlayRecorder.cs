using Optimizer.Core.Actions;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Measure;

/// <summary>One recording of a game, or one part of a long one.</summary>
/// <param name="Delay">Seconds until it starts: the time to go back to the game.</param>
public sealed record FramePart(string Program, TimeSpan Length, int Delay)
{
    /// <summary>Called when the recorder runs, the moment its delay begins to count (from any thread).</summary>
    public Action? Started { get; init; }

    /// <summary>
    /// The recording ends when its file is larger than this. A frame takes about 300 bytes, so 15 minutes at 144 FPS are
    /// about 40 MB; only a game that makes far more than a thousand frames per second gets here.
    /// </summary>
    public long MaxBytes { get; init; } = 512L * 1024 * 1024;

    internal TimeSpan SizeGlance { get; init; } = TimeSpan.FromSeconds(10);
}

/// <param name="Lost">Windows dropped some of the trace's events.</param>
/// <param name="Full">It ended because its file had grown to <see cref="FramePart.MaxBytes"/>.</param>
public sealed record RecordedFrames(FrameCapture Capture, bool Lost = false, bool Full = false);

/// <summary>Records the frames of a running game; tests hand over made-up ones.</summary>
public interface IFrameSource
{
    /// <summary>The frames until the part is over, the game ends or it is stopped, which keeps what was recorded. Null when there were none.</summary>
    Task<RecordedFrames?> RecordAsync(FramePart part, CancellationToken stop);
}

/// <param name="exe">Extracts the embedded PresentMon and returns its path.</param>
public sealed class PresentMonFrames(IProcessRunner processes, Func<string> exe, string folder) : IFrameSource
{
    public async Task<RecordedFrames?> RecordAsync(FramePart part, CancellationToken stop) =>
        await PresentMon.RecordAsync(processes, await Task.Run(exe, CancellationToken.None), part, folder, PresentMon.StopSession, stop);
}

/// <summary>Reads what the PC does while a game runs; tests give made-up readings.</summary>
public interface IPlayReader : IDisposable
{
    /// <summary>What happened since the last call. The first call only gives the counters their start.</summary>
    PlayReading Read(double time);
}

/// <param name="Length">Up to <see cref="PlayRecorder.LongestRecording"/>; above <see cref="PlayRecorder.LongestPart"/> it counts as a long one.</param>
public sealed record PlayRequest(string Program, TimeSpan Length, int Delay)
{
    public KnownLimits Limits { get; init; } = KnownLimits.None;

    /// <summary>Called once, when the first part begins to count its delay (from any thread).</summary>
    public Action? Started { get; init; }

    public bool IsLong => Length > PlayRecorder.LongestPart;
}

/// <summary>
/// Records a play check: the frames of the game and, beside them, one reading per second of what the PC does. It must not
/// cost the frames it looks for. So the readings run on a thread the game goes before, a reading that takes long makes
/// the ones after it rarer (<see cref="Budget"/>), and nothing is worked out before the recording is over. A long
/// recording reads every five seconds and records its frames in parts, so the file on the disk is never larger than one
/// part and only the numbers of the parts before it stay in memory.
/// </summary>
/// <param name="open">Opens the readers; when that fails the frames are recorded without them.</param>
public sealed class PlayRecorder(IFrameSource frames, Func<IPlayReader> open)
{
    public static readonly TimeSpan LongestPart = TimeSpan.FromMinutes(15), LongestRecording = TimeSpan.FromHours(6);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1), LongInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Stretch = TimeSpan.FromSeconds(3), LongStretch = TimeSpan.FromSeconds(10);

    /// <summary>The share of one processor thread the readings may take at most, measured by how long they take.</summary>
    public const double Budget = 0.02;

    /// <summary>So many failed readings in a row, and it stops trying.</summary>
    private const int MaxFailures = 5;

    // The clocks and the wait; tests give their own.
    internal Func<TimeSpan, CancellationToken, Task> Wait { get; init; } = Task.Delay;
    internal Func<double> Clock { get; init; } = () => PlayClock.Now;
    internal Func<DateTime> Now { get; init; } = () => DateTime.UtcNow;

    /// <summary>Null when the game showed no frames.</summary>
    /// <param name="stop">Ends the recording and keeps what there is.</param>
    public async Task<PlaySession?> RecordAsync(PlayRequest request, CancellationToken stop)
    {
        var readings = new List<PlayReading>();
        using var over = new CancellationTokenSource();
        var (started, start) = (Now(), Clock());
        var watching = Task.Run(() => WatchAsync(request.IsLong ? LongInterval : Interval, readings, over.Token), CancellationToken.None);
        PlayFrames? recorded = null;
        try
        {
            recorded = await RecordPartsAsync(request, stop);
        }
        finally
        {
            await over.CancelAsync();
            await watching;
        }
        return recorded is null ? null : new PlaySession(request.Program, started, start, recorded, readings);
    }

    private async Task<PlayFrames?> RecordPartsAsync(PlayRequest request, CancellationToken stop)
    {
        PlayFrames? recorded = null;
        var (end, delay) = (Clock() + request.Delay * 1000 + request.Length.TotalMilliseconds, request.Delay);
        for (var left = request.Length; left > TimeSpan.Zero && !stop.IsCancellationRequested; left = TimeSpan.FromMilliseconds(end - Clock()))
        {
            var length = left < LongestPart ? left : LongestPart;
            var began = Clock();
            RecordedFrames? part;
            try
            {
                part = await frames.RecordAsync(new FramePart(request.Program, length, delay) { Started = recorded is null ? request.Started : null }, stop);
            }
            catch (Exception ex) when (recorded is not null)
            {
                Log.Warn("playcheck", $"the recording ended early: {ex.Message}");
                break;
            }
            // Without a frame the game is gone, or was never there.
            if (part is null) break;
            var numbers = Quietly(() => PlayFrames.Of(part.Capture, request.Limits, request.IsLong ? LongStretch : Stretch, part.Lost));
            recorded = recorded?.With(numbers) ?? numbers;
            // It ended by itself long before its time: the game was closed.
            if (!part.Full && Clock() - began < (length.TotalSeconds + delay) * 1000 - 5000) break;
            delay = 0;
        }
        return recorded;
    }

    private async Task WatchAsync(TimeSpan interval, List<PlayReading> readings, CancellationToken over)
    {
        IPlayReader reader;
        try
        {
            reader = open();
        }
        catch (Exception ex)
        {
            Log.Warn("playcheck", $"the readers did not open: {ex.Message}");
            return;
        }
        using (reader)
        {
            var (pause, failures, first) = (interval, 0, true);
            while (failures < MaxFailures)
            {
                var began = Clock();
                try
                {
                    var reading = Quietly(() => reader.Read(began));
                    if (!first) readings.Add(reading);
                    (failures, first) = (0, false);
                }
                catch (Exception ex)
                {
                    if (failures++ == 0) Log.Warn("playcheck", $"not read: {ex.Message}");
                }
                pause = TimeSpan.FromMilliseconds(Math.Max(interval.TotalMilliseconds, (Clock() - began) / Budget));
                try
                {
                    await Wait(pause, over).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                if (over.IsCancellationRequested) return;
            }
        }
    }

    /// <summary>Runs work below the priority of the game, and of everything else that has something to do.</summary>
    private static T Quietly<T>(Func<T> work)
    {
        var thread = Thread.CurrentThread;
        var before = thread.Priority;
        thread.Priority = ThreadPriority.BelowNormal;
        try
        {
            return work();
        }
        finally
        {
            thread.Priority = before;
        }
    }
}
