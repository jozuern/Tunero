using System.Diagnostics;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Tools;

/// <summary>
/// The NVML clock limit reasons a throttle check counts (<see cref="Nvml.LimitingReasons"/>). The values are the keys of
/// <see cref="ThrottleResult.GpuReasonShare"/> and of the saved throttle.json: they never change.
/// </summary>
public static class ThrottleReason
{
    public const string PowerLimit = "powerLimit";
    public const string Thermal = "thermal";
    public const string PowerBrake = "powerBrake";
    public const string HardwareSlowdown = "hardwareSlowdown";

    public static readonly IReadOnlyList<string> All = [PowerLimit, Thermal, PowerBrake, HardwareSlowdown];

    /// <summary>The hardware cut the clocks for a reason other than heat (power brake, HW slowdown).</summary>
    public static bool IsSlowdown(string reason) => reason is PowerBrake or HardwareSlowdown;
}

public sealed record ThrottleSample(DateTime Time, double? CpuPerformanceLimit, double? CpuPerformance, double? CpuUtility, IReadOnlyList<Nvml.Sample> Gpus)
{
    /// <summary>Null on a PC without a battery.</summary>
    public Platform.BatteryState? Battery { get; init; }
}

/// <summary>The PCIe link of a graphics card while it was working: at idle the generation drops to save power.</summary>
/// <param name="MaxGen">The highest generation the card itself supports.</param>
public sealed record GpuLinkUnderLoad(string Gpu, int Gen, int? Width, int? MaxGen);

/// <summary>
/// Result of a throttle check under load. CPU: share of samples where "% Performance Limit" was below 100 (power policy,
/// power budget or heat limited the guaranteed performance). GPU: share of samples per NVML limiting reason.
/// </summary>
public sealed record ThrottleResult(
    DateTimeOffset Measured,
    int Samples,
    double CpuLimitedShare,
    double? CpuLowestLimit,
    double CpuBusyShare,
    IReadOnlyDictionary<string, double> GpuReasonShare,
    int? GpuMaxTempC)
{
    /// <summary>A share above 10 % of busy samples counts as real throttling (short dips are normal).</summary>
    public const double Significant = 0.10;

    /// <summary>
    /// Share of busy samples (above 50 % processor utility) needed to say anything about the processor. A game on a
    /// processor with many cores often stays below that: then the run cannot show processor throttling either way.
    /// </summary>
    public const double MinBusyShare = 0.2;

    /// <summary>Fewer seconds than this say nothing.</summary>
    public const int MinSamples = 10;

    public bool CpuJudged => CpuBusyShare > MinBusyShare;
    public bool CpuThrottled => CpuJudged && CpuLimitedShare > Significant;
    public bool GpuThermal => GpuReasonShare.TryGetValue(ThrottleReason.Thermal, out var t) && t > Significant;
    public bool GpuPower => GpuReasonShare.TryGetValue(ThrottleReason.PowerLimit, out var p) && p > Significant;

    /// <summary>
    /// The card's hardware cut its clocks to half or less for a reason other than heat: an external power brake (for
    /// example from the power supply) or power draw spikes (NVML HW slowdown). That is a fault, not normal behavior.
    /// </summary>
    public bool GpuSlowdown => GpuReasonShare.Where(r => ThrottleReason.IsSlowdown(r.Key)).Sum(r => r.Value) > Significant;

    // The members below came with 2.0: a result saved before has none of them.

    /// <summary>Per NVIDIA card that was busy for at least <see cref="MinGpuSamples"/> samples.</summary>
    public IReadOnlyList<GpuLinkUnderLoad>? GpuLinks { get; init; }

    /// <summary>The power limit the driver enforced while the card was busy: the usual value over the run, in watts.</summary>
    public double? GpuPowerLimitW { get; init; }

    /// <summary>What the card drew on average while it was busy, in watts.</summary>
    public double? GpuPowerW { get; init; }

    /// <summary>Share of the busy samples in which the battery was drained although the PC was plugged in; null without a battery or load.</summary>
    public double? WeakSupplyShare { get; init; }

    /// <summary>Busy samples (a second each) needed before the graphics card's link and power count.</summary>
    public const int MinGpuSamples = 10;

    /// <summary>
    /// Some laptops take a little from the battery for a moment by design. Only when it is drained for most of the time
    /// under load is the power supply too weak.
    /// </summary>
    public const double WeakSupplySignificant = 0.5;

    public bool SupplyTooWeak => WeakSupplyShare > WeakSupplySignificant;

    /// <summary>Tunero loaded the processor itself (a cooling test); otherwise a game or another program did.</summary>
    public bool OwnLoad { get; init; }

    /// <summary>The processor's highest temperature; null without the PawnIO driver.</summary>
    public double? CpuMaxTempC { get; init; }

    /// <summary>How far it stayed below its limit temperature at least; null when the processor does not report the limit.</summary>
    public double? CpuLimitDistanceC { get; init; }

    /// <summary>The load ended early because the processor had reached its limit temperature (<see cref="ProcessorHeat.AtLimit"/>).</summary>
    public bool StoppedAtLimit { get; init; }

    /// <summary>"% Processor Performance" (100 is the base clock) in the first and the last seconds of Tunero's own load.</summary>
    public double? CpuSpeedStart { get; init; }

    public double? CpuSpeedEnd { get; init; }

    /// <summary>
    /// A cooling test says nothing about the graphics card. Its part comes from the last check with a game, when there is one.
    /// </summary>
    public ThrottleResult WithGraphicsOf(ThrottleResult game) => this with
    {
        GpuReasonShare = game.GpuReasonShare,
        GpuMaxTempC = game.GpuMaxTempC,
        GpuLinks = game.GpuLinks,
        GpuPowerLimitW = game.GpuPowerLimitW,
        GpuPowerW = game.GpuPowerW,
        WeakSupplyShare = WeakSupplyShare is { } own && own > (game.WeakSupplyShare ?? 0) ? own : game.WeakSupplyShare ?? WeakSupplyShare,
    };
}

