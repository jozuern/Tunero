using Optimizer.Core.Tools;

namespace Optimizer.Core.Activity;

public enum SlowKind
{
    /// <summary>Hardly any memory is left for programs.</summary>
    Memory,

    /// <summary>Programs have reserved nearly all of the memory and the page file together.</summary>
    Commit,

    Drive,
    Processor,
    Gpu,

    /// <summary>Windows reports that the processor may not run at its full performance (heat, a power limit, a power setting).</summary>
    ProcessorHeld,

    EnergySaver,
}

/// <summary>One thing that was overloaded while Tunero watched.</summary>
/// <param name="Value">In percent; for memory the bytes in use.</param>
/// <param name="Total">For memory the bytes there are; 100 otherwise.</param>
/// <param name="Program">The program with the largest share, as last read; null when none can be named.</param>
/// <param name="ProgramValue">Its share in the unit of its list: percent, bytes, or bytes per second for a drive.</param>
public sealed record SlowCause(SlowKind Kind, double Value, double Total, ProgramActivity? Program = null, double ProgramValue = 0, string Drive = "");

/// <summary>What <see cref="SlowNow.Judge"/> found, and the averages behind it.</summary>
/// <param name="Processor">In percent; null when neither the programs nor Windows' own counter could be read.</param>
/// <param name="BusiestDrive">Null when Windows gives no drive counters.</param>
/// <param name="Gpu">In percent; null when Windows gives no counters of the graphics engines.</param>
public sealed record SlowReport(IReadOnlyList<SlowCause> Causes, double? Processor, double MemoryUsed, double MemoryTotal, DriveLoad? BusiestDrive, double? Gpu)
{
    /// <summary>A part of the PC could not be read: "nothing is overloaded" then only covers the others.</summary>
    public bool Incomplete => Processor is null || Gpu is null || BusiestDrive is null;
}

/// <summary>
/// "Slow right now": what was overloaded on average over some seconds of watching. The limits are Tunero's own lines, set so
/// that a PC that is only busy passes: averages over the whole time, never a single peak.
/// </summary>
public static class SlowNow
{
    public const int Seconds = 20;

    /// <summary>The processor, a drive or the graphics card had hardly a free moment.</summary>
    public const double BusyProcessor = 85, BusyDrive = 90, BusyGpu = 90;

    /// <summary>Memory counts as full below this share still available, and only below <see cref="FreeMemory"/> (a tenth of 64 GB is plenty).</summary>
    public const double FreeMemoryShare = 0.10;

    public const double FreeMemory = 2.0 * 1024 * 1024 * 1024;

    /// <summary>
    /// Share of the commit limit. A page file that Windows manages grows from 90 % on, which itself slows a PC down
    /// (Microsoft, "Introduction to the page file").
    /// </summary>
    public const double FullCommit = 0.90;

    /// <summary>Held below this part of its performance, and only read while the processor has something to do.</summary>
    public const double HeldBelow = 80, HeldMinUse = 20;

    public const int MaxCauses = 3;

    /// <param name="log">The programs over the same time.</param>
    public static SlowReport Judge(IReadOnlyList<SystemLoad> loads, ActivityLog log)
    {
        if (loads.Count == 0) return new SlowReport([], null, 0, 0, null, null);
        (ProgramActivity? Program, double Value) Top(DeviceKey device, Func<ProgramActivity, bool>? counts = null) =>
            log.Averages(device).FirstOrDefault(p => counts?.Invoke(p.Program) ?? true);

        var memory = new DeviceKey(DeviceKind.Memory, 0);
        // Its memory belongs to the programs whose pages it holds.
        var topMemory = Top(memory, p => p.Program.ImageName != "Memory Compression");
        double total = loads[^1].MemoryTotal, available = loads.Average(l => l.MemoryAvailable);
        double commit = loads.Average(l => l.Commit), commitLimit = loads.Average(l => l.CommitLimit);

        var causes = new List<SlowCause>();
        if (total > 0 && available < total * FreeMemoryShare && available < FreeMemory)
            causes.Add(new SlowCause(SlowKind.Memory, total - available, total, topMemory.Program, topMemory.Value));
        else if (commitLimit > 0 && commit >= commitLimit * FullCommit)
            causes.Add(new SlowCause(SlowKind.Commit, commit, commitLimit, topMemory.Program, topMemory.Value));

        // A drive that was there for the whole time only: one that was just plugged in has no average yet.
        var drives = loads.SelectMany(l => l.Drives).GroupBy(d => d.Disk).Where(g => g.Count() == loads.Count)
            .Select(g => g.Last() with { Busy = g.Average(d => d.Busy) }).OrderByDescending(d => d.Busy).ToList();
        foreach (var drive in drives.Where(d => d.Busy >= BusyDrive))
        {
            var top = Top(new DeviceKey(DeviceKind.Drive, drive.Disk));
            causes.Add(new SlowCause(SlowKind.Drive, drive.Busy, 100, top.Program, top.Value, drive.Name));
        }

        var processor = new DeviceKey(DeviceKind.Processor, 0);
        // Without a reading of the programs Windows' own counter says how busy it was, though not who with.
        var used = log.Count > 0 ? Math.Min(100, log.Averages(processor).Sum(p => p.Average)) : loads.Average(l => l.ProcessorUse) is { } counter ? Math.Min(100, counter) : (double?)null;
        if (used is >= BusyProcessor and var busy)
        {
            var top = Top(processor);
            causes.Add(new SlowCause(SlowKind.Processor, busy, 100, top.Program, top.Value));
        }

        // Each program counts with its busiest engine, so the sum can pass 100.
        var gpus = log.Devices.Where(d => d.Kind == DeviceKind.Gpu).Select(d => (Device: d, Use: Math.Min(100, log.Averages(d).Sum(p => p.Average))))
            .OrderByDescending(g => g.Use).ToList();
        if (gpus is [{ Use: >= BusyGpu } gpu, ..])
        {
            var top = Top(gpu.Device);
            causes.Add(new SlowCause(SlowKind.Gpu, gpu.Use, 100, top.Program, top.Value));
        }

        var working = loads.Where(l => l is { ProcessorUse: >= HeldMinUse, ProcessorLimit: not null }).ToList();
        if (working.Count * 2 >= loads.Count && working.Average(l => l.ProcessorLimit!.Value) is < HeldBelow and var held)
            causes.Add(new SlowCause(SlowKind.ProcessorHeld, held, 100));
        if (loads.All(l => l.EnergySaver)) causes.Add(new SlowCause(SlowKind.EnergySaver, 0, 0));

        return new SlowReport(causes.Take(MaxCauses).ToList(), used, total - available, total, drives.FirstOrDefault(), gpus.Count > 0 ? gpus[0].Use : log.GpuAvailable ? 0 : null);
    }
}
