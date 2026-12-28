using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Docs;
using Optimizer.Core.Profiles;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// Rules of the Tweaks page and its neighbours: which group a tweak goes to, which groups start open, the words a row
/// shows where it cannot be switched, which change rescans, and which page a search result opens. Catalog tweaks only;
/// nothing reads or changes the system.
/// </summary>
public sealed class TweaksPageRulesTests
{
    private static readonly TweakDefinition Tweak = TweakCatalog.Current.Tweaks.First(t => !t.Hidden);

    private static TweakStatus Status(TweakState state, bool backup = false) => new(Tweak, state, 2, [], null, false, [], backup);

    /// <summary>
    /// A tweak that is off and works against the profile goes to "Not for this profile" (a risky change the profile
    /// advises against sat among the recommended ones); one that is on and works against it keeps its own group.
    /// </summary>
    [Fact]
    public void WhatTheProfileAdvisesAgainstHasItsOwnGroup()
    {
        var section = Optimizer.Core.Tweaks.TweakSections.All[Optimizer.Core.Tweaks.TweakSections.IndexOf(Tweak.Category)].Key;
        Assert.Equal("avoid", MainViewModel.GroupKey(new ProfiledTweak(Status(TweakState.NotApplied), -1, true, false, null)));
        Assert.Equal("against", MainViewModel.GroupKey(new ProfiledTweak(Status(TweakState.Applied), -1, true, false, null, Flagged: true)));
        Assert.Equal("recommended", MainViewModel.GroupKey(new ProfiledTweak(Status(TweakState.NotApplied), 2, true, true, null)));
        Assert.Equal("ignored", MainViewModel.GroupKey(new ProfiledTweak(Status(TweakState.NotApplied), -1, true, false, null, Ignored: true)));
        Assert.Equal(section, MainViewModel.GroupKey(new ProfiledTweak(Status(TweakState.NotApplied), 1, true, false, null)));
        // On, against the profile, but no change on this PC (not flagged): its section, as before.
        Assert.Equal(section, MainViewModel.GroupKey(new ProfiledTweak(Status(TweakState.Applied), -1, true, false, null)));
    }

    /// <summary>Whoever uses another browser meets its settings first: those of Edge stand in a closed group of their own, unless one is recommended or changed against the profile.</summary>
    [Fact]
    public void TheSettingsOfEdgeStandApart()
    {
        static ProfiledTweak Of(string id, bool recommended = false) =>
            new(new TweakStatus(TweakCatalog.Current.Get(id)!, TweakState.NotApplied, 0, [], null, false, [], false), 0, true, recommended, null);
        Assert.Equal("edge", MainViewModel.GroupKey(Of("edge.aiOff")));
        Assert.Equal("recommended", MainViewModel.GroupKey(Of("edge.aiOff", recommended: true)));
        Assert.Equal("browser", MainViewModel.GroupKey(Of(TweakCatalog.Current.Tweaks.First(t => t.Id.StartsWith("chrome.", StringComparison.Ordinal)).Id)));
        Assert.False(MainViewModel.StartsOpen("edge", searching: false, openedBefore: false, closedBefore: false, fewTweaks: true));
    }

    /// <summary>A short list opens every group but "Not for this profile"; a search or an earlier click opens it too.</summary>
    [Fact]
    public void NotForThisProfileStartsClosed()
    {
        Assert.False(MainViewModel.StartsOpen("avoid", searching: false, openedBefore: false, closedBefore: false, fewTweaks: true));
        Assert.True(MainViewModel.StartsOpen("avoid", searching: true, openedBefore: false, closedBefore: false, fewTweaks: true));
        Assert.True(MainViewModel.StartsOpen("avoid", searching: false, openedBefore: true, closedBefore: false, fewTweaks: false));
        Assert.True(MainViewModel.StartsOpen("privacy", searching: false, openedBefore: false, closedBefore: false, fewTweaks: true));
        Assert.False(MainViewModel.StartsOpen("privacy", searching: false, openedBefore: false, closedBefore: true, fewTweaks: true));
        Assert.False(MainViewModel.StartsOpen("privacy", searching: false, openedBefore: false, closedBefore: false, fewTweaks: false));
    }

