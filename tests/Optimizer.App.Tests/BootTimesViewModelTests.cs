using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Startup;

namespace Optimizer.App.Tests;

/// <summary>The card "How long Windows takes to start": what it says with, without and before a change, and which bar the pointer is on.</summary>
public class BootTimesViewModelTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 7, 0, 0, DateTimeKind.Utc);

    private static BootTimes Starts(params double[] seconds) =>
        new(BootTimesState.Found, seconds.Select((s, i) => new BootTime(Day.AddDays(i), TimeSpan.FromSeconds(s))).ToList());

    private static BootTimesViewModel Show(BootTimes times, params double[] turnedOffOnDay)
    {
        var vm = new BootTimesViewModel();
        vm.Show(times, turnedOffOnDay.Select(d => new DateTimeOffset(Day.AddDays(d))).ToList());
        return vm;
    }

    /// <summary>No number without a recorded start: one line says why.</summary>
    [Fact]
    public void WithoutARecordThereIsALineAndNoCard()
    {
        var vm = Show(BootTimes.NotReadable);
        Assert.Equal((false, Loc.Instance["Boot_NotReadable"]), (vm.HasStarts, vm.MissingText));
        vm = Show(new BootTimes(BootTimesState.NoneRecorded, []));
        Assert.Equal((false, Loc.Instance["Boot_None"]), (vm.HasStarts, vm.MissingText));
        Assert.Empty(vm.Bars);
    }

    [Fact]
    public void WithoutAChangeTheLastStartIsNamedAndNothingIsCompared()
    {
        var vm = Show(Starts(41, 39.6));
        Assert.True(vm.HasStarts);
        Assert.Null(vm.MissingText);
        Assert.Equal(Loc.Instance.Format("Boot_Last", vm.Bars[^1].Text), vm.LastText);
        Assert.Contains("40", vm.LastText, StringComparison.Ordinal);
        Assert.Equal(Loc.Instance["Boot_NoChange"], vm.ComparisonText);
        Assert.False(vm.HasBothSides);
        Assert.Null(vm.PartsText);
        var parts = Show(new BootTimes(BootTimesState.Found, [new BootTime(Day, TimeSpan.FromSeconds(34.857)) { Parts = (TimeSpan.FromSeconds(12.657), TimeSpan.FromSeconds(22.2)) }]));
        Assert.Equal(Loc.Instance.Format("Boot_Parts", "13", "22"), parts.PartsText);
        // The chart in words names every bar.
        Assert.All(vm.Bars, b => Assert.Contains(b.Text, vm.ChartText, StringComparison.Ordinal));
    }

    [Fact]
    public void AChangeSplitsTheBarsAndTheSentenceNamesBothSides()
    {
        var vm = Show(Starts(60, 61, 60, 61, 60, 40, 41, 40, 41, 40), 4.5);
        Assert.Equal([false, false, false, false, false, true, true, true, true, true], vm.Bars.Select(b => b.Since));
        Assert.True(vm.HasBothSides);
        Assert.Contains("60", vm.ComparisonText, StringComparison.Ordinal);
        Assert.Contains("40", vm.ComparisonText, StringComparison.Ordinal);
        // One start since: too few to say anything.
        var few = Show(Starts(60, 61, 60, 61, 60, 40), 4.5);
        Assert.StartsWith(Loc.Instance["Boot_TooFew"].Split('{')[0], few.ComparisonText, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheLastStartsAreDrawn()
    {
        var vm = Show(Starts([.. Enumerable.Range(1, 30).Select(i => (double)i)]));
        Assert.Equal(BootTimesViewModel.Shown, vm.Bars.Count);
        Assert.Equal(30, vm.Bars[^1].Seconds);
        Assert.Equal(vm.Bars.Count - 1, BootChart.Longest(vm.Bars));
    }

    [Fact]
    public void ThePointerFindsTheBarOfItsColumn()
    {
        Assert.Equal(-1, BootChart.BarAt(0, 3));
        Assert.Equal(0, BootChart.BarAt(12, 3));
        Assert.Equal(0, BootChart.BarAt(37, 3));
        Assert.Equal(1, BootChart.BarAt(39, 3));
        Assert.Equal(2, BootChart.BarAt(100, 3));
        Assert.Equal(-1, BootChart.BarAt(103, 3));
        Assert.Equal(-1, BootChart.BarAt(20, 0));
    }
}
