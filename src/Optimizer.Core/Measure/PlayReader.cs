using Optimizer.Core.Activity;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Measure;

/// <summary>
/// The readings of a play check, taken with the readers the Performance page has anyway: the programs per device
/// (<see cref="ActivityMonitor"/>), memory and drives (<see cref="ISystemLoadSource"/>), the limits of processor and
/// graphics card (<see cref="IThrottleSampler"/>). New is only how full the graphics memory is.
/// </summary>
/// <param name="game">The exe name the game runs as.</param>
/// <param name="graphicsMemory">Null: Windows does not say.</param>
/// <param name="inFront">The exe name of the program in front; null when Windows does not say.</param>
public sealed class PlayReader(string game, ActivityMonitor programs, ISystemLoadSource load, IThrottleSampler limits, Func<IReadOnlyList<GpuMemoryUse>>? graphicsMemory,
    Func<string?> inFront, IDisposable? alsoClosed = null) : IPlayReader
{
    /// <summary>One at a time: at the end of the app the readers are closed from another thread than the one that reads.</summary>
    private readonly Lock _gate = new();
    private bool _closed;

    /// <summary>
    /// The real readers. The trace that tells which program uses a drive runs only for a recording of up to
    /// <see cref="PlayRecorder.LongestPart"/>: what it costs over hours is not measured. How busy each drive is, is read either way.
    /// </summary>
    public static PlayReader Open(string game, IProgramNames names, bool drivePrograms, Func<string?> inFront)
    {
        var sources = NativeActivitySources.Open(drivePrograms);
        var opened = new List<IDisposable> { sources };
        try
        {
            var load = new SystemLoadReader();
            opened.Add(load);
            var limits = new ThrottleMonitor();
            opened.Add(limits);
            var memory = GpuMemoryReader.TryOpen();
            var reader = new PlayReader(game, new ActivityMonitor(sources, new ActivityModel(names, Environment.ProcessorCount, TimeSpan.FromSeconds(1))), load, limits,
                memory is null ? null : memory.Read, inFront, memory);
            // Last resort: a trace session must never outlive the app.
            AppDomain.CurrentDomain.ProcessExit += reader.OnExit;
            return reader;
        }
        catch
        {
            opened.ForEach(o => o.Dispose());
            throw;
        }
    }

    private void OnExit(object? sender, EventArgs e) => Dispose();

    public PlayReading Read(double time)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            var use = programs.Read();
            var (trimmed, processor, others) = Trim(use, game, Environment.ProcessId);
            var card = CardOf(use, game, programs.Adapters);
            var front = inFront();
            return new PlayReading(time)
            {
                Programs = trimmed,
                Processor = processor,
                OtherPrograms = others,
                Load = load.Read(),
                Limits = limits.Sample(),
                GraphicsMemory = card is null ? null : graphicsMemory?.Invoke().FirstOrDefault(m => m.Luid == card.Luid)?.Dedicated,
                GraphicsMemoryTotal = card?.DedicatedMemory is > 0 and var total ? total : null,
                InFront = front is null ? null : SameProgram(front, game),
            };
        }
    }

    private static bool SameProgram(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Below this a program is left out of a reading: far below what <see cref="ActivityLog"/> calls busy.</summary>
    private const double LeastProcessor = 0.5, LeastDrive = 512 * 1024;

    /// <summary>
    /// The programs of one reading that count, on processor and drives, and the processor's use as two sums. Without the
    /// game, Tunero and PresentMon, and without the many programs that did nearly nothing: six hours of readings have to
    /// fit into the memory a game leaves.
    /// </summary>
    internal static (ActivityResult Programs, double Processor, double Others) Trim(ActivityResult use, string game, int ownPid)
    {
        bool IsOurs(ProgramActivity p) => p.Program.ImageName.StartsWith("PresentMon", StringComparison.OrdinalIgnoreCase) || p.Processes.Any(r => r.Pid == ownPid);
        double all = 0, others = 0;
        var devices = new Dictionary<DeviceKey, DeviceActivity>();
        foreach (var (key, device) in use.Devices.Where(d => d.Key.Kind is DeviceKind.Processor or DeviceKind.Drive))
        {
            var rest = device.Programs.Where(p => !SameProgram(p.Program.ImageName, game) && !IsOurs(p)).ToList();
            if (key.Kind == DeviceKind.Processor) (all, others) = (device.Programs.Sum(p => p.Now), rest.Sum(p => p.Now));
            var least = key.Kind == DeviceKind.Processor ? LeastProcessor : LeastDrive;
            devices[key] = device with { Programs = [.. rest.Where(p => p.Now >= least)] };
        }
        return (use with { Devices = devices }, Math.Min(100, all), Math.Min(100, others));
    }

    /// <summary>The card the game works on: the one its program keeps busiest.</summary>
    internal static GpuAdapter? CardOf(ActivityResult use, string game, IReadOnlyList<GpuAdapter> adapters)
    {
        var busiest = use.Devices.Where(d => d.Key.Kind == DeviceKind.Gpu)
            .Select(d => (d.Key.Id, Now: d.Value.Programs.Where(p => SameProgram(p.Program.ImageName, game)).Sum(p => p.Now))).Where(d => d.Now > 0).ToList();
        return busiest.Count == 0 ? null : adapters.FirstOrDefault(a => a.Luid == busiest.MaxBy(d => d.Now).Id);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            AppDomain.CurrentDomain.ProcessExit -= OnExit;
            programs.Dispose();
            load.Dispose();
            limits.Dispose();
            alsoClosed?.Dispose();
        }
    }
}
