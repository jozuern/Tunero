using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;
using Xunit;

namespace Optimizer.App.Tests;

/// <summary>The System info page's display names: a monitor's own name, else one that tells the displays apart.</summary>
// With the tests that switch the app's language: some here do too.
[Collection(nameof(ChangeGateCollection))]
public class HardwareReportTests
{
    private static readonly BuildInfo Os = new(26300, 0, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null);

    private static DisplayInfo Display(string name, bool internalPanel = false) =>
        new(@"\\.\DISPLAY1", name, "", internalPanel, 10, 1920, 1080, new RefreshRate(60000, 1000), 60, [], "", Vendor.Nvidia, "NVIDIA GeForce RTX 2070",
            false, false, null);

    private static HwTile DisplayTile(params DisplayInfo[] displays) =>
        HardwareReport.Tiles(new HardwareProfile { Os = Os, Displays = displays }, Loc.Instance).Single(t => t.Icon == Wpf.Ui.Controls.SymbolRegular.Desktop24);

    /// <summary>
    /// The scan notes a part that has not answered with the failed ones, in English: the page names it in the user's language,
    /// under a title of its own, and does not call a PC a desktop before its case is known.
    /// </summary>
    [Theory]
    [InlineData("en", "Still being read", "Drives")]
    [InlineData("de", "Wird noch gelesen", "Laufwerke")]
    public void WhatIsStillBeingReadIsNoError(string language, string title, string part)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try
        {
            var pc = new HardwareProfile
            {
                Os = Os, StillReading = new HashSet<string> { ScanPart.Storage, ScanPart.DiskHealth, ScanPart.System },
                ProbeErrors = new Dictionary<string, string> { [ScanPart.Storage] = "still being read", [ScanPart.DiskHealth] = "still being read", [ScanPart.System] = "still being read", [ScanPart.Usb] = "no answer" },
            };
            var sections = HardwareReport.Build(pc, Loc.Instance);
            var reading = sections.Single(s => s.Title == title);
            // The drives and their health are one part to the reader.
            Assert.Equal([part, "Windows"], reading.Items.Select(i => i.Label).Order());
            Assert.All(reading.Items, i => Assert.Equal(Loc.Instance["Hw_StillReading"], i.Value));
            Assert.Equal(ScanPart.Usb, Assert.Single(sections.Single(s => s.Title == Loc.Instance["Hw_Errors"]).Items).Label);
            Assert.DoesNotContain(sections.SelectMany(s => s.Items), i => i.Value.Contains("Desktop", StringComparison.OrdinalIgnoreCase));
        }
        finally { Loc.Instance.SetLanguage(before); }
    }

    /// <summary>Firmware that names no memory type (virtual machines) leaves it out instead of an English "Unknown".</summary>
    [Theory]
    [InlineData(null, "Modules: 2", "4 GB")]
    [InlineData(3200, "3200 MT/s, modules: 2", "4 GB, 3200 MT/s")]
    public void MemoryOfAnUnknownTypeLeavesTheTypeOut(int? speed, string tile, string module)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("en");
        try
        {
            MemoryModule Module(string slot) => new(4L << 30, speed, speed, "", "", slot, "", 0, 8);
            var pc = new HardwareProfile { Os = Os, Memory = new(8L << 30, [Module("M0"), Module("M1")]) };
            Assert.Equal(tile, HardwareReport.Tiles(pc, Loc.Instance).Single(t => t.Icon == Wpf.Ui.Controls.SymbolRegular.Ram20).Detail);
            Assert.Contains(HardwareReport.Build(pc, Loc.Instance).Single(s => s.Title == Loc.Instance["Hw_Memory"]).Items, i => i.Value == module);
        }
        finally { Loc.Instance.SetLanguage(before); }
    }

    [Fact]
    public void LaptopPanelWithoutANameIsTheBuiltInDisplay()
    {
        var tile = DisplayTile(Display(DisplayProbe.UnnamedDisplay, internalPanel: true));
        Assert.Equal(Loc.Instance["Hw_Display"], tile.Caption);
        Assert.Equal(Loc.Instance["Hw_BuiltInDisplay"], tile.Value);
    }

    [Fact]
    public void UnnamedMonitorsAreNumberedAndNamedOnesKeepTheirName()
    {
        var tile = DisplayTile(Display("DELL U2720Q"), Display(DisplayProbe.UnnamedDisplay), Display(""));
        Assert.Equal(Loc.Instance["Hw_Displays"], tile.Caption);
        Assert.Equal(Loc.Instance.Format("Hw_DisplayCount", 3), tile.Value);
        Assert.Equal(string.Join("\n", "DELL U2720Q: 1920×1080,\u00A060\u00A0Hz", $"{Loc.Instance.Format("Hw_DisplayNumber", 2)}: 1920×1080,\u00A060\u00A0Hz",
            $"{Loc.Instance.Format("Hw_DisplayNumber", 3)}: 1920×1080,\u00A060\u00A0Hz"), tile.Detail);
    }

    /// <summary>
    /// Two displays: one value line (the count) and one detail line per display with its own mode, the primary first, so
    /// nobody has to pair two names with two resolutions.
    /// </summary>
    [Fact]
    public void TwoDisplaysShowEachModeNextToItsName()
    {
        var panel = Display(DisplayProbe.UnnamedDisplay, internalPanel: true) with { Width = 1920, Height = 1200 };
        var monitor = Display("LS24F33x") with { CurrentRefresh = new RefreshRate(100000, 1000), IsPrimary = true };
        var tile = DisplayTile(panel, monitor);
        Assert.Equal(Loc.Instance["Hw_Displays"], tile.Caption);
        Assert.Equal(Loc.Instance.Format("Hw_DisplayCount", 2), tile.Value);
        Assert.DoesNotContain("\n", tile.Value);
        Assert.Equal($"LS24F33x: 1920×1080,\u00A0100\u00A0Hz\n{Loc.Instance["Hw_BuiltInDisplay"]}: 1920×1200,\u00A060\u00A0Hz", tile.Detail);
    }

    [Fact]
    public void OneDisplayShowsItsNameAndMode()
    {
        var tile = DisplayTile(Display("DELL U2720Q"));
        Assert.Equal(Loc.Instance["Hw_Display"], tile.Caption);
        Assert.Equal("DELL U2720Q", tile.Value);
        Assert.Equal("1920×1080,\u00A060\u00A0Hz", tile.Detail);
    }

    /// <summary>
    /// The battery capacity names both numbers: a bare "67.5 / 64.0 Wh" reads as a charge out of a capacity, more than
    /// full, a row below the charge in percent.
    /// </summary>
    [Fact]
    public void BatteryCapacityNamesTheFullChargeAndTheDesignCapacity()
    {
        var power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 100, 5, null, null, false, false, false, 11);
        var sections = HardwareReport.Build(new HardwareProfile { Os = Os, Power = power, Battery = new BatteryHealth(64000, 67500) }, Loc.Instance);
        var label = Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, "hw.batteryCapacity");
        var item = Assert.Single(sections.SelectMany(s => s.Items), i => i.Label == label);
        var format = Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, "hw.batteryCapacityValue");
        Assert.Equal(string.Format(System.Globalization.CultureInfo.CurrentCulture, format, 67.5, 64.0, 105.0), item.Value);
        Assert.DoesNotContain(" / ", item.Value);
    }

    /// <summary>The facts behind the newer checks are on the page too, each under a plain label and with a word when it is unknown.</summary>
    [Fact]
    public void ShowsUsableMemoryColorFormatIommuAndDriveFirmware()
    {
        var firmware = new FirmwareInfo(true, TriState.Yes, TriState.Yes, "2.0", TriState.Yes, 2, true, false, true, false, "AMI", "1816", null, "ASUS", "B850", PartitionStyle.Gpt) { Iommu = TriState.No };
        var disk = new PhysicalDisk(0, "Samsung SSD 990 PRO 1TB", DiskMedia.Ssd, DiskBus.Nvme, 1_000_000_000_000, DiskHealthStatus.Healthy, false) { FirmwareVersion = "8B2QJXD7" };
        var profile = new HardwareProfile
        {
            Os = Os, Firmware = firmware, Storage = new StorageInfo([disk], []),
            Memory = new MemoryInfo(32L << 30, []) { UsableBytes = 16L << 30 },
            Displays = [Display("LG OLED") with { Color = new ColorFormat(ColorEncoding.YCbCr420, 10) }],
        };
        var items = HardwareReport.Build(profile, Loc.Instance).SelectMany(s => s.Items).ToList();
        string Text(string key) => Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, key);
        string ValueOf(string key) => Assert.Single(items, i => i.Label == Text(key)).Value;
        Assert.Equal("16 GB", ValueOf("hw.usable"));
        Assert.Contains("4:2:0", ValueOf("hw.colorFormat"));
        Assert.Equal(Text("value.iommuOff"), ValueOf("hw.iommu"));
        Assert.Contains("8B2QJXD7", items.Single(i => i.Label == disk.FriendlyName).Detail);
        var unread = HardwareReport.Build(new HardwareProfile { Os = Os, Memory = new MemoryInfo(32L << 30, []), Displays = [Display("LG OLED")] }, Loc.Instance).SelectMany(s => s.Items).ToList();
        Assert.All(new[] { "hw.usable", "hw.colorFormat" }, key => Assert.Equal(Text("value.unknown"), unread.Single(i => i.Label == Text(key)).Value));
    }

    /// <summary>The plan's processor tuning values sit with the technical rows, so the everyday list stays readable.</summary>
    [Fact]
    public void PowerTuningRowsAreTechnical()
    {
        var power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 100, 5, null, null, false, false, false, 11);
        var section = Assert.Single(HardwareReport.Build(new HardwareProfile { Os = Os, Power = power }, Loc.Instance), s => s.Title == Loc.Instance["Hw_Power"]);
        string Label(string key) => Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, $"hw.{key}");
        foreach (var key in new[] { "processorState", "boostMode", "coreParking" })
        {
            Assert.DoesNotContain(section.Items, i => i.Label == Label(key));
            Assert.Contains(section.Technical, i => i.Label == Label(key));
        }
        Assert.Contains(section.Items, i => i.Label == Label("onAc"));
    }

    private static MemoryModule Module(int? configured, int? rated) =>
        new(16L << 30, rated, configured, "F4-3200C16-16GVK", "G.Skill", "DIMM_A2", "BANK 0", 26, 8);

    /// <summary>
    /// Firmware that reports the configured speed in MHz (DDR4-3200 as 1600): the module rows say 3200 MT/s as the
    /// Memory tile and the XMP finding do, not 1600 under a tile that says 3200.
    /// </summary>
    [Fact]
    public void ModuleRowsShowTheSpeedTheTileShows()
    {
        var profile = new HardwareProfile { Os = Os, Memory = new MemoryInfo(32L << 30, [Module(1600, 2133), Module(1600, 2133)]) };
        var tile = HardwareReport.Tiles(profile, Loc.Instance).Single(t => t.Icon == Wpf.Ui.Controls.SymbolRegular.Ram20);
        Assert.Contains("3200", tile.Detail);
        var rows = HardwareReport.Build(profile, Loc.Instance).SelectMany(s => s.Items).Where(i => i.Label == "DIMM_A2").ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Contains("3200 MT/s", r.Value));
        Assert.All(rows, r => Assert.DoesNotContain("1600", r.Value));
    }

    /// <summary>Without a reported speed (virtual machines) the module row leaves it out instead of showing "? MT/s".</summary>
    [Fact]
    public void ModuleRowWithoutASpeedLeavesItOut()
    {
        var profile = new HardwareProfile { Os = Os, Memory = new MemoryInfo(16L << 30, [Module(null, null)]) };
        var row = Assert.Single(HardwareReport.Build(profile, Loc.Instance).SelectMany(s => s.Items), i => i.Label == "DIMM_A2");
        Assert.DoesNotContain("?", row.Value);
        Assert.DoesNotContain("MT/s", row.Value);
        Assert.Contains("DDR4", row.Value);
    }

    /// <summary>
    /// The G-SYNC row says what the driver is set to. NVAPI's "active" bit is 0 while no game runs, so with it alone the page
    /// said "Off" on PCs where G-SYNC is on.
    /// </summary>
    [Theory]
    [InlineData(1u, true, "value.on")]
    [InlineData(0u, false, "value.off")]
    [InlineData(null, false, "value.unknown")]
    public void GsyncRowShowsTheDriverSettingWhileNoGameRuns(uint? mode, bool inVrrMode, string expected)
    {
        var nvidia = new NvidiaInfo(null, null, null, null, null, mode, new Dictionary<string, NvidiaVrr> { [@"\\.\DISPLAY1"] = new(false, true, false, inVrrMode) });
        var sections = HardwareReport.Build(new HardwareProfile { Os = Os, Displays = [Display("LG ULTRAGEAR")], Extras = new HardwareExtras { Nvidia = nvidia } }, Loc.Instance);
        string Label(string key) => Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, key);
        Assert.Equal(Label(expected), Assert.Single(sections.SelectMany(s => s.Items), i => i.Label == Label("hw.gsyncState")).Value);
    }

    [Fact]
    public void SectionTitleNamesTheDisplay()
    {
        var sections = HardwareReport.Build(new HardwareProfile { Os = Os, Displays = [Display("DELL U2720Q"), Display(DisplayProbe.UnnamedDisplay, internalPanel: true)] },
            Loc.Instance);
        Assert.Contains(sections, s => s.Title == $"{Loc.Instance["Hw_Display"]}: DELL U2720Q");
        Assert.Contains(sections, s => s.Title == Loc.Instance["Hw_BuiltInDisplay"]);
    }

    private static FirmwareInfo Firmware(string maker, string board, string bios) =>
        new(true, TriState.Yes, TriState.Yes, "2.0", TriState.Yes, 0, false, false, false, false, "AMI", bios, null, maker, board, PartitionStyle.Gpt);

    /// <summary>The model is what people look up: it is the tile's value, with the maker's (often long) name in the line below.</summary>
    [Theory]
    [InlineData("ASUSTeK COMPUTER INC.", "ROG STRIX B850-F", "1022", "ROG STRIX B850-F", "ASUSTeK COMPUTER INC., BIOS 1022")]
    [InlineData("ASUSTeK COMPUTER INC.", "", "1022", "ASUSTeK COMPUTER INC.", "BIOS 1022")]
    [InlineData("", "B850", "", "B850", "")]
    public void TheBoardTileLeadsWithTheModel(string maker, string board, string bios, string value, string detail)
    {
        var tile = HardwareReport.Tiles(new HardwareProfile { Os = Os, Firmware = Firmware(maker, board, bios) }, Loc.Instance)
            .Single(t => t.Icon == Wpf.Ui.Controls.SymbolRegular.DeveloperBoardLightning20);
        Assert.Equal((value, detail), (tile.Value, tile.Detail));
    }

    /// <summary>The edition by the name Windows shows, and "build" as a word inside the line; an edition without a name here keeps its id.</summary>
    [Theory]
    [InlineData("en", "Professional", "Windows 11 Pro, build 26300")]
    [InlineData("de", "Core", "Windows 11 Home, Build 26300")]
    [InlineData("en", "Enterprise", "Enterprise, build 26300")]
    public void TheWindowsTileNamesTheEdition(string language, string edition, string expected)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try
        {
            var profile = new HardwareProfile { Os = Os with { Edition = edition } };
            Assert.StartsWith(expected, HardwareReport.Tiles(profile, Loc.Instance).Single(t => t.Caption == Loc.Instance["Hw_Os"]).Detail, StringComparison.Ordinal);
            Assert.Contains(HardwareReport.Build(profile, Loc.Instance)[0].Items, i => i.Value == expected.Split(',')[0]);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>The real card first, a virtual adapter last; a vendor Tunero does not know reads as unknown in the app's language.</summary>
    [Fact]
    public void TheRealGraphicsCardComesFirst()
    {
        var real = new GpuInfo("NVIDIA GeForce RTX 5080", Vendor.Nvidia, @"PCI\VEN_10DE", "32.0.15.6094", null, null, "NVIDIA", 16L << 30, GpuKind.Discrete, null, null, null, 0, TriState.Yes);
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("de");
        try
        {
            var sections = HardwareReport.Build(new HardwareProfile
            {
                Os = Os,
                Gpus = [real with { Name = "Virtual", Kind = GpuKind.Virtual, Vendor = Vendor.Unknown }, real with { Name = "Integrated", Kind = GpuKind.Integrated }, real],
            }, Loc.Instance).Where(s => s.Icon == Wpf.Ui.Controls.SymbolRegular.DesktopPulse24).ToList();
            Assert.Equal([real.Name, "Integrated", "Virtual"], sections.Select(s => s.Title[(s.Title.IndexOf(": ", StringComparison.Ordinal) + 2)..]));
            Assert.Contains(sections[2].Items, i => i.Value == "Unbekannt");
            Assert.DoesNotContain(sections[2].Items, i => i.Value == nameof(Vendor.Unknown));
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }
}
