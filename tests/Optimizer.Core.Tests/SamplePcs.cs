using Optimizer.Core.Actions;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

/// <summary>
/// Five PCs as a scan would read them, for the expected plans (<see cref="ExpectedPlanTests"/>): an NVIDIA gaming
/// desktop, a gaming laptop, an older PC, a family PC without a graphics card and a Home edition PC. Built in C#, not JSON, so a renamed or new field of the
/// scan breaks the build instead of being missed. Every date is fixed and the checks get <see cref="Today"/>: the plans
/// never change with the calendar. Each PC has a problem a change fixes, so the plans show fixes as well; <see cref="Arrange"/>
/// gives the sandbox and the fakes the state the scan reported, so the tweak states agree with the checks.
/// </summary>
internal static class SamplePcs
{
    /// <summary>The date the age checks (BIOS, graphics driver) count from.</summary>
    public static readonly DateTime Today = new(2026, 10, 1);

    public static IReadOnlyDictionary<string, HardwareProfile> All { get; } = new Dictionary<string, HardwareProfile>(StringComparer.Ordinal)
    {
        ["nvidiaDesktop"] = NvidiaDesktop(),
        ["gamingLaptop"] = GamingLaptop(),
        ["olderPc"] = OlderPc(),
        ["familyPc"] = FamilyPc(),
        ["homeEdition"] = HomeEdition(),
    };

