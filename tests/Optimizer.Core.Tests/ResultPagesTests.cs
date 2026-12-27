using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>
/// What a result's page shows on this PC: the order of its sections, the sentences for the profile's goal, the values every
/// page can use and the recovery key step before a change in the BIOS.
/// </summary>
public class ResultPagesTests
{
    private static readonly CatalogData C = CatalogData.Current;

    private static string Render(Finding f, string lang = "en", string goal = "gaming", bool? hasFix = null) =>
        DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current, goal, hasFix);

    private static List<string> Headings(string markdown) =>
        markdown.Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal)).Select(l => l[3..].Trim()).ToList();

    private static Finding Result(string id, FindingStatus status, string? variant = null, params (string Name, string Value)[] values) => new()
    {
        Id = id, Kind = FindingKinds.FromId(id), Status = status, Variant = variant, Facts = [new Fact("fact.ramTotal", "8 GB")],
        Params = values.ToDictionary(v => v.Name, v => v.Value),
    };

    // ---------------- Titles ----------------

    /// <summary>Checks whose title names what is checked, so it fits every result. A title that states a problem is not one of them.</summary>
    private static readonly HashSet<string> NamesTheSubject =
    [
        "A.amdAdrenalin", "A.apo", "A.hardwareErrors", "A.knownFaults", "A.pcieLink", "A.rebar", "A.ryzenMemory", "A.ssdFirmware", "A.storageErrors",
        "A.unexpectedRestarts", "A.usableMemory", "A.videoMemory", "F5.basicDisplay", "F10.x3d", "F16.startupPrograms", "F17.lowDiskSpace", "F20.vrr",
        "F21.leftovers", "F22.secureBootCerts", "F23.throttling", "F26.nvmeLink", "F28.diskHealth", "F32.dlssModel", "G.access",
        "P.autostart", "P.exclusions", "P.protection", "P.remoteTools", "P.rescue", "P.updates",
    ];

    /// <summary>"Display refresh rate below its maximum" stood with a green tick in the list of passed checks: such a page gives a second title.</summary>
    [Fact]
    public void APassedOrUnreadCheckIsNotCalledAProblem()
    {
        var checks = DocStore.Ids.Where(id => id.Length > 2 && (char.IsAsciiDigit(id[1]) || id[1] == '.') && "AFGP".Contains(id[0])).ToList();
        Assert.True(checks.Count > 60);
        var wrong = new List<string>();
        foreach (var id in checks)
            foreach (var lang in DocStore.Languages)
            {
                var page = DocStore.Get(id, lang)!;
                var problem = DocStore.Title(page, Result(id, FindingStatus.Problem));
                foreach (var status in new[] { FindingStatus.Ok, FindingStatus.Unknown, FindingStatus.Unsupported })
                    if (DocStore.Title(page, Result(id, status)) == problem != NamesTheSubject.Contains(id)) wrong.Add($"{id} ({lang}, {status})");
            }
        Assert.True(wrong.Count == 0, $"Give the page a title for results without a problem, or list the check in {nameof(NamesTheSubject)}: {string.Join(", ", wrong)}");
    }

    // ---------------- Order ----------------

    [Fact]
    public void TheStepsComeRightAfterWhatWasFound()
    {
        Assert.Equal(["Summary", "What we found", "How to fix", "How to check the fix", "Why it matters", "How we detected it", "Sources"],
            Headings(Render(Result("F13.lowRam", FindingStatus.Problem))));
        Assert.Equal(["Zusammenfassung", "Was wir gefunden haben", "So behebst du es", "So prüfst du die Behebung", "Warum das wichtig ist", "Wie wir es erkennen", "Quellen"],
            Headings(Render(Result("F13.lowRam", FindingStatus.Problem), "de")));
    }

    [Theory]
    [InlineData("en", "Summary", "Trade-offs & risks", "When not to use it", "Why it can help", "Evidence", "How it works", "What changes", "Undo", "Sources")]
    [InlineData("de", "Zusammenfassung", "Nachteile & Risiken", "Wann du es nicht nutzen solltest", "Warum es helfen kann", "Belege", "So funktioniert es", "Was sich ändert", "Rückgängig machen", "Quellen")]
    public void ATweakSaysWhatYouNoticeBeforeItsValues(string lang, params string[] order) =>
        Assert.Equal(order, Headings(DocStore.RenderTweak(DocStore.Get("security.lsaProtection", lang)!, [], ["note"], "undo")));

    /// <summary>Who wants the values has them right after the summary; everything else keeps its order.</summary>
    [Fact]
    public void TheExactValuesCanComeFirst()
    {
        var page = DocStore.Get("security.lsaProtection", "en")!;
        var usual = Headings(DocStore.RenderTweak(page, [], ["note"], "undo"));
        Assert.Equal([usual[0], "What changes", .. usual.Skip(1).Where(h => h != "What changes")], Headings(DocStore.RenderTweak(page, [], ["note"], "undo", valuesFirst: true)));
    }

    /// <summary>A section the order does not know is shown, before the sources; a page without "How it works" still lists the changes.</summary>
    [Fact]
    public void NoSectionIsLost()
    {
        var page = DocStore.Parse("x", "en", "# T\n\n## Summary\na\n\n## Something else\nb\n\n## Sources\n1. https://example.com\n");
        Assert.Equal(["Summary", "Something else", "What changes", "Undo", "Sources"], Headings(DocStore.RenderTweak(page, [], ["note"], "undo")));
        Assert.Equal(["Summary", "Something else", "Sources"], Headings(DocStore.RenderFinding(page, new Finding { Id = "x", Kind = FindingKind.Finding, Status = FindingStatus.Ok }, Labels.Current)));
    }

    /// <summary>
    /// Only a problem is fixed. A note says what the reader can do (memory integrity is on: "How to fix" asked to repair a
    /// protection), and a passed check ends with its result: "32 GB" went on with "upgrade to 16 GB".
    /// </summary>
    [Fact]
    public void OnlyAProblemIsFixed()
    {
        Assert.Equal(["Summary", "What we found", "What you can do", "How to check", "Why it matters", "How we detected it", "Sources"],
            Headings(Render(Result("F31.memoryIntegrity", FindingStatus.Info))));
        Assert.Equal(["Zusammenfassung", "Was wir gefunden haben", "Was du tun kannst", "So prüfst du es", "Warum das wichtig ist", "Wie wir es erkennen", "Quellen"],
            Headings(Render(Result("F31.memoryIntegrity", FindingStatus.Info), "de")));
        foreach (var id in new[] { "F13.lowRam", "F3.monitorOnIgpu", "P.exclusions" })
            Assert.Equal(["Summary", "What we found", "Why it matters", "How we detected it", "Sources"], Headings(Render(Result(id, FindingStatus.Ok))));
        // What a page says for a passed check itself stays: how to go back when Windows does not start.
        Assert.Contains("switch the PC on and off twice", Render(Result("P.rescue", FindingStatus.Ok)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A result that could not be read says how to get an answer, and gives the steps of the problem only for the case that
    /// the reader finds it: the drive type was not readable, and the page said "add an SSD".
    /// </summary>
    [Theory]
    [InlineData("en", "Start Tunero as administrator", "Scan again later", "If you look yourself and find the problem", "Nothing to do.")]
    [InlineData("de", "Starte Tunero als Administrator", "Scanne später noch einmal", "Siehst du selbst nach und findest das Problem", "Nichts zu tun.")]
    public void AnUnreadResultSaysHowToGetAnAnswer(string lang, string asAdministrator, string later, string onlyIf, string nothing)
    {
        string Steps(Finding f)
        {
            var text = Render(f, lang);
            Assert.DoesNotContain(DocHeadings.NoteShown[lang][1], text, StringComparison.Ordinal); // nothing was changed that could be checked
            return text.Split("## " + DocHeadings.NoteShown[lang][0])[1].Split("\n## ")[0];
        }
        var noAdmin = Steps(Result("A.systemHdd", FindingStatus.Unknown, null, (CommonParams.NotElevated, "yes")));
        Assert.Contains(asAdministrator, noAdmin, StringComparison.Ordinal);
        Assert.DoesNotContain(later, noAdmin, StringComparison.Ordinal);
        var admin = Steps(Result("A.systemHdd", FindingStatus.Unknown));
        Assert.Contains(later, admin, StringComparison.Ordinal);
        Assert.DoesNotContain(asAdministrator, admin, StringComparison.Ordinal);
        Assert.True(admin.IndexOf(onlyIf, StringComparison.Ordinal) is > 0 and var lead && lead < admin.IndexOf("SSD", StringComparison.Ordinal), admin);
        // A page without steps offers none, and one with its own answer is not talked over.
        var plain = Steps(Result("P.exclusions", FindingStatus.Unknown));
        Assert.DoesNotContain(onlyIf, plain, StringComparison.Ordinal);
        Assert.DoesNotContain(nothing, plain, StringComparison.Ordinal);
        Assert.DoesNotContain(later, Steps(Result("F20.vrr", FindingStatus.Unknown, "asleep")), StringComparison.Ordinal);
    }

    // ---------------- Goals ----------------

    [Fact]
    public void GoalBlocksShowForTheNamedGoals()
    {
        const string body = "::: goal gaming\ngames\n:::\n::: goal everyday, battery\nwork\n:::\nall";
        var f = Result("x", FindingStatus.Ok);
        string Lines(string goal) => string.Join(' ', DocStore.ApplyBlocks(body, f, goal).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("games all", Lines("gaming"));
        Assert.Equal("work all", Lines("everyday"));
        Assert.Equal("work all", Lines("battery"));
        Assert.Equal("all", Lines("quiet"));
        Assert.Equal("games all", string.Join(' ', DocStore.ApplyBlocks(body, f).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public void TheGoalsAreTheProfilesGoals() =>
        Assert.Equal(C.Profiles.Profiles.Select(p => p.Goal).Distinct().Order(), DocStore.Goals.Order());

    /// <summary>
    /// In the profiles without games, what a result says and asks for does not speak of playing. The one exception is a BIOS
    /// update whose last step Intel made for games: its page says exactly that.
    /// </summary>
    [Theory]
    [InlineData("en", "game", "playing")]
    [InlineData("de", "spiel", "zocken")]
    public void ProfilesWithoutGamesGetNoWordsAboutPlaying(string lang, params string[] words)
    {
        var problems = new List<string>();
        foreach (var profile in C.Profiles.Profiles.Where(p => p.Goal != "gaming"))
        foreach (var id in profile.Findings.Where(f => f.Value >= 0).Select(f => f.Key).Where(id => id != "A.arrowlake"))
        {
            var page = DocStore.Get(id, lang)!;
            foreach (var heading in new[] { DocHeadings.Summary(lang), DocHeadings.FindingShown(lang)[1], DocHeadings.FindingShown(lang)[2] })
            foreach (var status in new[] { FindingStatus.Ok, FindingStatus.Problem, FindingStatus.Info })
            foreach (var variant in DocLint.Variants(page.Raw).Where(v => v != "gaming"))
            {
                var text = DocStore.ApplyBlocks(page.Section(heading)!.Body, Result(id, status, variant), profile.Goal);
                // "zum Beispiel" is no game.
                foreach (var line in text.Replace("Beispiel", "", StringComparison.Ordinal).Split('\n').Where(l => words.Any(w => l.Contains(w, StringComparison.OrdinalIgnoreCase))))
                    problems.Add($"{id} ({profile.Goal}, {status}, {variant ?? "default"}): {line.Trim()}");
            }
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Distinct()));
    }

    // ---------------- The Fix button ----------------

    /// <summary>TRIM is turned back on by a catalog tweak: the page names the button only when the row has it.</summary>
    [Fact]
    public void ThePageNamesTheFixButtonOnlyWhereThereIsOne()
    {
        var trim = Result(TrimCheck.Id, FindingStatus.Problem);
        Assert.Contains("Select **Fix** above", Render(trim, hasFix: true), StringComparison.Ordinal);
        Assert.DoesNotContain("**Fix**", Render(trim, hasFix: false), StringComparison.Ordinal);
        Assert.DoesNotContain("**Fix**", Render(trim), StringComparison.Ordinal); // no fix of its own, nothing said about the row
        Assert.Contains("Klick oben auf **Beheben**", Render(trim, "de", hasFix: true), StringComparison.Ordinal);
    }

    // ---------------- Common values ----------------

    private static HardwareProfile Pc(DriveEncryption encryption = DriveEncryption.Off, string edition = "Professional", string board = "ASUSTeK COMPUTER INC.",
        string manufacturer = "ASUS", string model = "System Product Name", string family = "", bool laptop = false) => new()
    {
        Os = TestData.Os() with { Edition = edition },
        Firmware = TestData.Firmware(board) with { SystemDriveEncryption = encryption },
        System = new SystemInfo(manufacturer, model, laptop ? [10] : [3], laptop, laptop, false) { Family = family },
        Memory = new MemoryInfo(32L << 30, [new MemoryModule(16L << 30, 4800, 4800, "KF556C36-16", "Kingston", "DIMM_A2", "BANK 0", 34, 8), new MemoryModule(16L << 30, 4800, 4800, "KF556C36-16", "Kingston", "DIMM_B2", "BANK 1", 34, 8)]),
        Cpu = TestData.Cpu13700K(),
    };

    /// <summary>The engine puts the common values under every result, a check that throws included; the check's own ones win.</summary>
    [Fact]
    public void EveryResultCarriesTheCommonValues()
    {
        var results = FindingEngine.Evaluate(Pc(), [new XmpCheck(), new Broken()], C);
        Assert.All(results, f => Assert.Equal("ASUSTeK COMPUTER INC. ROG STRIX Z390-F GAMING", f.Params[CommonParams.Board]));
        Assert.Equal("5600", results.Single(f => f.Id == XmpCheck.Id).Params["rated"]);
        Assert.All(results, f => Assert.All(CommonParams.Names, name => Assert.True(f.Params.ContainsKey(name), name)));
        var merged = CommonParams.Under(new Dictionary<string, string> { ["a"] = "common", ["b"] = "common" }, new Dictionary<string, string> { ["a"] = "own", ["b"] = "", ["c"] = "" });
        Assert.Equal(("own", "common", ""), (merged["a"], merged["b"], merged["c"]));
    }

    private sealed class Broken : IFindingCheck
    {
        public IReadOnlyList<string> DocIds => ["F13.lowRam"];
        public IEnumerable<Finding> Evaluate(HardwareProfile profile, CatalogData catalog) => throw new InvalidOperationException("test");
    }

    [Theory]
    [InlineData(0, 0, DriveEncryption.Off)]
    [InlineData(1, 1, DriveEncryption.On)]
    [InlineData(1, 0, DriveEncryption.NotProtected)] // paused, or device encryption without a Microsoft account
    [InlineData(2, 0, DriveEncryption.NotProtected)] // encrypting
    [InlineData(5, 0, DriveEncryption.NotProtected)] // decryption stopped
    [InlineData(3, 1, DriveEncryption.On)]
    [InlineData(1, 2, DriveEncryption.Unknown)]      // locked
    [InlineData(0, null, DriveEncryption.Unknown)]
    [InlineData(null, 0, DriveEncryption.Unknown)]   // protection "off" alone does not say "not encrypted"
    [InlineData(9, 0, DriveEncryption.Unknown)]
    public void TheEncryptionStateNeedsBothValues(int? conversion, int? protection, DriveEncryption expected) =>
        Assert.Equal(expected, FirmwareProbe.Encryption(conversion, protection));

    /// <summary>
    /// Before a change in the BIOS: nothing about a key on a drive that is not encrypted, one clear step on an encrypted one,
    /// the careful one where it is not known. The Control Panel page only on editions that have it.
    /// </summary>
    [Theory]
    [InlineData("en", "Check your recovery key first", "Recovery key:", "Manage BitLocker")]
    [InlineData("de", "Prüfe zuerst deinen Wiederherstellungsschlüssel", "Wiederherstellungsschlüssel:", "BitLocker verwalten")]
    public void TheRecoveryKeyStepFollowsTheDrive(string lang, string clear, string careful, string page)
    {
        string Xmp(DriveEncryption state, string edition = "Professional") =>
            Render(FindingEngine.Evaluate(Pc(state, edition), [new XmpCheck()], C).Single(), lang);

        Assert.DoesNotContain("aka.ms/myrecoverykey", Xmp(DriveEncryption.Off), StringComparison.Ordinal);
        Assert.DoesNotContain("BitLocker ", Xmp(DriveEncryption.Off), StringComparison.Ordinal);
        foreach (var (state, text, other) in new[] { (DriveEncryption.On, clear, careful), (DriveEncryption.Unknown, careful, clear), (DriveEncryption.NotProtected, careful, clear) })
        {
            var md = Xmp(state);
            Assert.Contains(text, md, StringComparison.Ordinal);
            Assert.DoesNotContain($"**{other}", md, StringComparison.Ordinal);
            Assert.Contains("aka.ms/myrecoverykey", md, StringComparison.Ordinal);
            Assert.Contains(page, md, StringComparison.Ordinal);
            Assert.DoesNotContain(page, Xmp(state, "Core"), StringComparison.Ordinal);
            Assert.DoesNotContain(page, Xmp(state, "CoreSingleLanguage"), StringComparison.Ordinal);
            Assert.DoesNotContain("[$", md, StringComparison.Ordinal);
        }
        // A result that never went through the engine: the page warns, it does not stay silent.
        Assert.Contains(careful, Render(One(new XmpCheck(), Pc()), lang), StringComparison.Ordinal);
    }

    /// <summary>Every page that asks for a change in the BIOS in a numbered step has the recovery key step.</summary>
    [Fact]
    public void PagesWithABiosFixHaveTheRecoveryKeyStep()
    {
        var bios = C.Guide.Entries.Where(e => e.Who == FixPlace.Bios).Select(e => e.Id).Distinct();
        Assert.Empty(bios.SelectMany(id => DocStore.Languages.Where(lang => !DocStore.Get(id, lang)!.Raw.Contains("::: include recoveryKey", StringComparison.Ordinal)).Select(lang => $"{lang}/{id}")));
    }

    /// <summary>... and says what to do when the PC does not start afterwards, for this kind of PC only.</summary>
    [Fact]
    public void PagesWithABiosFixSayTheWayBack()
    {
        var bios = C.Guide.Entries.Where(e => e.Who == FixPlace.Bios).Select(e => e.Id).Distinct();
        Assert.Empty(bios.SelectMany(id => DocStore.Languages.Where(lang => !DocStore.Get(id, lang)!.Raw.Contains("::: include noStart", StringComparison.Ordinal)).Select(lang => $"{lang}/{id}")));

        var desktop = Render(FindingEngine.Evaluate(Pc(), [new XmpCheck()], C).Single());
        Assert.Contains("Clear CMOS", desktop, StringComparison.Ordinal);
        Assert.DoesNotContain("[$", desktop, StringComparison.Ordinal);
        var laptop = Render(FindingEngine.Evaluate(Pc(laptop: true, model: "ROG Strix G614JV", manufacturer: "ASUSTeK COMPUTER INC."), [new XmpCheck()], C).Single(), "de");
        Assert.DoesNotContain("Clear CMOS", laptop, StringComparison.Ordinal);
        Assert.Contains("Startet der Laptop danach nicht", laptop, StringComparison.Ordinal);
    }

    /// <summary>A setting in the BIOS is named with its place on this board; a ready-made PC has menus of its own.</summary>
    [Fact]
    public void ABiosSettingIsNamedWithItsPlaceOnThisBoard()
    {
        Finding Access(HardwareProfile p) => FindingEngine.Evaluate(p with { Firmware = p.Firmware! with { SecureBoot = TriState.No } }, [new GameAccessCheck()], C).Single();
        var path = CommonParams.Menu(Pc(), C, "secureBoot")!.Path;
        foreach (var (lang, board) in new[] { ("en", "On your ASUSTeK COMPUTER INC. ROG STRIX Z390-F GAMING: **" + path), ("de", "Auf deinem ASUSTeK COMPUTER INC. ROG STRIX Z390-F GAMING: **" + path) })
        {
            Assert.Contains(board, Render(Access(Pc()), lang), StringComparison.Ordinal);
            Assert.DoesNotContain(path, Render(Access(Pc(manufacturer: "Dell Inc.", model: "OptiPlex 5060")), lang), StringComparison.Ordinal);
        }
        // Restarting straight into the BIOS needs UEFI; without it the page names the key.
        Assert.Contains("**Restart into the BIOS**", Render(Access(Pc())), StringComparison.Ordinal);
        var old = Pc() with { Firmware = TestData.Firmware() with { IsUefi = false, SecureBoot = TriState.No } };
        Assert.DoesNotContain("Restart into the BIOS", Render(FindingEngine.Evaluate(old, [new GameAccessCheck()], C).Single()), StringComparison.Ordinal);
    }

    [Fact]
    public void ALaptopPageNamesTheMakersProgram()
    {
        var wear = new Finding { Id = "F30.batteryWear", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Params = new Dictionary<string, string>(CommonParams.For(Pc(laptop: true, model: "Crosshair A16 HX", manufacturer: "Micro-Star International Co., Ltd."), C)) };
        Assert.Contains("**MSI Center**", Render(wear), StringComparison.Ordinal);
        Assert.Contains("**MSI Center**", Render(wear, "de"), StringComparison.Ordinal);
        Assert.DoesNotContain("for your laptop:", Render(wear with { Params = new Dictionary<string, string>() }), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Samsung SSD 990 PRO 2TB", "Samsung Magician")]
    [InlineData("CT1000MX500SSD1", "Crucial Storage Executive")]
    [InlineData("KINGSTON SA400S37240G", "Kingston SSD Manager")]
    [InlineData("WD_BLACK SN770 2TB", "Sandisk Dashboard")]
    [InlineData("ST2000DM008-2FR102", null)]
    [InlineData("Samsung Portable T7", null)]
    public void ADriveIsCheckedWithTheProgramOfItsMaker(string drive, string? tool)
    {
        Assert.Equal(tool, C.SsdFirmware.ToolFor(drive)?.Tool);
        Assert.All(C.SsdFirmware.Tools, t => Assert.StartsWith("https://", t.ToolUrl, StringComparison.Ordinal));
    }

    [Theory]
    // Self-built: the board's maker, and ASUS has a page per board
    [InlineData("ASUSTeK COMPUTER INC.", "ASUS", "System Product Name", "", false, "Del or F2", "https://www.asus.com/supportonly/ROG%20STRIX%20Z390-F%20GAMING/helpdesk_bios/", "")]
    [InlineData("Micro-Star International Co., Ltd.", "Micro-Star International Co., Ltd.", "MS-7E06", "", false, "Del", "https://www.msi.com/support", "")]
    [InlineData("Gigabyte Technology Co., Ltd.", "Gigabyte Technology Co., Ltd.", "B650 AORUS ELITE", "", false, "Del", "https://www.gigabyte.com/Support/Consumer", "")]
    // Ready-made: the maker of the PC, not of the board; the program only on a laptop
    [InlineData("ASUSTeK COMPUTER INC.", "ASUSTeK COMPUTER INC.", "ROG Strix G614JV", "", true, "F2", "https://www.asus.com/support/", "Armoury Crate / MyASUS")]
    [InlineData("LENOVO", "LENOVO", "82L5", "Legion 7 16ACHg6", true, "F2", "", "Legion Space / Lenovo Vantage")]
    [InlineData("LENOVO", "LENOVO", "82L5", "IdeaPad 3 15ALC6", true, "", "", "Lenovo Vantage")]
    [InlineData("HP", "HP", "OMEN by HP Gaming Laptop 16-n0xxx", "", true, "F10", "https://support.hp.com/", "OMEN Gaming Hub")]
    [InlineData("HP", "HP", "HP EliteBook 8460p", "", true, "F10", "https://support.hp.com/", "")]
    [InlineData("Dell Inc.", "Dell Inc.", "OptiPlex 5060", "", false, "F2", "", "")]
    [InlineData("Micro-Star International Co., Ltd.", "Micro-Star International Co., Ltd.", "Crosshair A16 HX D8WGKG", "", true, "", "https://www.msi.com/support", "MSI Center")]
    [InlineData("Microsoft Corporation", "Microsoft Corporation", "Surface Laptop Studio", "", true, "", "https://support.microsoft.com/en-us/surface", "Surface")]
    [InlineData("Unknown maker", "Unknown maker", "Something", "", false, "", "", "")]
    public void MakersAreNamedFromTheirOwnManuals(string board, string manufacturer, string model, string family, bool laptop, string key, string support, string app)
    {
        var values = CommonParams.For(Pc(board: board, manufacturer: manufacturer, model: model, family: family, laptop: laptop), C);
        Assert.Equal((key, support, app), (Labels.Current.Value("en", values[CommonParams.BiosKey]), values[CommonParams.SupportUrl], values[CommonParams.LaptopApp]));
    }

    [Fact]
    public void AVirtualMachineHasNoMaker() =>
        Assert.Null(C.Systems.Find(new SystemInfo("Microsoft Corporation", "Virtual Machine", [3], false, false, true)));

    [Fact]
    public void TheBiosKeyIsNamedInThePagesLanguage()
    {
        var xmp = FindingEngine.Evaluate(Pc(), [new XmpCheck()], C).Single();
        Assert.Contains("pressing **Del or F2**", Render(xmp), StringComparison.Ordinal);
        Assert.Contains("**Entf oder F2**", Render(xmp, "de"), StringComparison.Ordinal);
    }

    [Fact]
    public void MakersValuesAreComplete()
    {
        var keys = C.Systems.Boards.Select(b => b.BiosKey).Concat(C.Systems.Systems.Select(s => s.BiosKey)).Where(k => k.StartsWith('@'));
        Assert.Empty(keys.SelectMany(Labels.ValueKeys).SelectMany(k => DocStore.Languages.Where(l => !Labels.Current.Has(l, k)).Select(l => $"{l} {k}")));
        Assert.All(C.Systems.Boards, b => Assert.Contains(b.Vendor, C.Bios.VendorAliases.Values));
        var links = C.Systems.Boards.SelectMany(b => new[] { b.SupportUrl, b.BoardUrl }.Concat(b.Sources)).Concat(C.Systems.Systems.SelectMany(s => s.Sources.Append(s.SupportUrl))).Where(u => u.Length > 0);
        Assert.All(links, u => Assert.StartsWith("https://", u, StringComparison.Ordinal));
        // A named key, page or program has a source.
        Assert.All(C.Systems.Systems, s => Assert.True(s.Sources.Count > 0 || s.BiosKey.Length + s.App.Length + s.SupportUrl.Length == 0, s.Id));
    }

    // ---------------- The lint for these rules ----------------

    private static List<string> Lint(string summary, string fix = "Do it.", string lang = "en") =>
        DocLint.CheckResultPage(DocStore.Parse("x", lang, $"# T\n\n## {DocHeadings.Summary(lang)}\n{summary}\n\n## {DocHeadings.FindingShown(lang)[1]}\n{fix}\n")).Select(i => i.Message).ToList();

    [Fact]
    public void TheLintKnowsTheRulesOfAResultPage()
    {
        Assert.Empty(Lint("::: status Problem\n{{x}} is slow.\n:::\n::: status Ok,Info,Unknown,Unsupported\nAll fine.\n:::"));
        Assert.Contains(Lint("Unread.", "Start Tunero as administrator."), m => m.Contains("runs as administrator already", StringComparison.Ordinal));
        Assert.Contains(Lint("Nicht lesbar.", "Starte den Scan erneut als Administrator.", "de"), m => m.Contains("runs as administrator already", StringComparison.Ordinal));
        Assert.Empty(Lint("Unread.", "::: if notElevated\nStart Tunero as administrator.\n:::\n::: ifnot notElevated\nScan again.\n:::"));
        Assert.Contains(Lint("Unread.", "Select {{disk}}."), m => m.Contains("'::: if disk'", StringComparison.Ordinal));
        Assert.Empty(Lint("Unread.", "Look for your {{board}}.\n::: if disk\nSelect {{disk}}.\n:::"));
        Assert.Contains(Lint("Fine.", "No action needed."), m => m.Contains("Nothing to do.", StringComparison.Ordinal));
        Assert.Contains(Lint("Checks that the PC is fast."), m => m.Contains("what the check is for", StringComparison.Ordinal));
        Assert.Contains(Lint("Prüft, ob der PC schnell ist.", lang: "de"), m => m.Contains("what the check is for", StringComparison.Ordinal));
        Assert.Contains(Lint("::: status Problem\nSlow.\n:::"), m => m.Contains("could not run", StringComparison.Ordinal));
        Assert.Contains(Lint("{{disk}} could not be read."), m => m.Contains("could not run", StringComparison.Ordinal));
        Assert.Contains(Lint("::: goal gaming\nGames are slow.\n:::"), m => m.Contains("a text for gaming and none here", StringComparison.Ordinal));
        Assert.Contains(Lint("Fine.\n::: goal office\nWork.\n:::"), m => m.Contains("unknown goal 'office'", StringComparison.Ordinal));
        Assert.Contains(Lint("Fine.", "Select **Fix** above."), m => m.Contains("::: if fix", StringComparison.Ordinal));
        Assert.Empty(Lint("Fine.", "::: if fix\nSelect **Fix** above.\n:::\nBy hand: ..."));
    }

    // ---------------- Game access ----------------

    private static HardwareProfile Access(Func<FirmwareInfo, FirmwareInfo> firmware, bool virtualization = true, params string[] antiCheats) => new()
    {
        Os = TestData.Os(),
        Firmware = firmware(TestData.Firmware() with { HvciRunning = true, BiosDate = new DateTime(2026, 2, 1) }) with { SystemDriveEncryption = DriveEncryption.On },
        Software = new SoftwareInfo(antiCheats.Select(id => new AntiCheatPresence(id, id, ["x"])).ToList(), [], []),
        Extras = new HardwareExtras { Virtualization = new VirtualizationInfo(false, true, virtualization) },
    };

    /// <summary>The result and what the reader can do about it in both languages; empty where the page has nothing to say.</summary>
    private static (Finding Finding, string En, string De) AccessPage(HardwareProfile p)
    {
        var f = FindingEngine.Evaluate(p, [new GameAccessCheck()], C).Single();
        AssertRenders(f);
        string Steps(string lang)
        {
            var heading = f.Status == FindingStatus.Problem ? DocHeadings.FindingShown(lang)[1] : DocHeadings.NoteShown[lang][0];
            var parts = Render(f, lang).Split("## " + heading);
            return parts.Length == 1 ? "" : parts[1].Split("\n## ")[0];
        }
        return (f, Steps("en"), Steps("de"));
    }

    [Fact]
    public void GameAccessShowsOnlyWhatIsMissing()
    {
        var (f, en, de) = AccessPage(Access(fw => fw with { SecureBoot = TriState.No }, antiCheats: "vanguard"));
        Assert.Equal(FindingStatus.Problem, f.Status);
        Assert.Contains("One thing is missing on this PC: **Secure Boot**. Leave everything else as it is.", en, StringComparison.Ordinal);
        Assert.Contains("Auf diesem PC fehlt nur eins: **Secure Boot**.", de, StringComparison.Ordinal);
        Assert.Contains("1. **Secure Boot:**", en, StringComparison.Ordinal);
        Assert.Contains("Check your recovery key first", en, StringComparison.Ordinal);
        foreach (var other in new[] { "**UEFI", "**TPM 2.0", "**Virtualization:**", "**Memory integrity and VBS:**", "mbr2gpt" })
            Assert.DoesNotContain(other, en, StringComparison.Ordinal);
    }

    /// <summary>Without an anti-cheat the missing part is known too, and on an MBR disk the backup comes before the command.</summary>
    [Fact]
    public void GameAccessOnALegacyInstallStartsWithTheBackup()
    {
        var (f, en, _) = AccessPage(Access(fw => fw with { IsUefi = false, SecureBoot = TriState.No, SystemDiskPartitionStyle = PartitionStyle.Mbr }));
        Assert.Equal((FindingStatus.Info, "baseline"), (f.Status, f.Variant));
        Assert.Contains("Missing on this PC: **UEFI boot, Secure Boot**", en, StringComparison.Ordinal);
        Assert.True(en.IndexOf("back up your files now", StringComparison.Ordinal) is >= 0 and var backup && backup < en.IndexOf("mbr2gpt", StringComparison.Ordinal));
        // Turning CSM off before the drive is converted would keep Windows from starting.
        Assert.InRange(en.IndexOf("disable **CSM**", StringComparison.Ordinal), en.IndexOf("mbr2gpt /convert", StringComparison.Ordinal), en.Length);
        Assert.Equal(FixRisk.Data, C.Guide.For(f)!.Risk);
    }

    /// <summary>Only asked for in some modes: said so, no BIOS step where virtualization is already on, and no recovery key for a switch in Windows.</summary>
    [Fact]
    public void MemoryIntegrityIsOnlyTurnedOnWhenAGameAsks()
    {
        var (f, en, _) = AccessPage(Access(fw => fw with { HvciRunning = false }, antiCheats: "vanguard"));
        Assert.Equal((FindingStatus.Info, "sometimes", "yes"), (f.Status, f.Variant, f.Params["windowsOnly"]));
        Assert.Contains("Turn this on only if a game asks for it: **memory integrity**.", en, StringComparison.Ordinal);
        Assert.DoesNotContain("**Virtualization:**", en, StringComparison.Ordinal);
        Assert.DoesNotContain("recovery key", en, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FixPlace.Windows, C.Guide.For(f)!.Who);

        var (off, withBios, _) = AccessPage(Access(fw => fw with { HvciRunning = false }, virtualization: false, antiCheats: "vanguard"));
        Assert.Contains("**Virtualization:**", withBios, StringComparison.Ordinal);
        Assert.Equal(FixPlace.Bios, C.Guide.For(off)!.Who);
    }

    [Fact]
    public void AnUnreadPartIsToBeLookedAtNotChanged()
    {
        var (f, en, de) = AccessPage(Access(fw => fw with { TpmReady = TriState.No }, antiCheats: "faceit"));
        Assert.Equal((FindingStatus.Unknown, "yes"), (f.Status, f.Params["unread_tpm2"]));
        Assert.Contains("Windows did not tell us the state of: **TPM 2.0**", en, StringComparison.Ordinal);
        Assert.Contains("**TPM 2.0 (could not be read):**", en, StringComparison.Ordinal);
        Assert.Contains("**TPM 2.0 (nicht lesbar):**", de, StringComparison.Ordinal);
        Assert.DoesNotContain("**Secure Boot", en, StringComparison.Ordinal);
    }

    /// <summary>A BIOS update is the fix for a board Vanguard may block: the recovery key comes with it, and nothing is to be turned on.</summary>
    [Fact]
    public void AnOldBoardBiosBringsTheRecoveryKeyStep()
    {
        var (f, en, de) = AccessPage(Access(fw => fw with { BiosDate = new DateTime(2025, 6, 1) }, antiCheats: "vanguard"));
        Assert.Equal((FindingStatus.Info, "boardFirmware"), (f.Status, f.Variant));
        Assert.Contains("**Board BIOS:**", en, StringComparison.Ordinal);
        Assert.Contains("**Check your recovery key first.**", en, StringComparison.Ordinal);
        Assert.DoesNotContain("BitLocker step below", en, StringComparison.Ordinal);
        Assert.DoesNotContain("BitLocker-Schritt unten", de, StringComparison.Ordinal);
        Assert.DoesNotContain("Missing on this PC", en, StringComparison.Ordinal);
    }

    /// <summary>Everything is on: nothing to do, and no list of things to turn on.</summary>
    [Fact]
    public void PassedGameAccessAsksForNothing()
    {
        var (f, en, _) = AccessPage(Access(fw => fw, antiCheats: "vanguard"));
        Assert.Equal(FindingStatus.Ok, f.Status);
        Assert.Contains("Nothing to do.", en, StringComparison.Ordinal);
        Assert.DoesNotContain("1. **", en, StringComparison.Ordinal);
    }

    // ---------------- Score and order ----------------

    private static Finding Problem(string id, int? impact, params string[] effects) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = FindingStatus.Problem, Impact = impact, Effects = effects };

    /// <summary>The parts add up to the score; what is only about stability or only a prerequisite is no part of it.</summary>
    [Fact]
    public void TheScoreIsTheSumOfItsParts()
    {
        Finding[] all =
        [
            Problem("F12.gamesOnHdd", 3, Effect.Stutter), Problem("F1.refresh", 5, Effect.Fps, Effect.Latency), Problem("A.unexpectedRestarts", 3, Effect.Stability),
            Problem("F28.diskHealth", 2, Effect.Stability), Problem("A.virtualization", 3, Effect.Prerequisite), Problem("F17.lowDiskSpace", 2, Effect.Stability, Effect.Stutter),
            Problem("F30.batteryWear", 0), Problem("G.access", null, Effect.Prerequisite),
        ];
        Assert.Equal([("F1.refresh", 20), ("F12.gamesOnHdd", 7), ("F17.lowDiskSpace", 3)], ReadinessScore.Parts(all).Select(p => (p.Finding.Id, p.Points)));
        Assert.Equal(70, ReadinessScore.Compute(all));
        Assert.Equal(0, ReadinessScore.Compute(Enumerable.Repeat(Problem("F1.refresh", 5, Effect.Fps), 7)));
    }

    /// <summary>In an office profile an unexpected shutdown is what the profile is about: there it counts.</summary>
    [Fact]
    public void StabilityCountsOutsideTheGamingProfiles()
    {
        Finding[] crash = [Problem("A.unexpectedRestarts", 3, Effect.Stability)];
        Assert.Equal(100, ReadinessScore.Compute(Profiles.ProfileView.Findings(C.Profiles.Default, crash)));
        Assert.Equal(93, ReadinessScore.Compute(Profiles.ProfileView.Findings(C.Profiles.Get("office"), crash)));
    }

    [Fact]
    public void WhatCouldNotBeReadComesAfterTheNotes()
    {
        Finding F(FindingStatus s) => new() { Id = s.ToString(), Kind = FindingKind.Finding, Status = s, Impact = s == FindingStatus.Unknown ? 5 : 1 };
        Assert.Equal(["Problem", "Info", "Unknown", "Unsupported", "Ok"],
            FindingEngine.Sort([F(FindingStatus.Ok), F(FindingStatus.Unknown), F(FindingStatus.Unsupported), F(FindingStatus.Info), F(FindingStatus.Problem)]).Select(f => f.Id));
    }
}
