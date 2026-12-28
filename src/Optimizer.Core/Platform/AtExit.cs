namespace Optimizer.Core.Platform;

/// <summary>
/// A clean-up that has to happen before this process is gone, for what Windows would keep without it: with Dispose, or at
/// the end of the process when that comes first. The end waits for a clean-up that already runs on another thread: a
/// window that is closed in the middle of a measurement ends both at the same moment.
/// </summary>
internal sealed class AtExit : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Action _clean;
    private readonly Action<EventHandler> _leave;
    private bool _done;

    public AtExit(Action clean) : this(clean, end => AppDomain.CurrentDomain.ProcessExit += end, end => AppDomain.CurrentDomain.ProcessExit -= end) { }

    /// <summary>For tests, which cannot end their own process.</summary>
    internal AtExit(Action clean, Action<EventHandler> join, Action<EventHandler> leave)
    {
        (_clean, _leave) = (clean, leave);
        join(OnExit);
    }

    public void Dispose()
    {
        Clean();
        // Last: until the clean-up is through, the end of the process has to find it here and wait for it.
        _leave(OnExit);
    }

    private void OnExit(object? sender, EventArgs e) => Clean();

    private void Clean()
    {
        lock (_gate)
        {
            if (_done) return;
            _done = true;
            _clean();
        }
    }
}
