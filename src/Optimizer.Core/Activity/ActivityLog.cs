namespace Optimizer.Core.Activity;

/// <summary>When a program was clearly busier than on its own average.</summary>
/// <param name="Busy">One answer per reading of the log, the oldest first.</param>
public sealed record BusyProgram(ProgramIdentity Program, IReadOnlyList<bool> Busy);

/// <summary>
/// The programs' use over a time that somebody watches ("Slow right now", a recording while a game runs): one entry per
/// reading of the <see cref="ActivityMonitor"/>. Pure and bounded: the oldest readings go when there are too many.
/// </summary>
/// <param name="ownPid">Tunero's process: its own use is kept apart, so it is never named and never counted as load.</param>
public sealed class ActivityLog(int ownPid, int capacity = 4000)
{
    private sealed record Reading(DateTime Time, IReadOnlyDictionary<DeviceKey, DeviceActivity> Devices);

    private readonly Queue<Reading> _readings = [];

    public int Count => _readings.Count;

    /// <summary>Windows gave the counters of the graphics engines at least once: a card nobody uses is then idle and not unknown.</summary>
    public bool GpuAvailable { get; private set; }

    public void Add(DateTime time, ActivityResult result)
    {
        GpuAvailable |= result.GpuAvailable;
        _readings.Enqueue(new Reading(time, result.Devices));
        while (_readings.Count > capacity) _readings.Dequeue();
    }

    /// <summary>The devices any program used.</summary>
    public IEnumerable<DeviceKey> Devices => _readings.SelectMany(r => r.Devices.Keys).Distinct();

    /// <summary>
    /// Each program's average use of a device over all readings (a reading without it counts as 0), the largest first, with
    /// its newest reading. Without Tunero itself; what a program used before it ended counts (<see cref="ProgramActivity.Ended"/>).
    /// </summary>
    public IReadOnlyList<(ProgramActivity Program, double Average)> Averages(DeviceKey device)
    {
        var sums = new Dictionary<ProgramKey, (ProgramActivity Program, double Sum)>();
        foreach (var program in _readings.Select(r => r.Devices.GetValueOrDefault(device)).OfType<DeviceActivity>().SelectMany(d => d.Programs))
            sums[program.Program.Key] = (program, sums.GetValueOrDefault(program.Program.Key).Sum + program.Now);
        return sums.Values.Where(s => s.Sum > 0 && !IsOwn(s.Program))
            .Select(s => (s.Program, s.Sum / _readings.Count)).OrderByDescending(s => s.Item2).ToList();
    }

    private bool IsOwn(ProgramActivity p) => p.Processes.Any(r => r.Pid == ownPid);

    /// <summary>A program is clearly busy above this much of the processor and at twice its own average. Tunero's own line.</summary>
    public const double ClearlyBusyPercent = 2;

    /// <summary>The same for a drive, in bytes per second.</summary>
    public const double ClearlyBusyBytes = 5 * 1024 * 1024;

    /// <summary>
    /// The programs that were clearly busier than on their own average in some of the readings, and in which: a program that
    /// is busy all the time is never among them. Whoever compares this with something else (frames that took long) learns
    /// what happened at the same time, never what caused it. A reading covers the time since the one before it.
    /// </summary>
    public IReadOnlyList<BusyProgram> BusyReadings()
    {
        var uses = new Dictionary<ProgramKey, (ProgramIdentity Program, double[] Processor, double[] Drive)>();
        var index = 0;
        foreach (var reading in _readings)
        {
            foreach (var (device, activity) in reading.Devices.Where(d => d.Key.Kind is DeviceKind.Processor or DeviceKind.Drive))
                foreach (var p in activity.Programs.Where(p => !IsOwn(p)))
                {
                    if (!uses.TryGetValue(p.Program.Key, out var use)) use = (p.Program, new double[_readings.Count], new double[_readings.Count]);
                    uses[p.Program.Key] = use with { Program = p.Program };
                    (device.Kind == DeviceKind.Processor ? use.Processor : use.Drive)[index] += p.Now;
                }
            index++;
        }
        static bool[] Busy(double[] use, double least)
        {
            var average = use.Average();
            return [.. use.Select(u => u >= least && u >= 2 * average)];
        }
        return [.. uses.Values.Select(u => new BusyProgram(u.Program,
            [.. Busy(u.Processor, ClearlyBusyPercent).Zip(Busy(u.Drive, ClearlyBusyBytes), (processor, drive) => processor || drive)])).Where(b => b.Busy.Contains(true))];
    }
}
