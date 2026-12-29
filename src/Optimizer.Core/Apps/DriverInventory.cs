using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Apps;

public sealed record DriverRow(string Device, string Class, string? Provider, string? Manufacturer, string? Version, DateTime? Date, string? Inf, string DeviceId)
{
    public int? AgeDays(DateTime today) => Date is { } d && !DriverInventory.IsPlaceholderDate(d) ? (int)(today - d.Date).TotalDays : null;
}

/// <summary>
/// Drivers that matter for gaming (graphics, network, audio, storage controllers, Bluetooth, chipset packages) with
/// their age and where to update them. Read-only: <see cref="IDriverUpdates"/> installs.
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

    // DEVPKEY_Device_Driver* (devpkey.h).
    private static readonly Guid DriverProperties = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
    private const uint PidDriverDate = 2, PidDriverVersion = 3, PidDriverInfPath = 5, PidDriverProvider = 9;
    private const uint DevPropTypeFiletime = 0x10;

    public static IReadOnlyList<DriverRow> Read()
    {
        var rows = new List<DriverRow>();
        foreach (var (cls, guid) in Classes)
        {
            foreach (var id in PnpDevices.Present(guid))
            {
                if (Native.CM_Locate_DevNodeW(out var dev, id, 0) != Native.CrSuccess) continue;
                var inf = PnpDevices.Text(dev, DriverProperties, PidDriverInfPath) ?? "";
                if (!IsListed(cls, id, inf)) continue;
                var name = PnpDevices.Text(dev, PnpDevices.PidDescription);
                if (name is null) continue;
                rows.Add(new DriverRow(name, cls, PnpDevices.Text(dev, DriverProperties, PidDriverProvider), PnpDevices.Text(dev, PnpDevices.PidManufacturer),
                    PnpDevices.Text(dev, DriverProperties, PidDriverVersion), Date(dev), inf.Length == 0 ? null : inf, id.ToUpperInvariant()));
            }
        }
        return rows.DistinctBy(d => (d.Device, d.Version)).OrderBy(d => Array.FindIndex(Classes, c => c.Name == d.Class))
            .ThenBy(d => d.Device, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The hardware IDs of a device and then its compatible IDs, the most exact one first; empty when it is gone.</summary>
    public static IReadOnlyList<string> DeviceIds(string instanceId) =>
        Native.CM_Locate_DevNodeW(out var dev, instanceId, 0) != Native.CrSuccess ? [] : [.. PnpDevices.Texts(dev, PnpDevices.PidHardwareIds), .. PnpDevices.Texts(dev, PnpDevices.PidCompatibleIds)];

    /// <summary>The connected devices with one of these hardware or compatible IDs, whatever their kind: the class stays empty.</summary>
    public static IReadOnlyList<DriverRow> WithIds(IReadOnlySet<string> ids)
    {
        var rows = new List<DriverRow>();
        foreach (var id in ids.Count == 0 ? [] : PnpDevices.Present())
        {
            if (Native.CM_Locate_DevNodeW(out var dev, id, 0) != Native.CrSuccess || !DeviceIds(id).Any(ids.Contains)) continue;
            rows.Add(new DriverRow(PnpDevices.Name(dev) ?? id, "", PnpDevices.Text(dev, DriverProperties, PidDriverProvider), PnpDevices.Text(dev, PnpDevices.PidManufacturer),
                PnpDevices.Text(dev, DriverProperties, PidDriverVersion), Date(dev), PnpDevices.Text(dev, DriverProperties, PidDriverInfPath), id.ToUpperInvariant()));
        }
        return rows;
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
    /// laptop maker. Null for a part of Windows, and for a headset or USB sound card, which neither of them made: only Realtek
    /// and MediaTek sound chips are also built into boards as USB devices (the name tells them when Windows' driver runs them).
    /// </summary>
    public static string? UpdateUrl(DriverRow d, string? boardSupportUrl)
    {
        if (ChipMakerUrl(d) is { } maker) return maker;
        if (IsPartOfWindows(d)) return null;
        bool Is(string chip) => $"{d.Provider} {d.Manufacturer} {d.Device}".Contains(chip, StringComparison.OrdinalIgnoreCase);
        if (d.Class == "MEDIA" && d.DeviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) && !Is("Realtek") && !Is("MediaTek")) return null;
        return string.IsNullOrEmpty(boardSupportUrl) ? null : boardSupportUrl;
    }

    private static string? ChipMakerUrl(DriverRow d)
    {
        var who = $"{d.Provider} {d.Manufacturer}";
        if (who.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "https://www.nvidia.com/en-us/drivers/";
        if (who.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "https://www.intel.com/content/www/us/en/support/detect.html";
        if (who.Contains("AMD", StringComparison.OrdinalIgnoreCase) || who.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase))
            return "https://www.amd.com/en/support/download/drivers.html";
        return null;
    }

    /// <summary>
    /// A driver Microsoft made for good, not only until the maker's own is there: for drives, for the services on top of a
    /// Bluetooth adapter and for network devices of Microsoft's own kind (a phone's shared connection). Windows Update brings
    /// new versions. Told by the kind of device, because Windows translates the maker's name ("Standard SATA AHCI Controller").
    /// </summary>
    public static bool IsPartOfWindows(DriverRow d) => string.Equals(d.Provider, "Microsoft", StringComparison.OrdinalIgnoreCase) && d.Class switch
    {
        "SCSIADAPTER" or "HDC" => ChipMakerUrl(d) is null,
        "BLUETOOTH" => d.DeviceId.StartsWith(@"BTH\", StringComparison.OrdinalIgnoreCase),
        "NET" => string.Equals(d.Manufacturer, "Microsoft", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>
    /// Dates that are not release dates: Intel's chipset and serial IO packages write 07/18/1968 into their INF files so
    /// Windows ranks them below any other driver, and Windows' own inbox drivers carry 06/21/2006. Showing an age for
    /// those would call a current package decades old.
    /// </summary>
    public static bool IsPlaceholderDate(DateTime date) => date.Year < 2000 || date.Date == new DateTime(2006, 6, 21);
}
