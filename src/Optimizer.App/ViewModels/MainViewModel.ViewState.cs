using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>Raised before and after <see cref="Rebuild"/> and <see cref="RebuildFindings"/>: the window keeps the keyboard focus on the same row.</summary>
    public event EventHandler? Rebuilding, Rebuilt;

    /// <summary>Recreates all language-dependent items (after a scan, a language switch, a profile or Expert mode switch).</summary>
    public void Rebuild()
    {
        Rebuilding?.Invoke(this, EventArgs.Empty);
        var selectedKey = SelectedItem?.Key;

        BuildProfileOptions();
        BuildFindingLists();
        OnPropertyChanged(nameof(TweakViewOptions));
        OnPropertyChanged(nameof(TweakImpactOptions));
        OnPropertyChanged(nameof(TweakImpactMin));
        OnPropertyChanged(nameof(TweaksProfileLink));
        OnPropertyChanged(nameof(TweakViewMode));
        OnPropertyChanged(nameof(TweakTagModes));
        OnPropertyChanged(nameof(TweakTagsHide));

        FillTweaks();
        BuildRecommendations();
        BuildBanners();
        BuildFinishList();
        BuildChanges();
        BuildHardware();
        BuildParts();
        Health.Rebuild();
        // Games and the DNS choice on Tools show tweak rows too: built before the selection is looked up again, so a row
        // selected there is found among the new rows (with the new state) and not kept as the old one.
        Games.Rebuild();
        Network.Rebuild();
        // Install & update orders its list by the profile: moving 90 rows costs about 100 ms, so only on the page itself;
        // a hidden page catches up when it is shown (OnCurrentPageChanged).
        if (CurrentPage == Page.Apps) Apps.FollowUsage();

        RestoreSelection(selectedKey, keepExpert: true);
        OnPropertyChanged(nameof(AboutText));
        // Games is a place of the simple view where the scan found one or the goal says so.
        OnPropertyChanged(nameof(ShownPlaces));
        NotifySetupTexts();
        Rebuilt?.Invoke(this, EventArgs.Empty);
    }

    private (HardwareProfile? Profile, string Language) _hardwareShown;

    /// <summary>
    /// The hardware page shows the scan result only (no profile, Expert mode or theme brushes): built again for a new
    /// scan or language, so a switch elsewhere does not recreate its rows.
    /// </summary>
    private void BuildHardware()
    {
        var shown = (Profile, Loc.Instance.Language);
        if (ReferenceEquals(_hardwareShown.Profile, shown.Profile) && _hardwareShown.Language == shown.Language) return;
        _hardwareShown = shown;
        HardwareSections.Clear();
        HardwareTiles.Clear();
        if (Profile is null) return;
        foreach (var s in HardwareReport.Build(Profile, Loc.Instance)) HardwareSections.Add(s);
        foreach (var t in HardwareReport.Tiles(Profile, Loc.Instance)) HardwareTiles.Add(t);
    }

    /// <summary>
    /// Only the findings changed (the background CPU sample): the finding lists, score and plan are built again, while
    /// the tweak, game and hardware rows stay, so pages that show them need not draw again.
    /// </summary>
    private void RebuildFindings()
    {
        Rebuilding?.Invoke(this, EventArgs.Empty);
        var selectedKey = SelectedItem?.Key;
        BuildFindingLists();
        BuildRecommendations();
        BuildBanners();
        BuildParts();
        Health.Rebuild();
        BuildFinishList();
        RestoreSelection(selectedKey, keepExpert: true);
        Rebuilt?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The row with this key among the rows of every list that opens the details pane (those of Games and Tools included).
    /// The open page's lists come first: an NVIDIA setting is a row on Games and on Tweaks, and the pane keeps
    /// the row its page marks as selected. A check the profile hides, which the search opens in the pane only (no list
    /// shows it), is built again from the new results instead of closing the pane.
    /// </summary>
    /// <param name="keepExpert">
    /// After a rebuild: a tweak the Expert filter hides, which the search opens the same way, stays open too. Not after a
    /// filter of the Tweaks page changed: what the user filters away leaves the pane.
    /// </param>
    private void RestoreSelection(string? key, bool keepExpert = false)
    {
        if (key is null)
        {
            SelectedItem = null;
            return;
        }
        var (games, others) = AllRows();
        SelectedItem = FindRow(key, CurrentPage == Page.Games, games, others) ?? HiddenByProfile(_state, f => FindingItemViewModel.KeyOf(f) == key)
            ?? (keepExpert && HiddenExpertTweak(_state.Profiled, key, ExpertMode) is { } p ? PaneRow(p) : (InspectorItem?)null)
            ?? (CurrentPage == Page.Changes ? ChangeRowOf(key) : null)
            ?? PassedRowOf(key);
    }

    /// <summary>A passed check has no row, and a bar or the search opened it in the pane alone: it stays open while it passes.</summary>
    private FindingItemViewModel? PassedRowOf(string key) =>
        SelectedItem is FindingItemViewModel open && open.Key == key && ScanState.IsPassed(open.Finding)
            && _state.ProfiledFindings.FirstOrDefault(f => FindingItemViewModel.KeyOf(f) == key) is { } finding ? ResultRow(finding) : null;

    /// <summary>The Changes page opens every change in the pane, also one that no list of the scan has: it stays open while its row is there.</summary>
    private InspectorItem? ChangeRowOf(string key) =>
        SelectedItem is TweakItemViewModel row && row.Key == key && _backups.Any(b => b.TweakId == row.Tweak.Id)
            ? _state.Profiled.FirstOrDefault(p => p.Tweak.Id == row.Tweak.Id) is { } p ? PaneRow(p) : row
            : null;

    /// <summary>
    /// The rows of every list that opens the details pane: those of Games, and the others. Health repeats results of the
    /// Overview: its rows come first while it is open.
    /// </summary>
    private (IEnumerable<InspectorItem?> Games, IEnumerable<InspectorItem?> Others) AllRows()
    {
        var others = Findings.Cast<InspectorItem?>().Concat(Filtered).Concat(IgnoredItems).Concat(Tweaks).Append(GameAccess).Concat(Network.DnsOptions);
        return (Games.DeviceTweaks.Cast<InspectorItem?>().Concat(Games.GpuTweaks),
            CurrentPage == Page.Health ? Health.AllRows.Concat(others) : others.Concat(Health.AllRows));
    }

    /// <summary>The row with <paramref name="key"/>, the open page's rows first (<paramref name="onGames"/>: Games).</summary>
    internal static InspectorItem? FindRow(string key, bool onGames, IEnumerable<InspectorItem?> games, IEnumerable<InspectorItem?> others) =>
        (onGames ? games.Concat(others) : others.Concat(games)).FirstOrDefault(i => i?.Key == key);

    /// <summary>
    /// The pane's row for a check the active profile does not show, as the search opens it; null for any other check. It
    /// knows whether it is ignored: no list of this profile shows it, so the pane is the only place to stop ignoring it.
    /// </summary>
    internal static FindingItemViewModel? HiddenByProfile(ScanState state, Func<Finding, bool> match) =>
        state.Findings.FirstOrDefault(match) is { } f && state.PlaceOf(f.Id) == FindingPlace.HiddenByProfile
            ? new FindingItemViewModel(f, Loc.Instance.Language, null, state.Usage.Goal) { IsIgnored = IgnoredResults.IsIgnored(f, state.IgnoredKeys()) }
            : null;

    /// <summary>The tweak with this row key when only the Expert filter keeps it out of the lists; null for any other key.</summary>
    internal static ProfiledTweak? HiddenExpertTweak(IEnumerable<ProfiledTweak> profiled, string key, bool expertMode) =>
        profiled.FirstOrDefault(p => TweakItemViewModel.KeyOf(p.Tweak) == key && HiddenAsExpert(p, expertMode));

    /// <summary>A row for the details pane alone, for a tweak no list shows (<see cref="RevealTweak"/>).</summary>
    private TweakItemViewModel PaneRow(ProfiledTweak p) =>
        new(p.Status, Loc.Instance.Language, _services.Engine, this, profiled: p, profile: _state.Usage) { OffersIgnore = OffersIgnore(p, PlanTweakIds()) };

    /// <summary>The results of the Overview, the score and the counts.</summary>
    private void BuildFindingLists()
    {
        var lang = Loc.Instance.Language;
        _stepFacts = NewStepFacts();
        CountResults();
        FillFindings();
        BuildGroups();
        OnPropertyChanged(nameof(ShowsLists));
        var access = _state.ProfiledFindings.FirstOrDefault(f => f.Kind == FindingKind.GameAccess);
        GameAccess = access is null ? null : new FindingItemViewModel(access, lang, null, _state.Usage.Goal, _stepFacts);
        BuildIgnored(lang);
        BuildBiosVisit();
        BuildSymptoms();
        Performance.ResultsChanged();
        HiddenFindingsText = Numbers.Hidden > 0 ? Loc.Instance.Format("Findings_HiddenByProfile", Numbers.Hidden) : null;
        BuildSince();
        BuildNews();
        ShowLastScan();
        if (Profile is not null) Headline = HeadlineText(Profile);
    }

    /// <summary>"Last scan today at 16:06": with the day, since the window can stay open over midnight (set again when the window or a page comes up).</summary>
    internal void ShowLastScan() => LastScanText = _state.LastScanTime is { } t ? Loc.Instance.Format("LastScan", VisitText.When(t, DateTime.Now)) : "";

    /// <summary>The line under the Overview's title: processor, graphics card and Windows version; empty before the first result.</summary>
    internal static string HeadlineText(HardwareProfile? profile) => profile is null ? "" :
        string.Join(", ", new[] { profile.Cpu?.ShortName, (profile.Gpus?.FirstOrDefault(g => g.Kind == GpuKind.Discrete) ?? profile.Gpus?.FirstOrDefault())?.ShortName,
            $"Windows 11 {profile.Os.DisplayVersion}" }.Where(x => !string.IsNullOrEmpty(x)));

    /// <summary>Every result that needs a look, one row each: the problems, the notes and what is still being read or could not be read, in the order of the counts.</summary>
    private void FillFindings()
    {
        Findings.Clear();
        var rows = Numbers.Problems.Concat(Numbers.Notes).Concat(Numbers.Reading).Concat(Numbers.Unread).Select(ResultRow).ToList();
        // The button's place is kept on every row of a list that has one, so the rating marks stand in one column;
        // in a list without any, the marks move to the chevron at the card's end.
        var reserve = rows.Any(r => r.HasRowAction);
        foreach (var row in rows)
        {
            row.ReservesActionColumn = reserve;
            Findings.Add(row);
        }
    }

    /// <summary>Why a result the user had ignored is back; null for every other one.</summary>
    private string? ShownAgain(Finding f) => _state.ShownAgain.TryGetValue(IgnoredResults.Key(f), out var ignored) ? VisitText.ShownAgain(ignored, DateTimeOffset.Now) : null;

    /// <summary>
    /// Runtime fix of the finding, or the first catalog tweak that fixes it and is not on yet. None the user ignores or left
    /// turned back: the checklist leaves it out, the sentence counts the problem as their own, and the row then shows how to
    /// solve it by hand.
    /// </summary>
    private TweakDefinition? FixFor(Finding f) =>
        f.Fix is { } fix
            ? ProfileView.RuntimeFixAllowed(fix, _state.Profiled) && (ExpertMode || fix.EffectiveRisk != Risk.Expert)
              && !_state.Profiled.Any(p => p.Ignored && p.Tweak.Id == fix.Id) && _state.Left.All(d => d.Tweak.Id != fix.Id) ? fix : null
            : _state.Profiled.FirstOrDefault(p => !p.Ignored && !p.Status.LeftAsIs && p.CanFix(f.Id) && (ExpertMode || p.Tweak.EffectiveRisk != Risk.Expert))?.Tweak;

    /// <param name="profileFilter">Tweaks page: only what the active profile rates (unless "Only this profile" is off).</param>
    private IEnumerable<ProfiledTweak> VisibleTweaks(bool profileFilter = true) => InView(profileFilter).Where(p => !HiddenAsExpert(p, ExpertMode));

    /// <summary>The tweaks of the view, the Expert ones included (what does not apply, and what the profile rates).</summary>
    private IEnumerable<ProfiledTweak> InView(bool profileFilter) =>
        _state.Profiled.Where(p => IsOfThisPc(p) || _tweaksShowAll || profileFilter && InWindowsGroup(p))
                 .Where(p => !profileFilter || !OnlyProfile || p.Relevant);

    /// <summary>It applies here, or this app changed it when it still did (an older version, another edition of Windows): that can always be undone.</summary>
    private static bool IsOfThisPc(ProfiledTweak p) => p.Status.State != TweakState.NotApplicable || p.Status.HasBackup;

    /// <summary>
    /// Windows itself keeps this tweak from working here, and Windows Settings has the same switch: listed in a group of its
    /// own in the views of the whole page. Not where another tweak does it on this edition (the Home twin of a policy).
    /// </summary>
    private bool InWindowsGroup(ProfiledTweak p) =>
        TweakViewMode is TweakView.Profile or TweakView.Applicable && OnlyInWindowsSettings(p);

    private bool OnlyInWindowsSettings(ProfiledTweak p) =>
        p.Status.SettingsUri is not null
        && !_state.Profiled.Any(o => o.Status.State != TweakState.NotApplicable && (p.Tweak.ConflictsWith.Contains(o.Tweak.Id) || o.Tweak.ConflictsWith.Contains(p.Tweak.Id)));

    /// <summary>An Expert change is hidden until Expert mode is on, unless this app made it (it can always be undone).</summary>
    internal static bool HiddenAsExpert(ProfiledTweak p, bool expertMode) => !expertMode && p.Tweak.EffectiveRisk == Risk.Expert && !p.Status.HasBackup;

    /// <summary>How many tweaks of the view Expert mode would add to the list (those the page's filters keep).</summary>
    internal static int HiddenExpertCount(IEnumerable<ProfiledTweak> inView, bool expertMode, Func<ProfiledTweak, bool> filtered) =>
        expertMode ? 0 : inView.Where(p => HiddenAsExpert(p, expertMode)).Count(filtered);

    private const string RecommendedGroup = "recommended";
    private const string AgainstGroup = "against";
    private const string GamesGroup = "games";
    private const string WindowsGroup = "windows";
    private const string AvoidGroup = "avoid";
    private const string IgnoredGroup = "ignored";

    private readonly List<TweakGroupRow> _tweakGroups = [];

    /// <summary>
    /// Groups open on the Tweaks page this session: recommended, against the profile and what can help in games start open,
    /// the sections closed (all open in a short list). "Not for this profile" and what only Windows Settings can change
    /// start closed even then.
    /// </summary>
    private readonly HashSet<string> _openGroups = [RecommendedGroup, AgainstGroup, GamesGroup];

    /// <summary>Groups the user closed this session: a short list opens every group, except these.</summary>
    private readonly HashSet<string> _closedGroups = [];

    /// <summary>Up to this many tweaks in the list, every group starts open: a few closed cards showed nothing to act on.</summary>
    private const int OpenAllUpTo = 15;

    /// <summary>The sections of the Tweaks page (<see cref="Optimizer.Core.Tweaks.TweakSections"/>) with their icons.</summary>
    private static readonly (string Key, SymbolRegular Icon, string[] Categories)[] TweakSections =
        Optimizer.Core.Tweaks.TweakSections.All.Select(s => (s.Key, SectionIcon(s.Key), s.Categories)).ToArray();

    private static SymbolRegular SectionIcon(string key) => key switch
    {
        "performance" => SymbolRegular.Flash24,
        "network" => SymbolRegular.Router24,
        "background" => SymbolRegular.Alert24,
        "privacy" => SymbolRegular.EyeOff24,
        "security" => SymbolRegular.Shield24,
        "desktop" => SymbolRegular.Window24,
        "browser" => SymbolRegular.Globe24,
        _ => SymbolRegular.Apps24,
    };

    private static int SectionIndex(string category) => Optimizer.Core.Tweaks.TweakSections.IndexOf(category);

    private Dictionary<string, int>? _categoryOrder;

    /// <summary>
    /// The Tweaks page group of a tweak: ignored recommendations, recommended, applied changes that work against the
    /// profile, then tweaks that are off and would work against it ("Not for this profile": a risky change the profile
    /// advises against looked as inviting as a recommended one), and the rest in its section. In a gaming profile
    /// (<paramref name="games"/>) what has an effect on games stands together before the sections.
    /// </summary>
    internal static string GroupKey(ProfiledTweak p, bool games = false) =>
        p.Status is { SettingsUri: not null, HasBackup: false } ? WindowsGroup
        : p.Ignored ? IgnoredGroup
        : p.Recommended ? RecommendedGroup
        : p.Flagged ? AgainstGroup
        : p.WorksAgainst && !p.Status.IsOn ? AvoidGroup
        : games && p.Impact > 0 ? GamesGroup
        : TweakSections[SectionIndex(p.Tweak.Category)].Key;

    /// <summary>Whether a group starts open: a search opens every group with a match, a short list every group but "Not for this profile" and the one for Windows Settings.</summary>
    internal static bool StartsOpen(string key, bool searching, bool openedBefore, bool closedBefore, bool fewTweaks) =>
        searching || openedBefore || (fewTweaks && !closedBefore && key is not (AvoidGroup or WindowsGroup));

    private readonly Dictionary<string, List<string>> _tweakWords = [];

    /// <summary>A tweak's search words (registry value names, guide words), read once: the list is filled again on every key press.</summary>
    private List<string> WordsOf(TweakDefinition t)
    {
        if (!_tweakWords.TryGetValue(t.Id, out var words)) _tweakWords[t.Id] = words = Optimizer.Core.Search.SearchEngine.TweakWords(t);
        return words;
    }

    /// <summary>
    /// Fills the Tweaks page: recommended first, then applied changes that work against the profile, in a gaming profile what
    /// can help in games, then the sections, then what only Windows Settings can change on this PC, what the profile advises
    /// against and the ignored recommendations (closed). In a group the larger impact
    /// first, then by category in catalog order, so related tweaks stay together. A search opens every group with a match.
    /// </summary>
    private void FillTweaks()
    {
        var lang = Loc.Instance.Language;
        var q = TweakSearch.Trim();
        // The words of the app's search count here too: "maus beschleunigung aus", a pasted registry path. A whole title is what
        // a link to one tweak filled in, and shows that one.
        var found = q.Length < 3 || _state.Profiled.Any(p => Runner.Title(p.Tweak).Equals(q, StringComparison.CurrentCultureIgnoreCase)) ? null : _services.Search.TweakIds(q);
        bool Matches(ProfiledTweak p) => q.Length == 0 || found?.Contains(p.Tweak.Id) == true || p.Tweak.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
            || Runner.Title(p.Tweak).Contains(q, StringComparison.CurrentCultureIgnoreCase) || Runner.Summary(p.Tweak).Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || WordsOf(p.Tweak).Any(w => w.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        _categoryOrder ??= _services.Catalog.Tweaks.Select(t => t.Category).Distinct()
            .Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i);
        int CategoryOrder(string category) => _categoryOrder.TryGetValue(category, out var i) ? i : int.MaxValue;
        int Order(string key) => key switch
        {
            RecommendedGroup => -3,
            AgainstGroup => -2,
            GamesGroup => -1,
            WindowsGroup => int.MaxValue - 2,
            AvoidGroup => int.MaxValue - 1,
            IgnoredGroup => int.MaxValue,
            _ => Array.FindIndex(TweakSections, s => s.Key == key),
        };

        var states = TweakStateFilters.Where(f => f.IsOn).Select(f => f.Key).ToList();
        var tags = TweakTagFilters.Where(f => f.IsOn).Select(f => f.Key).ToList();
        var games = InGamingProfile;

        bool Listed(ProfiledTweak p) =>
            (!OnlyRecommended || p.Recommended)
            && (!_onlyChanged || p.Status.HasBackup)
            && (!_onlyDifferent || p.Status.DiffersFromDefault == true)
            // What Windows itself ships this way was set by nobody.
            && (!_onlyOutside || IsSetOutside(p.Status) && p.Status.DiffersFromDefault != false)
            // DNS servers are one choice, made on Tools: not a second list of tweaks here.
            && !p.Tweak.Id.StartsWith("network.dns.", StringComparison.Ordinal)
            && Matches(p);
        // "Works against the profile" (a negative impact) has no rating: an impact filter leaves it out.
        bool Rated(ProfiledTweak p) => _tweakImpactMin == 0 || p.Impact >= _tweakImpactMin;
        bool Shown(ProfiledTweak p) => Listed(p) && PassesFilters(p, states, tags, _tweakTagsHide);
        bool Filtered(ProfiledTweak p) => Rated(p) && Shown(p);

        Tweaks.Clear();
        _tweakGroups.Clear();
        var listed = VisibleTweaks().Where(Listed).ToList();
        UpdateTweakFilters(listed.Where(Rated).ToList(), lang);
        var inView = listed.Where(Shown).ToList();
        UpdateImpactOptions(inView.Select(p => p.Impact).ToList());
        var groups = inView
            .Where(Filtered)
            .GroupBy(p => GroupKey(p, games))
            .OrderBy(g => Order(g.Key))
            .ToList();
        var fewTweaks = groups.Sum(g => g.Count()) <= OpenAllUpTo;
        var inPlan = PlanTweakIds();
        foreach (var g in groups)
        {
            var items = g.OrderByDescending(p => p.Impact)
                .ThenBy(p => CategoryOrder(p.Tweak.Category))
                .Select(p => new TweakItemViewModel(p.Status, lang, _services.Engine, this, profiled: p, profile: _state.Usage) 
                    { OffersIgnore = OffersIgnore(p, inPlan), PicksDefault = PicksDefaults })
                .ToList();
            foreach (var item in items)
            {
                ShowPick(item);
                Tweaks.Add(item);
            }
            // "12 of 34 set, 3 by this app": the same split as the page summary; "0 by this app" is left out.
            var byApp = items.Count(i => i.IsOn && i.HasBackup);
            var summary = g.Key == WindowsGroup ? Loc.Instance.Format("Tweaks_GroupWindowsCount", items.Count)
                : Loc.Instance.Format("Tweaks_GroupCount", items.Count, items.Count(i => i.IsOn && i.Status_.State != TweakState.Partial))
                + (byApp > 0 ? ", " + Loc.Instance.Format("Tweaks_CountByApp", byApp) : "");
            _tweakGroups.Add(new TweakGroupRow(g.Key, GroupTitle(g.Key), GroupIcon(g.Key), summary, items)
            {
                IsExpanded = StartsOpen(g.Key, q.Length > 0, _openGroups.Contains(g.Key), _closedGroups.Contains(g.Key), fewTweaks),
                // Turning on at once what the profile advises against is no offer to make.
                OffersApplyAll = g.Key != AvoidGroup,
                ShowsBest = g.Key is not (AvoidGroup or IgnoredGroup or WindowsGroup),
                ShowPick = TweakSelectMode,
            });
        }
        // The line between what can help in games and the sections; a search result goes without it.
        _sectionsHeading = games && q.Length == 0 && groups.Any(g => g.Key == GamesGroup)
            ? new TweakHeadingRow(Loc.Instance["Tweaks_RestTitle"], Loc.Instance["Tweaks_RestNote"]) : null;
        ShowTweakRows();
        UpdatePicks();
        OnPropertyChanged(nameof(TweaksNoMatch));
        FindHiddenMatches(q, inView.Where(Rated).Select(p => p.Tweak.Id).ToHashSet(StringComparer.Ordinal), Matches);
        TweakViewNote = _onlyDifferent ? Loc.Instance.Format("TweakView_DifferentNote",
                VisibleTweaks().Count(p => p.Status.DiffersFromDefault is null && !p.Tweak.Id.StartsWith("network.dns.", StringComparison.Ordinal)))
            : _onlyOutside ? Loc.Instance["TweakView_OutsideNote"] : null;
        // The link to Expert mode says what it would add to this list: none, no link (it read like a general shortcut).
        var hiddenExpert = HiddenExpertCount(InView(profileFilter: true), ExpertMode, Filtered);
        TweaksExpertLink = hiddenExpert > 0 ? Loc.Instance.Format("Tweaks_ExpertHidden", hiddenExpert) : null;
        // The summary counts what the groups below count: the DNS presets are chosen on Tools, and with a search or
        // filter it counts the rows shown and says how many of the page's tweaks they are. Counted over every tweak, the
        // header did not add up with the groups and described a list nobody was looking at.
        // What only Windows Settings can change here is no tweak of this PC: it counts only where everything is listed.
        var onPage = VisibleTweaks().Where(p => !p.Tweak.Id.StartsWith("network.dns.", StringComparison.Ordinal)
            && (_tweaksShowAll || IsOfThisPc(p))).ToList();
        var visible = onPage.Where(Filtered).ToList();
        // "On" alone would count settings that were already that way as changes of this app. Counts of zero are left out:
        // "202 tweaks: 91 already set" reads, "0 changed by this app, 0 recommended" was noise.
        var parts = new[]
        {
            // In effect or not: as many as the view "Changed by Tunero" and the Changes page list.
            (Count: visible.Count(p => p.Status.HasBackup), Key: "Tweaks_CountByApp"),
            // A partly applied one is not set: the state filter names it.
            (Count: visible.Count(p => p.Status is { IsOn: true, HasBackup: false } && p.Status.State != TweakState.Partial), Key: "Tweaks_CountAlreadySet"),
            (Count: visible.Count(p => p.Recommended), Key: "Tweaks_CountRecommended"),
        }.Where(x => x.Count > 0).Select(x => Loc.Instance.Format(x.Key, x.Count)).ToList();
        var total = visible.Count < onPage.Count ? Loc.Instance.Format("Tweaks_SummaryShown", visible.Count, onPage.Count)
            : visible.Count == 1 ? Loc.Instance["Tweaks_SummaryOne"] : Loc.Instance.Format("Tweaks_Summary", visible.Count);
        TweaksSummary = parts.Count == 0 ? total : $"{total}: {string.Join(", ", parts)}";
    }

    /// <summary>The tweaks of the Overview's plan, fixes and what it leaves out included.</summary>
    private HashSet<string> PlanTweakIds() => _state.Plan.Items.Concat(_state.Plan.Excluded).Select(i => i.Tweak.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>What the app urges for this PC (recommended, in the plan, flagged against the profile) can be ignored.</summary>
    private static bool OffersIgnore(ProfiledTweak p, HashSet<string> inPlan) =>
        !p.Ignored && (p.Recommended || p.Flagged || inPlan.Contains(p.Tweak.Id));

    private static string GroupTitle(string key) => key switch
    {
        RecommendedGroup => Loc.Instance["Tweaks_GroupRecommended"],
        AgainstGroup => Loc.Instance["Tweaks_GroupAgainstOn"],
        GamesGroup => Loc.Instance["Tweaks_GroupGames"],
        WindowsGroup => Loc.Instance["Tweaks_GroupWindows"],
        AvoidGroup => Loc.Instance["Tweaks_GroupAvoid"],
        IgnoredGroup => Loc.Instance["Tweaks_GroupIgnored"],
        "performance" => Loc.Instance["Tweaks_SectionPerformance"],
        "network" => Loc.Instance["Tweaks_SectionNetwork"],
        "background" => Loc.Instance["Tweaks_SectionBackground"],
        "privacy" => Loc.Instance["Tweaks_SectionPrivacy"],
        "security" => Loc.Instance["Tweaks_SectionSecurity"],
        "desktop" => Loc.Instance["Tweaks_SectionDesktop"],
        _ => Loc.Instance["Tweaks_SectionBrowser"],
    };

    private static SymbolRegular GroupIcon(string key) => key switch
    {
        RecommendedGroup => SymbolRegular.ThumbLike24,
        AgainstGroup => SymbolRegular.Warning24,
        GamesGroup => SymbolRegular.Games24,
        WindowsGroup => SymbolRegular.Settings24,
        AvoidGroup => SymbolRegular.Warning24,
        IgnoredGroup => SymbolRegular.EyeOff24,
        _ => TweakSections.First(s => s.Key == key).Icon,
    };

    private TweakHeadingRow? _sectionsHeading;

    private void ShowTweakRows()
    {
        TweakRows.Clear();
        var heading = _sectionsHeading;
        foreach (var g in _tweakGroups)
        {
            if (heading is not null && TweakSections.Any(s => s.Key == g.Key))
            {
                TweakRows.Add(heading);
                heading = null;
            }
            TweakRows.Add(g);
            if (g.IsExpanded)
                foreach (var t in g.Items) TweakRows.Add(t);
        }
        NotifyTweakGroupsOpen();
    }

    /// <summary>One button opens or closes every group: Collapse all while any is open, Expand all when all are closed.</summary>
    public bool AnyTweakGroupOpen => _tweakGroups.Any(g => g.IsExpanded);

    public string TweakGroupsToggleText => Loc.Instance[AnyTweakGroupOpen ? "Tweaks_CloseAll" : "Tweaks_OpenAll"];

    public SymbolRegular TweakGroupsToggleSymbol => AnyTweakGroupOpen ? SymbolRegular.ChevronUp20 : SymbolRegular.ChevronDown20;

    private void NotifyTweakGroupsOpen()
    {
        OnPropertyChanged(nameof(AnyTweakGroupOpen));
        OnPropertyChanged(nameof(TweakGroupsToggleText));
        OnPropertyChanged(nameof(TweakGroupsToggleSymbol));
    }

    /// <summary>
    /// Opens or closes one group; only its rows are added or removed, so the list keeps its scroll position. Takes any
    /// row for the same reason as <see cref="Select"/>.
    /// </summary>
    [RelayCommand]
    private void ToggleTweakGroup(object? row)
    {
        if (row is not TweakGroupRow group) return;
        group.IsExpanded = !group.IsExpanded;
        RememberGroup(group.Key, group.IsExpanded);
        var at = TweakRows.IndexOf(group) + 1;
        if (at == 0) return;
        if (group.IsExpanded)
            for (var i = 0; i < group.Items.Count; i++) TweakRows.Insert(at + i, group.Items[i]);
        else
            for (var i = 0; i < group.Items.Count; i++) TweakRows.RemoveAt(at);
        NotifyTweakGroupsOpen();
    }

    /// <summary>
    /// Shows a file selected in Explorer, or opens a folder (Settings, Diagnostics, the install media result). Explorer runs
    /// as the signed-in user; nothing in the folder is started. A missing path or an Explorer that did not start is named.
    /// </summary>
    [RelayCommand]
    private void ShowInExplorer(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        ExplorerShell.ShowInExplorer(this, path, _services.Elevation, openFolder: true);
    }

    [RelayCommand]
    private void DismissIntro()
    {
        _settings.IntroSeen = true;
        _settings.Save();
        BuildBanners();
    }

    /// <summary>The bar that says where pages went in 2.0 is closed for good.</summary>
    [RelayCommand]
    private void DismissMovedPages()
    {
        _settings.MovedPagesSeen = true;
        _settings.Save();
        BuildBanners();
    }

    /// <summary>From a page that needs a setting (Expert mode, the VirusTotal key) to Settings.</summary>
    [RelayCommand]
    private void OpenSettings() => CurrentPage = Page.Settings;

    /// <summary>Turns on the safe tweaks of one group after one confirmation that lists every change.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task ApplyTweakGroupAsync(object? row) => Runner.InTurnAsync(async () =>
    {
        // The group as a rescan that ran at the click left it.
        if (row is not TweakGroupRow clicked || _tweakGroups.FirstOrDefault(g => g.Key == clicked.Key) is not { CanApplyAll: true } group) return;
        await Runner.ApplyBatchAsync(group.Applicable.Select(i => i.Tweak).ToList(), Loc.Instance.Format("Tweaks_GroupApplyTitle", group.Title),
            Loc.Instance["Tweaks_GroupApplyIntro"]);
    });

    [RelayCommand]
    private void OpenAllTweakGroups() => SetAllTweakGroups(true);

    [RelayCommand]
    private void CloseAllTweakGroups() => SetAllTweakGroups(false);

    /// <summary>The page's one button: of Expand all and Collapse all one always did nothing.</summary>
    [RelayCommand]
    private void ToggleAllTweakGroups() => SetAllTweakGroups(!AnyTweakGroupOpen);

    private void SetAllTweakGroups(bool open)
    {
        foreach (var g in _tweakGroups)
        {
            g.IsExpanded = open;
            RememberGroup(g.Key, open);
        }
        ShowTweakRows();
    }

    private void RememberGroup(string key, bool open)
    {
        if (open)
        {
            _openGroups.Add(key);
            _closedGroups.Remove(key);
        }
        else
        {
            _openGroups.Remove(key);
            _closedGroups.Add(key);
        }
    }

    /// <summary>Opens a group of the Tweaks page: a section key or a catalog category (developer switch --category). The key of the group, or null when it is not shown.</summary>
    public string? OpenTweakGroup(string key)
    {
        // A catalog category opens its section; a section key or another group that is not shown opens nothing.
        if (_tweakGroups.All(g => g.Key != key) && Optimizer.Core.Tweaks.TweakSections.Contains(key)) key = TweakSections[SectionIndex(key)].Key;
        if (_tweakGroups.FirstOrDefault(g => g.Key == key) is not { } group) return null;
        if (!group.IsExpanded) ToggleTweakGroup(group);
        return key;
    }

    /// <summary>Rows for catalog tweaks shown on other pages (GPU settings, DNS), with the same Expert filter as the Tweaks page.</summary>
    public IEnumerable<TweakItemViewModel> CatalogItems(Func<TweakDefinition, bool> filter)
    {
        var inPlan = PlanTweakIds();
        return VisibleTweaks(profileFilter: false).Where(p => filter(p.Tweak) && p.Status.State != TweakState.NotApplicable)
            .Select(p => new TweakItemViewModel(p.Status, Loc.Instance.Language, _services.Engine, this, profiled: p, profile: _state.Usage) { OffersIgnore = OffersIgnore(p, inPlan) })
            .ToList();
    }

    private void BuildRecommendations()
    {
        BuildTiles();
        var lang = Loc.Instance.Language;
        string Titles(IEnumerable<Finding> findings) => string.Join("; ", findings.Select(f => FindingItemViewModel.TitleOf(f, lang)));
        string Reason(RecommendedItem i) =>
            Numbers.SolvedBy(i) is { Count: > 0 } solved ? Loc.Instance.Format("Rec_Fixes", Titles(solved))
            : i.ReasonKey is { } k ? Labels.Current.Get(lang, k) : Loc.Instance["Rec_Matches"];
        string Excluded(RecommendedItem i) =>
            i.Blocked is { } b ? ChangeRunner.BlockText(b, lang)
            : i.Tweak.EffectiveRisk == Risk.Expert ? Labels.Current.Get(lang, "risk.Expert")
            : i.Tweak.AntiCheatSensitive ? Labels.Current.Get(lang, "badge.antiCheat")
            : Labels.Current.Get(lang, $"reversibility.{i.Tweak.Reversibility}");
        _solvedByLine.Clear();
        // The eye ignores the line's tweak only, a fix's too: the problem it fixes stays listed and counted (its details can
        // ignore it). A fix built for this PC has no button: it is no catalog tweak the Tweaks page could list again.
        RecommendationLine Line(RecommendedItem i, string reason, bool alone)
        {
            var solved = Numbers.SolvedBy(i);
            var line = new RecommendationLine(Runner.Title(i.Tweak), reason, i.Impact, i.Tweak, alone ? null : UpdatePrimary)
            {
                Solves = alone && solved.Count > 0 ? Loc.Instance.Format("Rec_Fixes", Titles(solved)) : null,
                CanApply = alone && i.Blocked is null,
                IgnoreTweakId = _state.Profiled.Any(p => p.Tweak.Id == i.Tweak.Id) ? i.Tweak.Id : null,
            };
            if (solved.Count > 0) _solvedByLine[line] = solved[0];
            return line;
        }
        ShowPlan(Recommendations, _state.Plan.Items.Select(i => Line(i, Reason(i), alone: false)).ToList());
        RecommendationsExcluded.Clear();
        foreach (var i in _state.Plan.Excluded) RecommendationsExcluded.Add(Line(i, Excluded(i), alone: true));
        // A fix that sets back what somebody may have set on purpose: no part of the plan, and nothing the user does by hand.
        foreach (var f in Numbers.FixedAlone)
            if (FixFor(f) is { } fix) RecommendationsExcluded.Add(Line(new RecommendedItem(fix, null, f, f.Impact ?? 0), Loc.Instance["Rec_LookFirst"], alone: true));
        UpdateIgnoredTweaksText();
        HasRecommendations = Recommendations.Count > 0;
        OffersMeasureFirst = InGamingProfile && _state.Plan.Items.Any(i => i.Impact > 0
            && (i.FixesFinding?.Effects ?? i.Tweak.Impact.Effect).Any(e => e is Effect.Fps or Effect.Lows or Effect.Stutter));
        HasChecklist = HasRecommendations || RecommendationsExcluded.Count > 0;
        RecommendationsIntro = Loc.Instance.Format("Rec_IntroProfile", ProfileName(_state.Usage));

        // Changes on this PC that lower the profile's goal (for example a battery drain in the Battery profile).
        AgainstProfile.Clear();
        foreach (var p in _state.Profiled.Where(p => p.Flagged).OrderBy(p => p.Impact))
            AgainstProfile.Add(new AgainstLine(p.Tweak.Id, Runner.Title(p.Tweak), p.ReasonKey is { } k ? Labels.Current.Get(lang, k) : "", p.Status.HasBackup));
        HasAgainst = AgainstProfile.Count > 0;
        AgainstTitle = Loc.Instance.Format("Rec_AgainstTitle", ProfileName(_state.Usage));
        AgainstHint = AgainstHintText(AgainstProfile);
        BuildVerdict();
        BuildResultCard();
    }

    /// <summary>
    /// The plan's lines anew, with the ticks the user took away: a rebuild (a switch on the page, the background CPU
    /// sample) ticked them again, and the button then applied what was left out.
    /// </summary>
    internal static void ShowPlan(ICollection<RecommendationLine> shown, IReadOnlyList<RecommendationLine> lines)
    {
        var unticked = shown.Where(l => !l.IsSelected).Select(l => l.Tweak?.Id).ToHashSet(StringComparer.Ordinal);
        shown.Clear();
        foreach (var line in lines)
        {
            if (unticked.Contains(line.Tweak?.Id)) line.IsSelected = false;
            shown.Add(line);
        }
    }

    /// <summary>
    /// The hint over the works-against lines. "In effect", not "on": a line can name a protection that is off. A button is
    /// explained only when a line shows it: Undo for a change of this app, Details for a setting made elsewhere.
    /// </summary>
    internal static string AgainstHintText(IReadOnlyCollection<AgainstLine> lines) =>
        string.Join(" ", new[]
        {
            Loc.Instance["Rec_AgainstHint"],
            lines.Any(l => l.CanUndo) ? Loc.Instance["Rec_AgainstHintUndo"] : null,
            lines.Any(l => l.SetOutside) ? Loc.Instance["Rec_AgainstHintDetails"] : null,
        }.OfType<string>());

    /// <summary>"Ignored recommendations: 2": as many as the Tweaks page lists in the view the link opens.</summary>
    private void UpdateIgnoredTweaksText()
    {
        var ignoredTweaks = VisibleTweaks(profileFilter: false).Count(p => p.Ignored);
        IgnoredTweaksText = ignoredTweaks > 0 ? Loc.Instance.Format("Tweaks_IgnoredCount", ignoredTweaks) : null;
    }

    /// <summary>Opens a tweak in the details pane on the Tweaks page, as the search does.</summary>
    [RelayCommand]
    private void ShowTweak(string? tweakId) => RevealTweak(tweakId);

    /// <summary>
    /// Goes to a tweak on the Tweaks page and opens it in the details pane (the search, Details on the Overview). The
    /// filters that could hide it are cleared first: the check boxes behind Filter, the impact filter (a tweak that works against the profile has no
    /// rating), the narrow views and the search, and a tweak that does not apply here gets the view that lists it. A tweak
    /// the Expert filter leaves out of the list still opens in the pane, so the click is never lost.
    /// </summary>
    private void RevealTweak(string? tweakId)
    {
        if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == tweakId) is not { } p) return;
        if (p.Tweak.Id.StartsWith("network.dns.", StringComparison.Ordinal))
        {
            // DNS servers are chosen on Tools, not listed on the Tweaks page.
            ToolsTab = ToolsViewModel.TabNetwork;
            CurrentPage = Page.Tools;
            return;
        }
        TweakImpactMin = 0;
        ClearTweakFilters();
        if (p.Status.State == TweakState.NotApplicable) TweakViewMode = TweakView.Everything;
        else if (TweakViewMode != TweakView.Everything) TweakViewMode = TweakView.Applicable;
        var title = Runner.Title(p.Tweak);
        TweakSearch = title;
        CurrentPage = Page.Tweaks;
        SelectedItem = Tweaks.FirstOrDefault(t => t.Tweak.Id == p.Tweak.Id) ?? PaneRow(p);
    }

    /// <summary>
    /// Goes to a group of the Tweaks page and opens it (ignored recommendations, Network). The search, the impact filter
    /// and the narrow views could hide the group, so they are cleared first; the view that lists every tweak for this PC
    /// stays, since an ignored tweak can be one the active profile does not rate. For a group that is not shown the result
    /// bar says so.
    /// </summary>
    private void RevealTweakGroup(string group)
    {
        TweakImpactMin = 0;
        ClearTweakFilters();
        TweakSearch = "";
        if (TweakViewMode != TweakView.Everything) TweakViewMode = TweakView.Applicable;
        CurrentPage = Page.Tweaks;
        if (OpenTweakGroup(group) is { } shown) TweakGroupWanted?.Invoke(this, shown);
        // Without a scan the page is empty and says so.
        else if (Profile is not null) ShowResult(Loc.Instance.Format("Tweaks_GroupNotListed", GroupTitle(group)));
    }

    /// <summary>The search, a symptom or another page leads to a group of the Tweaks page: its key. It comes into view and takes the focus.</summary>
    public event EventHandler<string>? TweakGroupWanted;

    public void BuildChanges()
    {
        var lang = Loc.Instance.Language;
        var paused = _search is { } search ? search.OffNow.Select(i => i.TweakId).ToHashSet(StringComparer.Ordinal) : [];
        var records = new List<ChangeRecordItem>();
        foreach (var b in _backups.OrderByDescending(b => b.LastApplied))
        {
            var t = _services.Catalog.Get(b.TweakId) ?? Described(b.TweakId, _backupTweaks.GetValueOrDefault(b.TweakId));
            var title = t is null ? b.TweakId : Runner.Title(t);
            if (t is not null) ChangeLogText.Remember(t);
            var state = _state.TweakStates.Concat(_state.DeviceStates).FirstOrDefault(s => s.Tweak.Id == b.TweakId)?.State
                ?? (_otherChangeStates.TryGetValue(b.TweakId, out var other) ? other : null);
            var gone = _state.Left.Concat(_state.Drift).FirstOrDefault(d => d.Tweak.Id == b.TweakId);
            if (gone is not null) state = TweakState.RevertedByWindows;
            var left = gone is { LeftAsIs: true };
            var off = paused.Contains(b.TweakId);
            if (_changesDemo && gone is null) state = TweakState.Applied;
            records.Add(new ChangeRecordItem(
                b.TweakId,
                title,
                DateText.DateAndClock(b.LastApplied.LocalDateTime),
                b.Entries.Count == 1 ? Loc.Instance["Changes_EntriesOne"] : Loc.Instance.Format("Changes_Entries", b.Entries.Count),
                off ? Loc.Instance["Culprit_OffForTest"]
                    : state is null ? "" : Labels.Current.Get(lang, left ? "state.LeftAsIs" : $"state.{state}"),
                off || left || state is TweakState.NotApplied or TweakState.EnforcedByPolicy ? "Neutral" : state is TweakState.RevertedByWindows ? "Problem" : "Ok",
                t is not null && !off)
            {
                ResetText = gone is null || left || off ? null : ResetChecklist.Reason(gone),
                IsLeft = left && !off,
                Tweak = t, Time = b.LastApplied.LocalDateTime, RunId = b.RunId,
                // An undo that waits for the restart has not ended the effect yet.
                InEffect = !off && state is null or TweakState.Applied or TweakState.Partial or TweakState.UndoPendingRestart,
            });
        }
        Changes.Show(records, _unreadableBackups.Select(u => new UnreadableRow(
            u.TweakId is { } id && _services.Catalog.Get(id) is { } known ? Runner.Title(known) : System.IO.Path.GetFileName(u.File),
            Loc.Instance[$"Changes_Unreadable{u.Why}"], u.File)).ToList());
        Changes.ShowRunning(_search, Interrupted);

        var sr = _restoreEnabled;
        RestorePointText = sr switch { true => Loc.Instance["Rp_On"], false => Loc.Instance["Rp_Off"], _ => Loc.Instance["Rp_Unknown"] };
        CanEnableRestorePoints = sr == false && IsElevated;
        RestorePointIcon = sr switch { true => SymbolRegular.ShieldCheckmark24, false => SymbolRegular.ShieldDismiss24, _ => SymbolRegular.Shield24 };

        ChangeLog.Clear();
        foreach (var e in Log.Newest(e => e.Source == "change", 200))
            ChangeLog.Add(new LogLine(DateText.ClockSeconds(e.Time.LocalDateTime), ChangeLogText.Text(e, Loc.Instance.Language)));
        OnPropertyChanged(nameof(ChangeLogEmpty));
    }

    /// <summary>A search or a cut-off run is over without a change to the PC: only the banners follow.</summary>
    internal void CardsChanged()
    {
        Interrupted = null;
        BuildBanners();
    }

    /// <summary>
    /// Opens a change's explanation in the details pane of the page that is shown. Its state is read for it alone, since a
    /// change of another page (a service, a startup entry) is in no list of the scan.
    /// </summary>
    internal async Task ShowDetailsOfAsync(TweakDefinition t)
    {
        if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == t.Id) is { } p)
        {
            SelectedItem = PaneRow(p);
            return;
        }
        var facts = _state.Facts;
        var status = await Task.Run(() => _services.Engine.Detect(t, facts));
        SelectedItem = new TweakItemViewModel(status, Loc.Instance.Language, _services.Engine, this);
    }

    private bool? SafeRestoreEnabled()
    {
        if (!IsElevated) return null; // System Restore WMI needs admin rights; never guess "off"
        try
        {
            return _services.RestorePoints.IsEnabled();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Developer aid for screenshots: shows the info bar about changes that are no longer in place, without touching anything.
    /// <paramref name="kind"/> one: a single change somebody turned back; setback: three after Windows was set back; anything
    /// else: two an update reset and four others, with one that has a confirmation of its own.
    /// </summary>
    public void PreviewDrift(string kind)
    {
        // Changes this PC does not have, so that the list shows two different values.
        var off = _state.TweakStates.Where(s => s.State == TweakState.NotApplied).Select(s => s.Tweak).Concat(_services.Catalog.Visible).Distinct().ToList();
        var tweaks = off.Where(t => t.IsBatchSafe).DistinctBy(t => t.Category).ToList();
        var here = _services.Os.BuildString;
        _state.PreviewDrift(kind switch
        {
            "one" => [Gone(tweaks[0], here)],
            "setback" => tweaks.Take(3).Select(t => Gone(t, "99999.1")).ToList(),
            _ => [.. tweaks.Take(5).Select((t, i) => Gone(t, i < 2 ? "26100.1" : here)), Gone(off.First(t => !t.IsBatchSafe), here),
                Gone(TweakCatalog.Current.Get("power.hibernateOff")!, "26100.1") with { Blocked = new Block("block.laptopHibernate") }],
        });
        BuildBanners();
    }

    private DriftItem Gone(TweakDefinition t, string appliedOn, bool left = false) =>
        new(t, new Optimizer.Core.Backup.TweakBackup { TweakId = t.Id, LeftAt = left ? _system.Now() : null }, appliedOn, _services.Os.BuildString);

    /// <summary>The list behind the info bar's first button, for --drift-shot and --smoke.</summary>
    internal Task<ConfirmRequest> ResetRequestAsync() => Runner.ResetRequestAsync(new ResetChecklist(TurnedBack, ExpertMode));

    /// <summary>The samples count as applied, whatever this PC has.</summary>
    private bool _changesDemo;

    /// <summary>
    /// Developer aid for screenshots: the Changes page with sample changes and a sample history, and with
    /// <paramref name="kind"/> search, restart, cutoff, found, failed or interrupted in that state; finish shows the
    /// list after an import, moving opens the cards about other PCs, details opens the first change beside the list, left shows
    /// the first change as turned back and left that way and the second as no longer in place. Nothing is read or changed.
    /// </summary>
    public void PreviewChanges(string kind)
    {
        _changesDemo = true;
        var now = _system.Now();
        var sample = _services.Catalog.Tweaks.Where(t => t is { Hidden: false, Preview: false } && t.CanAffect.Count > 0).DistinctBy(t => t.CanAffect[0]).Concat(
            _services.Catalog.Tweaks.Where(t => t is { Hidden: false, Preview: false } && t.CanAffect.Count == 0)).Take(18).ToList();
        _backups = sample.Select((t, i) => new Optimizer.Core.Backup.TweakBackup
        {
            // Four single changes of today, a run of nine from yesterday, the rest older.
            TweakId = t.Id, LastApplied = now.AddMinutes(-7 * (i + 1)).AddDays(i < 4 ? 0 : i < 13 ? -1 : -20), RunId = i is >= 4 and < 13 ? "sample" : null,
            Entries = [new() { TargetKey = "sample", Description = "sample", Original = Optimizer.Core.Actions.StoredValue.Missing }],
        }).ToList();
        _backupTweaks = sample.ToDictionary(t => t.Id, t => (TweakDefinition?)t);
        _otherChangeStates = new Dictionary<string, TweakState>();
        _unreadableBackups = kind == "on" ? [new($@"{BackupFolder}\{sample[0].Id}.json.damaged", "damaged")] : [];
        Interrupted = kind != "interrupted" ? null
            : new InterruptedRun(RunKind.Apply, now.AddHours(-3), Planned(sample.Take(5)), Planned(sample.Skip(5).Take(4))) { HalfDone = Planned([sample[5]])[0] };
        var phase = kind switch { "search" or "restart" or "cutoff" => SearchPhase.Halving, "found" => SearchPhase.Found, "failed" => SearchPhase.Ending, _ => (SearchPhase?)null };
        var off = phase == SearchPhase.Halving ? 4 : 1;
        _search = phase is not { } p ? null : new SearchState
        {
            Phase = p, Answered = 2, Switching = kind == "cutoff", LastStep = now.AddMinutes(-2),
            Items = sample.Select((t, i) => new PausedChange
            {
                TweakId = t.Id, Group = i, On = i >= off, Restart = kind == "restart" && i == 0, Switched = i < off ? now.AddMinutes(-1) : null, WasInEffect = true,
            }).ToList(),
            Suspects = sample.Take(phase == SearchPhase.Halving ? 8 : 1).Select(t => t.Id).ToList(),
            LeftOut = [new(sample[^1].Id, LeftOutReason.TakesMinutes), new(sample[^2].Id, LeftOutReason.NotInPlace)],
            Failed = kind == "failed" ? new() { [sample[0].Id] = "Access is denied." } : [],
        };
        Changes.History.Preview(
        [
            .. sample.Take(9).Select(t => new Optimizer.Core.History.ChangeRecord { Tweak = t.Id, Run = "a", Time = now.AddDays(-1) }),
            new Optimizer.Core.History.UndoRecord { Tweak = sample[0].Id, Run = "b", Time = now.AddHours(-2) },
            new Optimizer.Core.History.ChangeRecord { Tweak = sample[1].Id, Run = "c", Time = now.AddDays(-3), Result = Optimizer.Core.History.HistoryResult.Failed, Error = "Access is denied." },
            new Optimizer.Core.History.CleanupRecord { Areas = ["cleanup.windowsTemp", "cleanup.thumbnails", Optimizer.Core.History.OtherAreas.ComponentStore], Bytes = 3_400_000_000, Run = "d", Time = now.AddDays(-3) },
            new Optimizer.Core.History.ReapplyRecord { Tweak = sample[2].Id, Run = "e", Source = Optimizer.Core.History.HistorySource.SignInTask, Time = now.AddDays(-9) },
            new Optimizer.Core.History.QuickFixRecord { Fix = "Dns", Run = "f", Time = now.AddDays(-12) },
            new Optimizer.Core.History.UpdatedRecord { From = "1.8.5", To = "2.0.0", Time = now.AddDays(-13) },
        ]);
        if (kind == "left") _state.PreviewDrift([Gone(sample[0], _services.Os.BuildString, left: true), Gone(sample[1], _services.Os.BuildString)]);
        BuildChanges();
        BuildBanners();
        _finishDemo = kind == "finish";
        ExpandMoving = kind == "moving";
        BuildFinishList();
        if (kind == "details") SelectedItem = PaneRow(_state.Profiled.First(p => p.Tweak.Id == sample[0].Id));

        static List<PlannedChange> Planned(IEnumerable<TweakDefinition> tweaks) => tweaks.Select(t => new PlannedChange(t.Id)).ToList();
    }

    /// <summary>
    /// What the Windows build means for the checks. An Insider build newer than the validated ones is one thing to the
    /// reader, so it is one banner, not two; the raw flighting values are in System info (Technical details), not here.
    /// </summary>
    internal static IEnumerable<Banner> WindowsBanners(OsGateResult gate, bool insider, string build)
    {
        if (gate == OsGateResult.SupportedNotValidated)
            yield return new Banner(Loc.Instance.Format(insider ? "Banner_InsiderNotValidated" : "Banner_NotValidated", build), true);
        if (gate == OsGateResult.Unsupported) yield return new Banner(Loc.Instance["Banner_Unsupported"], true);
        if (insider && gate != OsGateResult.SupportedNotValidated) yield return new Banner(Loc.Instance["Banner_Insider"], false);
    }

    /// <summary>The first four changes by name and how many more. "; " keeps titles with quotes, commas or parentheses apart.</summary>
    private string DriftNames(IReadOnlyList<DriftItem> items) =>
        string.Join("; ", items.Take(4).Select(d => Runner.Title(d.Tweak))) + (items.Count > 4 ? " " + Loc.Instance.Format("Drift_More", items.Count - 4) : "");

    /// <summary>What the info bar says about the changes no longer in place: an update is blamed only for the ones it most likely reset.</summary>
    private string ResetBannerText(IReadOnlyList<DriftItem> reset)
    {
        var (update, other) = (reset.Where(d => d.WindowsUpdatedSince).ToList(), reset.Where(d => !d.WindowsUpdatedSince).ToList());
        if (update.Count == 0) return Loc.Instance.Format(other.Count == 1 ? "Drift_BannerOtherOne" : "Drift_BannerOther", DriftNames(other));
        if (other.Count == 0) return Loc.Instance.Format(update.Count == 1 ? "Drift_BannerUpdateOne" : "Drift_BannerUpdate", update[0].Current, DriftNames(update));
        return Loc.Instance.Format("Drift_BannerMixed", update[0].Current, DriftNames(update), DriftNames(other));
    }

    /// <summary>
    /// The info bar with its two answers: a single change at once, several through the list where each has its check box. Where
    /// none of them can be applied again on this PC, leaving them is the only answer, and a single one says why.
    /// </summary>
    private Banner DriftBanner(string text, bool isWarning, IReadOnlyList<DriftItem> items, string bar) => items.All(d => d.Blocked is not null)
        ? new Banner(items.Count == 1 ? $"{text} {ChangeRunner.BlockText(items[0].Blocked!, Loc.Instance.Language)}" : text, isWarning)
        {
            SecondText = Loc.Instance[items.Count == 1 ? "Drift_LeaveOne" : "Drift_Leave"],
            Second = items.Count == 1 ? LeaveRecordCommand : LeaveDriftCommand, SecondParameter = items.Count == 1 ? items[0].Tweak.Id : bar,
        }
        : items.Count == 1
        ? new Banner(text, isWarning)
        {
            ActionText = Loc.Instance["Drift_ApplyAgain"], Action = ReapplyRecordCommand, ActionParameter = items[0].Tweak.Id, ActionIcon = SymbolRegular.ArrowRedo20,
            SecondText = Loc.Instance["Drift_LeaveOne"], Second = LeaveRecordCommand, SecondParameter = items[0].Tweak.Id,
        }
        : new Banner(text, isWarning)
        {
            ActionText = Loc.Instance["Drift_Choose"], Action = ChooseDriftCommand, ActionIcon = SymbolRegular.TaskListLtr20,
            SecondText = Loc.Instance["Drift_Leave"], Second = LeaveDriftCommand, SecondParameter = bar,
        };

    private void BuildBanners()
    {
        var shown = new List<Banner>();
        if (Profile is not null) AddBanners(shown);
        // The same ones stay as they are: a button in one of them keeps the keyboard focus.
        if (shown.SequenceEqual(Banners)) return;
        Banners.Clear();
        foreach (var banner in shown) Banners.Add(banner);
    }

    private void AddBanners(List<Banner> shown)
    {
        var lang = Loc.Instance.Language;
        // First start: how the app works, until the user dismisses it. The card that offers the install says it itself.
        if (IntroNote is { } intro)
        {
            if (!InstallOffered && !_offerPending) shown.Add(new Banner(intro, false) { ActionText = Loc.Instance["Intro_Dismiss"], Action = DismissIntroCommand, ActionIcon = SymbolRegular.Checkmark20 });
        }
        // After an update from 1.x: which pages moved, until the user closes it. Whoever has not read the first note yet reads that first.
        else if (!_settings.MovedPagesSeen && News is null)
            shown.Add(new Banner(Loc.Instance["Moved_Text"], false) { ActionText = Loc.Instance["Intro_Dismiss"], Action = DismissMovedPagesCommand, ActionIcon = SymbolRegular.Checkmark20 });
        // A run that was cut off and a search that waits for an answer: both left the PC in between.
        foreach (var banner in Changes.Banners()) shown.Add(banner);
        // What the sign-in task did meanwhile, once.
        if (_state.Reapplied is { } again)
            shown.Add(new Banner(VisitText.Reapplied(again, DateTimeOffset.Now, t => ChangeRunner.TitleOf(t, lang)), again.Failed.Count > 0)
                { ActionText = Loc.Instance["Drift_ShowChanges"], Action = OpenChangesCommand, ActionIcon = SymbolRegular.History20 });
        // Changes that went when the user set Windows back are apart from the others: that they are gone is what was asked for.
        var setBack = TurnedBack.Where(d => d.WindowsSetBack).ToList();
        if (setBack.Count > 0)
            shown.Add(DriftBanner(Loc.Instance.Format(setBack.Count == 1 ? "Drift_BannerSetBackOne" : "Drift_BannerSetBack", setBack[0].Current, DriftNames(setBack)), false, setBack, SetBackBar));
        var reset = TurnedBack.Where(d => !d.WindowsSetBack).ToList();
        if (reset.Count > 0) shown.Add(DriftBanner(ResetBannerText(reset), true, reset, ResetBar));
        else if (_state.UpdateNotice is { } notice && !SinceNamesUpdate)
        {
            shown.Add(new Banner(Loc.Instance.Format("WinUpdated_AllGood", notice.Last, notice.Current, notice.Backups), false));
        }
        if (UpdateAvailable)
            shown.Add(CanUpdateInApp
                ? new Banner(UpdateStatus!, false) { ActionText = Loc.Instance["Update_Install"], Action = UpdateNowCommand, ActionIcon = SymbolRegular.ArrowDownload20 }
                : new Banner(UpdateStatus!, false) { ActionText = Loc.Instance["Update_Open"], Action = OpenReleasePageCommand, ActionIcon = SymbolRegular.Open20 });
        if (_state.ProfileAutoSet) shown.Add(new Banner(Loc.Instance.Format("Profile_AutoSet", ProfileName(_state.Usage)), false));
        var pending = TweakStatesNow.Where(s => s.State is TweakState.PendingRestart or TweakState.UndoPendingRestart).Select(s => s.Tweak.Id).ToList();
        // The result card says it with the button, until it is closed: for its own changes, not for another one that waits too.
        if (pending.Except(ResultCard?.Restart ?? []).Any())
            shown.Add(new Banner(Loc.Instance.Format("Banner_Restart", pending.Count), true) { ActionText = Loc.Instance["Restart_Now"], Action = RestartWindowsCommand, ActionIcon = SymbolRegular.ArrowClockwise20 });
        if (Runner.WaitForSignIn > 0) shown.Add(new Banner(Loc.Instance.Format("Banner_SignOut", Runner.WaitForSignIn), true));
        var os = Profile!.Os;
        var gate = OsGate.Evaluate(os.Build, os.NativeArchitecture);
        foreach (var banner in WindowsBanners(gate, os.FlightingActive, os.BuildString)) shown.Add(banner);
        if (Profile.Managed?.IsManaged == true) shown.Add(new Banner(Loc.Instance["Banner_Managed"], true));
        if (Profile.Elevation is { } e)
        {
            if (!e.IsElevated) shown.Add(new Banner(Loc.Instance["Banner_NotElevated"], true));
            // The signed-in account Windows cannot look up: user settings go to the account the app runs as, and the banner says so.
            var account = e.Banner switch
            {
                AccountBanner.SeparateAdmin => "Banner_SeparateAdmin",
                AccountBanner.UnresolvedUser => "Banner_UnresolvedUser",
                _ => null,
            };
            if (account is not null) shown.Add(new Banner(Loc.Instance.Format(account, e.ProcessUser, e.SessionUser), true));
        }
    }
}
