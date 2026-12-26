using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>Check F21: the table of values other tools leave behind, what counts as one, and setting them back.</summary>
public sealed class LeftoverTests : IDisposable
{
    private const string Policies = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";

    private readonly EngineFixture _fx = new();
    private string _hosts = "# comment only";

    public void Dispose() => _fx.Dispose();

    private static LeftoverCatalog Table => CatalogData.Current.Leftovers;

    private static HardwareProfile Pc(ProtectionInfo? protection = null, bool managed = false) => new()
    {
        Os = TestData.Os(),
        Managed = new ManagedDeviceInfo(managed, false, false),
        Extras = protection is null ? null : new HardwareExtras { Protection = protection },
    };

    private static ProtectionInfo Protected(ProviderHealth antivirus, bool defender, ProviderHealth firewall = ProviderHealth.Poor) => new()
    {
        Health = new SecurityHealth(antivirus, firewall, ProviderHealth.Good, ProviderHealth.Good),
        Defender = new DefenderInfo(defender, false, [], [], []),
    };

    private List<Finding> Scan(HardwareProfile? pc = null)
    {
        var reads = LeftoverReads.From(_fx.Engine) with { HostsFile = () => _hosts };
        var found = new LeftoverCheck(_fx.Registry, _fx.Bcd.CurrentValues, reads).Evaluate(pc ?? Pc(), CatalogData.Current).ToList();
        found.ForEach(AssertRenders);
        return found;
    }

    private void Set(string path, string name, string value, string kind = "dword") => RegistryValue.Write(_fx.Registry, Hive.Machine, path, name, kind, value);

    private string? Get(string path, string name) => RegistryValue.Read(_fx.Registry, Hive.Machine, path, name) is { Existed: true } v ? v.Data : null;

    // ---------------- the table ----------------

