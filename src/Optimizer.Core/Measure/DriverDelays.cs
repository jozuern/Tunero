using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Optimizer.Core.Activity;

namespace Optimizer.Core.Measure;

/// <summary>The two kinds of driver work that hold up a processor.</summary>
public enum DriverCallKind
{
    /// <summary>A deferred procedure call: the longer part of a driver's work after an interrupt.</summary>
    Dpc,

    /// <summary>An interrupt service routine: a driver's first answer to its device.</summary>
    Isr,
}

/// <summary>One call as the kernel reports it when it ends, in ticks of the performance counter.</summary>
public readonly record struct DriverCall(DriverCallKind Kind, int Processor, long Start, long End, ulong Routine);

/// <summary>A file the kernel loaded and where: every routine address between belongs to it.</summary>
public sealed record KernelImage(ulong Base, ulong Size, string Path)
{
    /// <summary>Lowest address of the kernel's half of the memory on 64-bit Windows.</summary>
    private const ulong KernelSpace = 0xFFFF800000000000;

    public bool InKernel => Base >= KernelSpace;
}

/// <summary>What the event classes PerfInfo and Image carry, as Microsoft documents them (win32/etw/dpc, isr, image-load).</summary>
internal static class DriverCallPayload
{
    /// <summary>
    /// ThreadDPC 66, ISR 67, DPC 68 and TimerDPC 69 are documented. 50 is not: it is the interrupt of a device that signals by
    /// message, and Microsoft's TraceEvent library reads it as an ISR with the same fields (KernelTraceEventParser, PerfInfoISR).
    /// Passive interrupts (95) run in a thread and hold up nothing.
    /// </summary>
    public static DriverCall? Parse(ReadOnlySpan<byte> data, int opcode, bool pointer64, long time, int processor)
    {
        DriverCallKind? kind = opcode switch
        {
            66 or 68 or 69 => DriverCallKind.Dpc,
            67 or 50 => DriverCallKind.Isr,
            _ => null,
        };
        if (kind is null || !pointer64 || data.Length < 16) return null;
        return new DriverCall(kind.Value, processor, BinaryPrimitives.ReadInt64LittleEndian(data), time, BinaryPrimitives.ReadUInt64LittleEndian(data[8..]));
    }
}

internal static class KernelImagePayload
{
    private const int NameOffset = 56;

    /// <summary>Loaded (10), or in the list at the start (3) and the end (4) of the trace; null for an unload and for anything else.</summary>
    public static KernelImage? Parse(ReadOnlySpan<byte> data, int opcode, bool pointer64)
    {
        if (opcode is not (10 or 3 or 4) || !pointer64 || data.Length < NameOffset + 2) return null;
        var name = MemoryMarshal.Cast<byte, char>(data[NameOffset..]);
        var end = name.IndexOf('\0');
        return new KernelImage(BinaryPrimitives.ReadUInt64LittleEndian(data), BinaryPrimitives.ReadUInt64LittleEndian(data[8..]),
            new string(end < 0 ? name : name[..end]));
    }
}

/// <summary>A driver's file with what it says about itself.</summary>
/// <param name="Path">Where it is, as far as that can be told; empty for calls that belong to no file.</param>
/// <param name="Description">The file's own description; null when it has none or was not read.</param>
/// <param name="Vendor">The company the file names; null when it names none. Not checked against a signature.</param>
public sealed record DriverFile(string Name, string Path, string? Description, string? Vendor)
{
    public static readonly DriverFile Unknown = new("", "", null, null);

