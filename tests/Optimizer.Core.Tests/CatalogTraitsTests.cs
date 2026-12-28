using System.Text.Json;
using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// The optional fields of a catalog entry (settingsUri, canAffect, touches, provenOn, brokenFrom, ignoredInMicrosoftProfile),
/// why a tweak does not apply, and which tweaks make Windows delete something of the user.
/// </summary>
public class CatalogTraitsTests
{
    private static readonly IReadOnlyList<TweakDefinition> Tweaks = TweakCatalog.Current.Tweaks;

    private static TweakDefinition T(string id) => TweakCatalog.Current.Get(id)!;

    private static Facts Pc(string edition = "Professional") => new Facts().Set("os.build", 26300).Set("os.revision", 9974).Set("os.edition", edition)
        .Set("elevated", true).Set("ucpd.running", true).Set("system.laptop", false).Set("anticheat.strict", false)
        .Set("browser.chrome", true).Set("browser.brave", false).Set("browser.firefox", false).Set("office.installed", false)
        .Set("gpu.hasNvidia", true).Set("memory.totalGb", 32).Set("power.personality", "highperformance");

    // ---------- what Windows deletes

    /// <summary>
    /// The reviewed list: after these changes Windows deletes something of the user that undo does not bring back. Each is
    /// permanent, so it is never applied together with others and its confirmation says so.
    /// </summary>
    private static readonly string[] DeletesUserData = ["ai.recallOff", "background.aiOff", "privacy.inkingTypingOff", "storage.storageSenseOn"];

    /// <summary>
    /// Pages that speak of deleting something that is not the user's or that the change does not delete, reviewed one by one: files
    /// Windows makes again (the hibernation file, a shader cache), AI models a browser downloads again, the tweak's own
    /// values, and what stays saved.
    /// </summary>
    private static readonly string[] DeletesNothingOfTheUser =
    [
        "power.hibernateOff", "gpu.mpoOff", "storage.trimOn", "leftover.usePlatformClock", "nvidia.shaderCacheUnlimited", "edge.aiOff", "chrome.aiOff",
        "explorer.hiddenFiles", "privacy.searchHistoryOff", "firefox.aiOff",
    ];

    [Fact]
    public void WhatDeletesUserDataIsPermanent()
    {
        Assert.Equal(DeletesUserData, Tweaks.Where(t => t.Reversibility == Reversibility.Permanent).Select(t => t.Id).Order(StringComparer.Ordinal));
        Assert.All(DeletesUserData, id => Assert.False(T(id).IsBatchSafe));
        var word = new Regex(@"\b(delet|remov|eras)\w* (snapshots|files|models)|\bdelet\w*\b", RegexOptions.IgnoreCase);
        var unreviewed = Tweaks.Where(t => !t.Hidden && word.IsMatch(DocStore.Get(t.DocId, "en")!.Raw)).Select(t => t.Id)
            .Except(DeletesUserData).Except(DeletesNothingOfTheUser).ToList();
        Assert.True(unreviewed.Count == 0, $"The pages of {string.Join(", ", unreviewed)} speak of deleting: add each to the list it belongs to.");
    }

    [Fact]
    public void NoProfileRecommendsAPermanentChange()
    {
        var permanent = DeletesUserData.ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(Tweaks, t => permanent.Contains(t.Id) && t.RecommendWhen is not null);
        Assert.DoesNotContain(Catalog.CatalogData.Current.Profiles.Profiles.SelectMany(p => p.Tweaks), p => permanent.Contains(p.Id) && p.RecommendWhen is not null);
    }

    // ---------- why a tweak does not apply

