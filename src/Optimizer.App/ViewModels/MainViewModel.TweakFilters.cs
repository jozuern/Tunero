using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>One check box of the Tweaks page's filters: a state, or a tag of the rows.</summary>
public sealed partial class TweakFilterOption(string key, bool isState, Action changed) : ObservableObject
{
    public string Key { get; } = key;

    /// <summary>A state (applied, already set) or a tag (sign-out, can affect audio).</summary>
    public bool IsState { get; } = isState;

    /// <summary>The words without the count, for the line that names the filters in use.</summary>
    public string Name { get; private set; } = "";

    /// <summary>"After a restart (12)": how many tweaks of the view have it.</summary>
    [ObservableProperty] private string _text = "";

    /// <summary>Hidden while no tweak of the view has it, unless it is ticked.</summary>
    [ObservableProperty] private bool _isShown;

    [ObservableProperty] private bool _isOn;

    partial void OnIsOnChanged(bool value) => changed();

    internal void Show(string name, int count)
    {
        Name = name;
        Text = $"{name} ({count})";
        IsShown = count > 0 || IsOn;
    }

    public override string ToString() => Text;
}

/// <summary>Whether the ticked tags are the only ones listed or the ones left out.</summary>
public sealed record TweakTagMode(bool Hides, string Text)
{
    public override string ToString() => Text;
}

/// <summary>
/// The filters behind the Filter button of the Tweaks page. Kept while the window is open, like the view and the search, and
/// not saved: a filter forgotten last week would hide tweaks today.
/// </summary>
public sealed partial class MainViewModel
{
    internal static readonly string[] StateFilters = ["notApplied", "byApp", "gone", "outside", "partly"];
    internal static readonly string[] TagFilters = ["restart", "signOut", "preview", "undocumented", "moderate", "capture", "audio", "overlay", "usb"];

    private IReadOnlyList<TweakFilterOption>? _tweakFilters;

    /// <summary>True while several boxes change at once (Clear filters): one refill follows.</summary>
    private bool _changingFilters;

    private IReadOnlyList<TweakFilterOption> TweakFilters => _tweakFilters ??=
        [.. StateFilters.Select(k => new TweakFilterOption(k, true, TweakFiltersChanged)), .. TagFilters.Select(k => new TweakFilterOption(k, false, TweakFiltersChanged))];

    public IReadOnlyList<TweakFilterOption> TweakStateFilters => field ??= TweakFilters.Where(f => f.IsState).ToList();

