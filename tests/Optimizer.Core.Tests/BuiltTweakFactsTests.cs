using System.Text.Encodings.Web;
using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;
using Optimizer.Core.Power;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;
using Symptom = Optimizer.Core.Tweaks.Symptom;

namespace Optimizer.Core.Tests;

/// <summary>
/// Some changes are not in the catalog: the app builds them on the PC (fixes of the scan, startup entries, services). The
/// website has their explanation pages too and says next to each how risky it is and what it needs. It takes that from
/// website/src/lib/built-tweaks.json, which this test writes from the code that builds them: after a change there, run the
/// tests once with PCO_UPDATE_DOCS=1 and review the diff.
/// </summary>
public class BuiltTweakFactsTests
{
    private static readonly string Path = System.IO.Path.Combine(RepoPaths.Root, "website", "src", "lib", "built-tweaks.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public void TheWebsiteKnowsTheRiskOfWhatTheAppBuilds()
    {
        var byDoc = Samples().GroupBy(t => t.DocId, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList());
        var inCatalog = TweakCatalog.Current.Tweaks.Select(t => t.DocId).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(DocLint.RequiredTweakDocIds().Where(id => !inCatalog.Contains(id)).Order(StringComparer.Ordinal), byDoc.Keys);

        var expected = JsonSerializer.Serialize(byDoc.ToDictionary(x => x.Key, x => FactsOf(x.Value)), Options) + "\n";
        var text = File.Exists(Path) ? File.ReadAllText(Path).Replace("\r\n", "\n") : "";
        if (Environment.GetEnvironmentVariable("PCO_UPDATE_DOCS") == "1" && expected != text) File.WriteAllText(Path, text = expected);
        Assert.True(expected == text, "website/src/lib/built-tweaks.json is out of date: run the tests once with PCO_UPDATE_DOCS=1");
    }

    /// <summary>
    /// "Something is not working?" lists the changes that can affect it. What the catalog does not know said nothing: with
    /// Tunero's own limit of 141 FPS on, "Games run slower" found that no active change is known to affect it.
    /// </summary>
    [Fact]
    public void EveryBuiltChangeNamesWhatItCanAffect()
    {
        var samples = Samples().ToList();
        // The app's own task starts Tunero, and the template for new accounts touches none that exists.
        Assert.Equal(new[] { NewUserDefaults.Id, ReapplyTask.TweakId }.Order(StringComparer.Ordinal),
            samples.GroupBy(t => t.DocId, StringComparer.Ordinal).Where(g => g.All(t => t.CanAffect.Count == 0)).Select(g => g.Key).Order(StringComparer.Ordinal));
        Assert.Empty(samples.SelectMany(DocLint.CheckSideEffects));
        // A page without an entry would be silent again.
        Assert.Equal(samples.Select(t => t.DocId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), SideEffects.Pages.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(TweakCatalog.Current.Tweaks, t => SideEffects.Pages.Contains(t.DocId));
    }

    /// <summary>
    /// "Files, folders or cloud storage" named no change after OneDrive no longer started: a program that keeps a folder in step
    /// with its cloud storage does so only while it runs.
    /// </summary>
    [Theory]
    [InlineData("OneDrive", true)]
    [InlineData("GoogleDriveFS", true)]
    [InlineData("com.squirrel.Dropbox", true)]
    [InlineData("Steam", false)]
    public void ACloudProgramThatNoLongerStartsCanAffectFiles(string name, bool files)
    {
        foreach (var kind in new[] { StartupKind.RunKey, StartupKind.StartupFolder })
        {
            var entry = StartupEntries().First(e => e.Kind == kind) with { Name = name };
            Assert.Equal(files, StartupTweaks.Set(entry, enabled: false)!.CanAffect.Contains(Symptom.Files));
            Assert.Empty(StartupTweaks.Set(entry, enabled: true)!.CanAffect);
        }
    }

    /// <summary>One page, more than one kind of change: the values decide.</summary>
    [Fact]
    public void TheValuesDecideWhatAChangeCanAffect()
    {
        var game = new InstalledGame("Game", "Steam", @"D:\Game", @"D:\Game\game.exe");
        List<Symptom> Profile(GameProfileChoice choice, bool gsync) =>
            NvidiaGameProfile.Build(game, game.Executables, NvidiaGameProfile.ForChoice(choice, new GameDisplay(144, gsync), reflex: null)).CanAffect;
        Assert.Equal([Symptom.Performance], Profile(GameProfileChoice.NoTearing, gsync: true));
        Assert.Equal([Symptom.Performance], Profile(GameProfileChoice.NoTearing, gsync: false));
        Assert.Equal([Symptom.Display, Symptom.Heat], Profile(GameProfileChoice.LowestDelay, gsync: true));

        // Raising a limit or taking it away makes no game slower.
        Assert.Equal([Symptom.Heat], RuntimeFixes.NvidiaGlobalReset([Nvapi.SettingFrameRateLimiter], 141).CanAffect);
        Assert.Equal([Symptom.Network], DeviceTweaks.MsiMode(new MsiDevice(@"PCI\VEN_8086&DEV_15F3\3&1", "Network adapter", "nic", 0x3, 1, null)).CanAffect);
        Assert.Equal([Symptom.Sleep, Symptom.Heat], PowerChoices.Tweak(PowerChoiceKind.Lid, battery: true, 0).CanAffect);
        Assert.Equal([Symptom.Sleep], PowerChoices.Tweak(PowerChoiceKind.Lid, battery: true, 1).CanAffect);

        PowerSettingAction Power(string group, string setting) => new() { Subgroup = group, Setting = setting, Ac = 0 };
        List<Symptom> Setting(PowerSettingAction action) => new TweakDefinition { Id = "power.setting.test.ac", Docs = PowerSettings.DocId, Category = PowerSettings.Category, Impact = new ImpactInfo(), Actions = [action] }.CanAffect;
        Assert.Equal([Symptom.Performance, Symptom.Heat], Setting(Power("SUB_PROCESSOR", "PERFBOOSTMODE")));
        Assert.Equal([Symptom.Sleep], Setting(Power("SUB_SLEEP", "RTCWAKE")));
        Assert.Equal([Symptom.SignIn], Setting(Power("fea3413e-7e05-4911-9a71-700331f1c294", "0e796bdb-100d-47d6-a2d5-f7d2daa51f51")));

        // Switched back on, nothing is missing.
        foreach (var entry in StartupEntries())
            if (StartupTweaks.Set(entry, enabled: true) is { } on) Assert.Empty(on.CanAffect);
        Assert.Empty(OptionalFeatureAction.Tweak(new FeatureEntry { Name = "Feature", Title = "Feature" }, true).CanAffect);
        Assert.Empty(OptionalCapabilityAction.Tweak(new FeatureEntry { Name = "Capability~~~~0.0.1.0", Title = "Capability", Capability = true }, true).CanAffect);
        Assert.Empty(ProgramPriority.RemoveTweak("game.exe").CanAffect);
    }

    /// <summary>1.8.5 kept the definition of a built change with its backup, without this field: the change is still active after the update.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(""" "canAffect": [], """)]
    public void AChangeAnEarlierVersionMadeNamesItToo(string field)
    {
        var stored = JsonSerializer.Deserialize<TweakDefinition>(
            $$"""{ "id": "fix.nvidiaGsyncSetup", "docs": "fix.nvidiaGsyncSetup", {{field}} "category": "Fixes", "impact": {}, "actions": [] }""", TweakCatalog.JsonOptions)!;
        Assert.Equal([Symptom.Performance], stored.CanAffect);
    }

    /// <summary>What holds for every change with this page, and what only for some.</summary>
    private static SortedDictionary<string, object> FactsOf(IReadOnlyList<TweakDefinition> tweaks)
    {
        var facts = new SortedDictionary<string, object>(StringComparer.Ordinal)
        {
            ["risk"] = tweaks.Select(t => t.EffectiveRisk).Distinct().Order().Select(r => r.ToString().ToLowerInvariant()).ToList(),
        };
        void Add(string name, Func<TweakDefinition, bool> has)
        {
            if (tweaks.Any(has)) facts[name] = tweaks.All(has) ? "always" : "sometimes";
        }
        Add("restart", t => t.Restart || t.Actions.Any(a => a.TakesEffectAfterRestart));
        Add("signOut", t => t.SignOut);
        Add("bootCritical", t => t.IsBootCritical);
        Add("preview", t => t.Preview);
        Add("undocumented", t => t.Undocumented);
        if (tweaks.SelectMany(t => t.Fixes).Distinct(StringComparer.Ordinal).ToList() is { Count: > 0 } fixes) facts["fixes"] = fixes;
        if (tweaks.Max(t => t.ImpactOverrides.Select(o => o.Gaming).Append(t.Impact.Gaming).Max()) is > 0 and var impact) facts["impact"] = impact;
        return facts;
    }

    /// <summary>At least one change per page, and one more for each case in which the code decides differently.</summary>
    private static IEnumerable<TweakDefinition> Samples()
    {
        var game = new InstalledGame("Game", "Steam", @"D:\Game", @"D:\Game\game.exe");
        yield return RuntimeFixes.RefreshRate(TestData.Display("Display", 60, 144));
        yield return RuntimeFixes.GpuPreference([game]);
        yield return RuntimeFixes.NvidiaGlobalReset([Nvapi.SettingFrameRateLimiter]);
        yield return RuntimeFixes.NvidiaFrameCap(141);
        yield return RuntimeFixes.NvidiaGsyncSetup(141);
        yield return RuntimeFixes.DlssModel([new DlssOverride("global", null, 13)]);
        yield return RuntimeFixes.PowerModeBestPerformance();
        yield return RuntimeFixes.EthernetAuto(new NicDetail("{1E2F708A-35FE-4B75-AA24-30EDD75652D3}", "Ethernet", "I219-V", "Ethernet", true, 100_000_000, 1000, null,
            new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>()));
        foreach (var leftover in CatalogData.Current.Leftovers.Entries)
            if (LeftoverFixes.For(leftover.Group, [leftover]) is { } reset) yield return reset;

        var device = new MsiDevice(@"PCI\VEN_10DE&DEV_1F02\4&1", "Graphics card", "gpu", 0x3, 1, null);
        yield return DeviceTweaks.MsiMode(device);
        yield return DeviceTweaks.MsiMode(device with { Kind = "nic" });
        yield return DeviceTweaks.InterruptAffinity(device, 4);
        yield return DeviceTweaks.NvidiaGameMaxPerformance(game);
        foreach (var choice in Enum.GetValues<GameProfileChoice>())
            yield return NvidiaGameProfile.Build(game, game.Executables, NvidiaGameProfile.ForChoice(choice, new GameDisplay(144, true), reflex: null));

        foreach (var entry in StartupEntries())
        {
            if (StartupTweaks.Set(entry, enabled: false) is { } off) yield return off;
            if (StartupTweaks.Set(entry, enabled: true) is { } on) yield return on;
            if (StartupTweaks.Delete(entry) is { } deleted) yield return deleted;
        }

        foreach (var note in new[] { null, new ServiceNote { Mode = ServiceMode.Warn } })
        foreach (var start in new[] { ServiceStart.Manual, ServiceStart.Disabled })
            if (ServiceManager.Change(new ServiceRow("VendorUpdater", "Vendor Updater", null, ServiceStart.Automatic, false, null, @"C:\Program Files\Vendor\updater.exe", note), start) is { } service)
                yield return service;

        foreach (var hypervisor in new[] { false, true })
        foreach (var enabled in new[] { false, true })
            yield return OptionalFeatureAction.Tweak(new FeatureEntry { Name = "Feature", Title = "Feature", Hypervisor = hypervisor }, enabled);
        foreach (var installed in new[] { false, true })
            yield return OptionalCapabilityAction.Tweak(new FeatureEntry { Name = "Capability~~~~0.0.1.0", Title = "Capability", Capability = true }, installed);

        yield return ProgramPriority.Tweak("game.exe", CpuPriority.AboveNormal, lowIo: false);
        yield return ProgramPriority.RemoveTweak("game.exe");
        foreach (var kind in Enum.GetValues<PowerChoiceKind>()) yield return PowerChoices.Tweak(kind, battery: false, 0);
        foreach (var setting in PowerSettings.Read(new FakePower(), new FakePowerSettings(), TweakCatalog.Current, "en")!.Settings)
            if (PowerSettings.Tweak(setting, battery: false, setting.Info.Range?.Max ?? 0) is { } own && own.DocId == PowerSettings.DocId) yield return own;
        yield return BrokenUninstall.RemoveEntry(new DesktopProgram("Old app", null, null, null, null, @"C:\Old\uninstall.exe", null, false, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OldApp"))!;
        yield return ReapplyTask.Definition(@"C:\Program Files\Tunero\Tunero.exe", "S-1-5-21-1-2-3-1001");
        var perUser = new TweakDefinition
        {
            Id = "x", Category = "System", Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Actions = [new RegistryAction { Hive = Hive.User, Path = @"Software\X", Name = "X", Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
        };
        yield return NewUserDefaults.Build([(perUser, perUser.Actions)])!;
    }

    private static IEnumerable<StartupEntry> StartupEntries()
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", folder = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\StartUp";
        const string approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
        const string exits = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SilentProcessExit\app.exe";
        static StartupEntry Entry(StartupKind kind, string location, string? target, string name = "App") =>
            new(kind, name, @"C:\Program Files\App\app.exe", @"C:\Program Files\App\app.exe", location, Hive.Machine, true, $"{kind}:{name}") { Target = target };
        yield return Entry(StartupKind.RunKey, $@"HKLM\{run}", $@"{approved}\Run");
        yield return Entry(StartupKind.StartupFolder, folder, $@"{approved}\StartupFolder|App.lnk");
        yield return Entry(StartupKind.LogonTask, "Task Scheduler", @"\Vendor\App");
        yield return Entry(StartupKind.LogonTask, "Task Scheduler", @"\Microsoft\Windows\Maps\MapsToastTask");
        yield return Entry(StartupKind.ShellExtension, "HKLM", "{11111111-2222-3333-4444-555555555555}");
        yield return Entry(StartupKind.Service, "HKLM", "VendorUpdater");
        // One the service list warns about.
        yield return Entry(StartupKind.Service, "HKLM", CatalogData.Current.Services.Services.First(s => s.Mode == ServiceMode.Warn).Name);
        yield return Entry(StartupKind.ImageHijack, "HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\app.exe");
        yield return Entry(StartupKind.SilentProcessExit, $@"HKLM\{exits}", null);
        var place = StartupScanner.AddOnKeyPlaces[0];
        yield return Entry(StartupKind.ExplorerAddOn, $@"HKLM\{place}", $@"{place}\App");
    }
}
