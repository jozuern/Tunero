using System.Text.Json.Nodes;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// A change somebody turned back that the user leaves as it is (<see cref="TweakBackup.LeftAt"/>): it keeps its originals, is
/// not applied again by itself and not recommended again, and the decision ends when the change is in place once more.
/// </summary>
public sealed class LeftAsItIsTests : IDisposable
{
    private const string Key = @"SOFTWARE\PCOTest\Left";
    private const string AdKey = @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", AdValue = "DisabledByGroupPolicy";
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false).Set("os.insider", false);
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };
    private static readonly TweakDefinition Ads = TweakCatalog.Current.Get("privacy.advertisingIdOff")!;

    private readonly EngineFixture _fx = new();
    private readonly ChangeSession _session;

    public LeftAsItIsTests()
    {
        _fx.RestorePoints.Enabled = false;
        _session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock);
    }

    public void Dispose() => _fx.Dispose();

    private static PcSnapshot Pc() => new(Facts, [], new HashSet<string>(), []);

    private async Task Apply(TweakDefinition t) => Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(t, Facts, Options)).Outcome);

    private void TurnBackAds() => RegistryValue.Delete(_fx.Registry, Hive.Machine, AdKey, AdValue);

    private TweakBackup Backup(string id) => _fx.Store.Get(id)!;

    private void UpdatedSince(string id)
    {
        var backup = Backup(id);
        backup.AppliedOnVersion = "26100.1";
        _fx.Store.Save(backup);
    }

    private static TweakDefinition Two(string id) => new()
    {
        Id = id, Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] }, Actions = [Reg(id + "A"), Reg(id + "B")],
    };

    private static RegistryAction Reg(string name) => new()
    {
        Hive = Hive.Machine, Path = Key, Name = name, Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(1),
    };

    private string? Value(string name) => RegistryValue.Read(_fx.Registry, Hive.Machine, Key, name) is { Existed: true } v ? v.Data : null;

    [Fact]
    public async Task LeavingIsRememberedUntilTheChangeIsAppliedAgain()
    {
        await Apply(Ads);
        TurnBackAds();
        Assert.False(_fx.Engine.Detect(Ads, Facts).LeftAsIs);
        Assert.False(Assert.Single(_fx.Engine.CheckDrift(Facts)).LeftAsIs);

        Assert.Equal([Ads.Id], await _session.SetLeftAsync([Ads.Id], left: true));

        var status = _fx.Engine.Detect(Ads, Facts);
        Assert.Equal((TweakState.RevertedByWindows, true, true), (status.State, status.LeftAsIs, status.HasBackup));
        Assert.True(Assert.Single(_fx.Engine.CheckDrift(Facts)).LeftAsIs);
        // Nothing of the change's own record is lost.
        Assert.Equal(_fx.Engine.WindowsVersion, Backup(Ads.Id).GoneOnVersion);
        Assert.NotEmpty(Backup(Ads.Id).Entries);

        await Apply(Ads);
        Assert.Null(Backup(Ads.Id).LeftAt);
        TurnBackAds();
        Assert.False(_fx.Engine.Detect(Ads, Facts).LeftAsIs);
    }

    /// <summary>The user, or a program, set the value once more: when it goes again, that is news again.</summary>
    [Fact]
    public async Task AScanThatFindsItInPlaceEndsTheDecision()
    {
        await Apply(Ads);
        TurnBackAds();
        await _session.SetLeftAsync([Ads.Id], left: true);
        RegistryValue.Write(_fx.Registry, Hive.Machine, AdKey, AdValue, "dword", "1");
        Assert.False(_fx.Engine.Detect(Ads, Facts).LeftAsIs);

        var kept = new List<string>();
        Assert.Empty(_fx.Engine.CheckDrift(Facts, keptAfterUpdate: kept));
        Assert.Equal([Ads.Id], kept);
        Assert.True(_session.NoteDrift(kept, []));
        Assert.Null(Backup(Ads.Id).LeftAt);

        TurnBackAds();
        Assert.False(Assert.Single(_fx.Engine.CheckDrift(Facts)).LeftAsIs);
    }

    /// <summary>One value of two was turned back: Undo still puts the other one back to its original.</summary>
    [Fact]
    public async Task UndoOfALeftChangeStillRestoresTheOriginals()
    {
        var t = Two("test.two");
        RegistryValue.Write(_fx.Registry, Hive.Machine, Key, "test.twoB", "dword", "7");
        await Apply(t);
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Key, "test.twoA");
        await _session.SetLeftAsync([t.Id], left: true);

        Assert.True((await _session.UndoAsync(t)).Success);
        Assert.Equal((null, "7"), (Value("test.twoA"), Value("test.twoB")));
        Assert.Null(_fx.Store.Get(t.Id));
    }

    [Fact]
    public async Task TheSignInRunLeavesItAlone()
    {
        await Apply(Ads);
        TurnBackAds();
        UpdatedSince(Ads.Id);
        Assert.True(Assert.Single(_fx.Engine.CheckDrift(Facts)).WindowsUpdatedSince);
        await _session.SetLeftAsync([Ads.Id], left: true);

        Assert.Same(BatchOutcome.Cancelled, await _session.ReapplyResetAsync(Pc()));
        Assert.Equal(TweakState.RevertedByWindows, _fx.Engine.DetectState(Ads, Facts));

        // Taken back, the run does what it did before.
        await _session.SetLeftAsync([Ads.Id], left: false);
        Assert.Equal(1, (await _session.ReapplyResetAsync(Pc())).Applied);
    }

    [Fact]
    public async Task OnlyUnderTheChangeLock()
    {
        await Apply(Ads);
        TurnBackAds();
        _fx.ChangeLock.HeldByOther = true;
        await Assert.ThrowsAsync<ChangeBusyException>(() => _session.SetLeftAsync([Ads.Id], left: true));
        Assert.Null(Backup(Ads.Id).LeftAt);
    }

    /// <summary>What a search has turned off is not turned back by anybody: there is nothing to leave.</summary>
    [Fact]
    public async Task WhatASearchHasTurnedOffCannotBeLeft()
    {
        var (gone, tested) = (Two("test.gone"), Two("test.tested"));
        await Apply(gone);
        await Apply(tested);
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Key, "test.goneA");
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Key, "test.goneB");
        await _session.SearchAsync(s => s.Start(null));
        Assert.Equal([gone.Id], await _session.SetLeftAsync([gone.Id, tested.Id], left: true));
        Assert.Null(Backup(tested.Id).LeftAt);

        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal("1", Value("test.testedA"));
        Assert.NotNull(Backup(gone.Id).LeftAt);
    }

    [Fact]
    public async Task AChangeWithoutABackupIsNotAmongTheLeftOnes()
    {
        await Apply(Ads);
        TurnBackAds();
        Assert.Equal([Ads.Id], await _session.SetLeftAsync(["gpu.gameMode", Ads.Id], left: true));
        Assert.False(File.Exists(Path.Combine(_fx.Store.BackupFolder, "gpu.gameMode.json")));
    }

    /// <summary>Files without the property are read as "not left", and a file with it stays one an older Tunero can read (format 1).</summary>
    [Fact]
    public async Task OlderBackupsAreNotLeftAndTheFormatStays()
    {
        await Apply(Ads);
        var file = Path.Combine(_fx.Store.BackupFolder, Ads.Id + ".json");
        var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        foreach (var name in json.Select(p => p.Key).Where(k => k.Equals("LeftAt", StringComparison.OrdinalIgnoreCase)).ToList()) json.Remove(name);
        File.WriteAllText(file, json.ToJsonString());
        Assert.Null(Backup(Ads.Id).LeftAt);
        TurnBackAds();
        await _session.SetLeftAsync([Ads.Id], left: true);
        Assert.Equal((1, true), (Backup(Ads.Id).Format, Backup(Ads.Id).LeftAt is not null));
    }

    /// <summary>What counts as a change of this PC, and what an export takes to another one: neither has a left change.</summary>
    [Fact]
    public async Task ALeftChangeCountsNowhereAsOneOfThisPc()
    {
        const string Mouse = "input.mouseAccelOff";
        await Apply(Ads);
        await Apply(TweakCatalog.Current.Get(Mouse)!);
        TurnBackAds();
        await _session.SetLeftAsync([Ads.Id], left: true);
        Assert.Equal([Mouse], _fx.Store.Active().Select(b => b.TweakId));
        Assert.Equal(2, _fx.Store.All().Count);
        var states = _fx.Engine.DetectAll([Ads, TweakCatalog.Current.Get(Mouse)!], Facts);
        var file = ChangeTransfer.Create(_fx.Store.All().Select(b => b.TweakId), ChangeTransfer.Exportable(states), TweakCatalog.Current, [], "2.0.0", "26300.1").File;
        Assert.Equal([Mouse], file.Tweaks);
    }

    // ---------------- recommendations ----------------

    private static TweakStatus S(string id, bool recommended, bool left) =>
        new(TweakCatalog.Current.Get(id)!, TweakState.RevertedByWindows, 1, ["none"], null, recommended, [], true) { LeftAsIs = left };

    /// <summary>A left change that would be recommended is an ignored recommendation; any other one is only a tweak that is off.</summary>
    [Fact]
    public void ALeftChangeIsARecommendationTheUserIgnores()
    {
        var gaming = CatalogData.Current.Profiles.Default;
        var reset = ProfileView.For(gaming, S("gpu.gameMode", recommended: true, left: false), Facts);
        Assert.Equal((true, false), (reset.Recommended, reset.Ignored));
        var left = ProfileView.For(gaming, S("gpu.gameMode", recommended: true, left: true), Facts);
        Assert.Equal((false, true), (left.Recommended, left.Ignored));
        Assert.False(ProfileView.For(gaming, S("gpu.gameMode", recommended: false, left: true), Facts).Ignored);

        // By a rule of the profile, not of the catalog, too.
        var battery = CatalogData.Current.Profiles.Get("battery");
        var laptop = new Facts().Set("system.laptop", true).Set("power.personality", "balanced");
        Assert.True(ProfileView.For(battery, S("battery.boostOffDc", recommended: false, left: false), laptop).Recommended);
        Assert.True(ProfileView.For(battery, S("battery.boostOffDc", recommended: false, left: true), laptop).Ignored);
    }

    [Fact]
    public void ALeftChangeIsNotOfferedAsTheFixOfAProblem()
    {
        var gaming = CatalogData.Current.Profiles.Default;
        var turbo = new Finding { Id = "F6.turbo", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 3 };
        Assert.Single(Recommendations.ForProfile(gaming, [S("power.turboRestore", false, left: false)], [turbo], Facts).Plan.Items);
        var plan = Recommendations.ForProfile(gaming, [S("power.turboRestore", false, left: true)], [turbo], Facts);
        Assert.Empty(plan.Plan.Items);
        Assert.Empty(plan.Plan.Excluded);
        Assert.True(Assert.Single(plan.Tweaks).Ignored);
        Assert.Equal(FindingStatus.Problem, Assert.Single(plan.Findings).Status);
        // Once the problem is gone it is an ordinary tweak that is off.
        Assert.False(Assert.Single(Recommendations.ForProfile(gaming, [S("power.turboRestore", false, left: true)], [turbo with { Status = FindingStatus.Ok }], Facts).Tweaks).Ignored);
    }

    /// <summary>A fix built for this PC (the refresh rate of a display) is in no tweak list: its id says that it was left.</summary>
    [Fact]
    public void ALeftFixBuiltForThisPcIsNotOfferedAgain()
    {
        var gaming = CatalogData.Current.Profiles.Default;
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        var problem = new Finding { Id = "F8.test", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 3, Fix = fix };
        var offered = Recommendations.ForProfile(gaming, [], [problem], Facts).Plan;
        Assert.Equal([fix.Id], offered.Items.Concat(offered.Excluded).Select(i => i.Tweak.Id));
        var plan = Recommendations.ForProfile(gaming, [], [problem], Facts, left: new HashSet<string> { fix.Id }).Plan;
        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.Excluded);
    }
}
