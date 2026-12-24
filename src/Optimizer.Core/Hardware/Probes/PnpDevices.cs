using System.Text;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>The device manager's list and properties (cfgmgr32), as Device Manager shows them. Read only.</summary>
internal static class PnpDevices
{
    // DEVPKEY_Device_* (devpkey.h): one group of properties with these ids.
    private static readonly Guid DeviceProperties = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private static readonly Guid InstallProperties = new("83da6326-97a6-4088-9453-a1923f573b29");
    internal const uint PidDescription = 2, PidHardwareIds = 3, PidCompatibleIds = 4, PidClassGuid = 10, PidDriver = 11, PidManufacturer = 13, PidFriendlyName = 14, PidBusNumber = 23, PidAddress = 30;
    private static readonly Guid BusReportedProperties = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2");
    private const uint PidInstallDate = 100;

    private const uint TypeUInt32 = 0x07, TypeGuid = 0x0D, TypeFiletime = 0x10, TypeString = 0x12, TypeStringList = 0x2012;
    private const uint CrBufferSmall = 0x1A;

    /// <summary>Instance ids of the devices that are present now, of one setup class or all. Empty when there is none or the list cannot be read.</summary>
    public static IReadOnlyList<string> Present(Guid? setupClass = null) => TryPresent(setupClass) ?? [];

    /// <summary>The same; null when the device manager does not answer.</summary>
    public static IReadOnlyList<string>? TryPresent(Guid? setupClass = null)
    {
        var filter = setupClass?.ToString("B");
        var flags = filter is null ? Native.CmGetIdListFilterPresent : Native.CmGetIdListFilterClassPresent;
        // The list can grow between the two calls (a device plugged in): ask again with the new size.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (Native.CM_Get_Device_ID_List_SizeW(out var length, filter, flags) != Native.CrSuccess) return null;
            if (length == 0) return [];
            var buffer = new char[length];
            var cr = Native.CM_Get_Device_ID_ListW(filter, buffer, length, flags);
            if (cr == Native.CrSuccess) return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (cr != CrBufferSmall) return null;
        }
        return null;
    }

    public static string? Text(uint dev, uint pid) => Text(dev, DeviceProperties, pid);

    public static string? Text(uint dev, Guid fmtid, uint pid) => Read(dev, fmtid, pid, TypeString) is { } data ? NullIfEmpty(Encoding.Unicode.GetString(data).TrimEnd('\0')) : null;

    public static IReadOnlyList<string> Texts(uint dev, uint pid) =>
        Read(dev, DeviceProperties, pid, TypeStringList) is { } data ? Encoding.Unicode.GetString(data).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];

    public static uint? Number(uint dev, uint pid) => Read(dev, DeviceProperties, pid, TypeUInt32) is { Length: >= 4 } data ? BitConverter.ToUInt32(data) : null;

    public static Guid? ClassGuid(uint dev) => Read(dev, DeviceProperties, PidClassGuid, TypeGuid) is { Length: 16 } data ? new Guid(data) : null;

    /// <summary>When the driver in use was installed (UTC).</summary>
    public static DateTime? DriverInstalled(uint dev) =>
        Read(dev, InstallProperties, PidInstallDate, TypeFiletime) is { Length: 8 } data && BitConverter.ToInt64(data) is > 0 and var ticks ? DateTime.FromFileTimeUtc(ticks) : null;

    /// <summary>The name Device Manager shows: the device's own, else its description; null for a device nobody named.</summary>
    public static string? Name(uint dev) => Text(dev, PidFriendlyName) ?? Text(dev, PidDescription);

    /// <summary>DEVPKEY_Device_BusReportedDeviceDesc: the name the device gives itself on the bus; Windows' own is often a general one.</summary>
    public static string? BusReportedName(uint dev) => Text(dev, BusReportedProperties, 4);

    /// <summary>The code Device Manager shows for the device ("Code 28"); 0 for one that works. Null: it was removed meanwhile.</summary>
    public static int? ProblemCode(uint dev) =>
        Native.CM_Get_DevNode_Status(out var status, out var problem, dev, 0) != Native.CrSuccess ? null
        : (status & Native.DnHasProblem) != 0 ? (int)problem : 0;

    public static IEnumerable<uint> Children(uint dev)
    {
        if (Native.CM_Get_Child(out var child, dev, 0) != Native.CrSuccess) yield break;
        // The limit only guards against a list that never ends.
        for (var i = 0; i < 64; i++)
        {
            yield return child;
            if (Native.CM_Get_Sibling(out child, child, 0) != Native.CrSuccess) yield break;
        }
    }

    private static byte[]? Read(uint dev, Guid fmtid, uint pid, uint expected)
    {
        var key = new Native.DEVPROPKEY { fmtid = fmtid, pid = pid };
        uint size = 0;
        Native.CM_Get_DevNode_PropertyW(dev, ref key, out _, null, ref size, 0);
        if (size == 0) return null;
        var buffer = new byte[size];
        if (Native.CM_Get_DevNode_PropertyW(dev, ref key, out var type, buffer, ref size, 0) != Native.CrSuccess || type != expected) return null;
        return size == buffer.Length ? buffer : buffer[..(int)size];
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
