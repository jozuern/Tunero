using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

/// <summary>What Windows would keep after the process: cleaned up once, by whichever end comes first.</summary>
public class AtExitTests
{
    private EventHandler? _end;
    private int _cleaned;

    private AtExit Make(Action? clean = null) => new(() =>
    {
        clean?.Invoke();
        Interlocked.Increment(ref _cleaned);
    }, h => _end += h, h => _end -= h);

    [Fact]
    public void TheEndOfTheProcessCleansUpWhatIsStillOpen()
    {
        var open = Make();
        _end!.Invoke(null, EventArgs.Empty);
        Assert.Equal(1, _cleaned);
        open.Dispose();
        Assert.Equal((1, null), (_cleaned, _end));
    }

    /// <summary>
    /// The window closed during a measurement: its thread was just stopping the recording when the process ended, and
    /// Windows went on recording without Tunero (seen in the test VM, 2026-12-28).
    /// </summary>
    [Fact]
    public async Task TheEndOfTheProcessWaitsForACleanUpThatRuns()
    {
        using var running = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var open = Make(() =>
        {
            running.Set();
            goOn.Wait(TimeSpan.FromSeconds(30));
        });
        var closing = Task.Run(open.Dispose);
        Assert.True(running.Wait(TimeSpan.FromSeconds(30)));
        Assert.NotNull(_end);
        var end = Task.Run(() =>
        {
            _end!.Invoke(null, EventArgs.Empty);
            return _cleaned;
        });
        Assert.NotSame(end, await Task.WhenAny(end, Task.Delay(100)));
        goOn.Set();
        Assert.Equal(1, await end);
        await closing;
        Assert.Equal((1, null), (_cleaned, _end));
    }
}
