using Optimizer.Core.Apps;

namespace Optimizer.Core.Tests;

/// <summary>Where the Drivers tab sends the user for a newer driver: to the maker of the chip or the board, never to a page that does not have it.</summary>
public class DriverInventoryTests
{
    private const string Board = "https://board.example/support";

    [Theory]
    [InlineData("DISPLAY", "NVIDIA", @"PCI\VEN_10DE&DEV_2C02", "https://www.nvidia.com/en-us/drivers/")]
    [InlineData("MEDIA", "NVIDIA Corporation", @"HDAUDIO\FUNC_01&VEN_10DE", "https://www.nvidia.com/en-us/drivers/")]
    [InlineData("MEDIA", "Advanced Micro Devices", @"HDAUDIO\FUNC_01&VEN_1002", "https://www.amd.com/en/support/download/drivers.html")]
    [InlineData("NET", "Intel", @"PCI\VEN_8086", "https://www.intel.com/content/www/us/en/support/detect.html")]
    // On the board: sound, network, Bluetooth on an internal USB port, and a sound chip wired up as a USB device.
    [InlineData("MEDIA", "Realtek Semiconductor Corp.", @"HDAUDIO\FUNC_01&VEN_10EC", Board)]
    [InlineData("MEDIA", "Realtek Semiconductor Corp.", @"USB\VID_0B05&PID_1A97", Board)]
    [InlineData("NET", "Realtek", @"PCI\VEN_10EC", Board)]
    [InlineData("BLUETOOTH", "Qualcomm", @"USB\VID_0CF3", Board)]
    // A headset or a USB sound card: its own maker, whose page Tunero does not know.
    [InlineData("MEDIA", "Logitech", @"USB\VID_046D&PID_0AB5", null)]
    public void ADriverPointsToItsMaker(string cls, string provider, string id, string? expected) =>
        Assert.Equal(expected, DriverInventory.UpdateUrl(new DriverRow("x", cls, provider, null, "1.0", null, "oem1.inf", id), Board));

    /// <summary>
    /// Windows' own drivers for drives and Bluetooth come with Windows Update: the board's maker has none for them. Where
    /// Windows only stands in (sound, a graphics card, a Bluetooth adapter without its maker's driver), the maker stays the source.
    /// </summary>
    [Theory]
    [InlineData("Standard NVM Express Controller", "SCSIADAPTER", "Standard NVM Express Controller", @"PCI\VEN_144D&DEV_A808", true, null)]
    [InlineData("Standardmäßiger SATA AHCI-Controller", "HDC", "Standardmäßiger SATA AHCI-Controller", @"PCI\VEN_1022&DEV_43F6", true, null)]
    [InlineData("Microsoft VHD Loopback Controller", "SCSIADAPTER", "Microsoft", @"{8E7BD593-6E6C-4C52-86A6-77175494DD8E}\MSVHDHBA", true, null)]
    [InlineData("Bluetooth Device (RFCOMM Protocol TDI)", "BLUETOOTH", "Microsoft", @"BTH\MS_RFCOMM\A", true, null)]
    [InlineData("Remote NDIS based Internet Sharing Device", "NET", "Microsoft", @"USB\VID_18D1&PID_4EE4", true, null)]
    [InlineData("Generic Bluetooth Adapter", "BLUETOOTH", "Generic Adapter", @"USB\VID_0A12&PID_0001", false, Board)]
    [InlineData("High Definition Audio Device", "MEDIA", "Microsoft", @"HDAUDIO\FUNC_01&VEN_10EC", false, Board)]
    [InlineData("Realtek USB2.0 Audio", "MEDIA", "Microsoft", @"USB\VID_0B05&PID_1B9B", false, Board)]
    [InlineData("Realtek Gaming GbE Family Controller", "NET", "Realtek", @"PCI\VEN_10EC&DEV_8168", false, Board)]
    [InlineData("Intel(R) Ethernet Controller I225-V", "NET", "Intel", @"PCI\VEN_8086&DEV_15F3", false, "https://www.intel.com/content/www/us/en/support/detect.html")]
    public void WindowsOwnDriversComeWithWindowsUpdate(string device, string cls, string manufacturer, string id, bool own, string? url)
    {
        var row = new DriverRow(device, cls, "Microsoft", manufacturer, "10.0", new DateTime(2006, 6, 21), "x.inf", id);
        Assert.Equal((own, url), (DriverInventory.IsPartOfWindows(row), DriverInventory.UpdateUrl(row, Board)));
        Assert.False(DriverInventory.IsPartOfWindows(row with { Provider = "Samsung Electronics Co., Ltd" }));
    }

    /// <summary>Devices without hardware (a virtual display, a virtual sound device, VPN adapters) are left out.</summary>
    [Theory]
    [InlineData("DISPLAY", @"ROOT\DISPLAY\0000", "oem1.inf", false)]
    [InlineData("DISPLAY", @"SWD\JZFSDISPLAYDRIVER\JZFS-DISPLAY", "oem1.inf", false)]
    [InlineData("MEDIA", @"SWD\DRIVERENUM\MTKBTACX", "oem1.inf", true)] // a real chip's audio part
    [InlineData("MEDIA", @"root\unnamed_device\0000", "oem1.inf", false)]
    [InlineData("NET", @"SWD\WINTUN\1", "oem1.inf", false)]
    [InlineData("NET", @"USB\VID_1", "oem1.inf", true)]
    [InlineData("DISPLAY", @"PCI\VEN_10DE", "oem1.inf", true)]
    [InlineData("SYSTEM", @"PCI\VEN_8086", "machine.inf", false)]
    [InlineData("SYSTEM", @"PCI\VEN_8086", "oem7.inf", true)]
    public void OnlyRealDevicesAreListed(string cls, string id, string inf, bool listed) => Assert.Equal(listed, DriverInventory.IsListed(cls, id, inf));
}
