using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Setups;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>From the ticked rows of the table to a setup and back: "Save as setup" in the bar, and the content of a setup as ticks.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Windows tweaks, Setups; its list is also the menu beside the table's filter.</summary>
    public SetupsViewModel Setups { get; }

    /// <summary>The setup whose content the ticks are; null once none is left (<see cref="UpdatePicks"/>).</summary>
    private Setup? _editedSetup;

    /// <summary>The bar under the table offers "Save as setup": in the full view, and wherever the ticks are the content of a setup that is being changed.</summary>
    public bool CanSavePicks => FullView || _editedSetup is not null;

    /// <summary>What of it has no row to tick here (another edition of Windows, risky while that is off): saving keeps it.</summary>
    private IReadOnlyList<SetupChange> _editedKept = [];

    /// <summary>The ticked rows as a setup, each with the number it has here, or the one the edited setup gives it.</summary>
    [RelayCommand]
    private async Task SavePickedAsSetupAsync()
    {
        var setup = PickedSetup();
        if (setup.Changes.Count == 0) return;
        var name = _editedSetup?.Name;
        // A suggestion that was changed becomes one of the user's own under its name.
        var own = name is not null && Setups.Own.Any(r => Setup.SameName(r.Name, name));
        if (!await Setups.SaveAsync(setup, name ?? Loc.Instance["Setups_NewName"], own ? name : null)) return;
        ClearTweakPicks();
    }

    internal Setup PickedSetup()
    {
        var picked = Setup.Of(_editedSetup?.Name ?? "", _picks.Keys.Select(id => _state.Profiled.FirstOrDefault(p => p.Tweak.Id == id)?.Status).OfType<TweakStatus>());
        if (_editedSetup is not { } edited) return picked;
        return picked with { Changes = [.. picked.Changes.Select(c => edited.Changes.FirstOrDefault(e => e.TweakId == c.TweakId) ?? c), .. _editedKept] };
    }

    /// <summary>Opens the table with the tweaks of a setup ticked, and nothing else.</summary>
    internal void EditSetup(Setup setup)
    {
        OpenTweakTable();
        ClearTweakPicks();
        ShowTweaksUnfiltered(TweakView.All, "");
        var ids = setup.Changes.Select(c => c.TweakId).ToHashSet(StringComparer.Ordinal);
        AddPicks(_tweakGroups.SelectMany(g => g.Items).Where(r => ids.Contains(r.Tweak.Id)));
        _editedSetup = setup;
        _editedKept = setup.Changes.Where(c => !_picks.ContainsKey(c.TweakId)).ToList();
        OnPropertyChanged(nameof(CanSavePicks));
        ShowResult(Loc.Instance.Format(_editedKept.Count > 0 ? "Setups_EditingKept" : "Setups_Editing", setup.Name, _editedKept.Count));
    }
}
