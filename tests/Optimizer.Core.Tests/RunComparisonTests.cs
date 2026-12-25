using Optimizer.Core.Measure;

namespace Optimizer.Core.Tests;

/// <summary>
/// The comparison of two sets of runs, against worked examples (Welch's interval after NIST/SEMATECH 1.3.5.3, t values of
/// table 1.3.6.7.2), and the hints about single runs.
/// </summary>
public class RunComparisonTests
{
    public static TheoryData<double[], double[], double, double, double, double, double, Comparison> Examples => new()
    {
        // before, after, difference, standard error, degrees of freedom, percent (low, high), result
        { [100.0, 101.0, 99.5], [108.2, 107.5, 109.0], 8.06667, 0.618241, 3.99878, 6.339, 9.767, Comparison.Better },
        { [142.1, 139.8, 141.0], [141.5, 143.2, 140.6], 0.80000, 1.011050, 3.92635, -1.445, 2.580, Comparison.NoMeasurableDifference },
        // Tunero 1.x called this one better: the ranges do not overlap, which three runs a side do by chance in 1 of 10 cases.
        { [60.0, 61.5, 62.9], [63.0, 64.1, 66.8], 3.16667, 1.405545, 3.68927, -1.485, 11.789, Comparison.NoMeasurableDifference },
        // And this one no difference, because two of ten runs touch.
        { [120.4, 121.0, 119.8, 120.9, 122.0], [122.0, 123.1, 121.8, 123.4, 122.9], 1.82000, 0.480625, 7.83231, 0.585, 2.428, Comparison.Better },
        { [88.0, 88.4, 87.9], [90.1, 96.3, 84.2], 2.10000, 3.496665, 2.00765, -14.659, 19.427, Comparison.NoMeasurableDifference },
        { [200.5, 201.2, 199.9, 200.8], [195.1, 196.0, 194.7, 195.5], -5.27500, 0.390246, 5.99864, -3.106, -2.154, Comparison.Worse },
        { [240.10, 240.15, 240.05, 240.12], [240.60, 240.66, 240.55, 240.61], 0.50000, 0.030822, 5.97060, 0.177, 0.240, Comparison.TooSmall },
        { [1, 2, 3], [4, 5, 6], 3, 0.816497, 4, 36.652, 263.348, Comparison.Better },
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public void TheWorkedExamplesComeOut(double[] before, double[] after, double difference, double error, double freedom, double low, double high, Comparison result)
    {
        var interval = WelchInterval.Of(before, after)!;
        Assert.Equal(difference, interval.Difference, 0.0005);
        Assert.Equal(error, interval.StandardError, 0.0005);
        Assert.Equal(freedom, interval.DegreesOfFreedom, 0.0005);
        var c = RunComparer.Compare(before, after);
        Assert.Equal(low, c.LowPercent, 0.005);
        Assert.Equal(high, c.HighPercent, 0.005);
        Assert.Equal((high - low) / 2, c.DetectablePercent, 0.005);
        Assert.Equal(result, c.Result);
        Assert.Equal((before.Min(), before.Max()), c.BeforeRange);
        // The same numbers as a latency: less is better.
        var inverse = result switch { Comparison.Better => Comparison.Worse, Comparison.Worse => Comparison.Better, _ => result };
        Assert.Equal(inverse, RunComparer.Compare(before, after, higherIsBetter: false).Result);
    }

    /// <summary>Degrees of freedom of exactly 4 can come out as 3.9999999999: the value next to it must not jump to that of 3.</summary>
    [Theory]
    [InlineData(2, 4.30265)]
    [InlineData(1.9999999, 4.30265)]
    [InlineData(3.9999999999, 2.77645)]
    [InlineData(3.68927, 2.90260)]
    [InlineData(30, 2.04227)]
    [InlineData(200, 2.04227)]
    public void StudentsTIsInterpolated(double freedom, double t) => Assert.Equal(t, WelchInterval.T975(freedom), 0.00001);

    /// <summary>Runs that are all the same have nothing to judge a difference by, also when their mean is off in the last digit.</summary>
    [Fact]
    public void RunsWithoutAnySpreadProveNothing()
    {
        Assert.Equal((Comparison.NoMeasurableDifference, 0.0), RunComparer.Compare([60, 60, 60], [60, 60, 60]) is var same ? (same.Result, same.DetectablePercent) : default);
        Assert.Equal(Comparison.NoSpread, RunComparer.Compare([60, 60, 60], [72, 72, 72]).Result);
        Assert.Equal(Comparison.NoSpread, RunComparer.Compare([100.1, 100.1, 100.1], [100.3, 100.3, 100.3]).Result);
        Assert.Equal(Comparison.NotEnoughRuns, RunComparer.Compare([60, 61], [60, 61, 62]).Result);
        Assert.Equal(Comparison.NotEnoughRuns, RunComparer.Compare([], []).Result);
        // No spikes at all in one set: no percentage, but still a comparison.
        var spikes = RunComparer.Compare([0, 0, 0], [4, 5, 6], higherIsBetter: false);
        Assert.Equal((Comparison.Worse, 0.0), (spikes.Result, spikes.ChangePercent));
    }

    [Fact]
    public void ThreeRunsAreAFirstResultAndFiveASolidOne()
    {
        Assert.False(RunComparer.Compare([1, 2, 3], [4, 5, 6]).IsSolid);
        Assert.False(RunComparer.Compare([1, 2, 3, 4, 5], [4, 5, 6]).IsSolid);
        Assert.True(RunComparer.Compare([1, 2, 3, 4, 5], [4, 5, 6, 7, 8]).IsSolid);
    }

    /// <summary>
    /// "Even without a real difference, one of them looks better or worse in about 10 to 20 % of the comparisons": the
    /// benchmark judges five values one by one. Both sides come from the same runs here, with values that have nothing to do
    /// with each other and with values that follow each other closely.
    /// </summary>
    [Theory]
    [InlineData(3, 0)]
    [InlineData(5, 0)]
    [InlineData(3, 0.95)]
    [InlineData(5, 0.95)]
    public void OneOfFiveValuesOftenLooksDifferentByChance(int runs, double tie)
    {
        var random = new Random(20261225);
        double Normal() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        double[] Run()
        {
            var values = new double[5];
            var last = 0.0;
            for (var i = 0; i < values.Length; i++) values[i] = 100 + 2 * (last = i == 0 ? Normal() : tie * last + Math.Sqrt(1 - tie * tie) * Normal());
            return values;
        }
        const int comparisons = 5_000;
        var wrong = 0;
        for (var n = 0; n < comparisons; n++)
        {
            double[][] before = [.. Enumerable.Range(0, runs).Select(_ => Run())], after = [.. Enumerable.Range(0, runs).Select(_ => Run())];
            if (Enumerable.Range(0, 5).Any(i => RunComparer.Compare([.. before.Select(r => r[i])], [.. after.Select(r => r[i])]).Result is Comparison.Better or Comparison.Worse or Comparison.TooSmall)) wrong++;
        }
        Assert.InRange(wrong / (double)comparisons, 0.07, 0.22);
    }

    /// <summary>With a spread of 1 % three runs a side find about 3 %, five about 2 %, ten about 1.3 %.</summary>
    [Theory]
    [InlineData(3, 3.035)]
    [InlineData(5, 2.021)]
    [InlineData(10, 1.325)]
    public void TheForecastFollowsTheSpread(int perSide, double percent)
    {
        Assert.Equal(percent, RunComparer.Forecast([99, 100, 101], perSide)!.Value, 0.001);
        Assert.Null(RunComparer.Forecast([99, 100], perSide));
        Assert.Null(RunComparer.Forecast([100, 100, 100], perSide));
        Assert.Null(RunComparer.Forecast([99, 100, 101], 11));
    }

    [Theory]
    [InlineData(new[] { 100.0, 100.4, 90.0 }, 2)]
    [InlineData(new[] { 100.0, 118.0, 100.5, 101.0, 99.8 }, 1)]
    [InlineData(new[] { 90.1, 96.3, 84.2 }, null)]
    [InlineData(new[] { 100.0, 100.01, 101.0 }, null)] // far from the others in their terms, but only 1 %
    [InlineData(new[] { 100.0, 90.0 }, null)]
    [InlineData(new[] { 100.0, 100.0, 100.0 }, null)]
    public void OneRunFarFromTheOthersIsNamed(double[] runs, int? outlier) => Assert.Equal(outlier, Runs.Outlier(runs));

    /// <summary>A steady climb through all runs is a hint at warming up; alternating sides or runs that go up and down are not.</summary>
    [Fact]
    public void AClimbThroughAllRunsIsNoticed()
    {
        static List<(DateTime, double)> At(int start, int step, params double[] values) => [.. values.Select((v, i) => (new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc).AddMinutes(start + i * step), v))];
        Assert.True(Runs.FollowOrder(At(0, 1, 100, 101, 102), At(10, 1, 103, 104, 105)));
        Assert.True(Runs.FollowOrder(At(0, 1, 105, 104, 103), At(10, 1, 102, 101, 100)));
        Assert.False(Runs.FollowOrder(At(0, 1, 100, 102, 101), At(10, 1, 103, 104, 105)));
        Assert.False(Runs.FollowOrder(At(0, 2, 100, 101, 102), At(1, 2, 103, 104, 105)));
        Assert.False(Runs.FollowOrder(At(0, 1, 105, 104, 103), At(10, 1, 106, 107, 108)));
        Assert.False(Runs.FollowOrder(At(0, 1, 100, 101), At(10, 1, 103, 104, 105)));
    }
}
