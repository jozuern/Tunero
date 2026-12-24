using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

public class OsGateTests
{
    [Theory]
    [InlineData(19045, CpuArchitecture.X64, OsGateResult.BlockedTooOld)]   // Windows 10 22H2
    [InlineData(22631, CpuArchitecture.X64, OsGateResult.BlockedTooOld)]   // Windows 11 23H2
    [InlineData(26100, CpuArchitecture.X64, OsGateResult.Unsupported)]     // 24H2: starts, so changes made there can be undone
    [InlineData(26200, CpuArchitecture.X64, OsGateResult.Supported)]
    [InlineData(26300, CpuArchitecture.X64, OsGateResult.Supported)]       // 26H2 GA
    [InlineData(26340, CpuArchitecture.X64, OsGateResult.SupportedNotValidated)] // Experimental channel
    [InlineData(28000, CpuArchitecture.Arm64, OsGateResult.BlockedArchitecture)]
    public void Gate(int build, CpuArchitecture arch, OsGateResult expected) => Assert.Equal(expected, OsGate.Evaluate(build, arch));
}

public class CpuTests
{
    [Theory]
    [InlineData(new byte[] { 0xF8, 0, 0, 0 }, Vendor.Intel, 0xF8u)]                            // 26300, 4-byte layout
    [InlineData(new byte[] { 0, 0, 0, 0, 0x2F, 0x01, 0, 0 }, Vendor.Intel, 0x12Fu)]            // 8-byte MSR copy, Intel bytes 4 to 7
    [InlineData(new byte[] { 0x0A, 0x52, 0x40, 0x0B, 0, 0, 0, 0 }, Vendor.Amd, 0x0B40520Au)]    // AMD bytes 0 to 3
    public void Microcode(byte[] value, Vendor vendor, uint expected) => Assert.Equal(expected, CpuProbe.ParseMicrocodeBinary(value, vendor));

    [Fact]
    public void Identifier() => Assert.Equal((6, 158, 12), CpuProbe.ParseIdentifier("Intel64 Family 6 Model 158 Stepping 12"));

    private static CpuInfo Cpu(string name, Vendor vendor, int family, int model, uint? biosMicrocode, params long[] l3Mb) => new(
        name, vendor, family, model, 1, 16, 32, 4000, "", biosMicrocode, biosMicrocode, "test",
        l3Mb.Select((s, i) => new CacheDomain(3, s << 20, 0, i)).ToList(), new Dictionary<int, int> { [0] = 16 });

    [Fact]
    public void X3dAsymmetricIsMultiCcd() =>
        Assert.Equal(X3dLayout.MultiCcdAsymmetric, X3d.Classify(Cpu("AMD Ryzen 9 9950X3D 16-Core Processor", Vendor.Amd, 26, 68, null, 96, 32), CatalogData.Current));

    [Fact]
    public void X3dSymmetricDualIsOnlyViaModelList() =>
        Assert.Equal(X3dLayout.DualVCache, X3d.Classify(Cpu("AMD Ryzen 9 9950X3D2 16-Core Processor", Vendor.Amd, 26, 68, null, 96, 96), CatalogData.Current));

    [Fact]
    public void SymmetricUnknownCpuIsNotX3d() =>
        Assert.Equal(X3dLayout.None, X3d.Classify(Cpu("AMD Ryzen 9 11950X 16-Core Processor", Vendor.Amd, 27, 1, null, 48, 48), CatalogData.Current));

    [Theory]
    [InlineData("AMD Ryzen AI 9 HX 370 w/ Radeon 890M")]
    [InlineData("AMD Ryzen AI 9 365 w/ Radeon 880M")]
    public void ZenCClustersAreNotX3d(string name) =>
        Assert.Equal(X3dLayout.None, X3d.Classify(Cpu(name, Vendor.Amd, 26, 36, null, 16, 8), CatalogData.Current));

    [Fact]
    public void UnlistedAsymmetricX3dIsMultiCcd() =>
        Assert.Equal(X3dLayout.MultiCcdAsymmetric, X3d.Classify(Cpu("AMD Ryzen 9 11950X3D 16-Core Processor", Vendor.Amd, 27, 1, null, 96, 32), CatalogData.Current));

