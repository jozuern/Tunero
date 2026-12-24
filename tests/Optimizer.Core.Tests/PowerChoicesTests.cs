using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>Power and sleep on the Tools page: what is offered, and each choice as a change that undoes on its own.</summary>
public class PowerChoicesTests
{
    private static readonly Facts Pc = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };

    private static void Set(FakePower power, PowerChoiceKind kind, uint ac, uint dc)
    {
        var (sub, set) = PowerChoices.Setting(kind);
        power.Ac[(power.Active, PowerAliases.Resolve(sub), PowerAliases.Resolve(set))] = ac;
        power.Dc[(power.Active, PowerAliases.Resolve(sub), PowerAliases.Resolve(set))] = dc;
    }

    private static FakePower Fresh(FakePower power)
    {
        Set(power, PowerChoiceKind.ScreenOff, 300, 180);
        Set(power, PowerChoiceKind.Sleep, 900, 600);
        Set(power, PowerChoiceKind.PowerButton, 3, 1);
        Set(power, PowerChoiceKind.Lid, 1, 1);
        return power;
    }

    private static PowerChoice Choice(FakePower power, PowerChoiceKind kind, bool battery = false) =>
        PowerChoices.Read(power, laptop: true).Single(c => c.Kind == kind && c.Battery == battery);

    [Fact]
    public void ADesktopHasNoBatterySideAndNoLid()
    {
        var power = Fresh(new FakePower());
        Assert.Equal([PowerChoiceKind.ScreenOff, PowerChoiceKind.Sleep, PowerChoiceKind.PowerButton], PowerChoices.Read(power, laptop: false).Select(c => c.Kind));
        Assert.DoesNotContain(PowerChoices.Read(power, laptop: false), c => c.Battery);
        Assert.Equal(8, PowerChoices.Read(power, laptop: true).Count);
    }

    [Fact]
    public void HibernationIsOfferedOnlyWhereThePcHasIt()
    {
        var power = Fresh(new FakePower());
        Assert.Equal([0u, 1, 2, 3], Choice(power, PowerChoiceKind.PowerButton).Options);
        power.Hibernation = null;
        Assert.Equal([0u, 1, 3], Choice(power, PowerChoiceKind.PowerButton).Options);
    }

    [Fact]
    public void AValueFromElsewhereStaysVisible()
    {
        var power = Fresh(new FakePower());
        Set(power, PowerChoiceKind.ScreenOff, 420, 90000);
        var ac = Choice(power, PowerChoiceKind.ScreenOff).Options.ToList();
        Assert.Equal(ac.IndexOf(300) + 1, ac.IndexOf(420));
        var dc = Choice(power, PowerChoiceKind.ScreenOff, battery: true).Options;
        Assert.Equal([90000u, 0], dc.TakeLast(2));
        Set(power, PowerChoiceKind.PowerButton, 4, 1);
        Assert.Equal(4u, Choice(power, PowerChoiceKind.PowerButton).Options[^1]);
    }

    [Fact]
    public async Task EachSideUndoesOnItsOwn()
    {
        using var fx = new EngineFixture();
        Fresh(fx.Power);
        var mains = PowerChoices.Tweak(PowerChoiceKind.Sleep, battery: false, 0);
        var battery = PowerChoices.Tweak(PowerChoiceKind.Sleep, battery: true, 1800);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(mains, Pc, Options)).Outcome);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(battery, Pc, Options)).Outcome);
        Assert.Equal((0u, 1800u), (Choice(fx.Power, PowerChoiceKind.Sleep).Now, Choice(fx.Power, PowerChoiceKind.Sleep, true).Now));

        // Another value for the same setting keeps the first original.
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(PowerChoices.Tweak(PowerChoiceKind.Sleep, false, 3600), Pc, Options)).Outcome);
        Assert.Equal(900u, PowerChoices.Original(fx.Store.Get(mains.Id), fx.Power, battery: false));
        Assert.True(fx.Engine.Revert(mains).Success);
        Assert.Equal((900u, 1800u), (Choice(fx.Power, PowerChoiceKind.Sleep).Now, Choice(fx.Power, PowerChoiceKind.Sleep, true).Now));
        Assert.True(fx.Engine.Revert(battery).Success);
        Assert.Equal(600u, Choice(fx.Power, PowerChoiceKind.Sleep, true).Now);
    }

    [Fact]
    public async Task TheOriginalOfAnotherPlanIsNotThisOnes()
    {
        using var fx = new EngineFixture();
        Fresh(fx.Power);
        var t = PowerChoices.Tweak(PowerChoiceKind.ScreenOff, battery: false, 60);
        await fx.Engine.ApplyAsync(t, Pc, Options);
        fx.Power.Active = FakePower.High;
        Assert.Null(PowerChoices.Original(fx.Store.Get(t.Id), fx.Power, battery: false));
        Assert.Null(PowerChoices.Original(null, fx.Power, battery: false));
    }

    [Fact]
    public void TheConfirmationNamesTimesAndActions()
    {
        using var fx = new EngineFixture();
        Fresh(fx.Power);
        var time = Assert.Single(fx.Engine.Preview(PowerChoices.Tweak(PowerChoiceKind.ScreenOff, battery: true, 0)));
        Assert.Equal(("after 3 minutes", "never"), (Labels.Current.Display("en", time.Before), Labels.Current.Display("en", time.After)));
        var button = Assert.Single(fx.Engine.Preview(PowerChoices.Tweak(PowerChoiceKind.PowerButton, battery: false, 1)));
        Assert.Equal(("shut down", "sleep"), (Labels.Current.Display("en", button.Before), Labels.Current.Display("en", button.After)));
    }

    [Fact]
    public void EveryChoiceHasANameInBothLanguages()
    {
        foreach (var kind in Enum.GetValues<PowerChoiceKind>())
            foreach (var battery in new[] { false, true })
                foreach (var lang in new[] { "en", "de" })
                    Assert.True(Labels.Current.Has(lang, PowerChoices.Tweak(kind, battery, 0).Subject![1..]));
    }
}
