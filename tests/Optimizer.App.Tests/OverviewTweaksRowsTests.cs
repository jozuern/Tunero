using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Docs;
using Optimizer.Core.Profiles;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// What the Overview, the Tweaks page and the search show for one item: the search's second line, a tweak that works
/// against the profile, and "Show in Explorer" for a path that is gone. Nothing reads or changes the system.
/// </summary>
// With the tests that switch the app's language: one test here does too.
[Collection(nameof(ChangeGateCollection))]
public sealed class OverviewTweaksRowsTests
{
    private static readonly TweakDefinition Tweak = TweakCatalog.Current.Tweaks.First(t => !t.Hidden);

    [Theory]
    [InlineData("GameInput Redist Service", null)]
    [InlineData("  gameinput redist service ", null)]
    // The service name of a service without a description: the title without its spaces.
    [InlineData("GameInputRedistService", null)]
    [InlineData("Game-Input_Redist Service", null)]
    [InlineData("", null)]
    [InlineData("GameInputSvc", "GameInputSvc")]
    [InlineData("Handles game controllers.", "Handles game controllers.")]
    public void ASnippetThatOnlyRepeatsTheTitleIsLeftOut(string snippet, string? expected)
    {
        var item = new SearchResultItem(new SearchResult(SearchKind.Service, "Services", "GameInputSvc", "GameInput Redist Service", snippet, 1, null), "Services");
        Assert.Equal(expected, item.Snippet);
    }

    [Fact]
    public void TheLiveSnippetComesFirst()
    {
        var item = new SearchResultItem(new SearchResult(SearchKind.Finding, "Overview", "x", "Title", "From the index", 1, null), "Overview", "For this PC");
        Assert.Equal("For this PC", item.Snippet);
    }

    [Theory]
    [InlineData(TweakState.Applied, true)]
    [InlineData(TweakState.NotApplied, false)]
    public void ATweakAgainstTheProfileSaysSoUnderTheTitleOnOrOff(TweakState state, bool on)
    {
        var status = new TweakStatus(Tweak, state, 0, [], null, false, [], false);
        var profiled = new ProfiledTweak(status, -2, true, false, null, Flagged: on);
        var row = new TweakItemViewModel(status, Loc.Instance.Language, null!, null, profiled: profiled);
        // The warning under the title carries it, not the faint detail line.
        Assert.Equal(Loc.Instance["Impact_Against"], row.AgainstNote);
        Assert.DoesNotContain(Loc.Instance["Impact_Against"], row.MetaText);
        Assert.Null(row.Rating);
    }

