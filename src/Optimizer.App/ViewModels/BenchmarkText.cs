using System.Text;
using Optimizer.App.Services;
using Optimizer.Core.Measure;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The benchmark's results in words, from the numbers alone: what the card shows, what a screen reader hears and what Copy
/// result puts on the clipboard say the same.
/// </summary>
internal static class BenchmarkText
{
    /// <summary>More names than this in one line are counted instead.</summary>
    private const int MaxNames = 5;

    private static string T(string key) => Loc.Instance[key];
    private static string T(string key, params object?[] args) => Loc.Instance.Format(key, args);
    private static string N(double value) => T("{0:0.0}", value);

    // ---------------- Runs and sets ----------------

    public static RunRow Row(string label, int set, int index, SavedRun run)
    {
        var s = run.Stats;
        string Percent(double share) => T("{0:0}", share * 100);
        var details = new List<string>();
        if (s.PointOnePercentLowFps is { } point) details.Add(T("Bench_PointOne", N(point)));
        details.Add(T("Bench_P99", N(s.P99FrameTimeMs)));
        if (s.LongestFrameMs is { } longest) details.Add(T("Bench_Longest", N(longest)));
        details.Add(T("Bench_Frames", s.Frames));
        if (s.GpuBusyShare is { } gpu) details.Add(T("Bench_GpuBusy", Percent(gpu)));
        if (s.CpuBusyShare is { } cpu) details.Add(T("Bench_GameBusy", Percent(cpu)));
        if (s.DisplayedFps is { } shown) details.Add(T("Bench_Displayed", N(shown)));
        if (s.DroppedShare is >= 0.005 and var dropped) details.Add(T("Bench_Dropped", Percent(dropped)));
        if (s.PresentMode is { Length: > 0 } mode) details.Add(mode);
        var notes = new List<string>();
        if (s.BehindShare is > 0 and var behind) notes.Add(T("Bench_MarkBehind", T("{0:0}", Math.Max(1, behind * 100))));
        if (s.LeftOutShare is >= PlayVerdict.MissingPart and var gone) notes.Add(T("Bench_MarkLeftOut", Percent(gone)));
        if (s.LostEvents) notes.Add(T("Bench_MarkLost"));
        return new RunRow(label, T("Bench_Fps", N(s.AverageFps)), T("Bench_Low", N(s.OnePercentLowFps)),
            s.Spikes is { } spikes ? spikes == 1 ? T("Bench_SpikesOne") : T("Bench_Spikes", spikes) : "",
            s.LatencyMs is { } latency ? T("Bench_Latency", N(latency)) : "", string.Join(", ", details), string.Join(" ", notes)) { Set = set, Index = index };
    }

    /// <summary>The user's name for a set, else what tells it apart: its driver and when it was started.</summary>
    public static string NameOf(RunSet set) => set.Name ?? AutomaticName(set);

    public static string AutomaticName(RunSet set)
    {
        var started = DateText.DateAndClock(set.Runs[0].Captured.ToLocalTime());
        return set.OldSide is { } side ? T("Bench_SetOld", side, started)
            : set.Context?.GraphicsDriver is { } driver ? T("Bench_SetDriver", driver, started) : T("Bench_SetDate", started);
    }

    public static string Conditions(RunSet set)
    {
        var parts = new List<string> { set.Runs.Count == 1 ? T("Bench_RunCountOne") : T("Bench_RunCount", set.Runs.Count) };
        if (set.Context is { } c)
        {
            if (c.GraphicsCard is { } card) parts.Add(card);
            if (c.GraphicsDriver is { } driver) parts.Add(T("Bench_CondDriver", driver));
            if (c.Windows is { } windows) parts.Add($"Windows {windows}");
            if (Mode(c) is { } mode) parts.Add(mode);
            if (c.MemoryMts is { } memory) parts.Add($"{memory} MT/s");
            if (c.PowerPlan is { } plan) parts.Add(plan);
            if (c.Changes.Count > 0) parts.Add(c.Changes.Count == 1 ? T("Bench_CondChangesOne") : T("Bench_CondChanges", c.Changes.Count));
        }
        return string.Join(", ", parts);
    }

    private static string? Mode(MeasureContext c) => c is { Width: { } w, Height: { } h, RefreshHz: { } hz } ? T("Bench_CondDisplay", w, h, hz) : null;

    // ---------------- What differs ----------------