    /// <summary>
    /// "Turn on all" takes what is off, safe and free of another choice: not what is on, risky, blocked or left turned back by
    /// the user, and none of several that exclude each other (the power plans).
    /// </summary>
    [Fact]
    public void TurnOnAllTakesOnlyWhatIsSafeTogether()
    {
        TweakItemViewModel Row(TweakDefinition t, TweakState state = TweakState.NotApplied, bool left = false, params Block[] blocks) =>
            new(new TweakStatus(t, state, 2, [], null, false, blocks, false) { LeftAsIs = left }, "en", null!, null);
        var catalog = TweakCatalog.Current;
        var safe = catalog.Get("explorer.fileExtensions")!;
        Assert.Equal([safe], TweakBatch.Of([Row(safe)]).Select(r => r.Tweak));
        Assert.Equal([safe], TweakBatch.Of([Row(safe, TweakState.NotApplied, false, new Block("block.notElevated"))]).Select(r => r.Tweak));
        Assert.Empty(TweakBatch.Of([Row(safe, TweakState.Applied), Row(safe, left: true), Row(safe, TweakState.NotApplied, false, new Block("block.notDesktop"))]));
        Assert.Empty(TweakBatch.Of(catalog.Tweaks.Where(t => t.EffectiveRisk != Risk.Safe || !t.IsBatchSafe).Select(t => Row(t))));
        var pair = catalog.Tweaks.Where(t => t.IsBatchSafe && t.EffectiveRisk == Risk.Safe)
            .SelectMany(a => catalog.Tweaks.Where(b => b != a && b.IsBatchSafe && b.EffectiveRisk == Risk.Safe && TargetOverlap.Conflict(a, b)).Select(b => (a, b))).First();
        Assert.Equal([safe], TweakBatch.Of([Row(pair.a), Row(safe), Row(pair.b)]).Select(r => r.Tweak));
    }

    /// <summary>
    /// A setting this app cannot change here shows its state in place of the switch, with the reason as its tooltip and
    /// in the details, and names the state only once. Off, it does not warn that it works against the profile.
    /// </summary>
    [Theory]
    [InlineData(TweakState.Unsupported, "Tweak_CannotReadTip")]
    [InlineData(TweakState.EnforcedByPolicy, TweakEngine.PolicyBlock)]
    [InlineData(TweakState.NotApplicable, "Tweak_NotApplicableTip")]
    public void ALockedRowSaysWhyInsteadOfAGreyedSwitch(TweakState state, string tip)
    {
        var status = Status(state);
        var row = new TweakItemViewModel(status, Loc.Instance.Language, null!, null, profiled: new ProfiledTweak(status, -1, true, false, null));
        var label = Labels.Current.Get(Loc.Instance.Language, $"state.{state}");
        var why = tip == TweakEngine.PolicyBlock ? Labels.Current.Get(Loc.Instance.Language, tip) : Loc.Instance[tip];
        Assert.True(row.IsLocked);
        Assert.False(row.ShowSwitch);
        Assert.Equal(label, row.SwitchText);
        Assert.Equal(why, row.SwitchTip);
        Assert.Equal(why, row.Note);
        Assert.DoesNotContain(label, row.MetaText);
        Assert.Equal("", row.CompactMeta);
        Assert.Null(row.AgainstNote);
    }

    /// <summary>
    /// The organization's policy is what the tweak wants: "Set back to Windows default" would write over it, so it is not
    /// offered, neither in the details nor for a ticked row.
    /// </summary>
    [Fact]
    public void APolicyOfTheOrganizationIsNotSetBack()
    {
        var t = TweakCatalog.Current.Get("privacy.advertisingIdOff")!;
        Assert.True(new TweakItemViewModel(new TweakStatus(t, TweakState.Applied, 0, [], null, false, [], false), "en", null!, null).OffersWindowsDefault);

        var row = new TweakItemViewModel(new TweakStatus(t, TweakState.Applied, 0, [], null, false, [], false) { HeldByPolicy = true }, "en", null!, null);
        Assert.Equal((false, Labels.Current.Get("en", TweakEngine.PolicyBlock), PickKind.None), (row.OffersWindowsDefault, row.SwitchTip, row.Pick));
    }

