using System.Globalization;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Stability;

/// <summary>This PC's devices for <see cref="StabilityReader"/>, from the device manager. Read only.</summary>
public static class SystemDevices
{
    private static readonly Guid DisplayClass = new("4d36e968-e325-11ce-bfc1-08002be10318");
    private static readonly Guid DriverProperties = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
    private const uint PidDriverVersion = 3;

    public static StabilityDevices Create() => new(FindPci, GraphicsDrivers, WindowsInstalled());

    /// <summary>
    /// The device at the place the error names. Bus, slot and function decide and not the ids alone: an AMD processor has
    /// several root ports with the same ones. For a port, what is connected to it.
    /// </summary>
    internal static PciErrorDevice? FindPci(PciLocation at)
    {
        var ids = string.Create(CultureInfo.InvariantCulture, $@"PCI\VEN_{at.Vendor:X4}&DEV_{at.Device:X4}");
        foreach (var id in PnpDevices.Present().Where(id => id.StartsWith(ids, StringComparison.OrdinalIgnoreCase)))
        {
            if (PciDevice.Locate(id) is not { } dev) continue;
            // DEVPKEY_Device_Address holds the slot in the upper and the function in the lower half.
            if (at.Bus >= 0 && PnpDevices.Number(dev, PnpDevices.PidBusNumber) is { } bus && bus != at.Bus) continue;
            if (at.Slot >= 0 && PnpDevices.Number(dev, PnpDevices.PidAddress) is { } address && address != (((uint)at.Slot << 16) | (uint)Math.Max(at.Function, 0))) continue;
            var behind = PciDevice.IsPciBridge(dev) ? EndDevices(dev, 0).ToList() : [];
            var uses = behind.Append(dev).Select(d => ProblemDevices.UseOf(PnpDevices.ClassGuid(d), PnpDevices.Texts(d, PnpDevices.PidCompatibleIds))).ToList();
            return new PciErrorDevice(at.Id, PnpDevices.Name(dev), behind.Select(PnpDevices.Name).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList(),
                uses.Contains(DeviceUse.Graphics) ? PciUse.Graphics : uses.Contains(DeviceUse.Storage) ? PciUse.Storage : PciUse.Other);
        }
        return null;
    }

    /// <summary>The cards behind a port: through switches (some graphics cards carry one), not down to what the cards themselves drive.</summary>
    private static IEnumerable<uint> EndDevices(uint port, int depth)
    {
        foreach (var child in PnpDevices.Children(port))
        {
            if (!PciDevice.IsPciBridge(child)) yield return child;
            else if (depth < 4)
                foreach (var d in EndDevices(child, depth + 1)) yield return d;
        }
    }

    /// <summary>The graphics drivers in use, at the time they were installed: Windows keeps it for the current driver only.</summary>
    internal static IReadOnlyList<SystemChange> GraphicsDrivers()
    {
        var list = new List<SystemChange>();
        foreach (var id in PnpDevices.Present(DisplayClass).Where(id => id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)))
        {
            if (PciDevice.Locate(id) is not { } dev || PnpDevices.DriverInstalled(dev) is not { } installed || PnpDevices.Name(dev) is not { } name) continue;
            var version = PnpDevices.Text(dev, DriverProperties, PidDriverVersion);
            // NVIDIA's own number, which its driver page and every forum use.
            if (PciDevice.VendorId(id) == "10DE") version = GpuInfo.NvidiaVersion(version) ?? version;
            list.Add(new SystemChange(installed, SystemChangeKind.DriverInstall, name, version, Graphics: true));
        }
        return list;
    }

    /// <summary>When this Windows was installed, or upgraded to its version; null when it does not say.</summary>
    private static DateTime? WindowsInstalled() =>
        Reg.HklmInt(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "InstallDate") is > 0 and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime : null;
}