    [Theory]
    [InlineData("perm.cameraOff", NotApplicableReason.Edition)]
    [InlineData("privacy.spotlightOff", NotApplicableReason.Edition)]
    [InlineData("background.widgetsOff", NotApplicableReason.ProtectionDriver)]
    [InlineData("firefox.aiOff", NotApplicableReason.Program)]
    [InlineData("office.contentAnalysisOff", NotApplicableReason.Program)]
    [InlineData("battery.boostOffDc", NotApplicableReason.Hardware)]
    [InlineData("quiet.powerModeEfficiency", NotApplicableReason.BalancedPlan)]
    [InlineData("chrome.aiOff", null)]
    public void TheReasonNamesWhatIsInTheWay(string id, NotApplicableReason? reason)
    {
        using var fx = new EngineFixture();
        var facts = Pc("Core");
        Assert.Equal(reason, TweakEngine.WhyNotApplicable(T(id), facts));
        Assert.Equal(reason is null, TweakEngine.AppliesTo(T(id), facts));
        var status = fx.Engine.Detect(T(id), facts);
        Assert.Equal(reason, status.WhyNot);
        // Windows Settings is offered only where Windows itself is what keeps the tweak from working.
        var offered = reason is NotApplicableReason.Edition or NotApplicableReason.ProtectionDriver;
        Assert.Equal(offered ? T(id).SettingsUri : null, status.SettingsUri);
        Assert.Equal(offered, status.SettingsUri is not null);
    }

    /// <summary>"Other hardware" leaves the reader to guess which: the part is named where it is one part.</summary>
    [Theory]
    [InlineData("memory.sysmainOff", "storage.ssdOnly", false, HardwareInTheWay.Drives)]
    [InlineData("memory.compressionOff", "memory.totalGb", 8, HardwareInTheWay.Memory)]
    [InlineData("battery.boostOffDc", "system.laptop", false, HardwareInTheWay.Laptop)]
    [InlineData("memory.sysmainOff", "storage.ssdOnly", true, null)]
    public void TheHardwareInTheWayIsNamed(string id, string fact, object value, HardwareInTheWay? part) =>
        Assert.Equal(part, TweakEngine.WhichHardware(T(id), Pc().Set(fact, value)));

    /// <summary>What Home has in place of a policy is no setting that Pro ignores: no reason to name, nothing to open.</summary>
    [Theory]
    [InlineData("personalize.taskViewHiddenHome", "personalize.taskViewHidden")]
    [InlineData("personalize.startRecentlyAddedHiddenHome", "personalize.startRecentlyAddedHidden")]
    public void AHomeTweakAndItsPolicyNeverShowTogether(string home, string policy)
    {
        using var fx = new EngineFixture();
        Assert.Contains(policy, T(home).ConflictsWith);
        Assert.Null(TweakEngine.WhyNotApplicable(T(home), Pc("Core")));
        Assert.Equal(NotApplicableReason.Edition, TweakEngine.WhyNotApplicable(T(policy), Pc("Core")));
        Assert.Null(TweakEngine.WhyNotApplicable(T(policy), Pc()));
        Assert.Equal(NotApplicableReason.Other, TweakEngine.WhyNotApplicable(T(home), Pc()));
        Assert.Null(fx.Engine.Detect(T(home), Pc()).SettingsUri);
    }

    [Fact]
    public void MaintenanceWindowsNeedTheUpdateThatBroughtThem()
    {
        var t = T("updates.maintenanceWindow");
        Assert.True(TweakEngine.AppliesTo(t, Pc()));
        Assert.True(TweakEngine.AppliesTo(t, Pc().Set("os.build", 26100).Set("os.revision", 7840)));
        Assert.False(TweakEngine.AppliesTo(t, Pc().Set("os.build", 26200).Set("os.revision", 7839)));
        Assert.False(TweakEngine.AppliesTo(t, Pc("Core")));
    }

