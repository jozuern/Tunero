using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Media;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The presets of the install media page (mediapresets.json): one pick sets the Remove apps ticks and the profile card,
/// and nothing else. The picker shows the preset the choices match, or Custom once they match none.
/// </summary>
public sealed partial class InstallMediaViewModel
{
    public const string CustomPreset = "custom";

    private static IReadOnlyList<MediaPreset> PresetData => CatalogData.Current.MediaPresets.Presets;

    /// <summary>The presets in the app language, then Custom (shown when the choices match no preset; picking it changes nothing).</summary>
    public IReadOnlyList<FilterOption> Presets { get; private set; } = [];

    private void BuildPresets()
    {
        Presets = PresetData.Select(p => new FilterOption(p.Id, Loc.Instance[$"Media_Preset_{p.Id}"]))
            .Append(new FilterOption(CustomPreset, Loc.Instance["Media_Preset_custom"])).ToList();
        OnPropertyChanged(nameof(Presets));
        NotifyPreset();
    }

    /// <summary>The preset picked last, while the choices still match it (two presets can set the same, as without Teams in the list).</summary>
    private string? _pickedPreset;

    /// <summary>
    /// The picked preset while the choices match it, else the first one they match, else Custom. Setting a preset applies
    /// it; setting Custom changes nothing.
    /// </summary>
    public FilterOption? Preset
    {
        get
        {
            var id = (PresetData.FirstOrDefault(p => p.Id == _pickedPreset) is { } picked && Matches(picked) ? picked : PresetData.FirstOrDefault(Matches))?.Id
                     ?? CustomPreset;
            return Presets.FirstOrDefault(o => o.Key == id);
        }
        set
        {
            if (value is not null && value.Key != CustomPreset) ApplyPreset(value.Key);
            NotifyPreset();
        }
    }

    /// <summary>
    /// What the shown preset does beyond its ticks, or null. A preset without a profile of its own (Standard) takes this
    /// PC's, and its note says which; while no profile can go on the media it sets none and has no note.
    /// </summary>
    public string? PresetNote
    {
        get
        {
            if (PresetData.FirstOrDefault(p => p.Id == Preset?.Key) is not { } preset) return null;
            // Loc gives the key back for a key the strings lack: a preset without a note.
            var key = $"Media_PresetNote_{preset.Id}";
            if (Loc.Instance[key] == key) return null;
            if (preset.Profile is not null) return Loc.Instance[key];
            return CanApplyProfile && Profile is { } profile ? Loc.Instance.Format(key, profile.Text) : null;
        }
    }

    /// <summary>Reset choices: no preset counts as picked.</summary>
    private void ForgetPickedPreset() => _pickedPreset = null;

    private void NotifyPreset()
    {
        OnPropertyChanged(nameof(Preset));
        OnPropertyChanged(nameof(PresetNote));
    }

    /// <summary>
    /// Ticks the preset's apps (also those the current source does not list, so a later switch keeps them) and turns the
    /// profile card on with its profile while the profile can go on the media.
    /// </summary>
    internal void ApplyPreset(string id)
    {
        if (PresetData.FirstOrDefault(p => p.Id == id) is not { } preset) return;
        _pickedPreset = id;
        RemoveApps = true;
        foreach (var app in MediaChoices.OfferedApps(CatalogData.Current.Appx)) _ticks[app.Name] = preset.Ticks(app);
        foreach (var row in AppRows) row.IsChecked = preset.Ticks(row.Entry);
        if (CanApplyProfile)
        {
            ApplyProfile = true;
            Profile = Pick(Profiles, PresetProfile(preset)) ?? Profile;
        }
    }

    /// <summary>The preset's profile, or this PC's for a preset without one.</summary>
    private string PresetProfile(MediaPreset preset) => preset.Profile ?? _system.ProfileId();

    /// <summary>
    /// Whether the choices are what the preset sets: Remove apps on, every listed app ticked as the preset ticks it, and,
    /// while the profile can go on the media, the profile card on with the preset's profile.
    /// </summary>
    private bool Matches(MediaPreset preset) =>
        RemoveApps
        && AppRows.All(r => r.IsChecked == preset.Ticks(r.Entry))
        && (!CanApplyProfile || ApplyProfile && Profile?.Key == PresetProfile(preset));
}
