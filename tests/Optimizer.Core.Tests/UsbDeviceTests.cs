using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Tests;

public class UsbDeviceTests
{
    /// <summary>The two answers of a hub as usbioctl.h lays them out.</summary>
    private static UsbPort Port(uint flags, bool hub = false, int status = 1)
    {
        var connection = new byte[35 + 330];
        connection[0] = 3;
        connection[12] = 0xE8; connection[13] = 0x04;
        connection[14] = 0x01; connection[15] = 0x40;
        connection[24] = hub ? (byte)1 : (byte)0;
        BitConverter.GetBytes(status).CopyTo(connection, 31);
        var speed = new byte[16];
        BitConverter.GetBytes(flags).CopyTo(speed, 12);
        return UsbDevices.Parse(connection, speed);
    }

    [Theory]
    [InlineData(0x0u, false, false)] // a USB 2 device
    [InlineData(0x2u, true, false)]  // can do USB 3, runs at USB 2
    [InlineData(0x3u, true, true)]
    [InlineData(0xFu, true, true)]   // 10 Gbit/s
    public void TheFlagsSayWhatADeviceCanAndDoes(uint flags, bool capable, bool operating)
    {
        var port = Port(flags);
        Assert.Equal((true, false, 0x04E8, 0x4001), (port.Connected, port.IsHub, port.VendorId, port.ProductId));
        Assert.Equal((capable, operating), (port.Capable, port.Operating));
    }

    [Fact]
    public void HubsAndEmptyPortsAreTold()
    {
        Assert.True(Port(0x2, hub: true).IsHub);
        Assert.False(Port(0x0, status: 0).Connected);
        Assert.False(Port(0x2, status: 2).Connected); // failed enumeration: no device that runs
    }

    [Fact]
    public void TheDriverKeyAndThePortPropertiesAreRead()
    {
        byte[] key = [.. new byte[8], .. System.Text.Encoding.Unicode.GetBytes("{4d36e967-e325-11ce-bfc1-08002be10318}\\0003\0rest")];
        Assert.Equal(@"{4d36e967-e325-11ce-bfc1-08002be10318}\0003", UsbDevices.DriverKey(key));
        var properties = new byte[20];
        Assert.False(UsbDevices.UserConnectable(properties));
        properties[8] = 9; // user connectable, USB-C
        Assert.True(UsbDevices.UserConnectable(properties));
    }

    private static Finding Check(IReadOnlyList<UsbDevice>? devices) => Assert.Single(new UsbSpeedCheck().Evaluate(
        new HardwareProfile { Os = TestData.Os(), Extras = new HardwareExtras { UsbDevices = devices } }, CatalogData.Current));

    [Fact]
    public void ASlowDeviceIsANoteAndNeverAProblem()
    {
        Assert.Equal(FindingStatus.Unknown, Check(null).Status);
        Assert.Equal(FindingStatus.Ok, Check([]).Status);
        Assert.Equal(FindingStatus.Ok, Check([new("Portable SSD T7", "USB 04E8:4001", true)]).Status);

        var one = Check([new("Portable SSD T7", "USB 04E8:4001", false), new("Webcam", "USB 046D:085E", true)]);
        Assert.Equal((FindingStatus.Info, "yes", "Portable SSD T7"), (one.Status, one.Params["one"], one.Params["names"]));
        Assert.Equal(2, one.Facts.Count);
        Assert.Contains("runs at USB 2 speed", Labels.Current.Value("en", one.Facts[0].Value), StringComparison.Ordinal);

        // Another device shows again after the first was ignored; a new order does not.
        var other = Check([new("Card reader", "USB 05E3:0749", false), new("Portable SSD T7", "USB 04E8:4001", false)]);
        Assert.Equal(("", "2"), (other.Params["one"], other.Params["count"]));
        Assert.NotEqual(one.Contents, other.Contents);
        Assert.Equal(other.Contents, Check([new("Portable SSD T7", "USB 04E8:4001", false), new("Card reader", "USB 05E3:0749", false)]).Contents);
    }
}
