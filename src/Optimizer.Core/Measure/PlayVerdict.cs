using Optimizer.Core.Activity;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Measure;

/// <summary>One thing a play check can say. The names are stored with a saved result: they keep their meaning.</summary>
public enum PlayFinding
{
    // What set the pace most of the time, or why that cannot be said
    TooShort,
    GraphicsCard,
    VSync,
    FrameCap,
    Steady,
    NotGraphicsCard,
    Changing,
    Unclear,
    NoGraphicsTimes,
    GeneratedFrames,

    // What stood out over the whole time; most of these can also come together with spikes or a drop
    ProcessorFull,
    OtherPrograms,
    ProcessorHeld,
    GraphicsHeat,
    GraphicsHeld,
    GraphicsMemoryFull,
    MemoryFull,
    CommitFull,
    BusyProgram,
    BusyDrive,

    // Spikes
    NoSpikes,
    Spikes,
    MostlyAtStart,
    TooFewMoments,
    Unexplained,

    // Longer stretches with a much lower frame rate
    Drop,
    MoreDrops,

    // What the result does not hold
    Behind,
    Lost,
    NoReadings,
}

/// <summary>One sentence of the verdict as its kind and its numbers; the app makes the words. Which numbers are there depends on the kind.</summary>
public sealed record PlayLine(PlayFinding Kind)
{
    /// <summary>A program, or the letters of a drive (its number when it has none).</summary>
    public string? Name { get; init; }

    /// <summary>Share of the time (0 to 1).</summary>
    public double Share { get; init; }

    /// <summary>FPS, percent, bytes or milliseconds.</summary>
    public double Value { get; init; }

    /// <summary>What <see cref="Value"/> is measured against.</summary>
    public double Total { get; init; }

    public int Count { get; init; }
    public int Of { get; init; }

    /// <summary>When it began and how long it lasted.</summary>
    public DateTime? At { get; init; }
    public double Seconds { get; init; }

    /// <summary>What was so at the same time, or the parts it is made of.</summary>
    public IReadOnlyList<PlayLine> With { get; init; } = [];
}

/// <summary>
/// What a play check found out. <see cref="Of"/> is a pure function of the recording; the limits in it are Tunero's own.
/// A sentence names something only when the numbers carry it: the pace needs a clear majority of the time, and a program
/// or a drive that was busy together with the spikes must have been so far more often than chance would have it. That
/// says what came together, never what caused it.
/// </summary>
/// <param name="Pace">What set the pace: one line.</param>
/// <param name="Strain">What stood out over the whole time.</param>
/// <param name="Notes">What limits this result.</param>
public sealed record PlayVerdict(PlayLine Pace, IReadOnlyList<PlayLine> Strain, IReadOnlyList<PlayLine> Spikes, IReadOnlyList<PlayLine> Drops, IReadOnlyList<PlayLine> Notes)
{
    /// <summary>The time that counts: with the game in front.</summary>
    public double Seconds { get; init; }

    public double AverageFps { get; init; }
    public int SpikeCount { get; init; }

    /// <summary>With less than this nothing is said.</summary>
    public const double MinSeconds = 30;

    /// <summary>One limit holds for at least this part of the time, or the verdict is that it changes.</summary>
    public const double Most = 0.6;

    /// <summary>Full memory of the PC or the graphics card counts from this part of the time on.</summary>
    public const double Often = 0.3;

    /// <summary>The other programs together use this much of the processor before they are worth a sentence.</summary>
    public const double OthersPercent = 10;

    /// <summary>
    /// The graphics memory counts as full from here on. Games fill a large part of it on purpose; only at the edge does
    /// Windows have to demote something ("when memory pressure requires that some of its resources be demoted",
    /// https://learn.microsoft.com/windows/win32/direct3d12/residency).
    /// </summary>
    public const double FullGraphicsMemory = 0.95;

    /// <summary>A card with less memory of its own works in the PC's memory (a processor's graphics unit): full is normal there.</summary>
    private const double LeastGraphicsMemory = 2.0 * 1024 * 1024 * 1024;

    /// <summary>Fewer readings than this say nothing about the time.</summary>
    private const int MinReadings = 10;

    /// <summary>With fewer moments with spikes nothing can be told from chance.</summary>
    public const int MinMoments = 3;