    /// <summary>
    /// Titles name the result ("Hibernation off"): "Off" with a "Turn on" button said the opposite of what it does. The
    /// pane uses the words of the row's switch and of the confirmation, in both languages.
    /// </summary>
    [Theory]
    [InlineData("en", "Not applied", "Apply", "Applied")]
    [InlineData("de", "Nicht angewendet", "Anwenden", "Angewendet")]
    public void ThePaneAppliesATweakInsteadOfTurningItOn(string language, string off, string action, string on)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try
        {
            TweakItemViewModel Row(TweakState state, bool backup) =>
                new(new TweakStatus(Tweak, state, 0, [], null, false, [], backup), language, null!, null);
            var notApplied = Row(TweakState.NotApplied, false);
            Assert.Equal((off, action), (notApplied.StatusText, notApplied.ActionText));
            Assert.Equal(on, Row(TweakState.Applied, true).StatusText);
            Assert.Equal((Loc.Instance["Tweak_SwitchOff"], Loc.Instance["Tweak_SwitchOn"]), (off, on));
            Assert.Equal(Loc.Instance["Confirm_Apply"], action);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>A setting that was on before this app: the details pane says "Already set" as the row does, not "On".</summary>
    [Fact]
    public void ASettingMadeOutsideTheAppIsAlreadyOnInThePaneToo()
    {
        var outside = new TweakItemViewModel(new TweakStatus(Tweak, TweakState.Applied, 0, [], null, false, [], false), Loc.Instance.Language, null!, null);
        Assert.True(outside.IsSetOutside);
        Assert.Equal(Loc.Instance["Tweak_AlreadyOnShort"], outside.StatusText);
        var byApp = new TweakItemViewModel(new TweakStatus(Tweak, TweakState.Applied, 0, [], null, false, [], true), Loc.Instance.Language, null!, null);
        Assert.NotEqual(Loc.Instance["Tweak_AlreadyOnShort"], byApp.StatusText);

        // Some of its values already set, none by this app: the pane says "Partly applied" beside the row's Apply.
        var partly = new TweakItemViewModel(new TweakStatus(Tweak, TweakState.Partial, 0, [], null, false, [], false), Loc.Instance.Language, null!, null);
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "state.Partial"), partly.StatusText);
        Assert.Equal(RowAction.Apply, partly.Action);
    }

    /// <summary>
    /// "Set back to Windows default" only for a setting made outside the app whose every value has a sourced default: one
    /// the app made has Undo, and a tweak without defaults has nothing to write.
    /// </summary>
    [Fact]
    public void OnlyASettingMadeOutsideWithDefaultsOffersTheWindowsDefault()
    {
        var withDefaults = TweakCatalog.Current.Tweaks.First(t => WindowsDefaults.Offers(t));
        var without = TweakCatalog.Current.Tweaks.First(t => !t.Hidden && !WindowsDefaults.Offers(t));
        TweakItemViewModel Row(TweakDefinition t, TweakState state, bool backup) =>
            new(new TweakStatus(t, state, 0, [], null, false, [], backup), Loc.Instance.Language, null!, null);

        Assert.True(Row(withDefaults, TweakState.Applied, false).OffersWindowsDefault);
        // The note under "Already set" no longer says Tunero leaves it as it is.
        Assert.Equal(Loc.Instance["Tweak_AlreadyOnTipDefault"], Row(withDefaults, TweakState.Applied, false).Note);
        Assert.Equal(Loc.Instance["Tweak_AlreadyOnTip"], Row(without, TweakState.Applied, false).Note);
        Assert.False(Row(withDefaults, TweakState.Applied, true).OffersWindowsDefault);
        Assert.False(Row(withDefaults, TweakState.NotApplied, false).OffersWindowsDefault);
        Assert.False(Row(without, TweakState.Applied, false).OffersWindowsDefault);
    }

    /// <summary>
    /// After a rebuild the pane keeps the row of the open page: an NVIDIA setting is a row on Games and on
    /// Tweaks, and its card there marks its own row as selected (by reference), not the Tweaks page's.
    /// </summary>
    [Fact]
    public void TheSelectionComesBackAsTheOpenPagesRow()
    {
        TweakItemViewModel Row() => new(new TweakStatus(Tweak, TweakState.NotApplied, 0, [], null, false, [], false), Loc.Instance.Language, null!, null);
        var onGraphics = Row();
        var onTweaks = Row();
        Assert.Same(onGraphics, MainViewModel.FindRow(onGraphics.Key, onGames: true, [onGraphics], [onTweaks]));
        Assert.Same(onTweaks, MainViewModel.FindRow(onGraphics.Key, onGames: false, [onGraphics], [onTweaks]));
        Assert.Null(MainViewModel.FindRow("tweak:none", onGames: true, [onGraphics], [onTweaks]));
    }

    /// <summary>
    /// The hint over the works-against lines explains only the buttons they show, and says "in effect": the only line can
    /// name a protection that is off ("Memory integrity off" under "These settings are on" read as a contradiction).
    /// </summary>
    [Fact]
    public void TheWorksAgainstHintNamesOnlyTheButtonsShown()
    {
        var undo = Loc.Instance["Rec_AgainstHintUndo"];
        var details = Loc.Instance["Rec_AgainstHintDetails"];
        var outside = MainViewModel.AgainstHintText([new AgainstLine("security.vbsOff", "VBS off", "", CanUndo: false)]);
        Assert.StartsWith(Loc.Instance["Rec_AgainstHint"], outside);
        Assert.Contains(details, outside);
        Assert.DoesNotContain(undo, outside);
        var byApp = MainViewModel.AgainstHintText([new AgainstLine("a", "A", "", CanUndo: true)]);
        Assert.Contains(undo, byApp);
        Assert.DoesNotContain(details, byApp);
        var both = MainViewModel.AgainstHintText([new AgainstLine("a", "A", "", true), new AgainstLine("b", "B", "", false)]);
        Assert.Contains(undo, both);
        Assert.Contains(details, both);
    }

    /// <summary>
    /// Each tweak is in exactly one of "All" and "Not for this PC", and the narrow views list only what belongs to this PC:
    /// no tweak can be missing from the page without a word.
    /// </summary>
    [Fact]
    public void EveryTweakIsInOneOfTheTwoWideViews()
    {
        foreach (var p in new[] { Profiled(TweakCatalog.Current.Tweaks[0], hasBackup: false), Profiled(TweakCatalog.Current.Tweaks[0], hasBackup: true, recommended: true) })
        {
            Assert.True(MainViewModel.IsInView(TweakView.All, p, here: true));
            Assert.False(MainViewModel.IsInView(TweakView.NotForThisPc, p, here: true));
            foreach (var view in Enum.GetValues<TweakView>()) Assert.Equal(view == TweakView.NotForThisPc, MainViewModel.IsInView(view, p, here: false));
            // Off or on: one of the two says so.
            Assert.Equal(!p.Status.IsOn, MainViewModel.IsInView(TweakView.NotSet, p, here: true));
        }
    }

    private static ProfiledTweak Profiled(TweakDefinition tweak, bool hasBackup, bool recommended = false) =>
        new(new TweakStatus(tweak, hasBackup ? TweakState.Applied : TweakState.NotApplied, 2, [], null, recommended, [], hasBackup), 2, true, recommended, null);

    /// <summary>
    /// The Tweaks page's link to Expert mode counts what Expert mode would add to the list: Expert tweaks this app did
    /// not change (one it changed stays listed so it can be undone), only those the page's filters keep, none when on.
    /// </summary>
    [Fact]
    public void TheExpertLinkCountsOnlyWhatExpertModeWouldAdd()
    {
        var expertTweak = TweakCatalog.Current.Tweaks.First(t => !t.Hidden && t.EffectiveRisk == Risk.Expert);
        var safeTweak = TweakCatalog.Current.Tweaks.First(t => !t.Hidden && t.EffectiveRisk != Risk.Expert);
        var hidden = Profiled(expertTweak, hasBackup: false);
        var changedByApp = Profiled(expertTweak, hasBackup: true);
        var hiddenRecommended = Profiled(expertTweak, hasBackup: false, recommended: true);
        var safe = Profiled(safeTweak, hasBackup: false);

        Assert.True(MainViewModel.HiddenAsExpert(hidden, expertMode: false));
        Assert.False(MainViewModel.HiddenAsExpert(changedByApp, expertMode: false));
        Assert.False(MainViewModel.HiddenAsExpert(safe, expertMode: false));
        Assert.False(MainViewModel.HiddenAsExpert(hidden, expertMode: true));

        ProfiledTweak[] inView = [hidden, changedByApp, hiddenRecommended, safe];
        Assert.Equal(2, MainViewModel.HiddenExpertCount(inView, expertMode: false, _ => true));
        Assert.Equal(0, MainViewModel.HiddenExpertCount(inView, expertMode: true, _ => true));
        // A tweak the page's filters leave out (here: "Recommended for this PC") would not show with Expert mode either.
        Assert.Equal(1, MainViewModel.HiddenExpertCount(inView, expertMode: false, p => p.Recommended));
        Assert.Equal(0, MainViewModel.HiddenExpertCount(inView, expertMode: false, _ => false));
    }

    /// <summary>
    /// Every profile the scan can suggest says why in both languages (a profile with a new suggestWhen needs its sentence),
    /// and a profile the user picked says only that switching changes nothing on the PC.
    /// </summary>
    [Fact]
    public void EverySuggestedProfileSaysWhy()
    {
        var profiles = Optimizer.Core.Catalog.CatalogData.Current.Profiles;
        var suggestable = profiles.Profiles.Where(p => p.SuggestWhen is not null).Append(profiles.Default).Select(p => p.Id).Distinct().ToList();
        var strings = new System.Resources.ResourceManager("Optimizer.App.Resources.Strings", typeof(Loc).Assembly);
        foreach (var culture in new[] { System.Globalization.CultureInfo.InvariantCulture, System.Globalization.CultureInfo.GetCultureInfo("de") })
            foreach (var id in suggestable)
                Assert.False(string.IsNullOrWhiteSpace(strings.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString($"ProfileWhy_{id}")),
                    $"ProfileWhy_{id} ({culture.Name})");
        var harmless = Loc.Instance["Profile_Harmless"];
        Assert.Equal($"{Loc.Instance["ProfileWhy_office"]} {harmless}", MainViewModel.ProfileWhy("office", "office"));
        // A desktop gets Office for another reason than a laptop; every other profile has one reason.
        Assert.Equal($"{Loc.Instance["ProfileWhy_officeDesktop"]} {harmless}", MainViewModel.ProfileWhy("office", "office", desktop: true));
        Assert.NotEqual(Loc.Instance["ProfileWhy_office"], Loc.Instance["ProfileWhy_officeDesktop"]);
        Assert.Equal($"{Loc.Instance["ProfileWhy_lowEnd"]} {harmless}", MainViewModel.ProfileWhy("lowEnd", "lowEnd", desktop: true));
        Assert.Equal(harmless, MainViewModel.ProfileWhy("gaming", "office"));
        Assert.Equal(harmless, MainViewModel.ProfileWhy("gaming", null));
    }

    [Fact]
    public void AMissingPathIsNamedInsteadOfStartingExplorer()
    {
        var host = new FakePageHost();
        var gone = Path.Combine(Path.GetTempPath(), "tunero-gone-" + Guid.NewGuid().ToString("N"), "file.txt");
        host.ShowInExplorer(gone, null);
        Assert.Equal([(Loc.Instance.Format("Explorer_Missing", gone), InfoBarSeverity.Warning)], host.Results);

        // A page's own words win.
        host.Results.Clear();
        host.ShowInExplorer(gone, null, missingText: "gone");
        Assert.Equal("gone", Assert.Single(host.Results).Text);

        // A relative path is never handed to Explorer either (it would read it against its own folder).
        host.Results.Clear();
        host.ShowInExplorer("file.txt", null);
        Assert.Equal(InfoBarSeverity.Warning, Assert.Single(host.Results).Severity);
    }
}
