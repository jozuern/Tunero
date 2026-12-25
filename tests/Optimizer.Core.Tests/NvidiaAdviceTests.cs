using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;
using Optimizer.Core.Tweaks;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>
/// V-Sync, G-SYNC and the frame limit tell one story across F7 and F20, the DLSS model check, and the driver profile of a
/// single game. Mocked profiles and the fake driver only.
/// </summary>
public class NvidiaAdviceTests
{
    private const string D1 = @"\\.\DISPLAY1";
    private const string Game = @"D:\Games\Shooter\bin\shooter.exe";

    private static readonly NvidiaVrr OnTheDesktop = new(false, true, false, true), NoSign = new(false, true, false, false), Zeros = new(false, false, false, false);

    private static readonly ApplyOptions Apply = new() { ContinueWithoutRestorePoint = true };

    private static Facts Facts() => new Facts().Set("os.build", 26300).Set("elevated", true).Set("gpu.hasNvidia", true).Set("gpu.hasDiscrete", true);

    private static NvidiaInfo Driver(uint? mode = 1, uint? vsync = null, uint? limit = null, NvidiaVrr? vrr = null) =>
        new("621.47", limit, vsync, null, null, mode, new Dictionary<string, NvidiaVrr> { [D1] = vrr ?? OnTheDesktop }) { GsyncSetByUser = mode is not null };

    private static HardwareProfile Pc(NvidiaInfo driver, bool looksVrr = true) => new()
    {
        Os = TestData.Os(), Firmware = TestData.Firmware(),
        Gpus = [TestData.Gpu("NVIDIA GeForce RTX 3080", Vendor.Nvidia, 256L << 20)],
        Displays =
        [
            TestData.Display("Monitor", 144, 144) with
            {
                GdiName = D1, IsPrimary = true,
                Edid = new EdidInfo("AOC", 1, "Monitor", 48, looksVrr ? 144 : 61, 2560, 1440, 144) { ContinuousFrequency = looksVrr },
            },
        ],
        Extras = new HardwareExtras { Nvidia = driver },
    };

    private static Finding Global(NvidiaInfo driver) => One(new NvidiaGlobalCheck(), Pc(driver));

    private static Finding Display(NvidiaInfo driver) => One(new VrrCheck(), Pc(driver));

    // ---------------- G-SYNC state ----------------

    [Fact]
    public void ASettingSomebodyTurnedOnIsNotInEffectWhereTheDisplayShowsNoSign()
    {
        Assert.Equal(GsyncState.NotInEffect, Driver(vrr: NoSign).Gsync(D1));
        // The driver's own value says nothing about the second switch of this monitor.
        Assert.Equal(GsyncState.Unknown, (Driver(vrr: NoSign) with { GsyncSetByUser = false }).Gsync(D1));
        Assert.Equal(GsyncState.Unknown, Driver(mode: null, vrr: NoSign).Gsync(D1));
        var f = Display(Driver(vrr: NoSign));
        Assert.Equal((FindingStatus.Info, "notInEffect"), (f.Status, f.Variant));
        AssertRenders(f);
    }

    [Fact]
    public void AdaptiveSyncDisabledForTheMonitorIsANoteUnlessGsyncIsOffAnyway()
    {
        var disabled = OnTheDesktop with { AdaptiveSyncDisabled = true };
        Assert.Equal(GsyncState.OffForMonitor, Driver(vrr: disabled).Gsync(D1));
        Assert.Equal(GsyncState.Off, Driver(mode: 0, vrr: disabled).Gsync(D1));
        var f = Display(Driver(vrr: disabled));
        Assert.Equal((FindingStatus.Info, "offForMonitor"), (f.Status, f.Variant));
        AssertRenders(f);
    }

    /// <summary>NVAPI answers 0 for every bit of a sleeping display (read that way on a real PC): unknown, not "cannot do it".</summary>
    [Fact]
    public void AllZerosWhileTheScreensAreOffAreUnknown()
    {
        var asleep = Driver(vrr: Zeros) with { ScreensOff = true };
        Assert.Equal(GsyncState.NotPossible, Driver(vrr: Zeros).Gsync(D1));
        Assert.Equal(GsyncState.Unknown, asleep.Gsync(D1));
        Assert.Equal(GsyncState.On, (Driver() with { ScreensOff = true }).Gsync(D1)); // a display that did answer
        var f = Display(asleep);
        Assert.Equal((FindingStatus.Unknown, "asleep"), (f.Status, f.Variant));
        AssertRenders(f);
        // Nor does it turn forced V-Sync into "V-Sync without G-SYNC".
        Assert.Equal(FindingStatus.Ok, Global(asleep with { VSyncMode = Nvapi.VSyncForceOn }).Status);
    }

    [Fact]
    public void AnOffTheDriversTwoSettingsDoNotAgreeOnIsNotReportedAsOff()
    {
        Assert.Equal(GsyncState.Off, (Driver(mode: 0) with { GsyncRequestState = 0 }).Gsync(D1));
        Assert.Equal(GsyncState.Unknown, (Driver(mode: 0) with { GsyncRequestState = 1 }).Gsync(D1));
    }