    /// <summary>The file with its version information; without it when the file cannot be read.</summary>
    public static DriverFile Read(string kernelPath)
    {
        var name = kernelPath[(kernelPath.LastIndexOf('\\') + 1)..];
        if (PathOf(kernelPath, Environment.GetFolderPath(Environment.SpecialFolder.Windows)) is not { } path) return new DriverFile(name, kernelPath, null, null);
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return new DriverFile(name, path, Text(info.FileDescription), Text(info.CompanyName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new DriverFile(name, path, null, null);
        }
    }

    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>The path a program can open for the one the kernel uses; null for a bare name.</summary>
    internal static string? PathOf(string kernel, string windows)
    {
        const string device = @"\Device\";
        if (kernel.StartsWith(@"\??\", StringComparison.Ordinal)) return kernel[4..];
        if (kernel.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) return System.IO.Path.Combine(windows, kernel[12..]);
        // "\Windows\..." has no drive, "\Device\HarddiskVolume3\Windows\..." names it by number: Windows' own folder either way.
        var folder = windows[System.IO.Path.GetPathRoot(windows)!.Length..];
        var rest = kernel;
        if (kernel.StartsWith(device, StringComparison.OrdinalIgnoreCase))
        {
            var slash = kernel.IndexOf('\\', device.Length);
            if (slash < 0) return null;
            rest = kernel[slash..];
        }
        if (rest.StartsWith($@"\{folder}\", StringComparison.OrdinalIgnoreCase)) return System.IO.Path.Combine(windows, rest[(folder.Length + 2)..]);
        return rest.Length < kernel.Length ? @"\\?\GLOBALROOT" + kernel : null;
    }
}

/// <param name="LongestUs">The longest single call, in microseconds.</param>
/// <param name="Over">Calls longer than Microsoft recommends (<see cref="DriverDelays.LimitUs"/>).</param>
public readonly record struct CallStats(int Count, double TotalUs, double LongestUs, int Over);

/// <summary>What one driver did. Times are its own: what an interrupt took in the middle of a call counts for that interrupt's driver.</summary>
public sealed record DriverDelay(DriverFile File, CallStats Dpc, CallStats Isr, double ShareOfProcessorTime)
{
    public double TotalUs => Dpc.TotalUs + Isr.TotalUs;
    public CallStats Of(DriverCallKind kind) => kind == DriverCallKind.Dpc ? Dpc : Isr;

    /// <summary>Whether a call took too long, and the longest of those; without one, the longest call of all.</summary>
    internal (bool TooLong, double LongestUs) Worst =>
        Dpc.Over + Isr.Over == 0 ? (false, Math.Max(Dpc.LongestUs, Isr.LongestUs))
        : (true, Math.Max(Dpc.Over > 0 ? Dpc.LongestUs : 0, Isr.Over > 0 ? Isr.LongestUs : 0));
}

/// <summary>What can be said about a measurement. Only the first two come with numbers.</summary>
public enum DriverDelayVerdict
{
    WithinGuidance,
    SomeLonger,

    /// <summary>Windows could not record everything: every sum would be too low, and the longest call may be missing.</summary>
    EventsLost,

    /// <summary>The recording ended early or was not read to its end.</summary>
    Interrupted,

    /// <summary>Times that cannot be right, or no list of the drivers.</summary>
    Unreadable,
    NothingRecorded,
}

/// <param name="Interrupted">The trace stopped on its own or was not read to its end.</param>
/// <param name="ReadTime">Processor time Tunero used to read the events.</param>
public sealed record DriverDelayRun(TimeSpan Measured, int Processors, TraceLoss Loss, bool Interrupted, TimeSpan ReadTime);

/// <param name="Drivers">The one that took the most time first; empty when the verdict allows no numbers.</param>
/// <param name="Unassigned">Calls whose address belongs to no file Windows named; null when there are none.</param>
/// <param name="Longest">The longest of the calls over the limit, or of all when none is.</param>
public sealed record DriverDelayResult(
    DriverDelayRun Run, DriverDelayVerdict Verdict, IReadOnlyList<DriverDelay> Drivers, DriverDelay? Unassigned,
    (DriverDelay Driver, DriverCallKind Kind)? Longest, int Calls, int LongCalls);

public static class DriverDelays
{
    /// <summary>"Microsoft recommends that DPCs should not run longer than 100 microseconds and ISRs should not run longer than 25 microseconds."</summary>
    public const string LimitSource = "https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/example-15--measuring-dpc-isr-time";

    public const int DpcLimitUs = 100, IsrLimitUs = 25;

    public static int LimitUs(DriverCallKind kind) => kind == DriverCallKind.Dpc ? DpcLimitUs : IsrLimitUs;
}

/// <summary>
/// Adds up the kernel's events while they arrive (tens of thousands a second are normal, so nothing is kept per call) and
/// puts the routines down to their drivers at the end, when every file is known. Not for several threads at once.
/// </summary>
internal sealed class DriverDelayCollector(long frequency)
{
    /// <summary>
    /// Finished calls remembered per processor to find those inside a later one. Only a call with more interrupts in it than
    /// half of that would be given too much time of its own.
    /// </summary>
    private const int Remembered = 4096;

    private struct Totals
    {
        public int Count, Over;
        public long Ticks, Longest;
    }

    private readonly Dictionary<(ulong Routine, DriverCallKind Kind), Totals> _routines = [];
    private readonly Dictionary<int, List<(long Start, long End)>> _finished = [];
    private readonly Dictionary<ulong, KernelImage> _images = [];

    public int Calls { get; private set; }

    /// <summary>Calls whose times cannot be right.</summary>
    public int Unreadable { get; private set; }

    public int Images => _images.Count;

    public void Add(KernelImage image)
    {
        // The last one at an address counts: a driver can be unloaded and another one take its place.
        if (image.InKernel) _images[image.Base] = image;
    }

    public void Add(in DriverCall call)
    {
        // Longer than the longest measurement: the two times are not from the same clock.
        if (call.Start <= 0 || call.End < call.Start || call.End - call.Start > DriverDelayMeasurement.MaxSeconds * frequency)
        {
            Unreadable++;
            return;
        }
        Calls++;
        var own = call.End - call.Start - Inside(call);
        ref var t = ref CollectionsMarshal.GetValueRefOrAddDefault(_routines, (call.Routine, call.Kind), out _);
        t.Count++;
        t.Ticks += own;
        t.Longest = Math.Max(t.Longest, own);
        if (Microseconds(own) > DriverDelays.LimitUs(call.Kind)) t.Over++;
    }

    /// <summary>
    /// Time of the calls that broke into this one on its processor. The kernel reports a call when it ends, so they came
    /// before it; each of them already holds what broke into itself.
    /// </summary>
    private long Inside(in DriverCall call)
    {
        ref var finished = ref CollectionsMarshal.GetValueRefOrAddDefault(_finished, call.Processor, out _);
        finished ??= new List<(long, long)>(Remembered);
        long inside = 0;
        while (finished.Count > 0 && finished[^1] is var last && last.Start >= call.Start && last.End <= call.End)
        {
            inside += last.End - last.Start;
            finished.RemoveAt(finished.Count - 1);
        }
        if (finished.Count == Remembered) finished.RemoveRange(0, Remembered / 2);
        finished.Add((call.Start, call.End));
        return inside;
    }

    private double Microseconds(long ticks) => ticks * 1e6 / frequency;

    /// <param name="read">The file for a path of the kernel; asked once per driver that has calls.</param>
    public DriverDelayResult Build(DriverDelayRun run, Func<string, DriverFile> read)
    {
        // Without a whole recording nothing below may be read: the trace's thread can still be adding.
        DriverDelayVerdict? none =
            run.Loss.Any ? DriverDelayVerdict.EventsLost
            : run.Interrupted ? DriverDelayVerdict.Interrupted
            : Unreadable > 0 || (Calls > 0 && _images.Count == 0) ? DriverDelayVerdict.Unreadable
            : Calls == 0 ? DriverDelayVerdict.NothingRecorded
            : null;
        if (none is { } verdict) return new DriverDelayResult(run, verdict, [], null, null, Calls, 0);

        var images = _images.Values.OrderBy(i => i.Base).ToArray();
        var bases = Array.ConvertAll(images, i => i.Base);
        var processorTime = run.Measured.TotalMicroseconds * run.Processors;
        var rows = _routines
            .GroupBy(r => ImageOf(r.Key.Routine, images, bases)?.Path)
            .Select(g =>
            {
                var (dpc, isr) = (Sum(g, DriverCallKind.Dpc), Sum(g, DriverCallKind.Isr));
                return (Known: g.Key is not null, Row: new DriverDelay(g.Key is null ? DriverFile.Unknown : read(g.Key), dpc, isr,
                    processorTime > 0 ? (dpc.TotalUs + isr.TotalUs) / processorTime : 0));
            })
            .OrderByDescending(r => r.Row.Worst)
            .ThenByDescending(r => r.Row.TotalUs)
            .ToList();
        var over = rows.Sum(r => r.Row.Dpc.Over + r.Row.Isr.Over);
        var longest = rows
            .SelectMany(r => new[] { (Driver: r.Row, Kind: DriverCallKind.Dpc), (Driver: r.Row, Kind: DriverCallKind.Isr) })
            .Where(c => over == 0 || c.Driver.Of(c.Kind).Over > 0)
            .MaxBy(c => c.Driver.Of(c.Kind).LongestUs);
        return new DriverDelayResult(run, over > 0 ? DriverDelayVerdict.SomeLonger : DriverDelayVerdict.WithinGuidance,
            [.. rows.Where(r => r.Known).Select(r => r.Row)], rows.FirstOrDefault(r => !r.Known).Row, longest, Calls, over);
    }

    private static KernelImage? ImageOf(ulong routine, KernelImage[] images, ulong[] bases)
    {
        var i = Array.BinarySearch(bases, routine);
        if (i < 0) i = ~i - 1;
        return i >= 0 && routine - images[i].Base < images[i].Size ? images[i] : null;
    }

    private CallStats Sum(IEnumerable<KeyValuePair<(ulong Routine, DriverCallKind Kind), Totals>> routines, DriverCallKind kind)
    {
        var (count, over, ticks, longest) = (0, 0, 0L, 0L);
        foreach (var (key, t) in routines)
        {
            if (key.Kind != kind) continue;
            (count, over, ticks, longest) = (count + t.Count, over + t.Over, ticks + t.Ticks, Math.Max(longest, t.Longest));
        }
        return new CallStats(count, Microseconds(ticks), Microseconds(longest), over);
    }
}
