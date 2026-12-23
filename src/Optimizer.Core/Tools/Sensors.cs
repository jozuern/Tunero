using LibreHardwareMonitor.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Tools;

/// <summary>One sensor; <paramref name="HardwareId"/> tells two components of the same name apart (two identical drives).</summary>
public sealed record SensorReading(string HardwareId, string Hardware, string HardwareType, string Sensor, string Type, float? Value, float? Max)
{
    /// <summary>
    /// A fan header or temperature input with nothing on it: 0 RPM or 0 °C (or less) now and never more since the
    /// sensors were opened. A fan that stopped after it turned (zero fan mode at idle) still has a peak and stays.
    /// </summary>
    public bool IsEmpty => Type is "Fan" or "Temperature" && Value is not > 0 && Max is not > 0;

    /// <summary>
    /// A limit the library lists as a temperature beside the measured ones: the warning and critical temperature of an NVMe
    /// drive, the limits and the resolution of a memory module's sensor. It never changes, and a tile that shows the hottest
    /// value would always show it.
    /// </summary>
    public bool IsLimit => Type == "Temperature" && (Sensor is "Warning Temperature" or "Critical Temperature" or "Temperature Sensor Resolution"
        || Sensor.StartsWith("Thermal Sensor", StringComparison.Ordinal) && Sensor.EndsWith("Limit", StringComparison.Ordinal));
}

/// <summary>
/// Opt-in sensor readings through LibreHardwareMonitorLib 0.9.6 (MPL-2.0). Graphics cards and drives work without
/// extra drivers; processor and mainboard sensors need the signed PawnIO driver, which the app installs only when
/// you choose to (winget namazso.PawnIO). Opened only while the Health page shows sensors.
/// </summary>
public sealed class Sensors : IDisposable
{
    private readonly Computer _computer;

    public Sensors()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMotherboardEnabled = true,
            IsStorageEnabled = true,
            IsMemoryEnabled = true,
            IsControllerEnabled = false,
            IsNetworkEnabled = false,
            IsPsuEnabled = false,
            IsBatteryEnabled = true,
        };
        _computer.Open();
    }

    private const string PawnIoService = @"SYSTEM\CurrentControlSet\Services\PawnIO";

    /// <summary>The PawnIO driver service is registered (CPU and mainboard sensors available).</summary>
    public static bool PawnIoInstalled => IsInstalled(Reg.HklmKeyExists(PawnIoService), Reg.HklmInt(PawnIoService, "DeleteFlag"));

    /// <summary>
    /// An uninstalled driver's service key stays until Windows restarts, marked with DeleteFlag = 1 (seen in the VM after
    /// winget removed PawnIO): that is no longer installed.
    /// </summary>
    public static bool IsInstalled(bool serviceKeyExists, int? deleteFlag) => serviceKeyExists && deleteFlag != 1;

    public IReadOnlyList<SensorReading> Read()
    {
        var list = new List<SensorReading>();
        foreach (var hw in _computer.Hardware) Collect(hw, list);
        return list;
    }

    private static void Collect(IHardware hw, List<SensorReading> list)
    {
        try
        {
            hw.Update();
        }
        catch (Exception ex)
        {
            Log.Warn("sensors", $"{hw.Name}: {ex.Message}");
            return;
        }
        foreach (var s in hw.Sensors.Where(s => s.SensorType is SensorType.Temperature or SensorType.Clock or SensorType.Load or SensorType.Power or SensorType.Fan or SensorType.Voltage))
            list.Add(new SensorReading(hw.Identifier.ToString(), hw.Name, hw.HardwareType.ToString(), s.Name, s.SensorType.ToString(), s.Value, s.Max));
        foreach (var sub in hw.SubHardware) Collect(sub, list);
    }

    public void Dispose() => _computer.Close();
}