/// <summary>
/// Samples processor performance counters (PDH, English counter names so it works on every display language) and NVIDIA
/// clock limit reasons (NVML) once per second while you play. Nothing is changed.
/// </summary>
public sealed class ThrottleMonitor : IThrottleSampler
{
    private const string Limit = @"\Processor Information(_Total)\% Performance Limit";
    private const string Performance = @"\Processor Information(_Total)\% Processor Performance";
    private const string Utility = @"\Processor Information(_Total)\% Processor Utility";

    private readonly IntPtr _query;
    private readonly IntPtr _limit, _performance, _utility;

    public ThrottleMonitor()
    {
        if (Native.PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) throw new InvalidOperationException("PdhOpenQuery failed");
        Native.PdhAddEnglishCounter(_query, Limit, IntPtr.Zero, out _limit);
        Native.PdhAddEnglishCounter(_query, Performance, IntPtr.Zero, out _performance);
        Native.PdhAddEnglishCounter(_query, Utility, IntPtr.Zero, out _utility);
        Native.PdhCollectQueryData(_query); // rate counters need a first sample
    }

    public ThrottleSample Sample()
    {
        Native.PdhCollectQueryData(_query);
        return new ThrottleSample(DateTime.UtcNow, Pdh.Value(_limit), Pdh.Value(_performance), Pdh.Value(_utility), Nvml.Available ? Nvml.Read() : []) { Battery = Platform.BatteryState.Read() };
    }

