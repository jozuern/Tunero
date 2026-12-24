using System.Text;
using Optimizer.Core.Catalog;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Whether the firmware offers Windows an IOMMU. The firmware lists its IOMMUs in an ACPI table, DMAR on Intel and IVRS on
/// AMD; without the table Windows has none to use, whatever the BIOS menu calls the setting.
/// </summary>
public static class IommuProbe
{
    /// <summary>The signatures of the ACPI tables ("FACP", "IVRS"); null when Windows does not list them.</summary>
    public static IReadOnlyList<string>? AcpiTables()
    {
        var size = Native.EnumSystemFirmwareTables(Native.FirmwareAcpi, null, 0);
        if (size == 0) return null;
        var buffer = new byte[size];
        var written = Native.EnumSystemFirmwareTables(Native.FirmwareAcpi, buffer, size);
        return written == 0 || written > size ? null : Signatures(buffer);
    }

    internal static IReadOnlyList<string> Signatures(ReadOnlySpan<byte> list)
    {
        var names = new List<string>();
        for (var i = 0; i + 4 <= list.Length; i += 4) names.Add(Encoding.ASCII.GetString(list.Slice(i, 4)));
        return names;
    }

    /// <param name="dmaProtection">Windows itself reports DMA protection (Win32_DeviceGuard), which needs a running IOMMU.</param>
    /// <param name="tables">Null when they could not be read: only a list that was read can show that the table is missing.</param>
    public static TriState Judge(bool dmaProtection, IReadOnlyList<string>? tables, CpuInfo? cpu, SystemInfo? system)
    {
        // The guest of a virtual machine sees the tables of the virtual firmware, not those of the PC.
        if (system is null || system.IsVirtualMachine) return TriState.Unknown;
        if (dmaProtection) return TriState.Yes;
        if (tables is null || tables.Count == 0) return TriState.Unknown;
        if (tables.Any(t => t is "DMAR" or "IVRS")) return TriState.Yes;
        return HasIommu(cpu) ? TriState.No : TriState.Unknown;
    }

    /// <summary>
    /// Processors known to have one: every Ryzen (AMD-Vi), and Intel Core from the 8th generation on and Core Ultra (VT-d).
    /// For others a missing table could also mean that there is nothing to switch on.
    /// </summary>
    internal static bool HasIommu(CpuInfo? cpu) => cpu?.Vendor switch
    {
        Vendor.Amd => cpu.Family >= 0x17,
        Vendor.Intel => RegexCache.Get(@"\bi[3579]-(?:[89]\d{3}|1\d{3,4})|\bCore(?:\(TM\))?\s+(?:Ultra\b|[3579]\s)").IsMatch(cpu.Name),
        _ => false,
    };
}