    [Fact]
    public void TheReasonTheUserCanDoLeastAboutWins()
    {
        static TweakDefinition With(AppliesTo a) => new() { Id = "test", Category = "Test", Impact = new ImpactInfo(), Actions = [], AppliesTo = a };
        var pro = new Condition { Not = new Condition { Fact = "os.edition", In = [JsonSerializer.SerializeToElement("Core")] } };
        var driver = new Condition { Fact = "ucpd.running", Eq = JsonSerializer.SerializeToElement(false) };
        var home = Pc("Core");
        Assert.Equal(NotApplicableReason.Edition, TweakEngine.WhyNotApplicable(With(new AppliesTo { When = new Condition { All = [driver, pro] } }), home));
        Assert.Equal(NotApplicableReason.ProtectionDriver, TweakEngine.WhyNotApplicable(With(new AppliesTo { When = new Condition { All = [driver, pro] } }), Pc()));
        Assert.Equal(NotApplicableReason.Hardware, TweakEngine.WhyNotApplicable(With(new AppliesTo { FormFactor = "laptop", When = pro }), home));
        Assert.Equal(NotApplicableReason.WindowsVersion, TweakEngine.WhyNotApplicable(With(new AppliesTo { MinBuild = 27000, When = pro }), home));
        // Another power plan is chosen in a moment; a laptop has nothing to choose.
        Assert.Null(TweakEngine.WhyNotApplicable(T("quiet.powerModeEfficiency"), Pc().Set("power.personality", "balanced")));
        Assert.Equal(NotApplicableReason.Hardware, TweakEngine.WhyNotApplicable(T("quiet.powerModeEfficiency"), Pc().Set("system.laptop", true)));
        // An edition that could not be read is not a reason to name.
        Assert.Equal(NotApplicableReason.Other, TweakEngine.WhyNotApplicable(With(new AppliesTo { When = pro }), new Facts().Set("os.build", 26300)));
    }

    /// <summary>The label of that reason names the plan, so no tweak may ask for another one.</summary>
    [Fact]
    public void ThePlanATweakNeedsIsBalanced() =>
        Assert.All(Tweaks.Where(t => t.AppliesTo.When?.ReferencedFacts().Contains("power.personality") == true),
            t => Assert.Null(TweakEngine.WhyNotApplicable(t, Pc().Set("power.personality", "balanced"))));

    // ---------- a stricter value of somebody else

    /// <summary>
    /// Values Microsoft documents as going further than what the tweak writes: it reads as on, applying it writes nothing,
    /// and the page of the tweak says so.
    /// </summary>
    [Theory]
    [InlineData("office.diagnosticDataRequired", "3")]
    [InlineData("edge.diagnosticDataRequired", "0")]
    [InlineData("network.deliveryOptimizationP2POff", "99")]
    [InlineData("security.lsaProtection", "1")]
    public async Task AStricterValueStays(string id, string stricter)
    {
        using var fx = new EngineFixture();
        var a = Assert.IsType<RegistryAction>(Assert.Single(T(id).Actions));
        var facts = Pc().Set("office.installed", true);
        string? Now() => RegistryValue.Read(fx.Registry, a.Hive, a.Path, a.Name) is { Existed: true } v ? v.Data : null;
        RegistryValue.Write(fx.Registry, a.Hive, a.Path, a.Name, a.Kind, stricter);
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(T(id), facts));
        Assert.Equal(ApplyOutcome.NothingToDo, (await fx.Engine.ApplyAsync(T(id), facts, new ApplyOptions())).Outcome);
        Assert.Equal(stricter, Now());
        var line = Assert.Single(fx.Engine.Preview(T(id)));
        Assert.Equal(line.Before, line.After);

