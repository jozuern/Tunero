namespace Optimizer.Core.Measure;

public enum Comparison
{
    /// <summary>Fewer than <see cref="RunComparer.MinRuns"/> runs on a side.</summary>
    NotEnoughRuns,

    /// <summary>All runs of a side are the same to the last digit (a frame limit, rounded values) and the sides differ: nothing to judge the difference by.</summary>
    NoSpread,

    /// <summary>The interval holds 0. Not proof of "no effect": <see cref="RunComparison.Detectable"/> says what would have shown.</summary>
    NoMeasurableDifference,

    /// <summary>A difference that shows, below <see cref="RunComparer.TooSmallPercent"/>.</summary>
    TooSmall,

    Better,
    Worse,
}

/// <summary>
/// Two sets of runs compared by one value. The interval (<see cref="Low"/> to <see cref="High"/>) is where the real
/// difference lies in 95 of 100 comparisons of this kind.
/// </summary>
public sealed record RunComparison(Comparison Result, double BeforeMean, double AfterMean, double Low, double High,
    (double Min, double Max) BeforeRange, (double Min, double Max) AfterRange, int BeforeRuns, int AfterRuns)
{
    public double Difference => AfterMean - BeforeMean;

    /// <summary>The smallest difference these runs could have shown: half the width of the interval.</summary>
    public double Detectable => (High - Low) / 2;

    public double ChangePercent => Percent(Difference);
    public double LowPercent => Percent(Low);
    public double HighPercent => Percent(High);
    public double DetectablePercent => Percent(Detectable);

    /// <summary>Five runs on each side: chance and one odd run weigh much less than with three.</summary>
    public bool IsSolid => BeforeRuns >= RunComparer.SolidRuns && AfterRuns >= RunComparer.SolidRuns;

    /// <summary>In percent of the first set's mean, taken as exact: its own uncertainty changes the interval by a fraction of itself.</summary>
    private double Percent(double value) => BeforeMean == 0 ? 0 : value / BeforeMean * 100;
}

/// <summary>
/// Welch's t interval for the difference of two means (NIST/SEMATECH e-Handbook, 1.3.5.3), for sides that scatter
/// differently. Each value is one run, never a single frame: the frames of a run depend on each other.
/// </summary>
public sealed record WelchInterval(double Difference, double StandardError, double DegreesOfFreedom, double T)
{
    public double Low => Difference - T * StandardError;
    public double High => Difference + T * StandardError;

    /// <summary>Null when a side has fewer than three values, or no value differs from another of its side.</summary>
    public static WelchInterval? Of(IReadOnlyList<double> before, IReadOnlyList<double> after)
    {
        if (before.Count < 3 || after.Count < 3) return null;
        double a = Runs.Variance(before) / before.Count, b = Runs.Variance(after) / after.Count;
        var error = Math.Sqrt(a + b);
        // Equal values can leave a rest of the last binary digit, which would make any difference look certain.
        if (error <= 1e-9 * (Math.Abs(before.Average()) + Math.Abs(after.Average()))) return null;
        var df = (a + b) * (a + b) / (a * a / (before.Count - 1) + b * b / (after.Count - 1));
        return new WelchInterval(after.Average() - before.Average(), error, df, T975(df));
    }

    /// <summary>Student's t for a two-sided 95 % interval, from 2 degrees of freedom on (NIST, 1.3.6.7.2).</summary>
    private static readonly double[] Table =
    [
        4.30265, 3.18245, 2.77645, 2.57058, 2.44691, 2.36462, 2.30600, 2.26216, 2.22814, 2.20099,
        2.17881, 2.16037, 2.14479, 2.13145, 2.11991, 2.10982, 2.10092, 2.09302, 2.08596, 2.07961,
        2.07387, 2.06866, 2.06390, 2.05954, 2.05553, 2.05183, 2.04841, 2.04523, 2.04227,
    ];

    /// <summary>
    /// Between two whole numbers the value is interpolated: the curve bends upward, so it is never below the exact one.
    /// Rounding down would find far fewer real effects with three runs, where the degrees of freedom are just below 4.
    /// </summary>
    internal static double T975(double df)
    {
        var place = Math.Clamp(df - 2, 0, Table.Length - 1);
        var whole = (int)place;
        return whole == Table.Length - 1 ? Table[whole] : Table[whole] + (Table[whole + 1] - Table[whole]) * (place - whole);
    }
}

/// <summary>Compares sets of runs, and says what a comparison can show before it is made.</summary>
public static class RunComparer
{
    /// <summary>A first result.</summary>
    public const int MinRuns = 3;

    /// <summary>A result to rely on.</summary>
    public const int SolidRuns = 5;

    /// <summary>Tunero's own line: a real difference below it is nothing anybody notices.</summary>
    public const double TooSmallPercent = 1;

    /// <summary>
    /// The two sets compared by <paramref name="value"/>; runs without it (saved by an older version) are left out.
    /// </summary>
    /// <param name="higherIsBetter">False for latency and spikes.</param>
    public static RunComparison Compare(IEnumerable<FrameStats> before, IEnumerable<FrameStats> after, Func<FrameStats, double?> value, bool higherIsBetter = true) =>
        Compare(before.Select(value).OfType<double>().ToList(), after.Select(value).OfType<double>().ToList(), higherIsBetter);

