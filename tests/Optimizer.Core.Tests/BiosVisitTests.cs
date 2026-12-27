using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Tests;

/// <summary>Catalog/Data/bios.json by board, and everything the open results need in the BIOS as one list.</summary>
public class BiosVisitTests
{
    private static CatalogData C => CatalogData.Current;

    private static Finding F(string id, string? variant = null, FindingStatus status = FindingStatus.Problem, params string[] set) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Variant = variant, Params = set.ToDictionary(s => s, _ => "yes") };

    /// <summary>A name in findings.json without words would show its key on the card and in the copied list.</summary>
    [Fact]
    public void EveryBiosStepHasItsWordsInBothLanguages()
    {
        var used = C.Guide.Entries.SelectMany(e => e.Next?.Bios ?? []).Distinct().ToList();
        Assert.Empty(used.Except(BiosVisit.Settings));
        var problems = new List<string>();
        foreach (var lang in DocStore.Languages)
        foreach (var setting in BiosVisit.Settings)
        {
            if (!Labels.Current.Has(lang, "bios." + setting)) problems.Add($"{lang}: bios.{setting}");
            if (!Labels.Current.Has(lang, $"bios.{setting}.look")) problems.Add($"{lang}: bios.{setting}.look");
            // A path that ends without a value needs the value in words.
            if (C.Bios.Menus.Any(m => m.Setting == setting && !m.Path.Contains(" = ")) && !Labels.Current.Has(lang, $"bios.{setting}.value")) problems.Add($"{lang}: bios.{setting}.value");
        }
        Assert.Empty(problems);
        Assert.Empty(C.Bios.Menus.Select(m => m.Setting).Distinct().Except(BiosVisit.Settings));
    }

    /// <summary>One path per board: no empty one, no maker without a name, and a source for every path added since the first version.</summary>
    [Fact]
    public void EveryMenuNamesItsPlaceAndItsSource()
    {
        string[] first = ["xmp", "rebar"];
        foreach (var m in C.Bios.Menus)
        {
            Assert.Contains(m.Vendor, C.Bios.VendorAliases.Values);
            Assert.True(m.Path.Length > 5, $"{m.Vendor} {m.Platform} {m.Setting}: '{m.Path}'");
            Assert.True(first.Contains(m.Setting) || m.Sources.Count > 0, $"{m.Vendor} {m.Platform} {m.Setting}: no source");
            Assert.All(m.Sources, s => Assert.StartsWith("https://", s));
            Assert.All(m.Chipsets, c => Assert.Matches("^[A-Z][0-9]{3}S?$", c));
        }
        Assert.Empty(C.Bios.Menus.GroupBy(m => (m.Vendor, m.Platform, m.Setting, string.Join(",", m.Chipsets))).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    [Theory]
    [InlineData("MSI", "intel", "secureBoot", "MAG Z890 TOMAHAWK WIFI (MS-7E32)", "Security > Secure Boot > Secure Boot = Enabled", true)]
    [InlineData("MSI", "intel", "secureBoot", "MAG B760 TOMAHAWK WIFI", "Settings > Security > Secure Boot > Secure Boot = Enabled", true)]
    // A board of a series no manual here is about: the maker's older path, said to be not checked.
    [InlineData("MSI", "intel", "secureBoot", "MPG Z390 GAMING EDGE AC", "Settings > Security > Secure Boot > Secure Boot = Enabled", false)]
    [InlineData("Gigabyte", "amd-am4", "tpm", "X570S AORUS ELITE AX", "Settings > Miscellaneous > AMD CPU fTPM = Enabled", true)]
    [InlineData("Gigabyte", "amd-am4", "tpm", "X570 AORUS ELITE", "Tweaker > Advanced CPU Settings > AMD CPU fTPM = Enabled", false)]
    [InlineData("ASUS", "amd-am5", "virtualization", "ROG STRIX X870E-E GAMING WIFI", "Advanced > CPU Configuration > SVM Mode = Enabled", true)]
    [InlineData("ASUS", "amd-am5", "virtualization", null, "Advanced > CPU Configuration > SVM Mode = Enabled", true)]
    [InlineData("ASRock", "amd-am4", "update", "B450 Pro4", "Tool > Instant Flash", true)]
    public void TheBoardDecidesThePath(string vendor, string platform, string setting, string? board, string path, bool verified)
    {
        var menu = C.Bios.Find(vendor, platform, setting, board)!;
        Assert.Equal((path, verified), (menu.Path, menu.Verified));
    }

    private static HardwareProfile Pc(string maker = "ASUSTeK COMPUTER INC.", string board = "ROG STRIX X870E-E GAMING WIFI", PartitionStyle style = PartitionStyle.Gpt,
        DriveEncryption encryption = DriveEncryption.Off) => new()
    {
        Os = TestData.Os(),
        System = new("ASUS", "System Product Name", [3], false, false, true),
        Cpu = TestData.Cpu9700K() with { Name = "AMD Ryzen 7 9800X3D 8-Core Processor", Vendor = Vendor.Amd, Socket = "AM5" },
        Memory = new(16L << 30, [new(16L << 30, 4800, 4800, "F5-6000J3038F16G", "G.Skill", "DIMM_A2", "BANK 0", 34, 8)]),
        Firmware = TestData.Firmware() with { BoardManufacturer = maker, BoardProduct = board, SystemDiskPartitionStyle = style, SystemDriveEncryption = encryption },
    };

    [Fact]
    public void EachSettingIsListedOnceInTheOrderToWork()
    {
        var visit = BiosVisit.For([F("A.virtualization", "off", FindingStatus.Info), F("A.xmp"), F("G.access", null, FindingStatus.Problem, "missing_tpm2", "virtualizationStep"),
            F("A.raptorlake"), F("A.amdFtpm")], Pc(), C);
        Assert.Equal(["update", "tpm", "virtualization", "xmp"], visit.Lines.Select(l => l.Setting));
        Assert.Equal(2, visit.Lines[0].Results.Count);
        // One result that is a problem is enough for a setting to be more than optional.
        Assert.All(visit.Lines, l => Assert.False(l.Optional));
        Assert.Empty(visit.AfterConversion);
        Assert.True(BiosVisit.For([F("A.virtualization", "off", FindingStatus.Info)], Pc(), C).Lines.Single().Optional);
    }

    /// <summary>
    /// The list called TPM 2.0 "optional" while the page about game access said that a game needs it. A note from there says
    /// "needed for some games", in the copied list too; an installed anti-cheat that requires it makes it a problem without brackets.
    /// </summary>
    [Fact]
    public void WhatAGameNeedsIsNotCalledOptional()
    {
        var note = F("G.access", "baseline", FindingStatus.Info, "missing_tpm2");
        var visit = BiosVisit.For([note, F("A.virtualization", "off", FindingStatus.Info)], Pc(), C);
        Assert.Equal([("tpm", "bios.forGames"), ("virtualization", "bios.optional")], visit.Lines.Select(l => (l.Setting, l.NoteKey!)));
        var text = visit.Text(CommonParams.For(Pc(), C), Labels.Current, "de");
        Assert.Contains("(für manche Spiele nötig)", text, StringComparison.Ordinal);
        Assert.Null(BiosVisit.For([F("G.access", null, FindingStatus.Problem, "missing_tpm2")], Pc(), C).Lines.Single().NoteKey);
    }

    [Fact]
    public void OnlyWhatIsOffAndOpenIsListed()
    {
        // Secure Boot, TPM and CSM are named in the guide for every game access result; none of them is off here.
        Assert.Empty(BiosVisit.For([F("G.access", null, FindingStatus.Problem)], Pc(), C).Lines);
        Assert.True(BiosVisit.For([F("A.xmp", status: FindingStatus.Ok), F("A.xmp", "fourDimms", FindingStatus.Info), F("F1.refresh")], Pc(), C).IsEmpty);
        // Its steps begin with "if the PC crashes": nothing to set while it runs.
        Assert.True(BiosVisit.For([F("A.mixedRam", status: FindingStatus.Info)], Pc(), C).IsEmpty);
    }

    /// <summary>Turning CSM off on a drive with MBR ends the start of Windows: such a setting never stands in the list.</summary>
    [Fact]
    public void ADriveWithMbrKeepsTheRiskySettingsOut()
    {
        var visit = BiosVisit.For([F("G.access", null, FindingStatus.Problem, "missing_uefi", "missing_secureBoot", "missing_tpm2", "mbr"), F("A.rebar", "off", FindingStatus.Problem, "mbr")],
            Pc(style: PartitionStyle.Mbr), C);
        Assert.Equal(["tpm"], visit.Lines.Select(l => l.Setting));
        Assert.Equal(["csm", "secureBoot", "rebar"], visit.AfterConversion);
        var text = visit.Text(CommonParams.For(Pc(style: PartitionStyle.Mbr), C), Labels.Current, "en");
        Assert.Contains("Not yet: Start mode UEFI (CSM off), Secure Boot, Resizable BAR.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CSM = Disabled", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A Windows that was started without UEFI lies on a drive with MBR, also where the partition style was not read. The BIOS
    /// list and both pages say to convert the drive first; a drive that is read as GPT is ready for the change.
    /// </summary>
    [Theory]
    [InlineData(false, PartitionStyle.Mbr, true)]
    [InlineData(false, PartitionStyle.Unknown, true)]
    [InlineData(false, PartitionStyle.Gpt, false)]
    [InlineData(true, PartitionStyle.Unknown, false)]
    [InlineData(true, PartitionStyle.Gpt, false)]
    public void AStartWithoutUefiMeansMbrUnlessTheDriveSaysOtherwise(bool uefi, PartitionStyle style, bool mbr)
    {
        var pc = Pc(board: "TUF GAMING B550-PLUS", style: style);
        pc = pc with
        {
            Cpu = pc.Cpu! with { Family = 0x1A }, Firmware = pc.Firmware! with { IsUefi = uefi, SecureBoot = TriState.No },
            Gpus = [TestData.Gpu("NVIDIA GeForce RTX 3070", Vendor.Nvidia, 256L << 20)],
        };
        Finding access = new GameAccessCheck().Evaluate(pc, C).Single(), rebar = new RebarCheck().Evaluate(pc, C).Single();
        Assert.Equal(("off", mbr ? "yes" : ""), (rebar.Variant, rebar.Params["mbr"]));
        Assert.Equal(mbr ? "yes" : "", access.Params["mbr"]);

        var visit = BiosVisit.For([access, rebar], pc, C);
        string[] risky = uefi ? ["secureBoot", "rebar"] : ["csm", "secureBoot", "rebar"];
        Assert.Equal(mbr ? risky : [], visit.AfterConversion);
        Assert.Equal(mbr ? [] : risky, visit.Lines.Select(l => l.Setting).Intersect(risky));
        if (uefi) return;
        foreach (var lang in DocStore.Languages)
        {
            Assert.Equal(mbr, DocStore.RenderFinding(DocStore.Get(access.Id, lang)!, access, Labels.Current).Contains("mbr2gpt /convert", StringComparison.Ordinal));
            Assert.Equal(mbr, DocStore.RenderFinding(DocStore.Get(rebar.Id, lang)!, rebar, Labels.Current).Contains("mbr2gpt /convert", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("en", "For the next visit to the BIOS (ASUSTeK COMPUTER INC. ROG STRIX X870E-E GAMING WIFI)", "Press Del or F2 during the start", "aka.ms/myrecoverykey")]
    [InlineData("de", "Für den nächsten Besuch im BIOS (ASUSTeK COMPUTER INC. ROG STRIX X870E-E GAMING WIFI)", "Drück beim Start Entf oder F2", "aka.ms/myrecoverykey")]
    public void TheCopiedListStandsOnItsOwn(string lang, string title, string key, string recovery)
    {
        var pc = Pc(encryption: DriveEncryption.On);
        var visit = BiosVisit.For([F("G.access", null, FindingStatus.Problem, "missing_secureBoot"), F("A.raptorlake")], pc, C);
        var text = visit.Text(CommonParams.For(pc, C), Labels.Current, lang);
        Assert.StartsWith(title, text);
        Assert.Contains(key, text, StringComparison.Ordinal);
        Assert.Contains("   Tool > ASUS EZ Flash 3 Utility", text, StringComparison.Ordinal);
        Assert.Contains("   Boot > Secure Boot > OS Type = Windows UEFI Mode", text, StringComparison.Ordinal);
        // The notice about the recovery key stands there once, not at every setting.
        Assert.Equal(2, text.Split(recovery).Length);
        Assert.DoesNotContain("bios.", text.Replace("aka.ms", ""), StringComparison.Ordinal);
        Assert.DoesNotContain("{", text, StringComparison.Ordinal);
    }

    /// <summary>A laptop's BIOS is not the one of a desktop board of the same maker.</summary>
    [Fact]
    public void ALaptopAndAReadyMadePcGetNoPathOfABoard()
    {
        var laptop = Pc() with { System = new("ASUSTeK COMPUTER INC.", "ROG Zephyrus M16", [10], true, true, false) };
        var visit = BiosVisit.For([F("A.virtualization", "off", FindingStatus.Info)], laptop, C);
        Assert.Equal("", visit.Lines.Single().Path);
        Assert.Contains("VT-x", visit.Lines.Single().Value(Labels.Current, "en"), StringComparison.Ordinal);
        Assert.Equal("", CommonParams.For(laptop, C)["menuSecureBoot"]);
        Assert.Equal("", CommonParams.For(laptop, C)[CommonParams.FlashTool]);
        Assert.Equal("ASUS EZ Flash 3", CommonParams.For(Pc(), C)[CommonParams.FlashTool]);
    }

    /// <summary>The two checks with a path of their own follow the same rule as every other setting.</summary>
    [Fact]
    public void AReadyMadePcGetsNoPathForMemoryAndResizableBarEither()
    {
        var board = Pc(board: "TUF GAMING B550-PLUS") with
        {
            Cpu = TestData.Cpu9700K() with { Name = "AMD Ryzen 7 5800X 8-Core Processor", Vendor = Vendor.Amd, Socket = "AM4", Family = 0x19, Model = 0x21 },
            Memory = new(16L << 30, [new(16L << 30, 3200, 2133, "F4-3200C16-16GVK", "G.Skill", "DIMM_A2", "BANK 0", 26, 8)]),
            Gpus = [TestData.Gpu("NVIDIA GeForce RTX 3070", Vendor.Nvidia, 256L << 20)],
        };
        Finding[] Open(HardwareProfile p) => [new XmpCheck().Evaluate(p, C).Single(), new RebarCheck().Evaluate(p, C).Single()];
        Assert.Equal(["Ai Tweaker > Ai Overclock Tuner > DOCP", C.Bios.Find("ASUS", "amd", "rebar")!.Path], BiosVisit.For(Open(board), board, C).Lines.Select(l => l.Path));

        var readyMade = board with { System = new("ASUSTeK COMPUTER INC.", "ROG Strix G15DK_G15DK", [3], false, false, false) };
        var open = Open(readyMade);
        Assert.All(open, f => Assert.Equal((FindingStatus.Problem, "", ""), (f.Status, f.Params["menuPath"], f.Params["menuUnverified"])));
        var lines = BiosVisit.For(open, readyMade, C).Lines;
        Assert.Equal(["", ""], lines.Select(l => l.Path));
        Assert.All(lines, l => Assert.NotEqual("", l.Value(Labels.Current, "de")));
    }

    /// <summary>A line of the list says what the page says: when 1:1 does not hold, and that most laptops have no profile.</summary>
    [Theory]
    [InlineData("A.ryzenMemory", "aboveSync", "am4", "DDR4-4000", "that keeps 1:1", "mit 1:1")]
    [InlineData("A.ryzenMemory", "aboveSync", "am5", "UCLK = MEMCLK", "that keeps 1:1", "mit 1:1")]
    [InlineData("A.xmp", "laptop", "laptop", "XMP", "Most laptops have no such setting", "Die meisten Laptops haben keine")]
    public void ALineKeepsTheConditionOfItsPage(string id, string variant, string set, string both, string en, string de)
    {
        var line = BiosVisit.For([F(id, variant, FindingStatus.Info, set)], Pc() with { System = new("LENOVO", "82JQ", [10], true, true, false) }, C).Lines.Single();
        Assert.All(DocStore.Languages, lang => Assert.Contains(both, line.Value(Labels.Current, lang), StringComparison.Ordinal));
        Assert.Contains(en, line.Value(Labels.Current, "en"), StringComparison.Ordinal);
        Assert.Contains(de, line.Value(Labels.Current, "de"), StringComparison.Ordinal);
        Assert.DoesNotContain("laptop", BiosVisit.For([F("A.xmp")], Pc(maker: "Unknown maker"), C).Lines.Single().Value(Labels.Current, "en"), StringComparison.OrdinalIgnoreCase);
    }
}
