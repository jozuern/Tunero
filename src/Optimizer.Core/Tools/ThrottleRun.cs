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

    /// <summary>The time that has passed, also while the PC sleeps; tests pass their own.</summary>
    public Func<TimeSpan> Clock { get; init; } = SinceNow();

    private static Func<TimeSpan> SinceNow()
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        return () => System.Diagnostics.Stopwatch.GetElapsedTime(start);
    }

    /// <summary>No reading takes this long: the PC slept, and the processor cooled down meanwhile.</summary>
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a load may run when nobody ends it: longer than any check (five minutes), so that the readings never go on
    /// beyond their load, and short enough that it cannot stay on.
    /// </summary>
    public static readonly TimeSpan LongestLoad = TimeSpan.FromMinutes(6);

    /// <summary>A temperature that takes longer than this is not waited for, nor asked for again.</summary>
    public TimeSpan HeatTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>At the limit in this many readings in a row: one alone can be the first moment of a load.</summary>
    public const int LimitReadings = 2;

    /// <summary>The seconds at the start and at the end whose average speed is compared.</summary>
    public const int SpeedSeconds = 10;

    public async Task<ThrottleResult> RunAsync(int seconds, IProgress<ThrottleProgress>? progress, CancellationToken ct)
    {
        var samples = new List<ThrottleSample>();
        var heats = new List<ProcessorHeat>();
        int atLimit = 0;
        bool stoppedAtLimit = false, heatStuck = false, slept = false;
        // The time decides when the check is over, not the number of readings: one can take longer than its second.
        TimeSpan passed = TimeSpan.Zero, last = Clock();
        int Seconds() => Math.Max(samples.Count, (int)Math.Round(passed.TotalSeconds));
        void CountTime()
        {
            var now = Clock();
            var took = now - last;
            last = now;
            if (took <= LongestReading) passed += took;
            else if (LoadProcessor is not null) slept = true;
        }
        async Task<ProcessorHeat?> HeatAsync()
        {
            if (ReadHeat is null) return null;
            try
            {
                return await ReadHeat().WaitAsync(HeatTimeout, ct);
            }
            catch (TimeoutException)
            {
                heatStuck = true;
                Logging.Log.Warn("throttle", $"no temperature within {HeatTimeout.TotalSeconds:0} s: the check goes on without it");
                return null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return null;
            }
        }
        var load = LoadProcessor?.Invoke();
        try
        {
            while (Seconds() < seconds && !stoppedAtLimit && !slept && !ct.IsCancellationRequested)
            {
                try
                {
                    await Wait(TimeSpan.FromSeconds(1), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                CountTime();
                if (slept) break;
                var sample = sampler.Sample();
                samples.Add(sample);
                // Every other second: reading every sensor of the PC takes longer than the counters.
                var heat = samples.Count % 2 == 0 && !heatStuck ? await HeatAsync() : null;
                if (heat is not null)
                {
                    heats.Add(heat);
                    atLimit = heat.AtLimit ? atLimit + 1 : 0;
                    stoppedAtLimit = load is not null && atLimit >= LimitReadings;
                }
                CountTime();
                progress?.Report(new ThrottleProgress(Seconds(), sample, heat ?? heats.LastOrDefault()));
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
            StoppedEarly = !stoppedAtLimit && Seconds() < seconds,
            Seconds = Seconds(),
            CpuSpeedStart = load is null ? null : Speed(samples.Take(SpeedSeconds), samples.Count),
            CpuSpeedEnd = load is null ? null : Speed(samples.TakeLast(SpeedSeconds), samples.Count),
        };
    }

    /// <summary>Null when start and end would share seconds.</summary>
    private static double? Speed(IEnumerable<ThrottleSample> samples, int count) =>
        count < 2 * SpeedSeconds ? null : samples.Average(s => s.CpuPerformance);
}
