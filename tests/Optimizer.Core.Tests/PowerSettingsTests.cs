using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Power;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>Every setting of the active power plan: what is read, which values are written, and each side as a change that undoes on its own.</summary>
public class PowerSettingsTests
{
    private static readonly Facts Pc = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };

    private static PowerPlan Read(EngineFixture fx, string language = "en") => PowerSettings.Read(fx.Power, fx.PowerSettings, TweakCatalog.Current, language)!;

    private static PowerSetting Boost(EngineFixture fx) => Read(fx).Find(FakePowerSettings.Processor, FakePowerSettings.Boost)!;

    private static PowerSetting CheckTime(EngineFixture fx) => Read(fx).Find(FakePowerSettings.Processor, FakePowerSettings.CheckTime)!;

    private static EngineFixture Fixture()
    {
        var fx = new EngineFixture();
        fx.PowerSettings.Describes = true;
        foreach (var (setting, ac, dc) in new[] { (FakePowerSettings.Boost, 1u, 0u), (FakePowerSettings.CheckTime, 15u, 30u) })
        {
            fx.Power.Ac[(fx.Power.Active, FakePowerSettings.Processor, setting)] = ac;
            fx.Power.Dc[(fx.Power.Active, FakePowerSettings.Processor, setting)] = dc;
        }
        return fx;
    }

    [Fact]
    public void ThePlanHasEverySettingWithItsValuesAndDefaults()
    {
        using var fx = Fixture();
        fx.PowerSettings.Shipped[FakePowerSettings.Boost] = (2, 0);
        var plan = Read(fx, "de");
        Assert.Equal(("Balanced", FakePower.Balanced, null), (plan.Name, plan.Type, plan.MadeBy));
        Assert.Equal(["de"], fx.PowerSettings.Languages);
        // The settings outside every group come last, under a name of our own: Windows has none.
        Assert.Equal(Labels.Current.Get("de", "powerPlan.noGroup"), plan.Groups[^1].Name);
        Assert.Equal(5, plan.Settings.Count());

        var boost = plan.Find(FakePowerSettings.Processor, FakePowerSettings.Boost)!;
        Assert.Equal((new PowerValue(1, 2, false), new PowerValue(0, 0, false)), (boost.Mains, boost.Battery));
        Assert.True(boost.Mains.DiffersFromDefault);
        Assert.False(boost.Battery.DiffersFromDefault);
        Assert.Equal(("Enabled", "15 Milliseconds"), (boost.Info.Text(1), plan.Find(FakePowerSettings.Processor, FakePowerSettings.CheckTime)!.Info.Text(15)));
    }

    /// <summary>A plan whose type Windows does not say has no default to compare with, and none is made up.</summary>
    [Fact]
    public void WithoutATypeThereIsNoDefault()
    {
        using var fx = Fixture();
        fx.PowerSettings.Shipped[FakePowerSettings.Boost] = (2, 0);
        fx.PowerSettings.Type = null;
        Assert.Equal(new PowerValue(1, null, false), Boost(fx).Mains);
        Assert.False(Boost(fx).Mains.DiffersFromDefault);
    }

    [Fact]
    public void ASettingNamesTheTweaksThatWriteIt()
    {
        using var fx = Fixture();
        var writers = Boost(fx).Writers;
        Assert.Contains(new PowerWriter("power.turboRestore", 2, null), writers);
        Assert.Contains(writers, w => w.TweakId == "quiet.boostOff");
        Assert.Empty(CheckTime(fx).Writers);
        // Every power setting of the catalog is found by its GUID, whichever way the catalog names it.
        Assert.All(writers, w => Assert.NotNull(TweakCatalog.Current.Get(w.TweakId)));
    }

    [Fact]
    public void AValueIsCheckedBeforeItIsWritten()
    {
        using var fx = Fixture();
        var time = CheckTime(fx);
        Assert.Null(time.Refuses(battery: false, 5000));
        Assert.Equal(PowerRefusal.NotAccepted, time.Refuses(battery: false, 5001));
        Assert.Equal(PowerRefusal.NotAccepted, time.Refuses(battery: false, 0));
        Assert.Null(PowerSettings.Tweak(time, battery: false, 0));
        Assert.Equal(PowerRefusal.NotAccepted, Boost(fx).Refuses(battery: true, 3));
        Assert.Equal(PowerRefusal.ValuesUnknown, Read(fx).Find(FakePowerSettings.Processor, FakePowerSettings.Unstated)!.Locked(battery: false));

        fx.PowerSettings.Policies.Add((FakePowerSettings.CheckTime, true));
        Assert.Equal(PowerRefusal.ByPolicy, CheckTime(fx).Locked(battery: true));
        Assert.Null(CheckTime(fx).Locked(battery: false));
        Assert.True(CheckTime(fx).Battery.ByPolicy);
        Assert.Null(PowerSettings.Tweak(CheckTime(fx), battery: true, 100));

        fx.Power.SchemeNames.Remove(fx.Power.Active);
        Assert.Equal(PowerRefusal.NotRead, CheckTime(fx).Locked(battery: false));
    }

    [Theory]
    [InlineData(10u, 100u, 10u, 30u, true)]
    [InlineData(10u, 100u, 10u, 35u, false)]
    [InlineData(5u, 100u, 10u, 15u, true)]
    [InlineData(0u, uint.MaxValue, 0u, uint.MaxValue, true)]
    public void ARangeCountsItsStepsFromTheLowestValue(uint min, uint max, uint step, uint value, bool holds) =>
        Assert.Equal(holds, new PowerSettingRange(min, max, step, "").Holds(value));

    [Fact]
    public async Task EachSideUndoesOnItsOwn()
    {
        using var fx = Fixture();
        var mains = PowerSettings.Tweak(CheckTime(fx), battery: false, 100)!;
        var battery = PowerSettings.Tweak(CheckTime(fx), battery: true, 200)!;
        Assert.NotEqual(mains.Id, battery.Id);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(mains, Pc, Options)).Outcome);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(battery, Pc, Options)).Outcome);
        Assert.Equal((100u, 200u), (CheckTime(fx).Mains.Now, CheckTime(fx).Battery.Now));

        // A second value keeps the original of the first.
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(PowerSettings.Tweak(CheckTime(fx), battery: false, 500)!, Pc, Options)).Outcome);
        Assert.Equal(15u, PowerChoices.Original(fx.Store.Get(mains.Id), fx.Power, battery: false));
        Assert.True(fx.Engine.Revert(mains).Success);
        Assert.Equal((15u, 200u), (CheckTime(fx).Mains.Now, CheckTime(fx).Battery.Now));
        Assert.True(fx.Engine.Revert(battery).Success);
        Assert.Equal(30u, CheckTime(fx).Battery.Now);
    }

    /// <summary>The page Power and sleep offers four of these settings too: one value has one change, whichever page made it.</summary>
    [Fact]
    public void ATimeOfPowerAndSleepIsTheSameChangeOnBothPages()
    {
        using var fx = Fixture();
        var sleep = Read(fx).Find(PowerAliases.Resolve("SUB_SLEEP"), PowerAliases.Resolve("STANDBYIDLE"))!;
        var t = PowerSettings.Tweak(sleep, battery: true, 1800)!;
        Assert.Equal((PowerChoices.IdFor(PowerChoiceKind.Sleep, true), PowerChoices.DocId), (t.Id, t.DocId));
        Assert.Equal(t.Id, PowerSettings.IdFor(sleep.Info, battery: true));
        Assert.True(PowerSettings.IsOwn(t.Id));
        Assert.True(PowerSettings.IsOwn(PowerSettings.IdFor(CheckTime(fx).Info, battery: true)));
        Assert.False(PowerSettings.IsOwn("power.turboRestore"));
    }

    /// <summary>A tweak that is on and writes the setting has to be undone first: two changes of one value would undo each other.</summary>
    [Fact]
    public async Task ASettingATweakWroteIsLeftToThatTweak()
    {
        using var fx = Fixture();
        var turbo = new TweakDefinition { Id = "test.boost", Category = "Power", Impact = new ImpactInfo(), Actions = [new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2 }] };
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(turbo, Pc, Options)).Outcome);
        Assert.Equal(ApplyOutcome.Blocked, (await fx.Engine.ApplyAsync(PowerSettings.Tweak(Boost(fx), battery: false, 0)!, Pc, Options)).Outcome);
        // The other side is not the tweak's.
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(PowerSettings.Tweak(Boost(fx), battery: true, 1)!, Pc, Options)).Outcome);
    }

    /// <summary>A policy that came after the page was read: the plan's value no longer counts, so the engine does not write it.</summary>
    [Fact]
    public async Task APolicyThatCameLaterStopsTheChange()
    {
        using var fx = Fixture();
        var t = PowerSettings.Tweak(CheckTime(fx), battery: false, 100)!;
        fx.PowerSettings.Policies.Add((FakePowerSettings.CheckTime, false));
        Assert.True(fx.Engine.IsLeftToPolicy(t, Pc));
        Assert.Equal(ApplyOutcome.Blocked, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        Assert.Equal(15u, CheckTime(fx).Mains.Now);
        // The battery side has no policy.
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(PowerSettings.Tweak(CheckTime(fx), battery: true, 100)!, Pc, Options)).Outcome);
    }

    [Fact]
    public void TheConfirmationSpeaksAsWindowsDoes()
    {
        using var fx = Fixture();
        var boost = Assert.Single(fx.Engine.Preview(PowerSettings.Tweak(Boost(fx), battery: false, 2)!));
        Assert.Equal(("Enabled", "Aggressive"), (Labels.Current.Display("en", boost.Before), Labels.Current.Display("en", boost.After)));
        Assert.Equal(TargetText.Of("target.powerSettingNamed", "Balanced", "Processor performance boost mode", FakePowerSettings.Boost.ToString()), boost.Label);
        var time = Assert.Single(fx.Engine.Preview(PowerSettings.Tweak(CheckTime(fx), battery: true, 100)!));
        Assert.Equal(("30 Milliseconds", "100 Milliseconds"), (Labels.Current.Display("en", time.Before), Labels.Current.Display("en", time.After)));
        var both = Assert.Single(fx.Engine.Preview(new TweakDefinition { Id = "test.both", Category = "Power", Impact = new ImpactInfo(), Actions = [new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2, Dc = 1 }] }));
        Assert.Equal(("Enabled, on battery Disabled", "Aggressive, im Akkubetrieb Enabled"), (Labels.Current.Display("en", both.Before), Labels.Current.Display("de", both.After)));
    }

    [Theory]
    [InlineData("en", "Processor performance time check interval, on battery")]
    [InlineData("de", "Processor performance time check interval, im Akkubetrieb")]
    public void TheChangeIsNamedByItsSettingAndSide(string lang, string name)
    {
        using var fx = Fixture();
        Assert.Equal(name, Labels.Current.Subject(lang, PowerSettings.Tweak(CheckTime(fx), battery: true, 100)!.Subject!));
        Assert.Equal("@odd name", Labels.Current.Subject(lang, "@odd name"));
        Assert.Equal(Labels.Current.Get(lang, "powerChoice.SleepAc"), Labels.Current.Subject(lang, PowerChoices.Tweak(PowerChoiceKind.Sleep, false, 0).Subject!));
    }

    [Fact]
    public void ValuesAreReadAgainWithoutTheTexts()
    {
        using var fx = Fixture();
        var plan = Read(fx);
        fx.Power.Ac[(fx.Power.Active, FakePowerSettings.Processor, FakePowerSettings.CheckTime)] = 77;
        fx.PowerSettings.Policies.Add((FakePowerSettings.CheckTime, true));
        var again = PowerSettings.WithValues(plan, fx.Power, fx.PowerSettings)!.Find(FakePowerSettings.Processor, FakePowerSettings.CheckTime)!;
        Assert.Equal((77u, true), (again.Mains.Now, again.Battery.ByPolicy));
        Assert.Single(fx.PowerSettings.Languages);
        fx.Power.Active = FakePower.High;
        Assert.Null(PowerSettings.WithValues(plan, fx.Power, fx.PowerSettings));
    }

    /// <summary>A plan a tweak created is that tweak's: undoing it deletes the plan with everything set in it.</summary>
    [Fact]
    public void APlanATweakMadeNamesTheTweak()
    {
        using var fx = Fixture();
        var (tweak, action) = TweakCatalog.Current.Tweaks.SelectMany(t => t.Actions.OfType<PowerSchemeAction>().Select(a => (t, a))).First(x => x.a is { DuplicateFrom: not null, Name: not null });
        fx.Power.Active = fx.Power.Duplicate(FakePower.High, action.Name!);
        Assert.Equal(tweak.Id, Read(fx).MadeBy);
    }

    /// <summary>A caution only for a value it is about, with its sentence in both languages and the page that says so.</summary>
    [Fact]
    public void ACautionBelongsToAValue()
    {
        using var fx = Fixture();
        var password = Read(fx).Find(Hardware.Probes.PowerProbe.NoSubgroup, FakePowerSettings.Password)!;
        Assert.Equal((0u, "powerCaution.noPassword"), (Assert.Single(password.Cautions).Value, password.Cautions[0].TextKey));
        Assert.Equal(password.Cautions, PowerSettings.CautionsOf(PowerSettings.Tweak(password, battery: false, 0)!));
        Assert.Empty(PowerSettings.CautionsOf(PowerSettings.Tweak(password, battery: false, 1)!));
        Assert.Empty(Boost(fx).Cautions);
        foreach (var caution in PowerSettings.Cautions)
        {
            Assert.StartsWith("https://learn.microsoft.com/", caution.Source);
            foreach (var lang in DocStore.Languages) Assert.True(Labels.Current.Has(lang, caution.TextKey), $"{lang} {caution.TextKey}");
        }
    }

    // ---------------- Changes file ----------------

    private static async Task<TransferFile> ExportedAsync(EngineFixture fx)
    {
        var changes = new[] { PowerSettings.Tweak(CheckTime(fx), battery: false, 100)!, PowerSettings.Tweak(Boost(fx), battery: true, 2)!, PowerChoices.Tweak(PowerChoiceKind.Sleep, battery: false, 0) };
        foreach (var t in changes) Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        var (file, left) = ChangeTransfer.Create(changes.Select(t => t.Id), new HashSet<string>(), TweakCatalog.Current, [], "2.1.0", "26300.1",
            new ExportSections { Power = ChangeTransfer.PowerSection(changes) });
        Assert.Equal(0, left);
        return ChangeTransfer.Parse(ChangeTransfer.Serialize(file))!;
    }

    [Fact]
    public async Task PowerSettingsMoveToAnotherPc()
    {
        using var from = Fixture();
        var file = await ExportedAsync(from);
        Assert.Equal(3, file.Power!.Count);
        Assert.Equal(3, file.Count);

        using var to = Fixture();
        var plan = ChangeTransfer.Plan(file, TweakCatalog.Current, Pc, new HashSet<string>(), new TransferTargets(null, null, null) { Power = Read(to) });
        Assert.Equal(3, plan.Together.Count);
        foreach (var t in plan.Together) Assert.Equal(ApplyOutcome.Applied, (await to.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        Assert.Equal((100u, 2u), (CheckTime(to).Mains.Now, Boost(to).Battery.Now));

        // The same file again: everything is set.
        plan = ChangeTransfer.Plan(file, TweakCatalog.Current, Pc, new HashSet<string>(), new TransferTargets(null, null, null) { Power = Read(to) });
        Assert.Equal((3, true), (plan.AlreadyOn, plan.IsEmpty));
        // Without the section the changes belong to this PC only.
        Assert.Equal(1, ChangeTransfer.Create([file.Tweaks.FirstOrDefault() ?? PowerSettings.IdFor(CheckTime(to).Info, false)], new HashSet<string>(), TweakCatalog.Current, [], "2.1.0", "1").PcSpecific);
    }

    /// <summary>The page names who changed a value: per side, and only for the plan whose values it shows.</summary>
    [Fact]
    public async Task AChangeIsKnownByItsSideAndItsPlan()
    {
        using var fx = Fixture();
        var plan = Read(fx);
        Assert.Empty(PowerSettings.ChangedBy(plan, fx.Store.All()));

        var own = PowerSettings.Tweak(Boost(fx), battery: true, 2)!;
        var turbo = TweakCatalog.Current.Get("power.turboRestore")!;
        foreach (var t in new[] { own, turbo }) Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        var by = PowerSettings.ChangedBy(plan, fx.Store.All());
        Assert.Equal(own.Id, by[(FakePowerSettings.Processor, FakePowerSettings.Boost, true)]);
        Assert.Equal(turbo.Id, by[(FakePowerSettings.Processor, FakePowerSettings.Boost, false)]);
        Assert.False(by.ContainsKey((FakePowerSettings.Processor, FakePowerSettings.CheckTime, false)));

        fx.Power.Active = FakePower.High;
        Assert.Empty(PowerSettings.ChangedBy(Read(fx), fx.Store.All()));
    }

    [Fact]
    public void TheOtherPcDecidesWhatItTakes()
    {
        using var fx = Fixture();
        fx.PowerSettings.Policies.Add((FakePowerSettings.CheckTime, false));
        var file = ChangeTransfer.Create([], new HashSet<string>(), TweakCatalog.Current, [], "2.1.0", "1", new ExportSections
        {
            Power =
            [
                new(FakePowerSettings.Processor, FakePowerSettings.CheckTime, Battery: false, 100),
                new(FakePowerSettings.Processor, FakePowerSettings.Boost, Battery: false, 9),
                new(FakePowerSettings.Processor, Guid.Parse("11111111-2222-3333-4444-555555555555"), Battery: false, 1),
                new(Hardware.Probes.PowerProbe.NoSubgroup, FakePowerSettings.Password, Battery: false, 0),
            ],
        }).File;
        var plan = ChangeTransfer.Plan(file, TweakCatalog.Current, Pc, new HashSet<string>(), new TransferTargets(null, null, null) { Power = Read(fx) });
        Assert.Empty(plan.Together);
        // No password after sleep: asked for on its own, never with the rest.
        Assert.Equal([PowerSettings.IdFor(Read(fx).Find(Hardware.Probes.PowerProbe.NoSubgroup, FakePowerSettings.Password)!.Info, false)], plan.OneByOne.Select(t => t.Id));
        Assert.Equal([SkipReason.NotAllowed, SkipReason.NotOnThisPc, SkipReason.SetByPolicy], plan.Skipped.Select(s => s.Reason).OrderBy(r => r.ToString()));
        Assert.All(plan.Skipped, s => Assert.Equal(TransferPart.PowerSetting, s.Part));
        // Without what this PC has, nothing is taken on trust.
        Assert.True(ChangeTransfer.Plan(file, TweakCatalog.Current, Pc, new HashSet<string>()).IsEmpty);
    }
}
