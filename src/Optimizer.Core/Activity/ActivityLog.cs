namespace Optimizer.Core.Activity;

/// <summary>What one program used at one moment: % of the whole processor, % of the busiest graphics engine, drive bytes per second.</summary>
public sealed record ProgramUse(ProgramActivity Activity, double Processor, double Gpu, double Drive);

/// <param name="Moments">The moments asked about (frames that spiked) in which the program was clearly busier than usual.</param>
/// <param name="OfMoments">How many moments were asked about and fall into the log.</param>
/// <param name="Otherwise">Readings away from those moments in which it was as busy.</param>
/// <param name="OfOtherwise">All readings away from those moments.</param>
public sealed record BusyProgram(ProgramIdentity Program, int Moments, int OfMoments, int Otherwise, int OfOtherwise);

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

    public void Add(DateTime time, ActivityResult result)
    {
        _readings.Enqueue(new Reading(time, result.Devices));
        while (_readings.Count > capacity) _readings.Dequeue();
    }

    /// <summary>The devices any program used.</summary>
    public IEnumerable<DeviceKey> Devices => _readings.SelectMany(r => r.Devices.Keys).Distinct();

    /// <summary>
    /// Each program's average use of a device over all readings (a reading without it counts as 0), the largest first, with
    /// its newest reading. Without Tunero itself and without programs that ended.
    /// </summary>
    public IReadOnlyList<(ProgramActivity Program, double Average)> Averages(DeviceKey device)
    {
        var sums = new Dictionary<ProgramKey, (ProgramActivity Program, double Sum)>();
        foreach (var program in _readings.Select(r => r.Devices.GetValueOrDefault(device)).OfType<DeviceActivity>().SelectMany(d => d.Programs))
            sums[program.Program.Key] = (program, sums.GetValueOrDefault(program.Program.Key).Sum + program.Now);
        return sums.Values.Where(s => s.Sum > 0 && !s.Program.Ended && !IsOwn(s.Program))
            .Select(s => (s.Program, s.Sum / _readings.Count)).OrderByDescending(s => s.Item2).ToList();
    }

    private bool IsOwn(ProgramActivity p) => p.Processes.Any(r => r.Pid == ownPid);

    /// <summary>A program is clearly busy above this much of the processor and at twice its own average. Tunero's own line.</summary>
    public const double ClearlyBusyPercent = 2;

    /// <summary>The same for a drive, in bytes per second.</summary>
    public const double ClearlyBusyBytes = 5 * 1024 * 1024;

    /// <summary>
    /// The programs that were clearly busier than on their own average at the given moments, those of the most moments first,
    /// with how often that was so at other times: a program that is busy all the time came together with nothing. It says
    /// what happened at the same time, never what caused it. A reading covers the time since the one before it, so a moment
    /// belongs to the first reading at or after it.
    /// </summary>
    public IReadOnlyList<BusyProgram> BusyAt(IReadOnlyList<DateTime> moments)
    {
        var readings = _readings.ToList();
        var hit = new HashSet<int>();
        foreach (var moment in moments)
        {
            var index = readings.FindIndex(r => r.Time >= moment);
            // Nothing covers a moment before the first reading.
            if (index > 0) hit.Add(index);
        }
        if (hit.Count == 0) return [];
        var uses = readings.Select(r => Uses(r.Devices)).ToList();
        var result = new List<BusyProgram>();
        foreach (var key in uses.SelectMany(u => u.Keys).Distinct())
        {
            var own = uses.Select(u => u.GetValueOrDefault(key)).ToList();
            var (processor, drive) = (own.Average(u => u?.Processor ?? 0), own.Average(u => u?.Drive ?? 0));
            bool Busy(ProgramUse? u) => u is not null
                && (u.Processor >= ClearlyBusyPercent && u.Processor >= 2 * processor || u.Drive >= ClearlyBusyBytes && u.Drive >= 2 * drive);
            var during = hit.Count(i => Busy(own[i]));
            if (during == 0) continue;
            var otherwise = Enumerable.Range(1, readings.Count - 1).Count(i => !hit.Contains(i) && Busy(own[i]));
            result.Add(new BusyProgram(own.OfType<ProgramUse>().Last().Activity.Program, during, hit.Count, otherwise, readings.Count - 1 - hit.Count));
        }
        return result.OrderByDescending(b => b.Moments).ThenBy(b => b.Otherwise).ToList();
    }

    private Dictionary<ProgramKey, ProgramUse> Uses(IReadOnlyDictionary<DeviceKey, DeviceActivity> devices)
    {
        var uses = new Dictionary<ProgramKey, ProgramUse>();
        foreach (var (device, activity) in devices)
            foreach (var p in activity.Programs)
            {
                if (IsOwn(p)) continue;
                var use = uses.GetValueOrDefault(p.Program.Key) ?? new ProgramUse(p, 0, 0, 0);
                uses[p.Program.Key] = device.Kind switch
                {
                    DeviceKind.Processor => use with { Processor = p.Now },
                    DeviceKind.Gpu => use with { Gpu = Math.Max(use.Gpu, p.Now) },
                    DeviceKind.Drive => use with { Drive = use.Drive + p.Now },
                    _ => use,
                };
            }
        return uses;
    }
}
