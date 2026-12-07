using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>
/// The system file repair on the Tools page (sfc, DISM) through the page's tool runner, with a fake: the output shows
/// while the tool runs, the exit code follows, Stop ends a long DISM run, and the run is the page's work like every
/// other card's. Nothing starts.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SystemRepairPageTests : IDisposable
{
    private readonly FakeToolRunner _tools = new();
    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    private ToolsViewModel Page() => new(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs, _tools);

    [Fact]
    public async Task SfcShowsItsOutputAndExitCode()
    {
        _tools.Respond = (_, _) => (0, ["Beginning system scan.", "Verification 100% complete.", "Windows Resource Protection did not find any integrity violations."]);
        var page = Page();
        await page.SfcCommand.ExecuteAsync(null);
        var run = Assert.Single(_tools.Runs);
        Assert.Equal(SystemRepair.Sfc, run.File);
        Assert.Equal("/scannow", run.Arguments);
        Assert.Same(ToolEncoding.Utf16, run.Options?.Encoding);
        Assert.Null(run.Timeout);
        await SingleThread.Until(() => page.ToolOutput.Contains("integrity violations", StringComparison.Ordinal), "the sfc output");
        Assert.Contains(Loc.Instance.Format("Health_ExitCode", 0), page.ToolOutput);
        Assert.False(page.IsToolRunning);
    }

    /// <summary>A /RestoreHealth that runs long: Stop ends it (the process tree, with the real runner) and the output says so.</summary>
    [Fact]
    public async Task StopEndsALongDismRun()
    {
        _tools.Hangs = true;
        _tools.Respond = (_, _) => (0, ["Image Version: 10.0.26100.1", "[=====                      10.0%                          ]"]);
        var page = Page();
        var running = page.DismRestoreCommand.ExecuteAsync(null);
        await _tools.Hanging.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(page.IsToolRunning);
        // The page's work: the quick fixes and the other System files buttons wait (they bind IsWorking).
        Assert.True(page.IsWorking);
        await SingleThread.Until(() => page.ToolOutput.Contains("10.0%", StringComparison.Ordinal), "the DISM progress line");

        page.StopToolCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, _tools.Ended);
        Assert.False(page.IsToolRunning);
        Assert.False(page.IsWorking);
        Assert.EndsWith(Loc.Instance["Health_Stopped"], page.ToolOutput);
        Assert.DoesNotContain(Loc.Instance.Format("Health_ExitCode", 0), page.ToolOutput);

        var run = Assert.Single(_tools.Runs);
        Assert.Equal(SystemRepair.Dism, run.File);
        Assert.Equal("/Online /Cleanup-Image /RestoreHealth", run.Arguments);
        Assert.Same(ToolEncoding.Oem, run.Options?.Encoding);
        Assert.Null(run.Timeout);
    }

    /// <summary>
    /// The last progress line of a stopped run can arrive after the run ended (the pipe closes after the kill): it does
    /// not push the Stopped line out of the output, which would look as if the tool were still running.
    /// </summary>
    [Fact]
    public async Task ALineAfterStopKeepsTheStoppedLineLast()
    {
        _tools.Hangs = true;
        _tools.Respond = (_, _) => (0, ["[=====                      10.0%                          ]"]);
        _tools.LinesAfterStop = ["[==========                 20.0%                          ]"];
        var page = Page();
        var running = page.DismRestoreCommand.ExecuteAsync(null);
        await _tools.Hanging.WaitAsync(TimeSpan.FromSeconds(10));
        await SingleThread.Until(() => page.ToolOutput.Contains("10.0%", StringComparison.Ordinal), "the DISM progress line");

        page.StopToolCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.EndsWith(Loc.Instance["Health_Stopped"], page.ToolOutput);
        await _tools.ReportedAfterStop.WaitAsync(TimeSpan.FromSeconds(10));
        // The late line's callback is posted to the thread pool: give it time to run.
        await Task.Delay(500);
        Assert.EndsWith(Loc.Instance["Health_Stopped"], page.ToolOutput);
        Assert.DoesNotContain("20.0%", page.ToolOutput);
    }
}
