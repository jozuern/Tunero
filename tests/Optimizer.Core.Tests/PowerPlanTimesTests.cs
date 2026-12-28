using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// What belongs to the user and not to the tweak: the screen and sleep times and the buttons of the power plan before the
/// Gaming plan, and the size and type of the hibernation file.
/// </summary>
public class PowerPlanTimesTests
{
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };

    private static readonly Facts Desktop = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false).Set("cpu.x3dMultiCcd", false)
        .Set("power.modernStandby", false).Set("anticheat.strict", false);

    private static TweakDefinition T(string id) => TweakCatalog.Current.Get(id)!;

    private static (Guid Sub, Guid Set) Key(string subgroup, string setting) => (PowerAliases.Resolve(subgroup), PowerAliases.Resolve(setting));

    private static readonly (string Subgroup, string Setting, uint Ac, uint Dc)[] Chosen =
    [
        ("SUB_VIDEO", "VIDEOIDLE", 300, 180), ("SUB_SLEEP", "STANDBYIDLE", 900, 900), ("SUB_SLEEP", "HIBERNATEIDLE", 0, 10800),
        ("SUB_BUTTONS", "PBUTTONACTION", 3, 3), ("SUB_BUTTONS", "SBUTTONACTION", 1, 1), ("SUB_BUTTONS", "LIDACTION", 1, 2),
    ];

    private static void Choose(EngineFixture fx, Guid plan)
    {
        foreach (var (subgroup, setting, ac, dc) in Chosen)
        {
            var (sub, set) = Key(subgroup, setting);
            fx.Power.Ac[(plan, sub, set)] = ac;
            fx.Power.Dc[(plan, sub, set)] = dc;
        }
    }

    [Theory]
    [InlineData("power.gamingPlan")]
    [InlineData("power.ultimatePlan")]
    public async Task ANewPlanTakesOverTheTimesOfThePlanBefore(string id)
    {
        using var fx = new EngineFixture();
        Choose(fx, FakePower.Balanced);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(T(id), Desktop, Options)).Outcome);
        var plan = fx.Power.Active;
        Assert.NotEqual(FakePower.Balanced, plan);
        foreach (var (subgroup, setting, ac, dc) in Chosen)
        {
            var (sub, set) = Key(subgroup, setting);
            Assert.Equal((ac, dc), (fx.Power.ReadAc(plan, sub, set), fx.Power.ReadDc(plan, sub, set)));
            Assert.Equal((ac, dc), (fx.Power.ReadAc(FakePower.Balanced, sub, set), fx.Power.ReadDc(FakePower.Balanced, sub, set)));
        }
        // What the plan is for stays the plan's own.
        var (processor, max) = Key("SUB_PROCESSOR", "PROCTHROTTLEMAX");
        Assert.False(fx.Power.Ac.ContainsKey((plan, processor, max)));
    }

    /// <summary>A plan that is there already (an earlier version made it) keeps its times: the user may have set them in it.</summary>
    [Fact]
    public async Task APlanThatExistsKeepsItsOwnTimes()
    {
        using var fx = new EngineFixture();
        Choose(fx, FakePower.Balanced);
        var own = Guid.NewGuid();
        fx.Power.SchemeNames[own] = "Tunero Gaming";
        var (sub, set) = Key("SUB_SLEEP", "STANDBYIDLE");
        fx.Power.Ac[(own, sub, set)] = 7200;
        Assert.Single(fx.Engine.Preview(T("power.gamingPlan")));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(T("power.gamingPlan"), Desktop, Options)).Outcome);
        Assert.Equal(own, fx.Power.Active);
        Assert.Equal(7200u, fx.Power.Ac[(own, sub, set)]);
    }

    [Fact]
    public void TheConfirmationListsWhatIsKept()
    {
        using var fx = new EngineFixture();
        Choose(fx, FakePower.Balanced);
        var lines = fx.Engine.Preview(T("power.gamingPlan"));
        Assert.False(lines[0].Kept);
        var kept = lines.Where(l => l.Kept).ToList();
        Assert.Equal(Chosen.Length, kept.Count);
        Assert.All(kept, l => Assert.Equal(l.Before, l.After));
        var labels = Labels.Current;
        (string, string)[] Texts(string lang) => kept.Select(l => (labels.Render(lang, l.Label!), labels.Display(lang, l.After))).ToArray();
        Assert.Equal(
        [
            ("Kept from your current plan: turn off the display", "after 5 minutes, on battery after 3 minutes"),
            ("Kept from your current plan: sleep", "after 15 minutes"),
            ("Kept from your current plan: hibernate", "never, on battery after 180 minutes"),
            ("Kept from your current plan: power button", "shut down"),
            ("Kept from your current plan: sleep button", "sleep"),
            ("Kept from your current plan: closing the lid", "sleep, on battery hibernate"),
        ], Texts("en"));
        Assert.Contains(("Aus deinem jetzigen Plan übernommen: Energie sparen", "nach 15 Minuten"), Texts("de"));
        Assert.Equal(("after 1 minute", "after 45 seconds"), (labels.Display("en", "@after:60;60"), labels.Display("en", "@after:45;45")));
        // A button value Windows adds later is shown as it is.
        Assert.Equal("9", labels.Display("en", "@button:9;9"));

        var page = DocStore.RenderTweak(DocStore.Get("power.gamingPlan", "en")!, lines, [], "Undo.");
        Assert.Contains("`Kept from your current plan: sleep`: stays **after 15 minutes**", page);
    }

    // ---------- hibernation

    private const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Power";

    private static EngineFixture WithHibernation(int? size, int? type)
    {
        var fx = new EngineFixture();
        fx.Processes.Handler = new FakeSystemTools(fx).Run;
        void Write(string name, int value) => RegistryValue.Write(fx.Registry, Hive.Machine, PowerKey, name, "dword", value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Write("HibernateEnabled", 1);
        if (size is { } s) Write("HiberFileSizePercent", s);
        if (type is { } t) Write("HiberFileType", t);
        return fx;
    }

    private static string? Value(EngineFixture fx, string name) => RegistryValue.Read(fx.Registry, Hive.Machine, PowerKey, name).Data;

    [Theory]
    [InlineData(75, 2, "On, file size 75 % of the memory", "/hibernate /size 75")]
    [InlineData(0, 1, "On, reduced file for Fast Startup only", "/hibernate /type reduced")]
    [InlineData(0, 2, "On", "/hibernate /type full")]
    [InlineData(null, null, "On", null)]
    [InlineData(0, null, "On", null)]
    public async Task HibernationGetsItsFileBack(int? size, int? type, string shown, string? restoredWith)
    {
        using var fx = WithHibernation(size, type);
        var t = T("power.hibernateOff");
        Assert.Equal(TweakState.NotApplied, fx.Engine.DetectState(t, Desktop));
        Assert.Equal(shown, Labels.Current.Display("en", Assert.Single(fx.Engine.Preview(t)).Before));
        var before = t.Actions[0].Read(fx.Context)!;

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Desktop, Options)).Outcome);
        Assert.Equal("0", Value(fx, "HibernateEnabled"));
        var undo = fx.Engine.Revert(t);
        Assert.True(undo.Success, string.Join("; ", undo.Errors));
        Assert.True(before.SameAs(t.Actions[0].Read(fx.Context)!));
        Assert.Equal(["powercfg.exe /hibernate off", "powercfg.exe /hibernate on", .. restoredWith is null ? Array.Empty<string>() : [$"powercfg.exe {restoredWith}"]],
            fx.Processes.Calls.Where(c => c.Contains("/hibernate", StringComparison.Ordinal)));
    }

    /// <summary>Windows refuses the old size: hibernation is on, the result names what is missing, and a second undo ends it.</summary>
    [Fact]
    public async Task AFileSizeWindowsRefusesIsNamed()
    {
        using var fx = WithHibernation(75, 2);
        var tools = new FakeSystemTools(fx);
        fx.Processes.Handler = (file, args) => args.Contains("/size", StringComparison.Ordinal) ? (0, "") : tools.Run(file, args);
        var t = T("power.hibernateOff");
        await fx.Engine.ApplyAsync(t, Desktop, Options);
        var undo = fx.Engine.Revert(t);
        Assert.False(undo.Success);
        Assert.Contains("75 %", Assert.Single(undo.Errors).Reason, StringComparison.Ordinal);
        Assert.Equal("1", Value(fx, "HibernateEnabled"));
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Null(fx.Store.Get(t.Id));
    }

    /// <summary>A backup of 1.8 and older says only "On": undo turns hibernation on and asks for no size.</summary>
    [Fact]
    public void AnOldBackupTurnsHibernationOnAsBefore()
    {
        using var fx = WithHibernation(null, null);
        var action = new HibernationAction { Enabled = false };
        action.Apply(fx.Context);
        action.Restore(fx.Context, new StoredValue(true, "bool", "On"));
        Assert.Equal("1", Value(fx, "HibernateEnabled"));
        Assert.Equal(2, fx.Processes.Calls.Count);
    }

    /// <summary>The list of the power plan says "After 20 minutes" and "Never" for these; other numbers stay with the unit Windows gives them.</summary>
    [Theory]
    [InlineData("6738e2c4-e8a5-4a42-b16a-e040e769756e", true)] // Turn off hard disk after
    [InlineData("29f6c1db-86da-48c5-9fdb-f2b67b1f44da", true)] // Sleep after
    [InlineData("4d2b0152-7d5c-498b-88e2-34345392a2c5", false)] // Processor performance time check interval
    public void OnlyTimesWithoutUseReadAsTimes(string setting, bool isTime) => Assert.Equal(isTime, PowerAliases.IsTimeout(new Guid(setting)));
}
