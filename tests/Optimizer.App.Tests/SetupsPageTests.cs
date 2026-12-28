using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Setups;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;
using Page = Optimizer.App.ViewModels.Page;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>Windows tweaks, Setups, without its window: saving, switching, changing what is in one, names and files.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SetupsViewModelTests : IDisposable
{
    private const string Extensions = "explorer.fileExtensions", EndTask = "explorer.endTask", Mouse = "input.mouseAccelOff", Files = "explorer.multiSelectMenu";

    private readonly WindowFixture _window = new(Extensions, EndTask, Mouse, Files);

    public SetupsViewModelTests()
    {
        _window.App.Pc.RestorePoints.Enabled = true;
        _window.Settings.FullView = true;
    }

    public void Dispose() => _window.Dispose();

    private MainViewModel Vm => _window.Vm;
    private SetupsViewModel Setups => Vm.Setups;
    private FakeDialogs Dialogs => _window.App.Dialogs;
    private SetupStore Store => new(_window.App.Services.Store, TweakCatalog.Current);
    private string LastResult => Vm.ResultText ?? "";

    private static string T(string key, params object[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);
    private static Setup Of(string name, params string[] ids) => new(name, ids.Select(id => new SetupChange(id)).ToList());
    private TweakItemViewModel Row(string id) => Vm.Tweaks.Single(r => r.Tweak.Id == id);
    private bool IsApplied(string id) => _window.App.Services.Store.Get(id) is not null;

    private async Task OpenAsync(params Setup[] saved)
    {
        foreach (var setup in saved) Store.Save(setup);
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Setups;
        await Setups.EnsureLoadedAsync();
    }

    [Fact]
    public void TheSuggestionsAreThereBeforeAnythingIsSaved() => SingleThread.Run(async () =>
    {
        await OpenAsync();
        Assert.True(Setups.HasNoOwn);
        Assert.Equal(StarterSetup.All.Select(s => s.NameIn(Loc.Instance.Language)), Setups.Starters.Select(r => r.Name));
        Assert.All(Setups.Starters, r => Assert.False(r.IsOwn));
        Assert.Empty(Store.All());
        // The menu of the table: the setups, a line, the way to the page.
        Assert.Equal(StarterSetup.All.Count + 2, Setups.Menu.Count);
        Assert.IsType<SetupMenuBreak>(Setups.Menu[^2]);
        Vm.CurrentPage = Page.Tweaks;
        var manage = Assert.IsType<SetupMenuLine>(Setups.Menu[^1]);
        manage.Command.Execute(manage.Row);
        Assert.Equal(Page.Setups, Vm.CurrentPage);
    });

    /// <summary>One saved under the name of a suggestion stands in its place, in any language.</summary>
    [Fact]
    public void ASetupWithTheNameOfASuggestionTakesItsPlace() => SingleThread.Run(async () =>
    {
        var play = StarterSetup.All.Single(s => s.Id == "play");
        await OpenAsync(Of(play.Name["de"], Mouse));
        Assert.Equal(play.Name["de"], Assert.Single(Setups.Own).Name);
        Assert.DoesNotContain(Setups.Starters, r => r.Starter == play);
    });

    /// <summary>Two switches: each turns on its own and the second takes back what the first turned on; a change made by hand stays.</summary>
    [Fact]
    public void ASwitchTurnsOnAndTakesBack() => SingleThread.Run(async () =>
    {
        await OpenAsync(Of("Work", Extensions, EndTask), Of("Home", EndTask, Mouse));
        await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Files)!);
        SetupRow Own(string name) => Setups.Own.Single(r => r.Name == name);

        await Setups.SwitchCommand.ExecuteAsync(Own("Work"));
        await Setups.Loading;
        Assert.True(IsApplied(Extensions) && IsApplied(EndTask) && IsApplied(Files));
        Assert.Equal((true, false), (Own("Work").IsCurrent, Own("Work").CanSwitch));
        Assert.Equal((T("Setups_InUse"), T("Setups_InUseTip"), null), (Own("Work").UseText, Own("Work").UseTip, Own("Home").UseText));
        // One of its changes is undone by hand: "in use" would not be true any more, and the setup can be switched to again.
        Assert.True(await Vm.Runner.UndoAsync(TweakCatalog.Current.Get(Extensions)!));
        await Setups.Loading;
        Assert.Equal((true, true, T("Setups_Changed"), T("Setups_ChangedTip")), (Own("Work").IsCurrent, Own("Work").CanSwitch, Own("Work").UseText, Own("Work").UseTip));
        await Setups.SwitchCommand.ExecuteAsync(Own("Work"));
        await Setups.Loading;
        Assert.Equal((true, false), (Own("Work").IsCurrent, Own("Work").CanSwitch));
        Assert.Equal($"{T("Setups_Count", 2)} {T("Setups_AllOn")}", Own("Work").Summary);
        Assert.Equal($"{T("Setups_Count", 2)} {T("Setups_ToDo", 1)} {T("Setups_TakesBack", 1)}", Own("Home").Summary);
        Assert.Equal([T("Setups_LineOn"), T("Setups_LineToDo")], Own("Home").Lines.OrderByDescending(l => l.IsOn).Select(l => l.State));

        await Setups.SwitchCommand.ExecuteAsync(Own("Home"));
        await Setups.Loading;
        Assert.Equal((false, true, true, true), (IsApplied(Extensions), IsApplied(EndTask), IsApplied(Mouse), IsApplied(Files)));
        Assert.Equal((false, true), (Own("Work").IsCurrent, Own("Home").IsCurrent));
        // In the menu as well: the one in use cannot be chosen again.
        var lines = Setups.Menu.OfType<SetupMenuLine>().ToList();
        Assert.Equal((T("Setups_InUse"), false), (lines.Single(l => l.Text == "Home").Note, lines.Single(l => l.Text == "Home").IsEnabled));
        Assert.Equal(((string?)null, true), (lines.Single(l => l.Text == "Work").Note, lines.Single(l => l.Text == "Work").IsEnabled));
    });

    [Fact]
    public void ACancelledSwitchChangesNothing() => SingleThread.Run(async () =>
    {
        await OpenAsync(Of("Work", Extensions));
        Dialogs.ConfirmApplyResult = null;
        await Setups.SwitchCommand.ExecuteAsync(Setups.Own[0]);
        Assert.Equal((1, false, null), (Dialogs.ConfirmApplyCalls, IsApplied(Extensions), Store.Current));
    });

    /// <summary>What this PC cannot take is named in the row with the reason, and the rest can still be switched to.</summary>
    [Fact]
    public void WhatThisPcCannotTakeIsNamed() => SingleThread.Run(async () =>
    {
        await OpenAsync(Of("Work", Extensions, "a.tweakFromLater"));
        var row = Assert.Single(Setups.Own);
        Assert.Equal($"{T("Setups_Count", 2)} {T("Setups_ToDo", 1)} {T("Setups_NotHere", 1)}", row.Summary);
        Assert.Equal(T("Import_Why_Unknown"), row.Lines.Single(l => l.Title == "a.tweakFromLater").State);
        Assert.True(row.CanSwitch);
    });

    /// <summary>Ticking and saving applies nothing, and the ticks are gone afterwards.</summary>
    [Fact]
    public void TheTickedRowsBecomeASetup() => SingleThread.Run(async () =>
    {
        await OpenAsync();
        Vm.CurrentPage = Page.Tweaks;
        Row(Extensions).IsPicked = Row(Files).IsPicked = true;
        // Cancelled: nothing is saved, and the ticks stay.
        Dialogs.Naming = _ => null;
        await Vm.SavePickedAsSetupCommand.ExecuteAsync(null);
        Assert.Equal((0, true), (Store.All().Count, Vm.HasPicks));

        Dialogs.Naming = _ => "  Work ";
        await Vm.SavePickedAsSetupCommand.ExecuteAsync(null);
        var saved = Assert.Single(Store.All());
        Assert.Equal(("Work", 2), (saved.Name, saved.Changes.Count));
        // The number a switch would write is kept with it.
        Assert.Equal(TweakCatalog.Current.Get(Files)!.RecommendedValue, saved.Changes.Single(c => c.TweakId == Files).Value);
        Assert.Equal((false, 0, T("Setups_Saved", "Work")), (Vm.HasPicks, Dialogs.ConfirmApplyCalls, LastResult));
        Assert.Equal("Work", Assert.Single(Setups.Own).Name);
    });

    /// <summary>The name decides: empty is refused, one that exists is replaced with a hint, and the first proposal is free.</summary>
    [Fact]
    public void TheNameIsJudgedWhileItIsTyped() => SingleThread.Run(async () =>
    {
        await OpenAsync(Of(T("Setups_NewName"), Mouse));
        Vm.CurrentPage = Page.Tweaks;
        Row(Extensions).IsPicked = true;
        await Vm.SavePickedAsSetupCommand.ExecuteAsync(null);
        var question = Assert.Single(Dialogs.NameQuestions);
        Assert.Equal($"{T("Setups_NewName")} 2", question.Name);
        Assert.Equal(new NameCheck(false), question.Check("  "));
        Assert.Equal(new NameCheck(true, T("Setups_NameReplaces")), question.Check(T("Setups_NewName").ToUpperInvariant()));
        Assert.Equal(new NameCheck(true), question.Check("Other"));
        Assert.Equal(2, Store.All().Count);
    });

    /// <summary>
    /// Changing what is in a setup: its tweaks are ticked and nothing else; what has no row here and the numbers it gives stay in
    /// it when it is saved.
    /// </summary>
    [Fact]
    public void ASetupIsChangedInTheTable() => SingleThread.Run(async () =>
    {
        await OpenAsync(new Setup("Work", [new(Extensions), new(Files, 60), new("a.tweakFromLater")]));
        Vm.CurrentPage = Page.Tweaks;
        Row(Mouse).IsPicked = true;
        Vm.TweakSearch = "mouse";
        Vm.CurrentPage = Page.Setups;

        Setups.EditCommand.Execute(Setups.Own[0]);
        Assert.Equal((Page.Tweaks, ""), (Vm.CurrentPage, Vm.TweakSearch));
        Assert.Equal([Extensions, Files], Vm.Tweaks.Where(r => r.IsPicked).Select(r => r.Tweak.Id).Order());
        Assert.Equal(T("Setups_EditingKept", "Work", 1), LastResult);

        Row(Extensions).IsPicked = false;
        Row(EndTask).IsPicked = true;
        await Vm.SavePickedAsSetupCommand.ExecuteAsync(null);
        var question = Assert.Single(Dialogs.NameQuestions);
        // Its own name is no name to warn about.
        Assert.Equal(("Work", new NameCheck(true)), (question.Name, question.Check("Work")));
        var saved = Assert.Single(Store.All());
        Assert.Equal([("a.tweakFromLater", null), (EndTask, null), (Files, 60L)], saved.Changes.OrderBy(c => c.TweakId, StringComparer.Ordinal).Select(c => (c.TweakId, c.Value)));

        // The next ticks are not that setup's any more.
        Row(Mouse).IsPicked = true;
        Assert.Equal([Mouse], Vm.PickedSetup().Changes.Select(c => c.TweakId));
    });

    /// <summary>
    /// The page Setups can be opened from the search in the simple view, where the Tweaks page has four sets: what leads from
    /// it to the list opens the list, with the button that saves the setup. The message named a button that was not there.
    /// </summary>
    [Fact]
    public void ASetupIsChangedInTheTableOfTheSimpleViewToo() => SingleThread.Run(async () =>
    {
        _window.Settings.FullView = false;
        await OpenAsync(new Setup("Work", [new(Extensions)]));
        Assert.False(Vm.CanSavePicks);
        Setups.EditCommand.Execute(Setups.Own[0]);
        Assert.Equal((Page.Tweaks, true, true), (Vm.CurrentPage, Vm.ShowsTweakTable, Vm.CanSavePicks));
        Row(Extensions).IsPicked = false;
        Assert.False(Vm.CanSavePicks);

        Vm.CurrentPage = Page.Setups;
        Setups.ShowTableCommand.Execute(null);
        Assert.Equal((Page.Tweaks, true), (Vm.CurrentPage, Vm.ShowsTweakTable));

        Vm.CurrentPage = Page.PowerPlan;
        Vm.PowerPlan.ChoosePlanCommand.Execute(null);
        Assert.Equal((Page.Tweaks, true), (Vm.CurrentPage, Vm.ShowsTweakTable));
        Vm.FullView = true;
        Assert.True(Vm.CanSavePicks);
    });

    /// <summary>However the ticks of a setup went, the next ones are a new setup and never replace that one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TicksAfterAnEditedSetupAreNotThatSetupsAnyMore(bool turnedOn) => SingleThread.Run(async () =>
    {
        await OpenAsync(new Setup("Work", [new(Extensions), new("a.tweakFromLater")]));
        Setups.EditCommand.Execute(Setups.Own[0]);
        if (turnedOn) await Vm.TurnOnPickedCommand.ExecuteAsync(null);
        else Row(Extensions).IsPicked = false;
        Assert.False(Vm.HasPicks);
        Vm.CurrentPage = Page.Tweaks;
        Row(Mouse).IsPicked = true;
        Assert.Equal(("", Mouse), (Vm.PickedSetup().Name, Assert.Single(Vm.PickedSetup().Changes).TweakId));
        await Vm.SavePickedAsSetupCommand.ExecuteAsync(null);
        Assert.NotEqual("Work", Assert.Single(Dialogs.NameQuestions).Name);
        Assert.Equal(2, Store.All().Count);
    });

    /// <summary>"Before and after" on Games: its buttons are off during a scan and must not stay so when it is over.</summary>
    [Fact]
    public void TheTestOnGamesCanGoOnAfterAScan() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Games;
        var test = Vm.Games.BeforeAfter!;
        var last = new Dictionary<string, bool>();
        test.ChangeCommand.CanExecuteChanged += (_, _) => last["change"] = test.ChangeCommand.CanExecute(null);
        test.TakeBackCommand.CanExecuteChanged += (_, _) => last["back"] = test.TakeBackCommand.CanExecute(null);
        await Vm.ScanAsync();
        Assert.Equal((true, true), (last["change"], last["back"]));
    });

    /// <summary>A suggestion that is changed is saved as one of the user's own, under its name.</summary>
    [Fact]
    public void ASuggestionIsChangedIntoAnOwnOne() => SingleThread.Run(async () =>
    {
        await OpenAsync();
        var play = Setups.Starters.Single(r => r.Starter!.Id == "play");
        Setups.EditCommand.Execute(play);
        Assert.Equal([Mouse], Vm.Tweaks.Where(r => r.IsPicked).Select(r => r.Tweak.Id));
        await Vm.SavePickedAsSetupCommand.ExecuteAsync(null);
        Assert.Equal(play.Name, Assert.Single(Dialogs.NameQuestions).Name);
        Assert.Equal(play.Setup.Changes.Select(c => c.TweakId).Order(), Assert.Single(Store.All()).Changes.Select(c => c.TweakId).Order());
        Assert.DoesNotContain(Setups.Starters, r => r.Starter!.Id == "play");
    });

    [Fact]
    public void WhatTuneroTurnedOnBecomesASetup() => SingleThread.Run(async () =>
    {
        await OpenAsync();
        await Setups.SaveMineCommand.ExecuteAsync(null);
        Assert.Equal((0, T("Setups_NoneMine")), (Dialogs.NameQuestions.Count, LastResult));

        await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Mouse)!);
        await Vm.ScanAsync();
        await Setups.SaveMineCommand.ExecuteAsync(null);
        var saved = Assert.Single(Store.All());
        Assert.Equal((T("Setups_MineName"), Mouse), (saved.Name, Assert.Single(saved.Changes).TweakId));
        Assert.True(Assert.Single(Setups.Own).IsOpen);
    });

    /// <summary>Before the first scan nobody knows what Tunero turned on, and "nothing yet" was wrong. While one runs the button waits for it.</summary>
    [Fact]
    public void SavingWhatIsOnWaitsForTheScan() => SingleThread.Run(async () =>
    {
        Vm.CurrentPage = Page.Setups;
        await Setups.EnsureLoadedAsync();
        await Setups.SaveMineCommand.ExecuteAsync(null);
        Assert.Equal((0, T("TweakSet_Reading")), (Dialogs.NameQuestions.Count, LastResult));

        await Vm.ScanAsync();
        await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Mouse)!);
        var scan = Vm.ScanAsync();
        await Setups.SaveMineCommand.ExecuteAsync(null);
        await scan;
        Assert.Equal(Mouse, Assert.Single(Assert.Single(Store.All()).Changes).TweakId);
    });

    [Fact]
    public void RenameAndDelete() => SingleThread.Run(async () =>
    {
        await OpenAsync(Of("Work", Extensions), Of("Home", Mouse));
        SetupRow Own(string name) => Setups.Own.Single(r => r.Name == name);
        // The name of the other one is taken; the fake dialog gives back only what the question allows.
        Dialogs.Naming = _ => "home";
        await Setups.RenameCommand.ExecuteAsync(Own("Work"));
        Assert.Equal(new NameCheck(false, T("Setups_NameTaken")), Dialogs.NameQuestions[^1].Check("home"));
        Assert.Equal(["Home", "Work"], Setups.Own.Select(r => r.Name));

        Dialogs.Naming = _ => "Office";
        await Setups.RenameCommand.ExecuteAsync(Own("Work"));
        Assert.Equal(["Home", "Office"], Setups.Own.Select(r => r.Name));
        Assert.Equal(T("Setups_Renamed", "Office"), LastResult);

        Dialogs.Answer = false;
        await Setups.DeleteCommand.ExecuteAsync(Own("Office"));
        Assert.Equal(2, Store.All().Count);
        Dialogs.Answer = true;
        await Setups.DeleteCommand.ExecuteAsync(Own("Office"));
        Assert.Equal("Home", Assert.Single(Store.All()).Name);
        Assert.Equal("Home", Assert.Single(Setups.Own).Name);
        // Enter must not delete: Cancel has the focus.
        Assert.All(Dialogs.AskedFocusPrimary, Assert.False);
    });

    /// <summary>Out and in again: the same content under a free name, and nothing on the PC changes.</summary>
    [Fact]
    public void AFileCarriesASetupToAnotherPc() => SingleThread.Run(async () =>
    {
        await OpenAsync(new Setup("Work: 1/2", [new(Extensions), new(Files, 60)]));
        Dialogs.SaveFile = Dialogs.OpenFile = Path.Combine(_window.App.ProfileFolder, "setup.json");
        await Setups.ExportCommand.ExecuteAsync(Setups.Own[0]);
        Assert.DoesNotContain(Dialogs.SaveRequests[^1].Name, c => Path.GetInvalidFileNameChars().Contains(c));

        await Setups.ImportCommand.ExecuteAsync(null);
        var copy = Setups.Own.Single(r => r.Name == "Work: 1/2 2");
        Assert.Equal([(Extensions, null), (Files, 60L)], copy.Setup.Changes.OrderBy(c => c.TweakId, StringComparer.Ordinal).Select(c => (c.TweakId, c.Value)));
        Assert.Equal((true, 0, T("Setups_Imported", copy.Name)), (copy.IsOpen, Dialogs.ConfirmApplyCalls, LastResult));

        await File.WriteAllTextAsync(Dialogs.OpenFile, "{}");
        await Setups.ImportCommand.ExecuteAsync(null);
        Assert.Equal((2, T("Transfer_Invalid")), (Store.All().Count, LastResult));
    });

    /// <summary>A change made elsewhere shows in the rows: the page reads again.</summary>
    [Fact]
    public void AChangeElsewhereShowsInTheRows() => SingleThread.Run(async () =>
    {
        await OpenAsync(Of("Work", Extensions));
        Assert.True(Setups.Own[0].CanSwitch);
        await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Extensions)!);
        await Setups.Loading;
        Assert.False(Setups.Own[0].CanSwitch);
    });
}

