using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware;

public enum Vendor { Unknown, Intel, Amd, Nvidia, Microsoft, Qualcomm, Other }

public static class VendorNames
{
    /// <summary>The maker's own spelling ("NVIDIA", "AMD"); null for Unknown and Other.</summary>
    public static string? Name(this Vendor v) => v switch
    {
        Vendor.Nvidia => "NVIDIA", Vendor.Amd => "AMD", Vendor.Intel => "Intel", Vendor.Microsoft => "Microsoft", Vendor.Qualcomm => "Qualcomm",
        _ => null,
    };

    /// <summary>The key of a graphics vendor in the catalog tables (gpu.json, bios.json): "nvidia", "amd", "intel"; null for others.</summary>
    public static string? CatalogKey(this Vendor v) => v switch { Vendor.Nvidia => "nvidia", Vendor.Amd => "amd", Vendor.Intel => "intel", _ => null };
}

/// <summary>Everything the scanner collected. Each section is null when its probe failed (-> findings report Unknown).</summary>
public sealed record HardwareProfile
{
    public required BuildInfo Os { get; init; }
    public ElevationInfo? Elevation { get; init; }
    public ManagedDeviceInfo? Managed { get; init; }
    public CpuInfo? Cpu { get; init; }
    public IReadOnlyList<GpuInfo>? Gpus { get; init; }
    public MemoryInfo? Memory { get; init; }
    public IReadOnlyList<DisplayInfo>? Displays { get; init; }
    public FirmwareInfo? Firmware { get; init; }
    public PowerInfo? Power { get; init; }
    public StorageInfo? Storage { get; init; }
    public IReadOnlyList<NetworkAdapterInfo>? Network { get; init; }
    public SoftwareInfo? Software { get; init; }
    public SystemInfo? System { get; init; }

    /// <summary>Battery capacity (design vs. full charge); null without a battery or usable driver data.</summary>
    public Probes.BatteryHealth? Battery { get; init; }

    /// <summary>Data for the advisor and network checks (NIC capabilities, Wi-Fi band, NVMe links, Secure Boot certificates, NVIDIA state).</summary>
    public HardwareExtras? Extras { get; init; }

    /// <summary>Probe name -> error message, for the Hardware page and the log.</summary>
    public IReadOnlyDictionary<string, string> ProbeErrors { get; init; } = new Dictionary<string, string>();

    public bool IsLaptop => System?.IsLaptop ?? false;

    /// <summary>
    /// The parts (<see cref="ScanPart"/>) among <see cref="ProbeErrors"/> that may still answer: the window shows the other
    /// results without them, and theirs when they come. Empty in a report and on the command line, which wait.
    /// </summary>
    public IReadOnlySet<string> StillReading { get; init; } = new HashSet<string>();

    /// <summary>
    /// The parts the first result of the window did not wait for. They follow a moment later, so nothing says yet that they
    /// are missing: their checks have no result, and none of them has passed.
    /// </summary>
    public IReadOnlySet<string> Following { get; init; } = new HashSet<string>();

    /// <summary>The part of the scan (<see cref="ScanPart"/>, its name in <see cref="ProbeErrors"/>) failed, timed out or is still being read.</summary>
    public bool ProbeFailed(string probe) => ProbeErrors.ContainsKey(probe);

    /// <summary>The part has not answered yet: "still being read", never "could not be read".</summary>
    public bool IsBeingRead(string part) => StillReading.Contains(part) || Following.Contains(part);
}

public sealed record SystemInfo(string Manufacturer, string Model, IReadOnlyList<int> ChassisTypes, bool HasBattery, bool LidPresent, bool HypervisorPresent)
{
    /// <summary>The product family ("Legion 7 16ACHg6"): Lenovo's model is only a type code such as 82L5.</summary>
    public string Family { get; init; } = "";

    private static readonly HashSet<int> LaptopChassis = [8, 9, 10, 11, 14, 30, 31, 32];
    public bool IsLaptop => HasBattery && (LidPresent || ChassisTypes.Any(LaptopChassis.Contains));

