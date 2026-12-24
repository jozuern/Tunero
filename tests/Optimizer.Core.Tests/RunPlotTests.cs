using Optimizer.Core.Measure;

namespace Optimizer.Core.Tests;

/// <summary>What the benchmark's chart draws.</summary>
public sealed class RunPlotTests
{
    private static List<FrameStats> Runs(params double[] fps) => [.. fps.Select(f => new FrameStats(1000, 60, f, f * 0.7, 10, ""))];

    private static RunPlot? Plot(double[] before, double[] after) => RunPlot.Of(Runs(before), Runs(after), r => r.AverageFps);

    [Fact]
    public void TheScalesAreRoundAndHoldEveryRunAndTheInterval()
    {
        var plot = Plot([141.2, 142.6, 140.9], [147.8, 146.5, 148.3])!;
        Assert.Equal((140, 150), (plot.Min, plot.Max));
        Assert.Equal([141.2, 142.6, 140.9], plot.Before);
        var (low, change, high) = plot.Difference!.Value;
        Assert.True(0 < low && low < change && change < high && high <= plot.PercentEnd);
        Assert.Equal(10, plot.PercentEnd);
        var c = RunComparer.Compare(plot.Before, plot.After);
        Assert.Equal((c.LowPercent, c.HighPercent), (low, high));
    }

    [Fact]
    public void AnIntervalOverZeroStaysOnTheScale()
    {
        var (low, _, high) = Plot([100, 110, 105], [104, 108, 102])!.Difference!.Value;
        Assert.True(low < 0 && high > 0);
    }

    [Fact]
    public void WithoutAnIntervalOnlyTheRunsShow()
    {
        Assert.Null(Plot([], []));
        Assert.Null(Plot([100, 101], [])!.Difference);
        var held = Plot([60, 60, 60], [60, 60, 60])!;
        Assert.Null(held.Difference);
        Assert.True(held.Min < held.Max && held.Min <= 60 && held.Max >= 60);
        Assert.True(Plot([0.4], [])!.Min >= 0);
    }
}