    /// <summary>Accepted chance that a coincidence is named as more than one, over everything that is compared in a recording.</summary>
    public const double AcceptedChance = 0.01;

    /// <summary>At most so many things are named beside the spikes, and so many drops.</summary>
    private const int MaxNamed = 3;

    /// <summary>A drop: at least this long below this part of the usual frame rate, and not the state of a third of the recording.</summary>
    private const double DropSeconds = 10, DropBelow = 0.6, MaxDropShare = 0.3;

    /// <summary>A reading with the moment it begins at: the time of the reading before it.</summary>
    private sealed record Span(double From, PlayReading Reading)
    {
        public double To => Reading.Time;
    }

    /// <summary>Something that is so or not in each reading.</summary>
    private sealed record Condition(PlayFinding Kind, string? Name, IReadOnlyList<bool> Holds);

    /// <summary>Spikes close together: they are one coincidence and not several.</summary>
    private sealed record Moment(double From, double To, int Spikes);

    public static PlayVerdict Of(PlaySession session)
    {
        var spans = session.Readings.Zip(session.Readings.Skip(1), (before, reading) => new Span(before.Time, reading)).ToList();
        var front = Overlaps(session.Frames.Stretches, spans);
        var behind = front.Where(s => s.Value.Any(r => r.Reading.InFront == false)).Select(s => s.Key).ToHashSet();
        var played = session.Frames.Stretches.Where(s => !behind.Contains(s)).ToList();
        var during = played.SelectMany(s => front[s]).Distinct().OrderBy(s => s.To).ToList();

        var notes = new List<PlayLine>();
        var share = session.Frames.Stretches.Count == 0 ? 0 : (double)behind.Count / session.Frames.Stretches.Count;
        if (share > 0.05) notes.Add(new(PlayFinding.Behind) { Share = share });
        if (session.Frames.Lost) notes.Add(new(PlayFinding.Lost));

        var time = played.Sum(Took);
        var pace = PaceOf(played, time);
        var fps = time > 0 ? played.Sum(s => s.Frames) / time : 0;
        if (pace.Kind == PlayFinding.TooShort) return new PlayVerdict(pace, [], [], [], notes) { Seconds = time, AverageFps = fps };

        var spikes = session.Frames.Spikes.Where(s => played.Any(p => s.Time >= p.Start && s.Time < p.End)).ToList();
        var watched = during.Count >= MinReadings;
        if (!watched) notes.Add(new(PlayFinding.NoReadings));
        var conditions = watched ? Conditions(session, during) : [];
        return new PlayVerdict(pace, watched ? StrainOf(session, during) : [], SpikeLines(spikes, played, during, conditions, watched, session.Frames), DropLines(session, played, during, conditions), notes)
        {
            Seconds = time,
            AverageFps = fps,
            SpikeCount = spikes.Count,
        };
    }

    /// <summary>The time a stretch's frames took: a loading screen without frames is not in it.</summary>
    private static double Took(PlayStretch s) => s.Fps > 0 ? s.Frames / s.Fps : 0;

    /// <summary>The readings that cover any part of each stretch.</summary>
    private static Dictionary<PlayStretch, List<Span>> Overlaps(IReadOnlyList<PlayStretch> stretches, List<Span> spans)
    {
        var result = new Dictionary<PlayStretch, List<Span>>(ReferenceEqualityComparer.Instance);
        var first = 0;
        foreach (var stretch in stretches)
        {
            while (first < spans.Count && spans[first].To <= stretch.Start) first++;
            result[stretch] = [.. spans.Skip(first).TakeWhile(s => s.From < stretch.End)];
        }
        return result;
    }

    // ---------------- What set the pace ----------------