    /// <summary>
    /// A virtual machine (Hyper-V and Azure, VMware, VirtualBox, QEMU/KVM, Xen, Parallels, Amazon EC2, Google Compute Engine), from the maker and model the firmware
    /// reports. Not HypervisorPresent: that is also true on a real PC with memory integrity or Hyper-V on.
    /// </summary>
    public bool IsVirtualMachine =>
        (Manufacturer == "Microsoft Corporation" && Model == "Virtual Machine") ||
        // The whole name: "Xen" is also in XENIA, a gaming laptop of ADATA.
        Manufacturer.Trim().Equals("Xen", StringComparison.OrdinalIgnoreCase) ||
        VirtualMakers.Any(v => Manufacturer.Contains(v, StringComparison.OrdinalIgnoreCase) || Model.Contains(v, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] VirtualMakers = ["VMware", "VirtualBox", "innotek", "QEMU", "KVM", "Parallels", "Bochs", "Amazon EC2", "Google Compute Engine"];
}

// ---------------- CPU ----------------
public sealed record CacheDomain(int Level, long SizeBytes, ulong Mask, int Group);

public sealed record CpuInfo(
    string Name,
    Vendor Vendor,
    int Family,
    int Model,
    int Stepping,
    int Cores,
    int Threads,
    int MaxClockMhz,
    string Socket,
    uint? MicrocodeCurrent,
    uint? MicrocodeBios,
    string MicrocodeSource,
    IReadOnlyList<CacheDomain> L3Domains,
    IReadOnlyDictionary<int, int> CoresByEfficiencyClass)
{
    /// <summary>Hybrid = more than one efficiency class (via EfficiencyClass, not by model).</summary>
    public bool IsHybrid => CoresByEfficiencyClass.Count > 1;

    public int PerformanceCores => CoresByEfficiencyClass.Count == 0 ? Cores : CoresByEfficiencyClass[CoresByEfficiencyClass.Keys.Max()];

    /// <summary>The name for headings and tiles: "Intel Core i7-9700K" instead of "Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz".</summary>
    public string ShortName => Shorten(Name);

    /// <summary>
    /// Drops what the processor's brand string adds to the model: trademark signs, the clock after "@", "CPU", and the
    /// "8-Core Processor" of AMD. A name that would come out empty stays as it is.
    /// </summary>
    public static string Shorten(string name)
    {
        var s = HardwareNames.WithoutTrademarks(name);
        var at = s.IndexOf('@');
        if (at >= 0) s = s[..at];
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !w.Equals("CPU", StringComparison.OrdinalIgnoreCase) && !w.Equals("Processor", StringComparison.OrdinalIgnoreCase)
                && !(w.EndsWith("-Core", StringComparison.OrdinalIgnoreCase) && char.IsDigit(w[0]))));
        return s.Length > 0 ? s : name.Trim();
    }
}

/// <summary>What brand strings of processors and graphics adapters add to the model name.</summary>
public static class HardwareNames
{
    /// <summary>
    /// Without trademark signs ("(R)", "(TM)", the registered and trade mark characters), with single spaces: "Intel(R)
    /// Graphics" reads "Intel Graphics". A name that would come out empty stays as it is.
    /// </summary>
    public static string WithoutTrademarks(string name)
    {
        var s = name.Replace("(R)", " ", StringComparison.OrdinalIgnoreCase).Replace("(TM)", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("\u00AE", " ").Replace("\u2122", " ");
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 0 ? s : name.Trim();
    }
}

// ---------------- GPU ----------------
public enum GpuKind { Discrete, Integrated, Basic, Virtual, Unknown }

public enum TriState { Unknown, No, Yes }

public sealed record PcieLink(int? CurrentGen, int? CurrentWidth, int? MaxGen, int? MaxWidth)
{
    /// <summary>
    /// What a link can carry, as a plain number: each generation doubles the speed of a lane (x16 of PCIe 1.0 is 16, x8
    /// of 5.0 and x16 of 4.0 are 128). Null when a part is not known.
    /// </summary>
    public static int? Bandwidth(int? gen, int? width) => gen is { } g and >= 1 and <= 8 && width is { } w and > 0 ? w << (g - 1) : null;