        // Set after Tunero's own change: no reset by Windows, and undo leaves it.
        RegistryValue.Delete(fx.Registry, a.Hive, a.Path, a.Name);
        Assert.Equal(TweakState.NotApplied, fx.Engine.DetectState(T(id), facts));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(T(id), facts, new ApplyOptions())).Outcome);
        Assert.Equal(RegistryAction.Serialize(a.Kind, a.Value), Now());
        RegistryValue.Write(fx.Registry, a.Hive, a.Path, a.Name, a.Kind, stricter);
        Assert.DoesNotContain(fx.Engine.DetectState(T(id), facts), new[] { TweakState.RevertedByWindows, TweakState.NotApplied });
        fx.Engine.Revert(T(id));
        Assert.Equal(stricter, Now());
        // Any other value is still changed.
        RegistryValue.Write(fx.Registry, a.Hive, a.Path, a.Name, a.Kind, "7");
        Assert.Equal(TweakState.NotApplied, fx.Engine.DetectState(T(id), facts));
    }

    /// <summary>
    /// Reviewed: Windows Settings has no switch for these (a policy only, a switch in another app, in Control Panel or in the
    /// folder options), so the row names the reason and offers no button.
    /// </summary>
    private static readonly string[] NoSwitchInSettings =
    [
        "ai.paintOff", "ai.recallOff", "background.oneDriveSyncOff", "explorer.preloadOff", "personalize.firstLogonAnimationOff", "personalize.inkWorkspaceOff",
        "personalize.settingsHomeHidden", "personalize.startCategoryViewHidden", "privacy.deviceMetadataOff", "privacy.lockScreenCameraOff", "privacy.oneSettingsOff",
        "privacy.speechModelUpdatesOff", "security.networkProtection", "security.passwordRevealOff", "security.remoteAssistanceOff", "storage.appArchivingOff",
        "updates.driversExcluded", "updates.featureUpdatesDeferred", "updates.storeAutoUpdateOff",
    ];

    [Fact]
    public void EveryTweakWindowsLimitsNamesTheSettingsPage()
    {
        var limited = Tweaks.Where(t => t.AppliesTo.When?.ReferencedFacts().Any(f => f is "os.edition" or "ucpd.running") == true).ToList();
        Assert.True(limited.Count > 50, $"only {limited.Count} limited tweaks found");
        Assert.Equal(NoSwitchInSettings, limited.Where(t => t.SettingsUri is null).Select(t => t.Id).Order(StringComparer.Ordinal));
        // The address is only read for these, so anywhere else it would be a mistake.
        Assert.Empty(Tweaks.Except(limited).Where(t => t.SettingsUri is not null).Select(t => t.Id));
    }

    // ---------- the version of Windows

    private static TweakDefinition Broken(int build, int revision) => new()
    {
        Id = "test.broken", Category = "Test", Impact = new ImpactInfo { Effect = ["none"] }, BrokenFrom = new WindowsRevision { Build = build, Revision = revision },
        Actions = [new RegistryAction { Hive = Hive.User, Path = @"Software\Test", Name = "Old", Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    [Theory]
    [InlineData(26300, 9974, true)]
    [InlineData(26300, 9975, false)]
    [InlineData(26200, 20000, true)]
    [InlineData(26400, 1, false)]
    public async Task ATweakWindowsNoLongerReadsIsNotOffered(int build, int revision, bool broken)
    {
        using var fx = new EngineFixture();
        var t = Broken(build, revision);
        var facts = Pc();
        Assert.Equal(broken, fx.Engine.Preflight(t, facts, new ApplyOptions()).Any(b => b.ReasonKey == "block.brokenFrom" && b.Detail == $"{build}.{revision}"));

        // Applied while it still worked: it reads as without effect, and undo brings the original back.
        var before = Pc().Set("os.revision", 1).Set("os.build", 26100);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, before, new ApplyOptions { ContinueWithoutRestorePoint = true })).Outcome);
        Assert.Equal(broken ? TweakState.AppliedIneffective : TweakState.Applied, fx.Engine.DetectState(t, facts));
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.User, @"Software\Test", "Old").Existed);
    }

    [Fact]
    public void AnUnknownRevisionIsNotCalledBroken()
    {
        var facts = new Facts().Set("os.build", 26300);
        Assert.False(new WindowsRevision { Build = 26300, Revision = 9974 }.Reached(facts));
        Assert.True(new WindowsRevision { Build = 26200, Revision = 9974 }.Reached(facts));
        Assert.Equal("26300.9974", new ProvenVersion { Build = 26300, Revision = 9974, Date = new DateOnly(2026, 11, 19) }.ToString());
    }

    // ---------- the loader

    [Fact]
    public void TheLoaderRefusesFieldsThatContradictEachOther()
    {
        static List<string> Problems(string fields) => TweakCatalog.TraitProblems(JsonSerializer.Deserialize<TweakDefinition>(
            $$"""{ "id": "x", "category": "Test", "impact": {}, "actions": [], {{fields}} }""", TweakCatalog.CatalogJsonOptions)!).ToList();
        Assert.Empty(Problems("""  "settingsUri": "ms-settings:taskbar", "canAffect": [ "sound", "gameStart" ], "touches": [ "audio" ] """));
        Assert.Single(Problems(""" "settingsUri": "https://example.com" """));
        Assert.Single(Problems(""" "settingsUri": "ms-settings:taskbar?x=1" """));
        Assert.Single(Problems(""" "canAffect": [ "sound", "sound" ] """));
        Assert.Single(Problems(""" "provenOn": { "build": 26300, "revision": 9974, "date": "2026-11-19" } """));
        Assert.Single(Problems(""" "proof": [ "seen" ], "provenOn": { "build": 26300, "revision": 9974, "date": "2026-11-19" }, "brokenFrom": { "build": 26300, "revision": 9974 } """));
        Assert.Single(Problems(""" "brokenFrom": { "build": 263, "revision": 1 } """));
        Assert.Single(Problems(""" "ignoredInMicrosoftProfile": true """));
        // An unknown symptom and a version without its revision do not load at all.
        Assert.Throws<JsonException>(() => Problems(""" "canAffect": [ "soudn" ] """));
        Assert.Throws<JsonException>(() => Problems(""" "brokenFrom": { "build": 26300 } """));
    }

    [Fact]
    public void EveryValueOfTheFieldsHasALabel()
    {
        var keys = Enum.GetNames<Symptom>().Select(s => $"symptom.{s}").Concat(Enum.GetNames<Touched>().Select(s => $"touches.{s}"))
            .Concat(Enum.GetNames<NotApplicableReason>().Where(r => r != nameof(NotApplicableReason.Other)).Select(r => $"notApplicable.{r}"))
            .Concat(Enum.GetNames<HardwareInTheWay>().Select(h => $"notApplicable.Hardware.{h}"))
            .Concat(["notApplicable.settings", "block.brokenFrom", "badge.edgeIgnores"]);
        Assert.Empty(keys.SelectMany(k => DocStore.Languages.Where(l => !Labels.Current.Has(l, k)).Select(l => $"[{l}] {k}")));
    }

    [Fact]
    public void ASideEffectNeedsItsSentenceOnThePage()
    {
        // The page of this tweak speaks of the look of the title bars only.
        var plain = T("personalize.accentTitleBars");
        Assert.Empty(DocLint.CheckSideEffects(plain));
        var claimed = JsonSerializer.Deserialize<TweakDefinition>(
            $$"""{ "id": "{{plain.Id}}", "category": "Test", "impact": {}, "actions": [], "canAffect": [ "printing" ], "touches": [ "usb" ] }""", TweakCatalog.JsonOptions)!;
        Assert.Equal(2, DocLint.CheckSideEffects(claimed).Count());
        Assert.True(Tweaks.Count(t => t.CanAffect.Count > 0) > 80);
        // Every symptom leads somewhere: the picker would offer a choice that never finds a change.
        Assert.Empty(Enum.GetValues<Symptom>().Except(Tweaks.SelectMany(t => t.CanAffect)));
        Assert.Empty(Enum.GetValues<Touched>().Except(Tweaks.SelectMany(t => t.Touches)));
    }

    // ---------- Edge and Microsoft accounts

    /// <summary>The flag and the sentence on the pages belong together, in both languages.</summary>
    [Fact]
    public void TheEdgeFlagMatchesThePages()
    {
        var flagged = Tweaks.Where(t => t.IgnoredInMicrosoftProfile).Select(t => t.Id).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(14, flagged.Count);
        Assert.Equal(flagged, Tweaks.Where(t => DocStore.Get(t.DocId, "en")!.Raw.Contains("even though the app shows the change as made", StringComparison.Ordinal)).Select(t => t.Id).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public void AnEdgePolicyTheProfileIgnoresIsMarkedAndNotRecommended(bool? account, bool ignored)
    {
        using var fx = new EngineFixture();
        var facts = Pc().Set("edge.microsoftProfile", account);
        var status = fx.Engine.Detect(T("edge.shoppingOff"), facts);
        Assert.Equal(ignored, status.IgnoredByEdge);
        Assert.False(fx.Engine.Detect(T("edge.startupLaunchOff"), facts).IgnoredByEdge);
        var profile = new Profiles.UsageProfile { Id = "test", Tweaks = [new Profiles.ProfileTweak { Id = "edge.shoppingOff", Impact = 1, RecommendWhen = new Condition() }] };
        Assert.Equal(!ignored, Profiles.ProfileView.For(profile, status, facts).Recommended);
    }

    private const string Consumer = "9188040d-6c67-4c5b-b112-36a304b66dad", Company = "11111111-2222-3333-4444-555555555555";

    private static string Profile(string type, string cid, string tenant) =>
        $$"""{ "edge_account_type": {{type}}, "edge_account_cid": {{cid}}, "edge_account_tenant_id": {{tenant}}, "user_name": "someone@example.com" }""";

    public static TheoryData<string, bool?> LocalStates() => new()
    {
        { Profile("0", "\"\"", "null"), false },
        { Profile("1", "\"abc\"", "\"\""), true },
        { Profile("1", "\"abc\"", $"\"{Consumer}\""), true },
        { Profile("2", "\"\"", $"\"{Company}\""), false },
        // The fields disagree, or a type nobody has seen: not known.
        { Profile("1", "\"\"", $"\"{Company}\""), null },
        { Profile("2", "\"abc\"", "\"\""), null },
        { Profile("\"1\"", "\"abc\"", "null"), null },
        { "{}", null },
        { "7", null },
    };

    [Theory]
    [MemberData(nameof(LocalStates))]
    public void TheAccountTypeCountsOnlyWhenTheFieldsAgree(string profile, bool? expected)
    {
        static bool? Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return Hardware.Probes.EdgeProfiles.Parse(doc.RootElement);
        }
        Assert.Equal(expected, Parse($$"""{ "profile": { "info_cache": { "Default": {{profile}} } } }"""));
        // One personal profile is enough, and one unknown profile leaves the rest open.
        var none = Profile("0", "\"\"", "null");
        Assert.Equal(expected, Parse($$"""{ "profile": { "info_cache": { "Default": {{none}}, "Profile 1": {{profile}} } } }"""));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{ \"profile\": { \"info_cache\": {} } }")]
    [InlineData("{ \"profile\": 1 }")]
    [InlineData("not json")]
    public void AnUnexpectedFileIsUnknown(string content)
    {
        var folder = TestFolders.Create("edge");
        try
        {
            var file = Path.Combine(folder, "Local State");
            Assert.Null(Hardware.Probes.EdgeProfiles.Read(file));
            File.WriteAllText(file, content);
            Assert.Null(Hardware.Probes.EdgeProfiles.Read(file));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    // ---------- facts

    [Fact]
    public void GamesAndTheBasicDriverAreFacts()
    {
        static Facts Of(HardwareProfile p) => FactsBuilder.Build(p, [], Catalog.CatalogData.Current, null);
        var pc = new HardwareProfile { Os = TestData.Os() };
        Assert.Null(Of(pc).Get("software.games"));
        Assert.Null(Of(pc).Get("gpu.basicDriver"));
        Assert.Equal(false, Of(pc with { Software = new SoftwareInfo([], [], []) }).Get("software.games"));
        Assert.Equal(true, Of(pc with { Software = new SoftwareInfo([], ["Steam"], []) }).Get("software.games"));
        Assert.Equal(true, Of(pc with { Software = new SoftwareInfo([], [], []) { Games = [new InstalledGame("Game", "GOG", @"C:\Games\Game", null)] } }).Get("software.games"));
        var card = TestData.Gpu("Microsoft Basic Display Adapter", Vendor.Unknown, null);
        Assert.Equal(true, Of(pc with { Gpus = [card with { Kind = GpuKind.Basic }] }).Get("gpu.basicDriver"));
        Assert.Equal(false, Of(pc with { Gpus = [card with { Kind = GpuKind.Integrated }] }).Get("gpu.basicDriver"));
        Assert.Equal(true, Of(pc with { Extras = new HardwareExtras { EdgeMicrosoftProfile = true } }).Get("edge.microsoftProfile"));
    }
}