    /// <summary>The words name what is in the way, and Windows Settings only where it has the same switch.</summary>
    [Theory]
    [InlineData("perm.cameraOff", NotApplicableReason.Edition, true)]
    [InlineData("security.passwordRevealOff", NotApplicableReason.Edition, false)]
    [InlineData("background.widgetsOff", NotApplicableReason.ProtectionDriver, true)]
    [InlineData("perm.cameraOff", NotApplicableReason.Hardware, false)]
    public void ARowThatDoesNotApplySaysWhy(string id, NotApplicableReason why, bool settings)
    {
        var status = new TweakStatus(TweakCatalog.Current.Get(id)!, TweakState.NotApplicable, 0, [], null, false, [], false) { WhyNot = why };
        foreach (var lang in new[] { "en", "de" })
        {
            var row = new TweakItemViewModel(status, lang, null!, null);
            var hint = Labels.Current.Get(lang, "notApplicable.settings");
            Assert.StartsWith(Labels.Current.Get(lang, $"notApplicable.{why}"), row.SwitchTip);
            Assert.Equal(settings, row.SwitchTip!.EndsWith(hint, StringComparison.Ordinal));
        }
    }

    /// <summary>An Edge policy this user's profile ignores says so on the row and before it is applied.</summary>
    [Fact]
    public void AnEdgePolicyTheProfileIgnoresSaysSo()
    {
        var t = TweakCatalog.Current.Get("edge.shoppingOff")!;
        var status = new TweakStatus(t, TweakState.NotApplied, 0, [], null, false, [], false);
        var text = Loc.Instance["Confirm_EdgeIgnores"];
        foreach (var ignored in new[] { true, false })
        {
            var seen = status with { IgnoredByEdge = ignored };
            Assert.Equal(ignored, new TweakItemViewModel(seen, "en", null!, null).Badges.Any(b => b.Tip == text));
            Assert.Equal(ignored, ChangeRunner.ConfirmRequestFor(t, seen, expert: false, "Title", "", []).Warnings.Contains(text));
        }
    }

    [Fact]
    public void ASwitchShowsWhereTheRowCanBeChanged()
    {
        var off = new TweakItemViewModel(Status(TweakState.NotApplied), Loc.Instance.Language, null!, null);
        Assert.True(off.ShowSwitch);
        Assert.Null(off.SwitchText);
        Assert.Null(off.Note);
        var outside = new TweakItemViewModel(Status(TweakState.Applied), Loc.Instance.Language, null!, null);
        Assert.False(outside.ShowSwitch);
        Assert.Equal(Loc.Instance["Tweak_AlreadyOnShort"], outside.SwitchText);
        Assert.Equal(Loc.Instance["Tweak_AlreadyOnTip"], outside.SwitchTip);
    }

    /// <summary>
    /// Only the run-time changes of other pages skip the rescan: the catalog's services preset is in the Services
    /// category too, and without the rescan its row kept the old state and its switch then did nothing.
    /// </summary>
    [Fact]
    public void OnlyRunTimeChangesOfOtherPagesSkipTheRescan()
    {
        var catalog = TweakCatalog.Current;
        var preset = catalog.Get("services.gamingPreset")!;
        Assert.Equal("Services", preset.Category);
        Assert.False(MainViewModel.RefreshesPageOnly(preset, catalog.Get, []));
        Assert.False(MainViewModel.RefreshesPageOnly(null, catalog.Get, []));
        Assert.False(MainViewModel.RefreshesPageOnly(Tweak, catalog.Get, []));
        foreach (var category in new[] { "Startup", "Services", "Features", "Priorities", "PowerChoices", "PowerPlan" })
        {
            var runtime = new TweakDefinition { Id = "runtime.test." + category, Category = category, Impact = new ImpactInfo(), Actions = [] };
            Assert.True(MainViewModel.RefreshesPageOnly(runtime, catalog.Get, []), category);
            // One that was reset: only the rescan takes it off the list of reset changes, applied again or undone.
            var reset = new DriftItem(runtime, new Optimizer.Core.Backup.TweakBackup { TweakId = runtime.Id }, "26100.1000", "26300.1000");
            Assert.False(MainViewModel.RefreshesPageOnly(runtime, catalog.Get, [reset]), category);
            Assert.True(MainViewModel.RefreshesPageOnly(new TweakDefinition { Id = "runtime.other", Category = category, Impact = new ImpactInfo(), Actions = [] }, catalog.Get, [reset]), category);
        }
    }

