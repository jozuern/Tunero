using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>Tools, tab Power and sleep, on a fake power plan: what a PC gets to see, and a choice applied, kept or undone.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class PowerSleepViewModelTests : IDisposable
{
    private readonly AppFixture _fx = new();

    public PowerSleepViewModelTests()
    {
        foreach (var (kind, ac, dc) in new[]
                 {
                     (PowerChoiceKind.ScreenOff, 300u, 180u), (PowerChoiceKind.Sleep, 900u, 600u), (PowerChoiceKind.PowerButton, 3u, 1u), (PowerChoiceKind.Lid, 1u, 1u),
                 })
        {
            var (sub, set) = PowerChoices.Setting(kind);
            _fx.Pc.Power.Ac[(_fx.Pc.Power.Active, PowerAliases.Resolve(sub), PowerAliases.Resolve(set))] = ac;
            _fx.Pc.Power.Dc[(_fx.Pc.Power.Active, PowerAliases.Resolve(sub), PowerAliases.Resolve(set))] = dc;
        }
    }

    public void Dispose() => _fx.Dispose();

    private async Task<PowerSleepViewModel> Open()
    {
        _fx.Host.CurrentPage = Page.Tools;
        var page = new PowerSleepViewModel(_fx.Host, _fx.Services);
        await page.EnsureLoadedAsync();
        return page;
    }

    private uint Now(PowerChoiceKind kind) => PowerChoices.Read(_fx.Pc.Power, laptop: false).Single(c => c.Kind == kind).Now;

    private static PowerSide Side(PowerSleepViewModel page, PowerChoiceKind kind) => page.Rows.Single(r => r.Kind == kind).Sides[0];

    private static void Choose(PowerSide side, uint value) => side.Selected = side.Options.Single(o => o.Value == value);

    /// <summary>A PC without a battery has one box per setting, without the words that tell two sides apart.</summary>
    [Fact]
    public async Task ADesktopHasOneSide()
    {
        var page = await Open();
        Assert.Equal([PowerChoiceKind.ScreenOff, PowerChoiceKind.Sleep, PowerChoiceKind.PowerButton], page.Rows.Select(r => r.Kind));
        Assert.All(page.Rows, r => Assert.Null(Assert.Single(r.Sides).Label));
        Assert.Equal((300u, false), (Side(page, PowerChoiceKind.ScreenOff).Selected.Value, page.NothingFound));
        Assert.All(page.Rows.SelectMany(r => r.Sides).SelectMany(s => s.Options), o => Assert.DoesNotContain("@", o.Text, StringComparison.Ordinal));
    }

    /// <summary>A choice is a change with a backup; the value from before is chosen again as an undo, and nothing stays behind.</summary>
    [Fact]
    public void AChoiceIsAppliedAndTheOldValueUndoesIt() => SingleThread.Run(async () =>
    {
        var page = await Open();
        var id = PowerChoices.IdFor(PowerChoiceKind.Sleep, battery: false);
        Choose(Side(page, PowerChoiceKind.Sleep), 0);
        await SingleThread.Until(() => Now(PowerChoiceKind.Sleep) == 0 && page.Loading.IsCompleted && Side(page, PowerChoiceKind.Sleep).CanUndo, "the choice");
        Assert.True(_fx.Services.Store.Exists(id));

        Choose(Side(page, PowerChoiceKind.Sleep), 900);
        await SingleThread.Until(() => Now(PowerChoiceKind.Sleep) == 900 && page.Loading.IsCompleted && !Side(page, PowerChoiceKind.Sleep).CanUndo, "the undo");
        Assert.False(_fx.Services.Store.Exists(id));
    });

    /// <summary>The button beside the box brings the value from before the first change back.</summary>
    [Fact]
    public void UndoBringsTheFirstValueBack() => SingleThread.Run(async () =>
    {
        var page = await Open();
        foreach (var value in new uint[] { 600, 1800 })
        {
            Choose(Side(page, PowerChoiceKind.ScreenOff), value);
            await SingleThread.Until(() => page.Loading.IsCompleted && Side(page, PowerChoiceKind.ScreenOff) is { CanUndo: true } s && s.Choice.Now == value, $"{value} seconds");
        }
        await page.UndoCommand.ExecuteAsync(Side(page, PowerChoiceKind.ScreenOff));
        Assert.Equal(300u, Now(PowerChoiceKind.ScreenOff));
    });

    /// <summary>A cancelled confirmation changes nothing, and the box shows what is set.</summary>
    [Fact]
    public void ACancelledChoiceShowsWhatIsSet() => SingleThread.Run(async () =>
    {
        _fx.Dialogs.ConfirmApplyResult = null;
        var page = await Open();
        var side = Side(page, PowerChoiceKind.PowerButton);
        Choose(side, 0);
        await SingleThread.Until(() => side.Selected.Value == 3, "the box");
        Assert.Equal(3u, Now(PowerChoiceKind.PowerButton));
    });
}
