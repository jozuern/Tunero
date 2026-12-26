using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>
/// Regression tests for the check audit (October 2026): each test pins one bug that a mocked hardware profile exposed.
/// No test reads this PC: profiles, registry (sandbox) and clocks are injected.
/// </summary>
public class CheckEdgeCaseTests
{
    private static readonly CatalogData C = CatalogData.Current;

    private static HardwareProfile P(Func<HardwareProfile, HardwareProfile>? edit = null)
    {
        var p = new HardwareProfile { Os = TestData.Os(), Firmware = TestData.Firmware() };
        return edit is null ? p : edit(p);
    }

    private static readonly SystemInfo LaptopSystem = new("Lenovo", "Legion", [10], true, true, false);

    private static GpuInfo Igpu(string name = "Intel(R) UHD Graphics 770") => TestData.Gpu(name, Vendor.Intel, null) with { Kind = GpuKind.Integrated, PnpDeviceId = @"PCI\VEN_8086&DEV_A780\3" };

    private static GpuInfo Dgpu(string name = "NVIDIA GeForce RTX 4070") => TestData.Gpu(name, Vendor.Nvidia, 16L << 30);

    private static DisplayInfo Monitor(string name, string adapter, bool primary = false, uint output = 10, Vendor vendor = Vendor.Nvidia) =>
        new($@"\\.\DISPLAY{name.Length}", name, "", DisplayProbe.IsInternalOutput(output), output, 2560, 1440, new RefreshRate(144000, 1000), 144,
            [new DisplayMode(2560, 1440, 144, 32)], "", vendor, adapter, false, false, null) { IsPrimary = primary };

    // ---------------- FindingEngine ----------------

    private sealed class ThrowingCheck(string id) : IFindingCheck
    {
        public IReadOnlyList<string> DocIds => [id];

        public IEnumerable<Finding> Evaluate(HardwareProfile profile, CatalogData catalog)
        {
            yield return new Finding { Id = id, Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Impact = 5 };
            throw new InvalidOperationException("probe data broken");
        }
    }

    [Fact]
    public void ThrowingCheckYieldsOnlyOneUnknownOfItsKindAndOthersStillRun()
    {
        var lowRam = P(p => p with { Memory = new MemoryInfo(8L << 30, [Module(3200, "X", 26)]) });
        var results = FindingEngine.Evaluate(lowRam, [new ThrowingCheck("A.test"), new LowRamCheck()], C);
        var failed = Assert.Single(results, f => f.Id == "A.test");
        Assert.Equal((FindingStatus.Unknown, FindingKind.Advisor), (failed.Status, failed.Kind)); // no partial Problem
        Assert.Equal(FindingStatus.Problem, Assert.Single(results, f => f.Id == LowRamCheck.Id).Status); // the check after it ran
        Assert.Equal(FindingKind.Advisor, ((IFindingCheck)new SecureBootCertsCheck()).Kind);
        Assert.Equal(FindingKind.Finding, ((IFindingCheck)new RefreshRateCheck()).Kind);
        Assert.Equal(FindingKind.GameAccess, ((IFindingCheck)new GameAccessCheck()).Kind);
    }

    // ---------------- X1: embedded panels (F27, F2) ----------------

    [Theory]
    [InlineData(0x80000000u, true)]
    [InlineData(11u, true)]   // embedded DisplayPort
    [InlineData(13u, true)]   // embedded UDI
    [InlineData(10u, false)]  // external DisplayPort
    [InlineData(5u, false)]
    public void EmbeddedOutputsAreInternalPanels(uint output, bool expected)
    {
        Assert.Equal(expected, DisplayProbe.IsInternalOutput(output));
        Assert.Equal(expected, DisplayLink.Connection(output) == "internal");
    }

    [Fact]
    public void LaptopPanelOnEmbeddedDisplayPortIsFound()
    {
        var igpu = Igpu("Intel(R) Iris(R) Xe Graphics");
        var p = P(p => p with
        {
            System = LaptopSystem,
            Gpus = [igpu, Dgpu("NVIDIA GeForce RTX 4060 Laptop GPU")],
            Displays = [Monitor("Built-in", igpu.Name, primary: true, output: 11, vendor: Vendor.Intel)],
        });
        var f = One(new LaptopPanelCheck(), p);
        Assert.Equal(FindingStatus.Info, f.Status);
        AssertRenders(f);
    }

    // ---------------- X2: GPU classification ----------------