    /// <summary>
    /// What the scan of <paramref name="pc"/> read, written to the sandbox and the fakes the tweak detection reads: the
    /// graphics scheduler, the active power plan, TRIM, and the mouse as Windows ships it. Everything else stays as the
    /// fixture starts (an empty sandbox).
    /// </summary>
    public static void Arrange(EngineFixture fx, HardwareProfile pc)
    {
        if (pc.Gpus?.FirstOrDefault()?.HagsEnabled is TriState.Yes or TriState.No)
            RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", "dword",
                pc.Gpus[0].HagsEnabled == TriState.Yes ? "2" : "1");
        if (pc.Power is { } power)
        {
            fx.Power.SchemeNames[power.ActiveScheme] = power.ActiveSchemeName;
            fx.Power.Active = power.ActiveScheme;
        }
        if (pc.Extras?.Trim?.DisableDeleteNotification is { } trim)
            RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification", "dword",
                trim.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var (name, value) in new[] { ("MouseSpeed", "1"), ("MouseThreshold1", "6"), ("MouseThreshold2", "10") })
            RegistryValue.Write(fx.Registry, Hive.User, @"Control Panel\Mouse", name, "string", value);
    }

    private static BuildInfo Os(int build, string edition) =>
        new(build, 7000, build >= 26300 ? "26H2" : build >= 26200 ? "25H2" : "24H2", edition, edition == "Core" ? "Windows 11 Home" : "Windows 11 Pro",
            CpuArchitecture.X64, false, null);

    internal static readonly ElevationInfo Elevated = new(true, @"PC\Player", "S-1-5-21-1-1001", @"PC\Player", "S-1-5-21-1-1001", false);

    internal static readonly ManagedDeviceInfo Unmanaged = new(false, false, false);

    private static CpuInfo Cpu(string name, Vendor vendor, int family, int model, int cores, int threads, int mhz, string socket,
        IReadOnlyDictionary<int, int> classes) =>
        new(name, vendor, family, model, 2, cores, threads, mhz, socket, 0x12B, 0x12B, "registry", [new CacheDomain(3, 32L << 20, ulong.MaxValue, 0)], classes);

    private static GpuInfo Gpu(string name, Vendor vendor, GpuKind kind, string driver, DateTime driverDate, long vram, string device) =>
        new(name, vendor, $@"PCI\{device}\4&1A2B3C4D&0&0008", driver, driverDate, "oem12.inf", vendor.ToString().ToUpperInvariant(), vram, kind,
            kind == GpuKind.Discrete ? vram : 256L << 20, null, null, 0, kind == GpuKind.Discrete ? TriState.Yes : TriState.Unknown);

    private static MemoryModule Ddr(int gb, int rated, int configured, int type, string slot) =>
        new((long)gb << 30, rated, configured, "KF560C36-16", "Kingston", slot, "BANK 0", type, 8);

    private static DisplayInfo Display(string name, bool internalPanel, int width, int height, int currentHz, int maxHz, Vendor adapter, string adapterName) =>
        new(@"\\.\DISPLAY1", name, @"\\?\DISPLAY#ABC1234#5&1a2b3c4d&0&UID256", internalPanel, internalPanel ? 0x80000000u : 10u, width, height,
            new RefreshRate((uint)currentHz * 1000, 1000), maxHz, [], @"\\?\PCI#VEN", adapter, adapterName, false, false, null)
        { IsPrimary = true };

    private static FirmwareInfo Firmware(DateTime biosDate, string board, bool memoryIntegrity) =>
        new(true, TriState.Yes, TriState.Yes, "2.0", TriState.Yes, memoryIntegrity ? 2 : 0, memoryIntegrity, false, true, true, "American Megatrends Inc.",
            "1.20", biosDate, "Micro-Star International Co., Ltd.", board, PartitionStyle.Gpt);

    private static PowerInfo Power(PowerPersonality personality, bool laptop, uint boost = 2) =>
        new(personality == PowerPersonality.PowerSaver ? new Guid("a1841308-3541-4fab-bc81-f71556f20b4a") : new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"),
            personality == PowerPersonality.PowerSaver ? "Power saver" : "Balanced", personality, 100, 5, boost, null, true, false, laptop, laptop ? 80 : null);

    private static StorageInfo Ssd(long size = 2_000_000_000_000) =>
        new([new PhysicalDisk(0, "Samsung SSD 990 PRO 2TB", DiskMedia.Ssd, DiskBus.Nvme, size, DiskHealthStatus.Healthy, false)],
            [new Volume(@"C:\", "", size, size / 2, 0, true)]);

    private static NetworkAdapterInfo Ethernet(long bps = 1_000_000_000) => new("Ethernet", "Realtek PCIe 2.5GbE Family Controller", "Ethernet", bps, true);

    private static HardwareExtras Extras(bool trimOn = true) => new()
    {
        Trim = new TrimSetting(trimOn ? 0 : 1),
        StartupPrograms = ["Steam", "Discord"],
        BackgroundCpu = [],
    };

    private static SoftwareInfo Steam() => new([], ["Steam"], [@"C:\Program Files (x86)\Steam"]);

    /// <summary>A current gaming desktop: Core i7-13700K, GeForce RTX 4070, 32 GB DDR5, a 165 Hz monitor left at 60 Hz.</summary>
    private static HardwareProfile NvidiaDesktop() => new()
    {
        Os = Os(26300, "Professional"),
        Elevation = Elevated,
        Managed = Unmanaged,
        System = new SystemInfo("Micro-Star International Co., Ltd.", "MS-7E06", [3], false, false, false),
        Cpu = Cpu("13th Gen Intel(R) Core(TM) i7-13700K", Vendor.Intel, 6, 183, 16, 24, 3400, "LGA1700", new Dictionary<int, int> { [0] = 8, [1] = 8 }),
        Gpus =
        [
            Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia, GpuKind.Discrete, "32.0.15.7680", new DateTime(2026, 8, 20), 12L << 30, "VEN_10DE&DEV_2786"),
            Gpu("Intel(R) UHD Graphics 770", Vendor.Intel, GpuKind.Integrated, "32.0.101.6078", new DateTime(2026, 6, 2), 128L << 20, "VEN_8086&DEV_A780"),
        ],
        Memory = new MemoryInfo(32L << 30, [Ddr(16, 6000, 6000, 34, "DIMMA2"), Ddr(16, 6000, 6000, 34, "DIMMB2")]),
        Displays = [Display("AOC Q27G2G4", false, 2560, 1440, 60, 165, Vendor.Nvidia, "NVIDIA GeForce RTX 4070")],
        Firmware = Firmware(new DateTime(2025, 11, 4), "MAG Z790 TOMAHAWK WIFI (MS-7E06)", memoryIntegrity: true),
        Power = Power(PowerPersonality.Balanced, laptop: false),
        Storage = Ssd(),
        Network = [Ethernet()],
        Software = Steam(),
        Extras = Extras(),
    };

    /// <summary>A gaming laptop: Core i7-13700H with Iris Xe and a GeForce RTX 4060 Laptop GPU, 16 GB, a 144 Hz panel at 60 Hz, on mains, Wi-Fi only.</summary>
    private static HardwareProfile GamingLaptop() => new()
    {
        Os = Os(26300, "Professional"),
        Elevation = Elevated,
        Managed = Unmanaged,
        System = new SystemInfo("Lenovo", "Legion Pro 5 16IRX8", [10], true, true, false),
        Battery = new Hardware.Probes.BatteryHealth(80_000, 74_000),
        Cpu = Cpu("13th Gen Intel(R) Core(TM) i7-13700H", Vendor.Intel, 6, 186, 14, 20, 2400, "BGA1744", new Dictionary<int, int> { [0] = 8, [1] = 6 }),
        Gpus =
        [
            Gpu("NVIDIA GeForce RTX 4060 Laptop GPU", Vendor.Nvidia, GpuKind.Discrete, "32.0.15.7680", new DateTime(2026, 8, 20), 8L << 30, "VEN_10DE&DEV_28E0"),
            Gpu("Intel(R) Iris(R) Xe Graphics", Vendor.Intel, GpuKind.Integrated, "32.0.101.6078", new DateTime(2026, 6, 2), 128L << 20, "VEN_8086&DEV_A7A0"),
        ],
        Memory = new MemoryInfo(16L << 30, [Ddr(8, 5200, 5200, 34, "DIMM 0"), Ddr(8, 5200, 5200, 34, "DIMM 1")]),
        Displays = [Display("Built-in display", true, 2560, 1600, 60, 144, Vendor.Intel, "Intel(R) Iris(R) Xe Graphics")],
        Firmware = Firmware(new DateTime(2026, 3, 12), "LNVNB161216", memoryIntegrity: true),
        Power = Power(PowerPersonality.Balanced, laptop: true),
        Storage = Ssd(1_000_000_000_000),
        Network = [new NetworkAdapterInfo("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", "Wi-Fi", 1_200_000_000, true)],
        Software = Steam(),
        Extras = Extras(),
    };

    /// <summary>
    /// An older office PC: Core i5-8400 with its integrated graphics only, 6 GB of mixed DDR4, Windows on a hard disk,
    /// a BIOS from 2018 and the Power saver plan, on 24H2.
    /// </summary>
    private static HardwareProfile OlderPc() => new()
    {
        Os = Os(26100, "Professional"),
        Elevation = Elevated,
        Managed = Unmanaged,
        System = new SystemInfo("Dell Inc.", "OptiPlex 5060", [3], false, false, false),
        Cpu = Cpu("Intel(R) Core(TM) i5-8400 CPU @ 2.80GHz", Vendor.Intel, 6, 158, 6, 6, 2800, "LGA1151", new Dictionary<int, int> { [0] = 6 }),
        Gpus = [Gpu("Intel(R) UHD Graphics 630", Vendor.Intel, GpuKind.Integrated, "31.0.101.2127", new DateTime(2024, 2, 15), 128L << 20, "VEN_8086&DEV_3E92")],
        Memory = new MemoryInfo(6L << 30, [Ddr(4, 2666, 2666, 26, "DIMM1"), Ddr(2, 2400, 2400, 26, "DIMM2")]),
        Displays = [Display("DELL P2219H", false, 1920, 1080, 60, 60, Vendor.Intel, "Intel(R) UHD Graphics 630")],
        Firmware = Firmware(new DateTime(2018, 9, 20), "0P03DX", memoryIntegrity: false),
        Power = Power(PowerPersonality.PowerSaver, laptop: false),
        Storage = new StorageInfo([new PhysicalDisk(0, "ST1000DM010-2EP102", DiskMedia.Hdd, DiskBus.Sata, 1_000_000_000_000, DiskHealthStatus.Healthy, false)],
            [new Volume(@"C:\", "", 1_000_000_000_000, 300_000_000_000, 0, true)]),
        Network = [Ethernet()],
        Software = new SoftwareInfo([], [], []),
        Extras = Extras(),
    };

    /// <summary>
    /// A family desktop: Core i5-12400 with its integrated graphics only, 16 GB, an SSD, no games and no launcher, the Power
    /// saver plan.
    /// </summary>
    private static HardwareProfile FamilyPc() => new()
    {
        Os = Os(26300, "Professional"),
        Elevation = Elevated,
        Managed = Unmanaged,
        System = new SystemInfo("HP", "HP Pro Tower 290 G9 Desktop PC", [3], false, false, false),
        Cpu = Cpu("12th Gen Intel(R) Core(TM) i5-12400", Vendor.Intel, 6, 151, 6, 12, 2500, "LGA1700", new Dictionary<int, int> { [0] = 6 }),
        Gpus = [Gpu("Intel(R) UHD Graphics 730", Vendor.Intel, GpuKind.Integrated, "32.0.101.6078", new DateTime(2026, 6, 2), 128L << 20, "VEN_8086&DEV_4692")],
        Memory = new MemoryInfo(16L << 30, [Ddr(8, 3200, 3200, 26, "DIMM1"), Ddr(8, 3200, 3200, 26, "DIMM3")]),
        Displays = [Display("HP P24 G5", false, 1920, 1080, 75, 75, Vendor.Intel, "Intel(R) UHD Graphics 730")],
        Firmware = Firmware(new DateTime(2026, 2, 3), "8A3D", memoryIntegrity: true),
        Power = Power(PowerPersonality.PowerSaver, laptop: false),
        Storage = Ssd(512_000_000_000),
        Network = [Ethernet()],
        Software = new SoftwareInfo([], [], []),
        Extras = Extras(),
    };

    /// <summary>A Home edition gaming PC on 25H2: Ryzen 5 7600 with a Radeon RX 7600, 16 GB, TRIM turned off.</summary>
    private static HardwareProfile HomeEdition() => new()
    {
        Os = Os(26200, "Core"),
        Elevation = Elevated,
        Managed = Unmanaged,
        System = new SystemInfo("ASUS", "System Product Name", [3], false, false, false),
        Cpu = Cpu("AMD Ryzen 5 7600 6-Core Processor", Vendor.Amd, 25, 97, 6, 12, 3800, "AM5", new Dictionary<int, int> { [0] = 6 }),
        Gpus = [Gpu("AMD Radeon RX 7600", Vendor.Amd, GpuKind.Discrete, "32.0.21025.10016", new DateTime(2026, 7, 30), 8L << 30, "VEN_1002&DEV_7480")],
        Memory = new MemoryInfo(16L << 30, [Ddr(8, 6000, 6000, 34, "DIMM_A2"), Ddr(8, 6000, 6000, 34, "DIMM_B2")]),
        Displays = [Display("Acer KG241Q", false, 1920, 1080, 144, 144, Vendor.Amd, "AMD Radeon RX 7600")],
        Firmware = Firmware(new DateTime(2026, 5, 6), "TUF GAMING B650-PLUS", memoryIntegrity: false),
        Power = Power(PowerPersonality.Balanced, laptop: false),
        Storage = Ssd(1_000_000_000_000),
        Network = [Ethernet(2_500_000_000)],
        Software = Steam(),
        Extras = Extras(trimOn: false),
    };

    // ---------------- PCs with something wrong ----------------

    /// <summary>A throttle check of yesterday, ten minutes long, with a busy processor.</summary>
    private static Tools.ThrottleResult Throttle(double cpuLimited, double gpuPower) =>
        new(DateTimeOffset.Now.AddDays(-1), 600, cpuLimited, cpuLimited > 0 ? 60 : 100, 0.9, new Dictionary<string, double> { [Tools.ThrottleReason.PowerLimit] = gpuPower }, 70);

    /// <summary>
    /// PCs with something wrong, for the checks the five above never reach (<see cref="ScanPartsTests"/>): what one of them
    /// says about a PC hangs on a second part of the scan, such as the processor that decides how fast its memory may run.
    /// They have no expected plan. <see cref="HardwareProfile.Extras"/> holds only what is wrong; the test adds the rest.
    /// </summary>
    public static IReadOnlyDictionary<string, HardwareProfile> Troubled { get; } = new Dictionary<string, HardwareProfile>(StringComparer.Ordinal)
    {
        ["fourModules"] = FourModules(),
        ["lockedMemory"] = LockedMemory(),
        ["smallBar"] = SmallBar(),
        ["oldMicrocode"] = OldMicrocode(),
        ["slowUltra"] = SlowUltra(),
        ["dualCcdX3d"] = DualCcdX3d(),
        ["am4"] = Am4(),
        ["neglected"] = Neglected(),
        ["travelLaptop"] = TravelLaptop(),
        ["pluggedLaptop"] = PluggedLaptop(),
        ["bareLaptop"] = BareLaptop(),
        ["virtualMachine"] = VirtualMachine(),
    };

    /// <summary>
    /// Four DDR5-6000 modules at DDR5-3600: exactly what AMD specifies for four of them, so only a note. The driver has a
    /// fault that only shows in Blender, which is installed.
    /// </summary>
    private static HardwareProfile FourModules() => HomeEdition() with
    {
        Gpus = [Gpu("AMD Radeon RX 7600", Vendor.Amd, GpuKind.Discrete, "32.0.31007.5012", new DateTime(2026, 5, 20), 8L << 30, "VEN_1002&DEV_7480")],
        Extras = Extras() with { Programs = [new Hardware.Probes.InstalledProgram("Blender", "5.0", "Blender Foundation", false)] },
        Cpu = Cpu("AMD Ryzen 7 7700X 8-Core Processor", Vendor.Amd, 25, 97, 8, 16, 4500, "AM5", new Dictionary<int, int> { [0] = 8 }),
        Memory = new MemoryInfo(64L << 30, [Ddr(16, 6000, 3600, 34, "DIMMA1"), Ddr(16, 6000, 3600, 34, "DIMMA2"), Ddr(16, 6000, 3600, 34, "DIMMB1"), Ddr(16, 6000, 3600, 34, "DIMMB2")]),
    };

    /// <summary>
    /// A DDR4-3200 kit at DDR4-2666 on a Z390 board, which lets it run faster. Other boards of that time do not. The driver
    /// has a fault with monitors on DisplayPort.
    /// </summary>
    private static HardwareProfile LockedMemory() => NvidiaDesktop() with
    {
        Gpus = [Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia, GpuKind.Discrete, "32.0.16.1656", new DateTime(2026, 8, 20), 12L << 30, "VEN_10DE&DEV_2786")],
        Cpu = Cpu("Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz", Vendor.Intel, 6, 158, 8, 8, 3600, "LGA1151", new Dictionary<int, int> { [0] = 8 }),
        Memory = new MemoryInfo(16L << 30, [Ddr(8, 3200, 2666, 26, "DIMMA2") with { PartNumber = "KF432C16BB/8" }, Ddr(8, 3200, 2666, 26, "DIMMB2") with { PartNumber = "KF432C16BB/8" }]),
        Firmware = Firmware(new DateTime(2023, 11, 4), "MPG Z390 GAMING PRO CARBON (MS-7B17)", memoryIntegrity: true),
    };

    /// <summary>
    /// Resizable BAR off, a driver with a known fault, Windows started from an MBR drive, a slot that reached only half of
    /// its speed in the last throttle check, and an anti-cheat that misses Secure Boot.
    /// </summary>
    private static HardwareProfile SmallBar()
    {
        var pc = NvidiaDesktop();
        return pc with
        {
            Gpus = [pc.Gpus![0] with { LargestBarBytes = 256L << 20, DriverVersion = "32.0.16.2114", CardLink = new PcieLink(1, 16, 4, 16), PlatformPortLink = new PcieLink(1, 16, 4, 16) }, pc.Gpus[1]],
            Firmware = pc.Firmware! with { SystemDiskPartitionStyle = PartitionStyle.Mbr, SecureBoot = TriState.No },
            Software = Steam() with { AntiCheats = [new AntiCheatPresence("faceit", "FACEIT Anti-Cheat", ["FACEIT"])] },
            Extras = Extras() with
            {
                Programs = [new Hardware.Probes.InstalledProgram("PawnIO", "2.0.1", "namazso", false)],
                LastThrottle = Throttle(cpuLimited: 0, gpuPower: 0) with { GpuLinks = [new Tools.GpuLinkUnderLoad("NVIDIA GeForce RTX 4070", 1, 16, 4)] },
            },
        };
    }

    /// <summary>A Core i9-14900K whose BIOS has the first microcode, before any of the voltage fixes.</summary>
    private static HardwareProfile OldMicrocode()
    {
        var pc = NvidiaDesktop();
        return pc with { Cpu = pc.Cpu! with { Name = "Intel(R) Core(TM) i9-14900K", Cores = 24, Threads = 32, MicrocodeBios = 0x100, MicrocodeCurrent = 0x100 } };
    }

    /// <summary>A Core Ultra 9 285K with the microcode it was sold with.</summary>
    private static HardwareProfile SlowUltra() => NvidiaDesktop() with
    {
        Cpu = Cpu("Intel(R) Core(TM) Ultra 9 285K", Vendor.Intel, 6, 198, 24, 24, 3700, "LGA1851", new Dictionary<int, int> { [0] = 16, [1] = 8 }) with { MicrocodeBios = 0x110, MicrocodeCurrent = 0x110 },
    };

    /// <summary>A Ryzen 9 7950X3D without AMD's chipset software and with the High performance plan, and Vanguard with memory integrity off.</summary>
    private static HardwareProfile DualCcdX3d() => HomeEdition() with
    {
        Cpu = Cpu("AMD Ryzen 9 7950X3D 16-Core Processor", Vendor.Amd, 25, 97, 16, 32, 4200, "AM5", new Dictionary<int, int> { [0] = 16 }) with
        {
            L3Domains = [new CacheDomain(3, 96L << 20, 0xFFFF, 0), new CacheDomain(3, 32L << 20, 0xFFFF0000, 0)],
        },
        Firmware = Firmware(new DateTime(2026, 5, 6), "TUF GAMING B650-PLUS", memoryIntegrity: false) with { Iommu = TriState.Yes },
        Power = Power(PowerPersonality.HighPerformance, laptop: false),
        Software = Steam() with { AntiCheats = [new AntiCheatPresence("vanguard", "Riot Vanguard", ["vgc"])] },
        Extras = Extras() with { Programs = [new Hardware.Probes.InstalledProgram("7-Zip", "26.0", "Igor Pavlov", false)] },
    };

    /// <summary>A Ryzen 7 5800X with a slow kit, the firmware TPM of an old AGESA and memory integrity off.</summary>
    private static HardwareProfile Am4() => HomeEdition() with
    {
        Cpu = Cpu("AMD Ryzen 7 5800X 8-Core Processor", Vendor.Amd, 25, 33, 8, 16, 3800, "AM4", new Dictionary<int, int> { [0] = 8 }),
        Memory = new MemoryInfo(16L << 30, [Ddr(8, 2666, 2666, 26, "DIMM_A2") with { PartNumber = "CMK16GX4M2A2666C16" }, Ddr(8, 2666, 2666, 26, "DIMM_B2") with { PartNumber = "CMK16GX4M2A2666C16" }]),
        Firmware = Firmware(new DateTime(2022, 8, 6), "ROG STRIX B550-F GAMING", memoryIntegrity: false) with { SecureBoot = TriState.No },
        Extras = Extras() with { TpmManufacturer = "AMD", Agesa = new Version(1, 2, 0, 3), AgesaSource = "AGESA ComboAM4v2PI 1.2.0.3" },
    };

    /// <summary>
    /// A desktop nobody looked after: the monitor on the mainboard, a slot that gives the card half its lanes, a full
    /// drive, games on a hard disk, faults in the event logs, and the driver settings of another PC.
    /// </summary>
    private static HardwareProfile Neglected()
    {
        var pc = NvidiaDesktop();
        var card = pc.Gpus![0];
        DateTime Day(int ago) => Today.AddDays(-ago);
        return pc with
        {
            Gpus = [card with { CardLink = new PcieLink(4, 8, 4, 16), PlatformPortLink = new PcieLink(4, 16, 4, 16), DriverVersion = "32.0.15.5599", DriverDate = new DateTime(2024, 6, 4) }, pc.Gpus[1]],
            Memory = new MemoryInfo(16L << 30, [Ddr(16, 6000, 4800, 34, "DIMMA2")]) { UsableBytes = 8L << 30 },
            Displays =
            [
                pc.Displays![0] with { CurrentRefresh = new RefreshRate(165_000, 1000), Edid = new EdidInfo("AOC", 1, "Q27G2G4", 48, 165, 2560, 1440, 165) { ContinuousFrequency = true } },
                Display("LG ULTRAGEAR", false, 2560, 1440, 60, 60, Vendor.Intel, "Intel(R) UHD Graphics 770") with
                {
                    GdiName = @"\\.\DISPLAY2", IsPrimary = false, OutputTechnology = 5, Modes = [new DisplayMode(2560, 1440, 60, 32)],
                    Edid = new EdidInfo("GSM", 1, "LG ULTRAGEAR", 48, 144, 2560, 1440, 144) { ContinuousFrequency = true },
                },
            ],
            Firmware = pc.Firmware! with { BiosDate = new DateTime(2023, 1, 4), VbsStatus = 0, HvciRunning = false, Iommu = TriState.No },
            Power = Power(PowerPersonality.PowerSaver, laptop: false, boost: 0) with { EnergySaverOn = true },
            Storage = new StorageInfo(
                [
                    new PhysicalDisk(0, "Samsung SSD 990 PRO 2TB", DiskMedia.Ssd, DiskBus.Nvme, 2_000_000_000_000, DiskHealthStatus.Healthy, false) { Model = "Samsung SSD 990 PRO 2TB", FirmwareVersion = "0B2QJXD7" },
                    new PhysicalDisk(1, "ST2000DM008", DiskMedia.Hdd, DiskBus.Sata, 2_000_000_000_000, DiskHealthStatus.Healthy, false),
                    new PhysicalDisk(2, "SanDisk Extreme", DiskMedia.Ssd, DiskBus.Usb, 1_000_000_000_000, DiskHealthStatus.Healthy, false),
                ],
                [
                    new Volume(@"C:\", "", 2_000_000_000_000, 20_000_000_000, 0, true), new Volume(@"D:\", "Games", 2_000_000_000_000, 30_000_000_000, 1, false),
                    new Volume(@"E:\", "Copies", 1_000_000_000_000, 10_000_000_000, 2, false),
                ]),
            Software = new SoftwareInfo([new AntiCheatPresence("vanguard", "Riot Vanguard", ["vgc"])], ["Steam"], [@"D:\SteamLibrary"])
            {
                Games = [new InstalledGame("Cyberpunk 2077", "Steam", @"D:\SteamLibrary\steamapps\common\Cyberpunk 2077", @"D:\SteamLibrary\steamapps\common\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe")],
            },
            Extras = Extras(trimOn: false) with
            {
                Nics = [new NicDetail("{1}", "Ethernet", "Realtek PCIe 2.5GbE Family Controller", "Ethernet", true, 100_000_000, 2500, "k", new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>()) { DeviceInstanceId = @"PCI\VEN_10EC&DEV_8125\1", Characteristics = 4 }],
                NvmeLinks = [new NvmeLink("Samsung SSD 990 PRO 2TB", @"PCI\1", new PcieLink(4, 2, 4, 4), new PcieLink(4, 4, 4, 4))],
                Nvidia = new NvidiaInfo("555.99", 60, Interop.Nvapi.VSyncForceOn, Interop.Nvapi.PStatePreferMin, null, Interop.Nvapi.VrrModeFullScreen,
                    new Dictionary<string, NvidiaVrr> { [@"\\.\DISPLAY1"] = new(false, true, true, true) }) { DlssOverrides = [new DlssOverride("global", null, 5)] },
                SecureBootCerts = new SecureBootCerts(false, false, null, null, null),
                RunningOverlays = ["Discord"],
                BackgroundCpu = [new Tools.ProcessCpu("updater", 100, 0.045, 1 << 20)],
                Programs = [new Hardware.Probes.InstalledProgram("7-Zip", "26.0", "Igor Pavlov", false)],
                StartupPrograms = [.. Enumerable.Range(1, 12).Select(i => $"Program {i}")],
                Virtualization = new Hardware.Probes.VirtualizationInfo(false, true, false),
                UnexpectedShutdowns = [new Hardware.Probes.UnexpectedShutdown(Day(3), 0x124, false), new Hardware.Probes.UnexpectedShutdown(Day(5), 0, false), new Hardware.Probes.UnexpectedShutdown(Day(8), 0, false)],
                Stability = new Stability.StabilityData
                {
                    Since = Day(30),
                    HardwareErrors = [.. Enumerable.Range(1, 6).Select(i => new Stability.HardwareError(Day(i), Stability.HardwarePart.PciExpress, false, new Stability.PciErrorDevice("8086:A70D", null, ["NVIDIA GeForce RTX 4070"], Stability.PciUse.Graphics)))],
                    GraphicsEvents = [.. Enumerable.Range(1, 6).Select(i => new Stability.GraphicsEvent(Day(i), Stability.GraphicsEventKind.BlackScreen, null, "1b8"))],
                    DriveEvents =
                    [
                        .. Enumerable.Range(1, 6).Select(i => new Stability.DriveEvent(Day(i), Stability.DriveEventKind.BadBlock, 1)),
                        new Stability.DriveEvent(Day(2), Stability.DriveEventKind.FileSystemDamage, null, "E:"),
                    ],
                    ProgramFaults = [], RefusedDrivers = [new Stability.RefusedDriver(Day(2), "old.sys", "Old tool", Stability.DriverRefusal.Blocked)],
                    PolicyStage = Stability.DriverPolicyStage.Enforced, Changes = [],
                },
                ProblemDevices = [new Hardware.Probes.ProblemDevice(@"PCI\VEN_8086&DEV_7AA4", "SM Bus Controller", Hardware.Probes.DeviceUse.Other, 28, @"PCI\VEN_8086&DEV_7AA4")],
                UsbDevices = [new Hardware.Probes.UsbDevice("SanDisk Extreme", "0781:5588", false)],
                DiskHealth = [new Tools.DiskHealth("Samsung SSD 990 PRO 2TB", DiskMedia.Ssd, DiskBus.Nvme, DiskHealthStatus.Warning, 45, 80, 95, 0, 0, 9000) { DeviceId = "0" }],
                LastThrottle = Throttle(cpuLimited: 0.4, gpuPower: 0.5) with { GpuLinks = [new Tools.GpuLinkUnderLoad("NVIDIA GeForce RTX 4070", 4, 8, 4)] },
                Protection = new ProtectionInfo
                {
                    Health = new SecurityHealth(ProviderHealth.Poor, ProviderHealth.Poor, ProviderHealth.Good, ProviderHealth.Good),
                    Defender = new DefenderInfo(true, true, [@"C:\"], [], []), Updates = new UpdateHistoryInfo(Today.AddDays(-200), null, null, null),
                    Rescue = new RescueInfo(false, false, []), RemoteTools = [new RemoteToolPresence("anydesk", "AnyDesk", true, true)],
                    UnusualAutostarts = [new UnusualAutostart(Startup.StartupKind.RunKey, "odd", "k")],
                },
            },
        };
    }

    /// <summary>The gaming laptop on battery, with a worn one, a weak charger in its last test, and a monitor on each card.</summary>
    private static HardwareProfile TravelLaptop()
    {
        var pc = GamingLaptop();
        return pc with
        {
            Battery = new Hardware.Probes.BatteryHealth(80_000, 40_000),
            Displays = [pc.Displays![0], Display("AOC Q27G2G4", false, 2560, 1440, 165, 165, Vendor.Nvidia, "NVIDIA GeForce RTX 4060 Laptop GPU") with { GdiName = @"\\.\DISPLAY2", IsPrimary = false }],
            Power = Power(PowerPersonality.Balanced, laptop: true) with { OnAc = false },
            Memory = new MemoryInfo(16L << 30, [Ddr(16, 5600, 5200, 34, "DIMM 0")]),
            Extras = Extras() with
            {
                Nics = [],
                Wifi = [new Interop.Wlan.Connection("Wi-Fi", "Home", "aa", 2_437_000, [2_437_000, 5_180_000])],
                LastThrottle = Throttle(cpuLimited: 0, gpuPower: 0.5) with { WeakSupplyShare = 0.9 },
                DiskHealth = [new Tools.DiskHealth("Samsung SSD 990 PRO 1TB", DiskMedia.Ssd, DiskBus.Nvme, DiskHealthStatus.Healthy, 40, 80, 3, 0, 0, 900) { DeviceId = "0" }],
            },
        };
    }

    /// <summary>A gaming laptop of ASUS on mains in the efficiency mode, with a BIOS that stutters, half of its memory out of reach and Vanguard.</summary>
    private static HardwareProfile PluggedLaptop()
    {
        var pc = GamingLaptop();
        return pc with
        {
            System = pc.System! with { Manufacturer = "ASUSTeK COMPUTER INC.", Model = "ROG Strix SCAR 15 G533ZW" },
            Cpu = pc.Cpu! with { Name = "Intel(R) Core(TM) i9-14900HX" },
            Firmware = pc.Firmware! with { BoardManufacturer = "ASUSTeK COMPUTER INC.", BoardProduct = "G533ZW", BiosVersion = "G533ZW.320", BiosDate = new DateTime(2023, 3, 1) },
            Memory = pc.Memory! with { UsableBytes = 8L << 30 },
            Software = Steam() with { AntiCheats = [new AntiCheatPresence("vanguard", "Riot Vanguard", ["vgc"])] },
            Extras = Extras() with
            {
                Nics = [new NicDetail("{1}", "Ethernet", "Realtek PCIe 2.5GbE Family Controller", "Ethernet", true, 1_000_000_000, 2500, "k", new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>()) { DeviceInstanceId = @"PCI\VEN_10EC&DEV_8125\1", Characteristics = 4 }],
                Wifi = [new Interop.Wlan.Connection("Wi-Fi", "Home", "aa", 2_437_000, [2_437_000, 5_180_000])],
                ServicesPresent = new HashSet<string> { "ipfsvc" },
                PowerOverlay = FirmwareExtras.OverlayBetterBattery,
                Virtualization = new Hardware.Probes.VirtualizationInfo(false, true, false),
                LastThrottle = Throttle(cpuLimited: 0, gpuPower: 0.5),
            },
        };
    }

    /// <summary>
    /// An office laptop without a graphics card, on battery, with a cable at 100 Mbit/s and another antivirus program,
    /// scanned without administrator rights.
    /// </summary>
    private static HardwareProfile BareLaptop()
    {
        var pc = GamingLaptop();
        return pc with
        {
            Elevation = Elevated with { IsElevated = false },
            Gpus = [pc.Gpus![1]],
            Power = Power(PowerPersonality.PowerSaver, laptop: true) with { OnAc = false, EnergySaverOn = true },
            Displays = [Display("Built-in display", true, 1920, 1200, 60, 120, Vendor.Intel, "Intel(R) Iris(R) Xe Graphics")],
            Software = new SoftwareInfo([], [], []),
            Extras = Extras() with
            {
                Nics = [new NicDetail("{1}", "Ethernet", "Intel(R) Ethernet Connection I219-LM", "Ethernet", true, 100_000_000, 1000, "k", new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>()) { DeviceInstanceId = @"PCI\VEN_8086&DEV_0D4F\1", Characteristics = 4 }],
                Protection = new ProtectionInfo
                {
                    Health = new SecurityHealth(ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good),
                    Defender = new DefenderInfo(false, false, [], [], []), Updates = new UpdateHistoryInfo(Today.AddDays(-10), null, null, null),
                    Rescue = new RescueInfo(true, true, []), RemoteTools = [], UnusualAutostarts = [],
                },
            },
        };
    }

    /// <summary>A virtual machine of a company, which shows hardware that is not its own and gets its updates late.</summary>
    private static HardwareProfile VirtualMachine() => OlderPc() with
    {
        Managed = new ManagedDeviceInfo(true, false, false),
        System = new SystemInfo("Microsoft Corporation", "Virtual Machine", [3], false, false, true),
        Memory = new MemoryInfo(8L << 30, [Ddr(8, 3200, 2666, 26, "M0001")]),
        Extras = Extras() with
        {
            Protection = new ProtectionInfo
            {
                Health = new SecurityHealth(ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good),
                Defender = new DefenderInfo(true, true, [], [], []), Updates = new UpdateHistoryInfo(Today.AddDays(-200), null, null, null),
                Rescue = new RescueInfo(true, true, []), RemoteTools = [], UnusualAutostarts = [],
            },
        },
    };
}