    [Fact]
    public void SingleCcdX3d() =>
        Assert.Equal(X3dLayout.SingleCcd, X3d.Classify(Cpu("AMD Ryzen 7 9850X3D 8-Core Processor", Vendor.Amd, 26, 68, null, 96), CatalogData.Current));

    private static HardwareProfile Profile(CpuInfo cpu) => new() { Os = TestData.Os(), Cpu = cpu };

    [Fact]
    public void RaptorLakeOldBiosMicrocodeWarnsEvenIfOsLoadedNewer()
    {
        var cpu = Cpu("13th Gen Intel(R) Core(TM) i9-13900K", Vendor.Intel, 6, 183, 0x129) with { MicrocodeCurrent = 0x12F };
        var f = new MicrocodeCheck().Evaluate(Profile(cpu), CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Problem, f.Status);
        Assert.True(f.Critical);
    }

    [Fact]
    public void RaptorLakeMobileIsNotFlagged() =>
        Assert.Empty(new MicrocodeCheck().Evaluate(Profile(Cpu("13th Gen Intel(R) Core(TM) i7-13700H", Vendor.Intel, 6, 186, 0x100)), CatalogData.Current));

    [Fact]
    public void CoffeeLakeIsNotFlagged() =>
        Assert.Empty(new MicrocodeCheck().Evaluate(Profile(Cpu("Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz", Vendor.Intel, 6, 158, 0xF8)), CatalogData.Current));

    [Fact]
    public void ArrowLakeBelow114()
    {
        var f = new MicrocodeCheck().Evaluate(Profile(Cpu("Intel(R) Core(TM) Ultra 9 285K", Vendor.Intel, 6, 198, 0x113)), CatalogData.Current).Single();
        Assert.Equal("A.arrowlake", f.Id);
        Assert.Equal(FindingStatus.Problem, f.Status);
    }
}

public class RamTests
{
    [Theory]
    [InlineData("CMW32GX4M2E3200C16  ", 3200)]   // Gaming PC
    [InlineData("CMK32GX5M2B6000C36", 6000)]
    [InlineData("CMH32GX5M2B6000Z30K", 6000)]
    [InlineData("F4-3600C16D-32GTZNC", 3600)]
    [InlineData("F5-6000J3038F16GX2-TZ5RK", 6000)]
    [InlineData("KF432C16BBK2/32", 3200)]
    [InlineData("KF560C30BBEK2-32", 6000)]
    [InlineData("BL2K16G32C16U4B", 3200)]
    [InlineData("CP2K16G60C30U5B", 6000)]
    [InlineData("TF3D416G3200HC16F", 3200)]
    [InlineData("KF426C16BB/8", 2666)]        // "26" and "29" stand for DDR4-2666 and 2933
    [InlineData("KF429C17BBK2/16", 2933)]
    [InlineData("BL2K16G26C16U4B", 2666)]
    [InlineData("PVE2416G266C6", 2666)]       // Patriot "266"
    public void DecodesRatedSpeed(string part, int expected) => Assert.Equal(expected, RamSpeed.DecodeRated(part, CatalogData.Current));

    [Theory]
    [InlineData("M425R2GA3BB0-CWMOD")]   // Samsung JEDEC SODIMM: no decoder → Unknown
    [InlineData("")]
    public void UnknownPartNumbers(string part) => Assert.Null(RamSpeed.DecodeRated(part, CatalogData.Current));

    [Theory]
    [InlineData(1600, "DDR4", 3200, 3200)]
    [InlineData(1600, "DDR4", 1600, 3200)]   // firmware that reports MHz reports the module speed in MHz too
    [InlineData(3200, "DDR4", 3200, 3200)]
    [InlineData(1866, "DDR4", 2666, 1866)]   // four dual-rank DDR4 modules on Ryzen 1000
    [InlineData(2400, "DDR5", 4800, 4800)]   // MHz only when the module speed is MHz as well
    [InlineData(2400, "DDR5", 2400, 4800)]
    [InlineData(3600, "DDR5", 4800, 3600)]   // four DDR5 modules on AM5 (AMD's specification)
    [InlineData(6000, "DDR5", 4800, 6000)]
    [InlineData(2400, "DDR5", null, 4800)]   // module speed unknown: no real DDR5 configuration runs that low
    [InlineData(3600, "DDR5", null, null)]   // could be 3600 MT/s or 7200 MT/s reported as MHz
    [InlineData(6000, "DDR5", null, 6000)]
    [InlineData(1600, "DDR4", 2133, 3200)]   // XMP on: the module speed is the JEDEC rate, the value is MHz
    [InlineData(3000, "DDR5", 4800, 6000)]   // EXPO on, the same
    public void NormalizesMhzReports(int value, string type, int? moduleSpeed, int? expected) =>
        Assert.Equal(expected, RamSpeed.NormalizeConfigured(value, type, moduleSpeed));

