using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>What the list of tweaks shows: the chips over it, in this order.</summary>
public enum TweakView
{
    /// <summary>Everything that applies to this PC, and what only Windows Settings can change here.</summary>
    All,

    /// <summary>What is recommended for this PC.</summary>
    Recommended,

    /// <summary>What could still be applied: off, only partly in place, or no longer in place.</summary>
    NotSet,

    /// <summary>What this app changed (it has the original values).</summary>
    Changed,

    /// <summary>What is not as Windows ships it, whoever changed it.</summary>
    DifferentFromDefault,

    /// <summary>The rest: what does not apply to this PC.</summary>
    NotForThisPc,
}

/// <summary>The impact filter: tweaks rated at least <paramref name="Min"/> of 5 for the profile's goal (0 = all).</summary>
public sealed record TweakImpactOption(int Min, string Text)
{
    public override string ToString() => Text;
}

public sealed partial class MainViewModel
{
    /// <summary>"Profile: Gaming (change on the overview)": the profile is set in one place.</summary>
    public string TweaksProfileLink => Loc.Instance.Format("Tweaks_ProfileLink", ProfileName(_state.Usage));

    /// <summary>The active profile rates every tweak for games: the page then lists what can help in games first.</summary>
    private bool InGamingProfile => _state.Usage is { UsesCatalog: true, Goal: "gaming" };

    /// <summary>The head of the impact column: in a gaming profile the number is about games alone, and says so.</summary>
    public string TweakImpactHead => Loc.Instance[InGamingProfile ? "Tweaks_HeadImpactGames" : "Tweaks_HeadImpact"];

    /// <summary>The views as chips over the list, each with how many tweaks it leaves with the search and the filters in use.</summary>
    public ChipRow TweakChips => field ??= new ChipRow(Enum.GetNames<TweakView>(), OnTweakViewChosen);

    public TweakView TweakViewMode
    {
        get => Enum.Parse<TweakView>(TweakChips.Key);
        set => TweakChips.Key = value.ToString();
    }

    private void OnTweakViewChosen()
    {
        OnPropertyChanged(nameof(TweakViewMode));
        RefillTweaks();
        AnnounceTweakCount();
    }

    /// <summary>
    /// Whether a view lists a tweak. <paramref name="here"/>: it belongs to this PC (<see cref="BelongsHere"/>), so each tweak
    /// is in exactly one of "All" and "Not for this PC".
    /// </summary>
    internal static bool IsInView(TweakView view, ProfiledTweak p, bool here) => view switch
    {
        TweakView.NotForThisPc => !here,
        _ when !here => false,
        TweakView.Recommended => p.Recommended,
        TweakView.NotSet => IsNotSet(p.Status),
        TweakView.Changed => p.Status.HasBackup,
        TweakView.DifferentFromDefault => p.Status.DiffersFromDefault == true,
        _ => true,
    };

    /// <summary>Not or only partly in effect, and this app could apply it: with the ones that are set, as many as a group's heading counts.</summary>
    private static bool IsNotSet(TweakStatus s) => s.State is TweakState.NotApplied or TweakState.RevertedByWindows or TweakState.Partial;

    private static string TweakViewName(TweakView view) => Loc.Instance[$"TweakView_{view}"];

    /// <summary>What the view of settings that differ from Windows' own leaves out, said over the list; null in the other views.</summary>
    [ObservableProperty] private string? _tweakViewNote;

    /// <summary>"Show matches outside the filters (2)": what the search finds that the view or a filter hides; null without a search or such a match.</summary>
    [ObservableProperty] private string? _hiddenTweakMatches;

    /// <summary>The view that lists the hidden matches.</summary>
    private TweakView _hiddenMatchesView;

    /// <summary>
    /// A search can find nothing in a narrow view although the tweak exists. What does not apply to this PC counts only when
    /// nothing else matches; a risky change has its own line (Tweaks_ExpertHidden).
    /// </summary>
    /// <param name="matching">Every tweak the search finds, with whether it belongs to this PC.</param>
    private void FindHiddenMatches(bool searching, HashSet<string> shown, IEnumerable<(ProfiledTweak Tweak, bool Here)> matching)
    {
        var hidden = searching ? matching.Where(m => !shown.Contains(m.Tweak.Tweak.Id)).ToList() : [];
        var here = hidden.Count(m => m.Here);
        _hiddenMatchesView = here > 0 ? TweakView.All : TweakView.NotForThisPc;
        var count = here > 0 ? here : hidden.Count;
        HiddenTweakMatches = count > 0 ? Loc.Instance.Format("List_HiddenMatches", count) : null;
    }

    /// <summary>
    /// The same search in every tweak: the check boxes and the impact filter go, and the view widens as far as it needs to.
    /// For this search only (<see cref="TakeBackWidening"/>).
    /// </summary>
    [RelayCommand]
    private void ShowHiddenTweakMatches()
    {
        if (HiddenTweakMatches is null) return;
        var before = WidenedFrom(TweakSearch, _hiddenMatchesView);
        ShowTweaksUnfiltered(_hiddenMatchesView);
        _widening = before;
        AnnounceTweakCount();
    }

