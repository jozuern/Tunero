using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Activity;
using Optimizer.Core.Measure;
using Optimizer.Core.Tests;
using static Optimizer.App.Tests.RealWindow;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App.Tests;

/// <summary>Measure, Driver delays, on made-up measurements: what each end of one says, and that a second start is a stop.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class DriverDelaysViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Day = new(2026, 12, 27, 18, 0, 0, TimeSpan.Zero);
    private readonly AppFixture _fx = new();
    private readonly string _folder = TestFolders.Create("delays-page");
    private readonly List<(TimeSpan Duration, IProgress<TimeSpan>? Progress, CancellationToken Stop)> _started = [];
    private readonly List<string> _said = [], _copied = [];
    private TaskCompletionSource<DriverDelayResult> _end = new();

    public void Dispose()
    {
        _fx.Dispose();
        TestFolders.Delete(_folder);
    }

    private DriverDelaysViewModel Page(AppFixture? fixture = null)
    {
        var fx = fixture ?? _fx;
        fx.Host.CurrentPage = ViewModels.Page.DriverDelays;
        return new DriverDelaysViewModel(fx.Host)
        {
            Folder = _folder, Now = () => Day, Say = _said.Add,
            CopyText = text =>
            {
                _copied.Add(text);
                return true;
            },
            Measure = (duration, progress, stop) =>
            {
                _started.Add((duration, progress, stop));
                stop.Register(() => _end.TrySetCanceled(stop));
                return _end.Task;
            },
        };
    }

    private static DriverDelay Driver(string name, double longestDpc, int over, double total, double longestIsr = 0) =>
        new(new DriverFile(name, $@"\SystemRoot\System32\drivers\{name}", $"{name} description", "Maker of " + name), new CallStats(100, total, longestDpc, over),
            longestIsr > 0 ? new CallStats(5, longestIsr, longestIsr, 0) : default, total / 40e6);

    private static DriverDelayResult Result(DriverDelayVerdict verdict, params DriverDelay[] drivers) =>
        new(new DriverDelayRun(TimeSpan.FromSeconds(10), 4, verdict == DriverDelayVerdict.EventsLost ? new TraceLoss(3, 1) : default, false, TimeSpan.FromMilliseconds(40)), verdict, drivers, null,
            drivers.Length > 0 ? (drivers[0], DriverCallKind.Dpc) : null, 105 * drivers.Length, drivers.Sum(d => d.Dpc.Over + d.Isr.Over));

    private static DriverDelayResult Longer => Result(DriverDelayVerdict.SomeLonger, Driver("nvlddmkm.sys", 412, 3, 9000), Driver("ndis.sys", 40, 0, 20_000, longestIsr: 60));

    /// <summary>One measurement from start to end.</summary>
    private async Task Run(DriverDelaysViewModel page, DriverDelayResult? result = null, Exception? error = null)
    {
        _end = new();
        var run = page.ToggleCommand.ExecuteAsync(null);
        Assert.True(page.IsRunning);
        if (error is not null) _end.SetException(error);
        else _end.SetResult(result!);
        await run;
        Assert.False(page.IsRunning);
    }

    [Fact]
    public void LongCallsAreNamedWithoutBlame() => SingleThread.Run(async () =>
    {
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.Equal((false, false, Loc.Instance["Delays_Ready"]), (page.HasResult, page.HasRows, page.HeroTitle));
        await Run(page, Longer);
        // No caution: a long call alone is no fault of this PC.
        Assert.Equal((Tone.Neutral, Loc.Instance["Delays_SomeLong"]), (page.HeroTone, page.HeroTitle));
        Assert.Equal(DriverDelayText.Verdict(Longer, Loc.Instance.Language), page.HeroText);
        Assert.Contains(page.HeroText, _said[^1], StringComparison.Ordinal);
        Assert.Equal(Loc.Instance["Delays_NextLong"], page.NextText);
        Assert.Equal(["nvlddmkm.sys", "ndis.sys"], page.Rows.Select(r => r.RowName));
        var row = page.Rows[0];
        Assert.Equal(("Maker of nvlddmkm.sys", "412 µs", "3"), (row.Vendor, row.LongestText, row.OverText));
        // The longest of both kinds of calls.
        Assert.Equal("60 µs", page.Rows[1].LongestText);
    });

    [Fact]
    public void ShortCallsAreGoodNews() => SingleThread.Run(async () =>
    {
        var page = Page();
        await Run(page, Result(DriverDelayVerdict.WithinGuidance, Driver("ndis.sys", 40, 0, 200)));
        Assert.Equal((Tone.Success, Loc.Instance["Delays_AllShort"], Loc.Instance["Delays_NextShort"]), (page.HeroTone, page.HeroTitle, page.NextText));
    });

    /// <summary>Without a whole recording there is no number, no table and nothing to copy.</summary>
    [Theory]
    [InlineData(DriverDelayVerdict.EventsLost)]
    [InlineData(DriverDelayVerdict.Interrupted)]
    [InlineData(DriverDelayVerdict.Unreadable)]
    [InlineData(DriverDelayVerdict.NothingRecorded)]
    public void AResultWithoutNumbersSaysWhy(DriverDelayVerdict verdict) => SingleThread.Run(async () =>
    {
        var page = Page();
        await Run(page, Result(verdict));
        Assert.Equal((Loc.Instance["Delays_NoResult"], DriverDelayText.Verdict(Result(verdict), Loc.Instance.Language)), (page.HeroTitle, page.HeroText));
        Assert.Equal((false, false, "", ""), (page.HasResult, page.HasRows, page.NextText, page.MeasuredText));
        Assert.False(page.CopyCommand.CanExecute(null));
        Assert.Empty(DriverDelayHistory.Load(_folder));
    });

    [Theory]
    [InlineData(DriverDelayFailure.Denied)]
    [InlineData(DriverDelayFailure.Busy)]
    [InlineData(DriverDelayFailure.Failed)]
    public void AFailureIsASentence(DriverDelayFailure failure) => SingleThread.Run(async () =>
    {
        var page = Page();
        await Run(page, error: new DriverDelayException(failure));
        Assert.Equal((Loc.Instance["Delays_Failed"], DriverDelayText.Failure(failure, Loc.Instance.Language)), (page.HeroTitle, page.HeroText));
        await Run(page, error: new InvalidOperationException("runs"));
        Assert.Equal(Loc.Instance["Delays_RunsAlready"], page.HeroText);
    });

    /// <summary>Without administrator rights the button is off and starts nothing, whatever calls it.</summary>
    [Fact]
    public void WithoutRightsNothingStarts() => SingleThread.Run(async () =>
    {
        using var fx = new AppFixture(elevated: false);
        var page = Page(fx);
        Assert.False(page.CanMeasure);
        await page.ToggleCommand.ExecuteAsync(null);
        Assert.False(page.IsRunning);
        Assert.Empty(_started);
    });

    /// <summary>The same button starts and stops: a second press never starts a second recording.</summary>
    [Fact]
    public void ASecondStartStops() => SingleThread.Run(async () =>
    {
        var page = Page();
        Assert.Equal(Loc.Instance["Delays_Start"], page.ButtonText);
        var run = page.ToggleCommand.ExecuteAsync(null);
        Assert.Equal((true, Loc.Instance["Common_Stop"]), (page.IsRunning, page.ButtonText));
        await page.ToggleCommand.ExecuteAsync(null);
        await run;
        Assert.True(Assert.Single(_started).Stop.IsCancellationRequested);
        Assert.Equal((false, Loc.Instance["Delays_StoppedTitle"], Loc.Instance["Delays_Stopped"]), (page.IsRunning, page.HeroTitle, page.HeroText));
        Assert.Equal(Loc.Instance["Delays_Start"], page.ButtonText);
    });

    /// <summary>The result before it is still true, so it stays, with a line about the stop.</summary>
    [Fact]
    public void AStopKeepsTheResultBefore() => SingleThread.Run(async () =>
    {
        var page = Page();
        await Run(page, Longer);
        page.OpenCommand.Execute(page.Rows[0]);
        _end = new();
        var run = page.ToggleCommand.ExecuteAsync(null);
        Assert.False(page.HasRows);
        Assert.Null(_fx.Host.SelectedItem);
        page.Stop();
        await run;
        Assert.Equal((true, Loc.Instance["Delays_SomeLong"], Loc.Instance["Delays_Stopped"]), (page.HasRows, page.HeroTitle, page.Note));
        Assert.Equal(Loc.Instance["Delays_Stopped"], _said[^1]);
        await Run(page, Longer);
        Assert.Equal("", page.Note);
    });

    /// <summary>The chosen length is measured, the progress follows it, and another open page changes nothing.</summary>
    [Fact]
    public void TheRunGoesOnWhileAnotherPageIsOpen() => SingleThread.Run(async () =>
    {
        var page = Page();
        Assert.Equal([10, 30, 60], page.Durations.Select(d => d.Seconds));
        page.Durations.Single(d => d.IsChosen).IsChosen = false;
        page.Durations[2].IsChosen = true;
        var run = page.ToggleCommand.ExecuteAsync(null);
        var start = Assert.Single(_started);
        Assert.Equal(TimeSpan.FromSeconds(60), start.Duration);
        _fx.Host.CurrentPage = ViewModels.Page.Tweaks;
        start.Progress!.Report(TimeSpan.FromSeconds(15.4));
        await SingleThread.Until(() => page.Progress > 0, "the progress");
        Assert.Equal((0.25, Loc.Instance.Format("Delays_Running", 15, 60)), (page.Progress, page.HeroTitle));
        start.Progress.Report(TimeSpan.FromSeconds(60));
        await SingleThread.Until(() => page.Progress >= 1, "the end");
        Assert.Equal(Loc.Instance["Delays_Reading"], page.HeroTitle);
        _end.SetResult(Longer);
        await run;
        Assert.True(page.HasRows);
    });

    [Fact]
    public void AMeasurementIsKept() => SingleThread.Run(async () =>
    {
        var page = Page();
        await page.EnsureLoadedAsync();
        await Run(page, Longer);
        // The one that shows is not an earlier one.
        Assert.Empty(page.Earlier);
        await Run(page, Result(DriverDelayVerdict.WithinGuidance, Driver("ndis.sys", 40, 0, 200)));
        Assert.Contains("nvlddmkm.sys", Assert.Single(page.Earlier).Text, StringComparison.Ordinal);
        var later = Page();
        await later.EnsureLoadedAsync();
        Assert.Equal((2, false), (later.Earlier.Count, later.HasResult));
    });

    [Fact]
    public void TheTableSortsByEachColumn() => SingleThread.Run(async () =>
    {
        var page = Page();
        await Run(page, Result(DriverDelayVerdict.SomeLonger, Driver("b.sys", 412, 3, 9000), Driver("c.sys", 40, 0, 20_000), Driver("a.sys", 50, 0, 30)));
        string Order() => string.Concat(page.Rows.Select(r => r.RowName[0]));
        foreach (var (key, first, order) in new[]
                 {
                     (DriverDelaysViewModel.ByName, false, "abc"), (DriverDelaysViewModel.ByVendor, false, "abc"), (DriverDelaysViewModel.ByLongest, true, "bac"),
                     (DriverDelaysViewModel.ByOver, true, "bca"), (DriverDelaysViewModel.ByShare, true, "cba"),
                 })
        {
            page.Sort.By(key, first);
            Assert.Equal(order, Order());
            page.Sort.Clear();
        }
        Assert.Equal("bca", Order());
    });

    /// <summary>DPC and ISR stand in the details, with Microsoft's limit and where it is written.</summary>
    [Fact]
    public void TheDetailsHaveBothKindsOfCalls() => SingleThread.Run(async () =>
    {
        var page = Page();
        await Run(page, Longer);
        page.OpenCommand.Execute(page.Rows[1]);
        var text = await _fx.Host.SelectedItem!.MarkdownAsync();
        foreach (var part in new[] { Loc.Instance["Delays_DocDpc"], Loc.Instance["Delays_DocIsr"], "20", "60", "100", "25", DriverDelays.LimitSource, @"`\SystemRoot\System32\drivers\ndis.sys`" })
            Assert.Contains(part, text, StringComparison.Ordinal);
        // Windows' own part runs the routines of network drivers.
        Assert.NotNull(_fx.Host.SelectedItem!.Note);
        page.CopyCommand.Execute(null);
        Assert.Equal(DriverDelayText.Report(Longer, Loc.Instance.Language), Assert.Single(_copied));
    });

    /// <summary>Closing the window ends the recording, which is a session of Windows and would go on.</summary>
    [Fact]
    public void ClosingTheWindowEndsTheRun() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture();
        Assert.Equal((Place.Measure, ViewLevel.Full), (PlaceRegistry.At(ViewModels.Page.DriverDelays).Place.Id, PlaceRegistry.At(ViewModels.Page.DriverDelays).Section.Level));
        var stopped = false;
        window.Vm.Delays.Measure = (_, _, stop) =>
        {
            var end = new TaskCompletionSource<DriverDelayResult>();
            stop.Register(() =>
            {
                stopped = true;
                end.TrySetCanceled(stop);
            });
            return end.Task;
        };
        var run = window.Vm.Delays.ToggleCommand.ExecuteAsync(null);
        Assert.False(stopped);
        window.Vm.WindowClosed();
        await run;
        Assert.True(stopped);
    });
}
