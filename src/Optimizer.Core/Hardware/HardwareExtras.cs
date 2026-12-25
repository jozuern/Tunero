using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware;

/// <summary>Additional facts for advisor checks. Every field is optional: null/empty means "could not read".</summary>
public sealed record HardwareExtras
{
    public string? TpmManufacturer { get; init; }
    public Version? Agesa { get; init; }

    /// <summary>The SMBIOS string the AGESA version was read from (e.g. "AGESA ComboAM4v2PI 1.2.0.7").</summary>
    public string? AgesaSource { get; init; }

    /// <summary>TRIM setting for NTFS (F18); null when the registry could not be read.</summary>
    public TrimSetting? Trim { get; init; }
    public SecureBootCerts? SecureBootCerts { get; init; }
    public Guid? PowerOverlay { get; init; }
    public IReadOnlyList<NicDetail> Nics { get; init; } = [];
    public IReadOnlyList<Wlan.Connection> Wifi { get; init; } = [];
    public IReadOnlyList<NvmeLink> NvmeLinks { get; init; } = [];
    public IReadOnlyList<string> RunningOverlays { get; init; } = [];

    /// <summary>The running processes could not be listed (F14 is then unknown, not "none").</summary>
    public bool OverlaysUnread { get; init; }
    public IReadOnlySet<string> ServicesPresent { get; init; } = new HashSet<string>();
    public NvidiaInfo? Nvidia { get; init; }

    /// <summary>Display names of installed programs (Uninstall keys), for chipset and tool checks.</summary>
    public IReadOnlyList<Probes.InstalledProgram> Programs { get; init; } = [];

    /// <summary>Graphics cards and network adapters with their interrupt capabilities (MSI mode tweak).</summary>
    public IReadOnlyList<MsiDevice> MsiDevices { get; init; } = [];

    /// <summary>
    /// A profile of Edge is signed in with a personal Microsoft account, where Edge ignores part of its policies; null when
    /// that is not known (<see cref="Probes.EdgeProfiles"/>).
    /// </summary>
    public bool? EdgeMicrosoftProfile { get; init; }

    /// <summary>Third-party programs enabled at logon (Run keys, Startup folders, logon tasks), for F16. Null = not read.</summary>
    public IReadOnlyList<string>? StartupPrograms { get; init; }

    /// <summary>Hardware virtualization state (A.virtualization); null when it could not be read.</summary>
    public Probes.VirtualizationInfo? Virtualization { get; init; }

    /// <summary>Unexpected shutdowns of the last 30 days (Kernel-Power event 41), newest first; null when the System log could not be read.</summary>
    public IReadOnlyList<Probes.UnexpectedShutdown>? UnexpectedShutdowns { get; init; }

    /// <summary>What else the event logs say about faults and changes of the last 30 days; null when they could not be read in time.</summary>
    public Stability.StabilityData? Stability { get; init; }

    /// <summary>Tunero's own changes of the last 30 days, to compare faults with; null: not asked for (the scan of a command line run).</summary>
    public IReadOnlyList<Stability.OwnChange>? OwnChanges { get; init; }

    /// <summary>Devices that are connected and do not work (A.problemDevices); null when the device manager did not answer.</summary>
    public IReadOnlyList<Probes.ProblemDevice>? ProblemDevices { get; init; }

    /// <summary>Connected devices that can run at USB 3 speed (A.usbSpeed); null when the USB hubs did not answer.</summary>
    public IReadOnlyList<Probes.UsbDevice>? UsbDevices { get; init; }

    /// <summary>What Windows wrote down about the battery and sleep in the last 30 days; null on a PC without a battery or when it was not read.</summary>
    public Stability.PowerHistory? PowerHistory { get; init; }

    /// <summary>Drive health (F28); empty when Storage Management could not be read (<see cref="DiskHealthUnread"/>).</summary>
    public IReadOnlyList<Tools.DiskHealth> DiskHealth { get; init; } = [];

    /// <summary>Storage Management failed or did not answer in time: F28 is unknown, not missing.</summary>
    public bool DiskHealthUnread { get; init; }

    /// <summary>CPU use per process over a 3 second window during the scan (F11). Null = not sampled.</summary>
    public IReadOnlyList<Tools.ProcessCpu>? BackgroundCpu { get; init; }

