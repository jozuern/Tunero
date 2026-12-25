using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public class ProfileTests
{
    private static ProfileCatalog Profiles => CatalogData.Current.Profiles;

    private static TweakStatus S(string id, TweakState state = TweakState.NotApplied, bool recommended = false)
    {
        var t = TweakCatalog.Current.Get(id) ?? throw new InvalidOperationException(id);
        return new TweakStatus(t, state, t.Impact.Gaming, t.Impact.Effect, null, recommended, [], state is TweakState.Applied);
    }

    private static Finding F(string id, FindingStatus status = FindingStatus.Problem, int? impact = 3, bool critical = false) =>
        new() { Id = id, Kind = id.StartsWith("A.", StringComparison.Ordinal) ? FindingKind.Advisor : id == "G.access" ? FindingKind.GameAccess : FindingKind.Finding,
                Status = status, Impact = impact, Critical = critical };

    private static Facts Laptop(bool discreteGpu) => new Facts().Set("system.laptop", true).Set("gpu.hasDiscrete", discreteGpu);

    /// <summary>
    /// Media with the Gaming profile, installed on a laptop: Laptop gaming, also while the graphics card still runs on
    /// Microsoft's basic driver right after the install (no discrete GPU is seen then).
    /// </summary>
    [Fact]
    public void GamingOnALaptopBecomesLaptopGamingOnANewPc()
    {
        Assert.Equal("laptopGaming", Profiles.ForNewPc("gaming", Laptop(discreteGpu: true)));
        Assert.Equal("laptopGaming", Profiles.ForNewPc("gaming", Laptop(discreteGpu: false)));
    }

    [Fact]
    public void GamingStaysOnADesktop() =>
        Assert.Equal("gaming", Profiles.ForNewPc("gaming", new Facts().Set("system.laptop", false).Set("gpu.hasDiscrete", true)));

    /// <summary>Only a profile for every PC maps to the laptop profile of its goal; laptop profiles and other goals stay.</summary>
    [Fact]
    public void OtherProfilesAreNotRemappedOnANewPc()
    {
        foreach (var id in Profiles.Profiles.Select(p => p.Id).Where(id => id != "gaming").Append("unknownId"))
            Assert.Equal(id, Profiles.ForNewPc(id, Laptop(discreteGpu: true)));
    }

    [Fact]
    public void ProfileDataIsConsistent()
    {
        var ids = Profiles.Profiles.Select(p => p.Id).ToList();
        Assert.Equal(ids.Distinct().Count(), ids.Count);
        Assert.Equal(UsageProfile.GamingId, Profiles.Default.Id);
        Assert.Equal(["gaming", "laptopGaming", "battery", "office", "quiet", "lowEnd"], ids);
        var findingIds = DocLint.RequiredDocIds().ToHashSet();
        foreach (var p in Profiles.Profiles)
        {
            Assert.Contains(p.Goal, new[] { "gaming", "battery", "everyday", "quiet" });
            foreach (var lang in DocStore.Languages) Assert.True(Labels.Current.Has(lang, $"effect.{p.Goal}"), $"{lang} effect.{p.Goal}");
            Assert.Equal(p.Tweaks.Count, p.Tweaks.Select(t => t.Id).Distinct().Count());
            foreach (var t in p.Tweaks)
            {
                Assert.True(TweakCatalog.Current.Get(t.Id) is not null, $"{p.Id}: unknown tweak {t.Id}");
                Assert.True(t.Impact is null or (>= -5 and <= 5), $"{p.Id}/{t.Id} impact");
                // Never recommend something that works against the profile.
                Assert.False(t.RecommendWhen is not null && t.Impact is < 1, $"{p.Id}/{t.Id}: recommended with impact {t.Impact}");
                if (t.Impact < 0) Assert.False(t.ReasonKey is null, $"{p.Id}/{t.Id}: works against without a reason");
                if (t.ReasonKey is { } k)
                    foreach (var lang in DocStore.Languages) Assert.True(Labels.Current.Has(lang, k), $"{lang} label {k}");
            }
            foreach (var (id, w) in p.Findings)
            {
                Assert.True(findingIds.Contains(id), $"{p.Id}: unknown finding {id}");
                Assert.InRange(w, -1, 5);
            }
            // Profiles that do not use the catalog must not list a category they rely on being excluded.
            if (!p.UsesCatalog) Assert.Empty(p.ExcludeCategories);
        }
    }

    [Fact]
    public void GamingProfileKeepsTheCatalogBehavior()
    {
        var gaming = Profiles.Default;
        var p = ProfileView.For(gaming, S("gpu.gameMode", recommended: true), new Facts());
        Assert.True(p.Relevant);
        Assert.True(p.Recommended);
        Assert.Equal(1, p.Impact);
        // Tweaks made for other profiles are not part of the gaming view, except the ones that work against it.
        Assert.False(ProfileView.For(gaming, S("battery.boostOffDc"), new Facts()).Relevant);
        var quiet = ProfileView.For(gaming, S("quiet.boostOff", TweakState.Applied), new Facts());
        Assert.True(quiet.Relevant && quiet.WorksAgainst);
        Assert.False(quiet.Recommended);
        // Findings keep their gaming impact; nothing is hidden.
        var findings = ProfileView.Findings(gaming, [F("F1.refresh", impact: 5), F("F28.diskHealth", impact: 4)]);
        Assert.Equal([5, 4], findings.Select(f => f.Impact!.Value));
    }

    [Fact]
    public void BatteryProfileRecommendsBatterySettingsAndFlagsDrains()
    {
        var battery = Profiles.Get("battery");
        var facts = new Facts().Set("system.laptop", true).Set("power.personality", "balanced");
        var boost = ProfileView.For(battery, S("battery.boostOffDc"), facts);
        Assert.True(boost.Recommended);
        Assert.Equal(3, boost.Impact);
        Assert.Equal("rec.battery.boost", boost.ReasonKey);
        // Already applied: not recommended again.
        Assert.False(ProfileView.For(battery, S("battery.boostOffDc", TweakState.Applied), facts).Recommended);
        // Gaming tweaks the profile does not list are not part of it.
        Assert.False(ProfileView.For(battery, S("gpu.gameMode", recommended: true), facts).Relevant);
        Assert.False(ProfileView.For(battery, S("gpu.gameMode", recommended: true), facts).Recommended);
        // Global power throttling off costs battery: flagged, with the reason.
        var throttling = ProfileView.For(battery, S("power.throttlingOff", TweakState.Applied), facts);
        Assert.True(throttling.WorksAgainst);
        Assert.Equal("avoid.ecoQos", throttling.ReasonKey);
        // The Balanced plan is only recommended over High performance.
        Assert.False(ProfileView.For(battery, S("power.balancedPlan"), facts).Recommended);
        Assert.True(ProfileView.For(battery, S("power.balancedPlan"), new Facts().Set("power.personality", "highperformance")).Recommended);
    }

    [Fact]
    public void FindingsAreSeenThroughTheProfile()
    {
        var battery = Profiles.Get("battery");
        var all = new[]
        {
            F("F1.refresh", impact: 5),            // gaming only: hidden on battery
            F("F29.onBattery", impact: 4),         // expected on battery: hidden
            F("F30.batteryWear", impact: 0),       // battery: impact 3
            F("A.raptorlake", impact: null, critical: true),
            F("G.access", impact: null),
        };
        var seen = ProfileView.Findings(battery, all);
        Assert.Equal(["A.raptorlake", "F30.batteryWear"], seen.Select(f => f.Id).OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(3, seen.Single(f => f.Id == "F30.batteryWear").Impact);
        Assert.Equal(["battery"], seen.Single(f => f.Id == "F30.batteryWear").Effects);
        Assert.True(seen.Single(f => f.Id == "A.raptorlake").Critical);
        Assert.Equal(2, ProfileView.HiddenProblems(battery, all)); // F1 and F29; Game access never counts
        // Score: critical 20 + impact 3 (7 points).
        Assert.Equal(100 - 20 - 7, ReadinessScore.Compute(seen));
        // The same findings in the gaming profile: F1 and F29 count, battery wear does not.
        var gaming = ProfileView.Findings(Profiles.Default, all);
        Assert.Equal(100 - 20 - 20 - 12, ReadinessScore.Compute(gaming));
    }

    [Fact]
    public void RecommendationPlanFollowsTheProfile()
    {
        var facts = new Facts().Set("system.laptop", true).Set("power.personality", "balanced");
        var statuses = new[] { S("gpu.gameMode", recommended: true), S("battery.boostOffDc"), S("power.throttlingOff", TweakState.Applied) };
        var turbo = F("F6.turbo", impact: 5);

        var battery = Profiles.Get("battery");
        var plan = Recommendations.Build(ProfileView.For(battery, statuses, facts), ProfileView.Findings(battery, [turbo]));
        Assert.Equal(["battery.boostOffDc"], plan.Items.Select(i => i.Tweak.Id));

        var gaming = Profiles.Default;
        var turboFix = S("power.turboRestore");
        var gamingPlan = Recommendations.Build(ProfileView.For(gaming, [.. statuses, turboFix], facts), ProfileView.Findings(gaming, [turbo]));
        Assert.Equal(["power.turboRestore", "gpu.gameMode"], gamingPlan.Items.Select(i => i.Tweak.Id));

        // Quiet: turbo being off is the goal, so its fix is never recommended there.
        var quiet = Profiles.Get("quiet");
        var quietPlan = Recommendations.Build(ProfileView.For(quiet, [S("quiet.boostOff"), turboFix], facts), ProfileView.Findings(quiet, [turbo]));
        Assert.Equal(["quiet.boostOff"], quietPlan.Items.Select(i => i.Tweak.Id));
    }

    [Fact]
    public void WindowsDefaultsAreNotFlaggedAsWorkingAgainstTheProfile()
    {
        // Processor boost on is the Windows default: in Quiet it only counts as a change against the profile when this app
        // turned it on. A real deviation (global power throttling off) is flagged however it was set.
        var quiet = Profiles.Get("quiet");
        var turbo = TweakCatalog.Current.Get("power.turboRestore")!;
        TweakStatus On(TweakDefinition t, bool backup) => new(t, TweakState.Applied, t.Impact.Gaming, t.Impact.Effect, null, false, [], backup);
        var asDefault = ProfileView.For(quiet, On(turbo, backup: false), new Facts());
        Assert.True(asDefault.WorksAgainst);
        Assert.False(asDefault.Flagged);
        Assert.True(ProfileView.For(quiet, On(turbo, backup: true), new Facts()).Flagged);
        var throttling = TweakCatalog.Current.Get("power.throttlingOff")!;
        Assert.True(ProfileView.For(quiet, On(throttling, backup: false), new Facts()).Flagged);
        // Off: nothing to flag.
        Assert.False(ProfileView.For(quiet, S("power.throttlingOff"), new Facts()).Flagged);
    }

    /// <summary>Hibernation off works against every profile of a laptop, with the reason "laptops hibernate"; a desktop with it is left alone.</summary>
    [Fact]
    public void HibernationOffWorksAgainstEveryProfileOnALaptop()
    {
        var facts = Laptop(discreteGpu: false);
        foreach (var profile in Profiles.Profiles.Where(p => p.Id is not ("gaming" or "quiet")))
        {
            var on = ProfileView.For(profile, S("power.hibernateOff", TweakState.Applied), facts);
            Assert.True(on is { Flagged: true, ReasonKey: "avoid.laptopHibernate" }, profile.Id);
        }
        foreach (var id in new[] { "office", "lowEnd" })
            Assert.All([new Facts().Set("system.laptop", false), new Facts()], f =>
                Assert.True(ProfileView.For(Profiles.Get(id), S("power.hibernateOff", TweakState.Applied), f) is { WorksAgainst: false, Flagged: false }, id));
    }

    [Fact]
    public void IgnoredTweakIsNeitherRecommendedNorFlagged()
    {
        // Office recommends clipboard history and flags memory compression off (set outside this app counts too); a user
        // with another clipboard manager and plenty of memory ignores both.
        var office = Profiles.Get("office");
        var compression = TweakCatalog.Current.Get("memory.compressionOff")!;
        var compressionOff = new TweakStatus(compression, TweakState.Applied, 0, ["stutter"], null, false, [], false);
        Assert.True(ProfileView.For(office, S("office.clipboardHistoryOn"), new Facts()).Recommended);
        Assert.True(ProfileView.For(office, compressionOff, new Facts()).Flagged);

        var ignored = new HashSet<string> { "office.clipboardHistoryOn", "memory.compressionOff" };
        var clipboard = ProfileView.For(office, S("office.clipboardHistoryOn"), new Facts(), ignored);
        Assert.True(clipboard.Ignored);
        Assert.False(clipboard.Recommended);
        var against = ProfileView.For(office, compressionOff, new Facts(), ignored);
        Assert.True(against.Ignored);
        Assert.False(against.Flagged);
        // The rating stays what the profile says: only the app's urging is gone.
        Assert.True(against.WorksAgainst);
        Assert.Empty(Recommendations.Build(ProfileView.For(office, [S("office.clipboardHistoryOn")], new Facts(), ignored), []).Items);
        // In every profile, also one that does not rate the tweak.
        Assert.True(ProfileView.For(Profiles.Get("quiet"), S("office.clipboardHistoryOn"), new Facts(), ignored).Ignored);
    }

    [Fact]
    public void IgnoredTweakIsNotThePlansFix()
    {
        // Restore processor turbo fixes F6 in Gaming; ignored, the plan leaves the problem without a one-click fix, while
        // the tweak itself can still say it fixes it (the result's details offer it).
        var gaming = Profiles.Default;
        var ignored = new HashSet<string> { "power.turboRestore" };
        var profiled = ProfileView.For(gaming, [S("power.turboRestore")], new Facts(), ignored);
        Assert.True(profiled.Single().CanFix("F6.turbo"));
        var plan = Recommendations.Build(profiled, ProfileView.Findings(gaming, [F("F6.turbo", impact: 3)]));
        Assert.Empty(plan.Items);
        Assert.Empty(plan.Excluded);
    }

    /// <summary>A desktop with integrated graphics and 4 GB: Low-end PC fits it best, laptop profiles are not offered.</summary>
    private static Facts SmallDesktop() => new Facts().Set("system.laptop", false).Set("gpu.hasDiscrete", false).Set("memory.totalGb", 4.0);

    [Fact]
    public void ARequestedProfileMustBeOffered()
    {
        var facts = SmallDesktop();
        var office = Profiles.Choose("office", "quiet", facts);
        Assert.Equal(("office", ProfileSource.Requested), (office?.Profile.Id, office?.Source));
        // A laptop profile on a desktop and an id this version does not know: nothing is picked (--profile stops there).
        Assert.Null(Profiles.Choose("battery", "quiet", facts));
        Assert.Null(Profiles.Choose("turbo", null, facts));
        Assert.Equal("battery", Profiles.Choose("battery", null, SmallDesktop().Set("system.laptop", true))?.Profile.Id);
    }

    [Fact]
    public void WithoutARequestTheSavedProfileIsUsedWhenOffered()
    {
        var facts = SmallDesktop();
        Assert.Equal("lowEnd", Profiles.Suggest(facts).Id);
        // Nothing saved yet: the one that fits this PC best.
        Assert.Equal(new ProfileChoice(Profiles.Get("lowEnd"), ProfileSource.Suggested), Profiles.Choose(null, facts));
        Assert.Equal(Profiles.Choose(null, facts), Profiles.Choose(null, null, facts));
        Assert.Equal(new ProfileChoice(Profiles.Get("quiet"), ProfileSource.Saved), Profiles.Choose("quiet", facts));
        // Saved but not offered here (a laptop profile on this desktop, an id a later version dropped): Gaming, not the
        // suggestion, in the window and on the command line alike.
        Assert.Equal(new ProfileChoice(Profiles.Default, ProfileSource.Fallback), Profiles.Choose("battery", facts));
        Assert.Equal(new ProfileChoice(Profiles.Default, ProfileSource.Fallback), Profiles.Choose("dropped", facts));
    }

    [Fact]
    public void ThePlanLeavesOutIgnoredResultsAfterTheProfileRatedThem()
    {
        // Battery rates battery wear 3 (its gaming impact is 0); the result is ignored. It is not shown and not counted,
        // but listed under Ignored with the profile's impact.
        var battery = Profiles.Get("battery");
        var facts = new Facts().Set("system.laptop", true).Set("power.personality", "balanced");
        var wear = F("F30.batteryWear", impact: 0);
        var critical = F("A.raptorlake", impact: null, critical: true);
        var plan = Recommendations.ForProfile(battery, [S("battery.boostOffDc")], [wear, critical], facts, [IgnoredResults.Key(wear)]);
        Assert.Equal(["A.raptorlake"], plan.Findings.Select(f => f.Id));
        Assert.Equal(3, Assert.Single(plan.IgnoredFindings).Impact);
        Assert.Equal(["battery.boostOffDc"], plan.Plan.Items.Select(i => i.Tweak.Id));
        // Without ignored results nothing is split off.
        Assert.Empty(Recommendations.ForProfile(battery, [], [wear], facts).IgnoredFindings);
    }

    [Fact]
    public void AnIgnoredProblemLosesItsFixInThePlan()
    {
        var gaming = Profiles.Default;
        var turbo = F("F6.turbo", impact: 3);
        Assert.Equal(["power.turboRestore"], Recommendations.ForProfile(gaming, [S("power.turboRestore")], [turbo], new Facts()).Plan.Items.Select(i => i.Tweak.Id));
        var ignored = Recommendations.ForProfile(gaming, [S("power.turboRestore")], [turbo], new Facts(), [IgnoredResults.Key(turbo)]);
        Assert.True(ignored.Plan.IsEmpty);
        Assert.Empty(ignored.Plan.Excluded);
        Assert.Equal(turbo.Id, Assert.Single(ignored.IgnoredFindings).Id);
    }

    [Fact]
    public void AnIgnoredTweakIsNeitherInThePlanNorLeftOut()
    {
        // Game Mode is batch-safe; a recommendation that needs its own confirmation is left out for the app. Ignored, neither shows.
        var gaming = Profiles.Default;
        var expert = TweakCatalog.Current.Visible.First(t => !t.IsBatchSafe && gaming.Entry(t.Id) is null && !gaming.ExcludeCategories.Contains(t.Category));
        var states = new[] { S("gpu.gameMode", recommended: true), S(expert.Id, recommended: true) };
        var all = Recommendations.ForProfile(gaming, states, [], new Facts()).Plan;
        Assert.Contains(all.Items, i => i.Tweak.Id == "gpu.gameMode");
        Assert.Contains(all.Excluded, i => i.Tweak.Id == expert.Id);
        var plan = Recommendations.ForProfile(gaming, states, [], new Facts(), ignoredTweaks: new HashSet<string> { "gpu.gameMode", expert.Id }).Plan;
        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.Excluded);
    }

    [Fact]
    public void FixesNeverOverwriteAConflictingChange()
    {
        // Quiet power mode applied, profile Gaming: F8 (power mode) is a problem, but its fix would overwrite the quiet
        // tweak's setting without undoing it. Neither the plan nor the finding row offers it; the quiet tweak is flagged.
        var gaming = Profiles.Default;
        var quietMode = TweakCatalog.Current.Get("quiet.powerModeEfficiency")!;
        var on = new TweakStatus(quietMode, TweakState.Applied, 0, ["none"], null, false, [], true);
        var fix = RuntimeFixes.PowerModeBestPerformance();
        var f8 = F("F8.powerMode", impact: 3) with { Fix = fix };
        var profiled = ProfileView.For(gaming, [on], new Facts());
        Assert.False(ProfileView.RuntimeFixAllowed(fix, profiled));
        Assert.Empty(Recommendations.Build(profiled, ProfileView.Findings(gaming, [f8])).Items);
        Assert.True(profiled.Single().Flagged);

        // The same without a declaration: a tweak on the NVIDIA driver setting that the fix writes, on or holding a change.
        var preferMax = TweakCatalog.Current.Get("nvidia.preferMaxPerformance")!;
        var reset = RuntimeFixes.NvidiaGlobalReset([Interop.Nvapi.SettingPreferredPState]);
        Assert.Empty(reset.ConflictsWith);
        Assert.False(ProfileView.RuntimeFixAllowed(reset, ProfileView.For(gaming, [new TweakStatus(preferMax, TweakState.Applied, 0, ["none"], null, false, [], true)], new Facts())));
        Assert.False(ProfileView.RuntimeFixAllowed(reset, ProfileView.For(gaming, [new TweakStatus(preferMax, TweakState.RevertedByWindows, 0, ["none"], null, false, [], true)], new Facts())));
        Assert.True(ProfileView.RuntimeFixAllowed(reset, ProfileView.For(gaming, [new TweakStatus(preferMax, TweakState.NotApplied, 0, ["none"], null, false, [], false)], new Facts())));
        Assert.True(ProfileView.RuntimeFixAllowed(RuntimeFixes.NvidiaFrameCap(141), ProfileView.For(gaming, [new TweakStatus(preferMax, TweakState.Applied, 0, ["none"], null, false, [], true)], new Facts())));

        // Restore processor turbo is blocked by the applied Quiet boost tweak: not offered as F6's fix.
        var turbo = TweakCatalog.Current.Get("power.turboRestore")!;
        var blocked = new TweakStatus(turbo, TweakState.NotApplied, 5, ["fps"], null, false, [new Block("block.conflict", "quiet.boostOff")], false);
        Assert.False(ProfileView.For(gaming, blocked, new Facts()).CanFix("F6.turbo"));
        // Missing admin rights alone do not hide the fix (applying then asks for them).
        var notElevated = blocked with { Blocks = [new Block("block.notElevated")] };
        Assert.True(ProfileView.For(gaming, notElevated, new Facts()).CanFix("F6.turbo"));

        // Partly on: a power plan that caps the processor but leaves its boost on. The problem is there, so the fix is offered.
        var partly = S("power.turboRestore") with { State = TweakState.Partial };
        Assert.True(ProfileView.For(gaming, partly, new Facts()).CanFix("F6.turbo"));
        foreach (var whole in new[] { TweakState.Applied, TweakState.PendingRestart, TweakState.AppliedIneffective })
            Assert.False(ProfileView.For(gaming, partly with { State = whole }, new Facts()).CanFix("F6.turbo"));
        // Such a fix is not in the one-click plan, but it is named as left out, with the reason.
        var plan = Recommendations.Build([ProfileView.For(gaming, notElevated, new Facts())], ProfileView.Findings(gaming, [F("F6.turbo", impact: 3)]));
        Assert.Empty(plan.Items);
        Assert.Equal("block.notElevated", Assert.Single(plan.Excluded).Blocked?.ReasonKey);
    }

    [Fact]
    public async Task ConflictsCountWhileThisAppHoldsTheBackup()
    {
        // The runtime power mode fix is not in the detected list; its backup still blocks the quiet power mode.
        using var fx = new EngineFixture();
        var facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false).Set("power.personality", "balanced");
        var options = new ApplyOptions { ContinueWithoutRestorePoint = true, ExpertMode = true };
        fx.PowerMode.Current = Platform.FirmwareExtras.OverlayBetterBattery;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(RuntimeFixes.PowerModeBestPerformance(), facts, options)).Outcome);
        var quietMode = TweakCatalog.Current.Get("quiet.powerModeEfficiency")!;
        var r = await fx.Engine.ApplyAsync(quietMode, facts, options);
        Assert.Equal(ApplyOutcome.Blocked, r.Outcome);
        Assert.Contains(r.Blocks!, b => b.ReasonKey == "block.conflict" && b.Detail == "fix.powerMode");
    }

    [Theory]
    [InlineData(true, true, 16, false, true, "laptopGaming")]
    [InlineData(true, false, 16, false, true, "office")]    // a laptop without a graphics card, with Steam or without
    [InlineData(true, false, 16, false, false, "office")]
    [InlineData(false, true, 32, false, true, "gaming")]
    [InlineData(false, true, 8, false, true, "gaming")]     // a gaming desktop with little RAM stays Gaming (the RAM finding says the rest)
    [InlineData(false, true, 16, false, false, "gaming")]   // a graphics card of its own, games not installed yet
    [InlineData(false, false, 4, false, false, "lowEnd")]
    [InlineData(false, false, 8, false, false, "lowEnd")]   // the usual office PC with 8 GB and an SSD
    [InlineData(false, false, 8, false, true, "lowEnd")]
    [InlineData(false, false, 16, true, false, "lowEnd")]   // Windows on a hard disk
    [InlineData(true, false, 8, false, false, "lowEnd")]
    [InlineData(false, false, 16, false, false, "office")]  // a family desktop
    [InlineData(false, false, 16, false, true, "gaming")]   // integrated graphics, but games are installed
    public void SuggestionFitsThePc(bool laptop, bool dgpu, int ramGb, bool systemHdd, bool games, string expected)
    {
        var facts = new Facts().Set("system.laptop", laptop).Set("gpu.hasDiscrete", dgpu).Set("gpu.basicDriver", false).Set("memory.totalGb", ramGb)
            .Set("finding.A.systemHdd.problem", systemHdd).Set("software.games", games);
        Assert.Equal(expected, Profiles.Suggest(facts).Id);
    }

    /// <summary>
    /// Right after an install a graphics card runs on Microsoft's basic driver and does not count as one: Office and, with 8 GB,
    /// Older PC would be a guess that stays saved. Up to 6 GB Older PC fits either way.
    /// </summary>
    [Theory]
    [InlineData(false, 16, "gaming")]
    [InlineData(true, 16, "gaming")]
    [InlineData(false, 8, "gaming")]
    [InlineData(false, 6, "lowEnd")]
    public void TheBasicDisplayDriverIsNoReasonForOffice(bool laptop, int ramGb, string expected) =>
        Assert.Equal(expected, Profiles.Suggest(new Facts().Set("system.laptop", laptop).Set("gpu.hasDiscrete", false).Set("gpu.basicDriver", true)
            .Set("memory.totalGb", ramGb).Set("finding.A.systemHdd.problem", false).Set("software.games", false)).Id);

    /// <summary>The software could not be read: nothing says that there are no games.</summary>
    [Fact]
    public void UnknownGamesAreNotNoGames() =>
        Assert.Equal("gaming", Profiles.Suggest(new Facts().Set("system.laptop", false).Set("gpu.hasDiscrete", false).Set("gpu.basicDriver", false).Set("memory.totalGb", 16)).Id);

    /// <summary>
    /// Boost turned off with this app is the user's choice: Office and Older PC show it as information without a fix, the
    /// gaming profiles keep the problem. Turned off by anything else, it stays a problem everywhere.
    /// </summary>
    [Theory]
    [InlineData("office", true, true)]
    [InlineData("lowEnd", true, true)]
    [InlineData("gaming", true, false)]
    [InlineData("office", false, false)]
    public void BoostTurnedOffWithTheAppIsInformationOutsideGaming(string id, bool byTheApp, bool information)
    {
        var profile = Profiles.Get(id);
        var turbo = F("F6.turbo", impact: 5);
        var boostOff = new TweakStatus(TweakCatalog.Current.Get("quiet.boostOff")!, TweakState.Applied, 0, ["none"], null, false, [], byTheApp);
        var plan = Recommendations.ForProfile(profile, [boostOff, S("power.turboRestore")], [turbo], new Facts());
        var seen = Assert.Single(plan.Findings);
        Assert.Equal(information ? FindingStatus.Info : FindingStatus.Problem, seen.Status);
        Assert.Equal(information, seen.Impact == 0);
        Assert.Equal(information, plan.Plan is { Items.Count: 0, Excluded.Count: 0 });
        foreach (var lang in DocStore.Languages)
            Assert.Equal(information, DocStore.Summary(DocStore.Get("F6.turbo", lang)!, seen).Contains("Tunero", StringComparison.Ordinal));
    }

    /// <summary>A cap on the processor state is not Tunero's: turning boost off as well does not make it the user's choice.</summary>
    [Theory]
    [InlineData(100u, 0u, FindingStatus.Info)]
    [InlineData(50u, 0u, FindingStatus.Problem)]
    [InlineData(50u, 2u, FindingStatus.Problem)]
    public void AProcessorLimitIsReportedAlsoWithTheAppsBoostOff(uint maxState, uint boost, FindingStatus status)
    {
        var turbo = Assert.Single(new TurboDisabledCheck().Evaluate(new HardwareProfile { Os = TestData.Os(), Power = new PowerInfo(Guid.Empty, "Plan", PowerPersonality.Balanced, maxState, 5, boost, 0, true, false, false, null) }, CatalogData.Current));
        var boostOff = new TweakStatus(TweakCatalog.Current.Get("quiet.boostOff")!, TweakState.Applied, 0, ["none"], null, false, [], true);
        foreach (var id in new[] { "office", "lowEnd" })
            Assert.Equal(status, Assert.Single(ProfileView.Findings(Profiles.Get(id), [turbo], [boostOff])).Status);
    }

    [Fact]
    public void LaptopProfilesAreOnlyOfferedOnLaptops()
    {
        var desktop = new Facts().Set("system.laptop", false);
        Assert.False(Profiles.Get("battery").IsAvailable(desktop));
        Assert.False(Profiles.Get("laptopGaming").IsAvailable(desktop));
        Assert.True(Profiles.Get("quiet").IsAvailable(desktop));
        Assert.True(Profiles.Get("battery").IsAvailable(new Facts().Set("system.laptop", true)));
        Assert.Equal("gaming", Profiles.Get("unknown").Id);
    }

    [Fact]
    public async Task BatteryOnlyAndMainsOnlyChangesToOneSettingAreUndoneIndependently()
    {
        // power.turboRestore writes the mains value of boost mode, battery.boostOffDc the battery value of the same setting.
        using var fx = new EngineFixture();
        var facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", true);
        var options = new ApplyOptions { ContinueWithoutRestorePoint = true, ExpertMode = true };
        var sub = PowerAliases.Resolve("SUB_PROCESSOR");
        var boost = PowerAliases.Resolve("PERFBOOSTMODE");
        var max = PowerAliases.Resolve("PROCTHROTTLEMAX");
        var scheme = fx.Power.Active;
        fx.Power.Ac[(scheme, sub, boost)] = 0;
        fx.Power.Dc[(scheme, sub, boost)] = 2;
        fx.Power.Ac[(scheme, sub, max)] = 80;

        var turbo = TweakCatalog.Current.Get("power.turboRestore")!;
        var battery = TweakCatalog.Current.Get("battery.boostOffDc")!;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(turbo, facts, options)).Outcome);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(battery, facts, options)).Outcome);
        Assert.Equal((2u, 0u), (fx.Power.Ac[(scheme, sub, boost)], fx.Power.Dc[(scheme, sub, boost)]));

        // Undo the mains tweak: the battery value set by the other tweak stays.
        Assert.True(fx.Engine.Revert(turbo).Success);
        Assert.Equal((0u, 0u), (fx.Power.Ac[(scheme, sub, boost)], fx.Power.Dc[(scheme, sub, boost)]));
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(battery, facts));
        // Undo the battery tweak: only the battery value goes back.
        Assert.True(fx.Engine.Revert(battery).Success);
        Assert.Equal((0u, 2u), (fx.Power.Ac[(scheme, sub, boost)], fx.Power.Dc[(scheme, sub, boost)]));
    }

    [Fact]
    public void QuietBoostConflictsWithTurboRestoreBothWays()
    {
        var quiet = TweakCatalog.Current.Get("quiet.boostOff")!;
        var turbo = TweakCatalog.Current.Get("power.turboRestore")!;
        Assert.Contains("power.turboRestore", quiet.ConflictsWith);
        Assert.Contains("quiet.boostOff", turbo.ConflictsWith);
        Assert.Contains("office.clipboardHistoryOn", TweakCatalog.Current.Get("privacy.clipboardHistoryOff")!.ConflictsWith);
        Assert.Contains("privacy.clipboardHistoryOff", TweakCatalog.Current.Get("office.clipboardHistoryOn")!.ConflictsWith);
        Assert.Equal("laptop", TweakCatalog.Current.Get("battery.boostOffDc")!.AppliesTo.FormFactor);
        Assert.Equal("desktop", TweakCatalog.Current.Get("quiet.powerModeEfficiency")!.AppliesTo.FormFactor);
    }

    private static HardwareProfile Laptop(bool onAc, BatteryHealth? battery) => new()
    {
        Os = TestData.Os(),
        System = new SystemInfo("Vendor", "Model", [10], HasBattery: true, LidPresent: true, HypervisorPresent: false),
        Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 100, 5, 2, 0, onAc, false, true, 55),
        Battery = battery,
    };

    [Fact]
    public void OnBatteryCheckReportsGamingOnBattery()
    {
        var c = CatalogData.Current;
        // A gaming laptop (with a graphics card) on battery is a problem; one without is information only.
        var gaming = Laptop(onAc: false, null) with { Gpus = [TestData.Gpu("NVIDIA GeForce RTX 4060 Laptop GPU", Vendor.Nvidia, 8L << 30) with { Kind = GpuKind.Discrete }] };
        Assert.Equal(FindingStatus.Problem, new OnBatteryCheck().Evaluate(gaming, c).Single().Status);
        Assert.Equal(FindingStatus.Problem, new OnBatteryCheck().Evaluate(Laptop(onAc: false, null), c).Single().Status); // GPUs unknown
        var plain = new OnBatteryCheck().Evaluate(Laptop(onAc: false, null) with { Gpus = [] }, c).Single();
        Assert.Equal(FindingStatus.Info, plain.Status);
        var pluggedIn = new OnBatteryCheck().Evaluate(Laptop(onAc: true, null), c).Single();
        Assert.Equal(FindingStatus.Ok, pluggedIn.Status);
        // The summary of the information says what was found, not only what the check does.
        foreach (var page in DocStore.Languages.Select(lang => DocStore.Get(OnBatteryCheck.Id, lang)!))
            Assert.NotEqual(DocStore.Summary(page, pluggedIn), DocStore.Summary(page, plain));
        Assert.Empty(new OnBatteryCheck().Evaluate(Laptop(true, null) with { System = new SystemInfo("V", "M", [3], false, false, false) }, c));
    }

    [Fact]
    public void BatteryWearUsesTheEightyPercentRule()
    {
        var c = CatalogData.Current;
        var worn = new BatteryWearCheck().Evaluate(Laptop(true, BatteryHealth.From(60000, 45000)), c).Single();
        Assert.Equal(FindingStatus.Problem, worn.Status);
        Assert.Equal("75", worn.Params["health"]);
        Assert.Equal(FindingStatus.Ok, new BatteryWearCheck().Evaluate(Laptop(true, BatteryHealth.From(60000, 50000)), c).Single().Status);
        Assert.Equal(FindingStatus.Unsupported, new BatteryWearCheck().Evaluate(Laptop(true, null), c).Single().Status); // no data: no row
        // Implausible driver data is treated as missing.
        Assert.Null(BatteryHealth.From(0, 50000));
        Assert.Null(BatteryHealth.From(50000, 0));
        Assert.Null(BatteryHealth.From(10000, 50000));
        Assert.NotNull(BatteryHealth.From(50000, 52000)); // a new battery slightly above its design capacity
    }
}
