using System.Buffers.Binary;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>
/// What the scan reads about drives, memory, graphics cards and firmware, and the results it leads to. Everything is made
/// up here or taken from a dump: no test asks this PC.
/// </summary>
public class HardwareFactTests
{
    private static readonly CatalogData C = CatalogData.Current;

    private static readonly SystemInfo Laptop = new("ASUSTeK COMPUTER INC.", "ROG Zephyrus M16", [10], true, true, false);
    private static readonly SystemInfo Desktop = new("ASUS", "System Product Name", [3], false, false, true);
    private static readonly SystemInfo VirtualMachine = new("Microsoft Corporation", "Virtual Machine", [3], false, false, true);

    private static HardwareProfile P(Func<HardwareProfile, HardwareProfile> edit) => edit(new HardwareProfile { Os = TestData.Os(), System = Desktop, Firmware = TestData.Firmware() });

    // ---------------- NVMe health log ----------------

    /// <summary>
    /// The answer of an NVMe driver: descriptor, protocol data and log page 2. The defaults are those of a healthy drive after a year.
    /// </summary>
    private static byte[] HealthLog(byte warning = 0, ushort kelvin = 315, byte spare = 100, byte threshold = 10, byte used = 3, uint warm = 0, uint hot = 0, int length = 512)
    {
        var answer = new byte[560];
        BinaryPrimitives.WriteInt32LittleEndian(answer.AsSpan(0), 48);
        BinaryPrimitives.WriteInt32LittleEndian(answer.AsSpan(4), 48);
        BinaryPrimitives.WriteInt32LittleEndian(answer.AsSpan(24), 40);
        BinaryPrimitives.WriteInt32LittleEndian(answer.AsSpan(28), length);
        var log = answer.AsSpan(48);
        log[0] = warning;
        BinaryPrimitives.WriteUInt16LittleEndian(log[1..], kelvin);
        (log[3], log[4], log[5]) = (spare, threshold, used);
        BinaryPrimitives.WriteUInt64LittleEndian(log[48..], 40_000_000); // 20.48 TB written
        BinaryPrimitives.WriteUInt64LittleEndian(log[144..], 57);
        BinaryPrimitives.WriteUInt64LittleEndian(log[168..], 1);         // media errors: a value above 64 bits
        BinaryPrimitives.WriteUInt32LittleEndian(log[192..], warm);
        BinaryPrimitives.WriteUInt32LittleEndian(log[196..], hot);
        return answer;
    }

    [Fact]
    public void ReadsTheHealthLogOfAnNvmeDrive()
    {
        var log = NvmeHealth.Parse(HealthLog(warm: 125, hot: 7))!;
        Assert.Equal((42, 100, 10, 3), (log.TemperatureC, log.AvailableSparePercent, log.SpareThresholdPercent, log.PercentageUsed));
        Assert.Equal((20_480_000_000_000, 57L), (log.BytesWritten, log.UnsafeShutdowns));
        Assert.Null(log.MediaErrors); // does not fit: unknown, not a wrong number
        Assert.Equal((125L, 7L), (log.WarningTemperatureMinutes, log.CriticalTemperatureMinutes));
        Assert.False(log.Failing || log.TooHotNow);
    }

    [Fact]
    public void AnAnswerWithoutALogIsUnknown()
    {
        Assert.Null(NvmeHealth.Parse(new byte[560]));                       // an empty log instead of an error
        Assert.Null(NvmeHealth.Parse(HealthLog(length: 0)));
        Assert.Null(NvmeHealth.Parse(HealthLog().AsSpan(0, 100)));
        Assert.Null(NvmeHealth.Parse([]));
        Assert.Null(NvmeHealth.Parse(HealthLog(kelvin: 0))!.TemperatureC);  // a drive without a thermometer still has a log
    }

    private static Finding Drive(NvmeHealth? log, DiskHealthStatus windows = DiskHealthStatus.Healthy) => One(new DiskHealthCheck(), P(p => p with
    {
        Extras = new HardwareExtras { DiskHealth = [new DiskHealth("WD_BLACK SN770 2TB", DiskMedia.Ssd, DiskBus.Nvme, windows, log?.TemperatureC, null, 3, 0, 0, 900) { DeviceId = "0", Nvme = log }] },
    }));

    [Theory]
    [InlineData(0b0001, 100)] // spare space below the threshold
    [InlineData(0b0100, 100)] // unreliable
    [InlineData(0b1000, 100)] // read only
    [InlineData(0, 9)]        // the numbers say it before the warning does
    public void ADriveThatReportsItsEndIsCritical(byte warning, byte spare)
    {
        var f = Drive(NvmeHealth.Parse(HealthLog(warning, spare: spare)));
        Assert.Equal((FindingStatus.Problem, true, "ssd"), (f.Status, f.Critical, f.Variant));
        AssertRenders(f);
    }

    [Fact]
    public void HeatNowIsAProblemAndHeatInThePastANote()
    {
        var hot = Drive(NvmeHealth.Parse(HealthLog(warning: 0b0010, kelvin: 273 + 86, hot: 500)));
        Assert.Equal((FindingStatus.Problem, false, "hot"), (hot.Status, hot.Critical, hot.Variant));
        AssertRenders(hot);
        Assert.Equal("ssd", Drive(NvmeHealth.Parse(HealthLog(warning: 0b0010, kelvin: 273 + 2))).Variant); // the same bit for a drive that is too cold

        var past = Drive(NvmeHealth.Parse(HealthLog(warm: 900, hot: 75)));
        Assert.Equal((FindingStatus.Info, "heat"), (past.Status, past.Variant));
        AssertRenders(past);
        Assert.Equal(FindingStatus.Ok, Drive(NvmeHealth.Parse(HealthLog(warm: 599, hot: 59))).Status);
        // The end of a drive comes before its heat.
        Assert.Equal("ssd", Drive(NvmeHealth.Parse(HealthLog(warning: 0b0110, kelvin: 273 + 86))).Variant);
    }

    [Fact]
    public void ADriveWithoutALogKeepsWhatWindowsSays()
    {
        Assert.Equal(FindingStatus.Ok, Drive(null).Status);
        Assert.Equal(FindingStatus.Unknown, Drive(null, DiskHealthStatus.Unknown).Status);
        AssertRenders(Drive(null, DiskHealthStatus.Unknown));
        Assert.Equal(FindingStatus.Ok, Drive(NvmeHealth.Parse(HealthLog()), DiskHealthStatus.Unknown).Status);
        // A data error the drive could not correct counts as those Windows reports do: a problem, not yet the end.
        var error = Drive(NvmeHealth.Parse(HealthLog())! with { MediaErrors = 2 });
        Assert.Equal((FindingStatus.Problem, false), (error.Status, error.Critical));
    }

    // ---------------- SSD firmware ----------------

    private static HardwareProfile Ssd(string model, string? firmware, int build = 26300) => P(p => p with
    {
        Os = TestData.Os(build),
        Storage = new StorageInfo([new PhysicalDisk(1, model, DiskMedia.Ssd, DiskBus.Nvme, 2_000_000_000_000, DiskHealthStatus.Healthy, false) { Model = model, FirmwareVersion = firmware }], []),
    });