    /// <param name="titleOf">A change's title by its id.</param>
    public static IReadOnlyList<string> Differences(IReadOnlyList<ContextDifference> differences, Func<string, string> titleOf)
    {
        var lines = new List<string>();
        foreach (var d in differences)
        {
            string Pair(Func<MeasureContext, object?> value) => T("Bench_DiffPair", Part(d.Part), value(d.Before), value(d.After));
            switch (d.Part)
            {
                case ContextPart.Changes:
                    if (d.Added.Count > 0) lines.Add(T("Bench_DiffOnlyB", Names(d.Added, titleOf)));
                    if (d.Removed.Count > 0) lines.Add(T("Bench_DiffOnlyA", Names(d.Removed, titleOf)));
                    break;
                case ContextPart.Game: lines.Add(T("Bench_DiffGame")); break;
                case ContextPart.GraphicsCard: lines.Add(Pair(c => c.GraphicsCard)); break;
                case ContextPart.GraphicsDriver: lines.Add(Pair(c => c.GraphicsDriver)); break;
                case ContextPart.Windows: lines.Add(Pair(c => c.Windows)); break;
                case ContextPart.Display: lines.Add(Pair(Mode)); break;
                case ContextPart.Memory: lines.Add(Pair(c => $"{c.MemoryMts} MT/s")); break;
                case ContextPart.PowerPlan: lines.Add(Pair(c => c.PowerPlan)); break;
                case ContextPart.PowerSource: lines.Add(Pair(c => T(c.OnBattery == true ? "Bench_OnBattery" : "Bench_OnMains"))); break;
            }
        }
        return lines;
    }

    public static string Part(ContextPart part) => part == ContextPart.Windows ? "Windows" : T($"Bench_Part{part}");

    private static string Names(IReadOnlyList<string> ids, Func<string, string> titleOf)
    {
        var names = string.Join(", ", ids.Take(MaxNames).Select(titleOf));
        return ids.Count > MaxNames ? T("Bench_AndMore", names, ids.Count - MaxNames) : names;
    }

    // ---------------- The comparison ----------------

    /// <summary>The frame rate the runs of a set were held at, when most of them were; null for none.</summary>
    public static double? HeldAt(IReadOnlyList<FrameStats> runs) =>
        runs.Count(r => FrameLimit.IsCap(r.Limit)) * 2 > runs.Count ? runs.Where(r => FrameLimit.IsCap(r.Limit)).Average(r => r.LimitFps ?? r.AverageFps) : null;

    /// <summary>The average FPS of A and B, the value that decides.</summary>
    public static string Average(IReadOnlyList<FrameStats> before, IReadOnlyList<FrameStats> after)
    {
        var c = RunComparer.Compare(before, after, r => r.AverageFps);
        double? heldBefore = HeldAt(before), heldAfter = HeldAt(after);
        if (c.Result == Comparison.NoMeasurableDifference && (heldBefore ?? heldAfter) is { } held) return T("Bench_Capped", N(held));
        return Verdict(c, "Bench_");
    }

    /// <summary>The measured difference as one number with its sign; empty when it cannot be told from chance.</summary>
    public static string Change(IReadOnlyList<FrameStats> before, IReadOnlyList<FrameStats> after)
    {
        var c = RunComparer.Compare(before, after, r => r.AverageFps);
        return c.Result is Comparison.Better or Comparison.Worse or Comparison.TooSmall ? T("{0:+0.0;-0.0} %", c.ChangePercent) : "";
    }

    /// <summary>What a chart shows, in words.</summary>
    public static string Plot(RunPlot? plot, string titleKey)
    {
        if (plot is null) return "";
        string Runs(IReadOnlyList<double> runs) => runs.Count == 0 ? T("Bench_ChartNoRuns") : string.Join(", ", runs.Select(N)) + " FPS";
        var text = T("Bench_ChartText", T(titleKey), Runs(plot.Before), Runs(plot.After));
        return plot.Difference is { } d ? text + " " + T("Bench_ChartDifference", T("{0:+0.0;-0.0;0} %", d.Change), T("{0:+0.0;-0.0;0} %", d.Low), T("{0:+0.0;-0.0;0} %", d.High)) : text;
    }

    /// <summary>The 1 % low under the same rule: a change can leave the average as it was and still remove stutter, or add it.</summary>
    public static string Low(IReadOnlyList<FrameStats> before, IReadOnlyList<FrameStats> after)
    {
        var c = RunComparer.Compare(before, after, r => r.OnePercentLowFps);
        return c.Result == Comparison.NotEnoughRuns ? "" : Verdict(c, "Bench_Low");
    }

