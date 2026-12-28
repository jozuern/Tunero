using System.IO;

namespace Optimizer.App.Services;

/// <summary>Passes on what a program prints while it runs, and the rest of it when the program has ended.</summary>
internal sealed class OutputCopy
{
    private readonly Task _copy;

    /// <summary>Since when (<see cref="Environment.TickCount64"/>) it waits for more to pass on; <see cref="Passing"/> while the reader takes what there is.</summary>
    private long _waitingSince = Passing;

    private const long Passing = -1;

    public OutputCopy(Stream from, Stream to) => _copy = Task.Run(() =>
    {
        var piece = new byte[16 * 1024];
        while (true)
        {
            Volatile.Write(ref _waitingSince, Environment.TickCount64);
            var read = from.Read(piece);
            Volatile.Write(ref _waitingSince, Passing);
            if (read == 0) return;
            to.Write(piece, 0, read);
            to.Flush();
        }
    });

    /// <summary>
    /// Once the program has ended: waits until everything it printed is passed on, however slowly it is read. Not until the
    /// pipe ends, because a program the run started may still hold it: <paramref name="silence"/> without anything new is the end too.
    /// </summary>
    /// <exception cref="AggregateException">The reader closed its end.</exception>
    public void Finish(TimeSpan silence)
    {
        var ended = Environment.TickCount64;
        while (!_copy.Wait(20))
        {
            var since = Volatile.Read(ref _waitingSince);
            if (since != Passing && Environment.TickCount64 - Math.Max(since, ended) >= silence.TotalMilliseconds) return;
        }
    }
}