    [Theory]
    [InlineData("Samsung SSD 980 PRO 2TB", "3B2QGXA7", FindingStatus.Problem)]
    [InlineData("Samsung SSD 980 PRO 2TB", "5B2QGXA7", FindingStatus.Ok)]
    [InlineData("Samsung SSD 980 PRO 2TB", "5L2QGXD7", FindingStatus.Ok)]        // a number not on the list: never "older than"
    [InlineData("Samsung SSD 990 PRO 1TB", "0B2QJXD7", FindingStatus.Problem)]
    [InlineData("Samsung SSD 990 PRO 1TB", "4B2QJXD7", FindingStatus.Info)]      // the affected version is concluded, not named
    [InlineData("WD_BLACK SN770 2TB", "731120WD", FindingStatus.Info)]
    [InlineData("WD_BLACK SN770 2TB", "731110WD", FindingStatus.Ok)]             // a version no source shows on this drive
    [InlineData("CT1000MX500SSD1", "M3CR045", FindingStatus.Info)]               // the maker calls the update optional
    [InlineData("Samsung SSD 980 PRO 2TB", null, FindingStatus.Unknown)]
    public void FirmwareIsComparedWithTheList(string model, string? firmware, FindingStatus expected)
    {
        var f = One(new SsdFirmwareCheck(), Ssd(model, firmware));
        Assert.Equal(expected, f.Status);
        AssertRenders(f);
    }

    [Fact]
    public void OnlyADriveThatCanBeLostIsCritical()
    {
        Assert.True(One(new SsdFirmwareCheck(), Ssd("Samsung SSD 980 PRO 2TB", "3B2QGXA7")).Critical);
        Assert.False(One(new SsdFirmwareCheck(), Ssd("Samsung SSD 990 PRO 1TB", "0B2QJXD7")).Critical);
        // The newer version is named, not the first one with the fix.
        Assert.Equal("8B2QJXD7", One(new SsdFirmwareCheck(), Ssd("Samsung SSD 990 PRO 1TB", "0B2QJXD7")).Params["target"]);
    }

    [Fact]
    public void DrivesNobodyKnowsAnythingAboutGiveNoResult()
    {
        Assert.Empty(new SsdFirmwareCheck().Evaluate(Ssd("WD_BLACK SN770 1TB", "731120WD"), C)); // the maker names the 2 TB model
        Assert.Empty(new SsdFirmwareCheck().Evaluate(Ssd("Some OEM NVMe", "1.0"), C));
        // The fault only shows from 24H2 on.
        Assert.Equal(FindingStatus.Ok, One(new SsdFirmwareCheck(), Ssd("WD_BLACK SN770 2TB", "731120WD", build: 22631)).Status);
        var unread = One(new SsdFirmwareCheck(), P(p => p with { Storage = new StorageInfo([], []) { DisksUnread = true } }));
        Assert.Equal(FindingStatus.Unknown, unread.Status);
        AssertRenders(unread);
    }

    // ---------------- known faults ----------------

    private static GpuInfo Card(string name, Vendor vendor, string driver) => TestData.Gpu(name, vendor, null) with { DriverVersion = driver };

    private static Finding Driver(string name, Vendor vendor, string driver, Func<HardwareProfile, HardwareProfile>? edit = null) =>
        new KnownFaultCheck().Evaluate(P(p => (edit ?? (x => x))(p with { Gpus = [Card(name, vendor, driver)] })), C).First();

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4070", "32.0.16.2124", FindingStatus.Problem, "621.40")]
    [InlineData("NVIDIA GeForce RTX 5070", "32.0.16.2124", FindingStatus.Info, "621.40")]   // may not concern these cards
    [InlineData("NVIDIA GeForce RTX 4070", "32.0.16.2140", FindingStatus.Ok, "")]
    [InlineData("NVIDIA GeForce RTX 5080", "32.0.15.7283", FindingStatus.Problem, "576.28")]
    [InlineData("NVIDIA GeForce RTX 4080", "32.0.15.7283", FindingStatus.Ok, "")]
    [InlineData("NVIDIA GeForce RTX 4070", "32.0.15.9571", FindingStatus.Info, "595.79")]   // only with overclocking
    public void NvidiaDriversAreComparedWithTheList(string card, string driver, FindingStatus expected, string target)
    {
        var f = Driver(card, Vendor.Nvidia, driver);
        Assert.Equal((expected, target), (f.Status, f.Params["target"]));
        AssertRenders(f);
    }

    [Fact]
    public void AmdDriversAreTranslatedFirst()
    {
        var f = Driver("AMD Radeon RX 7800 XT", Vendor.Amd, "32.0.32015.12012");
        Assert.Equal((FindingStatus.Problem, "26.10.2", "26.11.1"), (f.Status, f.Params["version"], f.Params["target"]));
        AssertRenders(f);
        Assert.Equal(FindingStatus.Ok, Driver("AMD Radeon RX 6700 XT", Vendor.Amd, "32.0.21045.20006").Status); // the fault is in the package of the newer cards
        var unknown = Driver("AMD Radeon RX 7800 XT", Vendor.Amd, "32.0.99999.1");
        Assert.Equal(FindingStatus.Unsupported, unknown.Status);
        AssertRenders(unknown);
        var unread = Driver("AMD Radeon RX 7800 XT", Vendor.Amd, "");
        Assert.Equal(FindingStatus.Unknown, unread.Status);
        AssertRenders(unread);
    }