    [Theory]
    [InlineData(1u, "yes", "")]
    [InlineData(null, "yes", "")]
    [InlineData(2u, "", "yes")]
    public void OnSaysWhetherWindowedGamesAreIncluded(uint? mode, string fullScreenOnly, string windowed)
    {
        var f = Display(Driver(mode, vsync: Nvapi.VSyncForceOn, limit: 141));
        Assert.Equal((FindingStatus.Ok, "on", fullScreenOnly, windowed), (f.Status, f.Variant, f.Params["fullScreenOnly"], f.Params["windowed"]));
        Assert.Contains(f.Facts, x => x.LabelKey == "fact.gsyncMode");
        AssertRenders(f);
        foreach (var lang in DocStore.Languages) Assert.DoesNotContain("\n\n", DocStore.Summary(DocStore.Get(f.Id, lang)!, f).ReplaceLineEndings("\n"));
    }

    // ---------------- one story ----------------

    public static TheoryData<string, uint?, uint?, uint?, bool, bool> Setups()
    {
        var data = new TheoryData<string, uint?, uint?, uint?, bool, bool>();
        foreach (var (name, mode, sign, disabled) in new (string, uint?, bool, bool)[] { ("on", 1, true, false), ("off", 0, true, false), ("unsure", null, false, false), ("notInEffect", 1, false, false), ("offForMonitor", 1, true, true) })
            foreach (var vsync in new uint?[] { null, Nvapi.VSyncForceOn, Nvapi.VSyncForceOff })
                foreach (var limit in new uint?[] { null, 60, 141, 200 })
                    data.Add(name, mode, vsync, limit, sign, disabled);
        return data;
    }

    /// <summary>
    /// In every combination: V-Sync gets advice from one of the two checks only, "nothing to do" never stands beside a note
    /// about the same setup, and what a page tells the user to keep is not what the other one tells them to change.
    /// </summary>
    [Theory]
    [MemberData(nameof(Setups))]
    public void TheTwoChecksNeverContradictEachOther(string name, uint? mode, uint? vsync, uint? limit, bool sign, bool disabled)
    {
        var driver = Driver(mode, vsync, limit, (sign ? OnTheDesktop : NoSign) with { AdaptiveSyncDisabled = disabled });
        var (global, display) = (Global(driver), Display(driver));
        Assert.Equal(name, display.Variant);
        AssertRenders(global);
        AssertRenders(display);
        Assert.NotEqual("vsync", global.Variant); // this display can do G-SYNC: V-Sync is the display's subject
        if (name != "on") Assert.True(global.Status is FindingStatus.Ok or FindingStatus.Problem, "only a low limit is left for F7");
        Assert.Equal(global.Variant == "gsyncSetup", display.Params["setupMissing"] == "yes");
        Assert.Equal(vsync == Nvapi.VSyncForceOn, display.Params["vsyncOn"] == "yes");
        var english = DocStore.RenderFinding(DocStore.Get(global.Id, "en")!, global, Labels.Current);
        if (display.Params["vsyncOn"] == "yes") Assert.DoesNotContain("Use the 3D application setting**", english);
        // A limit the display's page calls fitting is never one the global check removes.
        if (display.Params["capOk"] == "yes" && limit == 141) Assert.NotEqual(FindingStatus.Problem, global.Status);
    }

    /// <summary>
    /// The limit is one value for all displays. With a faster one that runs G-SYNC already, the page of a slower one must not
    /// ask for its own limit there: it would cap the main display, and the next scan would call that a problem.
    /// </summary>
    [Fact]
    public void ASlowerDisplayGetsItsLimitPerGameNotForAll()
    {
        var driver = Driver(1, Nvapi.VSyncForceOn, 141, OnTheDesktop);
        driver = driver with { Vrr = new Dictionary<string, NvidiaVrr>(driver.Vrr) { [@"\\.\DISPLAY2"] = NoSign } };
        var profile = Pc(driver);
        profile = profile with { Displays = [.. profile.Displays!, TestData.Display("Slow", 75, 75) with { GdiName = @"\\.\DISPLAY2", Edid = profile.Displays![0].Edid }] };
        var slow = new VrrCheck().Evaluate(profile, Catalog.CatalogData.Current).Single(f => f.InstanceKey == @"\\.\DISPLAY2");
        Assert.Equal(("", "72", FindingStatus.Info), (slow.Params["cap"], slow.Params["capPerGame"], slow.Status));
        AssertRenders(slow);
        var text = DocStore.RenderFinding(DocStore.Get(slow.Id, "en")!, slow, Labels.Current);
        Assert.Contains("here 72 FPS [1], in the game or in its own driver profile. Not for all games", text, StringComparison.Ordinal);
        Assert.DoesNotContain("it offers to set what is still missing", text, StringComparison.Ordinal);
        Assert.Equal(FindingStatus.Ok, new NvidiaGlobalCheck().Evaluate(profile, Catalog.CatalogData.Current).Single().Status);
    }