    private static PlayLine PaceOf(List<PlayStretch> played, double time)
    {
        if (time < MinSeconds) return new(PlayFinding.TooShort) { Seconds = time };
        var judged = played.Where(s => s.Limit is not null).ToList();
        var known = judged.Sum(Took);
        if (known < time / 2) return new(played.Where(s => s.Generated).Sum(Took) >= time / 2 ? PlayFinding.GeneratedFrames : PlayFinding.NoGraphicsTimes);

        double Share(params string[] limits) => judged.Where(s => limits.Contains(s.Limit)).Sum(Took) / known;
        var held = Share(FrameLimit.VSync, FrameLimit.FrameCap, FrameLimit.Steady);
        if (held >= Most) return Held(judged, held);
        double card = Share(FrameLimit.GraphicsCard), spare = Share(FrameLimit.NotGraphicsCard);
        if (card >= Most) return new(PlayFinding.GraphicsCard) { Share = card };
        if (spare >= Most) return new(PlayFinding.NotGraphicsCard) { Share = spare };
        return new(PlayFinding.Changing)
        {
            With = [.. new[] { new PlayLine(PlayFinding.GraphicsCard) { Share = card }, new(PlayFinding.FrameCap) { Share = held }, new(PlayFinding.NotGraphicsCard) { Share = spare },
                new(PlayFinding.Unclear) { Share = Share(FrameLimit.Unclear) } }.Where(l => l.Share >= 0.01).OrderByDescending(l => l.Share)],
        };
    }

    /// <summary>Held at a frame rate: by the kind of limit that was seen most, at the frame rate in the middle of what it was held at.</summary>
    private static PlayLine Held(List<PlayStretch> stretches, double share)
    {
        var most = stretches.Where(s => FrameLimit.IsCap(s.Limit)).GroupBy(s => s.Limit).MaxBy(g => g.Sum(Took))!;
        var rates = most.Select(s => s.LimitFps ?? s.Fps).Order().ToList();
        return new(most.Key switch { FrameLimit.VSync => PlayFinding.VSync, FrameLimit.FrameCap => PlayFinding.FrameCap, _ => PlayFinding.Steady }) { Share = share, Value = rates[rates.Count / 2] };
    }

    // ---------------- What stood out ----------------

    private static bool GraphicsMemoryFull(PlayReading r) => r is { GraphicsMemory: { } used, GraphicsMemoryTotal: >= LeastGraphicsMemory and var total } && used >= total * FullGraphicsMemory;

    private static bool MemoryFull(PlayReading r) => r.Load is { MemoryTotal: > 0 } l && l.MemoryAvailable < l.MemoryTotal * SlowNow.FreeMemoryShare && l.MemoryAvailable < SlowNow.FreeMemory;

    private static bool CommitFull(PlayReading r) => r.Load is { CommitLimit: > 0 } l && l.Commit >= l.CommitLimit * SlowNow.FullCommit;

    private static bool Reason(PlayReading r, Func<string, bool> counts) => r.Limits?.Gpus.Any(g => Interop.Nvml.LimitingReasons(g.Reasons ?? 0).Any(counts)) == true;

    private static ActivityLog Programs(PlaySession session, IEnumerable<Span> during)
    {
        // Tunero is not in the readings any more, so there is no process of its own to leave out.
        var log = new ActivityLog(ownPid: -1, capacity: int.MaxValue);
        var none = new ActivityResult(new Dictionary<DeviceKey, DeviceActivity>(), false, null);
        foreach (var span in during) log.Add(session.At(span.To), span.Reading.Programs ?? none);
        return log;
    }

    private static List<PlayLine> StrainOf(PlaySession session, List<Span> during)
    {
        var readings = during.Select(s => s.Reading).ToList();
        var lines = new List<PlayLine>();
        void Often(PlayFinding kind, Func<PlayReading, bool> holds, Func<PlayReading, double> value, Func<PlayReading, double> total)
        {
            var some = readings.Where(holds).ToList();
            var share = (double)some.Count / readings.Count;
            if (share >= PlayVerdict.Often) lines.Add(new(kind) { Share = share, Value = some.Max(value), Total = some.Max(total) });
        }
        Often(PlayFinding.GraphicsMemoryFull, GraphicsMemoryFull, r => r.GraphicsMemory!.Value, r => r.GraphicsMemoryTotal!.Value);

        // The same lines as the throttle check, which measures nothing else.
        var limits = ThrottleMonitor.Summarize([.. readings.Select(r => r.Limits).OfType<ThrottleSample>()]);
        if (limits.GpuThermal) lines.Add(new(PlayFinding.GraphicsHeat) { Share = limits.GpuReasonShare[ThrottleReason.Thermal], Value = limits.GpuMaxTempC ?? 0 });
        if (limits.GpuSlowdown) lines.Add(new(PlayFinding.GraphicsHeld) { Share = Math.Min(1, limits.GpuReasonShare.Where(r => ThrottleReason.IsSlowdown(r.Key)).Sum(r => r.Value)) });
        if (limits.CpuThrottled) lines.Add(new(PlayFinding.ProcessorHeld) { Share = limits.CpuLimitedShare, Value = limits.CpuLowestLimit ?? 0 });

        if (readings.Average(r => r.Processor) is >= SlowNow.BusyProcessor and var busy) lines.Add(new(PlayFinding.ProcessorFull) { Value = busy });
        if (readings.Average(r => r.OtherPrograms) is >= OthersPercent and var others)
        {
            var top = Programs(session, during).Averages(new DeviceKey(DeviceKind.Processor, 0)).FirstOrDefault();
            lines.Add(new(PlayFinding.OtherPrograms) { Value = others, Name = top.Program?.Program.Name, Total = top.Average });
        }
        Often(PlayFinding.MemoryFull, MemoryFull, r => r.Load!.MemoryTotal - r.Load.MemoryAvailable, r => r.Load!.MemoryTotal);
        if (lines.All(l => l.Kind != PlayFinding.MemoryFull)) Often(PlayFinding.CommitFull, CommitFull, r => r.Load!.Commit, r => r.Load!.CommitLimit);
        return lines;
    }

