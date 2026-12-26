using Optimizer.App.Services;
using Optimizer.Core.Profiles;

namespace Optimizer.App.ViewModels;

/// <summary>What the Tweaks page lists: one choice instead of three switches that overlapped.</summary>
public enum TweakView
{
    /// <summary>What the active profile rates (the default).</summary>
    Profile,

    /// <summary>Only what is recommended for this PC.</summary>
    Recommended,

    /// <summary>Only what this app changed (it has the original values).</summary>
    Changed,

    /// <summary>What is not as Windows ships it, whoever changed it, whatever the profile.</summary>
    DifferentFromDefault,

    /// <summary>What was already set before this app changed anything, and is not simply how Windows ships it.</summary>
    SetOutside,

    /// <summary>Everything that applies to this PC, whatever the profile.</summary>
    Applicable,

    /// <summary>Everything, also what does not apply to this PC.</summary>
    Everything,
}

/// <summary>
/// The filters a view of the Tweaks page stands for. Only the Everything view lists what does not apply to this PC, and
/// no view reads or writes the filter of the Overview.
/// </summary>
internal readonly record struct TweakViewFlags(bool OnlyRecommended, bool OnlyChanged, bool OnlyProfile, bool ShowAll, bool OnlyDifferent = false, bool OnlyOutside = false)
{
    public static TweakViewFlags For(TweakView view) =>
        new(view == TweakView.Recommended, view == TweakView.Changed, view == TweakView.Profile, view == TweakView.Everything,
            view == TweakView.DifferentFromDefault, view == TweakView.SetOutside);

    /// <summary>The view the filters show; a narrower filter wins over a wider one.</summary>
    public TweakView View => OnlyRecommended ? TweakView.Recommended
        : OnlyChanged ? TweakView.Changed
        : OnlyDifferent ? TweakView.DifferentFromDefault
        : OnlyOutside ? TweakView.SetOutside
        : OnlyProfile ? TweakView.Profile
        : ShowAll ? TweakView.Everything
        : TweakView.Applicable;
}

public sealed record TweakViewOption(TweakView View, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;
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

    /// <summary>Only tweaks this app changed (the Changed view).</summary>
    private bool _onlyChanged;

    /// <summary>The views of what is not as Windows ships it, and of what was set outside this app.</summary>
    private bool _onlyDifferent, _onlyOutside;

    /// <summary>
    /// The Everything view: tweaks that do not apply to this PC are listed too. A setting of the Tweaks page only; "Show
    /// passed checks" on the Overview is another one, so neither switch changes the other page's list.
    /// </summary>
    private bool _tweaksShowAll;

    /// <summary>The active profile rates every tweak for games: the page then lists what can help in games first.</summary>
    private bool InGamingProfile => _state.Usage is { UsesCatalog: true, Goal: "gaming" };

    /// <summary>The view offers "Set back to Windows default" for several rows at once.</summary>
    private bool PicksDefaults => _onlyDifferent || _onlyOutside;

    /// <summary>What the two views of settings that are not Tunero's leave out, said under the counts; null in the other views.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private string? _tweakViewNote;

    /// <summary>"Show matches outside the filters (2)": what the search finds that the view or a filter hides; null without a search or such a match.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private string? _hiddenTweakMatches;

    /// <summary>The narrowest view that lists the hidden matches.</summary>
    private TweakView _hiddenMatchesView;

    /// <summary>
    /// The page opens with the tweaks of the profile, so a search in it can find nothing although the tweak exists. What does
    /// not apply to this PC counts only when nothing else matches; an Expert change has its own line (Tweaks_ExpertHidden).
    /// </summary>
    private void FindHiddenMatches(string query, HashSet<string> shown, Func<ProfiledTweak, bool> matches)
    {
        var hidden = query.Length == 0 ? [] : _state.Profiled.Where(p => !shown.Contains(p.Tweak.Id) && !HiddenAsExpert(p, ExpertMode)
            && !p.Tweak.Id.StartsWith("network.dns.", StringComparison.Ordinal) && matches(p)).ToList();
        var here = hidden.Count(p => IsOfThisPc(p) || OnlyInWindowsSettings(p));
        _hiddenMatchesView = here > 0 && !_tweaksShowAll ? TweakView.Applicable : TweakView.Everything;
        var count = here > 0 ? here : hidden.Count;
        HiddenTweakMatches = count > 0 ? Loc.Instance.Format("List_HiddenMatches", count) : null;
    }

    /// <summary>The same search in every tweak: the check boxes and the impact filter go, and the view widens as far as it needs to.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ShowHiddenTweakMatches()
    {
        if (HiddenTweakMatches is null) return;
        var view = _hiddenMatchesView;
        _changingFilters = true;
        foreach (var f in TweakFilters) f.IsOn = false;
        _changingFilters = false;
        _tweakImpactMin = 0;
        OnPropertyChanged(nameof(TweakImpactMin));
        if (view != TweakViewMode)
        {
            TweakViewMode = view;
            return;
        }
        RefillTweaks();
        AnnounceTweakCount();
    }

    /// <summary>The choices in the current language (built again after a language switch; the combo box binds the value).</summary>
    public IReadOnlyList<TweakViewOption> TweakViewOptions =>
    [
        // A profile that rates the whole catalog lists nearly all of it: "relevant" promised a selection.
        new(TweakView.Profile, Loc.Instance[InGamingProfile ? "TweakView_ProfileGaming" : "TweakView_Profile"]),
        new(TweakView.Recommended, Loc.Instance["TweakView_Recommended"]),
        new(TweakView.Changed, Loc.Instance["TweakView_Changed"]),
        new(TweakView.DifferentFromDefault, Loc.Instance["TweakView_Different"]),
        new(TweakView.SetOutside, Loc.Instance["TweakView_Outside"]),
        new(TweakView.Applicable, Loc.Instance["TweakView_Applicable"]),
        new(TweakView.Everything, Loc.Instance["TweakView_Everything"]),
    ];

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

    /// <summary>
    /// The view as the filters behind it: Recommended and Profile stay properties only as those filters (the Overview and
    /// the search set this view, and only the --perf run sets <see cref="OnlyRecommended"/> directly), so the choice is
    /// read from and written to them.
    /// </summary>
    public TweakView TweakViewMode
    {
        get => new TweakViewFlags(OnlyRecommended, _onlyChanged, OnlyProfile, _tweaksShowAll, _onlyDifferent, _onlyOutside).View;
        set
        {
            if (value == TweakViewMode) return;
            var flags = TweakViewFlags.For(value);
            // The fields directly, then one refill: each property would rebuild the list on its own.
#pragma warning disable MVVMTK0034
            _onlyRecommended = flags.OnlyRecommended;
            _onlyProfile = flags.OnlyProfile;
#pragma warning restore MVVMTK0034
            _onlyChanged = flags.OnlyChanged;
            _tweaksShowAll = flags.ShowAll;
            _onlyDifferent = flags.OnlyDifferent;
            _onlyOutside = flags.OnlyOutside;
            OnPropertyChanged(nameof(OnlyRecommended));
            OnPropertyChanged(nameof(OnlyProfile));
            OnPropertyChanged();
            RefillTweaks();
            AnnounceTweakCount();
            // The Overview's link counts the ignored recommendations of the view it opens.
            UpdateIgnoredTweaksText();
        }
    }
}