    /// <summary>NVIDIA's branch 580 is the last one for GTX 700 to 10 (Maxwell, Pascal, Volta): nothing from 590 on can be installed there.</summary>
    [Theory]
    [InlineData("NVIDIA GeForce GTX 1060 6GB", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce GTX 1050 Ti with Max-Q Design", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce GTX 970", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce GTX 750 Ti", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce GT 1030", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce MX150", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce 940MX", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce GTX TITAN X", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA TITAN Xp", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA TITAN V", FindingStatus.Info, "582.78")]
    [InlineData("Quadro P2000", FindingStatus.Info, "582.78")]
    [InlineData("NVIDIA GeForce GTX 1660 SUPER", FindingStatus.Problem, "591.44")]
    [InlineData("NVIDIA GeForce MX450", FindingStatus.Problem, "591.44")]
    [InlineData("NVIDIA TITAN RTX", FindingStatus.Problem, "591.44")]
    [InlineData("NVIDIA GeForce RTX 4070", FindingStatus.Problem, "591.44")]
    public void OlderNvidiaCardsAreSentToADriverTheyCanInstall(string card, FindingStatus expected, string target)
    {
        var f = Driver(card, Vendor.Nvidia, "32.0.15.8180", p => p with { Os = p.Os with { Build = 26200, Ubr = 7000 } });
        Assert.Equal((expected, target), (f.Status, f.Params["target"]));
        AssertRenders(f);
    }

    /// <summary>
    /// No entry sends anyone to a driver that does not support the card: tried with a card of each generation on every version
    /// of the list that exists for it. First version and last branch per card are those of NVIDIA's release notes.
    /// </summary>
    [Theory]
    [InlineData("NVIDIA GeForce GTX 970", 0, 589)]
    [InlineData("NVIDIA GeForce GTX 1060 6GB", 0, 589)]
    [InlineData("NVIDIA GeForce MX350", 0, 589)]
    [InlineData("NVIDIA TITAN V", 0, 589)]
    [InlineData("NVIDIA GeForce GTX 1660 Ti", 0, 999)]
    [InlineData("NVIDIA GeForce RTX 3080", 0, 999)]
    [InlineData("NVIDIA GeForce RTX 5080", 572, 999)]
    [InlineData("NVIDIA GeForce RTX 5070 Laptop GPU", 572, 999)]
    public void EveryRecommendedDriverSupportsTheCard(string card, int firstBranch, int lastBranch)
    {
        static int Branch(string version) => int.Parse(version.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture);
        foreach (var version in C.KnownIssues.Issues.Where(i => i.Vendor == "nvidia").SelectMany(i => i.Affected.Versions.DefaultIfEmpty(i.Affected.From!)).Distinct())
        {
            if (Branch(version) < firstBranch || Branch(version) > lastBranch) continue;
            var f = Driver(card, Vendor.Nvidia, $"32.0.1{version[0]}.{version[1..].Replace(".", "")}", p => p with
            {
                System = Laptop,
                Os = p.Os with { Build = 26200, Ubr = 9999 },
                Displays = [TestData.Display("Dell", 144, 144) with { HdrSupported = true }],
            });
            if (f.Params["target"] is { Length: > 0 } target) Assert.InRange(Branch(target), firstBranch, lastBranch);
        }
    }

    /// <summary>NVIDIA's release notes: "do not use the Windows rollback feature", it does not reliably restore the older files.</summary>
    [Fact]
    public void NvidiaDriversAreNotRolledBackInDeviceManager()
    {
        string Page(Finding f, string lang) => DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current);
        var nvidia = Driver("NVIDIA GeForce RTX 4070", Vendor.Nvidia, "32.0.15.8180", p => p with { Os = p.Os with { Build = 26200, Ubr = 7000 } });
        var amd = Driver("AMD Radeon RX 7800 XT", Vendor.Amd, "32.0.22029.1019", p => p with { Displays = [TestData.Display("LG", 120, 120) with { OutputTechnology = 5 }] });
        Assert.Contains("NVIDIA advises against **Roll Back Driver**", Page(nvidia, "en"));
        Assert.Contains("Installierte Apps", Page(nvidia, "de"));
        Assert.DoesNotContain("NVIDIA advises", Page(amd, "en"));
        Assert.Contains("> **Roll Back Driver**", Page(amd, "en"));
    }

    [Fact]
    public void AmdReleasesWithoutANumberInTheirNotesAreFoundToo()
    {
        FindingStatus At(string driver, uint output) => Driver("AMD Radeon RX 7800 XT", Vendor.Amd, driver, p => p with { Displays = [TestData.Display("LG", 120, 120) with { OutputTechnology = output }] }).Status;
        Assert.Equal(FindingStatus.Info, At("32.0.22029.1019", 5));  // 25.11.1 on HDMI: only some fast displays, so a note
        Assert.Equal(FindingStatus.Ok, At("32.0.22029.1019", 10));   // DisplayPort
    }

    /// <summary>A fault is only shown where it can be met, and what was not read does not count as met.</summary>
    [Fact]
    public void ConditionsHaveToHold()
    {
        FindingStatus Kb(int build, int ubr) => Driver("NVIDIA GeForce RTX 4070", Vendor.Nvidia, "32.0.15.8157", p => p with { Os = p.Os with { Build = build, Ubr = ubr } }).Status;
        Assert.Equal(FindingStatus.Problem, Kb(26200, 6899));
        Assert.Equal(FindingStatus.Ok, Kb(26200, 6584)); // before the Windows update
        Assert.Equal(FindingStatus.Ok, Kb(26300, 9550));

        FindingStatus Vr(params string[] programs) => Driver("AMD Radeon RX 6700 XT", Vendor.Amd, "32.0.21025.15011",
            p => p with { Extras = new HardwareExtras { Programs = [.. programs.Select(n => new InstalledProgram(n, null, null, false))] } }).Status;
        Assert.Equal(FindingStatus.Info, Vr("SteamVR"));
        Assert.Equal(FindingStatus.Ok, Vr("Steam"));
        Assert.Equal(FindingStatus.Ok, Driver("AMD Radeon RX 6700 XT", Vendor.Amd, "32.0.21025.15011").Status);
    }

    [Fact]
    public void AVersionWithSeveralFaultsIsOneResult()
    {
        var f = Assert.Single(new KnownFaultCheck().Evaluate(P(p => p with { System = Laptop, Gpus = [Card("NVIDIA GeForce RTX 4070 Laptop GPU", Vendor.Nvidia, "32.0.16.1656")], Displays = [TestData.Display("Dell", 144, 144)] }), C));
        Assert.Equal((FindingStatus.Problem, "621.40"), (f.Status, f.Params["target"]));
        Assert.Equal(3, f.Params["faults_en"].Split('\n').Length);
        AssertRenders(f);
    }

    [Theory]
    [InlineData("G533ZW.324", FindingStatus.Info)]
    [InlineData("G533ZW.327", FindingStatus.Ok)]
    [InlineData("GU604VI.313", FindingStatus.Info)]
    public void AsusBiosIsComparedByItsNumber(string bios, FindingStatus expected)
    {
        var f = One(new KnownFaultCheck(), P(p => p with { System = Laptop, Firmware = TestData.Firmware() with { BiosVersion = bios } }));
        Assert.Equal((expected, "bios"), (f.Status, f.Variant));
        AssertRenders(f);
        Assert.Empty(new KnownFaultCheck().Evaluate(P(p => p with { System = Laptop, Firmware = TestData.Firmware() with { BiosVersion = "G634JZ.310" } }), C));
    }

    /// <summary>
    /// Every entry of both lists: its version is found, the summary fits the list in both languages, a concluded version never
    /// makes a problem, and the version to install is on no list itself (or the next scan would complain again).
    /// </summary>
    [Fact]
    public void TheFaultListsHoldTogether()
    {
        Assert.True(DateOnly.TryParse(C.KnownIssues.Checked, out _) && DateOnly.TryParse(C.SsdFirmware.Checked, out _));
        void Fits(Finding f)
        {
            foreach (var lang in DocStore.Languages)
            {
                var summary = DocStore.Summary(DocStore.Get(f.Id, lang)!, f);
                Assert.True(summary.Length <= 200, $"{lang}, {summary.Length} characters: {summary}");
            }
            AssertRenders(f);
        }
        foreach (var rule in C.SsdFirmware.Rules)
        {
            Assert.All([rule.En, rule.De, rule.Tool, rule.ToolUrl], text => Assert.NotEmpty(text));
            Assert.NotEmpty(rule.Sources);
            var name = rule.Model.TrimStart('^').Replace("\\b", "").Replace("$", "").Replace("(?:S37|M8)", "S37").Replace("S(?:A400|Q500)S37(?:120|240)G", "SA400S37240G").Replace("CT\\d+MX500SSD[14]", "CT1000MX500SSD1");
            foreach (var version in rule.Bad) Fits(One(new SsdFirmwareCheck(), Ssd(name, version)));
            Assert.DoesNotContain(rule.Current ?? rule.Fixed, C.SsdFirmware.Rules.Where(r => r.Model == rule.Model).SelectMany(r => r.Bad));
        }
        Assert.Equal(C.KnownIssues.Issues.Count, C.KnownIssues.Issues.Select(i => i.Id).Distinct().Count());
        foreach (var issue in C.KnownIssues.Issues)
        {
            Assert.All([issue.En, issue.De, issue.Fixed], text => Assert.NotEmpty(text));
            Assert.NotEmpty(issue.Sources);
            Assert.All(issue.Effects, e => Assert.Contains(e, new[] { Effect.Fps, Effect.Lows, Effect.Stutter, Effect.Stability }));
            Assert.True(C.KnownIssues.Downloads.ContainsKey(issue.Vendor));
            var target = issue.Recommended ?? issue.Fixed;
            Assert.DoesNotContain(C.KnownIssues.Issues, i => i.Vendor == issue.Vendor && i.Kind == issue.Kind && i.Affected.BiosPattern == issue.Affected.BiosPattern && KnownFaultCheck.Affects(i.Affected, target));
            if (issue.Kind == KnownIssueKind.Bios) continue;
            foreach (var version in issue.Affected.Versions.DefaultIfEmpty(issue.Affected.From!))
            {
                Assert.True(KnownFaultCheck.Affects(issue.Affected, version), $"{issue.Id}: {version}");
                // An AMD release that is not in the table can never be recognized: the entry would do nothing.
                Assert.True(issue.Vendor != "amd" || C.KnownIssues.AmdDriverVersions.ContainsKey(version), $"{issue.Id}: no Windows number for {version}");
                var windows = issue.Vendor == "amd" ? C.KnownIssues.AmdDriverVersions[version][^1] : $"32.0.1{version[0]}.{version[1..].Replace(".", "")}";
                var card = issue.Affected.GpuPattern?.Contains("Laptop") == true ? "NVIDIA GeForce RTX 5070 Laptop GPU" : issue.Vendor == "amd" ? "AMD Radeon RX 9070" : "NVIDIA GeForce RTX 5070";
                Fits(Driver(card, issue.Vendor == "amd" ? Vendor.Amd : Vendor.Nvidia, windows));
            }
        }
    }

    // ---------------- memory ----------------

    private static Finding Memory(double usableGb, GpuKind graphics, int installedGb = 32, double? graphicsGb = 8, string edition = "Professional") => One(new UsableMemoryCheck(), P(p => p with
    {
        Os = p.Os with { Edition = edition },
        Gpus = [TestData.Gpu("Graphics", Vendor.Amd, null) with { Kind = graphics, VramBytes = graphicsGb is { } gb ? (long)(gb * (1L << 30)) : null }],
        Memory = new MemoryInfo((long)installedGb << 30, []) { UsableBytes = (long)(usableGb * (1L << 30)) },
    }));

    [Fact]
    public void MemoryWindowsCannotUseIsShown()
    {
        var half = Memory(15.9, GpuKind.Discrete);
        Assert.Equal(FindingStatus.Problem, half.Status);
        AssertRenders(half);
        var handheld = Memory(16, GpuKind.Integrated, 24);
        Assert.Equal((FindingStatus.Info, "graphics"), (handheld.Status, handheld.Variant));
        AssertRenders(handheld);
        Assert.Equal(FindingStatus.Ok, Memory(31.12, GpuKind.Discrete).Status);
        Assert.Equal(FindingStatus.Ok, Memory(2.5, GpuKind.Discrete, 4).Status); // a third of it, but less than 2 GB
        AssertRenders(Memory(31.12, GpuKind.Discrete));
        var unread = One(new UsableMemoryCheck(), P(p => p with { Memory = new MemoryInfo(32L << 30, []) }));
        Assert.Equal(FindingStatus.Unknown, unread.Status);
        AssertRenders(unread);
    }

    /// <summary>Integrated graphics explain only the memory they reserve: a dead slot next to them is still a fault.</summary>
    [Fact]
    public void IntegratedGraphicsDoNotExcuseALostModule()
    {
        var lost = Memory(15.4, GpuKind.Integrated, 32, graphicsGb: 0.5);
        Assert.Equal((FindingStatus.Problem, null), (lost.Status, lost.Variant));
        AssertRenders(lost);
        Assert.Equal((FindingStatus.Info, "graphics"), (Memory(63.4, GpuKind.Integrated, 128, graphicsGb: 64).Status, Memory(63.4, GpuKind.Integrated, 128, graphicsGb: 64).Variant));
        // How much they reserve was not read, or no adapter was: nobody knows, so a note that names all of the causes.
        var unread = Memory(15.4, GpuKind.Integrated, 32, graphicsGb: null);
        Assert.Equal((FindingStatus.Info, "unclear"), (unread.Status, unread.Variant));
        AssertRenders(unread);
        foreach (var (lang, word) in new[] { ("en", "msconfig"), ("de", "msconfig"), ("en", "UMA Frame Buffer Size"), ("de", "UMA Frame Buffer Size") })
            Assert.Contains(word, DocStore.RenderFinding(DocStore.Get(unread.Id, lang)!, unread, Labels.Current));
        var noAdapters = One(new UsableMemoryCheck(), P(p => p with { Memory = new MemoryInfo(32L << 30, []) { UsableBytes = 16L << 30 } }));
        Assert.Equal((FindingStatus.Info, "unclear"), (noAdapters.Status, noAdapters.Variant));
    }

    /// <summary>Windows Home stops at 128 GB: what is installed above that is neither lost nor reserved.</summary>
    [Fact]
    public void TheLimitOfWindowsHomeIsNamed()
    {
        foreach (var kind in new[] { GpuKind.Discrete, GpuKind.Integrated })
        {
            var home = Memory(127.3, kind, 192, graphicsGb: 0.5, edition: "Core");
            Assert.Equal((FindingStatus.Info, "edition"), (home.Status, home.Variant));
            AssertRenders(home);
        }
        Assert.Equal("edition", Memory(127.3, GpuKind.Discrete, 160, edition: "CoreSingleLanguage").Variant); // less than a quarter, but not "normal" either
        Assert.Equal(FindingStatus.Ok, Memory(127.3, GpuKind.Discrete, 128, edition: "Core").Status);
        Assert.Equal((FindingStatus.Problem, null), (Memory(63.5, GpuKind.Discrete, 192, edition: "Core").Status, Memory(63.5, GpuKind.Discrete, 192, edition: "Core").Variant)); // the limit does not explain that much
        Assert.Equal((FindingStatus.Problem, null), (Memory(127.3, GpuKind.Discrete, 192).Status, Memory(127.3, GpuKind.Discrete, 192).Variant)); // Pro takes 2 TB
    }

    [Fact]
    public void TheInstalledAmountStaysWhatTheProfilesGoBy()
    {
        MemoryModule[] modules = [new(16L << 30, 4800, 4800, "X", "", "A", "", 34, 8), new(16L << 30, 4800, 4800, "X", "", "B", "", 34, 8)];
        var half = MemoryProbe.Combine(modules, 16L << 30, 32L << 30);
        Assert.Equal((32L << 30, 16L << 30, 16L << 30), (half.TotalBytes, half.UsableBytes, half.MissingBytes));
        Assert.Equal(16L << 30, MemoryProbe.Combine([], (16L << 30) - 1000, 16L << 30).TotalBytes); // soldered memory without modules
        Assert.Null(MemoryProbe.Combine(modules, null, null).MissingBytes);
    }

    [Fact]
    public void StandardModulesHaveNoProfileToTurnOn()
    {
        MemoryModule Module(string slot) => new(16L << 30, 5600, 4800, "CT16G56C46U5.M8G1", "Crucial", slot, "BANK 0", 34, 8);
        var f = One(new XmpCheck(), P(p => p with { Cpu = TestData.Cpu13700K(), Memory = new MemoryInfo(32L << 30, [Module("DIMMA2"), Module("DIMMB2")]) }));
        Assert.Equal((FindingStatus.Info, "standardModules"), (f.Status, f.Variant));
        AssertRenders(f);
    }

    private static (FindingStatus, string?) Xmp(string cpu, int smbiosType, int runs, params string[] parts)
    {
        var f = One(new XmpCheck(), P(p => p with
        {
            Cpu = TestData.Cpu9700K() with { Name = cpu, Vendor = Vendor.Amd },
            Memory = new MemoryInfo(32L << 30, [.. parts.Select((part, i) => new MemoryModule(16L << 30, smbiosType == 34 ? 4800 : 2133, runs, part, "", $"DIMM {i}", "", smbiosType, 8))]),
        }));
        AssertRenders(f);
        return (f.Status, f.Variant);
    }

    /// <summary>
    /// A Ryzen 7 7700 runs DDR5 at 5200 at most. Only a name that proves a kit with a profile makes that a problem: a standard
    /// module has none, and TeamGroup writes the same name into both kinds.
    /// </summary>
    [Theory]
    [InlineData("TED516G5600C46BK", FindingStatus.Info, "standardModules")]
    [InlineData("MD16GSD5560046-TB", FindingStatus.Info, "standardModules")]
    [InlineData("LD5U16G56C46ST-BGS", FindingStatus.Info, "standardModules")]
    [InlineData("KF556S40IB-16", FindingStatus.Info, "standardModules")]
    [InlineData("UD5-5600", FindingStatus.Info, "maybeStandard")]
    [InlineData("MD16GSD55600-TB", FindingStatus.Info, "maybeStandard")]
    [InlineData("KD5AGUA80-56G460A", FindingStatus.Info, "maybeStandard")]
    [InlineData("KF556C40-16", FindingStatus.Problem, null)]
    [InlineData("KD5AGUA80-56K380Y", FindingStatus.Problem, null)]
    [InlineData("UD5-6000", FindingStatus.Problem, null)]
    public void OnlyAProvenKitIsToldToTurnOnItsProfile(string part, FindingStatus status, string? variant) =>
        Assert.Equal((status, variant), Xmp("AMD Ryzen 7 7700 8-Core Processor", 34, 5200, part, part));

    [Fact]
    public void OneStandardModuleIsEnoughToHoldAKitBack()
    {
        Assert.Equal((FindingStatus.Info, "maybeStandard"), Xmp("AMD Ryzen 7 7700 8-Core Processor", 34, 4800, "F5-6000J3038F16G", "CT16G56C46U5.M8G1"));
        // A rating that is the lowest standard speed itself: no profile can be off, whatever the kit.
        Assert.Equal((FindingStatus.Info, "maybeStandard"), Xmp("AMD Ryzen 7 2700X Eight-Core Processor", 26, 1866, "CMK16GX4M2A2133C13", "CMK16GX4M2A2133C13"));
        Assert.Equal((FindingStatus.Problem, null), Xmp("AMD Ryzen 7 5700X 8-Core Processor", 26, 2133, "CMK16GX4M2B3200C16", "CMK16GX4M2B3200C16"));
    }

    // ---------------- PCIe ----------------

    private static Finding Pcie(PcieLink card, PcieLink? slot, ThrottleResult? load = null) => One(new PcieLinkCheck(), P(p => p with
    {
        Gpus = [TestData.Gpu("NVIDIA GeForce RTX 5080", Vendor.Nvidia, null) with { CardLink = card, PlatformPortLink = slot }],
        Extras = new HardwareExtras { LastThrottle = load },
    }));

    /// <summary>Lanes and generation count together. The current generation (1 here) is the one of an idle card.</summary>
    [Theory]
    [InlineData(5, 16, 8, 5, 8, FindingStatus.Ok, "fullBandwidth")]
    [InlineData(5, 16, 8, 5, 16, FindingStatus.Ok, "fullBandwidth")]
    [InlineData(5, 16, 8, 4, 8, FindingStatus.Info, "slotLimited")]
    [InlineData(4, 16, 8, 4, 16, FindingStatus.Info, "trainedDown")]
    [InlineData(5, 16, 8, 3, 8, FindingStatus.Problem, "slotLimited")]
    [InlineData(4, 16, 4, 4, 4, FindingStatus.Problem, "slotLimited")]
    [InlineData(5, 16, 8, null, null, FindingStatus.Info, "trainedDown")]    // the board does not report its slot
    [InlineData(3, 16, 8, null, null, FindingStatus.Problem, "trainedDown")] // the card alone shows that it is slow
    [InlineData(5, 16, 16, 4, 16, FindingStatus.Ok, null)]
    [InlineData(5, 8, 8, 3, 16, FindingStatus.Ok, null)]                     // all the lanes it has: A.videoMemory looks at this one
    public void PcieIsJudgedByWhatItCarries(int cardGen, int cardLanes, int lanes, int? slotGen, int? slotLanes, FindingStatus status, string? variant)
    {
        var f = Pcie(new PcieLink(1, lanes, cardGen, cardLanes), slotGen is null ? null : new PcieLink(1, lanes, slotGen, slotLanes));
        Assert.Equal((status, variant), (f.Status, f.Variant));
        AssertRenders(f);
    }

    private static ThrottleResult Check(int gen, int width, int daysAgo = 1) => new(DateTimeOffset.Now.AddDays(-daysAgo), 120, 0, 100, 0.5, new Dictionary<string, double>(), 70)
    {
        GpuLinks = [new GpuLinkUnderLoad("NVIDIA GeForce RTX 5080", gen, width, 5)],
    };

    [Fact]
    public void ASlowerLinkUnderLoadIsFound()
    {
        var (card, slot) = (new PcieLink(1, 16, 5, 16), new PcieLink(1, 16, 4, 16));
        Assert.Equal((FindingStatus.Problem, "underLoad"), (Pcie(card, slot, Check(1, 16)).Status, Pcie(card, slot, Check(1, 16)).Variant));
        Assert.Equal((FindingStatus.Info, "underLoad"), (Pcie(card, slot, Check(3, 16)).Status, Pcie(card, slot, Check(3, 16)).Variant));
        AssertRenders(Pcie(card, slot, Check(1, 16)));
        Assert.Equal(FindingStatus.Ok, Pcie(card, slot, Check(4, 16)).Status);
        Assert.Equal(FindingStatus.Ok, Pcie(card, slot, Check(1, 16, daysAgo: 40)).Status);
        Assert.Equal(FindingStatus.Ok, Pcie(card, null, Check(3, 16)).Status); // the slot may not offer more
        // A board that does not report its slot: 8 lanes are fine once the link was seen at PCIe 5.0.
        var eight = new PcieLink(1, 8, 5, 16);
        Assert.Equal(FindingStatus.Info, Pcie(eight, null).Status);
        Assert.Equal((FindingStatus.Ok, "fullBandwidth"), (Pcie(eight, null, Check(5, 8)).Status, Pcie(eight, null, Check(5, 8)).Variant));
        Assert.Equal((FindingStatus.Ok, "fullBandwidth"), (Pcie(eight with { CurrentGen = 5 }, null).Status, Pcie(eight with { CurrentGen = 5 }, null).Variant));
    }

    // ---------------- video memory ----------------

    private static Finding Vram(int vramGb, PcieLink? card, PcieLink? slot, int memoryGb) => One(new VideoMemoryCheck(), P(p => p with
    {
        Gpus = [TestData.Gpu("NVIDIA GeForce RTX 5060 Ti", Vendor.Nvidia, null) with { VramBytes = ((long)vramGb << 30) - (100L << 20), CardLink = card, PlatformPortLink = slot }],
        Memory = new MemoryInfo((long)memoryGb << 30, []),
    }));

    [Fact]
    public void SmallVideoMemoryIsANoteWhereItHurts()
    {
        PcieLink eightLanes = new(1, 8, 5, 8), sixteenLanes = new(1, 16, 4, 16);
        PcieLink Slot(int gen) => new(1, 16, gen, 16);
        var slow = Vram(8, eightLanes, Slot(3), 32);
        Assert.Equal((FindingStatus.Info, "slowLink", 3, "yes"), (slow.Status, slow.Variant, slow.Impact, slow.Params["olderSlot"]));
        AssertRenders(slow);
        Assert.Equal("slowLink", Vram(8, eightLanes, Slot(4), 32).Variant);
        Assert.Equal(FindingStatus.Ok, Vram(8, eightLanes, Slot(5), 32).Status);
        var memory = Vram(8, sixteenLanes, Slot(4), 16);
        Assert.Equal((FindingStatus.Info, "memory", 2), (memory.Status, memory.Variant, memory.Impact));
        AssertRenders(memory);
        Assert.Equal(FindingStatus.Ok, Vram(8, sixteenLanes, Slot(4), 32).Status);
        Assert.Equal((FindingStatus.Ok, "enough"), (Vram(16, eightLanes, Slot(3), 16).Status, Vram(16, eightLanes, Slot(3), 16).Variant));
        AssertRenders(Vram(8, sixteenLanes, Slot(4), 32));
        AssertRenders(Vram(16, eightLanes, Slot(3), 16));
        Assert.Equal(FindingStatus.Unknown, Vram(8, null, null, 32).Status);
        Assert.Equal(FindingStatus.Unknown, Vram(8, eightLanes, null, 32).Status);                         // the slot could be older
        Assert.Equal(FindingStatus.Ok, Vram(8, eightLanes with { CurrentGen = 5 }, null, 32).Status);      // unless it runs that fast right now
        Assert.Equal("slowLink", Vram(8, new PcieLink(1, 8, 4, 8), null, 32).Variant);                     // the card alone shows it
        AssertRenders(Vram(8, null, null, 32));
    }

    // ---------------- IOMMU ----------------

    /// <summary>The table list of an AMD board with the IOMMU on (22 tables, SSDT several times).</summary>
    private const string AmdTables = "MCFGFACPAPICFPDTSSDTSSDTFIDTHPETWDRTSSDTVFCTSSDTTPM2SSDTCRATCDITSSDTSSDTWSMTSSDTIVRSBGRT";

    [Fact]
    public void TheFirmwareTablesShowTheIommu()
    {
        var on = IommuProbe.Signatures(System.Text.Encoding.ASCII.GetBytes(AmdTables));
        Assert.Equal(22, on.Count);
        var off = on.Where(t => t != "IVRS").ToList();
        var ryzen = TestData.Cpu9700K() with { Name = "AMD Ryzen 7 7800X3D 8-Core Processor", Vendor = Vendor.Amd, Family = 25 };
        Assert.Equal(TriState.Yes, IommuProbe.Judge(false, on, ryzen, Desktop));
        Assert.Equal(TriState.No, IommuProbe.Judge(false, off, ryzen, Desktop));
        Assert.Equal(TriState.No, IommuProbe.Judge(false, off, TestData.Cpu9700K(), Desktop));
        Assert.Equal(TriState.Yes, IommuProbe.Judge(false, [.. off, "DMAR"], TestData.Cpu9700K(), Desktop));
        Assert.Equal(TriState.Yes, IommuProbe.Judge(true, off, ryzen, Desktop));     // Windows uses it
        Assert.Equal(TriState.Unknown, IommuProbe.Judge(false, null, ryzen, Desktop));
        Assert.Equal(TriState.Unknown, IommuProbe.Judge(false, off, ryzen, VirtualMachine));
        Assert.Equal(TriState.Unknown, IommuProbe.Judge(false, off, null, Desktop));
    }

    [Theory]
    [InlineData("Intel(R) Core(TM) i5-8400 CPU @ 2.80GHz", true)]
    [InlineData("13th Gen Intel(R) Core(TM) i7-13700K", true)]
    [InlineData("12th Gen Intel(R) Core(TM) i5-1235U", true)]
    [InlineData("Intel(R) Core(TM) Ultra 9 285K", true)]
    [InlineData("Intel(R) Core(TM) 7 150U", true)]
    [InlineData("Intel(R) Core(TM) i7-4770K CPU @ 3.50GHz", false)] // the K models of that time have none
    [InlineData("Intel(R) Core(TM)2 Duo CPU E8400", false)]
    public void KnowsProcessorsWithAnIommu(string name, bool expected) => Assert.Equal(expected, IommuProbe.HasIommu(TestData.Cpu9700K() with { Name = name }));

    private static Finding Access(string antiCheat, Func<FirmwareInfo, FirmwareInfo> firmware, SystemInfo? system = null) => One(new GameAccessCheck(), P(p => p with
    {
        System = system ?? Desktop,
        Firmware = firmware(TestData.Firmware() with { HvciRunning = true, BiosDate = new DateTime(2026, 2, 1), Iommu = TriState.Yes }),
        Software = new SoftwareInfo([new AntiCheatPresence(antiCheat, antiCheat, ["x"])], [], []),
    }));

    [Fact]
    public void AnIommuThatIsOffIsSaid()
    {
        var off = Access("faceit", f => f with { Iommu = TriState.No });
        Assert.Equal((FindingStatus.Info, "sometimes", "yes"), (off.Status, off.Variant, off.Params["missing_iommu"]));
        Assert.Equal("@iommuOff", off.Facts.Single(x => x.LabelKey == "fact.iommu").Value);
        AssertRenders(off);
        Assert.Equal(FindingStatus.Ok, Access("faceit", f => f).Status);
        Assert.Equal(FindingStatus.Ok, Access("faceit", f => f with { Iommu = TriState.Unknown }).Status);
    }

    [Fact]
    public void VanguardPlayersHearAboutTheBoardUpdate()
    {
        var old = new DateTime(2025, 6, 1);
        var f = Access("vanguard", x => x with { BiosDate = old });
        Assert.Equal((FindingStatus.Info, "boardFirmware"), (f.Status, f.Variant));
        AssertRenders(f);
        Assert.Equal(FindingStatus.Ok, Access("vanguard", x => x).Status);
        Assert.Equal(FindingStatus.Ok, Access("faceit", x => x with { BiosDate = old }).Status);
        Assert.Equal(FindingStatus.Ok, Access("vanguard", x => x with { BiosDate = old }, Laptop).Status);
        Assert.Equal(FindingStatus.Ok, Access("vanguard", x => x with { BiosDate = old, BoardManufacturer = "BIOSTAR Group" }).Status);
        // A missing requirement is what stops the game: it stays the headline.
        Assert.Equal(FindingStatus.Problem, Access("vanguard", x => x with { BiosDate = old, SecureBoot = TriState.No }).Status);
    }

    // ---------------- throttle check ----------------

    private static ThrottleSample Sample(uint load, uint gen, double limit = 60, bool draining = false, uint? state = 0) =>
        new(DateTime.UtcNow, 100, 100, 30, [new Optimizer.Core.Interop.Nvml.Sample("RTX 4070 Laptop GPU", 70, 1800, load, 55, gen, 8, 4, 0) { PowerLimitW = limit, PerformanceState = state }])
        {
            Battery = new BatteryState(true, draining, draining ? -9000 : 0),
        };

    [Fact]
    public void TheCheckKeepsLinkPowerAndBattery()
    {
        var samples = Enumerable.Repeat(Sample(5, 1), 30).Concat(Enumerable.Repeat(Sample(95, 4, draining: true), 12)).Concat(Enumerable.Repeat(Sample(95, 3, 80), 3)).ToList();
        var r = ThrottleMonitor.Summarize(samples);
        Assert.Equal(new GpuLinkUnderLoad("RTX 4070 Laptop GPU", 4, 8, 4), Assert.Single(r.GpuLinks!)); // the best value while busy, not the idle one
        Assert.Equal((60.0, 55.0), (r.GpuPowerLimitW, r.GpuPowerW));
        Assert.Equal(0.8, r.WeakSupplyShare!.Value, 3);
        Assert.True(r.SupplyTooWeak);

        var idle = ThrottleMonitor.Summarize(Enumerable.Repeat(Sample(5, 1), 30).ToList());
        Assert.Empty(idle.GpuLinks!);
        Assert.Null(idle.GpuPowerLimitW);
        Assert.Null(idle.WeakSupplyShare);
    }

    /// <summary>
    /// The driver's utilization counts time, not work: at idle clocks a video keeps the card above 50 % while its link stays at
    /// PCIe 1.0. Only a card at the clocks of a game says something about its link and its power.
    /// </summary>
    [Fact]
    public void ABusyCardAtIdleClocksIsNoLoad()
    {
        var video = ThrottleMonitor.Summarize(Enumerable.Repeat(Sample(70, 1, draining: true, state: 8), 60).ToList());
        Assert.Empty(video.GpuLinks!);
        Assert.Equal((null, null, null), (video.GpuPowerLimitW, video.GpuPowerW, video.WeakSupplyShare));
        Assert.Empty(ThrottleMonitor.Summarize(Enumerable.Repeat(Sample(70, 1, state: null), 60).ToList()).GpuLinks!); // not read: not counted
        var game = ThrottleMonitor.Summarize([.. Enumerable.Repeat(Sample(70, 1, state: 8), 60), .. Enumerable.Repeat(Sample(95, 4, state: 2), 12)]);
        Assert.Equal(4, Assert.Single(game.GpuLinks!).Gen);
    }

    [Fact]
    public void AWeakChargerComesFirstAndOnlyOnALaptop()
    {
        var weak = Check(4, 8) with { CpuLimitedShare = 0.5, WeakSupplyShare = 0.7 };
        Finding F23(ThrottleResult last, SystemInfo system, ThrottleResult? before = null) =>
            One(new ThrottleCheck(), P(p => p with { System = system, Extras = new HardwareExtras { LastThrottle = last, PreviousThrottle = before } }));
        var charger = F23(weak, Laptop, Check(4, 8, 9));
        Assert.Equal((FindingStatus.Problem, "charger"), (charger.Status, charger.Variant));
        Assert.Equal(3, charger.Severity); // by the share of the time the battery had to help, 70 %, not by the 50 % of the processor
        Assert.Contains(charger.Facts, f => f.LabelKey == "fact.previousCheck");
        AssertRenders(charger);
        Assert.Equal("cpu", F23(weak, Desktop).Variant);
        Assert.Equal("cpu", F23(weak with { WeakSupplyShare = 0.3 }, Laptop).Variant);

        var limited = Check(4, 8) with { GpuReasonShare = new Dictionary<string, double> { [ThrottleReason.PowerLimit] = 0.9 }, GpuPowerLimitW = 59.6 };
        Assert.Equal(("gpuPowerLaptop", "60"), (F23(limited, Laptop).Variant, F23(limited, Laptop).Params["gpuLimit"]));
        AssertRenders(F23(limited, Laptop));
        AssertRenders(F23(limited with { GpuPowerLimitW = null }, Laptop));
        Assert.Equal("gpuPower", F23(limited, Desktop).Variant);
    }

    [Fact]
    public void BatteryStateIsReadFromWindowsStructure()
    {
        byte[] State(byte plugged, byte present, byte discharging, int rate)
        {
            var b = new byte[32];
            (b[0], b[1], b[3]) = (plugged, present, discharging);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), rate);
            return b;
        }
        Assert.Null(BatteryState.Parse(State(1, 0, 0, 0)));
        Assert.True(BatteryState.Parse(State(1, 1, 1, -12_000))!.SupplyTooWeak);
        Assert.False(BatteryState.Parse(State(0, 1, 1, -12_000))!.SupplyTooWeak); // on battery
        Assert.False(BatteryState.Parse(State(1, 1, 0, 20_000))!.SupplyTooWeak);
        Assert.Null(BatteryState.Parse(State(1, 1, 1, int.MinValue))!.RateMw);    // "unknown"
    }

    /// <summary>
    /// throttle.json keeps ten results. The newest stays at the top level, where versions before 2.0 look for it; their
    /// file, without the new values, still reads; and one damaged entry costs only itself.
    /// </summary>
    [Fact]
    public void TheLastTenChecksAreKept()
    {
        var folder = TestFolders.Create("throttles");
        try
        {
            var file = Path.Combine(folder, "throttle.json");
            File.WriteAllText(file, """{ "Measured": "2026-10-11T12:00:00+00:00", "Samples": 120, "CpuLimitedShare": 0.4, "CpuLowestLimit": 72, "CpuBusyShare": 0.8, "GpuReasonShare": { "thermal": 0.1 }, "GpuMaxTempC": 76 }""");
            Assert.Equal((120, null), (HealthStore.LoadThrottle(folder)!.Samples, HealthStore.LoadThrottle(folder)!.GpuLinks));
            for (var i = 1; i <= 11; i++) HealthStore.SaveThrottle(folder, Check(4, 16) with { Samples = i });
            Assert.Equal(Enumerable.Range(2, 10).Reverse(), HealthStore.LoadThrottles(folder).Select(r => r.Samples));
            Assert.Equal(4, HealthStore.LoadThrottle(folder)!.GpuLinks![0].Gen);

            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
            Assert.Equal(11, (int)root["Samples"]!);
            root["Earlier"]![0] = "cut off";
            root["Earlier"]![1]!["Samples"] = "many";
            root["Unknown"] = 1;
            File.WriteAllText(file, root.ToJsonString());
            Assert.Equal([11, 8, 7], HealthStore.LoadThrottles(folder).Take(3).Select(r => r.Samples));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>
    /// Somebody has the file open while a new result is added: whether it can be kept or not, the earlier ones stay. They
    /// were gone when the file could not be read for a moment and could be written right after.
    /// </summary>
    [Fact]
    public async Task AFileInUseLosesNoEarlierCheck()
    {
        var folder = TestFolders.Create("throttles");
        try
        {
            for (var i = 1; i <= 3; i++) HealthStore.SaveThrottle(folder, Check(4, 16) with { Samples = i });
            var other = new FileStream(Path.Combine(folder, "throttle.json"), FileMode.Open, FileAccess.Read, FileShare.None);
            var saving = Task.Run(() => HealthStore.SaveThrottle(folder, Check(4, 16) with { Samples = 4 }));
            await Task.Delay(100);
            other.Dispose();
            var failed = await Record.ExceptionAsync(() => saving);
            Assert.True(failed is null or IOException, failed?.ToString());
            Assert.Equal(failed is null ? [4, 3, 2, 1] : [3, 2, 1], HealthStore.LoadThrottles(folder).Select(r => r.Samples));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    // ---------------- background programs ----------------

    /// <summary>One busy thread counts on every processor, however small its share of all threads is.</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void AProgramThatFillsOneThreadIsFound(int threads)
    {
        var f = One(new BackgroundCpuCheck(), P(p => p with
        {
            Cpu = TestData.Cpu9700K() with { Threads = threads },
            Extras = new HardwareExtras { BackgroundCpu = [new ProcessCpu("LightTool", 1, 1.0 / threads, 1), new ProcessCpu("dwm", 2, 0.5, 1), new ProcessCpu("Idler", 3, 0.4 / 32, 1)] },
        }));
        Assert.Equal((FindingStatus.Info, "LightTool"), (f.Status, f.Params["names"]));
        AssertRenders(f);
    }

    /// <summary>"Close the ones you do not need" named only the virus protection of Windows.</summary>
    [Fact]
    public void WhatWindowsDoesOnItsOwnIsNothingToClose()
    {
        Finding Of(params string[] names) => One(new BackgroundCpuCheck(), P(p => p with
        {
            Extras = new HardwareExtras { BackgroundCpu = [.. names.Select((n, i) => new ProcessCpu(n, i + 1, 0.2, 1))] },
        }));
        var windows = Of("MsMpEng", "TiWorker");
        Assert.Equal((FindingStatus.Ok, BackgroundCpuCheck.OnlyWindows, "MsMpEng, TiWorker", 2), (windows.Status, windows.Variant, windows.Params["names"], windows.Facts.Count));
        AssertRenders(windows);
        var both = Of("SearchIndexer", "Updater");
        Assert.Equal((FindingStatus.Info, null, "Updater", 2), (both.Status, both.Variant, both.Params["names"], both.Facts.Count));
        AssertRenders(both);
        Assert.Equal((FindingStatus.Ok, null), (Of("dwm").Status, Of("dwm").Variant));
    }

    [Fact]
    public async Task ABusyProgramHasToBeBusyTwice()
    {
        var calls = 0;
        Task<IReadOnlyList<ProcessCpu>> Samples(params ProcessCpu[][] samples) => BackgroundLoad.SampleAsync(() => Task.FromResult<IReadOnlyList<ProcessCpu>>(samples[calls++]), 16);
        ProcessCpu Process(string name, int pid, double share) => new(name, pid, share, 1);

        var quiet = await Samples([Process("A", 1, 0.01)], []);
        Assert.Equal((1, 1), (calls, quiet.Count)); // nothing busy: no second sample

        calls = 0;
        var twice = await Samples([Process("Hog", 1, 0.2), Process("Scanner", 2, 0.3), Process("Gone", 3, 0.1)], [Process("Hog", 1, 0.15), Process("Scanner", 2, 0.001), Process("Other", 3, 0.4)]);
        Assert.Equal(2, calls);
        Assert.Equal(["Hog"], twice.Where(p => BackgroundLoad.IsBusy(p, 16)).Select(p => p.Name));
        Assert.Equal(0.15, twice[0].CpuShare);
        Assert.DoesNotContain(twice, p => p.Pid == 3);
    }

    // ---------------- virtual machines ----------------

    /// <summary>The hardware of a guest is emulated or the host's: none of these checks says anything about it.</summary>
    [Fact]
    public void NoneOfTheHardwareChecksRunsInAVirtualMachine()
    {
        HardwareProfile On(SystemInfo system) => Ssd("Samsung SSD 980 PRO 2TB", "3B2QGXA7") with
        {
            System = system,
            Gpus = [Card("NVIDIA GeForce RTX 4060", Vendor.Nvidia, "32.0.16.2124") with { CardLink = new PcieLink(1, 8, 4, 8), PlatformPortLink = new PcieLink(1, 16, 3, 16) }],
            Memory = new MemoryInfo(32L << 30, []) { UsableBytes = 12L << 30 },
        };
        string[] ids = [SsdFirmwareCheck.Id, KnownFaultCheck.Id, UsableMemoryCheck.Id, VideoMemoryCheck.Id];
        var real = new FindingEngine(C).Evaluate(On(Desktop)).Select(f => f.Id).ToHashSet();
        var guest = new FindingEngine(C).Evaluate(On(VirtualMachine)).Select(f => f.Id).ToHashSet();
        Assert.All(ids, id => Assert.Contains(id, real));
        Assert.All(ids, id => Assert.DoesNotContain(id, guest));
    }
}