    [Fact]
    public void IntelControllerLocatorsCountAsTwoChannels()
    {
        // 12th to 14th gen Intel: one channel A per memory controller.
        var dual = new DualChannelCheck().Evaluate(Profile(Module("Controller0-ChannelA-DIMM0", "BANK 0", 3200), Module("Controller1-ChannelA-DIMM0", "BANK 0", 3200)), CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Ok, dual.Status);
        var same = new DualChannelCheck().Evaluate(Profile(Module("Controller0-ChannelA-DIMM0", "BANK 0", 3200), Module("Controller0-ChannelA-DIMM1", "BANK 1", 3200)), CatalogData.Current).Single();
        Assert.Equal("sameChannel", same.Variant);
    }

    private static MemoryModule Module(string locator, string bank, int configured, string part = "CMW32GX4M2E3200C16") =>
        new(16L << 30, 3200, configured, part, "Corsair", locator, bank, 26, 8);

    private static HardwareProfile Profile(params MemoryModule[] modules) =>
        new() { Os = TestData.Os(), Memory = new MemoryInfo(modules.Sum(m => m.CapacityBytes), modules), Firmware = TestData.Firmware() };

    [Fact]
    public void XmpOffIsProblemWithAsusPath()
    {
        var p = Profile(Module("ChannelA-DIMM2", "BANK 1", 2133), Module("ChannelB-DIMM2", "BANK 3", 2133)) with { Cpu = TestData.Cpu9700K() };
        var f = new XmpCheck().Evaluate(p, CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Problem, f.Status);
        Assert.Contains("Ai Overclock Tuner", f.Params["menuPath"]);
        // bios.json: the ASUS path is checked against ASUS's documentation, so the page shows no "not checked" note.
        Assert.Equal("", f.Params["menuUnverified"]);
        var md = Optimizer.Core.Docs.DocStore.RenderFinding(Optimizer.Core.Docs.DocStore.Get(f.Id, "en")!, f, Optimizer.Core.Docs.Labels.Current);
        Assert.DoesNotContain("not yet checked against the manual", md);
    }

    [Fact]
    public void XmpOnIsOk() =>
        Assert.Equal(FindingStatus.Ok, new XmpCheck().Evaluate(Profile(Module("ChannelA-DIMM2", "BANK 1", 3200), Module("ChannelB-DIMM2", "BANK 3", 3200)), CatalogData.Current).Single().Status);

