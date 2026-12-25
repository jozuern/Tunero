using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// On a PC an organization manages, a value under a Policies key that Tunero did not write is the organization's: no way to
/// apply a change writes over it. A value Tunero wrote itself stays its own, to change and to undo.
/// </summary>
public sealed class OrganizationPolicyTests : IDisposable
{
    private const string Block = "block.policy";
    private static readonly ApplyOptions Options = new() { ExpertMode = true, AcknowledgeAntiCheat = true, ContinueWithoutRestorePoint = true };
    private static readonly TweakDefinition Ads = TweakCatalog.Current.Get("privacy.advertisingIdOff")!;

    private readonly EngineFixture _fx = new();
    private readonly ChangeSession _session;

    public OrganizationPolicyTests()
    {
        _fx.RestorePoints.Enabled = false;
        _session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock);
    }

    public void Dispose() => _fx.Dispose();

    private static Facts Managed(TweakDefinition t, bool managed = true) => CatalogRoundTripTests.FactsFor(t).Set("device.managed", managed);

    private static bool IsPolicy(RegistryAction a) => a.Path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase);

    private static RegistryAction PolicyOf(TweakDefinition t) => t.Actions.OfType<RegistryAction>().First(IsPolicy);

    /// <summary>What an organization could have set there: neither what the tweak writes nor Windows' default.</summary>
    private void OrganizationSets(RegistryAction a, uint number = 77)
    {
        var (kind, data) = a.Kind is "dword" or "qword" ? (a.Kind, number.ToString(System.Globalization.CultureInfo.InvariantCulture)) : ("string", "set by the organization");
        RegistryValue.Write(_fx.Registry, a.Hive, a.Path, a.Name, kind, data);
    }

    private static TweakDefinition Test(string id, params (string Name, int Value)[] values) => new()
    {
        Id = id, Docs = id, Category = "Test", Hidden = true, Risk = Risk.Safe, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [.. values.Select(v => new RegistryAction
        {
            Hive = Hive.Machine, Path = @"SOFTWARE\Policies\PCOTest", Name = v.Name, Kind = "dword", Value = JsonSerializer.SerializeToElement(v.Value),
        })],
    };

    public static TheoryData<string> PolicyTweaks()
    {
        var data = new TheoryData<string>();
        foreach (var t in TweakCatalog.Current.Tweaks.Where(t => t.Actions.OfType<RegistryAction>().Any(IsPolicy))) data.Add(t.Id);
        return data;
    }

    /// <summary>Every tweak of the catalog with a policy, one by one and in a batch, and "Set back to Windows default" of it.</summary>
    [Theory]
    [MemberData(nameof(PolicyTweaks))]
    public async Task NoChangeWritesOverAPolicyOfTheOrganization(string id)
    {
        var t = TweakCatalog.Current.Get(id)!;
        var facts = Managed(t);
        var a = PolicyOf(t);
        OrganizationSets(a);
        var before = a.Read(_fx.Context)!;

        var status = _fx.Engine.Detect(t, facts);
        Assert.Equal(TweakState.EnforcedByPolicy, status.State);
        Assert.Equal(Block, Assert.Single(status.Blocks, b => b.ReasonKey == Block).ReasonKey);
        foreach (var change in new[] { t, WindowsDefaults.Build(t) }.OfType<TweakDefinition>())
        {
            var result = await _fx.Engine.ApplyAsync(change, facts, Options);
            Assert.Equal(ApplyOutcome.Blocked, result.Outcome);
            Assert.Contains(result.Blocks!, b => b.ReasonKey == Block);
            if (change.IsBatchSafe) Assert.Equal(ApplyOutcome.Blocked, Assert.Single(await _fx.Engine.ApplyBatchAsync([change], facts, Options)).Result.Outcome);
            Assert.True(before.SameAs(a.Read(_fx.Context)!));
            Assert.Null(_fx.Store.Get(change.Id));
        }
    }

    /// <summary>The same value on a PC nobody manages comes from another tool or the user: it can be changed as before.</summary>
    [Fact]
    public async Task OnAPcOfItsOwnTheValueCanBeChanged()
    {
        OrganizationSets(PolicyOf(Ads));
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(Ads, Managed(Ads, managed: false), Options)).Outcome);
    }

    /// <summary>Set by the organization to what the tweak writes, it is simply on, and "Set back to Windows default" is refused.</summary>
    [Fact]
    public async Task APolicyThatIsAlreadyWhatTheTweakWantsIsOn()
    {
        await _fx.Engine.ApplyAsync(Ads, Managed(Ads), Options);
        _fx.Store.Archive(Ads.Id);

        var status = _fx.Engine.Detect(Ads, Managed(Ads));
        Assert.Equal((TweakState.Applied, true), (status.State, status.HeldByPolicy));
        Assert.DoesNotContain(status.Blocks, b => b.ReasonKey == Block);
        Assert.Equal(ApplyOutcome.NothingToDo, (await _fx.Engine.ApplyAsync(Ads, Managed(Ads), Options)).Outcome);
        Assert.Equal(ApplyOutcome.Blocked, (await _fx.Engine.ApplyAsync(WindowsDefaults.Build(Ads)!, Managed(Ads), Options)).Outcome);
        Assert.True(PolicyOf(Ads).Read(_fx.Context)!.Existed);
    }

    /// <summary>What Tunero wrote itself is no policy of the organization: it is undone, and a later version may write another value.</summary>
    [Fact]
    public async Task ItsOwnValueStaysItsOwn()
    {
        var first = Test("test.own", ("A", 1));
        var facts = Managed(first);
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(first, facts, Options)).Outcome);
        Assert.Equal((TweakState.Applied, false), (_fx.Engine.Detect(first, facts).State, _fx.Engine.Detect(first, facts).HeldByPolicy));

        var later = Test("test.own", ("A", 2), ("B", 1));
        Assert.Equal(TweakState.NotApplied, _fx.Engine.DetectState(later, facts));
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(later, facts, Options)).Outcome);

        Assert.True(_fx.Engine.Revert(later).Success);
        Assert.All(later.Actions, a => Assert.False(a.Read(_fx.Context)!.Existed));
    }

    /// <summary>A value another change of Tunero wrote is no policy either: the reason stays the conflict between the two.</summary>
    [Fact]
    public async Task TheValueOfAnotherChangeOfTuneroIsAConflict()
    {
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(Ads, Managed(Ads), Options)).Outcome);
        var result = await _fx.Engine.ApplyAsync(WindowsDefaults.Build(Ads)!, Managed(Ads), Options);
        Assert.Equal(["block.conflict"], result.Blocks!.Select(b => b.ReasonKey));
    }

    /// <summary>A run that was cut off after its first value can be finished: what it wrote has no written value in its backup yet.</summary>
    [Fact]
    public async Task ARunThatWasCutOffCanBeFinished()
    {
        var t = Test("test.cut", ("A", 1), ("B", 1));
        await _fx.Engine.ApplyAsync(t, Managed(t), Options);
        var backup = _fx.Store.Get(t.Id)!;
        foreach (var e in backup.Entries) e.Applied = null;
        _fx.Store.Save(backup);
        RegistryValue.Delete(_fx.Registry, Hive.Machine, @"SOFTWARE\Policies\PCOTest", "B");

        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(t, Managed(t), Options)).Outcome);
    }

    /// <summary>
    /// The organization sets a value Tunero had written: it is the organization's from then on. Neither "Apply again" nor the
    /// task at sign-in writes over it, and undo leaves it and forgets the change.
    /// </summary>
    [Fact]
    public async Task APolicyThatCameLaterIsNotAppliedOver()
    {
        var facts = Managed(Ads);
        await _fx.Engine.ApplyAsync(Ads, facts, Options);
        var backup = _fx.Store.Get(Ads.Id)!;
        backup.AppliedOnVersion = "26100.1";
        _fx.Store.Save(backup);
        OrganizationSets(PolicyOf(Ads));

        var status = _fx.Engine.Detect(Ads, facts);
        Assert.Equal((TweakState.EnforcedByPolicy, true), (status.State, status.HasBackup));
        Assert.Empty(_fx.Engine.CheckDrift(facts));
        var pc = new PcSnapshot(facts, _fx.Engine.DetectAll([Ads], facts), new HashSet<string>(), []);
        Assert.Empty((await _session.ReapplyResetAsync(pc)).Results);
        Assert.Equal(ApplyOutcome.Blocked, (await _fx.Engine.ApplyAsync(Ads, facts, Options)).Outcome);

        Assert.True(_fx.Engine.Revert(Ads).Success);
        Assert.Equal("77", PolicyOf(Ads).Read(_fx.Context)!.Data);
        Assert.Null(_fx.Store.Get(Ads.Id));
    }

    /// <summary>An import names what it leaves to the organization, and does not count it as "not for this PC".</summary>
    [Fact]
    public void AnImportLeavesItOutWithTheReason()
    {
        var facts = Managed(Ads);
        OrganizationSets(PolicyOf(Ads));
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "", "", DateTimeOffset.Now, [Ads.Id, WindowsDefaults.IdFor(Ads.Id), "explorer.fileExtensions"], []);
        var plan = ChangeTransfer.Plan(file, TweakCatalog.Current, facts, new HashSet<string>(), leftToPolicy: t => _fx.Engine.IsLeftToPolicy(t, facts));
        Assert.Equal(["explorer.fileExtensions"], plan.Together.Select(t => t.Id));
        Assert.Equal([(Ads.Id, SkipReason.SetByPolicy), (WindowsDefaults.IdFor(Ads.Id), SkipReason.SetByPolicy)], plan.Skipped.Select(s => (s.Tweak!.Id, s.Reason)));
        Assert.Equal((0, 0, 0, 2), (plan.AlreadyOn, plan.NotForThisPc, plan.Unknown, plan.SetByPolicy));
    }
}
