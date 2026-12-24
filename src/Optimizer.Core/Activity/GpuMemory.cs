using System.Globalization;
using System.Text.RegularExpressions;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Activity;

/// <summary>What all programs together use of one graphics adapter's own memory, in bytes.</summary>
/// <param name="Luid">As in <see cref="GpuAdapter.Luid"/>.</param>
public sealed record GpuMemoryUse(long Luid, double Dedicated)
{
    /// <summary>An instance of the "GPU Adapter Memory" counters: "luid_0x00000000_0x0000C2F5_phys_0"; null for another name.</summary>
    internal static GpuMemoryUse? Parse(string instance, double bytes) => GpuMemoryReader.Instance().Match(instance) is not { Success: true } m ? null
        : new GpuMemoryUse((long)uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) << 32
            | uint.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture), bytes);
}

/// <summary>
/// Reads "\GPU Adapter Memory(*)\Dedicated Usage", the source of Task Manager's graph of the graphics memory. One value per
/// adapter, so it costs next to nothing beside the per process counters. Only reads.
/// </summary>
public sealed partial class GpuMemoryReader : IDisposable
{
    [GeneratedRegex("^luid_0x([0-9A-Fa-f]{1,8})_0x([0-9A-Fa-f]{1,8})_phys_[0-9]+$")]
    internal static partial Regex Instance();

    private readonly IntPtr _query, _counter;

    private GpuMemoryReader(IntPtr query, IntPtr counter) => (_query, _counter) = (query, counter);

    /// <summary>Null when Windows has no such counters (old drivers, some remote sessions); logged.</summary>
    public static GpuMemoryReader? TryOpen()
    {
        if (Native.PdhOpenQuery(null, IntPtr.Zero, out var query) != 0) return null;
        var status = Native.PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out var counter);
        if (status == 0) return new GpuMemoryReader(query, counter);
        Native.PdhCloseQuery(query);
        Log.Warn("activity", $"GPU Adapter Memory counters not available: 0x{status:X8}");
        return null;
    }

    public IReadOnlyList<GpuMemoryUse> Read()
    {
        if (Native.PdhCollectQueryData(_query) != 0) return [];
        // A card linked to another one has a part per card: together they are the adapter's.
        return [.. Pdh.Values(_counter).Select(v => GpuMemoryUse.Parse(v.Instance, v.Value)).OfType<GpuMemoryUse>()
            .GroupBy(u => u.Luid).Select(g => new GpuMemoryUse(g.Key, g.Sum(u => u.Dedicated)))];
    }

    public void Dispose() => Native.PdhCloseQuery(_query);
}
