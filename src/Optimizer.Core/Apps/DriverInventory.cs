using Optimizer.Core.Interop;

namespace Optimizer.Core.Apps;

public sealed record DriverRow(string Device, string Class, string? Provider, string? Manufacturer, string? Version, DateTime? Date, string? Inf, string DeviceId)
{
    public int? AgeDays(DateTime today) => Date is { } d && !DriverInventory.IsPlaceholderDate(d) ? (int)(today - d.Date).TotalDays : null;
}

/// <summary>
/// Drivers that matter for gaming (graphics, network, audio, storage controllers, Bluetooth, chipset packages) with
/// their age and where to update them. Read-only; the app never installs drivers itself.
/// <para>
/// Read from the device manager (cfgmgr32, the properties Device Manager shows) and not from WMI's Win32_PnPSignedDriver:
/// that query took more than a second (it reads every device's driver before filtering), and on the test PC it reported
/// day and month swapped for driver dates up to the 12th (11 August for a driver Device Manager dates 8 November).
/// </para>
/// </summary>
public static class DriverInventory
{
    private static readonly (string Name, Guid Guid)[] Classes =
    [
        ("DISPLAY", new("4d36e968-e325-11ce-bfc1-08002be10318")),
        ("NET", new("4d36e972-e325-11ce-bfc1-08002be10318")),
        ("MEDIA", new("4d36e96c-e325-11ce-bfc1-08002be10318")),
        ("SCSIADAPTER", new("4d36e97b-e325-11ce-bfc1-08002be10318")),
        ("HDC", new("4d36e96a-e325-11ce-bfc1-08002be10318")),
        ("BLUETOOTH", new("e0cbf06c-cd8b-4647-bb8a-263b43f0f974")),
        ("SYSTEM", new("4d36e97d-e325-11ce-bfc1-08002be10318")),
    ];

    // DEVPKEY_Device_* and DEVPKEY_Device_Driver* (devpkey.h).
    private static readonly Guid DeviceProperties = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private static readonly Guid DriverProperties = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
    private const uint PidDeviceDesc = 2, PidManufacturer = 13, PidDriverDate = 2, PidDriverVersion = 3, PidDriverInfPath = 5, PidDriverProvider = 9;
    private const uint DevPropTypeString = 0x12, DevPropTypeFiletime = 0x10;

