using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// What the Tweaks page lists and offers through the window's view model on a fake PC: the group for games, the views of
/// settings made outside the app, the filters, the group for Windows Settings, and the copy and open buttons of the details.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class TweaksPageViewTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Extensions = "explorer.fileExtensions", Menu = "explorer.classicContextMenu", Consumer = "privacy.consumerFeaturesOff";

    private readonly WindowFixture _window = new(Mouse, GameMode, Extensions, Menu, Consumer);
    private readonly string _language = Loc.Instance.Language;

    /// <summary>The pointer precision is off already, as another tool or the user leaves it; Game Mode is off too.</summary>
    public TweaksPageViewTests()
    {
        _window.Scan.BaseFacts.Set("os.edition", "Professional");
        foreach (var name in new[] { "MouseSpeed", "MouseThreshold1", "MouseThreshold2" })
            RegistryValue.Write(_window.App.Pc.Registry, Hive.User, @"Control Panel\Mouse", name, "string", "0");
        foreach (var name in new[] { "AutoGameModeEnabled", "AllowAutoGameMode" })
            RegistryValue.Write(_window.App.Pc.Registry, Hive.User, @"Software\Microsoft\GameBar", name, "dword", "0");
    }

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private MainViewModel Vm => _window.Vm;

    private TweakItemViewModel Row(string id) => Vm.Tweaks.Single(t => t.Tweak.Id == id);

    private List<TweakGroupRow> Groups => Vm.TweakRows.OfType<TweakGroupRow>().ToList();

    private string[] Listed => [.. Vm.Tweaks.Select(t => t.Tweak.Id).Order(StringComparer.Ordinal)];

    private TweakFilterOption Filter(string key) => Vm.TweakStateFilters.Concat(Vm.TweakTagFilters).Single(f => f.Key == key);

    /// <summary>
    /// In a gaming profile what can help in games stands before the sections, open, and the head of the impact column says that
    /// the numbers are about games.
    /// </summary>
    [Fact]
    public void WhatCanHelpInGamesComesFirst() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var groups = Groups;
        Assert.Equal("windows", groups[^1].Key);
        var games = groups.Single(g => g.Items.Any(i => i.Tweak.Id == Mouse));
        Assert.Equal(("games", true), (games.Key, games.IsExpanded));
        Assert.Equal("desktop", ((TweakGroupRow)Vm.TweakRows[Vm.TweakRows.IndexOf(games.Items[^1]) + 1]).Key);
        Assert.Equal(Loc.Instance["Tweaks_HeadImpactGames"], Vm.TweakImpactHead);
    });

    /// <summary>
    /// The page opens with the view of the profile: a search that finds nothing in it says how many tweaks it would find
    /// outside the view, the impact filter and the check boxes, and one click lists them.
    /// </summary>
    [Fact]
    public void ASearchNamesTheMatchesTheViewHides() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var title = Row(Extensions).Title;
        Vm.TweakViewMode = TweakView.Changed;
        Vm.TweakImpactMin = 5;
        Filter("signOut").IsOn = true;
        Assert.True(Vm.TweaksNoMatch);
        // Without a search the filters are what was asked for.
        Assert.Null(Vm.HiddenTweakMatches);

        Vm.TweakSearch = title;
        Assert.True(Vm.TweaksNoMatch);
        Assert.Equal(Loc.Instance.Format("List_HiddenMatches", 1), Vm.HiddenTweakMatches);
        Assert.Contains(Vm.HiddenTweakMatches!, _window.Said[^1], StringComparison.Ordinal);

        Vm.ShowHiddenTweakMatchesCommand.Execute(null);
        Assert.Equal([Extensions], Listed);
        Assert.Equal((TweakView.All, 0, false, title), (Vm.TweakViewMode, Vm.TweakImpactMin, Vm.HasTweakFilters, Vm.TweakSearch));
        Assert.Null(Vm.HiddenTweakMatches);

        // The view stays when only another filter hides the match.
        Vm.TweakImpactMin = 5;
        Assert.Equal(Loc.Instance.Format("List_HiddenMatches", 1), Vm.HiddenTweakMatches);
        Vm.ShowHiddenTweakMatchesCommand.Execute(null);
        Assert.Equal([Extensions], Listed);
        Vm.TweakSearch = "no such tweak";
        Assert.Null(Vm.HiddenTweakMatches);
    });

    /// <summary>
    /// "Show matches outside the filters" is about one search: another one starts from the view and the filters that were
    /// chosen before, unless something else was chosen since. Typing on in the same search changes nothing.
    /// </summary>
    [Fact]
    public void TheNextSearchHasTheChosenViewAgain() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var title = Row(Extensions).Title;
        void Widen()
        {
            Vm.TweakSearch = title[..^1];
            Vm.ShowHiddenTweakMatchesCommand.Execute(null);
            Assert.Equal((TweakView.All, 0, false), (Vm.TweakViewMode, Vm.TweakImpactMin, Vm.HasTweakFilters));
        }

        Vm.TweakViewMode = TweakView.Changed;
        Vm.TweakImpactMin = 5;
        Filter("signOut").IsOn = true;
        Widen();
        Vm.TweakSearch = title;
        Assert.Equal([Extensions], Listed);
        Vm.TweakSearch = "mouse";
        Assert.Equal((TweakView.Changed, 5, true), (Vm.TweakViewMode, Vm.TweakImpactMin, Filter("signOut").IsOn));

        Widen();
        Vm.TweakSearch = "";
        Assert.Equal((TweakView.Changed, 5, true), (Vm.TweakViewMode, Vm.TweakImpactMin, Filter("signOut").IsOn));

        Widen();
        Vm.TweakViewMode = TweakView.NotSet;
        Vm.TweakSearch = "";
        Assert.Equal((TweakView.NotSet, false), (Vm.TweakViewMode, Vm.HasTweakFilters));
    });

    /// <summary>What Windows keeps from working here is listed closed at the end, is never counted as set, and opens Windows Settings from the row and the details.</summary>
    [Fact]
    public void WhatTuneroCannotChangeLeadsToWindowsSettings() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var group = Groups.Single(g => g.Key == "windows");
        Assert.False(group.IsExpanded);
        var row = Assert.Single(group.Items);
        Assert.Equal((Consumer, true, false), (row.Tweak.Id, row.OffersSettings, row.ShowSwitch));
        Assert.Null(group.Best);
        Assert.Equal(Loc.Instance.Format("Tweaks_GroupWindowsCount", 1), group.Summary);
        Assert.Equal(Loc.Instance.Format("Tweaks_Summary", 5), Vm.TweaksSummary);
        Vm.OpenWindowsSettingsCommand.Execute(row);
        // Any other row has no page to open, and a tag of another kind of row is not a tweak at all.
        Vm.OpenWindowsSettingsCommand.Execute(Row(Mouse));
        Vm.OpenWindowsSettingsCommand.Execute(group);
        Assert.Equal([row.Tweak.SettingsUri!], _window.Links);
        // The narrow views leave it out.
        Vm.TweakViewMode = TweakView.Recommended;
        Assert.DoesNotContain(Consumer, Listed);
    });

    /// <summary>
    /// A change of this app stays in its view when Windows no longer follows it here (a policy on Home, where 1.8.5 still
    /// offered it): the row says why, stands in its section and has Undo, alone and with others.
    /// </summary>
    [Fact]
    public void AChangeThatNoLongerAppliesIsListedWithItsUndo() => SingleThread.Run(async () =>
    {
        _window.Scan.BaseFacts.Set("os.edition", "Enterprise");
        await Vm.ScanAsync();
        Assert.True(await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Consumer)!));
        _window.Scan.BaseFacts.Set("os.edition", "Core");
        await Vm.ScanAsync();

        foreach (var view in new[] { TweakView.Changed, TweakView.All })
        {
            Vm.TweakViewMode = view;
            Assert.Contains(Consumer, Listed);
            Assert.Equal(view == TweakView.Changed ? Loc.Instance.Format("Tweaks_SummaryShown", 1, 5) : Loc.Instance.Format("Tweaks_Summary", 5), Vm.TweaksSummary);
            Assert.Equal(1, Vm.TweakChips.All.Single(c => c.Key == nameof(TweakView.Changed)).Count);
            Assert.DoesNotContain(Groups, g => g.Key == "windows");
        }
        Vm.TweakViewMode = TweakView.Changed;
        var row = Row(Consumer);
        Assert.True(Groups.Single().IsExpanded);
        Assert.Equal((TweakState.NotApplicable, RowAction.Undo, PickKind.Undo, true), (row.Status_.State, row.Action, row.Pick, row.OffersUndo));

        // The list reuses a card for a heading: the button asks and may be pressed with that kind of row too.
        Assert.True(Vm.UndoRowCommand.CanExecute(Groups.Single()));
        await Vm.UndoRowCommand.ExecuteAsync(Groups.Single());
        Assert.True(_window.App.Services.Store.Exists(Consumer));
        await Vm.UndoRowCommand.ExecuteAsync(row);
        await _window.Settled();
        Assert.False(_window.App.Services.Store.Exists(Consumer));
        Assert.Empty(Listed);
        Vm.TweakViewMode = TweakView.All;
        Assert.Equal([Consumer], Groups.Single(g => g.Key == "windows").Items.Select(i => i.Tweak.Id));
        Assert.False(Row(Consumer).OffersUndo);
    });

    /// <summary>A setting made outside Tunero has a filter and stands among what differs from Windows; ticked, it goes back to the Windows default.</summary>
    [Fact]
    public void SettingsMadeOutsideGoBackToTheWindowsDefault() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Filter("outside").IsOn = true;
        Assert.Equal([Mouse], Listed);
        Assert.Null(Vm.TweakViewNote);
        Vm.ClearTweakFiltersCommand.Execute(null);
        Vm.TweakViewMode = TweakView.DifferentFromDefault;
        Assert.Contains(Mouse, Listed);
        Assert.DoesNotContain(Extensions, Listed);

        Assert.NotNull(Vm.TweakViewNote);

        Row(Mouse).IsPicked = true;
        Assert.Equal((0, 0, 1), (Vm.PickedOnCount, Vm.PickedUndoCount, Vm.PickedDefaultCount));
        // The tick is the row's, whatever the list shows.
        Vm.TweakViewMode = TweakView.Recommended;
        Assert.True(Vm.HasPicks);
        Vm.TweakViewMode = TweakView.DifferentFromDefault;
        Assert.True(Row(Mouse).IsPicked);

        await Vm.SetBackPickedCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.True(_window.App.Services.Store.Exists(WindowsDefaults.IdFor(Mouse)));
        Assert.Equal("1", RegistryValue.Read(_window.App.Pc.Registry, Hive.User, @"Control Panel\Mouse", "MouseSpeed").Data);
        Assert.False(Vm.HasPicks);
        Assert.DoesNotContain(Mouse, Listed);
    });

    /// <summary>A tweak with only some of its values set does not count as set in its group: the filter lists it as partly applied, and "Not set" too.</summary>
    [Fact]
    public void APartlyAppliedTweakIsNotCountedAsSet() => SingleThread.Run(async () =>
    {
        RegistryValue.Write(_window.App.Pc.Registry, Hive.User, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", "dword", "1");
        await Vm.ScanAsync();
        Assert.Contains("(1)", Filter("partly").Text, StringComparison.Ordinal);
        Assert.Contains("(1)", Filter("outside").Text, StringComparison.Ordinal);
        Assert.Contains(Row(GameMode), Vm.Tweaks.Where(t => MainViewModel.IsInView(TweakView.NotSet, new ProfiledTweak(t.Status_, 0, true, false, null), here: true)));
        var group = Groups.Single(g => g.Items.Any(i => i.Tweak.Id == GameMode));
        Assert.Equal(Loc.Instance.Format("Tweaks_GroupCount", group.Items.Count, group.Items.Count(i => i.Tweak.Id == Mouse)), group.Summary);
    });

    /// <summary>The filters by state and tag narrow the list, say what they do while closed, and give way when a search result is opened.</summary>
    [Fact]
    public void FiltersNarrowTheList() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.Contains("(1)", Filter("outside").Text, StringComparison.Ordinal);
        Assert.Null(Vm.TweakFiltersActive);

        Filter("outside").IsOn = true;
        Assert.Equal([Mouse], Listed);
        Assert.Equal(Loc.Instance.Format("TweakFilter_ButtonCount", 1), Vm.TweakFilterText);
        Assert.Equal(Loc.Instance.Format("TweakFilter_ActiveOnly", Loc.Instance["Tweak_AlreadyOnShort"]), Vm.TweakFiltersActive);
        Assert.Equal(Vm.TweaksSummary, _window.Said[^1]);

        Vm.ClearTweakFiltersCommand.Execute(null);
        Assert.Contains(Menu, Listed);
        Filter("undocumented").IsOn = true;
        Assert.Contains(Menu, Listed);
        Assert.DoesNotContain(Extensions, Listed);
        Vm.TweakTagsHide = true;
        Assert.DoesNotContain(Menu, Listed);
        Assert.Contains(Extensions, Listed);

        Vm.ShowTweakCommand.Execute(Menu);
        Assert.False(Vm.HasTweakFilters);
        Assert.Equal(Menu, (Vm.SelectedItem as TweakItemViewModel)?.Tweak.Id);
    });

    /// <summary>
    /// Every chip says how many tweaks it leaves, with the search and the filters in use; a chip without any is off, except the
    /// one that is chosen.
    /// </summary>
    [Fact]
    public void TheChipsCountWhatTheyLeave() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        int? Count(TweakView view) => Vm.TweakChips.All.Single(c => c.Key == view.ToString()).Count;
        foreach (var view in Enum.GetValues<TweakView>())
        {
            Vm.TweakViewMode = view;
            Assert.Equal(Listed.Length, Count(view));
        }
        Vm.TweakViewMode = TweakView.All;
        Assert.Equal(5, Count(TweakView.All));
        Vm.TweakSearch = Row(Extensions).Title;
        Assert.Equal((1, 1, 0), (Count(TweakView.All), Count(TweakView.NotSet), Count(TweakView.Changed)));
        Vm.TweakSearch = "";
        Filter("outside").IsOn = true;
        Assert.Equal((1, 0, 1), (Count(TweakView.All), Count(TweakView.NotSet), Count(TweakView.DifferentFromDefault)));
    });

    /// <summary>A click on a column's head sorts the whole list without its groups, the second turns it around, the third brings the groups back.</summary>
    [Fact]
    public void AColumnSortsTheWholeList() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var rows = Vm.Tweaks.ToList();
        Vm.TweakSort.By("name");
        Assert.False(Vm.TweaksGrouped);
        Assert.Equal(rows.Select(r => r.Title).Order(StringComparer.CurrentCultureIgnoreCase), Vm.TweakRows.Cast<TweakItemViewModel>().Select(r => r.Title));
        Vm.TweakSort.By("name");
        Assert.Equal(rows.Select(r => r.Title).OrderDescending(StringComparer.CurrentCultureIgnoreCase), Vm.TweakRows.Cast<TweakItemViewModel>().Select(r => r.Title));
        Vm.TweakSort.By("name");
        Assert.True(Vm.TweaksGrouped);
        Assert.IsType<TweakGroupRow>(Vm.TweakRows[0]);

        Vm.TweakSort.By("impact", largestFirst: true);
        var impact = Vm.TweakRows.Cast<TweakItemViewModel>().Select(r => MainViewModel.TweakSortValue(r, "impact") as double? ?? -1).ToList();
        Assert.Equal(impact.OrderDescending(), impact);
        // The filters keep the order; a link to a group needs the groups.
        Vm.TweakViewMode = TweakView.NotSet;
        Assert.DoesNotContain(Vm.TweakRows, r => r is TweakGroupRow);
        foreach (var column in new[] { "affects", "risk", "needs", "state" }) foreach (var row in Vm.Tweaks) _ = MainViewModel.TweakSortValue(row, column);
        Assert.Throws<ArgumentOutOfRangeException>(() => MainViewModel.TweakSortValue(rows[0], "color"));
        Assert.Equal("desktop", Vm.OpenTweakGroup("desktop"));
        Assert.True(Vm.TweaksGrouped);
    });

    /// <summary>
    /// The rows stay the same objects while the search and the filters change (each key press built over two hundred of them),
    /// and a scan makes new ones, which take over the ticks.
    /// </summary>
    [Fact]
    public void RowsAreBuiltOncePerScan() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var row = Row(Extensions);
        row.IsPicked = true;
        Vm.TweakSearch = "x";
        Vm.TweakSearch = "";
        Assert.Same(row, Row(Extensions));
        await Vm.ScanAsync();
        Assert.NotSame(row, Row(Extensions));
        Assert.True(Row(Extensions).IsPicked);
        Assert.Equal(1, Vm.PickedOnCount);
        row.IsPicked = false;
        Assert.True(Vm.HasPicks);
    });

    /// <summary>
    /// The bar under the list: everything ticked with the box in the head or Ctrl+A, each command only with what it can do, a
    /// note for the rest, and what a run handled loses its tick.
    /// </summary>
    [Fact]
    public void TheBarWorksOnWhatIsTicked() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.Equal((false, false), (Vm.HasPicks, Vm.AllPickState));
        Vm.PickAllTweaksCommand.Execute(null);
        // What only Windows Settings can change here has no tick.
        Assert.Equal(4, Vm.Tweaks.Count(t => t.IsPicked));
        Assert.True(Vm.AllPickState);
        Assert.Equal((3, 0), (Vm.PickedOnCount, Vm.PickedUndoCount));
        Assert.Null(Vm.PickedNote);

        // Nothing listed, or nothing listed that can be ticked: "Select all shown" is not ticked for what is ticked elsewhere.
        Vm.TweakSearch = "no such tweak";
        Assert.Null(Vm.AllPickState);
        Vm.TweakSearch = "";
        Assert.True(Vm.AllPickState);

        Row(Mouse).IsPicked = false;
        Assert.Null(Vm.AllPickState);
        await Vm.TurnOnPickedCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.False(Vm.HasPicks);
        Assert.Equal(3, Vm.Tweaks.Count(t => t.Status_.HasBackup));

        Vm.ToggleAllPicksCommand.Execute(null);
        Assert.Equal((0, 3), (Vm.PickedOnCount, Vm.PickedUndoCount));
        Vm.ToggleAllPicksCommand.Execute(null);
        Assert.False(Vm.HasPicks);
        Vm.PickAllTweaksCommand.Execute(null);
        await Vm.UndoPickedCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal(0, Vm.Tweaks.Count(t => t.Status_.HasBackup));
        // The one that was set before is still ticked: undoing had nothing to do with it.
        Assert.Equal([Mouse], Vm.Tweaks.Where(t => t.IsPicked).Select(t => t.Tweak.Id));
    });

    /// <summary>
    /// What was set before is done as well once the ticked rows are applied. It kept its tick, and after "Undo all" the list
    /// had things ticked that nobody had ticked since.
    /// </summary>
    [Fact]
    public void NothingStaysTickedForAnUndoOfEverything() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Row(Mouse).IsPicked = true;
        await Vm.TurnOnPickedCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.True(Row(Mouse).IsOn);

        Row(Mouse).IsPicked = Row(Extensions).IsPicked = true;
        await Vm.TurnOnPickedCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.False(Vm.HasPicks);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Vm.UndoAllCommand).ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal((false, 0), (Vm.HasPicks, Vm.PickedOnCount));
    });

    /// <summary>
    /// A link or the search opens a tweak that is not for this PC in the view that lists it. Opened from the navigation later,
    /// the page has the view from before: every row said "Not applicable", and nobody had chosen that.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWayToATweakNotForThisPcLeavesNoViewBehind(bool search) => SingleThread.Run(async () =>
    {
        const string laptopOnly = "battery.boostOffDc";
        _window.Scan.Detect = facts => _window.App.Services.Engine.DetectAll([TweakCatalog.Current.Get(Extensions)!, TweakCatalog.Current.Get(laptopOnly)!], facts);
        _window.Scan.BaseFacts.Set("system.laptop", false);
        await Vm.ScanAsync();
        Vm.TweakViewMode = TweakView.NotSet;
        Vm.ShowTweakCommand.Execute(laptopOnly);
        Assert.Equal([laptopOnly], Listed);
        Assert.Equal(TweakView.NotForThisPc, Vm.TweakViewMode);
        if (search)
        {
            Vm.TweakSearch = Extensions;
        }
        else
        {
            Vm.OpenPlace(Views.Place.Overview);
            Vm.OpenPlace(Views.Place.Tweaks);
        }
        Assert.Equal(TweakView.NotSet, Vm.TweakViewMode);
        Assert.Equal([Extensions], Listed);
    });

    /// <summary>Ticks the filters hide still count, and the bar says how many there are.</summary>
    [Fact]
    public void TheBarSaysWhatIsTickedOutsideTheList() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Row(Mouse).IsPicked = Row(Extensions).IsPicked = true;
        Assert.Equal(Loc.Instance.Format("Tweaks_Picked", 2), Vm.TweaksPickedText);
        Vm.TweakSearch = Row(Extensions).Title;
        Assert.Equal(Loc.Instance.Format("Tweaks_PickedHidden", 2, 1), Vm.TweaksPickedText);
        Vm.TweakSearch = "";
        Assert.Equal(Loc.Instance.Format("Tweaks_Picked", 2), Vm.TweaksPickedText);
    });

    /// <summary>The details copy paths without the invisible breaks they are shown with, and show a script for the values and their undo.</summary>
    [Fact]
    public void TheDetailsCopyPathsAndScripts() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        await Vm.CopyTweakPathsCommand.ExecuteAsync(Row(Extensions));
        Assert.EndsWith("HideFileExt", _window.Copied[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(ClipboardText.Break, _window.Copied[^1], StringComparison.Ordinal);
        Assert.Contains(ClipboardText.Break, await Row(Extensions).MarkdownAsync(), StringComparison.Ordinal);

        await Vm.ShowTweakScriptCommand.ExecuteAsync(Row(Extensions));
        var script = _window.App.Dialogs.Scripts[^1];
        Assert.Equal(Row(Extensions).Title, script.Title);
        Assert.Contains("'HideFileExt', [int](0), 'DWord'", script.Text, StringComparison.Ordinal);
        script.IsUndo = true;
        Assert.Contains("DeleteValue('HideFileExt'", script.Text, StringComparison.Ordinal);

        // Set by something else: what was there before is not known, so there is no way back to write down.
        await Vm.ShowTweakScriptCommand.ExecuteAsync(Row(Mouse));
        script = _window.App.Dialogs.Scripts[^1];
        Assert.True(script.HasChanges);
        script.IsUndo = true;
        Assert.Equal((false, Loc.Instance["ScriptWindow_NoUndo"]), (script.HasChanges, script.LeftOutText));

        Vm.OpenRegistryKeyCommand.Execute(Row(Extensions));
        Assert.Equal([@"User Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"], _window.RegistryKeys);
    });

    /// <summary>The ticked rows as one script, also what is set already; and everything Tunero changed, which is nothing at first.</summary>
    [Fact]
    public void TickedRowsAndAllChangesBecomeOneScript() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        await Vm.ShowChangesScriptCommand.ExecuteAsync(null);
        Assert.Empty(_window.App.Dialogs.Scripts);
        Assert.Equal(Loc.Instance["Changes_ScriptNone"], Vm.ResultText);

        foreach (var id in new[] { Mouse, Extensions }) Row(id).IsPicked = true;
        await Vm.ShowPickedScriptCommand.ExecuteAsync(null);
        var script = Assert.Single(_window.App.Dialogs.Scripts);
        Assert.Equal(Loc.Instance.Format("ScriptWindow_TitleMany", 2), script.Title);
        Assert.Contains("'MouseSpeed'", script.Text, StringComparison.Ordinal);
        Assert.Contains("'HideFileExt'", script.Text, StringComparison.Ordinal);

        await Vm.ToggleAsync(Row(Extensions), true);
        await _window.Settled();
        await Vm.ShowChangesScriptCommand.ExecuteAsync(null);
        script = _window.App.Dialogs.Scripts[^1];
        Assert.Contains("'HideFileExt'", script.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("'MouseSpeed'", script.Text, StringComparison.Ordinal);
    });

    /// <summary>The full view starts with the exact values and says what was there before Tunero; the simple view keeps them where the explanation gets to them.</summary>
    [Fact]
    public void TheFullViewHasTheExactValuesFirst() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        await Vm.ScanAsync();
        static int At(string text, string heading) => text.IndexOf("## " + heading, StringComparison.Ordinal);
        Vm.FullView = true;
        var full = await Row(Extensions).MarkdownAsync();
        Assert.True(At(full, "What changes") < At(full, "Trade-offs"), full);
        var row = Row(Extensions);
        Vm.FullView = false;
        // The same row: only its document changes with the view.
        var simple = await row.MarkdownAsync();
        Assert.True(At(simple, "What changes") > At(simple, "Trade-offs"), simple);

        await Vm.ToggleAsync(Row(Extensions), true);
        await _window.Settled();
        var changed = await Row(Extensions).MarkdownAsync();
        Assert.True(changed.Contains("now **0**, before Tunero: not set", StringComparison.Ordinal), changed[At(changed, "What changes")..]);
        RegistryValue.Write(_window.App.Pc.Registry, Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "dword", "1");
        await Vm.ScanAsync();
        Assert.Contains("now 1, before Tunero: not set", await Row(Extensions).MarkdownAsync(), StringComparison.Ordinal);
        Assert.Contains("Tunero sets **0**", await Row(Extensions).MarkdownAsync(), StringComparison.Ordinal);
    });

    /// <summary>The details name where an undocumented value was last seen working.</summary>
    [Fact]
    public void TheDetailsNameTheBuildATweakWorkedOn() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var proven = Row(Menu).Tweak.ProvenOn!;
        Assert.Contains(proven.ToString(), await Row(Menu).MarkdownAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(Loc.Instance["Tweak_ProvenOn"].Split('{')[0], await Row(Extensions).MarkdownAsync(), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(new[] { "partly" }, new string[0], false, true)]
    [InlineData(new[] { "outside" }, new string[0], false, false)]
    [InlineData(new[] { "outside", "partly" }, new[] { "signOut" }, false, true)]
    [InlineData(new string[0], new[] { "audio" }, false, false)]
    [InlineData(new string[0], new[] { "audio", "signOut" }, false, true)]
    [InlineData(new string[0], new[] { "audio", "signOut" }, true, false)]
    [InlineData(new string[0], new[] { "audio" }, true, true)]
    public void SeveralFiltersWorkTogether(string[] states, string[] tags, bool hide, bool listed)
    {
        // Partly in place, takes effect after sign-out, and has nothing to do with sound.
        var tweak = TweakCatalog.Current.Get(Menu)!;
        Assert.True(tweak.SignOut && !tweak.Touches.Contains(Touched.Audio));
        var p = new ProfiledTweak(new TweakStatus(tweak, TweakState.Partial, 0, [], null, false, [], false), 0, true, false, null);
        Assert.Equal(listed, MainViewModel.PassesFilters(p, states, tags, hide));
    }

    [Fact]
    public void EveryFilterKeyIsKnown()
    {
        var p = new ProfiledTweak(new TweakStatus(TweakCatalog.Current.Get(Menu)!, TweakState.NotApplied, 0, [], null, false, [], false), 0, true, false, null);
        foreach (var key in MainViewModel.StateFilters.Concat(MainViewModel.TagFilters)) _ = MainViewModel.HasFilter(p, key);
        Assert.Throws<ArgumentOutOfRangeException>(() => MainViewModel.HasFilter(p, "nothing"));
    }

    /// <summary>The mark of a group counts what can still be set: not what is on, disputed, blocked or not for this PC.</summary>
    [Fact]
    public void AGroupShowsItsStrongestOpenTweak()
    {
        var measured = TweakCatalog.Current.Tweaks.First(t => !t.Hidden && t.Impact.Basis != "disputed");
        var disputed = TweakCatalog.Current.Tweaks.First(t => !t.Hidden && t.Impact.Basis == "disputed");
        TweakItemViewModel Item(TweakDefinition t, TweakState state, int impact, params Block[] blocks) =>
            new(new TweakStatus(t, state, impact, [], null, false, blocks, false), "en", null!, null);
        TweakGroupRow Group(params TweakItemViewModel[] items) => new("games", "", SymbolRegular.Games24, "", items);

        Assert.Equal(2, Group(Item(measured, TweakState.NotApplied, 1), Item(measured, TweakState.NotApplied, 2, new Block("block.notElevated")), Item(measured, TweakState.Applied, 5),
            Item(disputed, TweakState.NotApplied, 4), Item(measured, TweakState.NotApplicable, 4), Item(measured, TweakState.NotApplied, 3, new Block("block.notDesktop"))).Best);
        // Only while it is closed: the rows of an open one have their own.
        var open = Group(Item(measured, TweakState.NotApplied, 3));
        Assert.Equal((3, open.BestText), (open.BestShown, open.RowHelp));
        open.IsExpanded = true;
        Assert.Equal((3, null, null), (open.Best, open.BestShown, open.RowHelp));
        Assert.Null(Group(Item(measured, TweakState.NotApplied, 0)).Best);
        Assert.Null(Group().Best);
        Assert.Null(new TweakGroupRow("avoid", "", SymbolRegular.Warning24, "", [Item(measured, TweakState.NotApplied, 3)]) { ShowsBest = false }.Best);
    }

    /// <summary>Values that are neither the tweak's nor Windows' own can go back too; values as Windows ships them cannot.</summary>
    [Fact]
    public void TheWindowsDefaultIsOfferedWhereTheValuesDiffer()
    {
        var tweak = TweakCatalog.Current.Tweaks.First(WindowsDefaults.Offers);
        TweakItemViewModel Row(TweakState state, bool? differs) =>
            new(new TweakStatus(tweak, state, 0, [], null, false, [], false) { DiffersFromDefault = differs }, "en", null!, null);
        Assert.True(Row(TweakState.NotApplied, true).OffersWindowsDefault);
        Assert.False(Row(TweakState.NotApplied, false).OffersWindowsDefault);
        Assert.False(Row(TweakState.Applied, false).OffersWindowsDefault);
        Assert.Equal(Loc.Instance["Tweak_AlreadyOnTipIsDefault"], Row(TweakState.Applied, false).Note);
        Assert.True(Row(TweakState.Applied, null).OffersWindowsDefault);
    }

    [Theory]
    [InlineData(Hive.Machine, null, @"Software\A\B", @"Computer\HKEY_LOCAL_MACHINE\Software\A\B")]
    [InlineData(Hive.User, null, @"Software\A\Missing\Key", @"Computer\HKEY_CURRENT_USER\Software\A")]
    [InlineData(Hive.User, "S-1-5-21-1", @"Software\A", @"Computer\HKEY_USERS\S-1-5-21-1\Software\A")]
    [InlineData(Hive.Machine, null, @"Nowhere\Key", @"Computer\HKEY_LOCAL_MACHINE")]
    public void TheRegistryEditorOpensAtTheClosestKey(Hive hive, string? sid, string path, string address)
    {
        string[] keys = [@"Software", @"Software\A", @"Software\A\B"];
        Assert.Equal(address, RegistryEditor.Address("Computer", hive, path, sid, keys.Contains));
    }

    /// <summary>A card that opens a group says so to a screen reader and can be opened by it; a card that opens the details does not.</summary>
    [Fact]
    public void AGroupCardSaysWhetherItIsOpen()
    {
        Exception? failure = null;
        var sta = new Thread(() =>
        {
            try
            {
                var clicks = 0;
                var card = new ClickCard { Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => clicks++) };
                var peer = UIElementAutomationPeer.CreatePeerForElement(card);
                Assert.Null(peer.GetPattern(PatternInterface.ExpandCollapse));
                card.IsExpanded = false;
                var group = (IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse);
                Assert.Equal(ExpandCollapseState.Collapsed, group.ExpandCollapseState);
                group.Collapse();
                Assert.Equal(0, clicks);
                group.Expand();
                Assert.Equal(1, clicks);
                card.IsExpanded = true;
                Assert.Equal(ExpandCollapseState.Expanded, group.ExpandCollapseState);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(failure);
    }
}