    /// <summary>
    /// The faster display counts while its G-SYNC is off too (its own page asks to turn it on), but not when it can do none or
    /// when both run at the same rate in slightly different timings.
    /// </summary>
    [Theory]
    [InlineData(144, false, "", "72")]
    [InlineData(144, true, "72", "")]
    [InlineData(75.02, false, "72", "")]
    public void OnlyAFasterDisplayThatCanUseGsyncSetsTheLimitForAll(double other, bool cannot, string cap, string perGame)
    {
        var driver = Driver(0);
        driver = driver with { Vrr = new Dictionary<string, NvidiaVrr> { [D1] = cannot ? Zeros : OnTheDesktop, [@"\\.\DISPLAY2"] = OnTheDesktop } };
        var pc = Pc(driver);
        var hz = new RefreshRate((uint)Math.Round(other * 1000), 1000);
        pc = pc with { Displays = [pc.Displays![0] with { CurrentRefresh = hz }, TestData.Display("Slow", 75, 75) with { GdiName = @"\\.\DISPLAY2", Edid = pc.Displays[0].Edid }] };
        var slow = new VrrCheck().Evaluate(pc, Catalog.CatalogData.Current).Single(f => f.InstanceKey == @"\\.\DISPLAY2");
        Assert.Equal((cap, perGame), (slow.Params["cap"], slow.Params["capPerGame"]));
        AssertRenders(slow);
    }