    /// <summary>Whether this PC is protected and could be rescued (the P.* checks); null when that was not read.</summary>
    public ProtectionInfo? Protection { get; init; }

    /// <summary>The throttle check under load the processor is judged by (F23, <see cref="Tools.HealthStore.Judged"/>). Null = never measured, or only tests that were stopped.</summary>
    public Tools.ThrottleResult? LastThrottle { get; init; }

    /// <summary>The throttle check before <see cref="LastThrottle"/>, to compare with (after cleaning the fans, say).</summary>
    public Tools.ThrottleResult? PreviousThrottle { get; init; }

    /// <summary>The throttle check with a game or another program that counts, also when <see cref="LastThrottle"/> is a cooling test: only it says something about the graphics card.</summary>
    public Tools.ThrottleResult? LastGameThrottle { get; init; }

    /// <summary>The newest throttle check that can say something about the graphics card.</summary>
    public Tools.ThrottleResult? GraphicsThrottle => LastThrottle is { OwnLoad: false } ? LastThrottle : LastGameThrottle;
}

/// <summary>A physical network adapter with its driver keywords (class key under {4d36e972-e325-11ce-bfc1-08002be10318}).</summary>
public sealed record NicDetail(
    string Id,
    string Name,
    string Description,
    string Type,
    bool IsUp,
    long SpeedBps,
    int? MaxSpeedMbps,
    string? ClassKey,
    IReadOnlyDictionary<string, string> Keywords,
    IReadOnlyDictionary<string, IReadOnlyList<string>> AllowedValues)
{
    /// <summary>PnP instance id (PCI\... or USB\...) from the class key.</summary>
    public string? DeviceInstanceId { get; init; }

    /// <summary>The class key's Characteristics value (NCF_* flags of the driver).</summary>
    public int Characteristics { get; init; }

    /// <summary>
    /// A real network card (PCI or USB device). Virtual miniports also have class keys and report themselves as Ethernet:
    /// Hyper-V vEthernet (ROOT\VMS_MP), WAN Miniport (SWD\MSRRAS), Wintun (SWD\Wintun), Kernel Debug NIC (ROOT\KDNIC).
    /// </summary>
    public bool IsPhysical => Actions.NicAdapters.IsPhysical(Characteristics, DeviceInstanceId);
}

/// <summary>
/// HKLM\SYSTEM\CurrentControlSet\Control\FileSystem DisableDeleteNotification (NTFS). Null = value not set, which means
/// TRIM is on: "For systems using NTFS, trim is enabled by default unless an administrator disables it" (fsutil behavior).
/// </summary>
public sealed record TrimSetting(int? DisableDeleteNotification)
{
    public bool TrimOn => DisableDeleteNotification != 1;
}

/// <summary>
/// A PCI device that can use message-signaled interrupts: DEVPKEY_PciDevice_InterruptSupport bit 1 = MSI, bit 2 = MSI-X.
/// <see cref="MsiSupportedValue"/> is the registry override (null = not set, the driver's INF decides).
/// </summary>
public sealed record MsiDevice(string InstanceId, string Name, string Kind, uint? InterruptSupport, uint? MessageMaximum, uint? MsiSupportedValue)
{
    public bool SupportsMsi => InterruptSupport is { } s && (s & 0x6) != 0;
}

/// <summary>PCIe link of an NVMe controller and of the port above it.</summary>
public sealed record NvmeLink(string Disk, string PnpId, PcieLink? Link, PcieLink? Port);

