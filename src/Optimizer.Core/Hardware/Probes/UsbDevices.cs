using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>A connected device that can run at USB 3 speed (SuperSpeed), and whether it does.</summary>
/// <param name="Ids">Maker and device ("USB 04E8:4001"). Never the serial number, which is part of the instance id.</param>
public sealed record UsbDevice(string Name, string Ids, bool AtFullSpeed);

/// <summary>What one port of a USB hub reports about the device in it.</summary>
/// <param name="IsHub">A USB 3 hub is two hubs, and its USB 2 half says "can do USB 3, runs at USB 2" at all times.</param>
internal sealed record UsbPort(bool Connected, bool IsHub, int VendorId, int ProductId, bool Capable, bool Operating);

/// <summary>
/// Asks the USB hubs of this PC at which speed their devices run (Microsoft's documented hub requests, as USBView uses
/// them). Read only, and works without administrator rights.
/// </summary>
public static class UsbDevices
{
    /// <summary>GUID_DEVINTERFACE_USB_HUB.</summary>
    private static readonly Guid HubInterface = new("f18a0e88-c30c-11d0-8815-00a0c906bed8");

    private const uint GenericWrite = 0x40000000, FileShareWrite = 0x2;

    /// <summary>USB_NODE_CONNECTION_INFORMATION_EX with room for 30 pipes.</summary>
    private const int ConnectionSize = 35 + 30 * 11;

    private const int DeviceConnected = 1;

    /// <summary>UsbRootHub: a hub inside the PC.</summary>
    private const int RootHub = 1;

    /// <summary>The devices that can do USB 3, without hubs. Throws when no hub answers: an empty list would say that all is well.</summary>
    public static IReadOnlyList<UsbDevice> Read() => Read(slowerToo: false);

