using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The list of tweaks: its groups (recommended first, then what works against the profile, what can help in games and the
/// sections), or one flat list in the order of a column. The rows stay the same objects while the search, a filter or the
/// order changes; a new scan makes new ones.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The tweaks this app offers here, the risky ones only while they are allowed.</summary>
    private IEnumerable<ProfiledTweak> VisibleTweaks() => _state.Profiled.Where(p => IsOfThisPc(p) && !HiddenAsExpert(p, ExpertMode));

    /// <summary>It applies here, or this app changed it when it still did (an older version, another edition of Windows): that can always be undone.</summary>
    private static bool IsOfThisPc(ProfiledTweak p) => p.Status.State != TweakState.NotApplicable || p.Status.HasBackup;

    /// <summary>It applies here, or Windows Settings can change it where this app cannot: what the view of all tweaks lists.</summary>
    private bool BelongsHere(ProfiledTweak p) => IsOfThisPc(p) || OnlyInWindowsSettings(p);

    /// <summary>
    /// Windows itself keeps this tweak from working here, and Windows Settings has the same switch: listed in a group of its
    /// own. Not where another tweak does it on this edition (the Home twin of a policy).
    /// </summary>
    private bool OnlyInWindowsSettings(ProfiledTweak p) =>
        p.Status.SettingsUri is not null
        && !_state.Profiled.Any(o => o.Status.State != TweakState.NotApplicable && (p.Tweak.ConflictsWith.Contains(o.Tweak.Id) || o.Tweak.ConflictsWith.Contains(p.Tweak.Id)));

    /// <summary>A risky change is hidden until risky changes are allowed, unless this app made it (it can always be undone).</summary>
    internal static bool HiddenAsExpert(ProfiledTweak p, bool expertMode) => !expertMode && p.Tweak.EffectiveRisk == Risk.Expert && !p.Status.HasBackup;

    /// <summary>How many tweaks of the view allowing risky changes would add to the list (those the page's filters keep).</summary>
    internal static int HiddenExpertCount(IEnumerable<ProfiledTweak> inView, bool expertMode, Func<ProfiledTweak, bool> filtered) =>
        expertMode ? 0 : inView.Where(p => HiddenAsExpert(p, expertMode)).Count(filtered);

    /// <summary>DNS servers are one choice, made on Tools: not a second list of tweaks here.</summary>
    private static bool IsDnsServer(TweakDefinition t) => t.Id.StartsWith("network.dns.", StringComparison.Ordinal);

    private const string RecommendedGroup = "recommended";
    private const string AgainstGroup = "against";
    private const string GamesGroup = "games";
    private const string WindowsGroup = "windows";
    private const string AvoidGroup = "avoid";

    /// <summary>
    /// The settings of Microsoft Edge: two of three browser settings were its own and stood before those of the browser people
    /// use. Windows' default browser says little (many never change it), so they stand apart for everybody.
    /// </summary>
    private const string EdgeGroup = "edge";
    private const string IgnoredGroup = "ignored";

    private readonly List<TweakGroupRow> _tweakGroups = [];

    /// <summary>
    /// Groups open in the list this session: recommended, against the profile and what can help in games start open, the
    /// sections closed (all open in a short list). "Not for this profile" and what only Windows Settings can change start
    /// closed even then.
    /// </summary>
    private readonly HashSet<string> _openGroups = [RecommendedGroup, AgainstGroup, GamesGroup];

    /// <summary>Groups the user closed this session: a short list opens every group, except these.</summary>
    private readonly HashSet<string> _closedGroups = [];

    /// <summary>Up to this many tweaks in the list, every group starts open: a few closed headings showed nothing to act on.</summary>
    private const int OpenAllUpTo = 15;

    /// <summary>The sections of the list (<see cref="Optimizer.Core.Tweaks.TweakSections"/>) with their icons.</summary>
    private static readonly (string Key, SymbolRegular Icon, string[] Categories)[] TweakSections =
        Optimizer.Core.Tweaks.TweakSections.All.Select(s => (s.Key, SectionIcon(s.Key), s.Categories)).ToArray();

    private static SymbolRegular SectionIcon(string key) => key switch
    {
        "performance" => SymbolRegular.Flash20,
        "network" => SymbolRegular.Router20,
        "background" => SymbolRegular.Alert20,
        "privacy" => SymbolRegular.EyeOff20,
        "security" => SymbolRegular.Shield20,
        "desktop" => SymbolRegular.Window20,
        "browser" => SymbolRegular.Globe20,
        _ => SymbolRegular.Apps20,
    };

    private static int SectionIndex(string category) => Optimizer.Core.Tweaks.TweakSections.IndexOf(category);

    private Dictionary<string, int>? _categoryOrder;

    /// <summary>
    /// The group of a tweak: ignored recommendations, recommended, applied changes that work against the profile, then tweaks
    /// that are off and would work against it ("Not for this profile": a risky change the profile advises against looked as
    /// inviting as a recommended one), and the rest in its section. In a gaming profile (<paramref name="games"/>) what has
    /// an effect on games stands together before the sections.
    /// </summary>
    internal static string GroupKey(ProfiledTweak p, bool games = false) =>
        p.Status is { SettingsUri: not null, HasBackup: false } ? WindowsGroup
        : p.Ignored ? IgnoredGroup
        : p.Recommended ? RecommendedGroup
        : p.Flagged ? AgainstGroup
        : p.WorksAgainst && !p.Status.IsOn ? AvoidGroup
        : games && p.Impact > 0 ? GamesGroup
        : SectionKey(p);

    private static string SectionKey(ProfiledTweak p) => p.Tweak.Id.StartsWith("edge.", StringComparison.Ordinal) ? EdgeGroup : TweakSections[SectionIndex(p.Tweak.Category)].Key;

    /// <summary>Whether a group starts open: a search opens every group with a match, a short list every group but "Not for this profile", Edge and the one for Windows Settings.</summary>
    internal static bool StartsOpen(string key, bool searching, bool openedBefore, bool closedBefore, bool fewTweaks) =>
        searching || openedBefore || (fewTweaks && !closedBefore && key is not (AvoidGroup or WindowsGroup or EdgeGroup));

    private readonly Dictionary<string, List<string>> _tweakWords = [];

    /// <summary>A tweak's search words (registry value names, guide words), read once: the list is filled again on every key press.</summary>
    private List<string> WordsOf(TweakDefinition t)
    {
        if (!_tweakWords.TryGetValue(t.Id, out var words)) _tweakWords[t.Id] = words = Optimizer.Core.Search.SearchEngine.TweakWords(t);
        return words;
    }

    /// <summary>
    /// What the search box finds. The words of the app's search count here too: "maus beschleunigung aus", a pasted registry
    /// path. A whole title is what a link to one tweak filled in, and shows that one.
    /// </summary>
    private Func<ProfiledTweak, bool> TweakMatcher(string q)
    {
        if (q.Length == 0) return _ => true;
        var found = q.Length < 3 || _state.Profiled.Any(p => Runner.Title(p.Tweak).Equals(q, StringComparison.CurrentCultureIgnoreCase)) ? null : _services.Search.TweakIds(q);
        return p => found?.Contains(p.Tweak.Id) == true || p.Tweak.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
            || Runner.Title(p.Tweak).Contains(q, StringComparison.CurrentCultureIgnoreCase) || Runner.Summary(p.Tweak).Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || WordsOf(p.Tweak).Any(w => w.Contains(q, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// Fills the list. In a group the larger impact first, then by category in catalog order, so related tweaks stay together.
    /// Each chip, level of the impact filter and check box says how many tweaks it leaves with everything else that is set.
    /// </summary>
    private void FillTweaks()
    {
        var lang = Loc.Instance.Language;
        var view = TweakViewMode;
        var q = TweakSearch.Trim();
        var matches = TweakMatcher(q);
        var states = TweakStateFilters.Where(f => f.IsOn).Select(f => f.Key).ToList();
        var tags = TweakTagFilters.Where(f => f.IsOn).Select(f => f.Key).ToList();
        // "Works against the profile" (a negative impact) has no rating: an impact filter leaves it out.
        bool Rated(ProfiledTweak p) => _tweakImpactMin == 0 || p.Impact >= _tweakImpactMin;
        bool Passes(ProfiledTweak p) => PassesFilters(p, states, tags, _tweakTagsHide);

        var set = _onlySet?.Ids.ToHashSet(StringComparer.Ordinal);
        var all = _state.Profiled.Where(p => !IsDnsServer(p.Tweak)).Select(p => (Tweak: p, Here: BelongsHere(p))).ToList();
        var matching = all.Where(m => matches(m.Tweak) && set?.Contains(m.Tweak.Tweak.Id) != false).ToList();
        var offered = matching.Where(m => !HiddenAsExpert(m.Tweak, ExpertMode)).ToList();
        var inView = offered.Where(m => IsInView(view, m.Tweak, m.Here)).Select(m => m.Tweak).ToList();
        var shown = inView.Where(p => Rated(p) && Passes(p)).ToList();

        var filtered = offered.Where(m => Rated(m.Tweak) && Passes(m.Tweak)).ToList();
        foreach (var v in Enum.GetValues<TweakView>())
            TweakChips.Show(v.ToString(), TweakViewName(v), Profile is null ? null : filtered.Count(m => IsInView(v, m.Tweak, m.Here)));
        UpdateTweakFilters(inView.Where(Rated).ToList(), lang);
        UpdateImpactOptions(inView.Where(Passes).Select(p => p.Impact).ToList());

        BuildTweakGroups(shown, view, searching: q.Length > 0, lang);
        ShowTweakRows();
        RefreshPicks();
        UpdatePicks();
        OnPropertyChanged(nameof(TweaksNoMatch));
        OnPropertyChanged(nameof(TweakImpactHead));

        FindHiddenMatches(q.Length > 0, shown.Select(p => p.Tweak.Id).ToHashSet(StringComparer.Ordinal), offered);
        TweakViewNote = view == TweakView.DifferentFromDefault
            ? Loc.Instance.Format("TweakView_DifferentNote", all.Count(m => m.Here && m.Tweak.Status.DiffersFromDefault is null && !HiddenAsExpert(m.Tweak, ExpertMode)))
            : null;
        // The link to the setting says what it would add to this list: none, no link (it read like a general shortcut).
        var hiddenExpert = HiddenExpertCount(matching.Where(m => IsInView(view, m.Tweak, m.Here)).Select(m => m.Tweak), ExpertMode, p => Rated(p) && Passes(p));
        TweaksExpertLink = hiddenExpert > 0 ? Loc.Instance.Format("Tweaks_ExpertHidden", hiddenExpert) : null;
        var total = all.Count(m => m.Here && !HiddenAsExpert(m.Tweak, ExpertMode));
        TweaksSummary = view != TweakView.NotForThisPc && shown.Count < total ? Loc.Instance.Format("Tweaks_SummaryShown", shown.Count, total)
            : shown.Count == 1 ? Loc.Instance["Tweaks_SummaryOne"] : Loc.Instance.Format("Tweaks_Summary", shown.Count);
    }

    private void BuildTweakGroups(List<ProfiledTweak> shown, TweakView view, bool searching, string lang)
    {
        _categoryOrder ??= _services.Catalog.Tweaks.Select(t => t.Category).Distinct()
            .Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i);
        int CategoryOrder(string category) => _categoryOrder.TryGetValue(category, out var i) ? i : int.MaxValue;
        static int Order(string key) => key switch
        {
            RecommendedGroup => -3,
            AgainstGroup => -2,
            GamesGroup => -1,
            EdgeGroup => int.MaxValue - 3,
            WindowsGroup => int.MaxValue - 2,
            AvoidGroup => int.MaxValue - 1,
            IgnoredGroup => int.MaxValue,
            _ => Array.FindIndex(TweakSections, s => s.Key == key),
        };

        var games = InGamingProfile;
        // What does not fit this PC is no advice for or against anything: by section alone.
        var groups = shown.GroupBy(p => view == TweakView.NotForThisPc ? SectionKey(p) : GroupKey(p, games)).OrderBy(g => Order(g.Key)).ToList();
        var inPlan = PlanTweakIds();
        Tweaks.Clear();
        _tweakGroups.Clear();
        foreach (var g in groups)
        {
            var items = g.OrderByDescending(p => p.Impact).ThenBy(p => CategoryOrder(p.Tweak.Category)).Select(p => TweakRow(p, lang, OffersIgnore(p, inPlan))).ToList();
            foreach (var item in items) Tweaks.Add(item);
            // "12 of 34 set, 3 changed by Tunero": as many as the chips count; "0 changed" is left out.
            var byApp = items.Count(i => i.IsOn && i.HasBackup);
            var summary = g.Key == WindowsGroup ? Loc.Instance.Format("Tweaks_GroupWindowsCount", items.Count)
                : view == TweakView.NotForThisPc ? items.Count.ToString(System.Globalization.CultureInfo.CurrentCulture)
                : Loc.Instance.Format("Tweaks_GroupCount", items.Count, items.Count(i => i.IsOn && i.Status_.State != TweakState.Partial))
                + (byApp > 0 ? ", " + Loc.Instance.Format("Tweaks_CountByApp", byApp) : "");
            _tweakGroups.Add(new TweakGroupRow(g.Key, GroupTitle(g.Key), GroupIcon(g.Key), summary, items)
            {
                IsExpanded = StartsOpen(g.Key, searching, _openGroups.Contains(g.Key), _closedGroups.Contains(g.Key), shown.Count <= OpenAllUpTo),
                // Turning on at once what the profile advises against is no offer to make.
                TicksToApply = g.Key != AvoidGroup,
                ShowsBest = g.Key is not (AvoidGroup or IgnoredGroup or WindowsGroup) && view != TweakView.NotForThisPc,
            });
        }
    }

    // ---- the rows ----

    private readonly Dictionary<string, (ProfiledTweak Of, string Lang, bool Full, TweakItemViewModel Row)> _tweakRowCache = new(StringComparer.Ordinal);

    /// <summary>
    /// The row of a tweak, the same object until a scan, a change, another profile, view or language gives it something new
    /// to say: a search built over two hundred rows on every key.
    /// </summary>
    private TweakItemViewModel TweakRow(ProfiledTweak p, string lang, bool offersIgnore)
    {
        if (!_tweakRowCache.TryGetValue(p.Tweak.Id, out var known) || !ReferenceEquals(known.Of, p) || known.Lang != lang || known.Full != FullView || known.Row.OffersIgnore != offersIgnore)
        {
            // A tick on the old row, whoever still holds it, is none of this list.
            if (known.Row is { } old) old.PickChanged = null;
            known = (p, lang, FullView, new TweakItemViewModel(p.Status, lang, _services.Engine, this, profiled: p, profile: _state.Usage) { OffersIgnore = offersIgnore });
            _tweakRowCache[p.Tweak.Id] = known;
        }
        TakePick(known.Row);
        return known.Row;
    }

    /// <summary>The order of the list: none (the groups), or by a column, up or down.</summary>
    public TableSort TweakSort
    {
        get
        {
            if (field is not null) return field;
            field = new TableSort();
            field.Changed += (_, _) =>
            {
                ShowTweakRows();
                OnPropertyChanged(nameof(TweaksGrouped));
            };
            return field;
        }
    }

    /// <summary>The list shows its groups (no column sorts it): the button that opens or closes them all has something to do.</summary>
    public bool TweaksGrouped => TweakSort.Key is null;

    /// <summary>What a column sorts by; null is last in both directions.</summary>
    internal static object? TweakSortValue(TweakItemViewModel row, string column) => column switch
    {
        "name" => row.Title,
        // A disputed number stands below every one that is not.
        "impact" => row.Rating is not { } rating ? null : row.IsDisputed && rating > 0 ? 0.5 : (double)rating,
        "affects" => row.EffectsText.Length > 0 ? row.EffectsText : null,
        "risk" => (int)row.Tweak.EffectiveRisk,
        "needs" => row.Tweak.Restart ? 2 : row.Tweak.SignOut ? 1 : null,
        "state" => row.NeedsAttention ? 0 : row.HasBackup ? 1 : row.IsOn ? 2 : row.IsLocked ? 4 : 3,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "no such column"),
    };

    private void ShowTweakRows()
    {
        TweakRows.Clear();
        if (!TweaksGrouped)
        {
            foreach (var row in TweakSort.Order(Tweaks, TweakSortValue)) TweakRows.Add(row);
        }
        else
        {
            foreach (var g in _tweakGroups)
            {
                TweakRows.Add(g);
                if (!g.IsExpanded) continue;
                foreach (var t in g.Items) TweakRows.Add(t);
            }
        }
        NotifyTweakGroupsOpen();
    }

    private static string GroupTitle(string key) => key switch
    {
        RecommendedGroup => Loc.Instance["Tweaks_GroupRecommended"],
        AgainstGroup => Loc.Instance["Tweaks_GroupAgainstOn"],
        GamesGroup => Loc.Instance["Tweaks_GroupGames"],
        WindowsGroup => Loc.Instance["Tweaks_GroupWindows"],
        AvoidGroup => Loc.Instance["Tweaks_GroupAvoid"],
        IgnoredGroup => Loc.Instance["Tweaks_GroupIgnored"],
        EdgeGroup => Loc.Instance["Tweaks_SectionEdge"],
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
        RecommendedGroup => SymbolRegular.ThumbLike20,
        AgainstGroup => SymbolRegular.Warning20,
        GamesGroup => SymbolRegular.Games20,
        WindowsGroup => SymbolRegular.Settings20,
        AvoidGroup => SymbolRegular.Warning20,
        IgnoredGroup => SymbolRegular.EyeOff20,
        EdgeGroup => SymbolRegular.Globe20,
        _ => TweakSections.First(s => s.Key == key).Icon,
    };

    // ---- opening and closing groups ----

    /// <summary>One button opens or closes every group: Collapse all while any is open, Expand all when all are closed.</summary>
    public bool AnyTweakGroupOpen => _tweakGroups.Any(g => g.IsExpanded);

    public string TweakGroupsToggleText => Loc.Instance[AnyTweakGroupOpen ? "Tweaks_CloseAll" : "Tweaks_OpenAll"];

    public SymbolRegular TweakGroupsToggleSymbol => AnyTweakGroupOpen ? SymbolRegular.ArrowMinimizeVertical20 : SymbolRegular.ArrowMaximizeVertical20;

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

    /// <summary>Opens a group of the list: a section key or a catalog category (developer switch --category). The key of the group, or null when it is not shown.</summary>
    public string? OpenTweakGroup(string key)
    {
        // Sorted by a column the list has no groups.
        TweakSort.Clear();
        // A catalog category opens its section; a section key or another group that is not shown opens nothing.
        if (_tweakGroups.All(g => g.Key != key) && Optimizer.Core.Tweaks.TweakSections.Contains(key)) key = TweakSections[SectionIndex(key)].Key;
        if (_tweakGroups.FirstOrDefault(g => g.Key == key) is not { } group) return null;
        if (!group.IsExpanded) ToggleTweakGroup(group);
        return key;
    }

    // ---- links to a tweak or a group ----

    /// <summary>Opens a tweak in the details pane on the Tweaks page, as the search does.</summary>
    [RelayCommand]
    private void ShowTweak(string? tweakId) => RevealTweak(tweakId);

    /// <summary>
    /// Goes to a tweak and opens it in the details pane (the search, Details on the Overview). The filters that could hide it
    /// are cleared first: the check boxes, the impact filter (a tweak that works against the profile has no rating), the
    /// narrow views and the search, and a tweak that does not apply here gets the view that lists it. The list stays whole
    /// and scrolls to the row in its group: with the tweak's name left in the search it looked as if there was nothing else.
    /// A risky one that is left out of the list still opens in the pane, so the click is never lost. In the simple view a
    /// tweak of a set opens there, any other one in the table.
    /// </summary>
    private void RevealTweak(string? tweakId)
    {
        if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == tweakId) is not { } p) return;
        if (IsDnsServer(p.Tweak))
        {
            // DNS servers are chosen on Tools, not listed on the Tweaks page.
            ToolsTab = ToolsViewModel.TabNetwork;
            CurrentPage = Page.Tools;
            return;
        }
        if (!FullView && ShowsInSets(p))
        {
            // The table behind the sets lists everything again: the row for the details is found there.
            ShowTweaksUnfiltered(TweakView.All, "");
            WantTweakTable(false);
        }
        else
        {
            if (BelongsHere(p)) ShowTweaksUnfiltered(TweakView.All, "");
            else ShowNotForThisPc();
            WantTweakTable(!FullView);
        }
        CurrentPage = Page.Tweaks;
        var row = Tweaks.FirstOrDefault(t => t.Tweak.Id == p.Tweak.Id);
        SelectedItem = row ?? PaneRow(p);
        if (row is null || !ShowsTweakTable) return;
        if (TweaksGrouped && _tweakGroups.FirstOrDefault(g => g.Items.Contains(row)) is { IsExpanded: false } closed) ToggleTweakGroup(closed);
        TweakWanted?.Invoke(this, row);
    }

    /// <summary>The search or another page leads to a tweak: its row comes into view, beside its details.</summary>
    public event EventHandler<TweakItemViewModel>? TweakWanted;

    /// <summary>
    /// Goes to a group and opens it (ignored recommendations, Network). The search, the filters, the narrow views and the order
    /// by a column could hide the group, so they are cleared first. For a group that is not shown the result bar says so.
    /// </summary>
    private void RevealTweakGroup(string group)
    {
        ShowTweaksUnfiltered(TweakView.All, "");
        WantTweakTable(!FullView);
        CurrentPage = Page.Tweaks;
        if (OpenTweakGroup(group) is { } shown) TweakGroupWanted?.Invoke(this, shown);
        // Without a scan the page is empty and says so.
        else if (Profile is not null) ShowResult(Loc.Instance.Format("Tweaks_GroupNotListed", GroupTitle(group)));
    }

    /// <summary>The search, a symptom or another page leads to a group: its key. It comes into view and takes the focus.</summary>
    public event EventHandler<string>? TweakGroupWanted;
}
