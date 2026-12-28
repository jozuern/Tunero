using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;
using static Optimizer.App.Tests.RealWindow;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App.Tests;

/// <summary>
/// The Tweaks page of the simple view through the window's view model on a fake PC: four sets, one open, a switch per
/// setting and one button for all, what was changed elsewhere, and the table for whatever a link leads to.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class TweakSetsPageTests : IDisposable
{
    private const string Ads = "privacy.suggestionsOff", Id = "privacy.advertisingIdOff", Tailored = "privacy.tailoredExperiencesOff", Speech = "privacy.onlineSpeechOff",
        GameMode = "gpu.gameMode", Extensions = "explorer.fileExtensions";

    private readonly WindowFixture _window = new(Ads, Id, Tailored, Speech, GameMode, Extensions, "security.vbsOff");

    public TweakSetsPageTests() => _window.Settings.FullView = false;

    public void Dispose() => _window.Dispose();

    private MainViewModel Vm => _window.Vm;

    private void Run(Func<Task> test) => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Tweaks;
        await test();
    });

    private void Open(string set) => Vm.ShowTweakSetCommand.Execute(Vm.TweakSetTiles.Single(t => t.Id == set));

    private static string[] Ids(IEnumerable<TweakSetRow> rows) => [.. rows.Select(r => r.Tweak.Tweak.Id)];

    [Fact]
    public void TheSetForGamesComesFirstOnAPcForGames() => Run(async () =>
    {
        Assert.False(Vm.ShowsTweakTable);
        Assert.Equal([TweakSet.Games, TweakSet.Ads, TweakSet.Privacy, TweakSet.Calm], Vm.TweakSetTiles.Select(t => t.Id));
        // The first one is open, so the page has something to do at once.
        Assert.Equal(TweakSet.Games, Vm.OpenSet?.Id);
        Assert.Equal([GameMode], Ids(Vm.SetRows));
        var tiles = Vm.TweakSetTiles;
        Vm.SelectedProfile = Vm.ProfileOptions.First(p => p.Id == "office");
        await _window.Settled();
        Assert.Equal([TweakSet.Ads, TweakSet.Privacy, TweakSet.Calm, TweakSet.Games], Vm.TweakSetTiles.Select(t => t.Id));
        // What was open stays open.
        Assert.Equal(TweakSet.Games, Vm.OpenSet?.Id);
        Assert.NotSame(tiles, Vm.TweakSetTiles);
        tiles = Vm.TweakSetTiles;
        await Vm.ScanAsync();
        Assert.Same(tiles, Vm.TweakSetTiles);
    });

    /// <summary>"Where is that famous tweak?" comes up in the set for games: there the page about what is left out is one click away.</summary>
    [Fact]
    public void TheSetForGamesLeadsToWhatIsLeftOut() => Run(() =>
    {
        Open(TweakSet.Games);
        Assert.EndsWith("/left-out/", Vm.LeftOutPage, StringComparison.Ordinal);
        Assert.StartsWith("https://tunero.dev/", Vm.LeftOutPage, StringComparison.Ordinal);
        Open(TweakSet.Privacy);
        Assert.Null(Vm.LeftOutPage);
        return Task.CompletedTask;
    });

    /// <summary>Everyday words in the row; what goes further stands apart and is not part of the button.</summary>
    [Fact]
    public void ASetListsItsSettingsInPlainWords() => Run(() =>
    {
        Open(TweakSet.Privacy);
        Assert.Equal([Id, Tailored], Ids(Vm.SetRows));
        Assert.Equal([Speech], Ids(Vm.SetMoreRows));
        var row = Vm.SetRows[0];
        var plain = PlainTexts.Of(Id, Loc.Instance.Language)!;
        Assert.Equal((plain.Title, plain.Notice), (row.Title, row.Notice));
        Assert.NotEqual(row.Title, row.Tweak.Title);
        Assert.StartsWith(row.Tweak.StatusText, row.SpokenText);
        Assert.Equal(Loc.Instance.Format("TweakSet_ApplyAll", 2), Vm.ApplySetText);
        Assert.Equal(Loc.Instance.Format("TweakSet_On", 0, 2), Vm.OpenSet!.Fact);
        // A set with nothing for this PC says so, and has no count.
        Open(TweakSet.Calm);
        Assert.Equal((true, false, null, null), (Vm.SetIsEmpty, Vm.SetIsDone, Vm.ApplySetText, Vm.OpenSet!.Fact));
        return Task.CompletedTask;
    });

    [Fact]
    public void OneButtonAppliesTheSetAfterOneQuestion() => Run(async () =>
    {
        Open(TweakSet.Privacy);
        await Vm.ApplySetCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal(1, _window.App.Dialogs.ConfirmApplyCalls);
        Assert.Equal((true, null, Loc.Instance["TweakSet_AllOn"]), (Vm.SetIsDone, Vm.ApplySetText, Vm.OpenSet!.Fact));
        Assert.All(Vm.SetRows, r => Assert.True(r.Tweak.HasBackup));
        Assert.False(Vm.SetMoreRows[0].Tweak.IsOn);
        // The switch of a row takes one back.
        await Vm.ToggleAsync(Vm.SetRows[0].Tweak, false);
        await _window.Settled();
        Assert.False(Vm.SetRows[0].Tweak.IsOn);
        Assert.Equal((false, Loc.Instance.Format("TweakSet_ApplyAll", 1), Loc.Instance.Format("TweakSet_On", 1, 2)), (Vm.SetIsDone, Vm.ApplySetText, Vm.OpenSet!.Fact));
    });

    /// <summary>A change made in the full view can be found and taken back here.</summary>
    [Fact]
    public void WhatWasChangedOutsideTheSetsIsListed() => Run(async () =>
    {
        Assert.Empty(Vm.OtherChangedRows);
        await Vm.ToggleAsync(Vm.Tweaks.Single(t => t.Tweak.Id == Extensions), true);
        await _window.Settled();
        Assert.Equal([Extensions], Ids(Vm.OtherChangedRows));
        await Vm.ToggleAsync(Vm.OtherChangedRows[0].Tweak, false);
        await _window.Settled();
        Assert.Empty(Vm.OtherChangedRows);
    });

    /// <summary>A result of the search: in a set it opens there, anything else in the table, which goes again with the page.</summary>
    [Fact]
    public void ALinkOpensTheSetOrTheTable() => Run(() =>
    {
        Vm.CurrentPage = Page.Overview;
        Vm.ShowTweakCommand.Execute(Speech);
        Assert.Equal((Page.Tweaks, false, false, TweakSet.Privacy), (Vm.CurrentPage, Vm.ShowsTweakTable, Vm.IsBeyondView, Vm.OpenSet?.Id));
        Assert.Same(Vm.SetMoreRows[0].Tweak, Vm.SelectedItem);
        Assert.Contains("6", Vm.MoreInFullView);
        // The full view hides a risky one until the switch in Settings allows it: it is not promised here.
        Assert.DoesNotContain("7", Vm.MoreInFullView);

        Vm.ShowTweakCommand.Execute(Extensions);
        Assert.Equal((true, true, true), (Vm.ShowsTweakTable, Vm.IsBeyondView, Vm.CanCloseTweakTable));
        Assert.Equal(Extensions, (Vm.SelectedItem as TweakItemViewModel)?.Tweak.Id);
        Assert.Null(Vm.MoreInFullView);
        Vm.CloseTweakTableCommand.Execute(null);
        Assert.Equal((false, false, null), (Vm.ShowsTweakTable, Vm.IsBeyondView, Vm.SelectedItem));

        Vm.ShowTweakCommand.Execute(Extensions);
        Vm.CurrentPage = Page.Overview;
        Vm.CurrentPage = Page.Tweaks;
        Assert.False(Vm.ShowsTweakTable);

        // The full view has the table for good, without the way back.
        Vm.FullView = true;
        Assert.Equal((true, false, false), (Vm.ShowsTweakTable, Vm.CanCloseTweakTable, Vm.IsBeyondView));
        return Task.CompletedTask;
    });

    /// <summary>"More privacy" on another page: the set here, its settings in the table in the full view, with one click back to all.</summary>
    [Fact]
    public void AnotherPageOpensASet() => Run(() =>
    {
        Vm.CurrentPage = Page.Overview;
        Vm.OpenTweakSetCommand.Execute(TweakSet.Privacy);
        Assert.Equal((Page.Tweaks, TweakSet.Privacy), (Vm.CurrentPage, Vm.OpenSet?.Id));

        Vm.FullView = true;
        Vm.OpenTweakSetCommand.Execute(TweakSet.Privacy);
        Assert.Equal([Id, Speech, Tailored], Vm.Tweaks.Select(t => t.Tweak.Id).Order(StringComparer.Ordinal));
        Assert.Contains(Vm.OpenSet!.Title, Vm.TweakFiltersActive);
        Vm.ClearTweakFiltersCommand.Execute(null);
        Assert.Equal((6, null), (Vm.Tweaks.Count, Vm.TweakFiltersActive));
        return Task.CompletedTask;
    });
}

