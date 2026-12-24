namespace Optimizer.Core.Measure;

/// <summary>
/// What the chart of a comparison shows: the runs of A and B on one scale of round numbers, which does not start at 0, and
/// below it the difference in percent on a scale with 0 in its middle, where a bar over the 0 means "not measurable".
/// </summary>
/// <param name="Difference">Low, change and high of the interval in percent; null without an interval (too few runs, no spread).</param>
/// <param name="PercentEnd">The difference's scale runs from minus this to this.</param>
public sealed record RunPlot(double Min, double Max, IReadOnlyList<double> Before, IReadOnlyList<double> After,
    (double Low, double Change, double High)? Difference, double PercentEnd)
{
    /// <summary>Null when neither side has a run with this value.</summary>
    public static RunPlot? Of(IEnumerable<FrameStats> before, IEnumerable<FrameStats> after, Func<FrameStats, double?> value)
    {
        List<double> a = [.. before.Select(value).OfType<double>()], b = [.. after.Select(value).OfType<double>()];
        if (a.Count + b.Count == 0) return null;
        double least = a.Concat(b).Min(), most = a.Concat(b).Max();
        // Equal runs still need a scale around them.
        var step = Step(Math.Max(most - least, Math.Max(1, most * 0.01)) / 2);
        double min = Math.Max(0, Math.Floor(least / step) * step), max = Math.Ceiling(most / step) * step;
        if (max <= min) max = min + step;
        var c = RunComparer.Compare(a, b);
        if (c.Result is Comparison.NotEnoughRuns or Comparison.NoSpread || c.Detectable == 0) return new RunPlot(min, max, a, b, null, 0);
        var widest = Math.Max(1, Math.Max(Math.Abs(c.LowPercent), Math.Abs(c.HighPercent)));
        var percentStep = Step(widest / 2);
        return new RunPlot(min, max, a, b, (c.LowPercent, c.ChangePercent, c.HighPercent), Math.Ceiling(widest / percentStep) * percentStep);
    }

    /// <summary>The next step of 1, 2 or 5 times a power of ten.</summary>
    private static double Step(double wanted)
    {
        var power = Math.Pow(10, Math.Floor(Math.Log10(wanted)));
        return (wanted / power) switch { <= 1 => 1, <= 2 => 2, <= 5 => 5, _ => 10 } * power;
    }
}