    [Fact]
    public void EveryEntryHasOnePlaceADefaultWithASourceAndBothLanguages()
    {
        var known = CatalogData.Current.NotIncluded.Entries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var problems = Table.Entries.GroupBy(e => e.Id).Where(g => g.Count() > 1).Select(g => $"{g.Key}: twice").ToList();
        foreach (var e in Table.Entries)
        {
            void Check(bool ok, string what)
            {
                if (!ok) problems.Add($"{e.Id}: {what}");
            }
            Check(new object?[] { e.Registry, e.Service, e.Boot, e.Power, e.Hosts }.Count(p => p is not null) == 1, "needs exactly one place");
            Check(e.Hosts is not null || e.Found.AnyOf.Count > 0 ^ e.Found.NotEquals is not null, "needs one rule for the value");
            Check(e.WindowsDefault.Source.StartsWith("https://", StringComparison.Ordinal), "the default has no source");
            Check(e.WindowsDefault.Delete == (e.WindowsDefault.Value.ValueKind == System.Text.Json.JsonValueKind.Undefined), "either no value or this one");
            Check(e.Sources.Count > 0 && e.Sources.All(s => s.StartsWith("https://", StringComparison.Ordinal)), "no sources");
            Check(e.NotIncluded is null || known.Contains(e.NotIncluded), $"unknown entry {e.NotIncluded} of notincluded.json");
            Check(DocStore.Languages.All(l => e.Title.GetValueOrDefault(l) is { Length: > 0 } && e.Effect.GetValueOrDefault(l) is { Length: > 0 }), "a text is missing");
            Check(e.Group == LeftoverGroup.Boot == (e.Boot is not null), "boot options are a group of their own");
            Check(!e.Security || e.Boot is not null, "security marks boot options only");
            // A policy is not set by default, and what it would write back must not be a leftover itself.
            Check(e.Registry?.Path.StartsWith(@"SOFTWARE\Policies\", StringComparison.OrdinalIgnoreCase) != true || e.WindowsDefault.Delete, "a policy is not set by default");
            if (!e.WindowsDefault.Delete) Check(!e.Found.Matches(e.WindowsDefault.Value.ToString()), "its own default would be found again");
            if (e.Service is not null) Check(Enum.IsDefined(e.WindowsDefault.StartType), "no start type");
            Check(e.Hosts is not null || e.Reset().Count == 1 + e.Also.Count, "no way back");
        }
        Assert.Empty(problems);
    }

    /// <summary>A default read from Windows itself is written down in the document it cites.</summary>
    [Fact]
    public void DefaultsReadFromWindowsAreInTheDocument()
    {
        var doc = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "windows-defaults.md"));
        var cited = Table.Entries.Where(e => e.WindowsDefault.Source.EndsWith("docs/windows-defaults.md", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(cited);
        Assert.All(cited, e => Assert.Contains($"| `{e.Id}` |", doc, StringComparison.Ordinal));
    }

    /// <summary>What Tunero offers itself is never called somebody else's leftover.</summary>
    [Fact]
    public void NoTweakOfTuneroWritesALeftover()
    {
        var written = TweakCatalog.Current.Tweaks.SelectMany(t => t.Actions.OfType<RegistryAction>().Where(a => !a.Delete)
            .Select(a => (t.Id, a.Path, a.Name, Value: RegistryAction.Serialize(a.Kind, a.Value)))).ToList();
        var clash = Table.Entries.Where(e => e.Registry is not null).SelectMany(e => written
            .Where(w => w.Path.Equals(e.Registry!.Path, StringComparison.OrdinalIgnoreCase) && w.Name.Equals(e.Registry.Name, StringComparison.OrdinalIgnoreCase) && e.Found.Matches(w.Value))
            .Select(w => $"{e.Id}: {w.Id}"));
        Assert.Empty(clash);
        // "Prefer IPv4" is a bit of the same value.
        Assert.False(Table.Entries.Single(e => e.Id == "network.ipv6Off").Found.Matches("32"));
    }

    // ---------------- what is found ----------------

    [Fact]
    public void ACleanPcHasNone()
    {
        _fx.Services.Start["wuauserv"] = ServiceStart.Manual;
        var f = Assert.Single(Scan());
        Assert.Equal((FindingStatus.Ok, FindingKind.Protection, (string?)null), (f.Status, f.Kind, f.InstanceKey));
    }

    [Fact]
    public void EveryGroupIsOneResultWithEveryValue()
    {
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        _fx.Services.Start["wuauserv"] = ServiceStart.Disabled;
        _fx.Services.Start["Spooler"] = ServiceStart.Disabled;
        Set(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", "42");
        _fx.Bcd.Values["disabledynamictick"] = "Yes";

        var found = Scan();
        Assert.Equal(["security", "breaks", "useless", "boot"], found.Select(f => f.Variant));
        Assert.Equal([FindingStatus.Problem, FindingStatus.Info, FindingStatus.Info, FindingStatus.Info], found.Select(f => f.Status));
        Assert.Equal(["leftover.updates.noAutoUpdate", "leftover.updates.wuauserv"], found[0].Facts.Select(f => f.LabelKey));
        Assert.All(found, f => Assert.Null(f.Impact));
        var en = DocStore.RenderFinding(DocStore.Get(LeftoverCheck.Id, "en")!, found[0], Labels.Current);
        Assert.Contains("**Automatic updates turned off by policy:** NoAutoUpdate = 1 (Windows default: not set). Windows no longer installs updates by itself", en, StringComparison.Ordinal);
        var de = DocStore.RenderFinding(DocStore.Get(LeftoverCheck.Id, "de")!, found[1], Labels.Current);
        Assert.Contains("Spooler = Deaktiviert (Windows-Standard: Automatisch).", de, StringComparison.Ordinal);
    }

    /// <summary>
    /// The change of the boot options needs "Allow risky changes", so without it the row has no button: the page still says how to
    /// get there, and that BitLocker can ask for the recovery key.
    /// </summary>
    [Theory]
    [InlineData("en", "**Allow risky changes**", "BitLocker recovery key", "**Fix**")]
    [InlineData("de", "**Riskante Änderungen erlauben**", "BitLocker-Wiederherstellungsschlüssel", "**Beheben**")]
    public void TheBootStepsDoNotNeedTheButton(string lang, string mode, string key, string button)
    {
        _fx.Bcd.Values["testsigning"] = "Yes";
        string Steps(Finding f, bool hasFix) => DocStore.RenderFinding(DocStore.Get(LeftoverCheck.Id, lang)!, f, Labels.Current, hasFix: hasFix);
        var boot = Assert.Single(Scan());
        var without = Steps(boot, hasFix: false);
        Assert.Contains(mode, without, StringComparison.Ordinal);
        Assert.Contains(key, without, StringComparison.Ordinal);
        Assert.DoesNotContain(button, without, StringComparison.Ordinal);
        Assert.Contains(button, Steps(boot, hasFix: true), StringComparison.Ordinal);
        // An organization's own choice: nothing to turn on.
        Assert.DoesNotContain(mode, Steps(Assert.Single(Scan(Pc(managed: true))), hasFix: false), StringComparison.Ordinal);
    }

    /// <summary>
    /// Every group brings its own fix: a catalog tweak that names the check would be offered for all of them, and "Fix" on a
    /// result about protection removed a boot option.
    /// </summary>
    [Fact]
    public void NoCatalogTweakFixesAGroupOfLeftovers() =>
        Assert.DoesNotContain(TweakCatalog.Current.Tweaks, t => t.Fixes.Contains(LeftoverCheck.Id));

    [Fact]
    public void ValuesWindowsSetsItselfAreNone()
    {
        foreach (var value in new[] { "2", "24", "38" })
        {
            Set(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", value);
            Assert.Equal(FindingStatus.Ok, Assert.Single(Scan()).Status);
        }
        const string memory = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
        // 8 and 72 turn protection on; 3 does nothing without its mask.
        Set(memory, "FeatureSettingsOverrideMask", "3");
        Set(memory, "FeatureSettingsOverride", "72");
        Assert.Equal(FindingStatus.Ok, Assert.Single(Scan()).Status);
        Set(memory, "FeatureSettingsOverride", "3");
        Assert.Equal("security", Assert.Single(Scan()).Variant);
        Set(memory, "FeatureSettingsOverrideMask", "0");
        Assert.Equal(FindingStatus.Ok, Assert.Single(Scan()).Status);
    }

    [Theory]
    [InlineData("AlwaysOff", true)]
    [InlineData("OptIn", false)]
    [InlineData("OptOut", false)]
    [InlineData("AlwaysOn", false)]
    public void OnlyMemoryProtectionThatIsOffCounts(string nx, bool found)
    {
        _fx.Bcd.Values["nx"] = nx;
        Assert.Equal(found ? FindingStatus.Problem : FindingStatus.Ok, Assert.Single(Scan()).Status);
    }

    [Fact]
    public void AnotherAntivirusOrFirewallExplainsWhatIsOff()
    {
        _fx.Services.Start["WinDefend"] = ServiceStart.Disabled;
        Set(@"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", "1");
        Set(@"SOFTWARE\Policies\Microsoft\WindowsFirewall\PublicProfile", "EnableFirewall", "0");
        Assert.Equal(FindingStatus.Ok, Assert.Single(Scan(Pc(Protected(ProviderHealth.Good, defender: false, ProviderHealth.Good)))).Status);
        // Nobody protects the PC: all three count.
        Assert.Equal(3, Assert.Single(Scan(Pc(Protected(ProviderHealth.Poor, defender: false)))).Facts.Count);
        // Tamper protection keeps Defender on in spite of the policy, which is still there.
        Assert.Contains(Assert.Single(Scan(Pc(Protected(ProviderHealth.Good, defender: true)))).Facts, f => f.LabelKey == "leftover.defender.disableAntiSpyware");
        // Windows does not answer: the policies are evidence, a stopped service is not.
        Assert.Equal(["leftover.defender.disableAntiSpyware", "leftover.firewall.policyPublic"], Assert.Single(Scan()).Facts.Select(f => f.LabelKey));
    }

    [Fact]
    public void AManagedPcOnlyGetsTheList()
    {
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        var f = Assert.Single(Scan(Pc(managed: true)));
        Assert.Equal((FindingStatus.Info, false), (f.Status, f.RecommendsFix));
        Assert.Null(f.Fix);
        Assert.Contains("managed by an organization", DocStore.RenderFinding(DocStore.Get(LeftoverCheck.Id, "en")!, f, Labels.Current), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AValueTuneroSetIsNone()
    {
        _fx.Services.Start["Spooler"] = ServiceStart.Automatic;
        var own = new TweakDefinition
        {
            Id = "service.Spooler", Category = "Services", Impact = new ImpactInfo { Effect = ["none"] },
            Actions = [new ServiceAction { Name = "Spooler", StartType = ServiceStart.Disabled }],
        };
        Assert.Equal(ApplyOutcome.Applied, (await Apply(own)).Outcome);
        Assert.Equal(FindingStatus.Ok, Assert.Single(Scan()).Status);
        Assert.True(_fx.Engine.Revert(own).Success);
        _fx.Services.Start["Spooler"] = ServiceStart.Disabled;
        Assert.Equal("breaks", Assert.Single(Scan()).Variant);
    }

    [Fact]
    public void BlockedMicrosoftServersAreNamedAndLeftToTheUser()
    {
        _hosts = "127.0.0.1 localhost\r\n0.0.0.0 fe2.update.microsoft.com # updates\r\n0.0.0.0 vortex.data.microsoft.com\r\n10.0.0.5 login.live.com\r\n0.0.0.0 notlogin.live.com.example.org";
        var f = Assert.Single(Scan());
        Assert.Equal("security", f.Variant);
        Assert.Contains("fe2.update.microsoft.com", Assert.Single(f.Facts).Value, StringComparison.Ordinal);
        Assert.DoesNotContain("vortex", f.Facts[0].Value, StringComparison.Ordinal);
        Assert.Null(f.Fix);
        Assert.False(f.RecommendsFix);
    }

    [Fact]
    public void WhatCannotBeReadIsUnknownAndHidesNothing()
    {
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        var found = new LeftoverCheck(_fx.Registry).Evaluate(Pc(), CatalogData.Current).ToList();
        Assert.Equal("security", Assert.Single(found).Variant);
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Policies + @"\AU", "NoAutoUpdate");
        Assert.Equal(FindingStatus.Unknown, new LeftoverCheck(_fx.Registry).Evaluate(Pc(), CatalogData.Current).Single().Status);
        Assert.Equal(FindingStatus.Unknown, new LeftoverCheck().Evaluate(Pc(), CatalogData.Current).Single().Status);
    }

    // ---------------- setting back ----------------

    private Task<ApplyResult> Apply(TweakDefinition fix, bool expert = false) =>
        _fx.Engine.ApplyAsync(fix, new Facts(), new ApplyOptions { ContinueWithoutRestorePoint = true, ExpertMode = expert });

    [Fact]
    public async Task AGroupGoesBackInOneChangeAndComesBackWithUndo()
    {
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        Set(Policies, "WUServer", "http://localhost:8080", "string");
        Set(Policies, "WUStatusServer", "http://localhost:8080", "string");
        Set(Policies + @"\AU", "UseWUServer", "1");
        _fx.Services.Start["UsoSvc"] = ServiceStart.Disabled;
        _fx.Services.Start["WaaSMedicSvc"] = ServiceStart.Disabled;

        var f = Assert.Single(Scan());
        var fix = f.Fix!;
        Assert.True(f.RecommendsFix);
        Assert.True(fix is { IsBatchSafe: true, Restart: true, Hidden: true });
        // Windows refuses to change a protected service: it stays out, or the whole change would fail with it.
        Assert.DoesNotContain(fix.Actions, a => a is ServiceAction { Name: "WaaSMedicSvc" });
        Assert.Contains("Services Tunero cannot change", DocStore.RenderFinding(DocStore.Get(LeftoverCheck.Id, "en")!, f, Labels.Current), StringComparison.Ordinal);

        Assert.Equal(ApplyOutcome.Applied, (await Apply(fix)).Outcome);
        Assert.Equal((null, null, null, null), (Get(Policies + @"\AU", "NoAutoUpdate"), Get(Policies, "WUServer"), Get(Policies, "WUStatusServer"), Get(Policies + @"\AU", "UseWUServer")));
        Assert.Equal(ServiceStart.AutomaticDelayed, _fx.Services.Start["UsoSvc"]);

        // Set again by the other tool: the change of this app does not hide it.
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        Assert.Contains(Scan().Single().Facts, x => x.LabelKey == "leftover.updates.noAutoUpdate");
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Policies + @"\AU", "NoAutoUpdate");

        Assert.True(_fx.Engine.Revert(_fx.Engine.Resolve(fix.Id)!).Success);
        Assert.Equal(("1", "http://localhost:8080", "1"), (Get(Policies + @"\AU", "NoAutoUpdate"), Get(Policies, "WUStatusServer"), Get(Policies + @"\AU", "UseWUServer")));
        Assert.Equal(ServiceStart.Disabled, _fx.Services.Start["UsoSvc"]);
    }

    /// <summary>Windows switches BITS between manual and automatic by itself: that is no change somebody reset.</summary>
    [Fact]
    public async Task ADefaultWindowsChangesLaterIsNoResetChange()
    {
        _fx.Services.Start["BITS"] = ServiceStart.Disabled;
        Assert.Equal(ApplyOutcome.Applied, (await Apply(Scan().Single().Fix!)).Outcome);
        _fx.Services.Start["BITS"] = ServiceStart.AutomaticDelayed;
        Assert.Empty(_fx.Engine.CheckDrift(new Facts()));
        Assert.Equal(FindingStatus.Ok, Scan().Single().Status);
    }

    /// <summary>One change per group: when one value cannot be written, none is.</summary>
    [Fact]
    public async Task ARefusedValueLeavesNothingHalfDone()
    {
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        _fx.Services.Start["wuauserv"] = ServiceStart.Disabled;
        _fx.Services.FailOnWrite.Add("wuauserv");
        Assert.Equal(ApplyOutcome.Failed, (await Apply(Scan().Single().Fix!)).Outcome);
        Assert.Equal("1", Get(Policies + @"\AU", "NoAutoUpdate"));
        Assert.DoesNotContain(_fx.Store.All(), b => LeftoverFixes.IsId(b.TweakId));
    }

    [Fact]
    public async Task BootOptionsNeedExpertModeAndAreExportedFirst()
    {
        _fx.Bcd.Values["testsigning"] = "Yes";
        _fx.Bcd.Values["nx"] = "AlwaysOff";
        var f = Assert.Single(Scan());
        Assert.Equal((FindingStatus.Problem, false), (f.Status, f.RecommendsFix));
        var fix = f.Fix!;
        Assert.True(fix is { EffectiveRisk: Risk.Expert, Preview: true, IsBatchSafe: false, DocId: LeftoverFixes.BootDoc });
        Assert.Equal("block.expertMode", Assert.Single((await Apply(fix)).Blocks!).ReasonKey);
        Assert.Equal(ApplyOutcome.Applied, (await Apply(fix, expert: true)).Outcome);
        Assert.Equal("Yes", Assert.Single(_fx.Bcd.Exports).Values["testsigning"]);
        // Deleting nx would turn the protection off: Microsoft names AlwaysOff as what a missing value means.
        Assert.Equal("OptIn", _fx.Bcd.Values["nx"]);
        Assert.False(_fx.Bcd.Values.ContainsKey("testsigning"));
        Assert.True(_fx.Engine.Revert(fix).Success);
        Assert.Equal(("yes", "alwaysoff"), (_fx.Bcd.Values["testsigning"], _fx.Bcd.Values["nx"]));
    }

    /// <summary>
    /// "Apply recommended" sets back only what clearly turns protection or updates off: not a group with a value that can be
    /// the user's own decision, nothing that only breaks or does nothing, and never a boot option.
    /// </summary>
    [Fact]
    public void OnlyLostProtectionIsRecommended()
    {
        List<string> Recommended() =>
            [.. Recommendations.ForProfile(CatalogData.Current.Profiles.Get("office"), [], Scan(), new Facts()).Plan.Items.Select(i => i.Tweak.Id)];
        _fx.Services.Start["Spooler"] = ServiceStart.Disabled;
        Set(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "TdrLevel", "0");
        _fx.Bcd.Values["testsigning"] = "Yes";
        Assert.Empty(Recommended());
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        Assert.Equal(["fix.leftovers.security"], Recommended());
        Set(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", "0");
        Assert.Empty(Recommended());
    }

    /// <summary>IPv6 off altogether also reads as "prefer IPv4" in the catalog: that must not take the button away.</summary>
    [Fact]
    public void ATweakThatOnlyReadsAsOnDoesNotBlockTheFix()
    {
        Set(@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", "255");
        var fix = Scan().Single().Fix!;
        var statuses = _fx.Engine.DetectAll(TweakCatalog.Current.Visible, new Facts());
        Assert.Contains(statuses, s => s.IsOn && TargetOverlap.Conflict(fix, s.Tweak));
        Assert.True(ProfileView.RuntimeFixAllowed(fix, ProfileView.For(CatalogData.Current.Profiles.Default, statuses, new Facts())));
    }

    [Fact]
    public void AnIgnoredGroupShowsAgainWithANewValue()
    {
        Set(Policies + @"\AU", "NoAutoUpdate", "1");
        var ignored = new[] { IgnoredResults.Key(Scan().Single()) };
        Assert.True(IgnoredResults.IsIgnored(Scan().Single(), ignored));
        Set(Policies, "DisableWindowsUpdateAccess", "1");
        Assert.False(IgnoredResults.IsIgnored(Scan().Single(), ignored));
    }
}