    private static string Verdict(RunComparison c, string key) => c.Result switch
    {
        Comparison.NotEnoughRuns => T(key + "NeedRuns", RunComparer.MinRuns),
        Comparison.NoSpread => T(key + "NoSpread"),
        Comparison.NoMeasurableDifference => c.Detectable == 0 ? T(key + "Same") : T(key + "NoDifference", N(c.DetectablePercent)),
        Comparison.TooSmall => T(key + (c.Difference > 0 ? "BetterSmall" : "WorseSmall"), N(Math.Abs(c.ChangePercent))),
        Comparison.Better => T(key + "Better", N(c.ChangePercent), N(c.LowPercent), N(c.HighPercent)),
        _ => T(key + "Worse", N(-c.ChangePercent), N(-c.HighPercent), N(-c.LowPercent)),
    };

    /// <summary>The means with the slowest and fastest run behind them, and how much the comparison is worth.</summary>
    public static string Ranges(IReadOnlyList<FrameStats> before, IReadOnlyList<FrameStats> after)
    {
        var c = RunComparer.Compare(before, after, r => r.AverageFps);
        if (c.Result == Comparison.NotEnoughRuns) return "";
        var text = T("Bench_Ranges", N(c.BeforeMean), N(c.BeforeRange.Min), N(c.BeforeRange.Max), N(c.AfterMean), N(c.AfterRange.Min), N(c.AfterRange.Max));
        return text + " " + T(c.IsSolid ? "Bench_Solid" : c.Result == Comparison.NoMeasurableDifference && c.DetectablePercent > 3 ? "Bench_MoreRuns" : "Bench_First", RunComparer.SolidRuns);
    }

    /// <summary>The other values, one line each; a value that one side's runs do not have is left out.</summary>
    public static IReadOnlyList<string> Others(IReadOnlyList<FrameStats> before, IReadOnlyList<FrameStats> after)
    {
        var lines = new List<string>();
        void Add(string name, string unit, Func<FrameStats, double?> value, bool higherIsBetter)
        {
            var c = RunComparer.Compare(before, after, value, higherIsBetter);
            if (c.Result == Comparison.NotEnoughRuns) return;
            var key = c.Result switch
            {
                Comparison.Better => "Bench_OtherBetter",
                Comparison.Worse => "Bench_OtherWorse",
                Comparison.TooSmall => "Bench_OtherSmall",
                Comparison.NoSpread => "Bench_OtherOpen",
                _ => "Bench_OtherNone",
            };
            lines.Add(T(key, name, N(c.BeforeMean) + unit, N(c.AfterMean) + unit));
        }
        Add(T("Bench_ValuePointOne"), " FPS", r => r.PointOnePercentLowFps, true);
        Add(T("Bench_ValueSpikes"), "", r => r.SpikesPerMinute, false);
        // Latencies that cover different things do not compare.
        var sources = before.Concat(after).Select(r => r.LatencySource).OfType<string>().Distinct().ToList();
        if (sources is [var source]) Add(LatencyName(source), " ms", r => r.LatencyMs, false);
        return lines;
    }

    private static string LatencyName(string source) => T(source switch
    {
        LatencySource.Game => "Bench_LatencyGame",
        LatencySource.Input => "Bench_LatencyInput",
        _ => "Bench_LatencyFrame",
    });

    /// <summary>What set the pace in most runs of A and of B, as one sentence when it is the same; null when it cannot be told.</summary>
    public static string? Limit(IReadOnlyList<FrameStats> before, IReadOnlyList<FrameStats> after)
    {
        string? a = LimitOf(before), b = LimitOf(after);
        if (a == b || b is null) return a is null ? null : b is null && after.Count > 0 ? $"A: {a}" : a;
        return a is null ? before.Count > 0 ? $"B: {b}" : b : $"A: {a} B: {b}";
    }

    private static string? LimitOf(IReadOnlyList<FrameStats> runs)
    {
        var limit = runs.GroupBy(r => r.Limit).FirstOrDefault(g => g.Count() * 2 > runs.Count)?.Key;
        var fps = T("{0:0}", runs.Where(r => r.Limit == limit).Select(r => r.LimitFps ?? r.AverageFps).DefaultIfEmpty().Average());
        return limit switch
        {
            FrameLimit.GraphicsCard => T("Bench_LimitGpu"),
            FrameLimit.FrameCap => T("Bench_LimitCap", fps),
            FrameLimit.VSync => T("Bench_LimitVSync", fps),
            FrameLimit.Steady => T("Bench_LimitSteady", fps),
            FrameLimit.NotGraphicsCard => T("Bench_LimitNotGpu"),
            _ => null,
        };
    }