/// <summary>The same in the real window: which of the two shows, what the keyboard does, and that every control has a name.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class TweakSetsWindowTests(RealWindow real)
{
    private const string Id = "privacy.advertisingIdOff", Tailored = "privacy.tailoredExperiencesOff", Extensions = "explorer.fileExtensions";

    private void Open(Func<MainWindow, WindowFixture, Task> test)
    {
        using var fixture = new WindowFixture(Id, Tailored, Extensions);
        fixture.Settings.FullView = false;
        real.Run(fixture, async window =>
        {
            await fixture.Vm.ScanAsync();
            fixture.Vm.CurrentPage = Page.Tweaks;
            await Settle();
            await test(window, fixture);
        });
    }

    private static T Shown<T>(MainWindow window, Func<T, bool>? which = null) where T : Control =>
        Headings.Under(window.Area.Page!).OfType<T>().First(c => c.IsVisible && which?.Invoke(c) != false);

    [Fact]
    public void ATileOpensItsSetAndKeepsTheFocus() => Open(async (window, fixture) =>
    {
        Assert.Empty(Headings.Under(window.Area.Page!).OfType<TableList>());
        var tile = Shown<ChoiceTile>(window, t => t.DataContext is TweakSetTile { Id: TweakSet.Privacy });
        tile.Focus();
        await Press(Key.Space);
        Assert.Same(tile, Keyboard.FocusedElement);
        Assert.True(tile.IsChosen);
        Assert.Equal(2, Headings.Under(window.Area.Page!).OfType<ClickCard>().Count(c => c.IsVisible && c.DataContext is TweakSetRow));
    });

    /// <summary>After the change the page is built from the new scan: the focus is on the same setting's switch.</summary>
    [Fact]
    public void TheSwitchInUseKeepsTheFocus() => Open(async (window, fixture) =>
    {
        fixture.Vm.OpenTweakSetCommand.Execute(TweakSet.Privacy);
        await Settle();
        static bool OfSecond(Control c) => c.DataContext is TweakSetRow { Tweak.Tweak.Id: Tailored };
        var toggle = Shown<Wpf.Ui.Controls.ToggleSwitch>(window, OfSecond);
        toggle.Focus();
        await Press(Key.Space);
        await fixture.Settled();
        await Settle();
        var now = Assert.IsType<Wpf.Ui.Controls.ToggleSwitch>(Keyboard.FocusedElement);
        Assert.True(OfSecond(now) && now.IsChecked == true);
    });

    [Fact]
    public void ALinkShowsTheTableAndTheButtonLeadsBack() => Open(async (window, fixture) =>
    {
        fixture.Vm.ShowTweakCommand.Execute(Extensions);
        await Settle();
        Assert.True(Shown<TableList>(window).IsVisible);
        var back = Shown<Wpf.Ui.Controls.Button>(window, b => b.Command == fixture.Vm.CloseTweakTableCommand);
        back.Focus();
        await Press(Key.Space);
        await Settle();
        Assert.True(Shown<ChoiceTile>(window).IsVisible);
        // Not lost with the button that had it.
        Assert.True(RowFocus.IsWithin((System.Windows.DependencyObject)Keyboard.FocusedElement!, window.Area), $"the focus is on {Keyboard.FocusedElement}");
    });
}