    /// <summary>A display below 60 Hz gets no limit, so no step may say "here  FPS".</summary>
    [Theory]
    [InlineData(Vendor.Nvidia)]
    [InlineData(Vendor.Amd)]
    public void ADisplayWithoutALimitShowsNoEmptyNumber(Vendor vendor)
    {
        var pc = Pc(Driver(0));
        pc = pc with { Displays = [TestData.Display("Slow", 50, 50) with { GdiName = D1, AdapterVendor = vendor, Edid = pc.Displays![0].Edid }] };
        var f = One(new VrrCheck(), pc);
        Assert.Equal("", f.Params["cap"]);
        foreach (var lang in DocStore.Languages)
        {
            var text = DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current);
            Assert.DoesNotContain("  FPS", text, StringComparison.Ordinal);
            Assert.DoesNotContain(" FPS here", text, StringComparison.Ordinal);
        }
    }

    /// <summary>Many 60 Hz displays run at 59.94 Hz: they are 60 Hz displays, and no step shows an empty number.</summary>
    [Theory]
    [InlineData(59.94, 56)]
    [InlineData(59.951, 56)]
    [InlineData(60.0, 57)]
    [InlineData(50.0, null)]
    public void TheLimitOfASixtyHertzDisplay(double hz, int? cap) => Assert.Equal(cap, GsyncAdvice.CapFor(hz));

    /// <summary>
    /// The user let Tunero remove a low limit, then turned G-SYNC on as the page says. The setup fix writes the same setting:
    /// under its own id the engine refuses it as a conflict. It joins the earlier change, and one undo restores the first limit.
    /// </summary>
    [Fact]
    public async Task TheGsyncSetupJoinsTheEarlierResetOfTheLimit()
    {
        using var fx = new EngineFixture();
        fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)] = 60;
        fx.Nvidia.Values[("global", Nvapi.SettingPreferredPState)] = Nvapi.PStatePreferMin;
        var reset = RuntimeFixes.NvidiaGlobalReset([Nvapi.SettingFrameRateLimiter, Nvapi.SettingPreferredPState]);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(reset, Facts(), Apply)).Outcome);

        var fix = RuntimeFixes.WithEarlierId(RuntimeFixes.NvidiaGsyncSetup(141), null, fx.Store.Exists, fx.Engine.Resolve);
        Assert.Equal((reset.Id, RuntimeFixes.NvidiaGsyncSetup(141).Docs), (fix.Id, fix.Docs));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(fix, Facts(), Apply)).Outcome);
        Assert.Equal((141u, Nvapi.VSyncForceOn), (fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)], fx.Nvidia.Values[("global", Nvapi.SettingVSyncMode)]));
        Assert.True(fx.Engine.Revert(fix).Success);
        Assert.Equal((60u, Nvapi.PStatePreferMin), (fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)], fx.Nvidia.Values[("global", Nvapi.SettingPreferredPState)]));
        Assert.False(fx.Nvidia.Values.ContainsKey(("global", Nvapi.SettingVSyncMode)));
        // The other way round: the reset of a low limit joins the setup that is in place.
        var setup = RuntimeFixes.NvidiaGsyncSetup(141);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(setup, Facts(), Apply)).Outcome);
        fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)] = 30;
        var back = RuntimeFixes.WithEarlierId(RuntimeFixes.NvidiaGlobalReset([Nvapi.SettingFrameRateLimiter], 141), null, fx.Store.Exists, fx.Engine.Resolve);
        Assert.Equal((setup.Id, 2), (back.Id, back.Actions.Count));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(back, Facts(), Apply)).Outcome);
        Assert.Equal((141u, Nvapi.VSyncForceOn), (fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)], fx.Nvidia.Values[("global", Nvapi.SettingVSyncMode)]));
        Assert.True(fx.Engine.Revert(back).Success);
        Assert.Equal(60u, fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)]);
        // A reset that touches none of its settings is a change of its own.
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(setup, Facts(), Apply)).Outcome);
        Assert.Equal(reset.Id, RuntimeFixes.WithEarlierId(RuntimeFixes.NvidiaGlobalReset([Nvapi.SettingPreferredPState]), null, fx.Store.Exists, fx.Engine.Resolve).Id);
        Assert.True(fx.Engine.Revert(setup).Success);
        // Without that change the fix keeps its own id.
        Assert.Equal("fix.nvidiaGsyncSetup", RuntimeFixes.WithEarlierId(RuntimeFixes.NvidiaGsyncSetup(141), null, fx.Store.Exists, fx.Engine.Resolve).Id);
    }

    /// <summary>
    /// Three fixes write the frame limit and join the first of them that was made. The user left that one turned back: none of
    /// them is offered any more, under whatever id the check names it. A reset without the limit is another change.
    /// </summary>
    [Fact]
    public async Task ALimitTheUserLeftIsNotOfferedAsPartOfAnotherFix()
    {
        using var fx = new EngineFixture();
        var session = new ChangeSession(fx.Engine, fx.RestorePoints, fx.ChangeLock);
        var cap = RuntimeFixes.NvidiaFrameCap(141);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(cap, Facts(), Apply)).Outcome);
        fx.Nvidia.Values.Remove(("global", Nvapi.SettingFrameRateLimiter));

        Finding Result(NvidiaInfo driver) =>
            new ScanService(CatalogData.Current, fx.Registry, fx.Bcd.CurrentValues, fx.Engine, today: () => SamplePcs.Today).Evaluate(Pc(driver)).Single(f => f.Id == NvidiaGlobalCheck.Id);
        IEnumerable<string> Offered(Finding f)
        {
            var plan = Recommendations.ForProfile(CatalogData.Current.Profiles.Default, [], [f], Facts(),
                left: fx.Store.All().Where(b => b.LeftAt is not null).Select(b => b.TweakId).ToHashSet()).Plan;
            return plan.Items.Concat(plan.Excluded).Select(i => i.Tweak.Id);
        }

        NvidiaInfo setup = Driver(), low = Driver(vsync: Nvapi.VSyncForceOn, limit: 30), power = Driver(vsync: Nvapi.VSyncForceOn, limit: 141) with { PowerMode = Nvapi.PStatePreferMin };
        // The note about V-Sync and the limit, and the problem of a low limit: both as part of the change that is there.
        Assert.Equal((FindingStatus.Info, cap.Id, 2), (Result(setup).Status, Result(setup).Fix!.Id, Result(setup).Fix!.Actions.Count));
        Assert.Equal((FindingStatus.Problem, cap.Id), (Result(low).Status, Result(low).Fix!.Id));
        Assert.Equal([cap.Id], Offered(Result(low)));
        await session.SetLeftAsync([cap.Id], left: true);
        Assert.Empty(Offered(Result(low)));
        Assert.Equal(["fix.nvidiaGlobal"], Offered(Result(power)));
    }

    [Fact]
    public async Task GsyncWithoutVsyncAndLimitGetsBothInOneFixThatIsUndoneTogether()
    {
        var f = Global(Driver());
        Assert.Equal((FindingStatus.Info, "gsyncSetup", 2, "yes", "141"), (f.Status, f.Variant, f.Impact, f.Params["needsVsync"], f.Params["capTarget"]));
        Assert.Equal([Effect.Latency], f.Effects);
        Assert.True(f.Fix!.Preview);
        Assert.False(f.Fix.IsBatchSafe); // the lowest delay with tearing is a choice too: never applied by itself

        using var fx = new EngineFixture();
        fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)] = 240;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(f.Fix, Facts(), Apply)).Outcome);
        Assert.Equal((Nvapi.VSyncForceOn, 141u), (fx.Nvidia.Values[("global", Nvapi.SettingVSyncMode)], fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)]));
        // The values it wrote are the setup the check asks for.
        Assert.Equal(FindingStatus.Ok, Global(Driver(vsync: Nvapi.VSyncForceOn, limit: 141)).Status);

        Assert.True(fx.Engine.Revert(f.Fix).Success);
        Assert.Equal(240u, fx.Nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)]);
        Assert.False(fx.Nvidia.Values.ContainsKey(("global", Nvapi.SettingVSyncMode)));

        // V-Sync forced off or a limit that fits: a finished setup.
        Assert.Equal(FindingStatus.Ok, Global(Driver(vsync: Nvapi.VSyncForceOff)).Status);
        Assert.Equal(FindingStatus.Ok, Global(Driver(limit: 138)).Status);
    }

    /// <summary>
    /// Right after Tunero's own fix the page said "no setting that limits games", above the line "Global frame rate limit:
    /// 141 FPS". A limit is named, and called right only where G-SYNC makes it so.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void AFinishedSetupNamesItsLimit(string lang)
    {
        string Summary(NvidiaInfo driver)
        {
            var f = Global(driver);
            Assert.Equal(FindingStatus.Ok, f.Status);
            return DocStore.Summary(DocStore.Get(f.Id, lang)!, f);
        }
        foreach (var driver in new[] { Driver(vsync: Nvapi.VSyncForceOn, limit: 141), Driver(limit: 138), Driver(vsync: Nvapi.VSyncForceOff, limit: 141) })
        {
            Assert.Contains($"{driver.FrameRateLimit} FPS", Summary(driver), StringComparison.Ordinal);
            Assert.Contains("G-SYNC", Summary(driver), StringComparison.Ordinal);
        }
        foreach (var driver in new[] { Driver(mode: 0, limit: 141), Driver(vsync: Nvapi.VSyncForceOff, limit: 200) })
        {
            Assert.Contains($"{driver.FrameRateLimit} FPS", Summary(driver), StringComparison.Ordinal);
            Assert.DoesNotContain("G-SYNC", Summary(driver), StringComparison.Ordinal);
        }
        Assert.DoesNotContain("FPS", Summary(Driver(vsync: Nvapi.VSyncForceOff)), StringComparison.Ordinal);
    }

    [Fact]
    public void VsyncIsNotJudgedWithoutTheDisplays()
    {
        // A Remote Desktop session: no displays, so nobody knows whether G-SYNC is on.
        var f = One(new NvidiaGlobalCheck(), Pc(Driver(vsync: Nvapi.VSyncForceOn)) with { Displays = null });
        Assert.Equal((FindingStatus.Ok, "yes"), (f.Status, f.Params["vsyncOpen"]));
    }

    [Fact]
    public void TheVrrPageNoLongerPromisesWhatNvidiaDoesNot()
    {
        var f = Display(Driver(mode: 0));
        Assert.Equal((FindingStatus.Problem, "off"), (f.Status, f.Variant));
        foreach (var (lang, promise, flicker) in new[] { ("en", "prevents tearing", "flickers"), ("de", "verhindert Tearing", "Flackert") })
        {
            var page = DocStore.Get(f.Id, lang)!;
            Assert.DoesNotContain(promise, DocStore.Summary(page, f));
            Assert.Contains(flicker, DocStore.RenderFinding(page, f, Labels.Current));
        }
    }

    // ---------------- titles per result ----------------

    [Fact]
    public void APageCanHaveOtherTitlesForSomeResults()
    {
        var page = DocStore.Parse("x", "en", "# {{who}} is slow\n::: variant a\n# {{who}} is fine\n:::\n\n## Summary\ntext\n");
        Finding F(string? variant) => new() { Id = "x", Kind = FindingKind.Finding, Status = FindingStatus.Info, Variant = variant, Params = new Dictionary<string, string> { ["who"] = "It" } };
        Assert.Equal("{{who}} is slow", page.Title);
        Assert.Equal("It is slow", DocStore.Title(page, F(null)));
        Assert.Equal("It is fine", DocStore.Title(page, F("a")));
        Assert.Single(page.Sections);
        Assert.Contains(DocLint.Check(DocStore.Parse("x", "en", "# T\nlost text\n\n## Summary\ntext\n"), [], []), i => i.Message.Contains("lost text"));
    }

    // ---------------- F32 ----------------

    private static HardwareProfile Dlss(string card, params DlssOverride[] overrides) =>
        Pc(Driver() with { DlssOverrides = overrides }) with { Gpus = [TestData.Gpu(card, Vendor.Nvidia, null)] };

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3090", Nvapi.DlssPresetM, true)]
    [InlineData("NVIDIA GeForce RTX 2060 SUPER", Nvapi.DlssPresetL, true)]
    [InlineData("NVIDIA GeForce RTX 3050 Laptop GPU", Nvapi.DlssPresetLatest, true)]
    [InlineData("NVIDIA GeForce RTX 3090", Nvapi.DlssPresetK, false)]
    [InlineData("NVIDIA GeForce RTX 4070", Nvapi.DlssPresetM, false)]
    [InlineData("NVIDIA GeForce RTX 5080", Nvapi.DlssPresetLatest, false)]
    public void TheNewDlssModelIsANoteOnCardsThatLackItsNumberFormat(string card, uint preset, bool note)
    {
        var f = One(new DlssModelCheck(), Dlss(card, new DlssOverride("global", null, preset)));
        Assert.Equal((note ? FindingStatus.Info : FindingStatus.Ok, note), (f.Status, f.Fix is not null));
        AssertRenders(f);
    }

    [Fact]
    public async Task TheDlssFixWritesModelKOnlyWhereANewerOneIsForced()
    {
        const string other = @"D:\Games\Other\other.exe";
        var f = One(new DlssModelCheck(), Dlss("NVIDIA GeForce RTX 3080", new("global", null, Nvapi.DlssPresetM), new(Game, "Shooter", Nvapi.DlssPresetLatest), new(other, "Other", 5)));
        Assert.True(f.Fix!.Preview);
        using var fx = new EngineFixture();
        fx.Nvidia.Values[("global", Nvapi.SettingDlssPreset)] = Nvapi.DlssPresetM;
        fx.Nvidia.Values[(Game, Nvapi.SettingDlssPreset)] = Nvapi.DlssPresetLatest;
        fx.Nvidia.Values[(other, Nvapi.SettingDlssPreset)] = 5;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(f.Fix, Facts(), Apply)).Outcome);
        Assert.Equal([Nvapi.DlssPresetK, Nvapi.DlssPresetK, 5u], new[] { "global", Game, other }.Select(p => fx.Nvidia.Values[(p, Nvapi.SettingDlssPreset)]));
        Assert.True(fx.Engine.Revert(f.Fix).Success);
        Assert.Equal([Nvapi.DlssPresetM, Nvapi.DlssPresetLatest, 5u], new[] { "global", Game, other }.Select(p => fx.Nvidia.Values[(p, Nvapi.SettingDlssPreset)]));
    }

    [Fact]
    public void NoDlssResultWithoutADlssCardAndUnknownWhenTheDriverDidNotAnswer()
    {
        Assert.Empty(new DlssModelCheck().Evaluate(Dlss("NVIDIA GeForce GTX 1660 SUPER"), Catalog.CatalogData.Current));
        var unread = One(new DlssModelCheck(), Pc(Driver()));
        Assert.Equal(FindingStatus.Unknown, unread.Status);
        AssertRenders(unread);
        Assert.Equal(["K", "M", "@dlssLatest", "@off", "0x20"], new uint[] { 11, 13, 0xFFFFFF, 0, 32 }.Select(NvidiaValues.DlssPreset));
    }

    // ---------------- driver profile of one game ----------------

    private static readonly InstalledGame Shooter = new("Shooter", "Steam", @"D:\Games\Shooter", Game);

    private static Dictionary<uint, uint?> Values(GameProfileChoice choice, bool gsync, bool? reflex) =>
        NvidiaGameProfile.ForChoice(choice, new GameDisplay(144, gsync), reflex).ToDictionary(v => v.SettingId, v => v.Value);

    [Fact]
    public void ChoicesFollowTheMonitorAndReflex()
    {
        Assert.Equal(new() { [Nvapi.SettingVSyncMode] = Nvapi.VSyncForceOn, [Nvapi.SettingFrameRateLimiter] = 141 }, Values(GameProfileChoice.NoTearing, gsync: true, reflex: null));
        // Reflex limits itself with G-SYNC and V-Sync; without G-SYNC a limit below the refresh rate only makes V-Sync repeat pictures.
        Assert.Equal(new() { [Nvapi.SettingVSyncMode] = Nvapi.VSyncForceOn }, Values(GameProfileChoice.NoTearing, gsync: true, reflex: true));
        Assert.Equal(new() { [Nvapi.SettingVSyncMode] = Nvapi.VSyncForceOn }, Values(GameProfileChoice.NoTearing, gsync: false, reflex: false));
        Assert.Equal(new() { [Nvapi.SettingVSyncMode] = Nvapi.VSyncForceOff, [Nvapi.SettingFrameRateLimiter] = 0 }, Values(GameProfileChoice.LowestDelay, gsync: true, reflex: true));
        Assert.Equal(1u, Values(GameProfileChoice.LowestDelay, gsync: true, reflex: false)[Nvapi.SettingPreRenderLimit]);
        Assert.Equal(new GameDisplay(144, true), GameDisplay.Of(Pc(Driver())));
        Assert.Equal(new GameDisplay(0, false), GameDisplay.Of(Pc(Driver()) with { Displays = null }));
        // An unknown refresh rate gives no limit instead of a wrong one.
        Assert.Single(NvidiaGameProfile.ForChoice(GameProfileChoice.NoTearing, new GameDisplay(0, true), false));
    }

    [Fact]
    public void TheReaderSaysWhereEachValueComesFrom()
    {
        var nvidia = new FakeNvidia();
        nvidia.Values[("global", Nvapi.SettingFrameRateLimiter)] = 138;
        nvidia.Values[(Game, Nvapi.SettingVSyncMode)] = Nvapi.VSyncForceOff;
        var states = NvidiaGameProfile.Read(nvidia, Game).ToDictionary(s => s.SettingId);
        Assert.Equal(NvidiaGameProfile.Settings.Order(), states.Keys.Order());
        Assert.Equal(("@off", "@driverSource.Game", true), (states[Nvapi.SettingVSyncMode].Value, states[Nvapi.SettingVSyncMode].Source, states[Nvapi.SettingVSyncMode].IsOwn));
        Assert.Equal(("138 FPS", "@driverSource.Global", false), (states[Nvapi.SettingFrameRateLimiter].Value, states[Nvapi.SettingFrameRateLimiter].Source, states[Nvapi.SettingFrameRateLimiter].IsOwn));
        Assert.Equal(("@nvPowerNormal", "@driverSource.DriverDefault"), (states[Nvapi.SettingPreferredPState].Value, states[Nvapi.SettingPreferredPState].Source));
        foreach (var lang in DocStore.Languages)
        foreach (var s in states.Values)
        {
            Assert.True(Labels.Current.Has(lang, s.NameKey), s.NameKey);
            foreach (var key in Labels.ValueKeys(s.Value).Concat(Labels.ValueKeys(s.Source))) Assert.True(Labels.Current.Has(lang, key), key);
        }
        foreach (var source in Enum.GetValues<DriverValueSource>()) Assert.True(Labels.Current.Has("de", $"value.driverSource.{source}"));
        nvidia.Available = false;
        Assert.All(NvidiaGameProfile.Read(nvidia, Game), s => Assert.Equal(("@unknown", false), (s.Value, s.IsOwn)));
    }

    [Fact]
    public async Task SwitchingTheChoiceLeavesNothingOfTheOldOneAndUndoRestoresTheProfile()
    {
        using var fx = new EngineFixture();
        fx.Nvidia.Values[(Game, Nvapi.SettingFrameRateLimiter)] = 60; // the player's own limit
        fx.Nvidia.Values[(Game, Nvapi.SettingPreRenderLimit)] = 2;
        var before = new Dictionary<(string, uint), uint>(fx.Nvidia.Values);
        var display = new GameDisplay(144, true);

        var delay = NvidiaGameProfile.Build(Shooter, [Game], NvidiaGameProfile.ForChoice(GameProfileChoice.LowestDelay, display, null));
        Assert.True(delay.Preview);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delay, Facts(), Apply)).Outcome);
        Assert.Equal(GameProfileChoice.LowestDelay, NvidiaGameProfile.Matching(NvidiaGameProfile.Read(fx.Nvidia, Game), display, null));

        // "No tearing" says nothing about pre-rendered frames: the value the first choice wrote goes back to the player's own.
        var picture = NvidiaGameProfile.Build(Shooter, [Game], NvidiaGameProfile.ForChoice(GameProfileChoice.NoTearing, display, null), fx.Engine.Store.Get(delay.Id));
        Assert.Equal(delay.Id, picture.Id);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(picture, Facts(), Apply)).Outcome);
        Assert.Equal(2u, fx.Nvidia.Values[(Game, Nvapi.SettingPreRenderLimit)]);
        Assert.Equal(141u, fx.Nvidia.Values[(Game, Nvapi.SettingFrameRateLimiter)]);
        Assert.Equal(GameProfileChoice.NoTearing, NvidiaGameProfile.Matching(NvidiaGameProfile.Read(fx.Nvidia, Game), display, null));

        Assert.True(fx.Engine.Revert(fx.Engine.Resolve(picture.Id)!).Success);
        Assert.Equal(before, fx.Nvidia.Values);
        Assert.Null(NvidiaGameProfile.Matching(NvidiaGameProfile.Read(fx.Nvidia, Game), display, null));
    }

    [Fact]
    public void TwoCopiesOfOneProgramShareItsProfileAndOtherSettingsAreRefused()
    {
        // The driver finds a profile by the file name: writing it twice would record the first write as the second original.
        var values = NvidiaGameProfile.ForChoice(GameProfileChoice.NoTearing, new GameDisplay(144, true), false);
        var t = NvidiaGameProfile.Build(Shooter, [@"D:\Games\Shooter\multi\Siege.exe", @"D:\Games\Shooter\siege.exe", @"D:\Games\Shooter\siege_vk.exe"], values);
        Assert.Equal(4, t.Actions.Count);
        Assert.Throws<ArgumentException>(() => NvidiaGameProfile.Build(Shooter, [Game], [new(Nvapi.SettingVrrMode, 0)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => NvidiaGameProfile.Build(Shooter, [], values));
        Assert.All(DocStore.Languages, lang => Assert.All(t.Sources, s => Assert.Contains(s, DocStore.Get(t.DocId, lang)!.Raw)));
    }

    // ---------------- F31 with an anti-cheat ----------------

    private static HardwareProfile AntiCheat(bool hvci, params string[] ids) => Pc(Driver()) with
    {
        Firmware = TestData.Firmware() with { HvciRunning = hvci },
        Software = new SoftwareInfo([.. ids.Select(id => new AntiCheatPresence(id, id, ["x"]))], [], []),
    };

    [Theory]
    [InlineData("vanguard")]
    [InlineData("faceit")]
    public void MemoryIntegrityIsFineWhenAnInstalledAntiCheatCanAskForIt(string id)
    {
        var f = One(new MemoryIntegrityCheck(), AntiCheat(true, id, "eac"));
        Assert.Equal((FindingStatus.Ok, "antiCheat", id), (f.Status, f.Variant, f.Params["antiCheats"]));
        AssertRenders(f);
        foreach (var (lang, turnOff) in new[] { ("en", "turn it off and restart"), ("de", "aus und starte neu") })
        {
            var text = DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current);
            Assert.DoesNotContain(turnOff, text);
            Assert.DoesNotContain("6 %", text);
        }
        // Off: not a problem, but the page says who can ask for it.
        var off = One(new MemoryIntegrityCheck(), AntiCheat(false, id));
        Assert.Equal(FindingStatus.Ok, off.Status);
        Assert.Contains(id, DocStore.Summary(DocStore.Get(off.Id, "en")!, off));
    }

    [Fact]
    public void OtherAntiCheatsLeaveMemoryIntegrityANote() =>
        Assert.Equal((FindingStatus.Info, null), (One(new MemoryIntegrityCheck(), AntiCheat(true, "eac", "battleye")).Status, One(new MemoryIntegrityCheck(), AntiCheat(true, "eac")).Variant));

    // ---------------- game access ----------------

    [Fact]
    public void EveryAntiCheatHasARowTheInstalledOnesFirst()
    {
        var p = AntiCheat(false, "battleye") with { Firmware = TestData.Firmware() with { SecureBoot = TriState.No, DmaProtectionAvailable = false } };
        var f = One(new GameAccessCheck(), p);
        var rows = f.Facts.Where(x => x.LabelKey.StartsWith("fact.antiCheat.", StringComparison.Ordinal)).ToList();
        Assert.Equal(["battleye", "vanguard", "faceit", "javelin", "eac"], rows.Select(r => r.LabelKey["fact.antiCheat.".Length..]));
        string Row(string id, string lang) => Labels.Current.Value(lang, rows.Single(r => r.LabelKey.EndsWith(id, StringComparison.Ordinal)).Value);
        Assert.Equal("Ready", Row("battleye", "en"));
        Assert.Equal("Not ready, missing: Secure Boot, Windows does not report: IOMMU", Row("vanguard", "en"));
        Assert.Equal("Ready, can also ask for: Secure Boot", Row("javelin", "en"));
        Assert.Equal("Bereit, kann außerdem verlangen: Secure Boot, Speicherintegrität, Windows meldet nicht: IOMMU", Row("eac", "de"));
        AssertRenders(f);
    }

    [Fact]
    public void EveryAntiCheatInTheCatalogHasItsNameAsALabel()
    {
        foreach (var a in Catalog.CatalogData.Current.AntiCheat.AntiCheats)
        foreach (var lang in DocStore.Languages)
            Assert.Equal(a.Name, Labels.Current.Get(lang, $"fact.antiCheat.{a.Id}"));
        Assert.All(GameAccessCheck.Parts, part => Assert.True(Labels.Current.Has("de", $"value.part.{part}")));
    }

    [Theory]
    [InlineData("2.0.1", true)]
    [InlineData("2.1.0", false)]
    [InlineData("2.2.0.0", false)]
    [InlineData(null, false)]
    public void AnOldPawnIoBesideFaceitIsANote(string? version, bool note)
    {
        HardwareProfile With(params string[] ids)
        {
            var p = AntiCheat(true, ids);
            return p with { Extras = p.Extras! with { Programs = [new("PawnIO", version, "namazso", false)] } };
        }
        var f = One(new GameAccessCheck(), With("faceit"));
        Assert.Equal(note, f.Variant == "pawnIo");
        Assert.Equal(note ? FindingStatus.Info : FindingStatus.Ok, f.Status);
        AssertRenders(f);
        Assert.NotEqual("pawnIo", One(new GameAccessCheck(), With("vanguard")).Variant);
    }

    // ---------------- F10 ----------------

    [Fact]
    public void AnX3dProcessorNeedsGameModeGameBarAndAChipsetPackageThatKnowsIt()
    {
        const string packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        using var registry = new SandboxRegistry();
        void Package(string name) => registry.Open(Hive.User, $@"{packages}\{name}", writable: true, create: true)!.Dispose();
        var cpu = new CpuInfo("AMD Ryzen 9 9950X3D 16-Core Processor", Vendor.Amd, 26, 68, 0, 16, 32, 4300, "AM5", null, null, "test",
            [new CacheDomain(3, 96L << 20, 0, 0), new CacheDomain(3, 32L << 20, 0, 1)], new Dictionary<int, int> { [0] = 16 });
        HardwareProfile Pc(string chipset) => new()
        {
            Os = TestData.Os(), Cpu = cpu, Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 100, 5, 2, 10, true, false, false, null),
            Extras = new HardwareExtras { Programs = [new("AMD Chipset Software", chipset, "AMD", false)] },
        };
        Finding Check(string chipset = "7.01.08.129")
        {
            var f = One(new X3dCheck(registry), Pc(chipset));
            AssertRenders(f);
            return f;
        }
        string Fact(Finding f, string key) => f.Facts.Single(x => x.LabelKey == key).Value;

        // Nothing could be read: shown as unknown, never a problem.
        var unread = Check();
        Assert.Equal((FindingStatus.Ok, "@unknown", "@on"), (unread.Status, Fact(unread, "fact.gameBar"), Fact(unread, "fact.gameMode")));

        Package("Microsoft.WindowsStore_22500.1.0.0_x64__8wekyb3d8bbwe");
        Assert.Equal((FindingStatus.Problem, "gameBar", "@notFound"), (Check().Status, Check().Variant, Fact(Check(), "fact.gameBar")));
        Package("Microsoft.XboxGamingOverlay_5.721.10202.0_x64__8wekyb3d8bbwe");
        Assert.Equal((FindingStatus.Problem, "gameBar"), (Check().Status, Check().Variant));
        Package("Microsoft.XboxGamingOverlay_7.326.11042.0_x64__8wekyb3d8bbwe");
        Assert.Equal((FindingStatus.Ok, "7.326.11042.0"), (Check().Status, Fact(Check(), "fact.gameBar")));

        Assert.Equal((FindingStatus.Problem, "chipset"), (Check("4.11.15.342").Status, Check("4.11.15.342").Variant));
        using (var bar = registry.Open(Hive.User, @"Software\Microsoft\GameBar", writable: true, create: true)) bar!.SetValue("AutoGameModeEnabled", 0);
        Assert.Equal((FindingStatus.Problem, "gameMode", "@off"), (Check().Status, Check().Variant, Fact(Check(), "fact.gameMode")));
        // Without the package F15 reports it: this result does not say that everything is there.
        var missing = One(new X3dCheck(), Pc("7") with { Extras = new HardwareExtras { Programs = [new("Steam", null, null, false)] } });
        Assert.Equal((FindingStatus.Ok, "@notFound"), (missing.Status, Fact(missing, "fact.chipsetPackage")));
        Assert.DoesNotContain("in place", DocStore.Summary(DocStore.Get(missing.Id, "en")!, missing));
        AssertRenders(missing);
        // Without the user's registry only the plan and the package are judged.
        Assert.Equal(FindingStatus.Ok, One(new X3dCheck(), Pc("7.01.08.129")).Status);
    }
}