    /// <param name="slowerToo">Devices that cannot do USB 3 as well, to check the names and ids on any PC.</param>
    internal static IReadOnlyList<UsbDevice> Read(bool slowerToo)
    {
        var hubs = Hubs();
        var found = new List<UsbDevice>();
        var answered = 0;
        Dictionary<string, uint>? drivers = null;
        foreach (var path in hubs)
        {
            using var hub = Native.CreateFile(path, GenericWrite, FileShareWrite, IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero);
            if (hub.IsInvalid || Ask(hub, Native.IoctlUsbGetHubInformationEx, new byte[77]) is not { } info) continue;
            answered++;
            var root = BinaryPrimitives.ReadInt32LittleEndian(info) == RootHub;
            for (var port = 1; port <= BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(4)); port++)
            {
                if (Ask(hub, Native.IoctlUsbGetNodeConnectionInformationEx, Request(ConnectionSize, port)) is not { } connection
                    || Ask(hub, Native.IoctlUsbGetNodeConnectionInformationExV2, SpeedRequest(port)) is not { } speed) continue;
                var p = Parse(connection, speed);
                if (!p.Connected || p.IsHub || !p.Capable && !slowerToo) continue;
                // Soldered in: no cable and no other port to try.
                if (root && Ask(hub, Native.IoctlUsbGetPortConnectorProperties, Request(1024, port)) is { } properties && !UserConnectable(properties)) continue;
                drivers ??= DriverKeys();
                var ids = string.Create(CultureInfo.InvariantCulture, $"USB {p.VendorId:X4}:{p.ProductId:X4}");
                found.Add(new UsbDevice(NameOf(hub, port, drivers) ?? ids, ids, p.Operating));
            }
        }
        if (hubs.Length > 0 && answered == 0) throw new InvalidOperationException("no USB hub answered");
        return found;
    }

    /// <summary>The two answers about one port (USB_NODE_CONNECTION_INFORMATION_EX and its V2, usbioctl.h).</summary>
    internal static UsbPort Parse(ReadOnlySpan<byte> connection, ReadOnlySpan<byte> speed)
    {
        // DeviceIsSuperSpeedCapableOrHigher (bit 1) and DeviceIsOperatingAtSuperSpeedOrHigher (bit 0). The Speed member of
        // the first answer only goes up to USB 2.
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(speed[12..]);
        return new UsbPort(BinaryPrimitives.ReadInt32LittleEndian(connection[31..]) == DeviceConnected, connection[24] != 0,
            BinaryPrimitives.ReadUInt16LittleEndian(connection[12..]), BinaryPrimitives.ReadUInt16LittleEndian(connection[14..]), (flags & 2) != 0, (flags & 1) != 0);
    }

    /// <summary>USB_PORT_CONNECTOR_PROPERTIES.UsbPortProperties, bit 0: PortIsUserConnectable.</summary>
    internal static bool UserConnectable(ReadOnlySpan<byte> properties) => (properties[8] & 1) != 0;

    /// <summary>A request about one port: its number is the first field of each structure.</summary>
    private static byte[] Request(int size, int port)
    {
        var data = new byte[size];
        BinaryPrimitives.WriteInt32LittleEndian(data, port);
        return data;
    }

    /// <summary>USB_NODE_CONNECTION_INFORMATION_EX_V2: the length and the protocols the caller knows go in with the question.</summary>
    private static byte[] SpeedRequest(int port)
    {
        var data = Request(16, port);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 16);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), 7);
        return data;
    }

    private static byte[]? Ask(Microsoft.Win32.SafeHandles.SafeFileHandle hub, uint code, byte[] request)
    {
        var answer = new byte[request.Length];
        return Native.DeviceIoControlBuffer(hub, code, request, (uint)request.Length, answer, (uint)answer.Length, out _, IntPtr.Zero) ? answer : null;
    }

    private static string[] Hubs()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (Native.CM_Get_Device_Interface_List_SizeW(out var length, HubInterface, null, Native.CmGetDeviceInterfaceListPresent) != Native.CrSuccess) break;
            var buffer = new char[length];
            // The list can grow between the two calls (a hub plugged in): ask again with the new size.
            if (Native.CM_Get_Device_Interface_ListW(HubInterface, null, buffer, length, Native.CmGetDeviceInterfaceListPresent) == Native.CrSuccess)
                return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        throw new InvalidOperationException("the USB hubs could not be listed");
    }

    /// <summary>The driver key of each USB device that is present: the hub names a device by it.</summary>
    private static Dictionary<string, uint> DriverKeys()
    {
        var keys = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in PnpDevices.Present().Where(i => i.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)))
            if (PciDevice.Locate(id) is { } dev && PnpDevices.Text(dev, PnpDevices.PidDriver) is { } key) keys[key] = dev;
        return keys;
    }

    /// <summary>The drive's name for a USB drive, else what the device calls itself, else Windows' name for it. Null: none of them.</summary>
    private static string? NameOf(Microsoft.Win32.SafeHandles.SafeFileHandle hub, int port, Dictionary<string, uint> drivers)
    {
        if (Ask(hub, Native.IoctlUsbGetNodeConnectionDriverKeyName, Request(1024, port)) is not { } answer) return null;
        if (!drivers.TryGetValue(DriverKey(answer), out var dev)) return null;
        // A phone's friendly name can be its owner's: only drives are asked for theirs.
        var drive = PnpDevices.Children(dev).Where(c => PnpDevices.ClassGuid(c) == DiskDrives).Select(c => PnpDevices.Text(c, PnpDevices.PidFriendlyName)).FirstOrDefault(n => n is not null);
        var name = Stability.LoggedEvent.Clean(drive ?? PnpDevices.BusReportedName(dev) ?? PnpDevices.Text(dev, PnpDevices.PidDescription));
        Log.Debug("scan", $"usb: port {port}: {name}");
        return name;
    }

    /// <summary>USB_NODE_CONNECTION_DRIVERKEY_NAME: the text starts at byte 8.</summary>
    internal static string DriverKey(ReadOnlySpan<byte> answer)
    {
        var text = Encoding.Unicode.GetString(answer[8..]);
        var end = text.IndexOf('\0', StringComparison.Ordinal);
        return end < 0 ? text : text[..end];
    }

    /// <summary>GUID_DEVCLASS_DISKDRIVE.</summary>
    private static readonly Guid DiskDrives = new("4d36e967-e325-11ce-bfc1-08002be10318");
}
