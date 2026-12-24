using System.Globalization;
using System.Runtime.InteropServices;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tools;

/// <param name="Disk">The Windows disk number.</param>
/// <param name="Name">The drive letters on it ("C: D:"); empty when it has none.</param>
/// <param name="Busy">Percent of the time in which it had something to do.</param>
public sealed record DriveLoad(int Disk, string Name, double Busy)
{
    /// <summary>An instance of the PhysicalDisk counters: "0 C: D:", "1"; null for the sum of all.</summary>
    internal static DriveLoad? Parse(string instance, double idle)
    {
        var parts = instance.Split(' ', 2, StringSplitOptions.TrimEntries);
        return int.TryParse(parts[0], CultureInfo.InvariantCulture, out var disk) ? new DriveLoad(disk, parts.Length > 1 ? parts[1] : "", Math.Clamp(100 - idle, 0, 100)) : null;
    }
}

/// <summary>How busy the PC as a whole is at one moment. Memory in bytes.</summary>
public sealed record SystemLoad(double MemoryTotal, double MemoryAvailable, double Commit, double CommitLimit, IReadOnlyList<DriveLoad> Drives)
{
    /// <summary>"% Performance Limit" and "% Processor Utility" of all processors; null when Windows does not give them.</summary>
    public double? ProcessorLimit { get; init; }

    public double? ProcessorUse { get; init; }

    /// <summary>Windows' energy saver is on.</summary>
    public bool EnergySaver { get; init; }
}

public interface ISystemLoadSource : IDisposable
{
    SystemLoad Read();
}

/// <summary>Reads memory, drive and processor counters. The counters are rates: a value covers the time since the read before. Changes nothing.</summary>
public sealed class SystemLoadReader : ISystemLoadSource
{
    private readonly IntPtr _query, _idle, _limit, _use;

    public SystemLoadReader()
    {
        if (Native.PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) throw new InvalidOperationException("PdhOpenQuery failed");
        Add(@"\PhysicalDisk(*)\% Idle Time", out _idle);
        Add(@"\Processor Information(_Total)\% Performance Limit", out _limit);
        Add(@"\Processor Information(_Total)\% Processor Utility", out _use);
        Native.PdhCollectQueryData(_query); // rate counters need a first sample
    }

    private void Add(string path, out IntPtr counter)
    {
        var status = Native.PdhAddEnglishCounter(_query, path, IntPtr.Zero, out counter);
        if (status == 0) return;
        counter = IntPtr.Zero;
        Log.Warn("activity", $"{path} not available: 0x{status:X8}");
    }

    public SystemLoad Read()
    {
        Native.PdhCollectQueryData(_query);
        if (!Native.GetPerformanceInfo(out var memory, (uint)Marshal.SizeOf<Native.PERFORMANCE_INFORMATION>())) throw new System.ComponentModel.Win32Exception();
        double page = memory.PageSize;
        return new SystemLoad(memory.PhysicalTotal * page, memory.PhysicalAvailable * page, memory.CommitTotal * page, memory.CommitLimit * page,
            Pdh.Values(_idle).Select(v => DriveLoad.Parse(v.Instance, v.Value)).OfType<DriveLoad>().ToList())
        {
            ProcessorLimit = Pdh.Value(_limit),
            ProcessorUse = Pdh.Value(_use),
            EnergySaver = Native.GetSystemPowerStatus(out var power) && power.SystemStatusFlag == 1,
        };
    }

    public void Dispose() => Native.PdhCloseQuery(_query);
}

/// <summary>Formatted values of a PDH counter; invalid ones are left out.</summary>
internal static class Pdh
{
    public static double? Value(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return null;
        return Native.PdhGetFormattedCounterValue(counter, Native.PdhFmtDouble | Native.PdhFmtNoCap100, out _, out var v) == 0
            && v.CStatus is Native.PdhCstatusValidData or Native.PdhCstatusNewData ? v.Value : null;
    }

    /// <summary>Every instance of a counter with a wildcard.</summary>
    public static IReadOnlyList<(string Instance, double Value)> Values(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return [];
        const uint format = Native.PdhFmtDouble | Native.PdhFmtNoCap100;
        uint size = 0;
        if (Native.PdhGetFormattedCounterArray(counter, format, ref size, out _, IntPtr.Zero) != Native.PdhMoreData || size == 0) return [];
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (Native.PdhGetFormattedCounterArray(counter, format, ref size, out var count, buffer) != 0) return [];
            var list = new List<(string, double)>((int)count);
            for (var i = 0; i < count; i++)
            {
                var item = buffer + i * 24;
                if ((uint)Marshal.ReadInt32(item, 8) is not (Native.PdhCstatusValidData or Native.PdhCstatusNewData)) continue;
                if (Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) is { } name) list.Add((name, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
            }
            return list;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