    [Theory]
    [InlineData("Intel(R) Arc(TM) B390 GPU", GpuKind.Integrated)]      // Panther Lake processor graphics
    [InlineData("Intel(R) Arc(TM) B370 GPU", GpuKind.Integrated)]
    [InlineData("Intel(R) Arc(TM) 140V GPU", GpuKind.Integrated)]      // Lunar Lake
    [InlineData("Intel(R) Arc(TM) Pro Graphics", GpuKind.Integrated)]  // Meteor Lake vPro processor graphics
    [InlineData("Intel(R) Arc(TM) Pro B50 Graphics", GpuKind.Discrete)]
    [InlineData("Intel(R) Arc(TM) Pro A60 Graphics", GpuKind.Discrete)]
    [InlineData("Intel(R) Arc(TM) B580 Graphics", GpuKind.Discrete)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", GpuKind.Discrete)]
    [InlineData("Intel(R) Arc(TM) A370M Graphics", GpuKind.Discrete)]
    public void IntelArcClassification(string name, GpuKind expected) =>
        Assert.Equal(expected, GpuProbe.Classify(name, @"PCI\VEN_8086&DEV_0000", Vendor.Intel, "oem1.inf", C));

    [Theory]
    [InlineData("Radeon RX Vega", GpuKind.Discrete)]
    [InlineData("AMD Radeon RX Vega 64", GpuKind.Discrete)]
    [InlineData("Radeon RX Vega M GH Graphics", GpuKind.Discrete)]          // Kaby Lake G: AMD chip on the package
    [InlineData("AMD Radeon(TM) RX Vega 11 Graphics", GpuKind.Integrated)] // Ryzen 5 2400G / 3400G
    [InlineData("AMD Radeon(TM) RX Vega 10 Graphics", GpuKind.Integrated)] // Ryzen 7 2700U
    [InlineData("AMD Radeon R9 390 Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon(TM) R7 370 Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon HD 7970", GpuKind.Discrete)]
    [InlineData("Radeon 550 Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon RX 7800 XT", GpuKind.Discrete)]
    [InlineData("AMD Radeon(TM) Graphics", GpuKind.Integrated)]          // Ryzen APUs
    [InlineData("AMD Radeon(TM) Vega 8 Graphics", GpuKind.Integrated)]
    [InlineData("AMD Radeon 780M Graphics", GpuKind.Integrated)]
    [InlineData("AMD Radeon HD 7660D", GpuKind.Integrated)]              // A10 APU
    [InlineData("AMD Radeon(TM) R7 Graphics", GpuKind.Integrated)]       // Kaveri APU
    public void AmdClassification(string name, GpuKind expected) =>
        Assert.Equal(expected, GpuProbe.Classify(name, @"PCI\VEN_1002&DEV_0000", Vendor.Amd, "oem1.inf", C));

    // ---------------- X3 / F25: virtual adapters, location permission ----------------

    private static NicDetail Nic(string instance, string description, bool up = true) => new("{" + description.Length.ToString("D8") + "-0000-0000-0000-000000000000}",
        description, description, "Ethernet", up, up ? 10_000_000_000 : 0, null, @"SYSTEM\x\0007",
        new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>()) { DeviceInstanceId = instance, Characteristics = 0x4 }; // NCF_PHYSICAL, as cards and miniports report it

    private static Wlan.Connection Wifi24() => new("Intel(R) Wi-Fi 6E AX211", "Home", "AABBCCDDEEFF", 2_437_000, [2_437_000, 5_180_000]);

    [Theory]
    [InlineData(@"PCI\VEN_8086&DEV_15BC\3", true)]
    [InlineData(@"USB\VID_0BDA&PID_8153\000001", true)]
    [InlineData(@"ROOT\VMS_MP\0000", false)]   // Hyper-V vEthernet (WSL, Docker)
    [InlineData(@"SWD\MSRRAS\MS_NDISWANIP", false)]
    [InlineData(@"SWD\Wintun\{1}", false)]
    [InlineData(@"ROOT\KDNIC\0000", false)]
    [InlineData(null, false)]
    public void PhysicalNicDetection(string? instance, bool physical) => Assert.Equal(physical, Nic(instance!, "x").IsPhysical);

    [Fact]
    public void HyperVSwitchDoesNotHideTheWifiBandCheck()
    {
        var vEthernet = Nic(@"ROOT\VMS_MP\0000", "Hyper-V Virtual Ethernet Adapter");
        var f = One(new WifiBandCheck(), P(p => p with { Extras = new HardwareExtras { Wifi = [Wifi24()], Nics = [vEthernet] } }));
        Assert.Equal(FindingStatus.Problem, f.Status);
        // A real, connected Ethernet card still skips it.
        var cable = Nic(@"PCI\VEN_8086&DEV_15BC\3", "Intel(R) Ethernet Connection I219-V");
        Assert.Empty(new WifiBandCheck().Evaluate(P(p => p with { Extras = new HardwareExtras { Wifi = [Wifi24()], Nics = [vEthernet, cable] } }), C));
    }

    [Fact]
    public void WifiDetailsWithoutLocationPermissionAreUnknown()
    {
        var denied = new Wlan.Connection("Intel(R) Wi-Fi 6E AX211", "", "", null, []) { LocationDenied = true };
        var f = One(new WifiBandCheck(), P(p => p with { Extras = new HardwareExtras { Wifi = [denied] } }));
        Assert.Equal((FindingStatus.Unknown, "noLocation"), (f.Status, f.Variant));
        AssertRenders(f);
    }

    // ---------------- X4: ACLineStatus 255 (F29, F8, F19) ----------------

    private static PowerInfo Power(bool? onAc, bool energySaver = false, uint? cpMinCores = 10, PowerPersonality personality = PowerPersonality.Balanced) =>
        new(Guid.Empty, "Balanced", personality, 100, 5, 2, cpMinCores, onAc, energySaver, true, 55);

    [Fact]
    public void UnknownAcLineIsNotOnBattery()
    {
        Assert.Equal((bool?)null, PowerProbe.AcLine(255));
        Assert.Equal((bool?)true, PowerProbe.AcLine(1));
        Assert.Equal((bool?)false, PowerProbe.AcLine(0));

        var laptop = P(p => p with { System = LaptopSystem, Power = Power(null, energySaver: true) });
        var f = One(new OnBatteryCheck(), laptop);
        Assert.Equal(FindingStatus.Unknown, f.Status);
        AssertRenders(f);
        // F8 and F19 do not judge a laptop whose power source is unknown.
        var overlay = laptop with { Extras = new HardwareExtras { PowerOverlay = FirmwareExtras.OverlayBetterBattery } };
        Assert.Empty(new PowerModeCheck().Evaluate(overlay, C));
        Assert.Empty(new EnergySaverCheck().Evaluate(laptop, C));
        Assert.Equal(FindingStatus.Problem, One(new EnergySaverCheck(), laptop with { Power = Power(true, energySaver: true) }).Status);
    }

    // ---------------- F3 ----------------

    private static HardwareProfile Desktop(params DisplayInfo[] displays) => P(p => p with { Gpus = [Igpu(), Dgpu()], Displays = displays });

    [Fact]
    public void SecondaryMonitorOnIgpuIsInfoPrimaryIsProblem()
    {
        var secondary = One(new MonitorOnIgpuCheck(), Desktop(Monitor("AOC 27G1G4", Dgpu().Name, primary: true), Monitor("DELL P2417H", Igpu().Name)));
        Assert.Equal((FindingStatus.Info, "secondary", 1), (secondary.Status, secondary.Variant, secondary.Impact));
        AssertRenders(secondary);

        var primary = One(new MonitorOnIgpuCheck(), Desktop(Monitor("AOC 27G1G4", Igpu().Name, primary: true), Monitor("DELL P2417H", Dgpu().Name)));
        Assert.Equal((FindingStatus.Problem, 4), (primary.Status, primary.Impact));
        AssertRenders(primary);

        // A single monitor is the primary one even when the position could not be read.
        Assert.Equal(FindingStatus.Problem, One(new MonitorOnIgpuCheck(), Desktop(Monitor("AOC 27G1G4", Igpu().Name))).Status);
        Assert.Equal(FindingStatus.Ok, One(new MonitorOnIgpuCheck(), Desktop(Monitor("AOC 27G1G4", Dgpu().Name, primary: true))).Status);
    }

    [Fact]
    public void UnmatchedAdapterIsUnknownAndBuiltInPanelsAreSkipped()
    {
        var unknown = One(new MonitorOnIgpuCheck(), Desktop(Monitor("AOC 27G1G4", null!, primary: true)));
        Assert.Equal(FindingStatus.Unknown, unknown.Status);
        AssertRenders(unknown);
        // All-in-one PC or laptop without a battery: the built-in panel on the iGPU is not a cabling mistake.
        Assert.Empty(new MonitorOnIgpuCheck().Evaluate(Desktop(Monitor("Built-in", Igpu().Name, primary: true, output: 0x80000000)), C));
        Assert.Empty(new MonitorOnIgpuCheck().Evaluate(Desktop(Monitor("AOC", Igpu().Name)) with { System = LaptopSystem }, C));
    }

    // ---------------- A.restartPending ----------------

    [Fact]
    public void PendingRestartIsInfoNamingWhatWaits()
    {
        using var registry = new SandboxRegistry();
        var ok = One(new RestartPendingCheck(registry), P());
        Assert.Equal(FindingStatus.Ok, ok.Status);
        AssertRenders(ok);

        registry.Open(Hive.Machine, RestartPendingCheck.ServicingKey, writable: true, create: true)!.Dispose();
        var servicing = One(new RestartPendingCheck(registry), P());
        Assert.Equal((FindingStatus.Info, "servicing"), (servicing.Status, servicing.Variant));
        AssertRenders(servicing);

        registry.Open(Hive.Machine, RestartPendingCheck.WindowsUpdateKey, writable: true, create: true)!.Dispose();
        var update = One(new RestartPendingCheck(registry), P());
        Assert.Equal((FindingStatus.Info, "update"), (update.Status, update.Variant));
        AssertRenders(update);

        Assert.Empty(new RestartPendingCheck(null).Evaluate(P(), C));
    }

    // ---------------- F4 ----------------

    [Fact]
    public void MissingGpuPreferenceIsInfoNotProblem()
    {
        using var registry = new SandboxRegistry();
        var games = new SoftwareInfo([], ["Steam"], []) { Games = [new InstalledGame("Cyberpunk 2077", "Steam", @"D:\Games\Cyberpunk", @"D:\Games\Cyberpunk\bin\x64\Cyberpunk2077.exe")] };
        var p = P(p => p with { Gpus = [Igpu(), Dgpu()], Software = games });
        var f = One(new GpuPreferenceCheck(registry), p);
        Assert.Equal((FindingStatus.Info, 2), (f.Status, f.Impact)); // the driver profile may already route it to the dGPU
        Assert.NotNull(f.Fix);
        Assert.Equal(2, f.Fix!.Impact.Gaming);
        AssertRenders(f);

        RegistryValue.Write(registry, Hive.User, @"Software\Microsoft\DirectX\UserGpuPreferences", @"D:\Games\Cyberpunk\bin\x64\Cyberpunk2077.exe", "string", "SwapEffectUpgradeEnable=1;GpuPreference=2;");
        Assert.Equal(FindingStatus.Ok, One(new GpuPreferenceCheck(registry), p).Status);
        Assert.Empty(new GpuPreferenceCheck(registry).Evaluate(p with { Gpus = [Dgpu()] }, C)); // not hybrid
    }

    /// <summary>A game with two programs needs the preference on both; one from the Xbox app is left out (the path may not count there).</summary>
    [Fact]
    public void EveryProgramOfAGameNeedsTheGpuPreference()
    {
        using var registry = new SandboxRegistry();
        const string first = @"D:\Siege\multiexe\RainbowSix.exe", second = @"D:\Siege\RainbowSix.exe";
        var siege = new InstalledGame("Siege", "Steam", @"D:\Siege", first) { Executables = [first, second] };
        var xbox = new InstalledGame("Forza", Hardware.Probes.GameLaunchers.Xbox, @"D:\XboxGames\Forza", @"D:\XboxGames\Forza\Content\forza.exe");
        var p = P(p => p with { Gpus = [Igpu(), Dgpu()], Software = new SoftwareInfo([], [], []) { Games = [siege, xbox] } });
        RegistryValue.Write(registry, Hive.User, @"Software\Microsoft\DirectX\UserGpuPreferences", first, "string", "GpuPreference=2;");
        var f = One(new GpuPreferenceCheck(registry), p);
        Assert.Equal((FindingStatus.Info, "1"), (f.Status, f.Params["count"]));
        Assert.Equal([first, second], f.Fix!.Actions.OfType<RegistryTokenAction>().Select(a => a.Name));
        RegistryValue.Write(registry, Hive.User, @"Software\Microsoft\DirectX\UserGpuPreferences", second, "string", "GpuPreference=2;");
        Assert.Equal(FindingStatus.Ok, One(new GpuPreferenceCheck(registry), p).Status);
        Assert.Empty(new GpuPreferenceCheck(registry).Evaluate(p with { Software = p.Software! with { Games = [xbox] } }, C));
    }

    // ---------------- F5 ----------------

    private static GpuInfo Basic(Vendor vendor) => TestData.Gpu("Microsoft Basic Display Adapter", vendor, null) with { Kind = GpuKind.Basic, PnpDeviceId = @"PCI\VEN_8086&DEV_4680\3" };

    [Fact]
    public void UnusedIgpuOnBasicDriverIsInfoWithLowImpact()
    {
        var p = P(p => p with { Gpus = [Basic(Vendor.Intel), Dgpu()], Displays = [Monitor("AOC", Dgpu().Name, primary: true)] });
        var f = One(new BasicDisplayAdapterCheck(), p);
        Assert.Equal((FindingStatus.Info, "secondary", 1), (f.Status, f.Variant, f.Impact));
        AssertRenders(f);
        // The graphics card itself (NVIDIA) or the only GPU on the basic driver stays a problem with impact 5.
        var nv = One(new BasicDisplayAdapterCheck(), P(p => p with { Gpus = [Igpu(), Basic(Vendor.Nvidia)], Displays = [] }));
        Assert.Equal((FindingStatus.Problem, 5), (nv.Status, nv.Impact));
        Assert.Equal(FindingStatus.Problem, One(new BasicDisplayAdapterCheck(), P(p => p with { Gpus = [Basic(Vendor.Amd)], Displays = [] })).Status);
        // Display on the basic adapter: it is in use.
        var used = P(p => p with { Gpus = [Basic(Vendor.Intel), Dgpu()], Displays = [Monitor("AOC", "Microsoft Basic Display Adapter", primary: true)] });
        Assert.Equal(FindingStatus.Problem, One(new BasicDisplayAdapterCheck(), used).Status);
    }

    // ---------------- F10 ----------------

    private static CpuInfo Amd(string name, int family, int model, string socket, params long[] l3Mb) => new(name, Vendor.Amd, family, model, 0, 8, 16, 4000, socket,
        null, null, "test", l3Mb.Select((s, i) => new CacheDomain(3, s << 20, 0, i)).ToList(), new Dictionary<int, int> { [0] = 8 });

    [Fact]
    public void X3dWithCoreParkingOffIsProblemEvenOnBalanced()
    {
        var cpu = Amd("AMD Ryzen 9 9950X3D 16-Core Processor", 26, 68, "AM5", 96, 32);
        var off = One(new X3dCheck(), P(p => p with { Cpu = cpu, Power = Power(true, cpMinCores: 100) }));
        Assert.Equal((FindingStatus.Problem, "parkingOff"), (off.Status, off.Variant));
        AssertRenders(off);
        Assert.Equal(FindingStatus.Ok, One(new X3dCheck(), P(p => p with { Cpu = cpu, Power = Power(true, cpMinCores: 10) })).Status);
        Assert.Equal(FindingStatus.Problem, One(new X3dCheck(), P(p => p with { Cpu = cpu, Power = Power(true, personality: PowerPersonality.HighPerformance) })).Status);
        Assert.Equal(FindingStatus.Unknown, One(new X3dCheck(), P(p => p with { Cpu = cpu })).Status);
    }

    [Fact]
    public void Ryzen7500X3dIsSingleCcd() =>
        Assert.Equal(X3dLayout.SingleCcd, X3d.Classify(Amd("AMD Ryzen 5 7500X3D 6-Core Processor", 25, 97, "AM5", 96), C));

    [Fact]
    public void Ryzen5500X3dIsSingleCcd() =>
        Assert.Equal(X3dLayout.SingleCcd, X3d.Classify(Amd("AMD Ryzen 5 5500X3D 6-Core Processor", 25, 33, "AM4", 96), C));

    // ---------------- F12 / F17 / F18 ----------------

    private static StorageInfo Storage(DiskMedia media, bool smr = false, double systemFree = 0.5, double dataFree = 0.5) => new(
        [new PhysicalDisk(0, "Samsung SSD 990 PRO", DiskMedia.Ssd, DiskBus.Nvme, 2_000_000_000_000, DiskHealthStatus.Healthy, false),
         new PhysicalDisk(1, "ST2000DM008", media, DiskBus.Sata, 2_000_000_000_000, DiskHealthStatus.Healthy, smr)],
        [new Volume(@"C:\", "", 1_000_000_000_000, (long)(1_000_000_000_000 * systemFree), 0, true),
         new Volume(@"D:\", "Games", 2_000_000_000_000, (long)(2_000_000_000_000 * dataFree), 1, false),
         new Volume(@"E:\", "Backup", 2_000_000_000_000, 100_000_000_000, 1, false)]);

    [Fact]
    public void SmrLibraryHasTheSameImpactAsOtherHardDisks()
    {
        var software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]) { Games = [Game("Portal 2", "Steam", @"D:\SteamLibrary\steamapps\common\Portal 2")] };
        var smr = One(new GamesOnHddCheck(), P(p => p with { Storage = Storage(DiskMedia.Hdd, smr: true), Software = software }));
        Assert.Equal((FindingStatus.Problem, "smr", 3), (smr.Status, smr.Variant, smr.Impact));
        AssertRenders(smr);
    }

    private static InstalledGame Game(string name, string launcher, string folder) => new(name, launcher, folder, $@"{folder}\game.exe");

    private static string Page(Finding f, string lang) => DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current);

    /// <summary>Fortnite on the hard disk, without any Steam or Xbox library: the result names it and has Epic's steps, not Steam's.</summary>
    [Fact]
    public void GamesOfEveryLauncherOnAHardDiskAreNamed()
    {
        var software = new SoftwareInfo([], ["Epic Games"], [])
        {
            Games = [Game("VALORANT", "Riot", @"D:\Riot\VALORANT"), Game("Fortnite", "Epic Games", @"D:\Epic\Fortnite"), Game("Rocket League", "Epic Games", @"C:\Epic\rocketleague")],
        };
        var results = new GamesOnHddCheck().Evaluate(P(p => p with { Storage = Storage(DiskMedia.Hdd), Software = software }), C).ToList();
        var hdd = results.Single(f => f.Status == FindingStatus.Problem);
        Assert.Equal(("Fortnite, VALORANT", @"D:\"), (hdd.Subject, hdd.InstanceKey));
        Assert.Contains("**Epic Games:**", Page(hdd, "en"));
        Assert.Contains("**Andere Launcher:**", Page(hdd, "de"));
        Assert.DoesNotContain("**Steam:**", Page(hdd, "en"));
        var ssd = results.Single(f => f.Status == FindingStatus.Ok);
        Assert.Equal("Rocket League", ssd.Subject);
        foreach (var f in results) AssertRenders(f);
    }

    /// <summary>A large library: three names in the row, twelve in the facts, the rest as a number.</summary>
    [Fact]
    public void ManyGamesOnAHardDiskAreCounted()
    {
        var software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]) { Games = Enumerable.Range(10, 20).Select(i => Game($"Game {i}", "Steam", $@"D:\SteamLibrary\steamapps\common\{i}")).ToList() };
        var f = One(new GamesOnHddCheck(), P(p => p with { Storage = Storage(DiskMedia.Hdd), Software = software }));
        Assert.Equal(("Game 10, Game 11, Game 12 (+17)", @"D:\SteamLibrary"), (f.Subject, f.InstanceKey));
        Assert.Equal(12, f.Facts.Count(x => x.LabelKey == "fact.gameOnDisk"));
        Assert.Equal("8", f.Facts.Single(x => x.LabelKey == "fact.moreGames").Value);
        AssertRenders(f);
    }

    /// <summary>A library without games slows nothing down: said, but not a problem. Minecraft's launcher says nothing about where the game is.</summary>
    [Fact]
    public void AnEmptyLibraryOnAHardDiskIsInformation()
    {
        var minecraft = new InstalledGame("Minecraft", "Minecraft Launcher", @"D:\Minecraft Launcher", null) { FilesElsewhere = true };
        var software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]) { Games = [minecraft] };
        var f = One(new GamesOnHddCheck(), P(p => p with { Storage = Storage(DiskMedia.Hdd, smr: true), Software = software }));
        Assert.Equal((FindingStatus.Info, "empty", @"D:\SteamLibrary"), (f.Status, f.Variant, f.Subject));
        AssertRenders(f);
        Assert.Empty(new GamesOnHddCheck().Evaluate(P(p => p with { Storage = Storage(DiskMedia.Hdd), Software = software with { GameLibraryPaths = [] } }), C));
    }

    /// <summary>A game moved with a link counts on the disk its files are on.</summary>
    [Fact]
    public void AMovedGameCountsWhereItsFilesAre()
    {
        var moved = Game("Moved", "GOG", @"C:\GOG\Moved") with { RealFolder = @"D:\Moved" };
        var f = One(new GamesOnHddCheck(), P(p => p with { Storage = Storage(DiskMedia.Hdd), Software = new SoftwareInfo([], [], []) { Games = [moved] } }));
        Assert.Equal(FindingStatus.Problem, f.Status);
    }

    /// <summary>OBS records to a hard disk: worth a word only on a shingled one, or beside games on the same disk; unknown says nothing.</summary>
    [Fact]
    public void RecordingToAShingledDiskIsInformation()
    {
        var software = new SoftwareInfo([], [], []) { RecordingFolders = [@"D:\OBS"] };
        IEnumerable<Finding> Results(bool smr, SoftwareInfo s) => new GamesOnHddCheck().Evaluate(P(p => p with { Storage = Storage(DiskMedia.Hdd, smr), Software = s }), C);
        var shingled = Assert.Single(Results(true, software));
        Assert.Equal((FindingStatus.Info, "recordings", @"D:\OBS"), (shingled.Status, shingled.Variant, shingled.Subject));
        // The recording can lose frames, the game loses none.
        Assert.Equal([Effect.None], shingled.Effects);
        AssertRenders(shingled);
        Assert.Empty(Results(false, software));
        Assert.Empty(Results(true, software with { RecordingFolders = null }));

        var both = Assert.Single(Results(false, software with { Games = [Game("Fortnite", "Epic Games", @"D:\Fortnite")] }));
        Assert.Equal((FindingStatus.Problem, null), (both.Status, both.Variant));
        Assert.Contains(@"D:\OBS", Page(both, "en").Split("## How we detected it")[0]);
        AssertRenders(both);
    }

    /// <summary>The drive of a game outside every library and the one OBS records to matter like the system drive.</summary>
    [Fact]
    public void LowSpaceWhereGamesOrRecordingsAreIsAProblem()
    {
        Finding On(SoftwareInfo s, string root) => new LowDiskSpaceCheck().Evaluate(P(p => p with { Storage = Storage(DiskMedia.Hdd, dataFree: 0.05), Software = s }), C).Single(f => f.Subject == root);
        var none = new SoftwareInfo([], [], []);
        Assert.Equal((FindingStatus.Info, "other"), (On(none, @"D:\").Status, On(none, @"D:\").Variant));
        Assert.Equal((FindingStatus.Info, "other"), (On(none with { RecordingFolders = null }, @"D:\").Status, On(none with { RecordingFolders = null }, @"D:\").Variant));
        var games = On(none with { Games = [Game("Fortnite", "Epic Games", @"D:\Fortnite")] }, @"D:\");
        Assert.Equal((FindingStatus.Problem, "games"), (games.Status, games.Variant));
        var recordings = On(none with { RecordingFolders = [@"D:\OBS"] }, @"D:\");
        Assert.Equal((FindingStatus.Problem, "recordings"), (recordings.Status, recordings.Variant));
        Assert.Contains("OBS", DocStore.Summary(DocStore.Get(recordings.Id, "de")!, recordings));
        foreach (var f in new[] { games, recordings }) AssertRenders(f);
    }

    /// <summary>
    /// The names of the games on a disk are what the result shows, not what it is: after one of them was uninstalled the same
    /// result was announced as solved, an ignored one came back, and the next visit called it new.
    /// </summary>
    [Fact]
    public void AnotherGameOnTheDiskIsStillTheSameResult()
    {
        Finding On(params string[] games) => One(new GamesOnHddCheck(), P(p => p with
        {
            Storage = Storage(DiskMedia.Hdd),
            Software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]) { Games = games.Select(g => Game(g, "Steam", @"D:\SteamLibrary\" + g)).ToList() },
        }));
        var (before, after) = (On("Alpha", "Beta"), On("Alpha"));
        Assert.NotEqual(before.Subject, after.Subject);
        Assert.Equal(IgnoredResults.Key(before), IgnoredResults.Key(after));
        // The key an earlier version stored for this library still counts.
        Assert.Equal(@"F12.gamesOnHdd#D:\SteamLibrary|D:\SteamLibrary@Problem", IgnoredResults.Key(after));
    }

    /// <summary>The first step names the page the button opens: Clean up for the system drive, What takes up space for the others.</summary>
    [Theory]
    [InlineData("system", "Cleanup", "Clean up", "Bereinigen")]
    [InlineData("games", "Storage", "What takes up space", "Was Platz braucht")]
    [InlineData("recordings", "Storage", "What takes up space", "Was Platz braucht")]
    [InlineData("other", "Storage", "What takes up space", "Was Platz braucht")]
    public void TheFirstStepOfAFullDriveNamesThePageItsButtonOpens(string variant, string opens, string english, string german)
    {
        var f = new Finding { Id = LowDiskSpaceCheck.Id, Kind = FindingKind.Finding, Status = variant == "other" ? FindingStatus.Info : FindingStatus.Problem, Variant = variant, Params = new Dictionary<string, string> { ["volume"] = "D:" } };
        Assert.Equal(opens, C.Guide.For(f)!.Next!.Page);
        foreach (var (lang, page) in new[] { ("en", english), ("de", german) })
        {
            var line = DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current).Split('\n').First(l => l.StartsWith("1. ", StringComparison.Ordinal));
            Assert.Contains($"**{page}**", line, StringComparison.Ordinal);
            Assert.Contains("Tunero", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SsdLibrarySummaryDoesNotSayHardDisk()
    {
        var software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]);
        var ssd = One(new GamesOnHddCheck(), P(p => p with { Storage = Storage(DiskMedia.Ssd), Software = software }));
        Assert.Equal(FindingStatus.Ok, ssd.Status);
        AssertRenders(ssd);
        Assert.DoesNotContain("hard disk", DocStore.Summary(DocStore.Get(ssd.Id, "en")!, ssd), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Festplatte", DocStore.Summary(DocStore.Get(ssd.Id, "de")!, ssd), StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(DocStore.Summary(DocStore.Get(ssd.Id, "en")!, ssd));
    }

    [Fact]
    public void LowSpaceOnADataDriveIsInfoOnSystemAndGameDrivesProblem()
    {
        var software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]);
        var results = new LowDiskSpaceCheck().Evaluate(P(p => p with { Storage = Storage(DiskMedia.Hdd, systemFree: 0.05, dataFree: 0.05), Software = software }), C).ToList();
        Assert.Equal(FindingStatus.Problem, results.Single(f => f.Subject == @"C:\").Status);
        Assert.Equal(FindingStatus.Problem, results.Single(f => f.Subject == @"D:\").Status);
        var backup = results.Single(f => f.Subject == @"E:\"); // 5 % free, no game library
        Assert.Equal(FindingStatus.Info, backup.Status);
        foreach (var f in results) AssertRenders(f);
    }

    [Fact]
    public void MissingTrimValueMeansTrimOn()
    {
        HardwareProfile T(TrimSetting? trim) => P(p => p with { Storage = Storage(DiskMedia.Ssd), Extras = new HardwareExtras { Trim = trim } });
        var ok = One(new TrimCheck(), T(new TrimSetting(null)));
        Assert.Equal(FindingStatus.Ok, ok.Status); // NTFS default: TRIM on unless an administrator disables it
        AssertRenders(ok);
        Assert.Equal(FindingStatus.Ok, One(new TrimCheck(), T(new TrimSetting(0))).Status);
        Assert.Equal(FindingStatus.Problem, One(new TrimCheck(), T(new TrimSetting(1))).Status);
        Assert.Equal(FindingStatus.Unknown, One(new TrimCheck(), T(null)).Status);
    }

    // ---------------- F15 / A.biosAge clocks, F21 BCD ----------------

    [Fact]
    public void DriverAgeUsesInjectedClockAndSkipsUnusedDesktopIgpu()
    {
        var today = new DateTime(2026, 10, 10);
        var old = Dgpu() with { DriverDate = today.AddDays(-184) };
        var p = P(p => p with { Gpus = [Igpu() with { DriverDate = today.AddDays(-900) }, old], Displays = [Monitor("AOC", old.Name, primary: true)] });
        var f = Assert.Single(new GpuDriverAgeCheck(() => today).Evaluate(p, C)); // the unused iGPU gets no driver advice
        Assert.Equal((FindingStatus.Problem, "184"), (f.Status, f.Facts.Single(x => x.LabelKey == "fact.driverAgeDays").Value));
        AssertRenders(f);
        Assert.Equal(FindingStatus.Ok, new GpuDriverAgeCheck(() => today.AddDays(-100)).Evaluate(p, C).Single().Status);
        // On a laptop the iGPU drives the panel: it is checked.
        Assert.Equal(2, new GpuDriverAgeCheck(() => today).Evaluate(p with { System = LaptopSystem }, C).Count());
    }

    /// <summary>Graphics on NVIDIA's Kepler list or AMD's legacy list cannot get a newer driver: information, not a problem.</summary>
    [Theory]
    [InlineData("NVIDIA GeForce GTX 780 Ti", Vendor.Nvidia, true)]
    [InlineData("NVIDIA GeForce GT 730", Vendor.Nvidia, true)]
    [InlineData("NVIDIA GeForce GTX TITAN Black", Vendor.Nvidia, true)]
    [InlineData("NVIDIA GeForce GTX 750 Ti", Vendor.Nvidia, false)]   // Maxwell
    [InlineData("NVIDIA GeForce GTX TITAN X", Vendor.Nvidia, false)]  // Maxwell
    [InlineData("NVIDIA GeForce GTX 1060 6GB", Vendor.Nvidia, false)]
    [InlineData("NVIDIA GeForce GTX 680M", Vendor.Nvidia, false)]      // notebook: not on the desktop list
    [InlineData("AMD Radeon R9 390 Series", Vendor.Amd, true)]
    [InlineData("AMD Radeon R9 380X", Vendor.Amd, true)]
    [InlineData("AMD Radeon (TM) R9 Fury Series", Vendor.Amd, true)]
    [InlineData("AMD Radeon(TM) R9 Fury Series", Vendor.Amd, true)]
    [InlineData("AMD Radeon HD 7970", Vendor.Amd, true)]
    [InlineData("AMD Radeon R7 Graphics", Vendor.Amd, true)]
    [InlineData("AMD Radeon RX 580 2048SP", Vendor.Amd, false)]       // Polaris
    [InlineData("AMD Radeon RX 7900 XTX", Vendor.Amd, false)]
    public void LegacyGraphicsGetInformationInsteadOfAProblem(string name, Vendor vendor, bool legacy)
    {
        var today = new DateTime(2026, 10, 10);
        var gpu = Dgpu() with { Name = name, Vendor = vendor, DriverDate = today.AddDays(-900) };
        var f = Assert.Single(new GpuDriverAgeCheck(() => today).Evaluate(P(p => p with { Gpus = [gpu], Displays = [Monitor("AOC", name, primary: true)] }), C));
        Assert.Equal(legacy ? (FindingStatus.Info, "legacy") : (FindingStatus.Problem, (string?)null), (f.Status, f.Variant));
        AssertRenders(f);
    }

    [Fact]
    public void BiosAgeUsesInjectedClock()
    {
        var p = P(p => p with { Firmware = TestData.Firmware() with { BiosDate = new DateTime(2025, 1, 1) } });
        Assert.Equal("old", One(new BiosAgeCheck(() => new DateTime(2026, 10, 10)), p).Variant);
        Assert.Null(One(new BiosAgeCheck(() => new DateTime(2025, 6, 1)), p).Variant);
    }

    [Fact]
    public void LeftoverCheckWithInjectedBcd()
    {
        using var fx = new EngineFixture();
        var reads = LeftoverReads.From(fx.Engine) with { HostsFile = () => "" };
        Finding With(Func<IReadOnlyDictionary<string, string>?> bcd) => One(new LeftoverCheck(fx.Registry, bcd, reads), P());
        var note = With(() => new Dictionary<string, string> { ["useplatformclock"] = "Yes", ["description"] = "Windows 11" });
        Assert.Equal((FindingStatus.Info, "boot"), (note.Status, note.Variant));
        AssertRenders(note);
        Assert.Equal(FindingStatus.Ok, With(() => new Dictionary<string, string> { ["description"] = "Windows 11" }).Status);
        // "No" is the timer Windows picks anyway: not a leftover.
        Assert.Equal(FindingStatus.Ok, With(() => new Dictionary<string, string> { ["useplatformclock"] = "No" }).Status);
        // bcdedit prints booleans in the display language: Ja and Nein on German Windows.
        Assert.Equal(FindingStatus.Info, With(() => new Dictionary<string, string> { ["useplatformclock"] = "Ja" }).Status);
        Assert.Equal(FindingStatus.Ok, With(() => new Dictionary<string, string> { ["useplatformclock"] = "Nein" }).Status);
        Assert.Equal(FindingStatus.Unknown, With(() => null).Status);
        Assert.Equal(FindingStatus.Unknown, With(() => throw new UnauthorizedAccessException()).Status);
    }

    /// <summary>In a virtual machine the memory, BIOS, PCIe and disk advice concerns the host or emulated hardware: those checks do not run.</summary>
    [Fact]
    public void HardwareAdviceIsSkippedInAVirtualMachine()
    {
        string[] physical = ["A.dualChannel", "A.xmp", "A.biosAge", "A.systemHdd", "A.mixedRam"];
        // Data on which each of the five has something to say: two different modules and Windows on a hard disk.
        var data = Mem(Amd("AMD Ryzen 7 7700X 8-Core Processor", 25, 97, "AM5", 32), Module(4800, "CMK32GX5M2B6000C30", 34), Module(4800, "CMK32GX5M2B6400C32", 34, locator: "DIMM_B1")) with
        {
            Storage = new StorageInfo([new PhysicalDisk(0, "ST2000DM008", DiskMedia.Hdd, DiskBus.Sata, 2_000_000_000_000, DiskHealthStatus.Healthy, false)],
                [new Volume(@"C:\", "", 2_000_000_000_000, 1_000_000_000_000, 0, true)]),
        };
        var real = data with { System = new SystemInfo("ASUS", "System Product Name", [3], false, false, HypervisorPresent: true) };
        var vm = data with { System = new SystemInfo("Microsoft Corporation", "Virtual Machine", [3], false, false, HypervisorPresent: true) };
        Assert.False(real.System!.IsVirtualMachine); // memory integrity on a real PC: a hypervisor, but no VM
        Assert.True(vm.System!.IsVirtualMachine);
        Assert.True(new SystemInfo("VMware, Inc.", "VMware20,1", [1], false, false, true).IsVirtualMachine);
        Assert.True(new SystemInfo("Xen", "HVM domU", [1], false, false, true).IsVirtualMachine);
        Assert.False(new SystemInfo("ADATA", "XENIA 15", [10], true, true, false).IsVirtualMachine); // a gaming laptop (linux-hardware.org probe d1a19f992d)
        var onReal = new FindingEngine(CatalogData.Current).Evaluate(real).Select(f => f.Id).ToHashSet();
        var onVm = new FindingEngine(CatalogData.Current).Evaluate(vm).Select(f => f.Id).ToHashSet();
        Assert.All(physical, id => Assert.Contains(id, onReal));
        Assert.All(physical, id => Assert.DoesNotContain(id, onVm));
        Assert.Contains(LeftoverCheck.Id, onVm); // other checks still run
    }

    /// <summary>
    /// A guest on an X3D host reports the host's processor name, but has no AMD chipset devices and no say over core
    /// parking on the host: the chipset package and X3D power plan advice do not run in a virtual machine.
    /// </summary>
    [Fact]
    public void AmdChipsetAndX3dAdviceIsSkippedInAVirtualMachine()
    {
        var cpu = Amd("AMD Ryzen 9 7950X3D 16-Core Processor", 25, 97, "AM5", 96, 32);
        HardwareProfile On(SystemInfo system) => P(p => p with
        {
            System = system,
            Cpu = cpu,
            Power = Power(true, personality: PowerPersonality.HighPerformance),
            Extras = new HardwareExtras { Programs = [new InstalledProgram("Steam", null, null, false)] },
        });
        var real = On(new SystemInfo("ASUS", "System Product Name", [3], false, false, HypervisorPresent: true));
        var vm = On(new SystemInfo("Microsoft Corporation", "Virtual Machine", [3], false, false, HypervisorPresent: true));
        var onReal = new FindingEngine(CatalogData.Current).Evaluate(real);
        var onVm = new FindingEngine(CatalogData.Current).Evaluate(vm).Select(f => f.Id).ToHashSet();
        Assert.Equal(FindingStatus.Problem, Assert.Single(onReal, f => f.Id == AmdChipsetCheck.Id).Status);
        Assert.Equal(FindingStatus.Problem, Assert.Single(onReal, f => f.Id == X3dCheck.Id).Status);
        Assert.DoesNotContain(AmdChipsetCheck.Id, onVm);
        Assert.DoesNotContain(X3dCheck.Id, onVm);
    }

    /// <summary>The engine hands its BCD reader to F21 (the app builds the engine, never the check itself).</summary>
    [Fact]
    public void FindingEngineGivesTheBcdReaderToTheLeftoverCheck()
    {
        var findings = new FindingEngine(CatalogData.Current, bcd: () => new Dictionary<string, string> { ["useplatformclock"] = "Yes" }).Evaluate(P());
        Assert.Equal("boot", Assert.Single(findings, f => f.Id == LeftoverCheck.Id).Variant);
        Assert.Equal(FindingStatus.Unknown, Assert.Single(new FindingEngine(CatalogData.Current).Evaluate(P()), f => f.Id == LeftoverCheck.Id).Status);
    }

    // ---------------- G.access / A.virtualization ----------------

    private static HardwareProfile Ac(string? id, string name, Func<FirmwareInfo, FirmwareInfo>? fw = null) => P(p => p with
    {
        Firmware = fw?.Invoke(TestData.Firmware()) ?? TestData.Firmware(),
        Software = new SoftwareInfo(id is null ? [] : [new AntiCheatPresence(id, name, ["x"])], [], []),
    });

    [Fact]
    public void UnreadableDeviceGuardIsUnknownNotOff()
    {
        // A BIOS from before the board makers' fixes would give Vanguard's own note (HardwareFactTests).
        var f = One(new GameAccessCheck(), Ac("vanguard", "Riot Vanguard", fw => fw with { VbsStatus = -1, HvciRunning = false, BiosDate = new DateTime(2026, 1, 15) }));
        Assert.False(f.Params.ContainsKey("missing_hvci"));
        Assert.Equal("@unknown", f.Facts.Single(x => x.LabelKey == "fact.hvci").Value);
        Assert.Equal(FindingStatus.Ok, f.Status);
        Assert.Equal(TriState.Unknown, GameAccessCheck.PartState(TestData.Firmware() with { VbsStatus = -1 }, "vbs"));
        AssertRenders(f);
    }

    [Fact]
    public void FaceitAsksForVirtualizationBasedSecurity()
    {
        // VBS running without memory integrity: FACEIT's IOMMU requirement is met by VBS, memory integrity is per account.
        var vbsOn = One(new GameAccessCheck(), Ac("faceit", "FACEIT Anti-Cheat", fw => fw with { VbsStatus = 2, HvciRunning = false }));
        Assert.False(vbsOn.Params.ContainsKey("missing_vbs"));
        var vbsOff = One(new GameAccessCheck(), Ac("faceit", "FACEIT Anti-Cheat", fw => fw with { VbsStatus = 0, HvciRunning = false }));
        Assert.Equal((FindingStatus.Info, "sometimes", "yes"), (vbsOff.Status, vbsOff.Variant, vbsOff.Params["missing_vbs"]));
        Assert.Contains(vbsOff.Facts, x => x.LabelKey == "fact.sometimes.vbs");
        AssertRenders(vbsOff);

        var virt = One(new VirtualizationCheck(), Ac("faceit", "FACEIT Anti-Cheat") with { Extras = new HardwareExtras { Virtualization = new VirtualizationInfo(false, true, false) } });
        Assert.Equal((FindingStatus.Problem, "antiCheat"), (virt.Status, virt.Variant));
    }

    [Fact]
    public void NoAntiCheatOkHasItsOwnVariant()
    {
        var f = One(new GameAccessCheck(), Ac(null, ""));
        Assert.Equal((FindingStatus.Ok, "none"), (f.Status, f.Variant));
        AssertRenders(f);
        Assert.Null(One(new GameAccessCheck(), Ac("vanguard", "Riot Vanguard", fw => fw with { HvciRunning = true, BiosDate = new DateTime(2026, 1, 15) })).Variant);
    }

    /// <summary>The software could not be read: whether an anti-cheat is installed is unknown, not "none".</summary>
    [Fact]
    public void UnreadSoftwareIsNotReportedAsNoAntiCheat()
    {
        HardwareProfile Unread(TriState secureBoot) => P(p => p with
        {
            Software = null, Firmware = TestData.Firmware() with { SecureBoot = secureBoot }, Gpus = [Igpu(), Dgpu()],
            ProbeErrors = new Dictionary<string, string> { ["Software"] = "no answer" },
        });
        var f = One(new GameAccessCheck(), Unread(TriState.Yes));
        Assert.Equal((FindingStatus.Unknown, (string?)null), (f.Status, f.Variant));
        Assert.Equal("@unknown", f.Facts.Single(x => x.LabelKey == "fact.antiCheats").Value);
        AssertRenders(f);
        // A missing part is known all the same.
        Assert.Equal((FindingStatus.Info, "baseline"), (One(new GameAccessCheck(), Unread(TriState.No)).Status, One(new GameAccessCheck(), Unread(TriState.No)).Variant));

        using var registry = new SandboxRegistry();
        foreach (var check in new IFindingCheck[] { new GamesOnHddCheck(), new GpuPreferenceCheck(registry) })
        {
            var unread = One(check, Unread(TriState.Yes));
            Assert.Equal(FindingStatus.Unknown, unread.Status);
            AssertRenders(unread);
            Assert.Empty(check.Evaluate(P(p => p with { Software = null, Gpus = [Igpu(), Dgpu()] }), C)); // no failed probe: silent
        }
        // One graphics card only: the question does not come up.
        Assert.Empty(new GpuPreferenceCheck(registry).Evaluate(Unread(TriState.Yes) with { Gpus = [Dgpu()] }, C));
    }

    [Theory]
    [InlineData("1.2", TriState.No)]
    [InlineData("2.0", TriState.Yes)]
    [InlineData(null, TriState.Unknown)]
    [InlineData("Not Supported", TriState.Unknown)]
    public void OnlyAKnownOldTpmCountsAsMissingTpm2(string? version, TriState expected)
    {
        Assert.Equal("2.0", Hardware.Probes.FirmwareProbe.SpecVersion("2.0, 0, 1.59"));
        Assert.Null(Hardware.Probes.FirmwareProbe.SpecVersion("Not Supported"));
        Assert.Null(Hardware.Probes.FirmwareProbe.SpecVersion(""));
        var fw = TestData.Firmware() with { TpmPresent = TriState.Yes, TpmReady = TriState.Yes, TpmSpecVersion = version };
        Assert.Equal(expected, GameAccessCheck.PartState(fw, "tpm2"));
        if (version is null) Assert.Equal("@unknown", One(new GameAccessCheck(), P(p => p with { Firmware = fw })).Facts.Single(x => x.LabelKey == "fact.tpm").Value);
    }

    [Fact]
    public void JavelinRequirementsAreOnlySometimes()
    {
        // EA: "Some EA games require Secure Boot"; TPM 2.0 for Battlefield 6. Not every Javelin game is blocked.
        var f = One(new GameAccessCheck(), Ac("javelin", "EA Javelin", fw => fw with { SecureBoot = TriState.No, TpmPresent = TriState.No }));
        Assert.Equal((FindingStatus.Info, "sometimes"), (f.Status, f.Variant));
        Assert.Equal(("yes", "yes"), (f.Params["missing_secureBoot"], f.Params["missing_tpm2"]));
        AssertRenders(f);
    }

    /// <summary>
    /// Easy Anti-Cheat asks for Secure Boot in some games and names no UEFI. On a PC that starts without it, Secure Boot alone
    /// would end the start of Windows: the page has the conversion of the drive before it, and the BIOS list waits for it.
    /// </summary>
    [Theory]
    [InlineData(PartitionStyle.Mbr, true)]
    [InlineData(PartitionStyle.Unknown, true)]
    [InlineData(PartitionStyle.Gpt, false)]
    public void SecureBootBringsTheStepToUefi(PartitionStyle style, bool convert)
    {
        var pc = Ac("eac", "Easy Anti-Cheat", fw => fw with { IsUefi = false, SecureBoot = TriState.No, SystemDiskPartitionStyle = style });
        var f = One(new GameAccessCheck(), pc);
        Assert.Equal((FindingStatus.Info, "sometimes", "yes"), (f.Status, f.Variant, f.Params["missing_uefi"]));
        Assert.Contains("@accessUefi", f.Params["optional"], StringComparison.Ordinal);
        foreach (var lang in Docs.DocStore.Languages)
        {
            var page = Docs.DocStore.RenderFinding(Docs.DocStore.Get(f.Id, lang)!, f, Docs.Labels.Current);
            Assert.Equal(convert, page.Contains("mbr2gpt /convert", StringComparison.Ordinal));
            // Converting happens in Windows, so it stands before the way into the BIOS, and CSM goes off after it.
            var open = page.IndexOf(lang == "de" ? "Öffne das BIOS" : "Open the BIOS", StringComparison.Ordinal);
            Assert.InRange(open, page.IndexOf("mbr2gpt /convert", StringComparison.Ordinal) + 1, page.IndexOf("**CSM**", StringComparison.Ordinal));
            // The last one: the facts above the steps name Secure Boot too.
            Assert.InRange(page.IndexOf(convert ? "mbr2gpt" : "**CSM**", StringComparison.Ordinal), 0, page.LastIndexOf("**Secure Boot:**", StringComparison.Ordinal));
        }
        Assert.Equal(convert ? ["csm", "secureBoot"] : [], BiosVisit.For([f], pc, C).AfterConversion);
        // A PC with UEFI needs only the switch.
        Assert.Equal("", One(new GameAccessCheck(), Ac("eac", "Easy Anti-Cheat", fw => fw with { SecureBoot = TriState.No })).Params.GetValueOrDefault("missing_uefi", ""));
    }

    // ---------------- A.raptorlake / A.rebar data ----------------

    private static CpuInfo Intel(string name, int model, uint microcode) => new(name, Vendor.Intel, 6, model, 2, 10, 16, 2500, "LGA1700",
        microcode, microcode, "test", [new CacheDomain(3, 20L << 20, 0xFFFF, 0)], new Dictionary<int, int> { [0] = 4, [1] = 6 });

    [Fact]
    public void RaptorLakeModel191IsNotFlagged()
    {
        // Model 191 (06-bf) uses the 0x3x microcode series: it can never reach 0x12F.
        Assert.Empty(new MicrocodeCheck().Evaluate(P(p => p with { Cpu = Intel("13th Gen Intel(R) Core(TM) i5-13400F", 191, 0x3E) }), C));
        var f = One(new MicrocodeCheck(), P(p => p with { Cpu = Intel("13th Gen Intel(R) Core(TM) i5-13600K", 183, 0x12B) }));
        Assert.Equal((FindingStatus.Problem, true), (f.Status, f.Critical));
        Assert.Equal(FindingStatus.Ok, One(new MicrocodeCheck(), P(p => p with { Cpu = Intel("13th Gen Intel(R) Core(TM) i5-13600K", 183, 0x12F) })).Status);

        // BIOS revision unknown: a running revision that is too low proves the problem; a high one may come from Windows.
        var unknownBios = Intel("13th Gen Intel(R) Core(TM) i5-13600K", 183, 0x12F) with { MicrocodeBios = null };
        Assert.Equal(FindingStatus.Unknown, One(new MicrocodeCheck(), P(p => p with { Cpu = unknownBios })).Status);
        Assert.Equal(FindingStatus.Problem, One(new MicrocodeCheck(), P(p => p with { Cpu = unknownBios with { MicrocodeCurrent = 0x12B } })).Status);
    }

    [Theory]
    [InlineData("NVIDIA Quadro RTX 4000", Vendor.Nvidia, false)]   // Turing workstation card: no ReBAR
    [InlineData("Quadro RTX 3000", Vendor.Nvidia, false)]
    [InlineData("NVIDIA GeForce RTX 3080", Vendor.Nvidia, true)]
    [InlineData("NVIDIA GeForce RTX 4060 Laptop GPU", Vendor.Nvidia, true)]
    [InlineData("AMD Radeon RX 5700 XT", Vendor.Amd, true)]        // AMD GD-178: RX 5000 compatible
    [InlineData("AMD Radeon RX 580 Series", Vendor.Amd, false)]
    [InlineData("Intel(R) Arc(TM) Pro B50 Graphics", Vendor.Intel, true)]
    public void RebarRules(string name, Vendor vendor, bool supported)
    {
        var rule = GpuProbe.RebarSupport(TestData.Gpu(name, vendor, null), C);
        Assert.NotNull(rule);
        Assert.Equal(supported, rule.Supported);
    }

    [Fact]
    public void WorkstationRtxWithoutGeForceGetsNoAdvice() =>
        Assert.Null(GpuProbe.RebarSupport(TestData.Gpu("NVIDIA RTX 4000 Ada Generation", Vendor.Nvidia, null), C));

    [Fact]
    public void QuadroGetsNoBiosAdvice()
    {
        // Only the owner of one of the four cards reads about their firmware update.
        foreach (var (card, update) in new[] { ("RTX 3060 Ti", "yes"), ("RTX 3070", "yes"), ("RTX 3090", "yes"), ("RTX 3070 Ti", ""), ("RTX 3080 Laptop GPU", ""), ("RTX 3060", ""), ("RTX 5080", "") })
            Assert.Equal(update, One(new RebarCheck(), P(p => p with { Gpus = [TestData.Gpu($"NVIDIA GeForce {card}", Vendor.Nvidia, 256L << 20)] })).Params["cardUpdate"]);
        var f = One(new RebarCheck(), P(p => p with { Gpus = [TestData.Gpu("NVIDIA Quadro RTX 5000", Vendor.Nvidia, 256L << 20)] }));
        Assert.Equal((FindingStatus.Unsupported, "unsupported"), (f.Status, f.Variant));
    }

    [Fact]
    public void Rx5000WithSmallBarIsProblemWithImpact2()
    {
        var f = One(new RebarCheck(), P(p => p with { Cpu = TestData.Cpu13700K(), Gpus = [TestData.Gpu("AMD Radeon RX 5700 XT", Vendor.Amd, 256L << 20)] }));
        Assert.Equal((FindingStatus.Problem, "off", 2), (f.Status, f.Variant, f.Impact));
        AssertRenders(f);
        var arc = One(new RebarCheck(), P(p => p with { Gpus = [TestData.Gpu("Intel(R) Arc(TM) B580 Graphics", Vendor.Intel, 256L << 20)] }));
        Assert.Equal(4, arc.Impact); // Intel calls ReBAR required for Arc; measured about 23 % without it
        var nvidia = One(new RebarCheck(), P(p => p with { Cpu = TestData.Cpu13700K(), Gpus = [TestData.Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia, 256L << 20)] }));
        Assert.Equal(1, nvidia.Impact); // 0 to 2 % on average
    }

    [Fact]
    public void XmpImpactDependsOnTheProcessor()
    {
        // TechSpot 2024: 11 to 12 % for a Ryzen 7 7700X and a Core i7-12700K, 4 % for a 7800X3D and a 14700K.
        Assert.Equal(3, XmpCheck.Impact(TestData.Cpu9700K() with { Name = "12th Gen Intel(R) Core(TM) i7-12700K" }, C));
        Assert.Equal(1, XmpCheck.Impact(TestData.Cpu13700K(), C));
        Assert.Equal(1, XmpCheck.Impact(TestData.Cpu9700K() with { Name = "14th Gen Intel(R) Core(TM) i7-14700K" }, C));
        Assert.Equal(3, XmpCheck.Impact(null, C));
    }

    [Fact]
    public void RebarOffOnAnOlderPlatformIsInfo()
    {
        HardwareProfile R(CpuInfo cpu) => P(p => p with { Cpu = cpu, Gpus = [TestData.Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia, 256L << 20)] });
        // NVIDIA names Intel Core 10th gen and newer, AMD names Ryzen 3000 and newer.
        var coffeeLake = One(new RebarCheck(), R(TestData.Cpu9700K()));
        Assert.Equal((FindingStatus.Info, "platform"), (coffeeLake.Status, coffeeLake.Variant));
        AssertRenders(coffeeLake);
        Assert.Equal("platform", One(new RebarCheck(), R(Amd("AMD Ryzen 7 2700X Eight-Core Processor", 23, 8, "AM4", 16))).Variant);
        Assert.Equal("platform", One(new RebarCheck(), R(Amd("AMD Ryzen 5 3400G with Radeon Vega Graphics", 23, 24, "AM4", 4))).Variant);
        Assert.Equal("off", One(new RebarCheck(), R(Amd("AMD Ryzen 5 3600 6-Core Processor", 23, 113, "AM4", 32))).Variant);
        Assert.Equal("off", One(new RebarCheck(), R(TestData.Cpu9700K() with { Name = "Intel(R) Core(TM) i5-10400F CPU @ 2.90GHz" })).Variant);
        Assert.Equal("off", One(new RebarCheck(), R(TestData.Cpu9700K() with { Name = "Intel(R) Core(TM) Ultra 7 265K" })).Variant);
    }

    [Fact]
    public void LaptopRebarOffIsInfoWithoutBiosAdvice()
    {
        var f = One(new RebarCheck(), P(p => p with { System = LaptopSystem, Gpus = [TestData.Gpu("NVIDIA GeForce RTX 4060 Laptop GPU", Vendor.Nvidia, 256L << 20)] }));
        Assert.Equal((FindingStatus.Info, "laptop", "yes"), (f.Status, f.Variant, f.Params["laptop"]));
        AssertRenders(f);
    }

    [Fact]
    public void RebarBiosPathUsesThePlatform()
    {
        HardwareProfile R(CpuInfo cpu) => P(p => p with
        {
            Cpu = cpu,
            Firmware = TestData.Firmware("ASRock") with { BoardProduct = "B650M Pro RS" },
            Gpus = [TestData.Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia, 256L << 20)],
        });
        var amd = One(new RebarCheck(), R(Amd("AMD Ryzen 7 7800X3D 8-Core Processor", 25, 97, "AM5", 96)));
        Assert.Equal(C.Bios.Find("ASRock", "amd", "rebar")!.Path, amd.Params["menuPath"]);
        var intel = One(new RebarCheck(), R(TestData.Cpu9700K()));
        Assert.Contains("Chipset Configuration", intel.Params["menuPath"]);
        Assert.Equal("*", RebarCheck.BiosPlatform(null));
    }

    // ---------------- A.pcieLink / A.amdAdrenalin ----------------

    [Fact]
    public void LaptopGpuLinkIsDesignNotAProblem()
    {
        var gpu = Dgpu("NVIDIA GeForce RTX 4070 Laptop GPU") with { CardLink = new PcieLink(4, 8, 4, 16), PlatformPortLink = new PcieLink(4, 8, 4, 8) };
        var f = One(new PcieLinkCheck(), P(p => p with { System = LaptopSystem, Gpus = [gpu] }));
        Assert.Equal((FindingStatus.Info, "designLimited"), (f.Status, f.Variant));
        AssertRenders(f);
        // On a desktop 8 lanes of PCIe 4.0 cost a few percent: a note. Half of that is a problem.
        Assert.Equal((FindingStatus.Info, "slotLimited"), (One(new PcieLinkCheck(), P(p => p with { Gpus = [gpu] })).Status, One(new PcieLinkCheck(), P(p => p with { Gpus = [gpu] })).Variant));
        var slow = gpu with { PlatformPortLink = new PcieLink(3, 8, 3, 8) };
        Assert.Equal(FindingStatus.Problem, One(new PcieLinkCheck(), P(p => p with { Gpus = [slow] })).Status);
    }

    [Fact]
    public void RadeonProGetsNoAdrenalinSteps()
    {
        Assert.Empty(new AmdAdrenalinCheck().Evaluate(P(p => p with { Gpus = [TestData.Gpu("AMD Radeon PRO W7800", Vendor.Amd, null)] }), C));
        Assert.Empty(new AmdAdrenalinCheck().Evaluate(P(p => p with { Gpus = [TestData.Gpu("AMD Radeon(TM) Pro WX 3200 Series", Vendor.Amd, null)] }), C));
        var f = One(new AmdAdrenalinCheck(), P(p => p with { Gpus = [TestData.Gpu("AMD Radeon RX 7800 XT", Vendor.Amd, null)] }));
        Assert.Equal(FindingStatus.Info, f.Status);
        AssertRenders(f);
    }

    // ---------------- A.apo ----------------

    [Fact]
    public void ApoOnLaptopsPointsToTheLaptopMaker()
    {
        var hx = One(new ApoCheck(), P(p => p with { System = LaptopSystem, Cpu = TestData.Cpu9700K() with { Name = "Intel(R) Core(TM) i9-14900HX" }, Extras = new HardwareExtras() }));
        Assert.Equal((FindingStatus.Info, "yes"), (hx.Status, hx.Params["laptop"]));
        AssertRenders(hx);
        Assert.Contains("laptop maker", DocStore.RenderFinding(DocStore.Get(hx.Id, "en")!, hx, Labels.Current));
        var k = One(new ApoCheck(), P(p => p with { Cpu = TestData.Cpu9700K() with { Name = "Intel(R) Core(TM) i5-14600K" }, Extras = new HardwareExtras() }));
        Assert.Equal("", k.Params["laptop"]);
        Assert.Empty(new ApoCheck().Evaluate(P(p => p with { Cpu = TestData.Cpu9700K() with { Name = "13th Gen Intel(R) Core(TM) i5-13600K" } }), C));
    }

    // ---------------- A.amdFtpm ----------------

    [Fact]
    public void MobileAgesaFallsBackToTheBiosDate()
    {
        Assert.False(AmdFtpmCheck.IsAm4(Amd("AMD Ryzen 7 5800H with Radeon Graphics", 25, 80, "FP6", 16), false)); // mini PC: no battery
        Assert.False(AmdFtpmCheck.IsAm4(Amd("AMD Ryzen 5 5625U with Radeon Graphics", 25, 80, "", 16), false));
        Assert.True(AmdFtpmCheck.IsAm4(Amd("AMD Ryzen 7 5700G with Radeon Graphics", 25, 80, "AM4", 16), false));

        var cpu = Amd("AMD Ryzen 7 5700G with Radeon Graphics", 25, 80, "AM4", 16);
        HardwareProfile F(string source, Version agesa) => P(p => p with
        {
            Cpu = cpu,
            Firmware = TestData.Firmware() with { BiosDate = new DateTime(2023, 1, 1) },
            Extras = new HardwareExtras { TpmManufacturer = "AMD", Agesa = agesa, AgesaSource = source },
        });
        var mobile = One(new AmdFtpmCheck(), F("AGESA CezannePI-FP6 1.0.1.1", new Version(1, 0, 1, 1)));
        Assert.Equal(("date", FindingStatus.Ok), (mobile.Variant, mobile.Status)); // 1.0.1.1 is not below AMD's desktop 1.2.0.7
        var desktop = One(new AmdFtpmCheck(), F("AGESA ComboAM4v2PI 1.2.0.3c", new Version(1, 2, 0, 3)));
        Assert.Equal(("agesa", FindingStatus.Problem), (desktop.Variant, desktop.Status));
    }

    [Fact]
    public void FindsAgesaWithItsSourceString()
    {
        var found = ExtrasProbe.FindAgesa(["American Megatrends", "AGESA!V9 ComboAM4v2PI 1.2.0.7", "Default string"]);
        Assert.Equal((new Version(1, 2, 0, 7), "AGESA!V9 ComboAM4v2PI 1.2.0.7"), found);
        Assert.Null(ExtrasProbe.FindAgesa(["American Megatrends"]));
    }

    // ---------------- memory: A.ryzenMemory, A.dualChannel, A.xmp ----------------

    /// <summary>Some boards number the slots per channel: two rows "DIMM 1" read like the same module twice.</summary>
    [Fact]
    public void SlotsWithTheSameNameSayTheirChannel()
    {
        var cpu = Amd("AMD Ryzen 7 9850X3D 8-Core Processor", 26, 68, "AM5", 96);
        string[] Rows(params MemoryModule[] modules) => [.. new XmpCheck().Evaluate(Mem(cpu, modules), C).SelectMany(f => f.Facts).Where(f => f.LabelKey == "fact.ramModule").Select(f => f.Value.Split(':')[0])];
        var one = Module(6000, "CMK32GX5M2B6000Z30", 34, locator: "DIMM 1") with { BankLabel = "P0 CHANNEL A" };
        Assert.Equal(["DIMM 1 (P0 CHANNEL A)", "DIMM 1 (P0 CHANNEL B)"], Rows(one, one with { BankLabel = "P0 CHANNEL B" }));
        Assert.Equal(["DIMM 1", "DIMM 2"], Rows(one, one with { DeviceLocator = "DIMM 2" }));
        // A label that is the same too tells nothing.
        Assert.Equal(["DIMM 1", "DIMM 1"], Rows(one, one));
        Assert.Equal(["DIMM 1", "DIMM 1"], Rows(one with { BankLabel = "" }, one with { BankLabel = "" }));
    }

    private static MemoryModule Module(int configured, string part, int type, int formFactor = 8, string locator = "DIMM_A1") =>
        new(16L << 30, configured, configured, part, "Corsair", locator, "BANK 0", type, formFactor);

    private static HardwareProfile Mem(CpuInfo cpu, params MemoryModule[] modules) =>
        P(p => p with { Cpu = cpu, Memory = new MemoryInfo(modules.Sum(m => m.CapacityBytes), modules) });

    [Fact]
    public void RyzenMemoryBelowRangeWithUnknownKitIsUnknown()
    {
        var am4 = Amd("AMD Ryzen 7 5800X 8-Core Processor", 25, 33, "AM4", 32);
        var f = One(new RyzenMemoryCheck(), Mem(am4, Module(2666, "M378A2K43DB1-CTD", 26), Module(2666, "M378A2K43DB1-CTD", 26)));
        Assert.Equal(FindingStatus.Unknown, f.Status); // XMP off or a slow kit: cannot tell
        AssertRenders(f);
        var slow = One(new RyzenMemoryCheck(), Mem(am4, Module(2666, "CMK16GX4M2A2666C16", 26), Module(2666, "CMK16GX4M2A2666C16", 26)));
        Assert.Equal((FindingStatus.Info, "slowKit"), (slow.Status, slow.Variant));
    }

    [Fact]
    public void Ddr5At5200IsWithinAmdSpecAndFourModulesGetNoUpgradeAdvice()
    {
        var am5 = Amd("AMD Ryzen 7 7800X3D 8-Core Processor", 25, 97, "AM5", 96);
        var spec = One(new RyzenMemoryCheck(), Mem(am5, Module(5200, "CMK32GX5M2B5200C40", 34), Module(5200, "CMK32GX5M2B5200C40", 34)));
        Assert.Equal(FindingStatus.Ok, spec.Status);
        var four = Enumerable.Range(0, 4).Select(_ => Module(4800, "CMK64GX5M4B4800C40", 34)).ToArray();
        Assert.Equal(FindingStatus.Ok, One(new RyzenMemoryCheck(), Mem(am5, four)).Status);
    }

    /// <summary>A mobile Ryzen in a mini PC (no battery) has the mobile memory limits: no desktop kit advice.</summary>
    [Theory]
    [InlineData("AMD Ryzen 7 6800H with Radeon Graphics")]
    [InlineData("AMD Ryzen AI 9 HX 370 w/ Radeon 890M")]
    public void MobileRyzenGetsNoDesktopMemoryAdvice(string name)
    {
        var mobile = Amd(name, 25, 68, "FP7", 16);
        Assert.Empty(new RyzenMemoryCheck().Evaluate(Mem(mobile, Module(4800, "KF548S38IBK2-32", 34), Module(4800, "KF548S38IBK2-32", 34)), CatalogData.Current));
    }

    /// <summary>
    /// Only a socketed module proves single channel. The Unknown result keeps the default texts, so a PC with soldered memory
    /// is not told it runs in single channel or to add a second module.
    /// </summary>
    [Theory]
    [InlineData(8, FindingStatus.Problem, "single")]   // DIMM
    [InlineData(12, FindingStatus.Problem, "single")]  // SODIMM
    [InlineData(7, FindingStatus.Unknown, null)]       // SIMM per Win32_PhysicalMemory, not a proof of one channel
    [InlineData(0, FindingStatus.Unknown, null)]       // unknown, may be soldered
    [InlineData(11, FindingStatus.Unknown, null)]
    public void SingleModuleNeedsASocketedFormFactor(int formFactor, FindingStatus expected, string? variant)
    {
        var f = One(new DualChannelCheck(), Mem(TestData.Cpu9700K(), Module(3200, "CMK16GX4M1E3200C16", 26, formFactor)));
        Assert.Equal((expected, variant), (f.Status, f.Variant));
        AssertRenders(f);
    }

    [Fact]
    public void FourDdr5ModulesOnRyzenRunSlowerByDesign()
    {
        var am5 = Amd("AMD Ryzen 9 7950X 16-Core Processor", 25, 97, "AM5", 32, 32);
        var four = new[] { "DIMM_A1", "DIMM_A2", "DIMM_B1", "DIMM_B2" }.Select(l => Module(4800, "CMK64GX5M4B6000C30", 34, locator: l)).ToArray();
        var f = One(new XmpCheck(), Mem(am5, four));
        Assert.Equal((FindingStatus.Info, "fourDimms"), (f.Status, f.Variant));
        AssertRenders(f);
        // Two modules at the same speed: EXPO is off.
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Mem(am5, four[0], four[2])).Status);
    }

    /// <summary>Four DDR5 modules on 13th/14th gen Intel and Core Ultra 200S: Intel's datasheets specify a lower speed for them.</summary>
    [Theory]
    [InlineData("13th Gen Intel(R) Core(TM) i7-13700K", "4000")]
    [InlineData("Intel(R) Core(TM) i9-14900K", "4000")]
    [InlineData("Intel(R) Core(TM) Ultra 9 285K", "4800")]
    public void FourDdr5ModulesOnIntelRunSlowerByDesign(string cpuName, string limit)
    {
        var cpu = TestData.Cpu13700K() with { Name = cpuName };
        var four = new[] { "DIMM_A1", "DIMM_A2", "DIMM_B1", "DIMM_B2" }.Select(l => Module(4800, "CMK64GX5M4B6000C30", 34, locator: l)).ToArray();
        var f = One(new XmpCheck(), Mem(cpu, four));
        Assert.Equal((FindingStatus.Info, "fourDimmsIntel", limit), (f.Status, f.Variant, f.Params["fourDimmMts"]));
        AssertRenders(f);
        // Two modules: XMP is simply off.
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Mem(cpu, four[0], four[2])).Status);
        // A 12th gen processor is not covered (its datasheet is not checked yet): the usual advice.
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Mem(cpu with { Name = "12th Gen Intel(R) Core(TM) i7-12700K" }, four)).Status);
    }

    [Fact]
    public void IntelNinthGenOnABoardWithoutMemoryOverclockingRunsAtItsSpecifiedSpeed()
    {
        var cpu = TestData.Cpu9700K() with { Name = "Intel(R) Core(TM) i5-9400F CPU @ 2.90GHz" };
        HardwareProfile On(string board, int configured) => Mem(cpu, Module(configured, "CMW32GX4M2E3200C16", 26), Module(configured, "CMW32GX4M2E3200C16", 26, locator: "DIMM_B1"))
            with { Firmware = TestData.Firmware() with { BoardProduct = board } };
        var locked = One(new XmpCheck(), On("B365M DS3H", 2666));
        Assert.Equal((FindingStatus.Info, "intelLocked"), (locked.Status, locked.Variant));
        AssertRenders(locked);
        // An OEM board that reports only a part code counts as not unlocked.
        Assert.Equal("intelLocked", One(new XmpCheck(), On("0X8DXD", 2666)).Variant);
        // A Z390 board can use XMP; a speed below the processor's specification is a missing setting anyway.
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), On("ROG STRIX Z390-F GAMING", 2666)).Status);
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), On("B365M DS3H", 2133)).Status);
        // Micro-ATX Z boards put the M right after the number, and Z590 takes 10th gen processors too.
        HardwareProfile Tenth(string board) => Mem(cpu with { Name = "Intel(R) Core(TM) i7-10700K CPU @ 3.80GHz" },
                Module(2933, "CMW32GX4M2E3600C18", 26), Module(2933, "CMW32GX4M2E3600C18", 26, locator: "DIMM_B1"))
            with { Firmware = TestData.Firmware() with { BoardProduct = board } };
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), On("Z390M Pro4", 2666)).Status);
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Tenth("ROG STRIX Z590-E GAMING WIFI")).Status);
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Tenth("PRIME Z490M-PLUS")).Status);
        Assert.Equal("intelLocked", One(new XmpCheck(), Tenth("B460M DS3H")).Variant);
        Assert.Equal("intelLocked", One(new XmpCheck(), Tenth("PRIME B460M-A")).Variant);
        // Of the 500 series boards, which take 10th gen processors too, B560 and H570 support memory overclocking and H510 does not.
        // Whether such a board offers XMP with a 10th gen processor depends on its maker: a note, not a problem nobody can clear.
        foreach (var board in new[] { "PRIME B560M-A", "H570 Steel Legend" })
        {
            var maybe = One(new XmpCheck(), Tenth(board));
            Assert.Equal((FindingStatus.Info, "intelMaybe"), (maybe.Status, maybe.Variant));
            AssertRenders(maybe);
        }
        Assert.Equal("intelLocked", One(new XmpCheck(), Tenth("PRIME H510M-K")).Variant);
        // ASUS names its Maximus X to XIII Z boards without the chipset.
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), On("ROG MAXIMUS XI HERO (WI-FI)", 2666)).Status);
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), On("ROG MAXIMUS X HERO", 2666)).Status);
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Tenth("ROG MAXIMUS XII APEX")).Status);
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), Tenth("ROG MAXIMUS XIII HERO")).Status);
        // Only the processor's own speed counts: the i5-9400F is specified for DDR4-2666, so 2400 on a B360 board can
        // still rise with XMP, and the i7-10700 is specified for DDR4-2933, so 2666 can too.
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), On("B360M PRO-VDH", 2400)).Status);
        HardwareProfile I7(int configured) => Mem(cpu with { Name = "Intel(R) Core(TM) i7-10700 CPU @ 2.90GHz" },
                Module(configured, "CMW32GX4M2E3600C18", 26), Module(configured, "CMW32GX4M2E3600C18", 26, locator: "DIMM_B1"))
            with { Firmware = TestData.Firmware() with { BoardProduct = "B460M DS3H" } };
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), I7(2666)).Status);
        Assert.Equal("intelLocked", One(new XmpCheck(), I7(2933)).Variant);
        // An i3 of the 9th generation is specified for DDR4-2400.
        var i3 = Mem(cpu with { Name = "Intel(R) Core(TM) i3-9100 CPU @ 3.60GHz" }, Module(2400, "CMW32GX4M2E3200C16", 26), Module(2400, "CMW32GX4M2E3200C16", 26, locator: "DIMM_B1"))
            with { Firmware = TestData.Firmware() with { BoardProduct = "H310M S2H" } };
        Assert.Equal("intelLocked", One(new XmpCheck(), i3).Variant);
        // X299 processors are left out: that chipset supports memory overclocking.
        var hedt = Mem(cpu with { Name = "Intel(R) Core(TM) i9-10980XE CPU @ 3.00GHz" }, Module(2933, "CMW32GX4M2E3600C18", 26), Module(2933, "CMW32GX4M2E3600C18", 26, locator: "DIMM_B1"))
            with { Firmware = TestData.Firmware() with { BoardProduct = "PRIME X299-A II" } };
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), hedt).Status);
        // A current Intel processor is not covered by the rule.
        var current = Mem(TestData.Cpu13700K(), Module(4800, "CMK32GX5M2B6000C36", 34), Module(4800, "CMK32GX5M2B6000C36", 34, locator: "DIMM_B1"))
            with { Firmware = TestData.Firmware() with { BoardProduct = "PRO B760M-A" } };
        Assert.Equal(FindingStatus.Problem, One(new XmpCheck(), current).Status);
    }

    /// <summary>A model nobody can decode: on a desktop a higher number on the sticker means the profile is off, on most laptops the speed is fixed.</summary>
    [Fact]
    public void UnknownLaptopMemoryIsNotSaidToHaveItsProfileOff()
    {
        var desktop = Mem(TestData.Cpu13700K(), Module(2933, "M471A5244CB0-CWE", 26), Module(2933, "M471A5244CB0-CWE", 26, locator: "DIMM_B1"));
        var (here, there) = (One(new XmpCheck(), desktop with { System = LaptopSystem }), One(new XmpCheck(), desktop));
        Assert.Equal((FindingStatus.Unknown, "laptop", FindingStatus.Unknown, null), (here.Status, here.Variant, there.Status, there.Variant));
        AssertRenders(here);
        foreach (var (lang, off, set) in new[] { ("en", "profile is off", "Most laptops fix"), ("de", "Profil aus ist", "fest vorgegeben") })
        {
            var page = DocStore.Get(XmpCheck.Id, lang)!;
            Assert.DoesNotContain(off, DocStore.Summary(page, here), StringComparison.Ordinal);
            Assert.Contains(set, DocStore.Summary(page, here), StringComparison.Ordinal);
            Assert.Contains("2933 MT/s", DocStore.Summary(page, here), StringComparison.Ordinal);
            Assert.Contains(off, DocStore.Summary(page, there), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The BIOS menu paths come from desktop boards, so a laptop of the same maker gets the general step. At the rated
    /// speed the page does not claim an active profile: the check compares speeds only.
    /// </summary>
    [Fact]
    public void LaptopMemoryGetsNoDesktopBiosPath()
    {
        HardwareProfile Asus(int configured) => Mem(TestData.Cpu13700K(), Module(configured, "KF556S40IBK2-32", 34, 12), Module(configured, "KF556S40IBK2-32", 34, 12, "DIMM_B1"))
            with { Firmware = TestData.Firmware(), System = LaptopSystem };
        var slow = One(new XmpCheck(), Asus(4800));
        Assert.Equal((FindingStatus.Info, "laptop", "", ""), (slow.Status, slow.Variant, slow.Params["menuPath"], slow.Params["menuUnverified"]));
        AssertRenders(slow);
        var rated = One(new XmpCheck(), Asus(5600));
        Assert.Equal((FindingStatus.Ok, "laptop"), (rated.Status, rated.Variant));
        foreach (var lang in DocStore.Languages)
        {
            Assert.DoesNotContain("Ai Tweaker", DocStore.RenderFinding(DocStore.Get(XmpCheck.Id, lang)!, slow, Labels.Current), StringComparison.Ordinal);
            Assert.DoesNotContain("XMP", DocStore.Summary(DocStore.Get(XmpCheck.Id, lang)!, rated), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A probe that failed or timed out leaves its checks Unknown instead of missing, so the score does not rise as if
    /// they had passed. Without a failed probe they stay silent (nothing was read, nothing to judge).
    /// </summary>
    [Fact]
    public void ChecksOfAFailedProbeAreUnknownNotMissing()
    {
        var failed = P(p => p with
        {
            Cpu = TestData.Cpu9700K(),
            ProbeErrors = new Dictionary<string, string> { ["Storage"] = "no answer", ["Memory"] = "x", ["Power"] = "x", ["Extras"] = "x" },
        });
        IFindingCheck[] checks =
        [
            new LowDiskSpaceCheck(), new SystemOnHddCheck(), new TrimCheck(), new LowRamCheck(), new XmpCheck(), new DualChannelCheck(),
            new MixedMemoryCheck(), new PowerSaverCheck(), new EnergySaverCheck(), new OverlaysCheck(), new StartupCountCheck(), new DiskHealthCheck(),
        ];
        foreach (var check in checks)
        {
            var f = One(check, failed);
            Assert.Equal(FindingStatus.Unknown, f.Status);
            Assert.Equal(check.DocIds[0], f.Id);
            AssertRenders(f);
        }
        foreach (var check in checks)
            Assert.Empty(check.Evaluate(P(p => p with { Cpu = TestData.Cpu9700K() }), C));
    }

    /// <summary>Windows' storage provider failed: the volumes are still read (a full system drive is reported), the disk checks say Unknown.</summary>
    [Fact]
    public void UnreadDisksStillReportAFullSystemDrive()
    {
        var p = P(p => p with
        {
            Storage = new StorageInfo([], [new Volume(@"C:\", "", 500_000_000_000, 2_000_000_000, null, true)]) { DisksUnread = true },
        });
        Assert.Equal(FindingStatus.Problem, One(new LowDiskSpaceCheck(), p).Status);
        Assert.Equal(FindingStatus.Unknown, One(new SystemOnHddCheck(), p).Status);
        Assert.Equal(FindingStatus.Unknown, One(new TrimCheck(), p).Status);
    }

    // ---------------- fact values ----------------

    /// <summary>Words in fact values follow the UI language: disk type and bus, GPU kind, memory channel, unread values.</summary>
    [Fact]
    public void FactWordsFollowTheLanguage()
    {
        Assert.Equal("ST2000 (Typ nicht gemeldet, anderer Anschluss)", Labels.Current.Value("de", FactValues.Disk("ST2000", DiskMedia.Unspecified, DiskBus.Other)));
        Assert.Equal("Samsung SSD 990 PRO (SSD, NVMe)", Labels.Current.Value("en", FactValues.Disk("Samsung SSD 990 PRO", DiskMedia.Ssd, DiskBus.Nvme)));
        var gpus = Labels.List([Labels.Compose("gpuWithKind", "Intel UHD", "@gpuKindIntegrated"), Labels.Compose("gpuWithKind", "RTX 4070", "@gpuKindDiscrete")]);
        Assert.Equal("Intel UHD (integriert), RTX 4070 (dediziert)", Labels.Current.Value("de", gpus));
        Assert.Equal("DIMM_A1 / BANK 0: Kanal A", Labels.Current.Value("de", Labels.Compose("ramSlotChannel", "DIMM_A1", "BANK 0", "A")));
        // A part that only looks like a label key stays as it is.
        Assert.Equal("@home (SSD, USB)", Labels.Current.Value("en", FactValues.Disk("@home", DiskMedia.Ssd, DiskBus.Usb)));
        Assert.Equal(["value.diskType", "value.mediaSsd", "value.busUsb"], Labels.ValueKeys(FactValues.Disk("Stick", DiskMedia.Ssd, DiskBus.Usb)));

        Assert.Equal("@unknown", FactValues.PartitionStyle(PartitionStyle.Unknown));
        Assert.Equal("@unknown", FactValues.PartitionStyle(null));
        Assert.Equal("GPT", FactValues.PartitionStyle(PartitionStyle.Gpt));
        Assert.Equal("NVIDIA", FactValues.Adapter(null, Vendor.Nvidia));
        Assert.Equal("@unknown", FactValues.Adapter(null, Vendor.Unknown));
        Assert.Equal("Gen ? x4", PcieLink.Format(null, 4));
        Assert.Equal("@unknown", PcieLink.Format(null, null));
    }

    /// <summary>The BIOS fact shows the date only when Windows reports one, never "F12 ()".</summary>
    [Fact]
    public void BiosFactWithoutDateHasNoEmptyBrackets()
    {
        var firmware = TestData.Firmware();
        Assert.Equal("1802 (2023-03-01)", FactValues.Bios(firmware));
        Assert.Equal("1802", FactValues.Bios(firmware with { BiosDate = null }));
        Assert.Equal("@unknown", FactValues.Bios(null));
        Assert.Equal("ASUSTeK COMPUTER INC. ROG STRIX Z390-F GAMING", firmware.Board);
    }
}
