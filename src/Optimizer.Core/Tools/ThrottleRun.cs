namespace Optimizer.Core.Tools;

/// <summary>Reads one sample of the processor's and the graphics card's limits.</summary>
public interface IThrottleSampler : IDisposable
{
    ThrottleSample Sample();
}

/// <summary>The processor's temperature during a cooling test.</summary>
/// <param name="MaxC">The hottest of its sensors.</param>
/// <param name="LimitDistanceC">How far its hottest core is below the limit temperature; only Intel processors report it.</param>
public sealed record ProcessorHeat(double MaxC, double? LimitDistanceC)
{
    /// <summary>Where the load ends when the processor does not say where its limit is. Tunero's own line, not the processor's.</summary>
    public const double UnknownLimitC = 95;

    /// <summary>The sensors count in whole degrees, and a processor that holds itself at its limit moves by one around it.</summary>
    public bool AtLimit => LimitDistanceC is { } distance ? distance <= 1 : MaxC >= UnknownLimitC;

    /// <summary>From one reading of the sensor library; null when it has no temperature of the processor (no PawnIO driver).</summary>
    public static ProcessorHeat? From(IEnumerable<SensorReading> readings)
    {
        var all = readings.Where(r => r is { HardwareType: "Cpu", Type: "Temperature", Value: not null }).ToList();
        static bool IsDistance(SensorReading r) => r.Sensor.Contains("Distance", StringComparison.OrdinalIgnoreCase);
        var measured = all.Where(r => !IsDistance(r) && r.Value > 0).Select(r => (double)r.Value!.Value).ToList();
        if (measured.Count == 0) return null;
        return new ProcessorHeat(measured.Max(), all.Where(IsDistance).Select(r => (double?)r.Value).Min());
    }
}

/// <param name="Seconds">Seconds measured so far.</param>
public sealed record ThrottleProgress(int Seconds, ThrottleSample Sample, ProcessorHeat? Heat);

/// <summary>
/// One throttle check: a sample per second until the time is up or it is stopped, which keeps what was measured. With a load
/// of Tunero's own (<see cref="LoadProcessor"/>) it is a cooling test and ends by itself at the processor's limit temperature.
/// </summary>
public sealed class ThrottleRun(IThrottleSampler sampler)
{
    /// <summary>Starts the load and ends it when disposed; null: a game does the work.</summary>
    public Func<IDisposable>? LoadProcessor { get; init; }

    /// <summary>The processor's temperature now; null when it cannot be read.</summary>
    public Func<Task<ProcessorHeat?>>? ReadHeat { get; init; }

    /// <summary>Tests pass their own, which does not wait.</summary>
    public Func<TimeSpan, CancellationToken, Task> Wait { get; init; } = Task.Delay;

    /// <summary>At the limit in this many readings in a row: one alone can be the first moment of a load.</summary>
    public const int LimitReadings = 2;

    /// <summary>The seconds at the start and at the end whose average speed is compared.</summary>
    public const int SpeedSeconds = 10;

    public async Task<ThrottleResult> RunAsync(int seconds, IProgress<ThrottleProgress>? progress, CancellationToken ct)
    {
        var samples = new List<ThrottleSample>();
        var heats = new List<ProcessorHeat>();
        int atLimit = 0;
        var stoppedAtLimit = false;
        var load = LoadProcessor?.Invoke();
        try
        {
            while (samples.Count < seconds && !stoppedAtLimit && !ct.IsCancellationRequested)
            {
                try
                {
                    await Wait(TimeSpan.FromSeconds(1), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                var sample = sampler.Sample();
                samples.Add(sample);
                // Every other second: reading every sensor of the PC takes longer than the counters.
                var heat = ReadHeat is not null && samples.Count % 2 == 0 ? await ReadHeat() : null;
                if (heat is not null)
                {
                    heats.Add(heat);
                    atLimit = heat.AtLimit ? atLimit + 1 : 0;
                    stoppedAtLimit = load is not null && atLimit >= LimitReadings;
                }
                progress?.Report(new ThrottleProgress(samples.Count, sample, heat ?? heats.LastOrDefault()));
            }
        }
        finally
        {
            load?.Dispose();
        }
        return ThrottleMonitor.Summarize(samples) with
        {
            OwnLoad = load is not null,
            CpuMaxTempC = heats.Count == 0 ? null : heats.Max(h => h.MaxC),
            CpuLimitDistanceC = heats.Min(h => h.LimitDistanceC),
            StoppedAtLimit = stoppedAtLimit,
            CpuSpeedStart = load is null ? null : Speed(samples.Take(SpeedSeconds), samples.Count),
            CpuSpeedEnd = load is null ? null : Speed(samples.TakeLast(SpeedSeconds), samples.Count),
        };
    }

    /// <summary>Null when start and end would share seconds.</summary>
    private static double? Speed(IEnumerable<ThrottleSample> samples, int count) =>
        count < 2 * SpeedSeconds ? null : samples.Average(s => s.CpuPerformance);
}
