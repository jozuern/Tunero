using System.Globalization;
using System.Text.RegularExpressions;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>What a device is for, as far as its class or its ids say it: a device without a driver has no class yet.</summary>
public enum DeviceUse { Other, Graphics, Network, Bluetooth, Sound, Storage }

/// <summary>A device that is connected and does not work, with the code Device Manager shows for it.</summary>
/// <param name="Name">The device's name; without a driver often only a general one from the bus ("Ethernet Controller"), or null.</param>
/// <param name="Ids">Bus, maker and device ("PCI 8086:15F3"), to look up a device without a driver; null for others.</param>
public sealed record ProblemDevice(string InstanceId, string? Name, DeviceUse Use, int Code, string? Ids)
{
    /// <summary>Windows found no driver for it.</summary>
    public const int NoDriver = 28;

    public bool HasNoDriver => Code == NoDriver;

    /// <summary>Made by a program (a virtual sound card, a VPN adapter): no hardware that fails.</summary>
    public bool IsVirtual => InstanceId.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) || InstanceId.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase);

    /// <summary>A part everybody misses when it does not work. Unknown board devices are often harmless.</summary>
    public bool IsImportant => Use != DeviceUse.Other && !IsVirtual;

    /// <summary>The name, with the ids where only they tell which device it is: without a driver many are just "Network Controller".</summary>
    public string DisplayName => Name is null ? Ids ?? InstanceId : HasNoDriver && Ids is not null ? $"{Name} ({Ids})" : Name;
}

/// <summary>
/// Devices with a problem, from the device manager: the same codes as WMI's Win32_PnPEntity.ConfigManagerErrorCode, read
/// in a few milliseconds instead of a second.
/// </summary>
public static partial class ProblemDevices
{
    /// <summary>
    /// States that are no fault: turned off on purpose (22, or 29 in the firmware), not connected (24, 45), waiting for a
    /// restart (14) or about to be removed (21, 47), Windows shutting down (46), taken by a kernel debugger (53), a reset
    /// that is going on (54).
    /// </summary>
    private static readonly int[] NoFault = [0, 14, 21, 22, 24, 29, 45, 46, 47, 53, 54];

    internal static bool IsFault(int code) => !NoFault.Contains(code);

    /// <summary>Throws when the device manager does not answer: an empty list would say that everything works.</summary>
    public static IReadOnlyList<ProblemDevice> Read()
    {
        var ids = PnpDevices.TryPresent() ?? throw new InvalidOperationException("the device list could not be read");
        var list = new List<ProblemDevice>();
        foreach (var id in ids)
        {
            if (PciDevice.Locate(id) is not { } dev || PnpDevices.ProblemCode(dev) is not { } code || !IsFault(code)) continue;
            string[] hardware = [.. PnpDevices.Texts(dev, PnpDevices.PidHardwareIds), .. PnpDevices.Texts(dev, PnpDevices.PidCompatibleIds)];
            list.Add(new ProblemDevice(id, PnpDevices.Name(dev), UseOf(PnpDevices.ClassGuid(dev), hardware), code, IdsOf(id)));
        }
        return list.OrderByDescending(d => d.IsImportant).ThenByDescending(d => d.HasNoDriver).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The setup class, else the class code the bus reports for the device ("PCI\CC_0280", "USB\Class_E0").</summary>
    internal static DeviceUse UseOf(Guid? setupClass, IEnumerable<string> ids)
    {
        switch (setupClass?.ToString("D"))
        {
            case "4d36e968-e325-11ce-bfc1-08002be10318": return DeviceUse.Graphics;
            case "4d36e972-e325-11ce-bfc1-08002be10318": return DeviceUse.Network;
            case "4d36e96c-e325-11ce-bfc1-08002be10318": return DeviceUse.Sound;
            case "4d36e97b-e325-11ce-bfc1-08002be10318" or "4d36e96a-e325-11ce-bfc1-08002be10318": return DeviceUse.Storage;
            case "e0cbf06c-cd8b-4647-bb8a-263b43f0f974": return DeviceUse.Bluetooth;
        }
        foreach (var id in ids)
        {
            if (PciClass().Match(id) is { Success: true } pci)
                return pci.Groups[1].Value switch { "01" => DeviceUse.Storage, "02" => DeviceUse.Network, "03" => DeviceUse.Graphics, "04" => DeviceUse.Sound, _ => DeviceUse.Other };
            if (UsbClass().Match(id) is { Success: true } usb)
                return usb.Groups[1].Value.ToUpperInvariant() switch { "01" => DeviceUse.Sound, "08" => DeviceUse.Storage, "E0" => DeviceUse.Bluetooth, _ => DeviceUse.Other };
        }
        return DeviceUse.Other;
    }

    /// <summary>"PCI 8086:15F3" and "USB 0BDA:8771" from the instance id; the id's first part for ACPI devices ("ACPI AMDI0052").</summary>
    internal static string? IdsOf(string instanceId)
    {
        if (BusIds().Match(instanceId) is { Success: true } m)
            return string.Create(CultureInfo.InvariantCulture, $"{m.Groups[1].Value.ToUpperInvariant()} {m.Groups[2].Value.ToUpperInvariant()}:{m.Groups[3].Value.ToUpperInvariant()}");
        return instanceId.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase) && instanceId.Split('\\') is [_, { Length: > 0 } acpi, ..] ? $"ACPI {acpi.ToUpperInvariant()}" : null;
    }

    [GeneratedRegex(@"^PCI\\(?:.*&)?CC_([0-9A-F]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex PciClass();

    [GeneratedRegex(@"^USB\\Class_([0-9A-F]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex UsbClass();

    [GeneratedRegex(@"^(PCI|USB|HDAUDIO)\\.*?(?:VEN|VID)_([0-9A-F]{4})&(?:DEV|PID)_([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex BusIds();
}
