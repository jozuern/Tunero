using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.History;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Tests;

/// <summary>"Do the parts run as they should?" and "Is an upgrade enough?".</summary>
public class PartsAndUpgradeTests
{
    private static readonly CatalogData C = CatalogData.Current;

    private static CpuInfo Cpu(string name, Vendor vendor = Vendor.Intel, int family = 6, int model = 1) =>
        new(name, vendor, family, model, 1, 4, 8, 3600, "", null, null, "", [], new Dictionary<int, int>());

    /// <summary>What the firmware does not name (the type and part number in a virtual machine) is left out, not written as "Unknown".</summary>
    [Theory]
    [InlineData("G.Skill", "F5-6000J3038F16G ", 34, "DIMM_A2: G.Skill F5-6000J3038F16G, 16 GB DDR5", "1 x 16 GB DDR5")]
    [InlineData("", "", 0, "DIMM_A2: 16 GB", "1 x 16 GB")]
    public void AMemoryModuleIsDescribedByWhatIsKnown(string maker, string part, int type, string line, string all)
    {
        var memory = new MemoryInfo(16L << 30, [new(16L << 30, null, null, part, maker, "DIMM_A2", "", type, 8)]);
        Assert.Equal(line, memory.Describe(memory.Modules[0]));
        Assert.Equal(all, PartsTable.MemoryName(memory));
    }

    /// <summary>The names as the processors report them, against Microsoft's two lists for Windows 11.</summary>
    [Theory]
    [InlineData("Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz", TriState.Yes)]
    [InlineData("Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz", TriState.Yes)]
    [InlineData("Intel(R) Core(TM) i5-7200U CPU @ 2.50GHz", TriState.No)]
    [InlineData("Intel(R) Core(TM) i7-7820HQ CPU @ 2.90GHz", TriState.Unknown)] // on the list for some PCs
    [InlineData("Intel(R) Core(TM) i9-7900X CPU @ 3.30GHz", TriState.Unknown)]  // the X series is on it
    [InlineData("Intel(R) Core(TM) i5-4590 CPU @ 3.30GHz", TriState.No)]
    [InlineData("Intel(R) Core(TM) i5 CPU 650 @ 3.20GHz", TriState.Unknown)]
    [InlineData("Intel(R) Core(TM) i5-750 CPU @ 2.67GHz", TriState.No)]
    [InlineData("11th Gen Intel(R) Core(TM) i5-1135G7 @ 2.40GHz", TriState.Yes)]
    [InlineData("13th Gen Intel(R) Core(TM) i7-13700K", TriState.Yes)]
    [InlineData("Intel(R) Core(TM) Ultra 7 265K", TriState.Yes)]
    [InlineData("Intel(R) Core(TM) 7 150U", TriState.Yes)]
    [InlineData("Intel(R) Core(TM)2 Duo CPU E8400 @ 3.00GHz", TriState.No)]
    [InlineData("Intel(R) Pentium(R) CPU G4560 @ 3.50GHz", TriState.Unknown)]
    [InlineData("Intel(R) Celeron(R) N4020 CPU @ 1.10GHz", TriState.Unknown)]
    public void IntelProcessorsAgainstMicrosoftsList(string name, TriState expected) => Assert.Equal(expected, ProcessorSupport.OfWindows11(Cpu(name)));

    [Theory]
    [InlineData(0x15, 0x02, TriState.No)]  // FX-8350
    [InlineData(0x17, 0x01, TriState.No)]  // Ryzen 5 1600
    [InlineData(0x17, 0x11, TriState.No)]  // Ryzen 5 2400G
    [InlineData(0x17, 0x08, TriState.Yes)] // Ryzen 5 2600
    [InlineData(0x17, 0x18, TriState.Yes)] // Ryzen 5 3400G
    [InlineData(0x17, 0x71, TriState.Yes)] // Ryzen 5 3600
    [InlineData(0x17, 0x20, TriState.Unknown)] // Athlon 3000 series
    [InlineData(0x1A, 0x44, TriState.Yes)]
    public void AmdProcessorsAgainstMicrosoftsList(int family, int model, TriState expected) =>
        Assert.Equal(expected, ProcessorSupport.OfWindows11(Cpu("AMD", Vendor.Amd, family, model)));