    public IReadOnlyList<TweakFilterOption> TweakTagFilters => field ??= TweakFilters.Where(f => !f.IsState).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TweakFilterName))]
    private bool _tweakFiltersOpen;

    public IReadOnlyList<TweakTagMode> TweakTagModes => [new(false, Loc.Instance["TweakFilter_Only"]), new(true, Loc.Instance["TweakFilter_Hide"])];

    /// <summary>Tweaks with a ticked tag are left out instead of being the only ones listed.</summary>
    public bool TweakTagsHide
    {
        get => _tweakTagsHide;
        set
        {
            if (value == _tweakTagsHide) return;
            _tweakTagsHide = value;
            OnPropertyChanged();
            if (TweakTagFilters.Any(f => f.IsOn)) TweakFiltersChanged();
        }
    }

    private bool _tweakTagsHide;

    public bool HasTweakFilters => TweakFilters.Any(f => f.IsOn);

    /// <summary>"Filter", or "Filter (2)" with the number of ticked boxes.</summary>
    public string TweakFilterText => TweakFilters.Count(f => f.IsOn) is > 0 and var n ? Loc.Instance.Format("TweakFilter_ButtonCount", n) : Loc.Instance["TweakFilter_Button"];

    /// <summary>What a screen reader says for the button: a picture of a filter does not say whether the filters are shown.</summary>
    public string TweakFilterName => $"{TweakFilterText}, {Loc.Instance[TweakFiltersOpen ? "TweakFilter_Open" : "TweakFilter_Closed"]}";

    /// <summary>"Listed: Not applied. Left out: After a restart", also while the filters are closed; null without a filter.</summary>
    public string? TweakFiltersActive
    {
        get
        {
            string Names(IEnumerable<TweakFilterOption> options) => string.Join(", ", options.Where(f => f.IsOn).Select(f => f.Name));
            var (states, tags) = (Names(TweakStateFilters), Names(TweakTagFilters));
            var only = string.Join("; ", new[] { states, _tweakTagsHide ? "" : tags }.Where(x => x.Length > 0));
            var parts = new[]
            {
                only.Length > 0 ? Loc.Instance.Format("TweakFilter_ActiveOnly", only) : "",
                _tweakTagsHide && tags.Length > 0 ? Loc.Instance.Format("TweakFilter_ActiveHide", tags) : "",
            }.Where(x => x.Length > 0).ToList();
            return parts.Count == 0 ? null : string.Join(". ", parts);
        }
    }

    [RelayCommand]
    private void ToggleTweakFilters() => TweakFiltersOpen = !TweakFiltersOpen;

    [RelayCommand]
    private void ClearTweakFilters()
    {
        if (!HasTweakFilters) return;
        _changingFilters = true;
        foreach (var f in TweakFilters) f.IsOn = false;
        _changingFilters = false;
        TweakFiltersChanged();
    }

    private void TweakFiltersChanged()
    {
        if (_changingFilters) return;
        RefillTweaks();
        AnnounceTweakCount();
    }

    /// <summary>Several ticked states list tweaks with any of them; so do several tags, and hidden tags leave out a tweak with any of them.</summary>
    internal static bool PassesFilters(ProfiledTweak p, IReadOnlyCollection<string> states, IReadOnlyCollection<string> tags, bool hideTags) =>
        (states.Count == 0 || states.Any(k => HasFilter(p, k)))
        && (tags.Count == 0 || tags.Any(k => HasFilter(p, k)) != hideTags);

    /// <summary>Whether a tweak has what the check box <paramref name="key"/> stands for.</summary>
    internal static bool HasFilter(ProfiledTweak p, string key)
    {
        var (s, t) = (p.Status, p.Tweak);
        return key switch
        {
            "notApplied" => s.State == TweakState.NotApplied,
            "byApp" => s.HasBackup,
            "gone" => s.State == TweakState.RevertedByWindows,
            "outside" => IsSetOutside(s) && s.State != TweakState.Partial,
            "partly" => s.State == TweakState.Partial,
            "restart" => t.Restart,
            "signOut" => t.SignOut,
            "preview" => t.Preview,
            "undocumented" => t.Undocumented,
            "moderate" => t.EffectiveRisk != Risk.Safe,
            "capture" => t.Touches.Contains(Touched.Capture),
            "audio" => t.Touches.Contains(Touched.Audio),
            "overlay" => t.Touches.Contains(Touched.Overlay),
            "usb" => t.Touches.Contains(Touched.Usb),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "no such filter"),
        };
    }

    /// <summary>In effect without a change of this app, and this app could change it (a policy's setting is not its to change).</summary>
    internal static bool IsSetOutside(TweakStatus s) =>
        s is { IsOn: true, HasBackup: false } && s.State is not (TweakState.NotApplicable or TweakState.Unsupported or TweakState.EnforcedByPolicy);

    private static string FilterName(string key, string lang) => key switch
    {
        "notApplied" => Loc.Instance["Tweak_SwitchOff"],
        "byApp" => Loc.Instance["TweakView_Changed"],
        "gone" => Labels.Current.Get(lang, "state.RevertedByWindows"),
        "outside" => Loc.Instance["Tweak_AlreadyOnShort"],
        "partly" => Labels.Current.Get(lang, "state.Partial"),
        "restart" => Labels.Current.Get(lang, "badge.restart"),
        "signOut" => Labels.Current.Get(lang, "badge.signOut"),
        "preview" => Labels.Current.Get(lang, "badge.preview"),
        "undocumented" => Labels.Current.Get(lang, "badge.undocumented"),
        "moderate" => Loc.Instance["TweakFilter_Risk"],
        "capture" => Labels.Current.Get(lang, "touches.Capture"),
        "audio" => Labels.Current.Get(lang, "touches.Audio"),
        "overlay" => Labels.Current.Get(lang, "touches.Overlay"),
        _ => Labels.Current.Get(lang, "touches.Usb"),
    };

    /// <summary>The counts and words of the check boxes, for the tweaks the view, the search and the impact filter leave.</summary>
    private void UpdateTweakFilters(IReadOnlyCollection<ProfiledTweak> listed, string lang)
    {
        foreach (var f in TweakFilters) f.Show(FilterName(f.Key, lang), listed.Count(p => HasFilter(p, f.Key)));
        OnPropertyChanged(nameof(HasTweakFilters));
        OnPropertyChanged(nameof(TweakFilterText));
        OnPropertyChanged(nameof(TweakFilterName));
        OnPropertyChanged(nameof(TweakFiltersActive));
    }
}