    public static int? SpeedCodeToGen(uint? code) => code is >= 1 and <= 7 ? (int)code : null;

    /// <summary>A link as a fact shows it ("Gen 4 x16", "Gen ? x4"); "@unknown" when neither part is known.</summary>
    public static string Format(int? gen, int? width) =>
        gen is null && width is null ? "@unknown"
        : $"Gen {gen?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"} x{width?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"}";
}

public sealed record GpuInfo(
    string Name,
    Vendor Vendor,
    string PnpDeviceId,
    string? DriverVersion,
    DateTime? DriverDate,
    string? InfFile,
    string? DriverProvider,
    long? VramBytes,
    GpuKind Kind,
    long? LargestBarBytes,
    PcieLink? CardLink,
    PcieLink? PlatformPortLink,
    int SwitchHopsSkipped,
    TriState HagsEnabled)
{
    /// <summary>The name for headings and tiles, as the processor's: "Intel Graphics" instead of "Intel(R) Graphics".</summary>
    public string ShortName => HardwareNames.WithoutTrademarks(Name);

    public string? NvidiaDriverVersion => Vendor == Vendor.Nvidia ? NvidiaVersion(DriverVersion) : null;

    /// <summary>Windows driver version -> NVIDIA version: 32.0.15.6094 -> 560.94 (last five digits).</summary>
    public static string? NvidiaVersion(string? windowsVersion)
    {
        if (string.IsNullOrEmpty(windowsVersion)) return null;
        var parts = windowsVersion.Split('.');
        if (parts.Length < 4) return null;
        var digits = parts[2] + parts[3].PadLeft(4, '0');
        if (digits.Length < 5 || !digits.All(char.IsAsciiDigit)) return null;
        var last5 = digits[^5..];
        return $"{int.Parse(last5[..3])}.{last5[3..]}";
    }
}

// ---------------- Memory ----------------
public sealed record MemoryModule(
    long CapacityBytes,
    int? SpeedMts,
    int? ConfiguredMts,
    string PartNumber,
    string Manufacturer,
    string DeviceLocator,
    string BankLabel,
    int SmbiosMemoryType,
    int FormFactor)
{
    public string Type => SmbiosMemoryType switch
    {
        26 => "DDR4",
        34 => "DDR5",
        24 => "DDR3",
        35 => "LPDDR5",
        30 => "LPDDR4",
        _ => "Unknown",
    };

    /// <summary>The type for a line of text; empty when the firmware names none (virtual machines), so the line leaves it out.</summary>
    public string KnownType => Type == "Unknown" ? "" : Type;
}

/// <param name="TotalBytes">The installed amount: what the profile rules and the low memory check go by.</param>
public sealed record MemoryInfo(long TotalBytes, IReadOnlyList<MemoryModule> Modules)
{
    /// <summary>"DIMM_A2: G.Skill F5-6000J3038F16G, 16 GB DDR5", without what the firmware does not name.</summary>
    public string Describe(MemoryModule module) => $"{SlotOf(module)}: " + string.Join(", ",
        new[] { $"{module.Manufacturer} {module.PartNumber.Trim()}".Trim(), $"{module.CapacityBytes >> 30} GB {module.KnownType}".Trim() }.Where(part => part.Length > 0));

    /// <summary>What Windows can use of it; the rest is reserved by the hardware or lost (A.usableMemory). Null when not read.</summary>
    public long? UsableBytes { get; init; }

    /// <summary>What Windows and the programs used while the scan ran; null when not read.</summary>
    public long? InUseBytes { get; init; }

    /// <summary>Memory slots the firmware reports; null when it does not say. Soldered memory counts as slots on many laptops.</summary>
    public int? Slots { get; init; }

    /// <summary>The slot of a module: "DIMM_A2", or "DIMM 1 (P0 CHANNEL A)" on a board that numbers its slots per channel.</summary>
    public string SlotOf(MemoryModule module) =>
        module.BankLabel.Length > 0 && Modules.Any(m => m.DeviceLocator == module.DeviceLocator && m.BankLabel != module.BankLabel) ? $"{module.DeviceLocator} ({module.BankLabel})" : module.DeviceLocator;