    private static MemoryModule Module(int gb, string type = "DDR4", int form = 8, int mts = 3200, string slot = "DIMM_A1") =>
        new((long)gb << 30, mts, mts, "X", "Kingston", slot, "", type switch { "DDR4" => 26, "DDR5" => 34, "LPDDR5" => 35, _ => 0 }, form);

    private static HardwareProfile Pc(DiskMedia drive, int gb, string cpu = "Intel(R) Core(TM) i5-8400 CPU @ 2.80GHz", string type = "DDR4", int form = 8, int? slots = 4, bool failing = false) => new()
    {
        Os = TestData.Os(), Cpu = Cpu(cpu),
        Memory = new MemoryInfo((long)gb << 30, [Module(gb, type, form)]) { Slots = slots },
        Storage = new StorageInfo([new PhysicalDisk(0, "Disk", drive, DiskBus.Sata, 1L << 40, DiskHealthStatus.Healthy, false)], [new Volume(@"C:\", "", 1L << 40, 1L << 39, 0, true)]),
        Extras = new HardwareExtras { DiskHealth = failing ? [new DiskHealth("Disk", drive, DiskBus.Sata, DiskHealthStatus.Unhealthy, null, null, null, null, null, null) { DeviceId = "0" }] : [] },
    };

    [Fact]
    public void AnUpgradeIsEnoughWhenAPartIsTheReasonAndTheProcessorIsSupported()
    {
        var both = UpgradeAnswer.For(Pc(DiskMedia.Hdd, 8), asked: false)!;
        Assert.Equal((UpgradeVerdict.Enough, UpgradeState.Slows, UpgradeState.Slows, TriState.Yes), (both.Verdict, both.Drive, both.Memory, both.Processor));
        Assert.Equal([UpgradePart.Drive, UpgradePart.Memory], both.Steps);
        Assert.Equal(("DDR4 DIMM 3200 MT/s", 1, 8, 3), (both.Kit!.Name, both.Kit.Modules, both.Kit.ModuleGb, both.Kit.Free));
        Assert.Equal(UpgradeVerdict.EnoughIfSupported, UpgradeAnswer.For(Pc(DiskMedia.Hdd, 16, "Intel(R) Pentium(R) CPU G4560 @ 3.50GHz"), false)!.Verdict);
    }

    [Fact]
    public void AnOldProcessorOrSolderedMemoryLimitsWhatAnUpgradeBrings()
    {
        const string old = "Intel(R) Core(TM) i5-4590 CPU @ 3.30GHz";
        Assert.Equal(UpgradeVerdict.ForNow, UpgradeAnswer.For(Pc(DiskMedia.Hdd, 8, old), false)!.Verdict);
        Assert.Null(UpgradeAnswer.For(Pc(DiskMedia.Ssd, 16, old), false));
        var onlyProcessor = UpgradeAnswer.For(Pc(DiskMedia.Ssd, 16, old), true)!;
        Assert.Equal((UpgradeVerdict.NotEnough, 0), (onlyProcessor.Verdict, onlyProcessor.Steps.Count));

        var soldered = UpgradeAnswer.For(Pc(DiskMedia.Ssd, 8, type: "LPDDR5", form: 0), false)!;
        Assert.Equal((UpgradeVerdict.NotEnough, true, null), (soldered.Verdict, soldered.Kit!.Soldered, soldered.Kit.Free));
        Assert.Equal(UpgradeVerdict.ForNow, UpgradeAnswer.For(Pc(DiskMedia.Hdd, 8, type: "LPDDR5", form: 0), false)!.Verdict);
    }

    /// <summary>A PC nobody called slow gets no card, and what was not read is not called fine.</summary>
    [Fact]
    public void TheQuestionIsOnlyAskedWhereItFits()
    {
        Assert.Null(UpgradeAnswer.For(Pc(DiskMedia.Ssd, 16), asked: false));
        Assert.Equal(UpgradeVerdict.NotTheParts, UpgradeAnswer.For(Pc(DiskMedia.Ssd, 16), asked: true)!.Verdict);
        Assert.Null(UpgradeAnswer.For(Pc(DiskMedia.Unspecified, 16), asked: true));
        // "Drive and memory are fine" is also what an old processor's answer begins with.
        Assert.Null(UpgradeAnswer.For(Pc(DiskMedia.Unspecified, 16, "Intel(R) Core(TM) i5-6500 CPU @ 3.20GHz"), asked: true));
        // Little memory that is soldered in is known, whatever the drive is.
        Assert.Equal(UpgradeVerdict.NotEnough, UpgradeAnswer.For(Pc(DiskMedia.Unspecified, 8, type: "LPDDR5", form: 0), asked: true)!.Verdict);
        Assert.Null(UpgradeAnswer.For(new HardwareProfile { Os = TestData.Os() }, asked: true));
        // Half of an answer is another one in a moment: soldered memory, and the slow drive is still being read.
        var soldered = Pc(DiskMedia.Unspecified, 8, type: "LPDDR5", form: 0);
        Assert.Null(UpgradeAnswer.For(soldered with { StillReading = new HashSet<string> { ScanPart.Storage } }, asked: true));
        Assert.NotNull(UpgradeAnswer.For(soldered with { StillReading = new HashSet<string> { ScanPart.Usb } }, asked: true));
        var failing = UpgradeAnswer.For(Pc(DiskMedia.Ssd, 16, failing: true), asked: true)!;
        Assert.Equal((true, UpgradePart.Drive), (failing.DriveFails, Assert.Single(failing.Steps)));
    }

    [Fact]
    public void MemoryIsNamedOnlyWhenAllModulesAreOfOneKind()
    {
        Assert.Null(UpgradeAnswer.KitOf(new MemoryInfo(16L << 30, [Module(8), Module(8, "DDR5")])));
        Assert.Null(UpgradeAnswer.KitOf(new MemoryInfo(8L << 30, [Module(8, "?")])));
        var laptop = UpgradeAnswer.KitOf(new MemoryInfo(16L << 30, [Module(8, form: 12), Module(8, form: 12, mts: 2666)]) { Slots = 2 })!;
        Assert.Equal(("DDR4 SO-DIMM 2666 MT/s", 0), (laptop.Name, laptop.Free));
        Assert.Null(UpgradeAnswer.KitOf(new MemoryInfo(8L << 30, [Module(8)]))!.Free);
    }

    // ---------------- Do the parts run as they should? ----------------

    private static IReadOnlyList<PartRow> Rows(HardwareProfile p) => PartsTable.Build(p, FindingEngine.Evaluate(p, FindingEngine.CreateChecks(null, today: () => SamplePcs.Today), C), C);

    [Fact]
    public void TheTableRepeatsWhatTheChecksFound()
    {
        var rows = Rows(SamplePcs.All["nvidiaDesktop"]);
        Assert.Contains(rows, r => r.Kind == PartKind.MemorySpeed);
        Assert.Contains(rows, r => r.Kind == PartKind.Monitor && r.Now.EndsWith(" Hz", StringComparison.Ordinal));
        foreach (var r in SamplePcs.All.Values.SelectMany(Rows))
        {
            Assert.Equal(r.Finding.Status switch { FindingStatus.Ok => PartState.Good, FindingStatus.Problem => PartState.Look, FindingStatus.Info => PartState.Note, _ => PartState.Unknown }, r.State);
            foreach (var lang in DocStore.Languages)
                foreach (var value in new[] { r.Now, r.Possible })
                    Assert.DoesNotContain("@", Labels.Current.Value(lang, value), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ACardAtRestDoesNotLookSlow()
    {
        var gpu = new GpuInfo("NVIDIA GeForce RTX 4070", Vendor.Nvidia, "PCI\\1", null, null, null, null, 12L << 30, GpuKind.Discrete, 12L << 30, new PcieLink(1, 16, 4, 16), new PcieLink(1, 16, 4, 16), 0, TriState.Yes);
        PartRow Link(GpuInfo g) => Rows(new HardwareProfile { Os = TestData.Os(), Gpus = [g] }).Single(r => r.Kind == PartKind.GraphicsLink);
        var resting = Link(gpu);
        Assert.Equal((PartState.Good, "16 lanes", "PCIe 4.0 x16"), (resting.State, Labels.Current.Value("en", resting.Now), resting.Possible));
        Assert.Equal("PCIe 4.0 x16", Link(gpu with { CardLink = new PcieLink(4, 16, 4, 16) }).Now);
        Assert.Equal("Unbekannt", Labels.Current.Value("de", Link(gpu with { CardLink = null }).Now));
    }

    [Fact]
    public void ANetworkCardBehindASlowerRouterIsFine()
    {
        NicDetail Nic(long bps) => new("{1}", "Ethernet", "Realtek 2.5GbE", "Ethernet", true, bps, 2500, null, new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>())
            { DeviceInstanceId = @"PCI\VEN_10EC", Characteristics = 0x84 };
        PartRow Lan(long bps) => Rows(new HardwareProfile { Os = TestData.Os(), Extras = new HardwareExtras { Nics = [Nic(bps)] } }).Single(r => r.Kind == PartKind.Network);
        Assert.Equal((PartState.Good, true, "1 Gbit/s", EthernetSpeedCheck.FormatMbps(2500)), (Lan(1_000_000_000).State, Lan(1_000_000_000).OtherEnd, Lan(1_000_000_000).Now, Lan(1_000_000_000).Possible));
        Assert.Equal((PartState.Good, false), (Lan(2_500_000_000).State, Lan(2_500_000_000).OtherEnd));
        Assert.Equal((PartState.Note, false), (Lan(100_000_000).State, Lan(100_000_000).OtherEnd));
    }

    [Fact]
    public void OnlySlowUsbDevicesHaveARow()
    {
        var rows = Rows(new HardwareProfile { Os = TestData.Os(), Extras = new HardwareExtras { UsbDevices = [new("Portable SSD T7", "USB 04E8:4001", false), new("Webcam", "USB 046D:085E", true)] } });
        Assert.Equal(("Portable SSD T7", "USB 2", "USB 3", PartState.Note), rows.Where(r => r.Kind == PartKind.Usb).Select(r => (r.Name!, r.Now, r.Possible, r.State)).Single());
    }

    // ---------------- change over time ----------------

    [Fact]
    public void BatteryAndDrivesAreComparedWithTheirFirstScan()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        ScanRecord Scan(int days, long full, long fresh, int? wear) => new()
        {
            Time = now.AddDays(-days), Profile = "battery", Score = 90,
            Facts = new ScanFacts { Battery = new BatteryFact(full, fresh), Drives = [new DriveFact("SSD", wear)] },
        };
        HistoryRecord[] history = [Scan(200, 30_000, 45_000, 9), Scan(100, 48_000, 50_000, 1), Scan(50, 46_000, 50_000, 2), Scan(2, 45_000, 50_000, 3)];
        // The battery of 200 days ago had another capacity when new: it was replaced.
        Assert.Equal(48_000, ConditionTrend.Battery(history, new BatteryHealth(50_000, 44_800), now)!.Value);
        Assert.Null(ConditionTrend.Battery(history, null, now));
        Assert.Null(ConditionTrend.Battery([history[3]], new BatteryHealth(50_000, 44_800), now)); // two days
        Assert.Equal(9, ConditionTrend.Wear(history, "SSD", 12, now)!.Value);
        Assert.Null(ConditionTrend.Wear(history, "SSD", 3, now)); // less than before: another drive
        Assert.Null(ConditionTrend.Wear(history, "Other", 3, now));
    }

    /// <summary>The estimate of a battery moves with every charge: that alone is no new scan for the history.</summary>
    [Fact]
    public void ASmallMoveOfTheCapacityIsTheSameScan()
    {
        ScanRecord Scan(BatteryFact? battery) => new() { Profile = "battery", Score = 90, Facts = new ScanFacts { Battery = battery } };
        Assert.True(Scan(new(45_000, 50_000)).SameAs(Scan(new(45_400, 50_000))));
        Assert.False(Scan(new(45_000, 50_000)).SameAs(Scan(new(43_900, 50_000))));
        Assert.False(Scan(new(45_000, 50_000)).SameAs(Scan(null)));
        Assert.True(Scan(null).SameAs(Scan(null)));
    }
}
