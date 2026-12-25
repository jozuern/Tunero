using System.Diagnostics;
using System.Globalization;

namespace Optimizer.Core.Measure;

/// <summary>
/// One row of a PresentMon file: a frame the game handed to Windows, or one that was generated between two of them. Times in
/// milliseconds; null where PresentMon wrote NA or the file has no such column (never 0, which would count as a measurement).
/// </summary>
public readonly record struct FrameSample(double BetweenPresents)
{
    /// <summary>
    /// When the game handed the frame over: since PresentMon's session began, or on the PC's own counter
    /// (<see cref="PlayClock"/>) in a file that was written with it.
    /// </summary>
    public double? Time { get; init; }

    /// <summary>From handing the frame over until it was on the screen; null for a frame that never was.</summary>
    public double? UntilDisplayed { get; init; }

    /// <summary>How long the frame before it stayed on the screen.</summary>
    public double? BetweenDisplays { get; init; }

    /// <summary>
    /// From the end of the last present call to the start of this one. Time that passed, not processor load: a frame limiter
    /// that waits inside the game counts as busy.
    /// </summary>
    public double? CpuBusy { get; init; }

    /// <summary>The time a graphics engine worked for the game. PresentMon writes 0 for "not known".</summary>
    public double? GpuBusy { get; init; }

    /// <summary>From an input to the frame that shows it, as the game itself reports it (Reflex markers); most games do not.</summary>
    public double? PcLatency { get; init; }

    /// <summary>From the first new key press or mouse movement to the frame that shows it; only frames with new input have it.</summary>
    public double? InputLatency { get; init; }

    /// <summary>The driver or a game library says that it made this frame. NVIDIA's frame generation says nothing.</summary>
    public bool Generated { get; init; }

    /// <summary>The first frame of a swap chain that the game made after another one: the time between them is not that of a frame.</summary>
    public bool StartsChain { get; init; }

    /// <summary>1 or more: the game asked Windows to wait for the monitor (V-Sync in the game, not in the driver).</summary>
    public int? SyncInterval { get; init; }

    /// <summary>The frame may be shown in the middle of a refresh, which G-SYNC and FreeSync need too.</summary>
    public bool? AllowsTearing { get; init; }
}

/// <summary>The frames of one capture and how the game showed most of them (PresentMon's name of the present mode).</summary>
public sealed record FrameCapture(IReadOnlyList<FrameSample> Frames, string? PresentMode)
{
    /// <summary>Milliseconds in which only frames were recorded that are not in here: those of another swap chain.</summary>
    public double LeftOutMs { get; init; }

    /// <summary>A pause of this length is a loading screen or a stopped game, not a frame.</summary>
    private const double LongestFrame = 5000;