    public static ThrottleResult Summarize(IReadOnlyList<ThrottleSample> samples)
    {
        // Only samples where the processor was busy say something about throttling under load.
        var busy = samples.Where(s => s.CpuUtility is > 50).ToList();
        var limited = busy.Count(s => s.CpuPerformanceLimit is < 99.5);
        var reasons = new Dictionary<string, double>();
        var gpuSamples = samples.Where(s => s.Gpus.Count > 0).ToList();
        foreach (var reason in ThrottleReason.All)
        {
            var hits = gpuSamples.Count(s => s.Gpus.Any(g => Nvml.LimitingReasons(g.Reasons ?? 0).Contains(reason)));
            if (gpuSamples.Count > 0) reasons[reason] = (double)hits / gpuSamples.Count;
        }
        // Above half load and in one of the fast performance states (P0 to P2): the utilization only counts the time in which
        // something ran, so a video at idle clocks passes 50 % while the card saves power on its link and its clock.
        static bool Busy(Nvml.Sample g) => g is { UtilizationPct: > 50, PerformanceState: <= 2 };
        var busyGpus = samples.SelectMany(s => s.Gpus).Where(Busy).GroupBy(g => g.Name).Where(g => g.Count() >= ThrottleResult.MinGpuSamples).ToList();
        // Of several cards the busiest one is the one the game ran on.
        var main = busyGpus.MaxBy(g => g.Count())?.ToList();
        var battery = samples.Where(s => s.Battery is not null && (s.CpuUtility is > 50 || s.Gpus.Any(Busy))).ToList();
        return new ThrottleResult(
            DateTimeOffset.Now,
            samples.Count,
            busy.Count == 0 ? 0 : (double)limited / busy.Count,
            busy.Select(s => s.CpuPerformanceLimit).Where(v => v is not null).Min(),
            samples.Count == 0 ? 0 : (double)busy.Count / samples.Count,
            reasons,
            gpuSamples.SelectMany(s => s.Gpus).Select(g => (int?)g.TempC).Max())
        {
            GpuLinks = busyGpus.Where(g => g.Any(x => x.PcieGen is not null))
                .Select(g => new GpuLinkUnderLoad(g.Key, g.Max(x => (int?)x.PcieGen)!.Value, g.Max(x => (int?)x.PcieWidth), g.Max(x => (int?)x.PcieMaxGen))).ToList(),
            GpuPowerLimitW = Median(main?.Select(g => g.PowerLimitW)),
            GpuPowerW = main?.Average(g => g.PowerW),
            WeakSupplyShare = battery.Count < ThrottleResult.MinGpuSamples ? null : (double)battery.Count(s => s.Battery!.SupplyTooWeak) / battery.Count,
        };
    }

    /// <summary>A laptop lowers the limit for a moment and raises it again: the middle value is what the card ran with.</summary>
    private static double? Median(IEnumerable<double?>? values)
    {
        var known = values?.OfType<double>().Order().ToList();
        return known is { Count: > 0 } ? known[known.Count / 2] : null;
    }

    public void Dispose() => Native.PdhCloseQuery(_query);
}

public sealed record ProcessCpu(string Name, int Pid, double CpuShare, long WorkingSetBytes);

/// <summary>CPU use per process over a short window (F11, "background hogs"). Share = fraction of all logical processors.</summary>
public static class ProcessSampler
{
    public static async Task<IReadOnlyList<ProcessCpu>> SampleAsync(TimeSpan window, CancellationToken ct = default)
    {
        // A snapshot of 300 processes takes a moment while a scan runs: each process is read somewhere inside it, so the
        // window is measured from the middle of one snapshot to the middle of the next (from the end of the first, a
        // slow first snapshot would inflate every share).
        var start1 = Stopwatch.GetTimestamp();
        var first = Snapshot();
        var end1 = Stopwatch.GetTimestamp();
        await Task.Delay(window, ct);
        var start2 = Stopwatch.GetTimestamp();
        var second = Snapshot();
        var end2 = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(start1 + (end1 - start1) / 2, start2 + (end2 - start2) / 2).TotalMilliseconds * Environment.ProcessorCount;
        var own = Environment.ProcessId;
        var list = new List<ProcessCpu>();
        foreach (var (pid, (name, cpu, ws)) in second)
        {
            if (pid is 0 or 4 || pid == own || !first.TryGetValue(pid, out var before) || before.Name != name) continue;
            var share = (cpu - before.Cpu).TotalMilliseconds / elapsed;
            if (share > 0) list.Add(new ProcessCpu(name, pid, share, ws));
        }
        return list.OrderByDescending(p => p.CpuShare).ToList();
    }

    private static Dictionary<int, (string Name, TimeSpan Cpu, long WorkingSet)> Snapshot()
    {
        var map = new Dictionary<int, (string, TimeSpan, long)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    map[p.Id] = (p.ProcessName, p.TotalProcessorTime, p.WorkingSet64);
                }
                catch (Exception)
                {
                    // access denied (protected processes) or exited
                }
            }
        }
        return map;
    }
}