    /// <summary>Installed memory Windows cannot use; null when the usable amount was not read.</summary>
    public long? MissingBytes => UsableBytes is { } usable ? Math.Max(0, TotalBytes - usable) : null;
}

// ---------------- Displays ----------------
public sealed record RefreshRate(uint Numerator, uint Denominator)
{
    public double Hz => Denominator == 0 ? 0 : (double)Numerator / Denominator;
    public override string ToString() => $"{Hz:0.##} Hz";
}

public sealed record DisplayMode(int Width, int Height, int RefreshHz, int BitsPerPixel);

/// <summary>DISPLAYCONFIG_COLOR_ENCODING: how the colors of a display are sent. 4:2:2 and 4:2:0 carry less color detail than brightness.</summary>
public enum ColorEncoding { Rgb = 0, YCbCr444 = 1, YCbCr422 = 2, YCbCr420 = 3, Intensity = 4 }

/// <summary>The color format Windows reports for a display. The driver can dither, so 8 bits are no fault.</summary>
public sealed record ColorFormat(ColorEncoding Encoding, int BitsPerChannel);

public sealed record DisplayInfo(
    string GdiName,
    string FriendlyName,
    string MonitorDevicePath,
    bool IsInternal,
    uint OutputTechnology,
    int Width,
    int Height,
    RefreshRate CurrentRefresh,
    int MaxOfferedRefreshAtCurrentResolution,
    IReadOnlyList<DisplayMode> Modes,
    string AdapterDevicePath,
    Vendor AdapterVendor,
    string? AdapterName,
    bool HdrSupported,
    bool HdrEnabled,
    EdidInfo? Edid)
{
    /// <summary>Primary display (desktop origin at 0,0). False when the position could not be read.</summary>
    public bool IsPrimary { get; init; }

    /// <summary>Null when Windows did not tell.</summary>
    public ColorFormat? Color { get; init; }

    /// <summary>
    /// The monitor reports a name of its own (Windows' friendly name or the EDID name). Laptop panels often report none,
    /// and then <see cref="FriendlyName"/> is only the generic "Display" (<see cref="Probes.DisplayProbe.UnnamedDisplay"/>).
    /// </summary>
    public bool HasOwnName => !string.IsNullOrWhiteSpace(FriendlyName) && FriendlyName != Probes.DisplayProbe.UnnamedDisplay;
}

public sealed record EdidInfo(string ManufacturerId, ushort ProductCode, string? Name, int? MinVHz, int? MaxVHz, int? PreferredWidth, int? PreferredHeight, double? PreferredRefreshHz)
{
    /// <summary>EDID 1.4 feature byte bit 0: the display accepts a continuous range of frequencies (a hint for VRR panels).</summary>
    public bool ContinuousFrequency { get; init; }

    /// <summary>A refresh range wide enough for variable refresh (e.g. 48 to 144 Hz). Hint only; the GPU driver decides.</summary>
    public bool LooksVrrCapable => ContinuousFrequency && MinVHz is <= 60 && MaxVHz is >= 90 && MaxVHz >= MinVHz * 1.5;

    /// <summary>Every progressive mode the monitor lists in full color, from the base block and the extension blocks.</summary>
    public IReadOnlyList<EdidTiming> Timings { get; init; } = [];

    /// <summary>
    /// The monitor announces extension blocks that Windows did not store or that are damaged. Fast modes are often only
    /// listed there, so their absence from <see cref="Timings"/> proves nothing then.
    /// </summary>
    public bool ExtensionsMissing { get; init; }

    /// <summary>
    /// The panel's own resolution: the preferred timing. The base block cannot describe the largest panels, so a larger
    /// preferred timing of an extension block counts instead. Null when the monitor names none.
    /// </summary>
    public (int Width, int Height)? NativeSize
    {
        get
        {
            var preferred = Timings.Where(t => t.Preferred).Select(t => (t.Width, t.Height));
            if (PreferredWidth is { } w && PreferredHeight is { } h) preferred = preferred.Append((w, h));
            var sizes = preferred.OrderByDescending(s => (long)s.Item1 * s.Item2).ToList();
            return sizes.Count > 0 ? sizes[0] : null;
        }
    }