    /// <summary>
    /// Reads a PresentMon file by its column names: the current ones, and those of the 1.x format that Tunero recorded up to
    /// 1.8. A row that is cut off or holds no frame time is left out. A game can draw into more than one swap chain (an
    /// overlay, a launcher window of the same name): the one with the most frames counts, together with those of the same
    /// program that come before or after it and never beside it, because a game makes its swap chain again when the
    /// resolution or the full screen changes. Null without a frame time column.
    /// </summary>
    public static FrameCapture? Parse(IEnumerable<string> csvLines)
    {
        using var lines = csvLines.GetEnumerator();
        if (!lines.MoveNext()) return null;
        var header = lines.Current.TrimStart('\uFEFF').Split(',').Select(h => h.Trim()).ToArray();
        int Column(string name) => Array.FindIndex(header, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        var between = Column("MsBetweenPresents");
        if (between < 0) return null;
        int process = Column("ProcessID"), chain = Column("SwapChainAddress"), mode = Column("PresentMode"), type = Column("FrameType");
        int time = Column("TimeInMs"), seconds = Column("TimeInSeconds"), counter = Column("TimeInQPC"), until = Column("MsUntilDisplayed"), displays = Column("MsBetweenDisplayChange");
        int cpu = Column("MsCPUBusy"), gpu = Column("MsGPUBusy"), pc = Column("MsPCLatency"), input = Column("MsAllInputToPhotonLatency");
        int sync = Column("SyncInterval"), tearing = Column("AllowsTearing");

        var chains = new Dictionary<(string, string), (List<FrameSample> Frames, Dictionary<string, int> Modes)>();
        while (lines.MoveNext())
        {
            var cells = lines.Current.Split(',');
            string? Text(int column) => column >= 0 && column < cells.Length ? cells[column].Trim() : null;
            double? Number(int column) => double.TryParse(Text(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;

            // A frame without any type information is written as "Application".
            var generated = Text(type) is { Length: > 0 } t && !t.Equals("Application", StringComparison.OrdinalIgnoreCase) && !t.Equals("Unknown", StringComparison.OrdinalIgnoreCase);
            if (Number(between) is not { } ms || ms >= LongestFrame || ms < 0 || (ms == 0 && !generated)) continue;
            var key = (Text(process) ?? "", Text(chain) ?? "");
            if (!chains.TryGetValue(key, out var found)) chains[key] = found = ([], []);
            found.Frames.Add(new FrameSample(ms)
            {
                Time = Number(time) ?? Number(seconds) * 1000 ?? Number(counter) * 1000 / Stopwatch.Frequency,
                UntilDisplayed = Number(until),
                BetweenDisplays = Number(displays),
                CpuBusy = Number(cpu),
                GpuBusy = Number(gpu),
                PcLatency = Number(pc),
                InputLatency = Number(input),
                Generated = generated,
                SyncInterval = (int?)Number(sync),
                AllowsTearing = Number(tearing) is { } allowed ? allowed != 0 : null,
            });
            if (Text(mode) is { Length: > 0 } m) found.Modes[m] = found.Modes.GetValueOrDefault(m) + 1;
        }
        if (chains.Count == 0) return new FrameCapture([], null);
        var all = chains.Select(c => (Process: c.Key.Item1, c.Value.Frames, c.Value.Modes, Range: RangeOf(c.Value.Frames))).OrderByDescending(c => c.Frames.Count).ToList();
        var kept = all.Take(1).ToList();
        foreach (var next in all.Skip(1).Where(c => c.Process == kept[0].Process && c.Range is not null))
            if (kept.All(k => k.Range is { } range && (next.Frames[^1].Time <= range.From || next.Frames[0].Time >= range.To))) kept.Add(next);
        var frames = kept.Count == 1 ? kept[0].Frames
            : kept.OrderBy(k => k.Range!.Value.From).SelectMany((k, i) => k.Frames.Select((f, n) => i > 0 && n == 0 ? f with { StartsChain = true } : f)).ToList();
        return new FrameCapture(frames, kept.SelectMany(k => k.Modes).GroupBy(m => m.Key, m => m.Value).MaxBy(g => g.Sum())?.Key)
        {
            LeftOutMs = Covered(all.Select(c => c.Range)) - Covered(kept.Select(c => c.Range)),
        };
    }

    /// <summary>From the start of the first frame to the last one; null in a file without a clock.</summary>
    private static (double From, double To)? RangeOf(List<FrameSample> frames) =>
        frames[0].Time is { } first && frames[^1].Time is { } last ? (first - frames[0].BetweenPresents, last) : null;

    /// <summary>The time that at least one of the ranges covers.</summary>
    private static double Covered(IEnumerable<(double From, double To)?> ranges)
    {
        double covered = 0, end = double.NegativeInfinity;
        foreach (var (from, to) in ranges.OfType<(double From, double To)>().OrderBy(r => r.From))
        {
            covered += Math.Max(0, to - Math.Max(from, end));
            end = Math.Max(end, to);
        }
        return covered;
    }

    /// <summary>
    /// The capture without its beginning: the game comes to the front and the trace starts, which costs frames that say
    /// nothing about the scene.
    /// </summary>
    public FrameCapture Without(TimeSpan start)
    {
        if (Frames.Count == 0) return this;
        var skip = 0;
        // The clock of the file; an old file without one is added up from its frame times.
        if (Frames[0].Time is { } first)
        {
            while (skip < Frames.Count && Frames[skip].Time is { } t && t < first + start.TotalMilliseconds) skip++;
        }
        else
        {
            for (var passed = 0.0; skip < Frames.Count && passed < start.TotalMilliseconds; skip++) passed += Frames[skip].BetweenPresents;
        }
        return this with { Frames = Frames.Skip(skip).ToList() };
    }
}