    /// <summary>Everything that can come together with spikes or a drop, as far as it was so at least once.</summary>
    private static List<Condition> Conditions(PlaySession session, List<Span> during)
    {
        Condition When(PlayFinding kind, string? name, Func<PlayReading, bool> holds) => new(kind, name, [.. during.Select(s => holds(s.Reading))]);
        var drives = during.SelectMany(s => s.Reading.Load?.Drives ?? []).DistinctBy(d => d.Disk).ToList();
        return [.. Programs(session, during).BusyReadings().Select(p => new Condition(PlayFinding.BusyProgram, p.Program.Name, p.Busy)),
            .. drives.Select(d => When(PlayFinding.BusyDrive, d.Name.Length > 0 ? d.Name : $"{d.Disk}", r => r.Load?.Drives.Any(x => x.Disk == d.Disk && x.Busy >= SlowNow.BusyDrive) == true)),
            .. new[]
            {
                When(PlayFinding.ProcessorFull, null, r => r.Processor >= SlowNow.BusyProcessor),
                When(PlayFinding.ProcessorHeld, null, r => r.Limits is { CpuUtility: > 50, CpuPerformanceLimit: < 99.5 }),
                When(PlayFinding.GraphicsHeat, null, r => Reason(r, reason => reason == ThrottleReason.Thermal)),
                When(PlayFinding.GraphicsHeld, null, r => Reason(r, ThrottleReason.IsSlowdown)),
                When(PlayFinding.GraphicsMemoryFull, null, GraphicsMemoryFull),
                When(PlayFinding.MemoryFull, null, MemoryFull),
            }.Where(c => c.Holds.Contains(true))];
    }

    // ---------------- Spikes ----------------

    private static List<PlayLine> SpikeLines(List<PlaySpike> spikes, List<PlayStretch> played, List<Span> during, List<Condition> conditions, bool watched, PlayFrames frames)
    {
        if (spikes.Count == 0) return [new(PlayFinding.NoSpikes)];
        var lines = new List<PlayLine> { new(PlayFinding.Spikes) { Count = spikes.Count, Value = spikes.Max(s => s.Ms), Share = spikes.Count / played.Sum(Took) * 600 } };
        // Up to three readings apart it is still the same event: a program that loads something for some seconds.
        var gap = Math.Max(3000, during.Count == 0 ? 0 : 3 * FrameAnalysis.Percentile([.. during.Select(s => s.To - s.From).Order()], 0.5));
        var moments = new List<Moment>();
        foreach (var spike in spikes)
        {
            if (moments.Count > 0 && spike.Middle - moments[^1].To <= gap) moments[^1] = moments[^1] with { To = spike.Middle, Spikes = moments[^1].Spikes + 1 };
            else moments.Add(new Moment(spike.Middle, spike.Middle, 1));
        }

        // Shaders compiled "just-in-time" can cause stuttering, and "once these shaders are compiled, they can be cached":
        // https://devblogs.microsoft.com/directx/introducing-advanced-shader-delivery/. So these spikes fade out.
        var (start, end) = (played[0].Start, played[^1].End);
        int first = moments.Count(m => m.From < start + (end - start) / 3), last = moments.Count(m => m.From >= end - (end - start) / 3);
        if (last * 6 <= moments.Count && AtLeast([.. Enumerable.Repeat(1.0 / 3, moments.Count)], first) <= AcceptedChance)
            lines.Add(new(PlayFinding.MostlyAtStart) { Count = first, Of = moments.Count });

        if (!watched) return lines;
        if (moments.Count < MinMoments)
        {
            lines.Add(new(PlayFinding.TooFewMoments) { Count = moments.Count, Of = MinMoments });
            return lines;
        }
        var (named, open) = Together(moments, during, conditions);
        lines.AddRange(named);
        if (open > 0) lines.Add(new(PlayFinding.Unexplained) { Count = open, Of = moments.Count });
        return lines;
    }

