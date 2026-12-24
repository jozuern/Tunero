using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;
using Xunit;

namespace Optimizer.Core.Tests;

public class ChangeTransferTests
{
    private static readonly TweakCatalog Catalog = TweakCatalog.Current;
    private static readonly Facts Pro = new Facts().Set("os.edition", "Professional").Set("os.build", 26300);

    [Fact]
    public void ExportKeepsAppliedCatalogTweaksAndOfferedPrioritiesOnly()
    {
        var backedUp = new[] { "explorer.fileExtensions", "privacy.telemetryOff", "startup.runkey.steam-1a2b3c4d", "priority.game-12345678" };
        var applied = new HashSet<string> { "explorer.fileExtensions", "startup.runkey.steam-1a2b3c4d" };
        var rules = new[] { new PriorityRule("game.exe", CpuPriority.High, true), new PriorityRule("other.exe", null, false, 24) };

        var (file, pcSpecific) = ChangeTransfer.Create(backedUp, applied, Catalog, rules, "0.6.9", "26300.1");

        // privacy.telemetryOff has a backup but is not on any more (undone in part): not exported.
        Assert.Equal(["explorer.fileExtensions"], file.Tweaks);
        Assert.Equal(1, pcSpecific);
        Assert.Equal([new TransferPriority("game.exe", CpuPriority.High, true)], file.Priorities);
    }

