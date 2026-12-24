using System.Numerics;

namespace Optimizer.Core.Tools;

/// <summary>
/// A plain load on every logical processor: multiplications in a loop, one thread each, below normal priority so that Windows
/// and the window stay usable. It ends when it is disposed and by itself after <paramref name="longest"/>, whatever happens
/// to the test that started it. No stability test: it checks no results and hardly touches the memory.
/// </summary>
public sealed class ProcessorLoad : IDisposable
{
    private readonly CancellationTokenSource _stop;
    private readonly List<Thread> _threads = [];

    /// <summary>Written by the threads, so the compiler cannot drop their work.</summary>
    private static double _sink;

    public ProcessorLoad(TimeSpan longest, int? threads = null)
    {
        _stop = new CancellationTokenSource(longest);
        var token = _stop.Token;
        for (var i = 0; i < (threads ?? Environment.ProcessorCount); i++)
        {
            var thread = new Thread(() => Work(token)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Tunero processor load" };
            _threads.Add(thread);
            thread.Start();
        }
    }

    public bool IsRunning => _threads.Exists(t => t.IsAlive);

    private static void Work(CancellationToken stop)
    {
        var a = new Vector<double>(1.0000001);
        var b = new Vector<double>(0.0000001);
        Vector<double> x = Vector<double>.One, y = a, z = b, w = a + b;
        while (!stop.IsCancellationRequested)
        {
            // Well under a millisecond, so a stop is felt at once.
            for (var i = 0; i < 100_000; i++)
            {
                x = x * a + b;
                y = y * a - b;
                z = z * a + b;
                w = w * a - b;
            }
            // Back to the start before the values grow out of range.
            Volatile.Write(ref _sink, Vector.Sum(x + y + z + w));
            (x, y, z, w) = (Vector<double>.One, a, b, a + b);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var thread in _threads) thread.Join(TimeSpan.FromSeconds(2));
        _stop.Dispose();
    }
}