    /// <summary>
    /// What came together with the moments, and at how many of them none of that did. For each moment the chance counts that
    /// a stretch of its length, put anywhere in the recording, meets a reading in which the thing was so; something that is
    /// so half of the time meets half of the moments without having to do with them.
    /// </summary>
    private static (IReadOnlyList<PlayLine> Named, int Open) Together(List<Moment> moments, List<Span> during, List<Condition> conditions)
    {
        var places = new List<(int From, int To)>();
        foreach (var moment in moments)
        {
            int from = during.FindIndex(s => s.From < moment.From && s.To >= moment.From), to = during.FindLastIndex(s => s.From < moment.To && s.To >= moment.To);
            if (from >= 0 && to >= from) places.Add((from, to));
        }
        if (places.Count < MinMoments) return ([], moments.Count);

        var found = new List<(PlayLine Line, HashSet<int> Hits, double Chance)>();
        foreach (var condition in conditions)
        {
            var before = new int[condition.Holds.Count + 1];
            for (var i = 0; i < condition.Holds.Count; i++) before[i + 1] = before[i] + (condition.Holds[i] ? 1 : 0);
            bool Any(int from, int length) => before[from + length] > before[from];
            var chances = new Dictionary<int, double>();
            double ChanceOf(int length) => chances.TryGetValue(length, out var known) ? known
                : chances[length] = (double)Enumerable.Range(0, before.Length - length).Count(from => Any(from, length)) / (before.Length - length);

            var hits = Enumerable.Range(0, places.Count).Where(i => Any(places[i].From, places[i].To - places[i].From + 1)).ToHashSet();
            if (hits.Count < MinMoments || hits.Count * 3 < places.Count) continue;
            var chance = AtLeast([.. places.Select(p => ChanceOf(p.To - p.From + 1))], hits.Count) * conditions.Count;
            if (chance > AcceptedChance) continue;
            var inside = new HashSet<int>(places.SelectMany(p => Enumerable.Range(p.From, p.To - p.From + 1)));
            var outside = Enumerable.Range(0, condition.Holds.Count).Where(i => !inside.Contains(i)).ToList();
            found.Add((new(condition.Kind)
            {
                Name = condition.Name,
                Count = hits.Count,
                Of = moments.Count,
                Share = outside.Count == 0 ? 0 : (double)outside.Count(i => condition.Holds[i]) / outside.Count,
            }, hits, chance));
        }
        var named = found.OrderByDescending(f => f.Line.Count).ThenBy(f => f.Chance).Take(MaxNamed).ToList();
        return ([.. named.Select(f => f.Line)], moments.Count - named.SelectMany(f => f.Hits).Distinct().Count());
    }

    /// <summary>The chance that at least <paramref name="hits"/> of several independent things happen, each with its own chance.</summary>
    internal static double AtLeast(IReadOnlyList<double> chances, int hits)
    {
        // How likely each count is, one thing after the other.
        var counts = new double[chances.Count + 1];
        counts[0] = 1;
        for (var i = 0; i < chances.Count; i++)
            for (var n = i + 1; n >= 0; n--) counts[n] = counts[n] * (1 - chances[i]) + (n == 0 ? 0 : counts[n - 1] * chances[i]);
        return counts.Skip(hits).Sum();
    }

    // ---------------- Drops ----------------