    /// <summary>The highest refresh rate the monitor lists at a resolution; null when it lists none there.</summary>
    public double? MaxRefreshAt(int width, int height)
    {
        var rates = Timings.Where(t => t.Width == width && t.Height == height).Select(t => t.RefreshHz).ToList();
        return rates.Count > 0 ? rates.Max() : null;
    }
}

/// <param name="Preferred">The monitor marks it as its own best mode.</param>
public sealed record EdidTiming(int Width, int Height, double RefreshHz, bool Preferred = false);

// ---------------- Firmware & security ----------------
public enum PartitionStyle { Unknown, Mbr, Gpt }

/// <summary>BitLocker or device encryption on the Windows drive.</summary>
public enum DriveEncryption
{
    /// <summary>Not read: it needs administrator rights, and the drive can be in a state Windows does not name.</summary>
    Unknown,
    Off,

    /// <summary>Encrypted and protected: Windows can ask for the recovery key after a change in the BIOS.</summary>
    On,

    /// <summary>
    /// Encrypted (or on the way in or out) while the key lies open on the drive: the protection is paused, or device
    /// encryption waits for a Microsoft account. It can become <see cref="On"/> at any restart.
    /// </summary>
    NotProtected,
}

public sealed record FirmwareInfo(
    bool IsUefi,
    TriState SecureBoot,
    TriState TpmPresent,
    string? TpmSpecVersion,
    TriState TpmReady,
    int VbsStatus,
    bool HvciRunning,
    bool CredentialGuardRunning,
    bool MbecAvailable,
    bool DmaProtectionAvailable,
    string BiosVendor,
    string BiosVersion,
    DateTime? BiosDate,
    string BoardManufacturer,
    string BoardProduct,
    PartitionStyle SystemDiskPartitionStyle)
{
    public bool VbsRunning => VbsStatus == 2;

    /// <summary>
    /// Windows starts from a drive with MBR, so turning off the old start mode (CSM) would end its start. A start without UEFI
    /// needs MBR: it counts as that too where the partition style was not read.
    /// </summary>
    public bool StartsFromMbr => SystemDiskPartitionStyle == PartitionStyle.Mbr || !IsUefi && SystemDiskPartitionStyle != PartitionStyle.Gpt;

    /// <summary>The board as one name ("ASUS ROG STRIX B650E-F"); empty when neither part was read.</summary>
    public string Board => $"{BoardManufacturer} {BoardProduct}".Trim();

    /// <summary>The BIOS version with its date when Windows reports one ("F12 (2024-03-18)"), else the version alone.</summary>
    public string BiosLabel => BiosDate is { } d ? $"{BiosVersion} ({d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)})".Trim() : BiosVersion;

    /// <summary>TPM maker id (Win32_Tpm.ManufacturerIdTxt, "AMD" for fTPM); null when not elevated or unknown.</summary>
    public string? TpmManufacturer { get; init; }

    /// <summary>The state of the Windows drive's encryption. Never the recovery key or its id: the app does not ask for them.</summary>
    public DriveEncryption SystemDriveEncryption { get; init; }

    /// <summary>
    /// Whether the firmware offers Windows an IOMMU (Intel VT-d, AMD-Vi), which some anti-cheats ask for. Unknown in a
    /// virtual machine and when nothing proves either (<see cref="Probes.IommuProbe"/>).
    /// </summary>
    public TriState Iommu { get; init; }

    /// <summary>
    /// Whether Windows' Kernel-mode Hardware-enforced Stack Protection runs, which keeps BattlEye's driver from starting.
    /// Unknown when Win32_DeviceGuard could not be read.
    /// </summary>
    public TriState StackProtection { get; init; }
}

// ---------------- Power ----------------
public enum PowerPersonality { Unknown, PowerSaver, Balanced, HighPerformance }

public sealed record PowerInfo(
    Guid ActiveScheme,
    string ActiveSchemeName,
    PowerPersonality Personality,
    uint? MaxProcessorStateAc,
    uint? MinProcessorStateAc,
    uint? BoostModeAc,
    uint? CoreParkingMinCoresAc,
    bool? OnAc, // null: ACLineStatus 255 ("unknown status")
    bool EnergySaverOn,
    bool ModernStandby,
    int? BatteryPercent)
{
    /// <summary>What the active plan does on battery after a time without input; null when it was not read (the PC has no battery).</summary>
    public BatteryTimes? OnBattery { get; init; }
}

/// <summary>Seconds without input until something is turned off on battery; 0 = never, null = not read.</summary>
public sealed record BatteryTimes(uint? ScreenOff, uint? Sleep, uint? Hibernate);

// ---------------- Storage ----------------
public sealed record PhysicalDisk(int Number, string FriendlyName, DiskMedia MediaType, DiskBus BusType, long SizeBytes, DiskHealthStatus Health, bool IsSmrSuspect)
{
    /// <summary>MSFT_PhysicalDisk.Model: the drive's own name; the friendly name can be changed.</summary>
    public string Model { get; init; } = "";