    /// <summary>
    /// An Expert tweak opened from the search is in no list, and the next rebuild closed the details while they were read.
    /// Only the Expert filter counts: a tweak in the lists, or one filtered away, is not brought back this way.
    /// </summary>
    [Fact]
    public void AnExpertTweakOnlyInTheDetailsIsFoundAgain()
    {
        var expert = TweakCatalog.Current.Tweaks.First(t => t.EffectiveRisk == Risk.Expert);
        ProfiledTweak P(TweakDefinition t, bool backup = false) => new(new TweakStatus(t, TweakState.NotApplied, 2, [], null, false, [], backup), 2, true, false, null);
        var safe = TweakCatalog.Current.Tweaks.First(t => !t.Hidden && t.EffectiveRisk == Risk.Safe);
        var row = new TweakItemViewModel(P(expert).Status, "en", null!, null);
        Assert.Equal(expert.Id, MainViewModel.HiddenExpertTweak([P(safe), P(expert)], row.Key, expertMode: false)?.Tweak.Id);
        Assert.Null(MainViewModel.HiddenExpertTweak([P(safe), P(expert)], row.Key, expertMode: true));
        Assert.Null(MainViewModel.HiddenExpertTweak([P(expert, backup: true)], row.Key, expertMode: false));
        Assert.Null(MainViewModel.HiddenExpertTweak([P(safe), P(expert)], "tweak:" + safe.Id, expertMode: false));
    }

    /// <summary>
    /// A rebuild of the plan (Show passed checks, the background CPU sample, another language) keeps the ticks the user
    /// took away: they came back, and Apply recommended included what was left out.
    /// </summary>
    [Fact]
    public void AnUntickedLineStaysUntickedAfterARebuild()
    {
        var tweaks = TweakCatalog.Current.Tweaks.Where(t => !t.Hidden).Take(3).ToList();
        List<RecommendationLine> Lines() => tweaks.Select(t => new RecommendationLine(t.Id, "", 2, t)).ToList();
        var shown = new System.Collections.ObjectModel.ObservableCollection<RecommendationLine>();
        MainViewModel.ShowPlan(shown, Lines());
        Assert.All(shown, l => Assert.True(l.IsSelected));

        shown[1].IsSelected = false;
        MainViewModel.ShowPlan(shown, Lines());
        Assert.Equal([true, false, true], shown.Select(l => l.IsSelected));
    }

    /// <summary>The line under the Overview's title after a failed scan: this PC as last read, or nothing, never "Scanning".</summary>
    [Fact]
    public void TheHeadlineNamesThePcOrNothing()
    {
        Assert.Equal("", MainViewModel.HeadlineText(null));
        var profile = new Optimizer.Core.Hardware.HardwareProfile
        {
            Os = new Optimizer.Core.Platform.BuildInfo(26300, 1000, "26H2", "Professional", "Windows 11 Pro", Optimizer.Core.Platform.CpuArchitecture.X64, false, null),
        };
        Assert.Equal("Windows 11 26H2", MainViewModel.HeadlineText(profile));
    }

    /// <summary>Every search result of the catalog names a page the window has: a renamed page made a click do nothing.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void EverySearchResultOpensAPage(string lang)
    {
        var items = SearchEngine.CatalogItems(TweakCatalog.Current, Optimizer.Core.Catalog.CatalogData.Current.NotIncluded, lang).ToList();
        Assert.NotEmpty(items);
        Assert.All(items.Where(i => i.Kind != SearchKind.NotIncluded), i => Assert.True(Enum.TryParse<Page>(i.Page, out _), $"{i.ItemId}: {i.Page}"));
        Assert.All(items.Where(i => i.ItemId?.StartsWith("network.dns.", StringComparison.Ordinal) == true), i => Assert.Equal(nameof(Page.Tools), i.Page));
    }
}
