namespace Optimizer.Core.Hardware.Probes;

/// <param name="HypervisorPresent">Win32_ComputerSystem.HypervisorPresent: Windows runs a hypervisor (memory integrity, Hyper-V).</param>
/// <param name="CpuSupport">Win32_Processor.VMMonitorModeExtensions: the processor has Intel VT-x or AMD-V.</param>
/// <param name="FirmwareEnabled">Win32_Processor.VirtualizationFirmwareEnabled: the firmware turned the extensions on.</param>
public sealed record VirtualizationInfo(bool HypervisorPresent, bool CpuSupport, bool FirmwareEnabled)
{
    /// <summary>
    /// With a hypervisor running, Windows reports both processor flags as false (the hypervisor hides them), so a running
    /// hypervisor alone proves virtualization is on.
    /// </summary>
    public bool Enabled => HypervisorPresent || FirmwareEnabled;
}

/// <summary>
/// One unexpected shutdown (Kernel-Power event 41, or Windows' crash report where that is missing), at the time of the
/// start after it. BugcheckCode is the Stop error (0 = none recorded); PowerButton = held down to turn off.
/// </summary>
public sealed record UnexpectedShutdown(DateTime Time, uint BugcheckCode, bool PowerButton)
{
    /// <summary>Windows crashed (blue screen). A long press of the power button can be stored as a Stop code too, and is none.</summary>
    public bool IsStopError => BugcheckCode is not (0 or Catalog.StopCodeCatalog.PowerButtonHeld);
}

/// <summary>Whether hardware virtualization is on (WMI, read only). The event logs are read by <see cref="Stability.StabilityReader"/>.</summary>
public static class StabilityProbe
{
    public static VirtualizationInfo ReadVirtualization()
    {
        var cpu = Wmi.Query("SELECT VMMonitorModeExtensions, VirtualizationFirmwareEnabled FROM Win32_Processor").FirstOrDefault() ?? [];
        var cs = Wmi.Query("SELECT HypervisorPresent FROM Win32_ComputerSystem").FirstOrDefault() ?? [];
        return new VirtualizationInfo(cs.Bool("HypervisorPresent") == true, cpu.Bool("VMMonitorModeExtensions") == true, cpu.Bool("VirtualizationFirmwareEnabled") == true);
    }
}