    /// <summary>MSFT_PhysicalDisk.FirmwareVersion; null when the drive reports none (USB enclosures, card readers).</summary>
    public string? FirmwareVersion { get; init; }
}

/// <summary>MSFT_PhysicalDisk.MediaType.</summary>
public enum DiskMedia { Unspecified, Hdd, Ssd, Scm }

/// <summary>MSFT_PhysicalDisk.BusType: the buses PCs use, everything else is Other.</summary>
public enum DiskBus { Other, Nvme, Sata, Usb, Sas, Raid, Scsi, Ata }

/// <summary>MSFT_PhysicalDisk.HealthStatus.</summary>
public enum DiskHealthStatus { Unknown, Healthy, Warning, Unhealthy }

/// <summary>The MSFT_PhysicalDisk numbers as the storage probe and the drive health read both use them.</summary>
public static class DiskCodes
{
    public static DiskMedia Media(int? code) => code switch { 3 => DiskMedia.Hdd, 4 => DiskMedia.Ssd, 5 => DiskMedia.Scm, _ => DiskMedia.Unspecified };

    public static DiskBus Bus(int? code) => code switch
    {
        17 => DiskBus.Nvme, 11 => DiskBus.Sata, 7 => DiskBus.Usb, 10 => DiskBus.Sas, 8 => DiskBus.Raid, 1 => DiskBus.Scsi, 3 => DiskBus.Ata, _ => DiskBus.Other,
    };

    public static DiskHealthStatus Health(int? code) => code switch
    {
        0 => DiskHealthStatus.Healthy, 1 => DiskHealthStatus.Warning, 2 => DiskHealthStatus.Unhealthy, _ => DiskHealthStatus.Unknown,
    };
}

public sealed record Volume(string Root, string Label, long SizeBytes, long FreeBytes, int? DiskNumber, bool IsSystem)
{
    public double FreeFraction => SizeBytes == 0 ? 1 : (double)FreeBytes / SizeBytes;
}

public sealed record StorageInfo(IReadOnlyList<PhysicalDisk> Disks, IReadOnlyList<Volume> Volumes)
{
    /// <summary>The disks could not be read (Windows' storage provider failed or did not answer); the volumes still were.</summary>
    public bool DisksUnread { get; init; }

    /// <summary>
    /// The physical disk a volume lies on, or null when that is not certain. The volume's disk number is the number of
    /// the disk Windows sees; for Storage Spaces that is the virtual disk, whose number a pooled physical disk can carry
    /// too (or none does). So only one disk with the number counts, and only when the volume fits on it.
    /// </summary>
    public PhysicalDisk? DiskOf(Volume? volume)
    {
        if (volume?.DiskNumber is not { } number) return null;
        var matches = Disks.Where(d => d.Number == number).Take(2).ToList();
        return matches is [var disk] && (disk.SizeBytes == 0 || volume.SizeBytes <= disk.SizeBytes) ? disk : null;
    }