    /// <summary>What "Show matches outside the filters" took away, and for which search; without a search it was the way to one tweak.</summary>
    private sealed record Widening(string? Search, TweakView To, TweakView View, int ImpactMin, IReadOnlyList<TweakFilterOption> Filters, TweakSet? Only);

    private Widening? _widening;

    private Widening WidenedFrom(string? search, TweakView to) => new(search, to, TweakViewMode, TweakImpactMin, TweakFilters.Where(f => f.IsOn).ToList(), _onlySet);

    /// <summary>The way to a tweak that is not for this PC, in the view that lists it. That view ends with the next search or when the page is opened from the navigation.</summary>
    private void ShowNotForThisPc()
    {
        // From one such tweak to the next: what was chosen before the first one counts.
        var before = _widening is { Search: null } first && TweakViewMode == first.To ? first : WidenedFrom(null, TweakView.NotForThisPc);
        ShowTweaksUnfiltered(TweakView.NotForThisPc, "");
        _widening = before;
    }

    /// <summary>The page is opened from the navigation: the view of a way to one tweak is over.</summary>
    private void LeaveNotForThisPc()
    {
        if (_widening is not { Search: null }) return;
        TakeBackWidening("");
        RefillTweaks();
    }

    /// <summary>
    /// Another search starts from the view and the filters chosen before: left at "Not for this PC", the next one found
    /// nothing, and nobody had chosen that view. Not when something else was chosen since, nor while somebody types on.
    /// </summary>
    private void TakeBackWidening(string search)
    {
        if (_widening is not { } before || before.Search is { } same && search.StartsWith(same, StringComparison.CurrentCultureIgnoreCase)) return;
        _widening = null;
        if (TweakViewMode != before.To || HasTweakFilters) return;
        _filling = true;
        try
        {
            _onlySet = before.Only;
            foreach (var f in before.Filters) f.IsOn = true;
            TweakImpactMin = before.ImpactMin;
            TweakViewMode = before.View;
        }
        finally
        {
            _filling = false;
        }
    }

    /// <summary>A view without the check boxes, the impact filter and a set (but <paramref name="only"/>), filled once; the search stays.</summary>
    private void ShowTweaksUnfiltered(TweakView view, string? search = null, TweakSet? only = null)
    {
        _filling = true;
        _widening = null;
        try
        {
            _onlySet = only;
            foreach (var f in TweakFilters) f.IsOn = false;
            TweakImpactMin = 0;
            TweakViewMode = view;
            if (search is not null) TweakSearch = search;
        }
        finally
        {
            _filling = false;
        }
        RefillTweaks();
    }

    /// <summary>Several filters change at once: the list is filled once, after the last one.</summary>
    private bool _filling;

    /// <summary>"Any impact", "Impact 1 or more" up to "Impact 5": the rating the row's mark shows (the active profile's).</summary>
    public IReadOnlyList<TweakImpactOption> TweakImpactOptions { get; private set; } = ImpactOptions(null, 0);

    /// <summary>
    /// The impact filter's levels with how many tweaks of the view (search and view, not the impact filter) reach them:
    /// "Impact 1 or more (13)". Levels no tweak reaches are left out, except the chosen one: in the Gaming profile 3 to 5
    /// were always empty and read as a broken filter. Without counts (before the first scan) every level is offered.
    /// </summary>
    internal static IReadOnlyList<TweakImpactOption> ImpactOptions(IReadOnlyList<int>? impacts, int chosen)
    {
        int Count(int n) => impacts?.Count(i => n == 5 ? i >= 5 : i >= n) ?? -1;
        string Text(int n, int count)
        {
            var text = n == 5 ? Loc.Instance["TweakImpact_Five"] : Loc.Instance.Format("TweakImpact_AtLeast", n);
            return count < 0 ? text : $"{text} ({count})";
        }
        return
        [
            new(0, Loc.Instance["TweakImpact_Any"]),
            .. Enumerable.Range(1, 5).Select(n => (n, count: Count(n))).Where(x => x.count != 0 || x.n == chosen).Select(x => new TweakImpactOption(x.n, Text(x.n, x.count))),
        ];
    }

    private void UpdateImpactOptions(IReadOnlyList<int> impacts)
    {
        var options = ImpactOptions(impacts, _tweakImpactMin);
        if (options.Select(o => o.Text).SequenceEqual(TweakImpactOptions.Select(o => o.Text))) return;
        TweakImpactOptions = options;
        OnPropertyChanged(nameof(TweakImpactOptions));
        // The new list's item for the chosen level: the box shows it again.
        OnPropertyChanged(nameof(TweakImpactMin));
    }

    /// <summary>Only tweaks with at least this impact for the profile (0 = all). Not saved, like the view and the search.</summary>
    public int TweakImpactMin
    {
        get => _tweakImpactMin;
        set
        {
            value = Math.Clamp(value, 0, 5);
            if (value == _tweakImpactMin) return;
            _tweakImpactMin = value;
            OnPropertyChanged();
            RefillTweaks();
            AnnounceTweakCount();
        }
    }

    private int _tweakImpactMin;
}
