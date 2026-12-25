using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings;

/// <summary>
/// The parts of a scan (<see cref="ScanPart"/>) each check cannot do without. Most checks say themselves that their part
/// could not be read; this table covers what they cannot see: a second part they only look at in passing (a laptop whose
/// chassis was not read is judged as a desktop), and a part that has not answered yet. Without it such a check would pass,
/// or warn, on something nobody read.
/// </summary>
internal static class CheckNeeds
{
    private enum For
    {
        /// <summary>Without the part "passed" and "not for this PC" are not proven. A problem and a note still hold.</summary>
        Passed,

        /// <summary>Without the part only a problem holds.</summary>
        Notes,

        /// <summary>Without the part nothing the check says holds.</summary>
        AnyResult,

        /// <summary>The same, and the check reads it on every PC: that it is missing is said also where the check would be silent.</summary>
        Always,
    }

    private static readonly Dictionary<string, (string Part, For For)[]> Table = new(StringComparer.Ordinal)
    {
        [RefreshRateCheck.Id] = [(ScanPart.Displays, For.Always)],
        [VrrCheck.Id] = [(ScanPart.Displays, For.AnyResult)],
        [EdidRefreshCheck.Id] = [(ScanPart.Displays, For.AnyResult)],
        [MonitorOnIgpuCheck.Id] = [(ScanPart.Displays, For.Always), (ScanPart.Gpu, For.Always), (ScanPart.System, For.AnyResult)],
        [LaptopPanelCheck.Id] = [(ScanPart.Displays, For.AnyResult), (ScanPart.Gpu, For.AnyResult)],
        [BasicDisplayAdapterCheck.Id] = [(ScanPart.Gpu, For.Always), (ScanPart.Displays, For.AnyResult)],
        [NvidiaGlobalCheck.Id] = [(ScanPart.Nvidia, For.AnyResult), (ScanPart.Displays, For.Notes), (ScanPart.NvidiaDisplays, For.Notes)],
        [DlssModelCheck.Id] = [(ScanPart.Nvidia, For.AnyResult), (ScanPart.NvidiaDlss, For.AnyResult), (ScanPart.Software, For.Passed)],
        // An unused graphics unit in the processor is told by its missing display.
        [GpuDriverAgeCheck.Id] = [(ScanPart.Gpu, For.Always), (ScanPart.Displays, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [KnownFaultCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Displays, For.Passed), (ScanPart.Programs, For.Passed), (ScanPart.System, For.Passed)],
        [RebarCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [PcieLinkCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [VideoMemoryCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Memory, For.Notes), (ScanPart.System, For.AnyResult)],
        [IgpuUnusedCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [GpuPreferenceCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Software, For.AnyResult)],
        [AmdAdrenalinCheck.Id] = [(ScanPart.Gpu, For.AnyResult)],

        [TurboDisabledCheck.Id] = [(ScanPart.Power, For.Always)],
        [PowerSaverCheck.Id] = [(ScanPart.Power, For.Always), (ScanPart.System, For.AnyResult)],
        [EnergySaverCheck.Id] = [(ScanPart.Power, For.Always), (ScanPart.System, For.AnyResult)],
        [PowerModeCheck.Id] = [(ScanPart.PowerMode, For.Always), (ScanPart.Power, For.AnyResult)],
        [OnBatteryCheck.Id] = [(ScanPart.Power, For.AnyResult)],
        [BatteryWearCheck.Id] = [(ScanPart.Battery, For.AnyResult)],
        [X3dCheck.Id] = [(ScanPart.Power, For.Passed), (ScanPart.Programs, For.Passed)],
        [ThrottleCheck.Id] = [(ScanPart.Throttle, For.AnyResult), (ScanPart.System, For.Passed)],

        [LowRamCheck.Id] = [(ScanPart.Memory, For.Always)],
        [XmpCheck.Id] = [(ScanPart.Memory, For.Always), (ScanPart.System, For.AnyResult)],
        [DualChannelCheck.Id] = [(ScanPart.Memory, For.Always)],
        [MixedMemoryCheck.Id] = [(ScanPart.Memory, For.Always)],
        [UsableMemoryCheck.Id] = [(ScanPart.Memory, For.Always)],
        [RyzenMemoryCheck.Id] = [(ScanPart.Memory, For.AnyResult), (ScanPart.System, For.AnyResult)],

        [LowDiskSpaceCheck.Id] = [(ScanPart.Storage, For.Always)],
        [SystemOnHddCheck.Id] = [(ScanPart.Storage, For.Always)],
        [GamesOnHddCheck.Id] = [(ScanPart.Storage, For.AnyResult), (ScanPart.Software, For.AnyResult)],
        [TrimCheck.Id] = [(ScanPart.Storage, For.Always), (ScanPart.Trim, For.AnyResult)],
        [SsdFirmwareCheck.Id] = [(ScanPart.Storage, For.Always)],
        [DiskHealthCheck.Id] = [(ScanPart.DiskHealth, For.Always)],
        [NvmeLinkCheck.Id] = [(ScanPart.NvmeLinks, For.Always)],
        [UsbSpeedCheck.Id] = [(ScanPart.Usb, For.Always)],

        [EthernetSpeedCheck.Id] = [(ScanPart.Nics, For.Always)],
        // A cable that is plugged in makes the Wi-Fi band unimportant.
        [WifiBandCheck.Id] = [(ScanPart.Wifi, For.Always), (ScanPart.Nics, For.AnyResult)],

        [BiosAgeCheck.Id] = [(ScanPart.Firmware, For.Always)],
        [MemoryIntegrityCheck.Id] = [(ScanPart.Firmware, For.Always), (ScanPart.Software, For.Passed)],
        [SecureBootCertsCheck.Id] = [(ScanPart.Firmware, For.Always), (ScanPart.SecureBoot, For.AnyResult)],
        [AmdFtpmCheck.Id] = [(ScanPart.Firmware, For.AnyResult), (ScanPart.Tpm, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [ApoCheck.Id] = [(ScanPart.Services, For.AnyResult)],
        [AmdChipsetCheck.Id] = [(ScanPart.Programs, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [VirtualizationCheck.Id] = [(ScanPart.Virtualization, For.Always), (ScanPart.Software, For.Notes)],
        [GameAccessCheck.Id] = [(ScanPart.Firmware, For.Passed), (ScanPart.Software, For.Passed), (ScanPart.Programs, For.Passed), (ScanPart.Virtualization, For.Passed)],

        [OverlaysCheck.Id] = [(ScanPart.Overlays, For.Always)],
        [StartupCountCheck.Id] = [(ScanPart.Startup, For.Always)],
        [UnexpectedRestartCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [HardwareErrorCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [GraphicsResetCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [StorageErrorCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [DriverPolicyCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [ProblemDeviceCheck.Id] = [(ScanPart.Devices, For.Always)],

        [ProtectionCheck.Id] = [(ScanPart.SecurityCenter, For.Always)],
        // In a company its administrators decide: without knowing that, neither a missing update nor a policy is a problem.
        [UpdatesCheck.Id] = [(ScanPart.Updates, For.Always), (ScanPart.Managed, For.AnyResult)],
        [LeftoverCheck.Id] = [(ScanPart.Managed, For.AnyResult)],
        [DefenderExclusionsCheck.Id] = [(ScanPart.Defender, For.Always)],
        [RescueCheck.Id] = [(ScanPart.Recovery, For.Always)],
        [RemoteToolsCheck.Id] = [(ScanPart.RemoteTools, For.Always)],
        [UnusualAutostartCheck.Id] = [(ScanPart.UnusualAutostart, For.Always)],
    };

    /// <summary>
    /// The results of one check as far as the scan has read what they rest on: "could not be read" in place of the others,
    /// marked as <see cref="Finding.StillReading"/> while the part may still answer. Nothing at all for a part that follows
    /// in a moment (<see cref="HardwareProfile.Following"/>).
    /// </summary>
    public static IReadOnlyList<Finding> Judge(string id, IReadOnlyList<Finding> results, HardwareProfile profile)
    {
        if (profile is { ProbeErrors.Count: 0, Following.Count: 0 } || !Table.TryGetValue(id, out var needs)) return results;
        if (needs.Any(n => profile.Following.Contains(n.Part))) return [];
        var missing = needs.Where(n => profile.ProbeFailed(n.Part)).ToList();
        if (missing.Count == 0) return results;

        var worst = missing.Max(n => n.For);
        var kept = results.Where(Holds).ToList();
        if ((kept.Count < results.Count || worst == For.Always && results.Count == 0) && !kept.Any(f => f.Status == FindingStatus.Unknown)) kept.Add(Finding.NotRead(id));
        return missing.Any(n => profile.StillReading.Contains(n.Part)) ? kept.Select(f => f.Status == FindingStatus.Unknown ? f with { StillReading = true } : f).ToList() : kept;

        bool Holds(Finding f) => f.Status switch
        {
            FindingStatus.Unknown => true,
            FindingStatus.Problem => worst < For.AnyResult,
            FindingStatus.Info => worst < For.Notes,
            _ => false,
        };
    }
}