    [Fact]
    public void XmpUnknownPartIsUnknown()
    {
        Assert.Equal(FindingStatus.Unknown, new XmpCheck().Evaluate(Profile(Module("A", "B", 2933, "XYZ123")), CatalogData.Current).Single().Status);
        // At exactly a standard speed the profile may be off: a hint to compare with the sticker, but not for a module that has none.
        var hint = new XmpCheck().Evaluate(Profile(Module("A", "B", 2400, "XYZ123")), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Info, "baseSpeed"), (hint.Status, hint.Variant));
        FindingAssert.AssertRenders(hint);
        Assert.Equal(FindingStatus.Unknown, new XmpCheck().Evaluate(Profile(Module("A", "B", 2400, "M378A1K43CB2-CRC")), CatalogData.Current).Single().Status);
        Assert.Equal(FindingStatus.Unknown, new XmpCheck().Evaluate(Profile(Module("A", "B", 2400, "")), CatalogData.Current).Single().Status);
    }

    /// <summary>Modules made for ready-made PCs, with the names Windows reads from them (github.com/linuxhw/DMI): no hint to look for a profile.</summary>
    [Theory]
    [InlineData("8ATF1G64AZ-2G6E1")]      // Micron: Windows reads it without the MTA of the label
    [InlineData("4ATF51264AZ-2G3B1")]
    [InlineData("18ADF2G72AZ-2G6E1")]
    [InlineData("36ASF2G72PZ-2G1A2")]
    [InlineData("9905702-010.A00G")]      // Kingston's own numbers
    [InlineData("99U5702-095.A00G")]
    [InlineData("9905678-012.B00G")]
    [InlineData("ACR24D4U7S8MB-8")]       // Kingston for Acer, HP and others
    [InlineData("HP24D4U7S8MBP-8")]
    [InlineData("CBD26D4S9S8K1C-8")]
    [InlineData("RMUA5110ME78HAF-2666")]  // Ramaxel
    public void ModulesOfReadyMadePcsGetNoHint(string part)
    {
        var f = new XmpCheck().Evaluate(Profile(Module("A", "B", 2666, part)), CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Unknown, null), (f.Status, f.Variant));
    }

    [Theory]
    [InlineData("KHX2666C16D4/8G")]
    [InlineData("8GBF1X08QFHH38-135-K")]
    [InlineData("CL16-18-18 D4-3200")]
    public void NamesOfKitsStillGetTheHint(string part)
    {
        Assert.Equal("baseSpeed", new XmpCheck().Evaluate(Profile(Module("A", "B", 2666, part)), CatalogData.Current).Single().Variant);
    }

    [Fact]
    public void DualChannelOk() =>
        Assert.Equal(FindingStatus.Ok, new DualChannelCheck().Evaluate(Profile(Module("ChannelA-DIMM2", "BANK 1", 3200), Module("ChannelB-DIMM2", "BANK 3", 3200)), CatalogData.Current).Single().Status);

    [Fact]
    public void SameChannelIsProblem()
    {
        var f = new DualChannelCheck().Evaluate(Profile(Module("ChannelA-DIMM1", "BANK 0", 3200), Module("ChannelA-DIMM2", "BANK 1", 3200)), CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Problem, f.Status);
        Assert.Equal("sameChannel", f.Variant);
    }

    [Fact]
    public void SingleDimmIsProblem() =>
        Assert.Equal(FindingStatus.Problem, new DualChannelCheck().Evaluate(Profile(Module("ChannelA-DIMM2", "BANK 1", 3200)), CatalogData.Current).Single().Status);

    [Fact]
    public void UnknownLocatorsAreUnknown() =>
        Assert.Equal(FindingStatus.Unknown, new DualChannelCheck().Evaluate(Profile(Module("Slot 1", "", 3200), Module("Slot 2", "", 3200)), CatalogData.Current).Single().Status);
}

public class DisplayGpuTests
{
    [Theory]
    [InlineData(143980u, 1000u, 144, false)]   // 143.98 Hz on a 144 Hz mode: OK
    [InlineData(59940u, 1000u, 60, false)]
    [InlineData(60000u, 1000u, 144, true)]
    [InlineData(60u, 1u, 60, false)]
    [InlineData(60u, 1u, 0, false)]            // unknown maximum never reports a problem
    public void RefreshCompare(uint num, uint den, int max, bool expected) =>
        Assert.Equal(expected, RefreshRateCheck.IsBelowMax(new RefreshRate(num, den), max));

