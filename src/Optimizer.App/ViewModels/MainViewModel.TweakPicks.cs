using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The ticked rows of the list and the bar under it: one confirmation for all that can be applied together (the batch of Apply
/// recommended), one for all changes of this app to undo, one to set the ticked settings back to how Windows ships them. Any
/// row this app can write can be ticked, also one that is set already: a script or a setup takes that one too. Ticks are kept
/// by tweak id, so a search, a filter or the rebuild after a scan keeps them; a run clears the ones it handled.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly Dictionary<string, TweakItemViewModel> _picks = new(StringComparer.Ordinal);

    [ObservableProperty] private int _pickedOnCount;
    [ObservableProperty] private int _pickedUndoCount;
    [ObservableProperty] private int _pickedDefaultCount;

    public bool HasPicks => _picks.Count > 0;

    /// <summary>"Selected: 3", and how many of them a search or a filter hides: they stay ticked and are applied too.</summary>
    public string TweaksPickedText => _picks.Count - Tweaks.Count(t => t.IsPicked) is > 0 and var hidden
        ? Loc.Instance.Format("Tweaks_PickedHidden", _picks.Count, hidden)
        : Loc.Instance.Format("Tweaks_Picked", _picks.Count);

    public string TurnOnPickedText => Loc.Instance.Format("Tweaks_PickedTurnOn", PickedOnCount);

    public string SetBackPickedText => Loc.Instance.Format("Tweaks_PickedDefault", PickedDefaultCount);

    public string UndoPickedText => Loc.Instance.Format("Tweaks_PickedUndo", PickedUndoCount);

    /// <summary>
    /// Why Apply counts fewer than are ticked: some need their own confirmation, some are set already, some cannot be applied
    /// here (a script for another PC takes them); null when each has something to do.
    /// </summary>
    public string? PickedNote
    {
        get
        {
            var alone = _picks.Values.Count(r => r.Pick.HasFlag(PickKind.Alone));
            var set = _picks.Values.Count(r => r.Pick == PickKind.None && r.IsOn);
            var blocked = _picks.Values.Count(r => r.Pick == PickKind.None && !r.IsOn);
            var parts = new[]
            {
                alone > 0 ? Loc.Instance.Format("Tweaks_PickedAlone", alone) : null,
                set > 0 ? Loc.Instance.Format("Tweaks_PickedSet", set) : null,
                blocked > 0 ? Loc.Instance.Format("Tweaks_PickedBlocked", blocked) : null,
            };
            return parts.OfType<string>().ToList() is { Count: > 0 } said ? string.Join(" ", said) : null;
        }
    }

    /// <summary>Several rows get or lose their tick: the bar and the headings follow once, after the last one.</summary>
    private bool _picking;

    /// <summary>A row takes its tick back; one that can no longer be ticked loses it.</summary>
    private void TakePick(TweakItemViewModel row)
    {
        var id = row.Tweak.Id;
        if (_picks.ContainsKey(id))
        {
            if (row.CanPick) _picks[id] = row;
            else _picks.Remove(id);
        }
        row.PickChanged = null;
        row.IsPicked = _picks.ContainsKey(id);
        row.PickChanged = OnRowPicked;
    }

    /// <summary>The ticked rows the list does not show right now: after a scan they too are what the PC says now, or gone.</summary>
    private void RefreshPicks()
    {
        if (_picks.Count == 0) return;
        var inPlan = PlanTweakIds();
        foreach (var id in _picks.Keys.ToList())
        {
            if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == id) is { } p && !HiddenAsExpert(p, ExpertMode)) TweakRow(p, Loc.Instance.Language, OffersIgnore(p, inPlan));
            else _picks.Remove(id);
        }
    }

    private void OnRowPicked(TweakItemViewModel row)
    {
        var id = row.Tweak.Id;
        if (!row.IsPicked)
        {
            _picks.Remove(id);
        }
        else
        {
            _picks[id] = row;
            // Alternatives that exclude each other (the power plans): ticking one drops the others, as one switch would.
            if (!_picking)
                foreach (var other in _picks.Values.Where(o => o != row && TargetOverlap.Conflict(o.Tweak, row.Tweak)).ToList()) Drop(other);
        }
        if (!_picking) UpdatePicks();
    }

    private void Drop(TweakItemViewModel row)
    {
        _picks.Remove(row.Tweak.Id);
        row.PickChanged = null;
        row.IsPicked = false;
        row.PickChanged = OnRowPicked;
    }

    private void UpdatePicks()
    {
        // However the last tick went (cleared, by hand, handled by a run): the next ticks are no edit of that setup.
        if (_picks.Count == 0) (_editedSetup, _editedKept) = (null, []);
        OnPropertyChanged(nameof(CanSavePicks));
        PickedOnCount = Picked(PickKind.TurnOn).Count;
        PickedUndoCount = Picked(PickKind.Undo).Count;
        PickedDefaultCount = Picked(PickKind.Default).Count;
        OnPropertyChanged(nameof(HasPicks));
        OnPropertyChanged(nameof(TweaksPickedText));
        OnPropertyChanged(nameof(TurnOnPickedText));
        OnPropertyChanged(nameof(UndoPickedText));
        OnPropertyChanged(nameof(SetBackPickedText));
        OnPropertyChanged(nameof(PickedNote));
        OnPropertyChanged(nameof(AllPickState));
        foreach (var group in _tweakGroups) group.PicksChanged();
    }

    /// <summary>The box in the table's head: every row the heads of the groups can tick is ticked, none is, or some are (null).</summary>
    /// <remarks>A list with nothing to tick is no list with everything ticked: the search can leave none of the ticked ones.</remarks>
    public bool? AllPickState => _picks.Count == 0 ? false : _tweakGroups.SelectMany(g => g.Pickable).ToList() is { Count: > 0 } rows && rows.All(r => r.IsPicked) ? true : null;

    /// <summary>The box in the table's head: ticks what is left, or clears everything when nothing is left to tick.</summary>
    [RelayCommand]
    private void ToggleAllPicks()
    {
        if (!AddPicks(_tweakGroups.SelectMany(g => g.Pickable))) ClearTweakPicks();
        _system.Say(TweaksPickedText);
    }

    /// <summary>
    /// Ctrl+A: every row of the list, in closed groups too, skipping alternatives to one already ticked and what the profile
    /// advises against (<see cref="TweakGroupRow.Pickable"/>): everything ticked and applied would have applied those too.
    /// </summary>
    [RelayCommand]
    private void PickAllTweaks()
    {
        AddPicks(_tweakGroups.SelectMany(g => g.Pickable));
        _system.Say(TweaksPickedText);
    }

    /// <summary>
    /// The box of a group: ticks the rest of its rows, or clears them when there is nothing left to tick (all are, or what is
    /// left are alternatives to ticked ones).
    /// </summary>
    [RelayCommand]
    private void PickTweakGroup(object? row)
    {
        if (row is not TweakGroupRow group) return;
        if (!AddPicks(group.Pickable))
        {
            foreach (var item in group.Items.Where(i => i.IsPicked).ToList()) Drop(item);
            UpdatePicks();
        }
        _system.Say(TweaksPickedText);
    }

    /// <summary>
    /// Ticks the rows that can be ticked; false when none was left. Of alternatives the one in effect, else the first: the
    /// power plan in use must not change because everything was ticked and applied.
    /// </summary>
    private bool AddPicks(IEnumerable<TweakItemViewModel> rows)
    {
        var before = _picks.Count;
        _picking = true;
        try
        {
            foreach (var row in rows.Where(r => r.CanPick && !r.IsPicked).OrderByDescending(r => r.IsOn).ToList())
                if (!_picks.Values.Any(p => TargetOverlap.Conflict(p.Tweak, row.Tweak))) row.IsPicked = true;
        }
        finally
        {
            _picking = false;
        }
        UpdatePicks();
        return _picks.Count > before;
    }

    [RelayCommand]
    private void ClearTweakPicks()
    {
        foreach (var row in _picks.Values.ToList()) Drop(row);
        UpdatePicks();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task TurnOnPickedAsync() => Runner.InTurnAsync(async () =>
    {
        // What is set already is done as well: ticked on, it would be one to apply again after an undo.
        var set = _picks.Where(p => p.Value.IsOn && !p.Value.Pick.HasFlag(PickKind.TurnOn)).Select(p => p.Key).ToList();
        var results = await Runner.ApplyBatchAsync(Picked(PickKind.TurnOn), Loc.Instance["Tweaks_PickedTurnOnTitle"], Loc.Instance["Tweaks_PickedTurnOnIntro"]);
        Unpick(results.Count > 0 ? results.Select(r => r.Tweak.Id).Concat(set) : []);
    });

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task UndoPickedAsync() => Runner.InTurnAsync(async () => Unpick((await Runner.UndoBatchAsync(Picked(PickKind.Undo))).Select(t => t.Id)));

    /// <summary>The Windows defaults of the ticked settings, as one batch: each is a change of its own on the Changes page.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task SetBackPickedAsync() => Runner.InTurnAsync(async () =>
    {
        var picked = Picked(PickKind.Default);
        var changes = picked.Select(WindowsDefaults.Build).OfType<TweakDefinition>().ToList();
        var results = await Runner.ApplyBatchAsync(changes, Loc.Instance["Tweaks_PickedDefaultTitle"], Loc.Instance["Tweaks_PickedDefaultIntro"]);
        var handled = results.Select(r => r.Tweak.Id).ToHashSet(StringComparer.Ordinal);
        Unpick(picked.Where(t => handled.Contains(WindowsDefaults.IdFor(t.Id))).Select(t => t.Id));
    });

    private List<TweakDefinition> Picked(PickKind kind) => _picks.Values.Where(r => r.Pick.HasFlag(kind)).Select(r => r.Tweak).ToList();

    /// <summary>What a run handled loses its tick.</summary>
    private void Unpick(IEnumerable<string> handled)
    {
        foreach (var id in handled.ToList())
            if (_picks.TryGetValue(id, out var row)) Drop(row);
        UpdatePicks();
    }
}
