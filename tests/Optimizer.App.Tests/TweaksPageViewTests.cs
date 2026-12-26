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
    /// In a gaming profile what can help in games stands before the sections, open, with a line between them; the group
    /// names its strongest tweak that is not set yet. Without the games there is no line.
    /// </summary>
    [Fact]
    public void WhatCanHelpInGamesComesFirst() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var groups = Groups;
        Assert.Equal("windows", groups[^1].Key);
        var games = groups.Single(g => g.Items.Any(i => i.Tweak.Id == Mouse));
        Assert.Equal(("games", true), (games.Key, games.IsExpanded));
        var heading = Vm.TweakRows.OfType<TweakHeadingRow>().Single();
        Assert.True(Vm.TweakRows.IndexOf(heading) > Vm.TweakRows.IndexOf(games.Items[^1]));
        Assert.Equal("desktop", ((TweakGroupRow)Vm.TweakRows[Vm.TweakRows.IndexOf(heading) + 1]).Key);
        Vm.TweakSearch = Row(Extensions).Title;
        Assert.Empty(Vm.TweakRows.OfType<TweakHeadingRow>());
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
        Assert.Equal((TweakView.Applicable, 0, false, title), (Vm.TweakViewMode, Vm.TweakImpactMin, Vm.HasTweakFilters, Vm.TweakSearch));
        Assert.Null(Vm.HiddenTweakMatches);

        // The view stays when only another filter hides the match.
        Vm.TweakImpactMin = 5;
        Assert.Equal(Loc.Instance.Format("List_HiddenMatches", 1), Vm.HiddenTweakMatches);
        Vm.ShowHiddenTweakMatchesCommand.Execute(null);
        Assert.Equal([Extensions], Listed);
        Vm.TweakSearch = "no such tweak";
        Assert.Null(Vm.HiddenTweakMatches);
    });

    /// <summary>What Windows keeps from working here is listed closed at the end, counted nowhere, and opens Windows Settings from the row and the details.</summary>
    [Fact]
    public void WhatTuneroCannotChangeLeadsToWindowsSettings() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var group = Groups.Single(g => g.Key == "windows");
        Assert.False(group.IsExpanded);
        var row = Assert.Single(group.Items);
        Assert.Equal((Consumer, true, false), (row.Tweak.Id, row.OffersSettings, row.ShowSwitch));
        Assert.Null(group.Best);
        Assert.StartsWith(Loc.Instance.Format("Tweaks_Summary", 4), Vm.TweaksSummary, StringComparison.Ordinal);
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

        foreach (var view in new[] { TweakView.Changed, TweakView.Applicable })
        {
            Vm.TweakViewMode = view;
            Assert.Contains(Consumer, Listed);
            Assert.StartsWith(view == TweakView.Changed ? Loc.Instance.Format("Tweaks_SummaryShown", 1, 5) : Loc.Instance.Format("Tweaks_Summary", 5), Vm.TweaksSummary, StringComparison.Ordinal);
            Assert.Contains(Loc.Instance.Format("Tweaks_CountByApp", 1), Vm.TweaksSummary, StringComparison.Ordinal);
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
        Vm.TweakViewMode = TweakView.Applicable;
        Assert.Equal([Consumer], Groups.Single(g => g.Key == "windows").Items.Select(i => i.Tweak.Id));
        Assert.False(Row(Consumer).OffersUndo);
    });

    /// <summary>A setting made outside Tunero is listed in both views, and several go back to the Windows default in one batch.</summary>
    [Fact]
    public void SettingsMadeOutsideGoBackToTheWindowsDefault() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.TweakViewMode = TweakView.SetOutside;
        Assert.Equal([Mouse], Listed);
        Assert.Equal(Loc.Instance["TweakView_OutsideNote"], Vm.TweakViewNote);
        Vm.TweakViewMode = TweakView.DifferentFromDefault;
        Assert.Contains(Mouse, Listed);
        Assert.DoesNotContain(Extensions, Listed);

        Vm.TweakSelectMode = true;
        Row(Mouse).IsPicked = true;
        Assert.Equal((0, 0, 1), (Vm.PickedOnCount, Vm.PickedUndoCount, Vm.PickedDefaultCount));
        // Picked to be set back: another view, where the same box would apply or undo, does not take it over.
        Vm.TweakViewMode = TweakView.Applicable;
        Assert.False(Vm.HasPicks);
        Vm.TweakViewMode = TweakView.DifferentFromDefault;
        Row(Mouse).IsPicked = true;

        await Vm.SetBackPickedCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.True(_window.App.Services.Store.Exists(WindowsDefaults.IdFor(Mouse)));
        Assert.Equal("1", RegistryValue.Read(_window.App.Pc.Registry, Hive.User, @"Control Panel\Mouse", "MouseSpeed").Data);
        Assert.False(Vm.HasPicks);
        Assert.DoesNotContain(Mouse, Listed);
    });

    /// <summary>A tweak with only some of its values set is not "already set" in the line above the list or in its group: the filter lists it as partly applied.</summary>
    [Fact]
    public void APartlyAppliedTweakIsNotCountedAsSet() => SingleThread.Run(async () =>
    {
        RegistryValue.Write(_window.App.Pc.Registry, Hive.User, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", "dword", "1");
        await Vm.ScanAsync();
        Assert.Contains("(1)", Filter("partly").Text, StringComparison.Ordinal);
        Assert.Contains("(1)", Filter("outside").Text, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Tweaks_CountAlreadySet", 1), Vm.TweaksSummary, StringComparison.Ordinal);
        var group = Groups.Single(g => g.Items.Any(i => i.Tweak.Id == GameMode));
        Assert.Equal(Loc.Instance.Format("Tweaks_GroupCount", group.Items.Count, group.Items.Count(i => i.Tweak.Id == Mouse)), group.Summary);
    });

    /// <summary>The filters by state and tag narrow the list, say what they do while closed, and give way when a search result is opened.</summary>
    [Fact]
    public void FiltersNarrowTheList() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.False(Filter("byApp").IsShown);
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

    /// <summary>The details copy paths without the invisible breaks they are shown with, and a script for the values and their undo.</summary>
    [Fact]
    public void TheDetailsCopyPathsAndScripts() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        await Vm.CopyTweakPathsCommand.ExecuteAsync(Row(Extensions));
        Assert.EndsWith("HideFileExt", _window.Copied[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(ClipboardText.Break, _window.Copied[^1], StringComparison.Ordinal);
        Assert.Contains(ClipboardText.Break, await Row(Extensions).MarkdownAsync(), StringComparison.Ordinal);

        Vm.CopyTweakScriptCommand.Execute(Row(Extensions));
        Assert.Contains("'HideFileExt', [int](0), 'DWord'", _window.Copied[^1], StringComparison.Ordinal);
        Assert.Contains(Loc.Instance["Script_Note"], _window.Copied[^1], StringComparison.Ordinal);
        Vm.CopyTweakUndoScriptCommand.Execute(Row(Extensions));
        Assert.Contains("DeleteValue('HideFileExt'", _window.Copied[^1], StringComparison.Ordinal);

        // Set by something else: what was there before is not known, so there is no undo to copy.
        var copied = _window.Copied.Count;
        Vm.CopyTweakUndoScriptCommand.Execute(Row(Mouse));
        Assert.Equal((copied, Loc.Instance["Tweak_ScriptNoUndo"]), (_window.Copied.Count, Vm.ResultText));

        Vm.OpenRegistryKeyCommand.Execute(Row(Extensions));
        Assert.Equal([@"User Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"], _window.RegistryKeys);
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
    [InlineData(new[] { "notApplied" }, new string[0], false, true)]
    [InlineData(new[] { "outside" }, new string[0], false, false)]
    [InlineData(new[] { "outside", "notApplied" }, new[] { "signOut" }, false, true)]
    [InlineData(new string[0], new[] { "audio" }, false, false)]
    [InlineData(new string[0], new[] { "audio", "signOut" }, false, true)]
    [InlineData(new string[0], new[] { "audio", "signOut" }, true, false)]
    [InlineData(new string[0], new[] { "audio" }, true, true)]
    public void SeveralFiltersWorkTogether(string[] states, string[] tags, bool hide, bool listed)
    {
        // Off, takes effect after sign-out, and has nothing to do with sound.
        var tweak = TweakCatalog.Current.Get(Menu)!;
        Assert.True(tweak.SignOut && !tweak.Touches.Contains(Touched.Audio));
        var p = new ProfiledTweak(new TweakStatus(tweak, TweakState.NotApplied, 0, [], null, false, [], false), 0, true, false, null);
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