    private static List<PlayLine> DropLines(PlaySession session, List<PlayStretch> played, List<Span> during, List<Condition> conditions)
    {
        var usual = FrameAnalysis.Percentile([.. played.Select(s => s.Fps).Order()], 0.5);
        var drops = new List<List<PlayStretch>>();
        foreach (var stretch in played.Where(s => s.Fps < usual * DropBelow))
        {
            // One better stretch in between does not end it.
            if (drops.Count > 0 && stretch.Start - drops[^1][^1].End <= stretch.End - stretch.Start + 1) drops[^1].Add(stretch);
            else drops.Add([stretch]);
        }
        static double Length(List<PlayStretch> drop) => (drop[^1].End - drop[0].Start) / 1000;
        drops.RemoveAll(d => d.Count < 2 || Length(d) < DropSeconds);
        if (drops.Count == 0 || drops.Sum(Length) > played.Sum(s => s.Seconds) * MaxDropShare) return [];

        bool InDrop(Span s) => drops.Any(d => s.To > d[0].Start && s.From < d[^1].End);
        var outside = Enumerable.Range(0, during.Count).Where(i => !InDrop(during[i])).ToList();
        var lines = drops.OrderByDescending(Length).Take(MaxNamed).OrderBy(d => d[0].Start).Select(drop =>
        {
            var inside = Enumerable.Range(0, during.Count).Where(i => during[i].To > drop[0].Start && during[i].From < drop[^1].End).ToList();
            var with = conditions.Where(c => inside.Count > 0 && inside.Count(i => c.Holds[i]) * 2 >= inside.Count && outside.Count(i => c.Holds[i]) * 10 <= outside.Count)
                .Take(MaxNamed).Select(c => new PlayLine(c.Kind) { Name = c.Name }).ToList();
            var held = drop.Where(s => FrameLimit.IsCap(s.Limit)).ToList();
            if (held.Count * 2 > drop.Count) with.Insert(0, Held(drop, (double)held.Count / drop.Count));
            return new PlayLine(PlayFinding.Drop) { At = session.At(drop[0].Start), Seconds = Length(drop), Value = drop.Sum(s => s.Frames) / drop.Sum(Took), Total = usual, With = with };
        }).ToList();
        if (drops.Count > lines.Count) lines.Add(new(PlayFinding.MoreDrops) { Count = drops.Count - lines.Count });
        return lines;
    }
}

/// <summary>A spike in the graph of a play check.</summary>
/// <param name="Place">0 at the start, 1 at the end of the recording.</param>
public sealed record PlayMark(double Place, double Ms);

/// <summary>The graph of a play check: the time per frame over the recording, and the spikes.</summary>
/// <param name="Values">Milliseconds per frame, evenly over the time; NaN where nothing was recorded.</param>
/// <param name="Top">The value at the upper edge; a spike above it ends there.</param>
public sealed record PlayPlot(IReadOnlyList<double> Values, IReadOnlyList<PlayMark> Marks, double Top, double Seconds)
{
    /// <summary>More points than this no screen shows.</summary>
    public const int MaxPoints = 400;

    /// <summary>Null without two stretches: there is no line then.</summary>
    public static PlayPlot? Of(PlayFrames frames)
    {
        if (frames.Stretches.Count < 2) return null;
        var (start, end) = (frames.Stretches[0].Start, frames.Stretches[^1].End);
        var length = frames.Stretches[0].End - start;
        var points = Math.Min(MaxPoints, (int)Math.Round((end - start) / length));
        double Place(double time) => Math.Clamp((time - start) / (end - start), 0, 1);
        var values = Enumerable.Repeat(double.NaN, points).ToArray();
        foreach (var point in frames.Stretches.GroupBy(s => Math.Min(points - 1, (int)(Place((s.Start + s.End) / 2) * points))))
            values[point.Key] = 1000 * point.Sum(s => s.Frames / s.Fps) / point.Sum(s => s.Frames);
        var highest = values.Where(v => !double.IsNaN(v)).Max();
        // The longest spike sets the scale, up to a tenth of a second: a hitch of a second would press the line flat.
        var top = Math.Max(2 * highest, Math.Min(frames.Spikes.Select(s => s.Ms).DefaultIfEmpty().Max(), 100));
        // Of the spikes that share a place on the screen the longest counts.
        var marks = frames.Spikes.GroupBy(s => (int)(Place(s.Time) * MaxPoints)).Select(g => g.MaxBy(s => s.Ms)!).Select(s => new PlayMark(Place(s.Time), s.Ms)).ToList();
        return new PlayPlot(values, marks, top, (end - start) / 1000);
    }
}
