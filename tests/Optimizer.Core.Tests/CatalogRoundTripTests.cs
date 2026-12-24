using Optimizer.Core.Actions;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>
/// Every catalog tweak made of registry values and accessibility flags is applied and undone in the registry sandbox:
/// afterwards it reads as applied, and the undo leaves nothing behind that was not there before.
/// </summary>
public class CatalogRoundTripTests(ITestOutputHelper output)
{
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };

    /// <summary>
    /// The actions this suite runs in the registry sandbox alone. <see cref="CatalogSystemRoundTripTests"/> takes every
    /// tweak with another action, so the two suites split the catalog by this one predicate.
    /// </summary>
    internal static bool IsSandboxable(TweakAction a) =>
        a is RegistryAction r && !r.Path.Contains("{nic}", StringComparison.Ordinal) || a is RegistryBitsAction || a is AccessibilityShortcutAction;

    /// <summary>
    /// Facts under which the tweak is offered: Enterprise edition covers both the Pro and the Enterprise-only policies, and the
    /// tweaks made for Home get that.
    /// </summary>
    internal static Facts FactsFor(TweakDefinition t) => new Facts()
        .Set("os.build", 26300).Set("elevated", true).Set("os.edition", t.AppliesTo.When?.In?.Any(e => e.ToString() == "Core") == true ? "Core" : "Enterprise").Set("os.insider", false)
        .Set("system.laptop", t.AppliesTo.FormFactor == "laptop")
        .Set("browser.chrome", true).Set("browser.brave", true).Set("browser.firefox", true).Set("office.installed", true).Set("ucpd.running", false)
        .Set("anticheat.strict", false).Set("anticheat.any", false).Set("device.managed", false);

    /// <summary>
    /// The sandbox's keys before an apply. The first apply also sets how often Windows makes a restore point, which stays
    /// after an undo; its key exists on every Windows, so the sandbox gets it first.
    /// </summary>
    internal static IReadOnlyList<string> KeysBefore(EngineFixture fx)
    {
        foreach (var a in TweakCatalog.Current.Tweaks.Single(t => t.Id == TweakEngine.RestorePointFrequencyTweak).Actions.OfType<RegistryAction>())
            fx.Registry.Open(a.Hive, a.Path, writable: true, create: true)!.Dispose();
        return fx.Registry.Keys();
    }

    private static readonly HashSet<string> BlockedOnPurpose = ["gpu.hags"];

    public static TheoryData<string> RegistryTweaks()
    {
        var data = new TheoryData<string>();
        foreach (var t in TweakCatalog.Current.Tweaks.Where(t => !t.Hidden && t.Actions.Count > 0 && t.Actions.All(IsSandboxable)))
            data.Add(t.Id);
        return data;
    }

    [Theory]
    [MemberData(nameof(RegistryTweaks))]
    public async Task AppliesAndUndoesInTheSandbox(string id)
    {
        using var fx = new EngineFixture();
        var t = TweakCatalog.Current.Tweaks.Single(x => x.Id == id);
        var facts = FactsFor(t);
        var before = t.Actions.Select(a => a.Read(fx.Context)).ToList();
        var keys = KeysBefore(fx);

        var blocks = fx.Engine.Preflight(t, facts, Options);
        if (blocks.Count > 0)
        {
            // Only tweaks whose guard needs something the sandbox facts do not have (covered by their own tests) may be
            // blocked here; a new block anywhere else would otherwise turn this test into a silent pass.
            output.WriteLine($"{id}: blocked ({string.Join(", ", blocks.Select(b => b.ToString()))})");
            Assert.True(BlockedOnPurpose.Contains(id), $"{id} is blocked in the sandbox: {string.Join(", ", blocks.Select(b => b.ReasonKey))}");
            return;
        }

        if (fx.Engine.DetectState(t, facts) == TweakState.Applied)
        {
            // A missing value already means the Windows default this tweak sets (Game Mode, TRIM): nothing to write.
            Assert.Equal(ApplyOutcome.NothingToDo, (await fx.Engine.ApplyAsync(t, facts, Options)).Outcome);
            return;
        }

        var result = await fx.Engine.ApplyAsync(t, facts, Options);
        Assert.True(result.Outcome is ApplyOutcome.Applied, $"{id}: {result.Outcome} {result.Error}");
        Assert.True(fx.Engine.DetectState(t, facts) is TweakState.Applied or TweakState.PendingRestart, $"{id}: not detected as applied");

        Assert.True(fx.Engine.Revert(t).Success, $"{id}: undo failed");
        var after = t.Actions.Select(a => a.Read(fx.Context)).ToList();
        for (var i = 0; i < before.Count; i++)
            Assert.True(before[i]!.SameAs(after[i]!), $"{id}: {t.Actions[i].Describe(fx.Context)} is {after[i]?.Display} after undo, was {before[i]?.Display}");
        // An empty key left behind reads like the missing one it replaced, so the keys are compared too.
        Assert.Empty(fx.Registry.Keys().Except(keys));
        Assert.Null(fx.Store.Get(id));
    }

    [Fact]
    public void MostPolicyTweaksAreCovered()
    {
        var count = TweakCatalog.Current.Tweaks.Count(t => !t.Hidden && t.Actions.Count > 0 && t.Actions.All(IsSandboxable));
        Assert.True(count >= 120, $"only {count} tweaks are checked");
    }

    [Fact]
    public async Task AccessibilityShortcutsChangeOnlyTheShortcutBit()
    {
        using var fx = new EngineFixture();
        var t = TweakCatalog.Current.Tweaks.Single(x => x.Id == "input.accessibilityShortcutsOff");
        var facts = FactsFor(t);
        fx.Accessibility.Flags[AccessibilityFeature.StickyKeys] = 511; // Sticky Keys itself on: stays on

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, facts, Options)).Outcome);
        Assert.Equal(507u, fx.Accessibility.Flags[AccessibilityFeature.StickyKeys]);
        Assert.Equal(122u, fx.Accessibility.Flags[AccessibilityFeature.FilterKeys]);
        Assert.Equal(58u, fx.Accessibility.Flags[AccessibilityFeature.ToggleKeys]);

        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(511u, fx.Accessibility.Flags[AccessibilityFeature.StickyKeys]);
        Assert.Equal(126u, fx.Accessibility.Flags[AccessibilityFeature.FilterKeys]);
        Assert.Equal(62u, fx.Accessibility.Flags[AccessibilityFeature.ToggleKeys]);
    }

    [Fact]
    public void AccessibilityShortcutsAreUnsupportedForAnotherAccount()
    {
        using var fx = new EngineFixture();
        fx.Accessibility.Unavailable = true;
        var t = TweakCatalog.Current.Tweaks.Single(x => x.Id == "input.accessibilityShortcutsOff");
        Assert.Equal(TweakState.Unsupported, fx.Engine.DetectState(t, FactsFor(t)));
    }

    [Fact]
    public void BrowserFactsComeFromAppPaths()
    {
        using var fx = new EngineFixture();
        var profile = new HardwareProfile { Os = new BuildInfo(26300, 0, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null) };
        var none = FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, fx.Registry);
        Assert.Equal(false, none.Get("browser.chrome"));
        Assert.Equal(false, none.Get("browser.brave"));
        Assert.Equal(false, none.Get("browser.firefox"));
        Assert.Equal(false, none.Get("office.installed"));

        using (fx.Registry.Open(Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe", writable: true, create: true)) { }
        using (fx.Registry.Open(Hive.User, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\brave.exe", writable: true, create: true)) { }
        using (fx.Registry.Open(Hive.User, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\firefox.exe", writable: true, create: true)) { }
        using (fx.Registry.Open(Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\excel.exe", writable: true, create: true)) { }
        var both = FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, fx.Registry);
        Assert.Equal(true, both.Get("browser.chrome"));
        Assert.Equal(true, both.Get("browser.brave"));
        Assert.Equal(true, both.Get("browser.firefox"));
        Assert.Equal(true, both.Get("office.installed"));
    }

    /// <summary>
    /// The policy stops recording but leaves the user's own switch on: with it, nothing records. Microsoft lists the
    /// policy for Pro and higher only, so on Home the switch alone counts.
    /// </summary>
    [Theory]
    [InlineData("Professional", null, true)]
    [InlineData("Professional", 1, true)]
    [InlineData("Professional", 0, false)]
    [InlineData("Core", 0, true)]
    public void BackgroundRecordingRunsOnlyWithoutThePolicyAgainstIt(string edition, int? policy, bool recording)
    {
        using var fx = new EngineFixture();
        var profile = new HardwareProfile { Os = new BuildInfo(26300, 0, "26H2", edition, "Windows 11", CpuArchitecture.X64, false, null) };
        using (var k = fx.Registry.Open(Hive.User, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", writable: true, create: true)!)
            k.SetValue("HistoricalCaptureEnabled", 1, Microsoft.Win32.RegistryValueKind.DWord);
        if (policy is { } p)
            using (var k = fx.Registry.Open(Hive.Machine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", writable: true, create: true)!)
                k.SetValue("AllowGameDVR", p, Microsoft.Win32.RegistryValueKind.DWord);
        Assert.Equal(recording, FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, fx.Registry).Get("gamedvr.backgroundRecording"));
    }

    /// <summary>Hardware scheduling is offered unless every graphics card is an Arc A-Series one, which does not support it.</summary>
    [Theory]
    [InlineData(false, "Intel(R) Arc(TM) A770 Graphics")]
    [InlineData(false, "Intel(R) Arc(TM) Pro A60 Graphics")]
    [InlineData(true, "Intel(R) Arc(TM) B580 Graphics")]
    [InlineData(true, "Intel(R) Arc(TM) Pro B50 Graphics")]
    [InlineData(true, "Intel(R) Arc(TM) A380 Graphics", "NVIDIA GeForce RTX 4070")]
    [InlineData(true, "NVIDIA GeForce RTX 4070")]
    public void HardwareSchedulingNeedsACardThatSupportsIt(bool supported, params string[] cards)
    {
        var profile = new HardwareProfile
        {
            Os = TestData.Os(),
            Gpus = cards.Select(n => TestData.Gpu(n, n.StartsWith("Intel", StringComparison.Ordinal) ? Vendor.Intel : Vendor.Nvidia, null)).ToList(),
        };
        Assert.All(profile.Gpus, g => Assert.Equal(GpuKind.Discrete, g.Kind));
        Assert.Equal(supported, FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, null).Get("gpu.supportsHags"));
    }

    [Fact]
    public void WidgetsPolicyOnlyWithoutTheUserChoiceProtectionDriver()
    {
        using var fx = new EngineFixture();
        var profile = new HardwareProfile { Os = new BuildInfo(26300, 0, "26H2", "Core", "Windows 11 Home", CpuArchitecture.X64, false, null) };
        var widgets = TweakCatalog.Current.Tweaks.Single(x => x.Id == "background.widgetsOff");
        Assert.Equal(false, FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, fx.Registry).Get("ucpd.running"));

        const string service = @"SYSTEM\CurrentControlSet\Services\UCPD";
        using (var k = fx.Registry.Open(Hive.Machine, service, writable: true, create: true)!) k.SetValue("Start", 1, Microsoft.Win32.RegistryValueKind.DWord);
        var running = FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, fx.Registry);
        Assert.Equal(true, running.Get("ucpd.running"));
        Assert.Equal(TweakState.NotApplicable, fx.Engine.DetectState(widgets, running));

        using (var k = fx.Registry.Open(Hive.Machine, service, writable: true)!) k.SetValue("Start", 4, Microsoft.Win32.RegistryValueKind.DWord);
        Assert.Equal(false, FactsBuilder.Build(profile, [], Catalog.CatalogData.Current, fx.Registry).Get("ucpd.running"));
    }
}
