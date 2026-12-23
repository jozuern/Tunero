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