    [Fact]
    public void MixedRefreshSetupFlagsOnlyTheSlowHighRefreshPanel()
    {
        var p = new HardwareProfile
        {
            Os = TestData.Os(),
            Displays =
            [
                TestData.Display("AOC 27G1G4", 60, 144),
                TestData.Display("DELL P2417H", 60, 60),
            ],
        };
        var results = new RefreshRateCheck().Evaluate(p, CatalogData.Current).ToList();
        Assert.Equal(FindingStatus.Problem, results.Single(f => f.Subject == "AOC 27G1G4").Status);
        Assert.Equal(FindingStatus.Ok, results.Single(f => f.Subject == "DELL P2417H").Status);

        // A laptop's own panel at 60 Hz on battery is information (Windows lowers the rate to save power), with no fix.
        var laptop = new HardwareProfile
        {
            Os = TestData.Os(),
            Displays = [TestData.Display("Built-in display", 60, 165) with { IsInternal = true }],
            Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 100, 5, 2, 0, false, false, true, 55),
        };
        var battery = new RefreshRateCheck().Evaluate(laptop, CatalogData.Current).Single();
        Assert.Equal((FindingStatus.Info, "battery", 0, null), (battery.Status, battery.Variant, battery.Impact, battery.Fix));
        var pluggedIn = new RefreshRateCheck().Evaluate(laptop with { Power = laptop.Power with { OnAc = true } }, CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Problem, pluggedIn.Status);
        // The page names the Fix button only where the finding has one.
        foreach (var (lang, button) in new[] { ("en", "**Fix**"), ("de", "**Beheben**") })
        {
            var page = DocStore.Get(RefreshRateCheck.Id, lang)!;
            Assert.DoesNotContain(button, DocStore.RenderFinding(page, battery, Labels.Current), StringComparison.Ordinal);
            Assert.Contains(button, DocStore.RenderFinding(page, pluggedIn, Labels.Current), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void NvidiaVersionMapping()
    {
        Assert.Equal("560.94", GpuInfo.NvidiaVersion("32.0.15.6094"));
        Assert.Equal("617.42", GpuInfo.NvidiaVersion("32.0.16.1742"));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 2070", false)]
    [InlineData("NVIDIA GeForce RTX 5080", true)]
    [InlineData("AMD Radeon RX 7900 XTX", true)]
    [InlineData("Intel(R) Arc(TM) B580 Graphics", true)]
    public void RebarTable(string name, bool supported)
    {
        var vendor = name.StartsWith("NVIDIA", StringComparison.Ordinal) ? Vendor.Nvidia : name.StartsWith("AMD", StringComparison.Ordinal) ? Vendor.Amd : Vendor.Intel;
        var rule = GpuProbe.RebarSupport(TestData.Gpu(name, vendor, null), CatalogData.Current);
        Assert.NotNull(rule);
        Assert.Equal(supported, rule.Supported);
    }

    [Fact]
    public void Rtx2070IsUnsupportedWithoutBiosAdvice()
    {
        var p = new HardwareProfile { Os = TestData.Os(), Gpus = [TestData.Gpu("NVIDIA GeForce RTX 2070", Vendor.Nvidia, 256L << 20)], Firmware = TestData.Firmware() };
        var f = new RebarCheck().Evaluate(p, CatalogData.Current).Single();
        Assert.Equal(FindingStatus.Unsupported, f.Status);
        Assert.Equal("unsupported", f.Variant);
    }

    [Fact]
    public void Rtx5080WithSmallBarIsProblem()
    {
        var p = new HardwareProfile { Os = TestData.Os(), Cpu = TestData.Cpu13700K(), Gpus = [TestData.Gpu("NVIDIA GeForce RTX 5080", Vendor.Nvidia, 256L << 20)], Firmware = TestData.Firmware() };
        Assert.Equal(FindingStatus.Problem, new RebarCheck().Evaluate(p, CatalogData.Current).Single().Status);
    }

    [Theory]
    [InlineData(16, 8, 16, PcieLinkCheck.LinkVerdict.TrainedDown)]   // x16 card at x8 in an x16 slot
    [InlineData(16, 4, 4, PcieLinkCheck.LinkVerdict.SlotLimited)]    // x16 card in an x4 slot
    [InlineData(16, 16, 16, PcieLinkCheck.LinkVerdict.Ok)]
    [InlineData(8, 8, 16, PcieLinkCheck.LinkVerdict.Ok)]             // x8 card (4060/5060 class) is normal
    public void PcieVerdict(int cardMax, int current, int slotMax, PcieLinkCheck.LinkVerdict expected) =>
        Assert.Equal(expected, PcieLinkCheck.Judge(new PcieLink(4, current, 4, cardMax), new PcieLink(4, current, 4, slotMax)));

    [Fact]
    public void GpuClassification()
    {
        var c = CatalogData.Current;
        Assert.Equal(GpuKind.Integrated, GpuProbe.Classify("Intel(R) UHD Graphics 630", "PCI\\VEN_8086&DEV_3E98", Vendor.Intel, "oem1.inf", c));
        Assert.Equal(GpuKind.Integrated, GpuProbe.Classify("Intel(R) Arc(TM) Graphics", "PCI\\VEN_8086&DEV_7D55", Vendor.Intel, "oem1.inf", c));
        Assert.Equal(GpuKind.Discrete, GpuProbe.Classify("Intel(R) Arc(TM) B580 Graphics", "PCI\\VEN_8086&DEV_E20B", Vendor.Intel, "oem1.inf", c));
        Assert.Equal(GpuKind.Integrated, GpuProbe.Classify("AMD Radeon(TM) Graphics", "PCI\\VEN_1002&DEV_164E", Vendor.Amd, "oem1.inf", c));
        Assert.Equal(GpuKind.Basic, GpuProbe.Classify("Microsoft Basic Display Adapter", "PCI\\VEN_10DE&DEV_1F02", Vendor.Nvidia, "display.inf", c));
        Assert.Equal(GpuKind.Virtual, GpuProbe.Classify("Parsec Virtual Display Adapter", "ROOT\\DISPLAY\\0000", Vendor.Unknown, "oem9.inf", c));
    }

    /// <summary>AMD's driver writes "Radeon (TM)" with a space on some cards; the names of its processor graphics stay integrated.</summary>
    [Theory]
    [InlineData("AMD Radeon R9 Fury Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon (TM) R9 Fury Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon R9 Nano Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon (TM) R9 390 Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon (TM) R7 370 Series", GpuKind.Discrete)]
    [InlineData("AMD Radeon (TM) Pro WX 7100", GpuKind.Discrete)]
    [InlineData("AMD Radeon AI PRO R9700", GpuKind.Discrete)]
    [InlineData("AMD Radeon Pro W6800", GpuKind.Discrete)]
    [InlineData("AMD Radeon(TM) R7 Graphics", GpuKind.Integrated)]
    [InlineData("AMD Radeon (TM) R7 Graphics", GpuKind.Integrated)]
    [InlineData("AMD Radeon 780M Graphics", GpuKind.Integrated)]
    [InlineData("AMD Radeon(TM) Vega 8 Graphics", GpuKind.Integrated)]
    public void AmdNamesOfCardsAndProcessorGraphics(string name, GpuKind kind) =>
        Assert.Equal(kind, GpuProbe.Classify(name, "PCI\\VEN_1002&DEV_7300", Vendor.Amd, "oem1.inf", CatalogData.Current));

    [Fact]
    public void EdidParsing()
    {
        // Minimal EDID 1.4 block: header, manufacturer "AOC" (0x05E3), product 0x2701, range limits 48 to 146 Hz, name descriptor.
        var e = new byte[128];
        byte[] header = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];
        header.CopyTo(e, 0);
        e[8] = 0x05; e[9] = 0xE3; e[10] = 0x01; e[11] = 0x27;
        // descriptor 2 at 72: range limits
        e[72 + 3] = 0xFD; e[72 + 5] = 48; e[72 + 6] = 146;
        // descriptor 3 at 90: name
        e[90 + 3] = 0xFC;
        System.Text.Encoding.ASCII.GetBytes("27G1G4\n     ").CopyTo(e, 95);
        var info = DisplayProbe.ParseEdid(e);
        Assert.NotNull(info);
        Assert.Equal("AOC", info.ManufacturerId);
        Assert.Equal(0x2701, info.ProductCode);
        Assert.Equal(146, info.MaxVHz);
        Assert.Equal("27G1G4", info.Name);
    }

    [Fact]
    public void MonitorPathToInstance() =>
        Assert.Equal(@"DISPLAY\AOC2701\5&123&0&UID4352",
            DisplayProbe.MonitorPathToInstanceId(@"\\?\DISPLAY#AOC2701#5&123&0&UID4352#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}"));
}

public class ScoreTests
{
    [Fact]
    public void ScoreCountsOnlyProblemsAndIgnoresGameAccess()
    {
        Finding F(FindingKind k, FindingStatus s, int? i) => new() { Id = "x", Kind = k, Status = s, Impact = i };
        var score = ReadinessScore.Compute(
        [
            F(FindingKind.Finding, FindingStatus.Problem, 5),
            F(FindingKind.Advisor, FindingStatus.Problem, 3),
            F(FindingKind.Finding, FindingStatus.Ok, 5),
            F(FindingKind.GameAccess, FindingStatus.Problem, null),
        ]);
        Assert.Equal(100 - 20 - 7, score);
    }
}