    public static RunComparison Compare(IReadOnlyList<double> before, IReadOnlyList<double> after, bool higherIsBetter = true)
    {
        double beforeMean = before.Count == 0 ? 0 : before.Average(), afterMean = after.Count == 0 ? 0 : after.Average();
        RunComparison Result(Comparison result, double low, double high) =>
            new(result, beforeMean, afterMean, low, high, Range(before), Range(after), before.Count, after.Count);

        if (before.Count < MinRuns || after.Count < MinRuns) return Result(Comparison.NotEnoughRuns, 0, 0);
        if (WelchInterval.Of(before, after) is not { } interval)
        {
            var same = Math.Abs(afterMean - beforeMean) <= 1e-9 * Math.Abs(beforeMean);
            return Result(same ? Comparison.NoMeasurableDifference : Comparison.NoSpread, 0, 0);
        }
        var result = interval.Low <= 0 && interval.High >= 0 ? Comparison.NoMeasurableDifference
            : beforeMean != 0 && Math.Abs(interval.Difference / beforeMean * 100) < TooSmallPercent ? Comparison.TooSmall
            : interval.Difference > 0 == higherIsBetter ? Comparison.Better : Comparison.Worse;
        return Result(result, interval.Low, interval.High);
    }

    /// <summary>
    /// Student's t for 80 % of the cases, for 2n - 2 degrees of freedom, n = 3 to 10. Together with the 95 % value it gives
    /// the real difference that so many runs find four times out of five (after NIST, 7.2.2.2).
    /// </summary>
    private static readonly double[] T80 = [0.94096, 0.90570, 0.88889, 0.87906, 0.87261, 0.86805, 0.86467, 0.86205];

    /// <summary>
    /// Before the second set exists: the difference in percent that <paramref name="perSide"/> runs on each side find four
    /// times out of five, when they scatter like <paramref name="runs"/>. Null with fewer than three runs or without any spread.
    /// </summary>
    public static double? Forecast(IReadOnlyList<double> runs, int perSide)
    {
        if (runs.Count < MinRuns || perSide < 3 || perSide - 3 >= T80.Length || runs.Average() <= 0) return null;
        var spread = Math.Sqrt(Runs.Variance(runs)) / runs.Average() * 100;
        return spread < 1e-6 ? null : (WelchInterval.T975(2 * perSide - 2) + T80[perSide - 3]) * spread * Math.Sqrt(2.0 / perSide);
    }

    private static (double Min, double Max) Range(IReadOnlyList<double> runs) => runs.Count == 0 ? (0, 0) : (runs.Min(), runs.Max());
}

/// <summary>What the runs of a set say about themselves: hints for the user, never a reason to leave a run out unasked.</summary>
public static class Runs
{
    internal static double Variance(IReadOnlyList<double> values)
    {
        var mean = values.Average();
        return values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1);
    }

    /// <summary>
    /// The gap to the next run in relation to the whole range that evenly scattered runs exceed in 1 of 10 sets (Dixon's Q),
    /// for 3 to 10 runs.
    /// </summary>
    private static readonly double[] DixonQ = [0.941, 0.765, 0.642, 0.560, 0.507, 0.468, 0.437, 0.412];

    /// <summary>A run this close to its neighbor changes nothing anybody would look at, however close the others are.</summary>
    private const double SmallGapPercent = 3;

    /// <summary>
    /// The one run that lies far from all others, or null: something may have disturbed it (a download, a loading scene).
    /// </summary>
    public static int? Outlier(IReadOnlyList<double> values)
    {
        if (values.Count < 3) return null;
        var order = Enumerable.Range(0, values.Count).OrderBy(i => values[i]).ToList();
        double min = values[order[0]], max = values[order[^1]];
        double below = values[order[1]] - min, above = max - values[order[^2]];
        var gap = Math.Max(below, above);
        if (gap <= 0 || gap < values.Average() * SmallGapPercent / 100) return null;
        return gap / (max - min) >= DixonQ[Math.Min(values.Count, 10) - 3] ? below > above ? order[0] : order[^1] : null;
    }

    /// <summary>
    /// Every run of A came before every run of B, and within both the values went the same way as from A to B: a card or a
    /// scene that warms up looks exactly like that, whatever was changed in between.
    /// </summary>
    public static bool FollowOrder(IReadOnlyList<(DateTime Captured, double Value)> before, IReadOnlyList<(DateTime Captured, double Value)> after)
    {
        if (before.Count < 3 || after.Count < 3) return false;
        var a = before.OrderBy(r => r.Captured).ToList();
        var b = after.OrderBy(r => r.Captured).ToList();
        if (a[^1].Captured >= b[0].Captured) return false;
        var direction = Math.Sign(b.Average(r => r.Value) - a.Average(r => r.Value));
        bool Steady(List<(DateTime Captured, double Value)> runs) => runs.Zip(runs.Skip(1), (x, y) => Math.Sign(y.Value - x.Value)).All(s => s == direction);
        return direction != 0 && Steady(a) && Steady(b);
    }
}