/// <summary>The page, the menu beside the table's filter and the question for a name in the real window.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class SetupsPageTests(RealWindow real)
{
    private static FrameworkElement View(MainWindow window, Page page) => (FrameworkElement)window.GetService(PageRegistry.Of(page).View)!;

    private static IEnumerable<T> Shown<T>(DependencyObject under) where T : FrameworkElement => Headings.Under(under).OfType<T>().Where(e => e.IsVisible);

    private sealed class Listener(List<string> problems) : TraceListener
    {
        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (message is not null && BindingMessages.Problem(message) is { } problem) problems.Add(problem);
        }
    }

    /// <summary>A switch makes the cards anew: the keyboard stays on the card, not at the start of the window.</summary>
    [Fact]
    public void TheKeyboardStaysOnTheSetupAfterASwitch()
    {
        using var fixture = new WindowFixture("input.mouseAccelOff", "explorer.fileExtensions");
        fixture.App.Pc.RestorePoints.Enabled = true;
        fixture.Settings.FullView = true;
        var store = new SetupStore(fixture.App.Services.Store, TweakCatalog.Current);
        store.Save(new Setup("Home", [new("input.mouseAccelOff")]));
        store.Save(new Setup("Work", [new("explorer.fileExtensions")]));
        real.Run(fixture, async window =>
        {
            fixture.Vm.CurrentPage = Page.Setups;
            await Until(() => fixture.Vm.Setups.Own.Count == 2, "the saved setups");
            await Settle();
            var page = View(window, Page.Setups);
            var work = fixture.Vm.Setups.Own.Single(s => s.Name == "Work");
            var button = Shown<Wpf.Ui.Controls.Button>(page).Single(b => ReferenceEquals(b.CommandParameter, work) && b.Command == fixture.Vm.Setups.SwitchCommand);
            button.Focus();
            button.Command.Execute(button.CommandParameter);
            await Until(() => fixture.Vm.Setups.Own.Any(s => s is { Name: "Work", IsCurrent: true }), "the switch");
            await fixture.Settled();
            await Settle();
            Assert.Equal("Work", ((Keyboard.FocusedElement as FrameworkElement)?.DataContext as SetupRow)?.Name);
        });
    }

    [Fact]
    public void TheMenuSwitchesAndTheCardOpensByKeyboard()
    {
        using var fixture = new WindowFixture("input.mouseAccelOff", "explorer.fileExtensions");
        fixture.App.Pc.RestorePoints.Enabled = true;
        fixture.Settings.FullView = true;
        new SetupStore(fixture.App.Services.Store, TweakCatalog.Current).Save(new Setup("Work", [new("explorer.fileExtensions")]));
        real.Run(fixture, async window =>
        {
            var problems = new List<string>();
            using var listener = new Listener(problems);
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            try
            {
                fixture.Vm.CurrentPage = Page.Tweaks;
                await Until(() => fixture.Vm.Setups.Own.Count == 1, "the saved setup");
                await Settle();
                var button = Shown<Wpf.Ui.Controls.DropDownButton>(View(window, Page.Tweaks)).Single(b => b.Name == "SetupsButton");
                button.Focus();
                await Press(Key.Enter);
                var menu = (ContextMenu)button.Flyout!;
                await Until(() => menu.IsOpen, "the menu");
                await Settle();
                var items = Enumerable.Range(0, menu.Items.Count).Select(i => menu.ItemContainerGenerator.ContainerFromIndex(i)!).ToList();
                Assert.Equal(["Work", .. StarterSetup.All.Select(s => s.NameIn(Loc.Instance.Language)), Loc.Instance["Setups_MenuManage"]], items.OfType<MenuItem>().Select(i => i.Header));
                Assert.Single(items.OfType<Separator>());
                var work = (MenuItem)items[0];
                Assert.True(work.IsEnabled);
                work.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                work.Command.Execute(work.CommandParameter);
                await Until(() => fixture.Vm.Setups.Own is [{ IsCurrent: true }], "the switch");
                menu.IsOpen = false;

                fixture.Vm.CurrentPage = Page.Setups;
                await Settle();
                var page = View(window, Page.Setups);
                var card = Shown<Wpf.Ui.Controls.CardExpander>(page).First();
                Assert.Equal("Work", ((SetupRow)card.DataContext).Name);
                card.IsExpanded = true;
                await Settle();
                Assert.True(((SetupRow)card.DataContext).IsOpen);
                Assert.Contains(Shown<System.Windows.Controls.TextBlock>(card), t => t.Text == Loc.Instance["Setups_LineOn"]);
                // Everything in it is on: no button that would do nothing.
                Assert.DoesNotContain(Shown<Wpf.Ui.Controls.Button>(card), b => Equals(b.Content, Loc.Instance["Sheet_Switch"]));
            }
            finally
            {
                PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            }
            Assert.Empty(problems);
        });
    }
}