    /// <summary>The physical disk behind a drive ("D:\"); null when it is not certain.</summary>
    public PhysicalDisk? DiskAt(string? root) => DiskOf(Volumes.FirstOrDefault(v => string.Equals(v.Root, root, StringComparison.OrdinalIgnoreCase)));
}

// ---------------- Network ----------------
public sealed record NetworkAdapterInfo(string Name, string Description, string Type, long SpeedBps, bool IsUp);

// ---------------- Software ----------------
public sealed record AntiCheatPresence(string Id, string DisplayName, IReadOnlyList<string> FoundServices);

/// <param name="Launcher">One of <see cref="Probes.GameLaunchers"/>; empty for a game the user added (<see cref="IsAdded"/>).</param>
/// <param name="Executable">The program that draws the picture; null when none was found.</param>
public sealed record InstalledGame(string Name, string Launcher, string InstallDir, string? Executable)
{
    private readonly IReadOnlyList<string>? _executables;

    /// <summary>
    /// Every program a setting for this game has to name, <see cref="Executable"/> first: some games have several (two
    /// copies of the same one, one per part). Starters and anti-cheats are not among them.
    /// </summary>
    public IReadOnlyList<string> Executables
    {
        get => _executables ?? (Executable is null ? [] : [Executable]);
        init => _executables = value;
    }

    /// <summary>The game's id in games.json (<see cref="Catalog.GameCatalog"/>); null when it is not listed there.</summary>
    public string? CatalogId { get; init; }

    /// <summary>Where the files really are when the install folder is a link, as after moving a game by hand; else null.</summary>
    public string? RealFolder { get; init; }

    /// <summary>The folder holds only the launcher (Minecraft): the game's files are in the user's profile.</summary>
    public bool FilesElsewhere { get; init; }

    /// <summary>No launcher lists it: the user picked its program on the Games page (<see cref="AddedGames"/>).</summary>
    public bool IsAdded { get; init; }

    /// <summary>"Fortnite (Epic Games)" for a list of facts.</summary>
    public string NameWithLauncher => Launcher.Length > 0 ? $"{Name} ({Launcher})" : Name;

    /// <summary>The root of the drive the game's files are on ("D:\"); null when the folder does not say (<see cref="FilesElsewhere"/>).</summary>
    public string? DriveRoot => FilesElsewhere ? null : Path.GetPathRoot(RealFolder ?? InstallDir);

    /// <summary>One of <see cref="Executables"/> has this file name.</summary>
    public bool HasProgram(string exe) => Executables.Any(e => string.Equals(Path.GetFileName(e), exe, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A running program that is this game although <see cref="Executables"/> does not name it: it lies in the game's
    /// folder and is not one of the starters and helpers there. Of an added game only its program: the folder may hold anything (Downloads).
    /// </summary>
    public bool OwnsProgram(string? path) =>
        IsAdded ? string.Equals(path, Executable, StringComparison.OrdinalIgnoreCase)
        : path is not null && !FilesElsewhere && !Probes.ExecutableFinder.IsHelper(Path.GetFileName(path))
        && new[] { InstallDir, RealFolder }.Any(f => f is not null && path.StartsWith(f + @"\", StringComparison.OrdinalIgnoreCase));
}

public sealed record SoftwareInfo(IReadOnlyList<AntiCheatPresence> AntiCheats, IReadOnlyList<string> Launchers, IReadOnlyList<string> GameLibraryPaths)
{
    public IReadOnlyList<InstalledGame> Games { get; init; } = [];

    /// <summary>Folders the launchers name outside <see cref="GameLibraryPaths"/> (games and add-ons); protected in the storage analyzer.</summary>
    public IReadOnlyList<string> OtherGameFolders { get; init; } = [];

    /// <summary>
    /// The folders on this PC's drives OBS Studio records to; empty without OBS, null when they could not be read (its
    /// settings were never saved, or the signed-in user is not known).
    /// </summary>
    public IReadOnlyList<string>? RecordingFolders { get; init; } = [];
}