    [Fact]
    public void RoundTripThroughText()
    {
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "0.6.9", "26300.1", DateTimeOffset.Now, ["explorer.fileExtensions"], [new TransferPriority("game.exe", CpuPriority.AboveNormal, false)]);
        var read = ChangeTransfer.Parse(ChangeTransfer.Serialize(file));
        Assert.NotNull(read);
        Assert.Equal(file.Tweaks, read.Tweaks);
        Assert.Equal(file.Priorities, read.Priorities);
    }

    /// <summary>
    /// Up to 1.8.2 the classic right-click menu set one entry, since then two: on a PC that has it from before it reads as
    /// partly on, and an export for the next PC must not leave it out without a word.
    /// </summary>
    [Fact]
    public async Task AChangeThatIsOnlyPartlyInPlaceIsExported()
    {
        using var fx = new EngineFixture();
        var t = TweakCatalog.Current.Get("explorer.classicContextMenu")!;
        var older = new TweakDefinition { Id = t.Id, Category = t.Category, Impact = t.Impact, Scope = t.Scope, Actions = [t.Actions[0]] };
        await fx.Engine.ApplyAsync(older, new Facts(), new ApplyOptions { ContinueWithoutRestorePoint = true });
        var states = fx.Engine.DetectAll([t, TweakCatalog.Current.Get("explorer.fileExtensions")!], new Facts());
        Assert.Equal([TweakState.Partial, TweakState.NotApplied], states.Select(s => s.State));

        var (file, left) = ChangeTransfer.Create(fx.Store.All().Select(b => b.TweakId), ChangeTransfer.Exportable(states), TweakCatalog.Current, [], "1.8.5", "26300.1");
        Assert.Equal([t.Id], file.Tweaks);
        Assert.Equal(0, left);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"kind":"something-else","format":1,"tweaks":[],"priorities":[]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":2,"tweaks":[],"priorities":[]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":["..\\x"],"priorities":[]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[{"exe":"C:\\x\\game.exe","cpu":"High","lowIo":false}]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[{"exe":"game.exe","cpu":"Realtime","lowIo":false}]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[{"exe":"game.exe","cpu":"24","lowIo":false}]}""")]
    public void InvalidFilesAreRejected(string text) => Assert.Null(ChangeTransfer.Parse(text));

    /// <summary>A picked file is read whole only up to the size limit, which is checked on the stream that is read.</summary>
    [Fact]
    public async Task ReadingAFileChecksItsSize()
    {
        var folder = TestFolders.Create("transfer");
        try
        {
            var file = new TransferFile(ChangeTransfer.FileKind, 1, "0.6.9", "26300.1", DateTimeOffset.Now, ["explorer.fileExtensions"], []);
            var good = Path.Combine(folder, "good.tunero");
            await File.WriteAllTextAsync(good, ChangeTransfer.Serialize(file), new System.Text.UTF8Encoding(true));
            Assert.Equal(["explorer.fileExtensions"], (await ChangeTransfer.ReadFileAsync(good))!.Tweaks);

            var large = Path.Combine(folder, "large.tunero");
            await File.WriteAllTextAsync(large, new string(' ', (int)ChangeTransfer.MaxFileBytes) + ChangeTransfer.Serialize(file));
            Assert.Null(await ChangeTransfer.ReadFileAsync(large));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    [Fact]
    public void FileCanOnlySelectCatalogTweaks()
    {
        // Actions in the file are ignored: the import resolves ids in this version's catalog only.
        var text = """{"kind":"pcoptimizer-changes","format":1,"tweaks":["explorer.fileExtensions","made.up"],"priorities":[],"actions":[{"type":"registry"}]}""";
        var file = ChangeTransfer.Parse(text)!;
        var plan = ChangeTransfer.Plan(file, Catalog, Pro, new HashSet<string>());
        Assert.Equal(["explorer.fileExtensions"], plan.Together.Select(t => t.Id));
        Assert.Equal(1, plan.Unknown);
    }

    /// <summary>
    /// What a file may name is an id and nothing else: a switch or a path where an id belongs, an unknown field that carries a
    /// command, none of it reaches a plan.
    /// </summary>
    [Theory]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"installed":["--override"]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"installed":["-m C:\\x.yaml"]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"installed":["Vendor.App --location D:\\x"]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"installed":["https://example.com/a.exe"]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"installed":[null]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"existing":["..\\x"]}""")]
    [InlineData("""{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"profile":"C:\\x"}""")]
    public void OnlyIdsAreRead(string text) => Assert.Null(ChangeTransfer.Parse(text));

    [Fact]
    public void AnInstalledProgramBringsNothingButItsId()
    {
        var text = """{"kind":"pcoptimizer-changes","format":1,"tweaks":[],"priorities":[],"installed":["Mozilla.Firefox","Vendor.App","7zip.7zip"],"override":"/S","installedNames":{"Vendor.App":"Firefox"}}""";
        var list = new AppCatalog { Apps = [new AppEntry { Id = "Mozilla.Firefox", Name = "Firefox", WingetScope = "machine" }, new AppEntry { Id = "7zip.7zip", Name = "7-Zip" }] };
        var here = new TransferTargets(null, null, null) { AppList = list, InstalledIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "7ZIP.7zip" } };
        var plan = ChangeTransfer.Plan(ChangeTransfer.Parse(text)!, Catalog, Pro, new HashSet<string>(), here);
        // The app list's own entry with its reviewed scope; the other one by its id only, and not reviewed.
        Assert.Equal([("Firefox", "machine", true), ("Vendor.App", null, false)], plan.Install.Select(i => (i.App.Name, i.App.WingetScope, i.Reviewed)));
        Assert.Equal([new SkippedEntry(TransferPart.InstalledApp, "7-Zip", SkipReason.AlreadySet)], plan.Skipped);

        var without = ChangeTransfer.Plan(ChangeTransfer.Parse(text)!, Catalog, Pro, new HashSet<string>(), here with { InstalledIds = null });
        Assert.Empty(without.Install);
        Assert.All(without.Skipped, s => Assert.Equal(SkipReason.NoWinget, s.Reason));
    }

    /// <summary>Settings that were on before Tunero travel in a section of their own; the ones Windows ships that way do not.</summary>
    [Fact]
    public async Task SettingsThatWereOnAlreadyAreNamedApart()
    {
        using var fx = new EngineFixture();
        // On without Tunero: file name extensions shown. As Windows ships it: Game Mode, which is on without any value.
        Actions.RegistryValue.Write(fx.Registry, Actions.Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "dword", "0");
        var ids = new[] { "explorer.fileExtensions", "gpu.gameMode", "input.mouseAccelOff" };
        await fx.Engine.ApplyAsync(Catalog.Get("input.mouseAccelOff")!, new Facts(), new ApplyOptions { ContinueWithoutRestorePoint = true });
        var states = fx.Engine.DetectAll(ids.Select(id => Catalog.Get(id)!), new Facts());
        Assert.All(states, s => Assert.Equal(TweakState.Applied, s.State));

        var (outside, unsure) = ChangeTransfer.SetOutside(states, fx.Engine.CompareWithDefault);
        Assert.Equal(["explorer.fileExtensions"], outside);
        // No source states this default in the catalog, so it is counted as one that may be Windows' own.
        Assert.Equal(1, unsure);
        var (file, _) = ChangeTransfer.Create(["input.mouseAccelOff"], ChangeTransfer.Exportable(states), Catalog, [], "2.0.0", "26300.1", new ExportSections { Existing = outside }, "quiet");
        Assert.Equal(["input.mouseAccelOff"], file.Tweaks);
        var back = ChangeTransfer.Parse(ChangeTransfer.Serialize(file))!;
        Assert.Equal((outside[0], "quiet", 2), (back.Existing!.Single(), back.Profile, back.Count));

        var profiles = Core.Catalog.CatalogData.Current.Profiles;
        var plan = ChangeTransfer.Plan(back, Catalog, Pro, new HashSet<string>(), new TransferTargets(null, null, null) { Profiles = profiles, CurrentProfile = "gaming" });
        Assert.Equal(["explorer.fileExtensions", "input.mouseAccelOff"], plan.Together.Select(t => t.Id).Order(StringComparer.Ordinal));
        Assert.Equal(["explorer.fileExtensions"], plan.Existing);
        Assert.Equal("quiet", plan.Profile?.Id);
        Assert.Null(ChangeTransfer.Plan(back, Catalog, Pro, new HashSet<string>(), new TransferTargets(null, null, null) { Profiles = profiles, CurrentProfile = "quiet" }).Profile);
    }

    /// <summary>A setting put back to the Windows default is a change of a catalog tweak like any other, so it moves too.</summary>
    [Fact]
    public void ASettingPutBackToTheDefaultMoves()
    {
        var t = Catalog.Visible.First(x => WindowsDefaults.Offers(x) && x.IsBatchSafe && TweakEngine.AppliesTo(x, Pro));
        var id = WindowsDefaults.IdFor(t.Id);
        var (file, pcSpecific) = ChangeTransfer.Create([id, "default.made.up"], new HashSet<string> { id, "default.made.up" }, Catalog, [], "2.0.0", "26300.1");
        Assert.Equal([id], file.Tweaks);
        Assert.Equal(1, pcSpecific);
        var change = Assert.Single(ChangeTransfer.Plan(file, Catalog, Pro, new HashSet<string>()).Together);
        Assert.Equal(id, change.Id);
        Assert.Equal(WindowsDefaults.Build(t)!.Actions.Count, change.Actions.Count);
    }

    [Fact]
    public void WhatIsLeftOutIsNamedWithItsReason()
    {
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "", "", DateTimeOffset.Now, ["personalize.darkMode", "privacy.consumerFeaturesOff", "made.up"], [])
            { Services = [new TransferService("Gone\u202Eexe", Actions.ServiceStart.Manual)], Profile = "made-up" };
        var plan = ChangeTransfer.Plan(file, Catalog, Pro, new HashSet<string> { "personalize.darkMode" },
            new TransferTargets([], [], []) { Profiles = Core.Catalog.CatalogData.Current.Profiles });
        Assert.Equal(
        [
            (TransferPart.Change, "personalize.darkMode", SkipReason.AlreadySet), (TransferPart.Change, "privacy.consumerFeaturesOff", SkipReason.NotForThisPc),
            (TransferPart.Change, "made.up", SkipReason.Unknown),
            // The character that would turn the text around on screen is gone.
            (TransferPart.Service, "Goneexe", SkipReason.NotOnThisPc), (TransferPart.Profile, "made-up", SkipReason.Unknown),
        ], plan.Skipped.Select(s => (s.Part, s.Name, s.Reason)));
        Assert.Equal(NotApplicableReason.Edition, plan.Skipped[1].WhyNot);
        Assert.Equal((1, 2, 2), (plan.AlreadyOn, plan.NotForThisPc, plan.Unknown));
    }

    [Fact]
    public void PlanSortsByTheApplyRecommendedRules()
    {
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "", "", DateTimeOffset.Now,
            ["explorer.fileExtensions", "security.vbsOff", "personalize.darkMode", "privacy.consumerFeaturesOff"],
            [new TransferPriority("game.exe", CpuPriority.High, false)]);
        var plan = ChangeTransfer.Plan(file, Catalog, Pro, new HashSet<string> { "personalize.darkMode" });

        Assert.Equal(["explorer.fileExtensions"], plan.Together.Select(t => t.Id));
        // Expert and anti-cheat sensitive changes (and every start priority) need their own confirmation.
        Assert.Contains(plan.OneByOne, t => t.Id == "security.vbsOff");
        Assert.Contains(plan.OneByOne, t => t.Subject == "game.exe");
        Assert.Equal(1, plan.AlreadyOn);
        Assert.Equal(1, plan.NotForThisPc); // consumer features: Enterprise and Education only
        Assert.All(plan.Together, t => Assert.True(t.IsBatchSafe));
    }
}
