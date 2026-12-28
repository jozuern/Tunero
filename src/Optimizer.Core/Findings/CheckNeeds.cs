using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings;

/// <summary>
/// The parts of a scan (<see cref="ScanPart"/>) each check cannot do without. Most checks say themselves that their part
/// could not be read; this table covers what they cannot see: a second part they only look at in passing (a laptop whose
/// chassis was not read is judged as a desktop), and a part that has not answered yet. Without it such a check would pass,
/// or warn, on something nobody read. Name every part a check reads: the test WithoutAPartNothingIsInvented runs all of them on
/// the sample PCs without each part and finds the one that is missing here.
/// </summary>
public static class CheckNeeds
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
        // On battery Windows lowers the rate of a laptop's panel itself.
        [RefreshRateCheck.Id] = [(ScanPart.Displays, For.Always), (ScanPart.Power, For.AnyResult)],
        [VrrCheck.Id] = [(ScanPart.Displays, For.AnyResult), (ScanPart.Nvidia, For.AnyResult), (ScanPart.NvidiaDisplays, For.AnyResult)],
        [EdidRefreshCheck.Id] = [(ScanPart.Displays, For.AnyResult)],
        [MonitorOnIgpuCheck.Id] = [(ScanPart.Displays, For.Always), (ScanPart.Gpu, For.Always), (ScanPart.System, For.AnyResult)],
        [LaptopPanelCheck.Id] = [(ScanPart.Displays, For.AnyResult), (ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [BasicDisplayAdapterCheck.Id] = [(ScanPart.Gpu, For.Always), (ScanPart.Displays, For.AnyResult)],
        [NvidiaGlobalCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Nvidia, For.AnyResult), (ScanPart.Displays, For.AnyResult), (ScanPart.NvidiaDisplays, For.AnyResult)],
        [DlssModelCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Nvidia, For.AnyResult), (ScanPart.NvidiaDlss, For.AnyResult), (ScanPart.Software, For.Passed)],
        // An unused graphics unit in the processor is told by its missing display.
        [GpuDriverAgeCheck.Id] = [(ScanPart.Gpu, For.Always), (ScanPart.Displays, For.AnyResult), (ScanPart.System, For.AnyResult)],
        // Some faults only show with a certain screen or program: without knowing those a serious one can be missing, not one too many.
        [KnownFaultCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult), (ScanPart.Firmware, For.Passed), (ScanPart.Displays, For.Notes), (ScanPart.Programs, For.Notes)],
        // With Windows on an MBR drive the page has to warn first: after the change in the BIOS it would not start.
        [RebarCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult), (ScanPart.Cpu, For.AnyResult), (ScanPart.Firmware, For.AnyResult)],
        [PcieLinkCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult), (ScanPart.Throttle, For.AnyResult)],
        [VideoMemoryCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Memory, For.Notes), (ScanPart.System, For.AnyResult)],
        [IgpuUnusedCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Displays, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [GpuPreferenceCheck.Id] = [(ScanPart.Gpu, For.AnyResult), (ScanPart.Software, For.AnyResult)],
        [AmdAdrenalinCheck.Id] = [(ScanPart.Gpu, For.AnyResult)],

        [TurboDisabledCheck.Id] = [(ScanPart.Power, For.Always)],
        [PowerSaverCheck.Id] = [(ScanPart.Power, For.Always), (ScanPart.System, For.AnyResult)],
        [EnergySaverCheck.Id] = [(ScanPart.Power, For.Always), (ScanPart.System, For.AnyResult)],
        [PowerModeCheck.Id] = [(ScanPart.PowerMode, For.Always), (ScanPart.Power, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [OnBatteryCheck.Id] = [(ScanPart.Power, For.AnyResult), (ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [BatteryWearCheck.Id] = [(ScanPart.Battery, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [X3dCheck.Id] = [(ScanPart.Cpu, For.AnyResult), (ScanPart.System, For.AnyResult), (ScanPart.Power, For.AnyResult), (ScanPart.Programs, For.AnyResult)],
        [ThrottleCheck.Id] = [(ScanPart.Throttle, For.AnyResult), (ScanPart.System, For.AnyResult)],
        // How many threads a program keeps busy: on a processor with many of them a small share is a whole one.
        [BackgroundCpuCheck.Id] = [(ScanPart.Cpu, For.AnyResult)],
        // The two rules of MicrocodeCheck, each with a page of its own.
        ["A.raptorlake"] = [(ScanPart.Cpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        ["A.arrowlake"] = [(ScanPart.Cpu, For.AnyResult), (ScanPart.System, For.AnyResult)],

        [LowRamCheck.Id] = [(ScanPart.Memory, For.Always)],
        // How fast the memory may run is up to the processor and the board.
        [XmpCheck.Id] = [(ScanPart.Memory, For.Always), (ScanPart.System, For.AnyResult), (ScanPart.Cpu, For.AnyResult), (ScanPart.Firmware, For.AnyResult)],
        [DualChannelCheck.Id] = [(ScanPart.Memory, For.Always), (ScanPart.System, For.AnyResult), (ScanPart.Cpu, For.AnyResult), (ScanPart.Gpu, For.AnyResult)],
        [MixedMemoryCheck.Id] = [(ScanPart.Memory, For.Always), (ScanPart.System, For.AnyResult)],
        [UsableMemoryCheck.Id] = [(ScanPart.Memory, For.Always), (ScanPart.System, For.AnyResult), (ScanPart.Gpu, For.AnyResult)],
        [RyzenMemoryCheck.Id] = [(ScanPart.Memory, For.AnyResult), (ScanPart.System, For.AnyResult), (ScanPart.Cpu, For.AnyResult)],

        // A full drive with games on it is a problem, one with copies a note.
        [LowDiskSpaceCheck.Id] = [(ScanPart.Storage, For.Always), (ScanPart.Software, For.Notes)],
        [SystemOnHddCheck.Id] = [(ScanPart.Storage, For.Always), (ScanPart.System, For.AnyResult)],
        [GamesOnHddCheck.Id] = [(ScanPart.Storage, For.AnyResult), (ScanPart.Software, For.AnyResult)],
        [TrimCheck.Id] = [(ScanPart.Storage, For.Always), (ScanPart.Trim, For.AnyResult)],
        [SsdFirmwareCheck.Id] = [(ScanPart.Storage, For.Always), (ScanPart.System, For.AnyResult)],
        [DiskHealthCheck.Id] = [(ScanPart.DiskHealth, For.Always), (ScanPart.System, For.AnyResult)],
        [NvmeLinkCheck.Id] = [(ScanPart.NvmeLinks, For.Always), (ScanPart.System, For.AnyResult)],
        [UsbSpeedCheck.Id] = [(ScanPart.Usb, For.Always), (ScanPart.System, For.AnyResult)],

        [EthernetSpeedCheck.Id] = [(ScanPart.Nics, For.Always), (ScanPart.Power, For.AnyResult)],
        // A cable that is plugged in makes the Wi-Fi band unimportant.
        [WifiBandCheck.Id] = [(ScanPart.Wifi, For.Always), (ScanPart.Nics, For.AnyResult)],

        [BiosAgeCheck.Id] = [(ScanPart.Firmware, For.Always), (ScanPart.System, For.AnyResult)],
        [MemoryIntegrityCheck.Id] = [(ScanPart.Firmware, For.Always), (ScanPart.Software, For.Notes)],
        [SecureBootCertsCheck.Id] = [(ScanPart.Firmware, For.Always), (ScanPart.SecureBoot, For.AnyResult), (ScanPart.Elevation, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [AmdFtpmCheck.Id] =
        [
            (ScanPart.Cpu, For.AnyResult), (ScanPart.Firmware, For.AnyResult), (ScanPart.Agesa, For.AnyResult), (ScanPart.Tpm, For.AnyResult), (ScanPart.System, For.AnyResult),
        ],
        [ApoCheck.Id] = [(ScanPart.Cpu, For.AnyResult), (ScanPart.Services, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [AmdChipsetCheck.Id] = [(ScanPart.Cpu, For.AnyResult), (ScanPart.Programs, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [VirtualizationCheck.Id] = [(ScanPart.Virtualization, For.Always), (ScanPart.Software, For.Notes), (ScanPart.Cpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        // The page lists the steps for everything that is missing: one part less, and it names the wrong ones.
        [GameAccessCheck.Id] =
        [
            (ScanPart.Firmware, For.AnyResult), (ScanPart.AcpiTables, For.AnyResult), (ScanPart.Software, For.AnyResult), (ScanPart.Programs, For.AnyResult),
            (ScanPart.Virtualization, For.AnyResult), (ScanPart.System, For.AnyResult),
        ],

        [OverlaysCheck.Id] = [(ScanPart.Overlays, For.Always)],
        [StartupCountCheck.Id] = [(ScanPart.Startup, For.Always)],
        [UnexpectedRestartCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [HardwareErrorCheck.Id] = [(ScanPart.EventLogs, For.Always), (ScanPart.System, For.AnyResult)],
        [GraphicsResetCheck.Id] = [(ScanPart.EventLogs, For.Always), (ScanPart.Gpu, For.AnyResult), (ScanPart.System, For.AnyResult)],
        // An error of a USB drive is often its cable: which drive it is comes from the list of drives.
        [StorageErrorCheck.Id] = [(ScanPart.EventLogs, For.Always), (ScanPart.Storage, For.AnyResult), (ScanPart.System, For.AnyResult)],
        [DriverPolicyCheck.Id] = [(ScanPart.EventLogs, For.Always)],
        [ProblemDeviceCheck.Id] = [(ScanPart.Devices, For.Always)],

        [ProtectionCheck.Id] = [(ScanPart.SecurityCenter, For.Always)],
        // In a company its administrators decide: without knowing that, neither a missing update nor a policy is a problem.
        [UpdatesCheck.Id] = [(ScanPart.Updates, For.Always), (ScanPart.Managed, For.AnyResult)],
        // Defender turned off is no leftover where another program protects the PC.
        [LeftoverCheck.Id] = [(ScanPart.Managed, For.AnyResult), (ScanPart.SecurityCenter, For.AnyResult), (ScanPart.Defender, For.AnyResult)],
        [DefenderExclusionsCheck.Id] = [(ScanPart.Defender, For.Always)],
        [RescueCheck.Id] = [(ScanPart.Recovery, For.Always)],
        [RemoteToolsCheck.Id] = [(ScanPart.RemoteTools, For.Always)],
        [UnusualAutostartCheck.Id] = [(ScanPart.UnusualAutostart, For.Always)],
    };

    /// <summary>
    /// A part this check needs was not read, or not yet. A problem that is gone in such a scan is not solved: a check can be
    /// silent without its part, and then nothing says that it did not look.
    /// </summary>
    public static bool IsMissing(string id, HardwareProfile profile) =>
        Table.TryGetValue(id, out var needs) && needs.Any(n => profile.ProbeFailed(n.Part) || profile.Following.Contains(n.Part));

    /// <summary>The checks that lack a part and have no result that says so.</summary>
    internal static IEnumerable<string> NotLookedAt(IReadOnlyList<Finding> results, HardwareProfile profile) =>
        profile is { ProbeErrors.Count: 0, Following.Count: 0 } ? [] : Table.Keys.Where(id => IsMissing(id, profile) && results.All(f => f.Id != id));

    /// <summary>
    /// The results of one check as far as the scan has read what they rest on: "could not be read" in place of the others,
    /// marked as <see cref="Finding.StillReading"/> while the part may still answer. Nothing at all for a part that follows
    /// in a moment (<see cref="HardwareProfile.Following"/>).
    /// </summary>
    internal static IReadOnlyList<Finding> Judge(string id, IReadOnlyList<Finding> results, HardwareProfile profile)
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
