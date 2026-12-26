using System.Diagnostics;
using System.Globalization;
using System.Text;
using Optimizer.Core.Activity;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Measure;

/// <summary>Why no measurement could start; each has its sentence (<see cref="DriverDelayText.Failure"/>).</summary>
public enum DriverDelayFailure { NotElevated, Denied, Busy, Failed }

public sealed class DriverDelayException(DriverDelayFailure failure) : Exception(failure.ToString())
{
    public DriverDelayFailure Failure { get; } = failure;
}

/// <summary>
/// Records for a while which drivers' routines run on the processors and how long. Read only: a trace session of Windows'
/// own events, no driver and no service. It ends with the measurement; one that a crash left running is stopped at the
/// next start of the app and before the next measurement.
/// </summary>
public static class DriverDelayMeasurement
{
    public const int MinSeconds = 10, MaxSeconds = 60;
    public const string SessionName = "Tunero driver delays";

    private static readonly Guid SessionGuid = new("8c0b9d3e-61f4-4f0a-b7d5-2a9e4c7f1b36");

    /// <summary>How long the events still in the buffers may take to be read after the end.</summary>
    private static readonly TimeSpan ReadRest = TimeSpan.FromSeconds(10);

    private static int _running;

    /// <param name="progress">How much of the time has passed, about twice a second.</param>
    /// <exception cref="DriverDelayException">The measurement could not start.</exception>
    /// <exception cref="OperationCanceledException">Stopped by the caller; the session has ended.</exception>
    public static async Task<DriverDelayResult> RunAsync(TimeSpan duration, IProgress<TimeSpan>? progress = null, CancellationToken ct = default) =>
        (await RunWithDetailsAsync(duration, progress, ct)).Result;

    /// <summary>The same with what the trace delivered, for checking the measurement itself (--driver-delays).</summary>
    public static async Task<(DriverDelayResult Result, string Details)> RunWithDetailsAsync(TimeSpan duration, IProgress<TimeSpan>? progress = null, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.FromSeconds(MinSeconds));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(duration, TimeSpan.FromSeconds(MaxSeconds));
        if (!DataPaths.ProcessIsElevated) throw new DriverDelayException(DriverDelayFailure.NotElevated);
        // A second one would stop the first: they share the session's name.
        if (Interlocked.Exchange(ref _running, 1) != 0) throw new InvalidOperationException("a measurement is running");
        try
        {
            return await Task.Run(() => MeasureAsync(duration, progress, ct), ct);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    /// <summary>Ends trace sessions of this app whose process is gone. Needs administrator rights.</summary>
    public static void StopLeftovers() => KernelTraceSession.StopLeftovers();

    private static async Task<(DriverDelayResult, string)> MeasureAsync(TimeSpan duration, IProgress<TimeSpan>? progress, CancellationToken ct)
    {
        var processors = Environment.ProcessorCount;
        var reader = new Reader();
        var settings = new KernelTraceSettings(SessionName, SessionGuid, Etw.EventTraceFlagDpc | Etw.EventTraceFlagInterrupt | Etw.EventTraceFlagImageLoad)
        {
            // Every processor fills buffers of its own. The spare 16 MB are for the list of all loaded files, programs' too,
            // which Windows writes at the start before anybody can read: about 15 KB per process (seen 2026-12).
            BufferKb = 128,
            MinBuffers = (uint)(2 * processors + 128),
            MaxBuffers = (uint)(4 * processors + 384),
            CounterTime = true,
        };
        KernelTraceSession session;
        try
        {
            session = KernelTraceSession.Start(settings, reader.OnEvent);
        }
        catch (KernelTraceException ex)
        {
            throw new DriverDelayException(ex.Failure switch
            {
                KernelTraceFailure.Denied => DriverDelayFailure.Denied,
                KernelTraceFailure.Busy => DriverDelayFailure.Busy,
                _ => DriverDelayFailure.Failed,
            });
        }
        // Windows keeps a session when its program ends, so closing the app in the middle has to stop it.
        EventHandler exit = (_, _) => session.Dispose();
        AppDomain.CurrentDomain.ProcessExit += exit;
        try
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < duration && !session.Ended)
            {
                progress?.Report(clock.Elapsed);
                var left = duration - clock.Elapsed;
                if (left > TimeSpan.Zero) await Task.Delay(left < TimeSpan.FromMilliseconds(500) ? left : TimeSpan.FromMilliseconds(500), ct);
            }
            var measured = clock.Elapsed;
            var end = session.Finish(ReadRest);
            var loss = end.Loss with { Events = end.Loss.Events + reader.LostNotes };
            var result = reader.Collector.Build(new DriverDelayRun(measured, processors, loss, !end.Complete, end.ReadTime), DriverFile.Read);
            // While the trace's thread still reads, nothing of the reader may be looked at.
            return (result, end.Read ? string.Create(CultureInfo.InvariantCulture, $"Lost events: {loss.Events}, lost buffers: {loss.Buffers}, ended early: {!end.Complete}\n") + reader.Details() : "");
        }
        finally
        {
            AppDomain.CurrentDomain.ProcessExit -= exit;
            session.Dispose();
        }
    }

    /// <summary>Sorts the events on the trace's thread and remembers what a check of the measurement needs.</summary>
    private sealed class Reader
    {
        private const int Samples = 6;
        private readonly Dictionary<(Guid Provider, int Opcode), int> _kinds = [];
        private readonly List<string> _first = [];
        private int _noAddress;

        public DriverDelayCollector Collector { get; } = new(Stopwatch.Frequency);

        /// <summary>Windows' own notes in the stream that events are missing (RT_LostEvent).</summary>
        public uint LostNotes { get; private set; }

        public void OnEvent(in KernelTraceEvent e)
        {
            System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_kinds, (e.Provider, e.Opcode), out _)++;
            if (e.Provider == Etw.PerfInfoGuid)
            {
                if (DriverCallPayload.Parse(e.Data, e.Opcode, e.Pointer64, e.Time, e.Processor) is not { } call) return;
                Collector.Add(call);
                if (call.Routine == 0) _noAddress++;
                if (_first.Count < Samples)
                    _first.Add(string.Create(CultureInfo.InvariantCulture, $"opcode {e.Opcode}, processor {call.Processor}, {e.Data.Length} bytes, start {call.Start}, end {call.End}, routine 0x{call.Routine:X}"));
            }
            else if (e.Provider == Etw.ImageGuid)
            {
                if (KernelImagePayload.Parse(e.Data, e.Opcode, e.Pointer64) is { } image) Collector.Add(image);
            }
            else if (e.Provider == Etw.LostEventGuid && e.Opcode is 32 or 33 or 34) LostNotes++;
        }

        public string Details()
        {
            var text = new StringBuilder();
            text.AppendLine(CultureInfo.InvariantCulture, $"Clock: {Stopwatch.Frequency} ticks per second");
            text.AppendLine(CultureInfo.InvariantCulture, $"Kernel files: {Collector.Images}, calls without an address: {_noAddress}, calls with impossible times: {Collector.Unreadable}");
            foreach (var ((provider, opcode), count) in _kinds.OrderBy(k => k.Key.Provider).ThenBy(k => k.Key.Opcode))
                text.AppendLine(CultureInfo.InvariantCulture, $"Events {(provider == Etw.PerfInfoGuid ? "PerfInfo" : provider == Etw.ImageGuid ? "Image" : provider)} {opcode}: {count}");
            foreach (var line in _first) text.AppendLine(line);
            return text.ToString();
        }
    }
}
