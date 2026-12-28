using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Power;
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App.Tests;

/// <summary>Windows tweaks, Power plan, on a fake plan: what the list shows, which values it takes, and a change with its undo.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class PowerPlanViewModelTests : IDisposable
{
    private readonly AppFixture _fx = new();
    private readonly List<string> _said = [], _opened = [];

    public PowerPlanViewModelTests()
    {
        _fx.Pc.PowerSettings.Describes = true;
        Set(FakePowerSettings.Boost, 1, 0);
        Set(FakePowerSettings.CheckTime, 15, 30);
        _fx.Pc.Power.Ac[(_fx.Pc.Power.Active, Core.Hardware.Probes.PowerProbe.NoSubgroup, FakePowerSettings.Password)] = 1;
        _fx.Pc.Power.Dc[(_fx.Pc.Power.Active, Core.Hardware.Probes.PowerProbe.NoSubgroup, FakePowerSettings.Password)] = 1;
        _fx.Pc.PowerSettings.Shipped[FakePowerSettings.Boost] = (2, 0);
        _fx.Pc.PowerSettings.Shipped[FakePowerSettings.CheckTime] = (15, 15);
    }

    public void Dispose() => _fx.Dispose();

    private void Set(Guid setting, uint mains, uint battery)
    {
        _fx.Pc.Power.Ac[(_fx.Pc.Power.Active, FakePowerSettings.Processor, setting)] = mains;
        _fx.Pc.Power.Dc[(_fx.Pc.Power.Active, FakePowerSettings.Processor, setting)] = battery;
    }

    private uint Mains(Guid setting) => _fx.Pc.Power.Ac[(_fx.Pc.Power.Active, FakePowerSettings.Processor, setting)];

    private async Task<PowerPlanViewModel> Open(bool battery = false, bool hidden = true)
    {
        _fx.Host.CurrentPage = Page.PowerPlan;
        if (battery) _fx.Host.Profile = _fx.Host.Profile! with { System = new SystemInfo("", "", [10], HasBattery: true, LidPresent: true, HypervisorPresent: false) };
        var page = new PowerPlanViewModel(_fx.Host) { Say = _said.Add, OpenChange = _opened.Add };
        await page.EnsureLoadedAsync();
        page.ShowHidden = hidden;
        return page;
    }

    private static List<PowerSettingRow> Rows(PowerPlanViewModel page) => page.Rows.OfType<PowerSettingRow>().ToList();

    private static PowerSettingRow Row(PowerPlanViewModel page, Guid setting) => Rows(page).Single(r => r.Setting.Info.Id == setting);

    private static PowerSideEditor Side(PowerPlanViewModel page, Guid setting, bool battery = false) => Row(page, setting).Sides.Single(s => s.Battery == battery);

    private static void Choose(PowerSideEditor side, uint value) => side.Selected = side.Options.Single(o => o.Value == value);

    private static async Task Apply(PowerPlanViewModel page, PowerSideEditor side)
    {
        await page.ApplyCommand.ExecuteAsync(side);
        await page.Loading;
    }

    /// <summary>What Windows shows itself comes first; the rest is one tick away, under its groups.</summary>
    [Fact]
    public async Task TheListStartsWithWhatWindowsShowsAndHasTheHiddenOnesBehindATick()
    {
        var page = await Open(hidden: false);
        Assert.Equal(["Sleep", "Sleep after"], page.Rows.Select(r => r.RowName));
        page.ShowHidden = true;
        Assert.Equal(["Processor power management", "Processor performance boost mode", "Processor performance time check interval", "Threshold without stated values",
            "Sleep", "Sleep after", Labels.Current.Get("en", "powerPlan.noGroup"), "Require a password on wakeup"], page.Rows.Select(r => r.RowName));
        Assert.Equal("Enabled", Row(page, FakePowerSettings.Boost).MainsText);
        Assert.Equal("Aggressive", Row(page, FakePowerSettings.Boost).DefaultText);
        Assert.Equal("15 Milliseconds", Row(page, FakePowerSettings.CheckTime).MainsText);
        // The times of Windows Settings in its words, not "0 Seconds".
        var sleep = Core.Actions.PowerAliases.Resolve("STANDBYIDLE");
        Assert.Equal("After 50 seconds", Row(page, sleep).MainsText);
        _fx.Pc.Power.Ac[(_fx.Pc.Power.Active, Core.Actions.PowerAliases.Resolve("SUB_SLEEP"), sleep)] = 0;
        page = await Open();
        Assert.Equal("Never", Row(page, sleep).MainsText);
        Assert.Single(Row(page, FakePowerSettings.Boost).Badges);
        // Over the boxes with the values stands how they compare with Windows'.
        Assert.Equal((Loc.Instance["PowerPlan_Differs"], Loc.Instance["PowerPlan_ColDefault"], Loc.Instance["PowerPlan_DefaultUnknown"]),
            (Row(page, FakePowerSettings.Boost).StatusText, Row(page, FakePowerSettings.CheckTime).StatusText, Row(page, FakePowerSettings.Password).StatusText));
        Assert.Contains(Labels.Current.Get("en", "value.plan.balanced"), page.PlanText, StringComparison.Ordinal);
    }

    /// <summary>While the plan is read the first time the filters have their names already, without a number.</summary>
    [Fact]
    public async Task TheFiltersHaveTheirNamesFromTheStart()
    {
        _fx.Host.CurrentPage = Page.PowerPlan;
        var page = new PowerPlanViewModel(_fx.Host);
        var loading = page.EnsureLoadedAsync();
        Assert.Equal([Loc.Instance["PowerPlan_All"], Loc.Instance["PowerPlan_Mine"], Loc.Instance["PowerPlan_Differs"]], page.Filters.All.Select(c => c.Name));
        await loading;
    }

    /// <summary>A heading closes its rows and stays, and a new search opens every group again.</summary>
    [Fact]
    public async Task AGroupClosesAndASearchOpensIt()
    {
        var page = await Open();
        var processor = page.Rows.OfType<PowerGroupRow>().Single(g => g.Name == "Processor power management");
        page.ToggleGroupCommand.Execute(processor);
        Assert.False(processor.IsExpanded);
        Assert.DoesNotContain(Rows(page), r => r.Setting.Info.Group == FakePowerSettings.Processor);
        Assert.Contains(processor, page.Rows);
        Assert.Equal([processor.RowHelp], _said);

        page.Search = "boost processor";
        Assert.Equal(["Processor power management", "Processor performance boost mode"], page.Rows.Select(r => r.RowName));
        page.Search = "nothing like this";
        Assert.True(page.NoMatch);
        Assert.Null(page.HiddenMatches);
    }

    /// <summary>A search that only a hidden setting answers says so and leads there.</summary>
    [Fact]
    public async Task ASearchNamesItsHiddenMatches()
    {
        var page = await Open(hidden: false);
        page.Search = "boost";
        Assert.True(page.NoMatch);
        Assert.Equal(Loc.Instance.Format("PowerPlan_HiddenMatches", 1), page.HiddenMatches);
        page.ShowHiddenMatchesCommand.Execute(null);
        Assert.Equal((true, false, null), (page.ShowHidden, page.NoMatch, page.HiddenMatches));
        Assert.Single(Rows(page));
    }

    /// <summary>One value per setting on a PC without a battery; the battery's own value and its difference count only where there is one.</summary>
    [Fact]
    public async Task TheBatteryHasItsColumnOnlyWhereThereIsOne()
    {
        var page = await Open();
        Assert.False(page.HasBattery);
        Assert.Null(Assert.Single(Row(page, FakePowerSettings.CheckTime).Sides).Label);
        Assert.False(Row(page, FakePowerSettings.CheckTime).Differs);
        Assert.DoesNotContain("30", Row(page, FakePowerSettings.CheckTime).RowHelp, StringComparison.Ordinal);

        page = await Open(battery: true);
        Assert.True(page.HasBattery);
        Assert.Equal([false, true], Row(page, FakePowerSettings.CheckTime).Sides.Select(s => s.Battery));
        Assert.Equal("30 Milliseconds", Row(page, FakePowerSettings.CheckTime).BatteryText);
        Assert.True(Row(page, FakePowerSettings.CheckTime).Differs);
        Assert.Contains("30", Row(page, FakePowerSettings.CheckTime).RowHelp, StringComparison.Ordinal);
    }

    /// <summary>A number outside what Windows allows is refused while it is typed, with the numbers it takes.</summary>
    [Theory]
    [InlineData("0", false)]
    [InlineData("5001", false)]
    [InlineData("-3", false)]
    [InlineData("12.5", false)]
    [InlineData("many", false)]
    [InlineData("99999999999", false)]
    [InlineData("5000", true)]
    [InlineData(" 200 ", true)]
    public async Task ANumberOutsideTheRangeIsRefused(string text, bool taken)
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.CheckTime);
        Assert.Equal((true, "15", null, false), (side.IsNumber, side.Text, side.Error, side.CanApply));
        side.Text = text;
        Assert.Equal(taken ? null : Loc.Instance.Format("PowerPlan_NotInRange", 1, 5000), side.Error);
        Assert.Equal(taken, side.CanApply);
        await Apply(page, side);
        Assert.Equal(taken ? uint.Parse(text.Trim()) : 15u, Mains(FakePowerSettings.CheckTime));
        Assert.Equal(taken ? 1 : 0, _fx.Dialogs.ConfirmApplyCalls);
    }

    [Fact]
    public async Task AnEmptyBoxIsNoErrorAndNoValue()
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.CheckTime);
        side.Text = "";
        Assert.Equal((null, false), (side.Error, side.CanApply));
    }

    /// <summary>A change has a backup, the row says who made it and offers the way back; the list and its rows stay the same objects.</summary>
    [Fact]
    public void AChangeOffersItsUndoAndTheListStaysInPlace() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var (rows, row) = (page.Rows.ToList(), Row(page, FakePowerSettings.Boost));
        var side = row.Sides[0];
        page.OpenCommand.Execute(row);
        Assert.False(side.CanUndo);
        Choose(side, 2);
        await Apply(page, side);
        Assert.Equal(2u, Mains(FakePowerSettings.Boost));
        Assert.Equal(("Aggressive", "Tunero", true, true, false), (row.MainsText, row.ByText, row.IsMine, side.CanUndo, row.Differs));
        Assert.Equal(rows, page.Rows);
        Assert.Same(row, _fx.Host.SelectedItem);
        Assert.Same(side, row.Sides[0]);
        Assert.Equal((1, 0), (page.Filters[PowerPlanViewModel.Mine].Count, page.Filters[PowerPlanViewModel.Differs].Count));
        // The texts of a thousand settings are read once.
        Assert.Equal(["en"], _fx.Pc.PowerSettings.Languages);

        await page.UndoCommand.ExecuteAsync(side);
        await page.Loading;
        Assert.Equal(1u, Mains(FakePowerSettings.Boost));
        Assert.Equal(("", false, false), (row.ByText, row.IsMine, side.CanUndo));
        Assert.DoesNotContain(_fx.Services.Store.All(), b => PowerSettings.IsOwn(b.TweakId));
    });

    /// <summary>
    /// Another program can write a value Windows does not list. Undo treats it as any value changed since: it stays, the
    /// change is no longer listed and the result says so. The button did nothing at all.
    /// </summary>
    [Fact]
    public void UndoAlsoAnswersWhenAnotherProgramWroteAValueWindowsDoesNotList() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.Boost);
        Choose(side, 2);
        await Apply(page, side);
        Set(FakePowerSettings.Boost, 99, 0);
        await page.ReloadAsync();
        side = Side(page, FakePowerSettings.Boost);
        Assert.Equal((99u, true), (side.Now, side.CanUndo));

        await page.UndoCommand.ExecuteAsync(side);
        await page.Loading;
        Assert.Equal((99u, false), (Mains(FakePowerSettings.Boost), Side(page, FakePowerSettings.Boost).CanUndo));
        Assert.DoesNotContain(_fx.Services.Store.All(), b => PowerSettings.IsOwn(b.TweakId));
        Assert.StartsWith("Not undone: ", _fx.Host.Results[^1].Text, StringComparison.Ordinal);
        Assert.EndsWith("and it stays.", _fx.Host.Results[^1].Text, StringComparison.Ordinal);
    });

    /// <summary>The value from before is the undo: nothing stays listed on the Changes page.</summary>
    [Fact]
    public void TheOldValueChosenAgainIsAnUndo() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.CheckTime);
        side.Text = "100";
        await Apply(page, side);
        side.Text = "15";
        await Apply(page, side);
        Assert.Equal(15u, Mains(FakePowerSettings.CheckTime));
        Assert.DoesNotContain(_fx.Services.Store.All(), b => PowerSettings.IsOwn(b.TweakId));
    });

    [Fact]
    public void ACancelledChangeKeepsWhatWasTyped() => SingleThread.Run(async () =>
    {
        _fx.Dialogs.ConfirmApplyResult = null;
        var page = await Open();
        var side = Side(page, FakePowerSettings.CheckTime);
        side.Text = "100";
        await Apply(page, side);
        Assert.Equal((15u, "100", true), (Mains(FakePowerSettings.CheckTime), side.Text, side.CanApply));
    });

    /// <summary>The two sides are changes of their own, and what is typed for one stays while the other is applied.</summary>
    [Fact]
    public void ASideChangesWithoutTheOther() => SingleThread.Run(async () =>
    {
        var page = await Open(battery: true);
        var (mains, battery) = (Side(page, FakePowerSettings.CheckTime), Side(page, FakePowerSettings.CheckTime, battery: true));
        mains.Text = "77";
        battery.Text = "60";
        await Apply(page, battery);
        Assert.Equal((15u, 60u), (Mains(FakePowerSettings.CheckTime), _fx.Pc.Power.Dc[(_fx.Pc.Power.Active, FakePowerSettings.Processor, FakePowerSettings.CheckTime)]));
        Assert.Equal(("77", false, true), (mains.Text, mains.CanUndo, battery.CanUndo));
    });

    [Fact]
    public void TheWindowsDefaultIsOneClickAway() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.Boost);
        Assert.True(side.CanSetDefault);
        // Nothing to set back to where the value is the default, or where Windows names none.
        Assert.False(Side(page, FakePowerSettings.CheckTime).CanSetDefault);
        Assert.False(Side(page, FakePowerSettings.Password).CanSetDefault);
        await page.SetDefaultCommand.ExecuteAsync(side);
        await page.Loading;
        Assert.Equal((2u, false), (Mains(FakePowerSettings.Boost), side.CanSetDefault));
    });

    /// <summary>What a value brings that people do not expect stands there before the change, and again where it is confirmed.</summary>
    [Fact]
    public void AConsequenceIsSaidBeforeTheChange() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.Password);
        Assert.Null(side.Caution);
        Choose(side, 0);
        var caution = Labels.Current.Get("en", "powerCaution.noPassword");
        Assert.Equal(caution, side.Caution);
        await Apply(page, side);
        Assert.Contains(caution, Assert.Single(_fx.Dialogs.ConfirmApplyRequests).Warnings);
    });

    /// <summary>What cannot be changed here says why and has no controls.</summary>
    [Fact]
    public async Task AValueThatCannotBeChangedSaysWhy()
    {
        _fx.Pc.PowerSettings.Policies.Add((FakePowerSettings.CheckTime, false));
        var page = await Open();
        Assert.Equal((Labels.Current.Get("en", TweakEngine.PolicyBlock), false, false), Locked(FakePowerSettings.CheckTime));
        Assert.Equal((Loc.Instance["PowerPlan_ValuesUnknown"], false, false), Locked(FakePowerSettings.Unstated));
        Assert.Equal((Loc.Instance["PowerPlan_ByPolicy"], false), (Row(page, FakePowerSettings.CheckTime).ByText, Row(page, FakePowerSettings.CheckTime).IsMine));

        (string?, bool, bool) Locked(Guid setting)
        {
            var side = Side(page, setting);
            return (side.ReadOnlyText, side.IsEditable, side.CanApply);
        }
    }

    /// <summary>A tweak that holds the value would block a second change: the page names it and leads to it.</summary>
    [Fact]
    public async Task ATweakThatSetTheValueIsNamed()
    {
        var turbo = TweakCatalog.Current.Get("power.turboRestore")!;
        await _fx.Services.Engine.ApplyAsync(turbo, _fx.Host.Facts, new ApplyOptions { ContinueWithoutRestorePoint = true });
        var page = await Open();
        var (row, side) = (Row(page, FakePowerSettings.Boost), Side(page, FakePowerSettings.Boost));
        var title = _fx.Runner.Title(turbo);
        Assert.Equal((title, true), (row.ByText, row.IsMine));
        Assert.Equal((Loc.Instance.Format("PowerPlan_SetByOther", title), false, false), (side.ReadOnlyText, side.IsEditable, side.CanUndo));
        page.ShowOtherCommand.Execute(side);
        Assert.Equal([turbo.Id], _opened);
        page.Filters.Key = PowerPlanViewModel.Mine;
        Assert.Equal([row], Rows(page));
    }

    /// <summary>The plan was switched elsewhere since the list was read: its value belongs to the other plan and is not written.</summary>
    [Fact]
    public void AValueIsNotWrittenToAnotherPlan() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var side = Side(page, FakePowerSettings.CheckTime);
        side.Text = "100";
        _fx.Pc.Power.Active = FakePower.High;
        await Apply(page, side);
        Assert.Equal(0, _fx.Dialogs.ConfirmApplyCalls);
        Assert.DoesNotContain(_fx.Pc.Power.Ac, a => a.Key.Item1 == FakePower.High);
        Assert.Contains(_fx.Host.Results, r => r.Text == Loc.Instance["PowerPlan_OtherPlan"]);
        Assert.Contains(Labels.Current.Get("en", "value.plan.highPerformance"), page.PlanText, StringComparison.Ordinal);
        Assert.Equal("50 Milliseconds", Row(page, FakePowerSettings.CheckTime).MainsText);
    });

    /// <summary>Everything can be read without administrator rights; the buttons wait for them.</summary>
    [Fact]
    public async Task WithoutRightsNothingCanBeApplied()
    {
        using var fx = new AppFixture(elevated: false);
        fx.Host.CurrentPage = Page.PowerPlan;
        var page = new PowerPlanViewModel(fx.Host) { ShowHidden = true };
        await page.EnsureLoadedAsync();
        Assert.False(page.IsElevated);
        var side = Side(page, FakePowerSettings.CheckTime);
        side.Text = "100";
        Assert.Equal((null, false), (side.Error, side.CanApply));
    }

    [Fact]
    public async Task AColumnSortsWithoutTheGroups()
    {
        var page = await Open();
        page.Sort.By(PowerPlanViewModel.ByName);
        Assert.Equal(5, page.Rows.Count);
        Assert.Equal(page.Rows.Select(r => r.RowName).Order(StringComparer.CurrentCultureIgnoreCase), page.Rows.Select(r => r.RowName));
        // Many names say little without their group ("Turn off after").
        Assert.All(Rows(page), r => Assert.NotEmpty(r.ShownGroup));
        page.Sort.Clear();
        Assert.All(Rows(page), r => Assert.Empty(r.ShownGroup));
        Assert.Equal(8, page.Rows.Count);
    }

    [Fact]
    public void AnotherLanguageReadsTheTextsAgain() => SingleThread.Run(async () =>
    {
        var page = await Open();
        page.OpenCommand.Execute(Row(page, FakePowerSettings.Boost));
        try
        {
            Loc.Instance.SetLanguage("de");
            page.OnLanguageChanged();
            await page.Loading;
            Assert.Equal(["en", "de"], _fx.Pc.PowerSettings.Languages);
            Assert.Same(Row(page, FakePowerSettings.Boost), _fx.Host.SelectedItem);
            Assert.Equal("Alle", page.Filters[PowerPlanViewModel.All].Name);
        }
        finally
        {
            Loc.Instance.SetLanguage("en");
        }
    });

    /// <summary>The page behind a setting has Windows' own words, what it takes and the ids for powercfg.</summary>
    [Fact]
    public async Task TheDetailsHaveTheWordsOfWindowsAndTheIds()
    {
        var page = await Open();
        var text = await Row(page, FakePowerSettings.Boost).MarkdownAsync();
        Assert.Contains("How the processor boosts", text, StringComparison.Ordinal);
        Assert.Contains("Disabled", text, StringComparison.Ordinal);
        Assert.Contains(FakePowerSettings.Boost.ToString(), text, StringComparison.Ordinal);
        Assert.Contains(DocStore.GetOrEnglish(PowerSettings.DocId, "en")!.Section(DocHeadings.Sources["en"])!.Body, text, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance["PowerPlan_DocNoText"], await Row(page, FakePowerSettings.CheckTime).MarkdownAsync(), StringComparison.Ordinal);
    }

    /// <summary>A plan Tunero made is named as such, and where its defaults come from.</summary>
    [Fact]
    public async Task ThePlanSaysWhereItComesFrom()
    {
        var gaming = Guid.NewGuid();
        _fx.Pc.Power.SchemeNames[gaming] = "Tunero Gaming";
        _fx.Pc.Power.Active = gaming;
        _fx.Pc.PowerSettings.Type = FakePower.High;
        var page = await Open();
        Assert.Contains("Tunero Gaming", page.PlanText, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance["PowerPlan_MadeBy"], page.PlanNote, StringComparison.Ordinal);
        Assert.Contains(Labels.Current.Get("en", "value.plan.highPerformance"), page.PlanNote, StringComparison.Ordinal);

        _fx.Pc.PowerSettings.Type = null;
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Contains(Loc.Instance["PowerPlan_NoDefaults"], page.PlanNote, StringComparison.Ordinal);
        Assert.All(Rows(page), r => Assert.Empty(r.DefaultText));
    }

    /// <summary>"Choose another plan" leads to the changes that switch the plan, whatever the list there was narrowed to.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void ThePlansAreAClickAway(string language) => SingleThread.Run(async () =>
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try
        {
            string[] plans = ["power.balancedPlan", "power.gamingPlan", "power.ultimatePlan"];
            using var window = new WindowFixture(["input.mouseAccelOff", "power.usbSelectiveSuspendOff", .. plans]);
            window.Settings.FullView = true;
            await window.Vm.ScanAsync();
            window.Vm.TweakSearch = "mouse";
            window.Vm.PowerPlan.ChoosePlanCommand.Execute(null);
            Assert.Equal(Page.Tweaks, window.Vm.CurrentPage);
            Assert.Equal(plans, window.Vm.Tweaks.Select(t => t.Tweak.Id).Order());
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    });
}