    // ---------------- What to watch out for ----------------

    public static IReadOnlyList<string> Hints(RunSet? before, RunSet? after)
    {
        var hints = new List<string>();
        IReadOnlyList<FrameStats> a = [.. before?.Stats ?? []], b = [.. after?.Stats ?? []];
        var old = string.Join(T("Bench_And"), new[] { ("A", before), ("B", after) }.Where(s => s.Item2?.Runs.Any(r => r.IsOld) == true).Select(s => s.Item1));
        if (old.Length > 0) hints.Add(T("Bench_HintOld", old));
        foreach (var (side, set) in new[] { ("A", before), ("B", after) })
        {
            if (set is null) continue;
            if (Runs.Outlier([.. set.Stats.Select(r => r.AverageFps)]) is { } odd) hints.Add(T("Bench_HintOutlier", $"{side}{odd + 1}"));
            if (set.DifferencesWithin() is { Count: > 0 } mixed) hints.Add(T("Bench_HintMixed", side, string.Join(", ", mixed.Select(d => Part(d.Part)))));
        }
        if (before is not null && after is not null)
        {
            if (Runs.FollowOrder([.. before.Runs.Select(r => (r.Captured, r.Stats.AverageFps))], [.. after.Runs.Select(r => (r.Captured, r.Stats.AverageFps))])) hints.Add(T("Bench_HintOrder"));
            var result = RunComparer.Compare(a, b, r => r.AverageFps).Result;
            double? heldA = HeldAt(a), heldB = HeldAt(b);
            // Only the faster side can have been held back by its limit.
            if (result == Comparison.Better && heldB is { } limitB && heldA is null) hints.Add(T("Bench_HintHeld", "B", N(limitB)));
            if (result == Comparison.Worse && heldA is { } limitA && heldB is null) hints.Add(T("Bench_HintHeld", "A", N(limitA)));
        }
        if (a.Concat(b).Any(r => r.GeneratedShare > 0))
        {
            string Shown(IReadOnlyList<FrameStats> runs) => runs.Select(r => r.DisplayedFps).OfType<double>().ToList() is { Count: > 0 } fps ? N(fps.Average()) : "?";
            hints.Add(b.Count == 0 ? T("Bench_HintGeneratedA", Shown(a)) : T("Bench_HintGenerated", Shown(a), Shown(b)));
        }
        if (a.Count >= RunComparer.MinRuns && b.Count < RunComparer.MinRuns && a.Select(r => r.AverageFps).ToList() is var fps && RunComparer.Forecast(fps, RunComparer.MinRuns) is { } three
            && RunComparer.Forecast(fps, RunComparer.SolidRuns) is { } five)
            hints.Add(T("Bench_HintForecast", N(three), N(five)));
        return hints;
    }

    // ---------------- Copy result ----------------

    /// <summary>The comparison as plain text for a forum or a note: conditions, runs and what they say. No user name, no path.</summary>
    public static string Report(SavedBenchmark game, RunSet? before, RunSet? after, Func<string, string> titleOf)
    {
        var text = new StringBuilder();
        text.AppendLine($"{T("Bench_Title")}: {(game.Title is { } title ? $"{title} ({game.Game})" : game.Game)}");
        foreach (var (side, set) in new[] { ("A", before), ("B", after) })
        {
            if (set is null) continue;
            text.AppendLine().AppendLine($"{side}: {NameOf(set)}").AppendLine(Conditions(set));
            for (var i = 0; i < set.Runs.Count; i++)
            {
                var row = Row($"{side}{i + 1}", set.Id, i, set.Runs[i]);
                text.AppendLine($"  {row.Label}: {string.Join(", ", new[] { row.AvgFps, row.Low, row.Spikes, row.Latency, row.Details, row.Note }.Where(p => p.Length > 0))}");
            }
        }
        IReadOnlyList<FrameStats> a = [.. before?.Stats ?? []], b = [.. after?.Stats ?? []];
        text.AppendLine();
        foreach (var line in new[] { Average(a, b), Ranges(a, b), Low(a, b) }.Concat(Others(a, b)).Append(Limit(a, b) ?? "")
            .Concat(Differences(MeasureContext.Differences(before?.Context, after?.Context), titleOf)).Concat(Hints(before, after)))
            if (line.Length > 0) text.AppendLine(line);
        text.Append($"Tunero {Optimizer.Core.Platform.AppInfo.Text}, PresentMon {PresentMon.Version}");
        return text.ToString();
    }
}
