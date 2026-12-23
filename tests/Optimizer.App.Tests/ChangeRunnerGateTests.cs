using Optimizer.App.Services;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// One change at a time (<see cref="ChangeRunner"/> through <see cref="ChangeRunner.RunExclusiveAsync(string, Func{Task})"/>):
/// a second change while one runs, an update or another Tunero holding the change lock is refused with a reason; a change
/// waits for a running scan instead; a failure is reported and frees the gate. The lock is a fake in memory.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ChangeRunnerGateTests : IDisposable
{
    private readonly FakeChangeLock _lock = new();
    private readonly List<ResultMessage> _results = [];

    private ChangeRunner Runner(Func<Task>? scan = null)
    {
        var runner = new ChangeRunner(null!, new FakeDialogs(), () => throw new NotSupportedException(), () => false, new ChangeSession(null!, null!, _lock))
        {
            ScanInProgress = scan ?? (() => Task.CompletedTask),
        };
        runner.Status += (_, m) =>
        {
            lock (_results) _results.Add(m);
        };
        return runner;
    }

    public void Dispose()
    {
        TestGate.Reset();
    }

    [Fact]
    public async Task ASecondChangeWhileOneRunsIsRefused()
    {
        var runner = Runner();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = runner.RunExclusiveAsync("first", () => hold.Task);
        Assert.True(ChangeGate.Instance.Busy);

        var secondRan = false;
        Assert.False(await runner.RunExclusiveAsync("second", () =>
        {
            secondRan = true;
            return Task.CompletedTask;
        }));
        Assert.False(secondRan);
        Assert.Equal(new ResultMessage(Loc.Instance["Change_Busy"], InfoBarSeverity.Warning), Assert.Single(_results));

        hold.SetResult();
        Assert.True(await first);
        Assert.False(ChangeGate.Instance.Busy);
        Assert.False(_lock.IsHeld);
    }

    [Fact]
    public async Task AChangeWaitsForARunningScan()
    {
        var scan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = Runner(() => scan.Task);
        ChangeGate.Instance.Scanning = true;
        var ran = false;
        var change = runner.RunExclusiveAsync("after the rescan", () =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        await Task.Delay(50);
        Assert.False(ran);
        Assert.False(change.IsCompleted);

        // The window clears Scanning when its scan ends, then the scan task completes.
        ChangeGate.Instance.Scanning = false;
        scan.SetResult();
        Assert.True(await change.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(ran);
        Assert.Empty(_results);
    }

    /// <summary>The quick rescan after a change locks nothing: what is clicked meanwhile runs after it, in the order of the clicks.</summary>
    [Fact]
    public void ChangesAskedForDuringTheQuickRescanRunInTurn() => SingleThread.Run(async () =>
    {
        var scan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = Runner(() => scan.Task);
        ChangeGate.Instance.Refreshing = true;
        Assert.True(ChangeGate.Instance.CanChange);
        var ran = new List<string>();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = runner.RunExclusiveAsync("first", async () =>
        {
            ran.Add("first");
            await hold.Task;
        });
        // Decides and changes twice in one turn, as an import does: its own changes do not wait behind the third.
        var second = runner.InTurnAsync(async () =>
        {
            ran.Add("second decides");
            await runner.RunExclusiveAsync("second a", () => Task.Run(() => ran.Add("second a")));
            return await runner.RunExclusiveAsync("second b", () => Task.Run(() => ran.Add("second b")));
        });
        var third = runner.RunExclusiveAsync("third", () => Task.Run(() => ran.Add("third")));
        await Task.Delay(30);
        Assert.Empty(ran);

        ChangeGate.Instance.Refreshing = false;
        scan.SetResult();
        await SingleThread.Until(() => ran.Count > 0, "the first change");
        await Task.Delay(30);
        Assert.Equal(["first"], ran);
        hold.SetResult();
        Assert.True(await first);
        Assert.True(await second);
        Assert.True(await third);
        Assert.Equal(["first", "second decides", "second a", "second b", "third"], ran);
        Assert.Empty(_results);
    });

    /// <summary>The rescan that follows a waiting change is waited for as well, and a scan that failed holds nobody up.</summary>
    [Fact]
    public void TheNextInLineWaitsForTheRescanOfTheOneBefore() => SingleThread.Run(async () =>
    {
        var scan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = Runner(() => scan.Task);
        ChangeGate.Instance.Refreshing = true;
        var ran = new List<string>();
        var rescan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = runner.RunExclusiveAsync("first", () =>
        {
            ran.Add("first");
            scan = rescan;
            ChangeGate.Instance.Refreshing = true;
            return Task.CompletedTask;
        });
        var second = runner.RunExclusiveAsync("second", () => Task.Run(() => ran.Add("second")));
        ChangeGate.Instance.Refreshing = false;
        scan.SetException(new InvalidOperationException("the scan stopped"));
        Assert.True(await first);
        await Task.Delay(30);
        Assert.Equal(["first"], ran);
        ChangeGate.Instance.Refreshing = false;
        rescan.SetResult();
        Assert.True(await second);
        Assert.Empty(_results);
    });

    [Fact]
    public async Task AnUpdateBlocksChanges()
    {
        var runner = Runner();
        ChangeGate.Instance.Updating = true;
        var ran = false;
        Assert.False(await runner.RunExclusiveAsync("during an update", () =>
        {
            ran = true;
            return Task.CompletedTask;
        }));
        Assert.False(ran);
        Assert.Equal(Loc.Instance["Change_Busy"], Assert.Single(_results).Text);
        Assert.Equal(0, _lock.Taken);
    }

    [Fact]
    public async Task AnotherTuneroHoldingTheLockIsReported()
    {
        var runner = Runner();
        _lock.HeldByOther = true;
        var ran = false;
        Assert.False(await runner.RunExclusiveAsync("while another copy changes the PC", () =>
        {
            ran = true;
            return Task.CompletedTask;
        }));
        Assert.False(ran);
        Assert.Equal(new ResultMessage(Loc.Instance["Change_OtherInstance"], InfoBarSeverity.Warning), Assert.Single(_results));
        Assert.False(ChangeGate.Instance.Busy);

        // Once the other copy is done, the next change runs.
        _lock.HeldByOther = false;
        Assert.True(await runner.RunExclusiveAsync("afterwards", () => Task.CompletedTask));
    }

    [Fact]
    public async Task AFailingChangeIsReportedAndReleasesTheGate()
    {
        var runner = Runner();
        Assert.False(await runner.RunExclusiveAsync("failing", () => throw new InvalidOperationException("disk full")));
        Assert.Equal(new ResultMessage(Loc.Instance.Format("Result_Error", "disk full"), InfoBarSeverity.Error), Assert.Single(_results));
        Assert.False(ChangeGate.Instance.Busy);
        Assert.False(_lock.IsHeld);

        var ran = false;
        Assert.True(await runner.RunExclusiveAsync("next", () =>
        {
            ran = true;
            return Task.CompletedTask;
        }));
        Assert.True(ran);
    }
}