/// <summary>NVIDIA driver state (global profile values and per-display VRR), read through NVAPI.</summary>
public sealed record NvidiaInfo(
    string? DriverVersion,
    uint? FrameRateLimit,
    uint? VSyncMode,
    uint? PowerMode,
    uint? BatteryBoostFps,
    uint? GsyncGlobalMode,
    IReadOnlyDictionary<string, NvidiaVrr> Vrr)
{
    /// <summary>
    /// False when the global profile could not be read (the driver settings would not open, or a setting returned an
    /// error): the frame rate limit, V-Sync and power mode are then unknown, not the driver defaults.
    /// </summary>
    public bool SettingsRead { get; init; } = true;

    /// <summary>
    /// Somebody set "Enable G-SYNC globally" in the NVIDIA App or Control Panel; false: <see cref="GsyncGlobalMode"/> is what the
    /// driver came with, or nothing is stored.
    /// </summary>
    public bool GsyncSetByUser { get; init; }

    /// <summary>
    /// "VRR requested state", which NVIDIA's programs write together with <see cref="GsyncGlobalMode"/>. What tells them apart is
    /// not documented, so an "off" the two do not agree on is not reported as off.
    /// </summary>
    public uint? GsyncRequestState { get; init; }

    /// <summary>The screens were off while the display state was read.</summary>
    public bool ScreensOff { get; init; }

    /// <summary>Where the driver replaces a game's DLSS model: the global profile and the profiles of installed games. Null = not read.</summary>
    public IReadOnlyList<DlssOverride>? DlssOverrides { get; init; }

    /// <summary>
    /// G-SYNC works in windowed games as well (true) or only in full screen ones (false: the driver's default); null when the
    /// setting is neither.
    /// </summary>
    public bool? GsyncInWindows => GsyncGlobalMode switch
    {
        Interop.Nvapi.VrrModeFullScreenAndWindowed => true,
        null or Interop.Nvapi.VrrModeFullScreen => false,
        _ => null,
    };

    /// <summary>
    /// Whether G-SYNC is on for a display. The only documented "off" is the driver setting "Enable G-SYNC globally" at 0; its
    /// default is full screen only, so a setting nobody changed is not "off". NVAPI's mode bit marks the displays where the
    /// setting is in effect (seen on real PCs, NVIDIA does not say so). Without it: G-SYNC Compatible displays have a second
    /// switch per model in the NVIDIA Control Panel, and we know of no value that tells it. A setting somebody turned on is
    /// then "not in effect here"; one nobody touched says nothing. While the screens are off NVAPI answers 0 for every bit.
    /// </summary>
    public GsyncState Gsync(string gdiName) =>
        !Vrr.TryGetValue(gdiName, out var v) ? GsyncState.Unknown
        : v.Active ? GsyncState.On
        : ScreensOff && v is { Possible: false, Requested: false, InVrrMode: false } ? GsyncState.Unknown
        : !v.Possible ? GsyncState.NotPossible
        : GsyncGlobalMode == Interop.Nvapi.VrrModeOff ? GsyncRequestState is null or Interop.Nvapi.VrrModeOff ? GsyncState.Off : GsyncState.Unknown
        : v.AdaptiveSyncDisabled ? GsyncState.OffForMonitor
        : v.InVrrMode ? GsyncState.On
        : GsyncSetByUser ? GsyncState.NotInEffect
        : GsyncState.Unknown;
}

public enum GsyncState
{
    Unknown,
    NotPossible,

    /// <summary>Turned off in the driver, for every display.</summary>
    Off,

    /// <summary>On in the driver, but adaptive sync is disabled for this monitor.</summary>
    OffForMonitor,

    /// <summary>Somebody turned it on in the driver, and this monitor does not seem to use it.</summary>
    NotInEffect,
    On,
}

/// <summary>A driver profile that replaces the DLSS model of the games it is for.</summary>
/// <param name="Profile">"global", or the path of a game's exe.</param>
/// <param name="Game">The game's name; null for the global profile.</param>
/// <param name="Preset">NGX_DLSS_SR_OVERRIDE_RENDER_PRESET_SELECTION: A = 1, B = 2 and so on; 0xFFFFFF = the latest.</param>
public sealed record DlssOverride(string Profile, string? Game, uint Preset);

/// <summary>
/// The VRR bits NVAPI reports for a display. Active = a game uses it at this moment (0 on the desktop with G-SYNC set to full
/// screen only), Possible = display and connection support it. Whether G-SYNC is on: <see cref="NvidiaInfo.Gsync"/>.
/// </summary>
public sealed record NvidiaVrr(bool Active, bool Possible, bool Requested, bool InVrrMode)
{
    /// <summary>The driver says adaptive sync is disabled for this display; false also when it has none.</summary>
    public bool AdaptiveSyncDisabled { get; init; }
}