    public static IReadOnlyList<DriverRow> Read()
    {
        var rows = new List<DriverRow>();
        foreach (var (cls, guid) in Classes)
        {
            foreach (var id in PresentDevices(guid))
            {
                if (Native.CM_Locate_DevNodeW(out var dev, id, 0) != Native.CrSuccess) continue;
                var inf = Text(dev, DriverProperties, PidDriverInfPath) ?? "";
                if (!IsListed(cls, id, inf)) continue;
                var name = Text(dev, DeviceProperties, PidDeviceDesc);
                if (string.IsNullOrWhiteSpace(name)) continue;
                rows.Add(new DriverRow(name, cls, NullIfEmpty(Text(dev, DriverProperties, PidDriverProvider)), NullIfEmpty(Text(dev, DeviceProperties, PidManufacturer)),
                    NullIfEmpty(Text(dev, DriverProperties, PidDriverVersion)), Date(dev), NullIfEmpty(inf), id.ToUpperInvariant()));
            }
        }
        return rows.DistinctBy(d => (d.Device, d.Version)).OrderBy(d => Array.FindIndex(Classes, c => c.Name == d.Class))
            .ThenBy(d => d.Device, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>A device with a driver worth looking after: a real one, and of the SYSTEM class only one with a maker's package.</summary>
    internal static bool IsListed(string cls, string id, string inf)
    {
        bool On(string bus) => id.StartsWith(bus, StringComparison.OrdinalIgnoreCase);
        // Made by software (a virtual display, a virtual sound device): no hardware, and no maker's page to look at.
        if (On(@"ROOT\")) return false;
        return cls switch
        {
            // SYSTEM has hundreds of inbox devices; only third-party packages (chipset, ME, serial IO) are interesting there.
            "SYSTEM" => inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase),
            // Virtual adapters (VPN, Hyper-V) are not hardware.
            "NET" => On(@"PCI\") || On(@"USB\"),
            // A display adapter made as a software device (a virtual monitor of a remote desktop or streaming tool).
            "DISPLAY" => !On(@"SWD\"),
            _ => true,
        };
    }

    /// <summary>Instance ids of the devices of a setup class that are present now.</summary>
    private static IEnumerable<string> PresentDevices(Guid setupClass)
    {
        var filter = setupClass.ToString("B");
        // The list can grow between the two calls (a device plugged in): ask again with the new size.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (Native.CM_Get_Device_ID_List_SizeW(out var length, filter, Native.CmGetIdListFilterClassPresent) != Native.CrSuccess || length == 0) return [];
            var buffer = new char[length];
            var cr = Native.CM_Get_Device_ID_ListW(filter, buffer, length, Native.CmGetIdListFilterClassPresent);
            if (cr == Native.CrSuccess) return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (cr != CrBufferSmall) return [];
        }
        return [];
    }

    private const uint CrBufferSmall = 0x1A;

    private static string? Text(uint dev, Guid fmtid, uint pid)
    {
        var key = new Native.DEVPROPKEY { fmtid = fmtid, pid = pid };
        uint size = 0;
        Native.CM_Get_DevNode_PropertyW(dev, ref key, out _, null, ref size, 0);
        if (size < 2) return null;
        var buffer = new byte[size];
        if (Native.CM_Get_DevNode_PropertyW(dev, ref key, out var type, buffer, ref size, 0) != Native.CrSuccess || type != DevPropTypeString) return null;
        return System.Text.Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
    }

    /// <summary>The driver date (a FILETIME the device manager keeps); its calendar date as written, without a time zone shift.</summary>
    private static DateTime? Date(uint dev)
    {
        var key = new Native.DEVPROPKEY { fmtid = DriverProperties, pid = PidDriverDate };
        uint size = 8;
        var buffer = new byte[8];
        if (Native.CM_Get_DevNode_PropertyW(dev, ref key, out var type, buffer, ref size, 0) != Native.CrSuccess || type != DevPropTypeFiletime || size != 8) return null;
        var ticks = BitConverter.ToInt64(buffer, 0);
        return ticks <= 0 ? null : DateTime.FromFileTimeUtc(ticks).Date;
    }

    /// <summary>
    /// Where to get a newer driver: the chip vendor (NVIDIA also for the sound of its graphics cards), else the mainboard or
    /// laptop maker. Null for a headset or USB sound card, which neither of them made: only Realtek and MediaTek sound
    /// chips are also built into boards as USB devices.
    /// </summary>
    public static string? UpdateUrl(DriverRow d, string? boardSupportUrl)
    {
        var who = $"{d.Provider} {d.Manufacturer}";
        if (who.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "https://www.nvidia.com/en-us/drivers/";
        if (who.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "https://www.intel.com/content/www/us/en/support/detect.html";
        if (who.Contains("AMD", StringComparison.OrdinalIgnoreCase) || who.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase))
            return "https://www.amd.com/en/support/download/drivers.html";
        if (d.Class == "MEDIA" && d.DeviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)
            && !who.Contains("Realtek", StringComparison.OrdinalIgnoreCase) && !who.Contains("MediaTek", StringComparison.OrdinalIgnoreCase)) return null;
        return string.IsNullOrEmpty(boardSupportUrl) ? null : boardSupportUrl;
    }

    /// <summary>
    /// Dates that are not release dates: Intel's chipset and serial IO packages write 07/18/1968 into their INF files so
    /// Windows ranks them below any other driver, and Windows' own inbox drivers carry 06/21/2006. Showing an age for
    /// those would call a current package decades old.
    /// </summary>
    public static bool IsPlaceholderDate(DateTime date) => date.Year < 2000 || date.Date == new DateTime(2006, 6, 21);

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
