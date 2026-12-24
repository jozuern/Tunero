using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Select mode of the Tweaks page: a check box on each row, then one confirmation for all picked rows that can be turned on
/// together (the batch of Apply recommended) and one for all picked changes of this app to undo, or, in the views of settings
/// made outside this app, one to set the picked ones back to how Windows ships them. Picks are kept by tweak id,
/// so a search, a filter or the rebuild after a scan keeps them; a run clears the ones it handled.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly Dictionary<string, (TweakDefinition Tweak, PickKind Kind)> _picks = new(StringComparer.Ordinal);

    [ObservableProperty] private bool _tweakSelectMode;

    [ObservableProperty] private int _pickedOnCount;
    [ObservableProperty] private int _pickedUndoCount;
    [ObservableProperty] private int _pickedDefaultCount;

    public bool HasPicks => _picks.Count > 0;

    /// <summary>"3 selected" (hidden picks included: a search does not drop them).</summary>
    public string TweaksPickedText => Loc.Instance.Format("Tweaks_Picked", _picks.Count);

    public string TurnOnPickedText => Loc.Instance.Format("Tweaks_PickedTurnOn", PickedOnCount);

    public string SetBackPickedText => Loc.Instance.Format("Tweaks_PickedDefault", PickedDefaultCount);

    public string UndoPickedText => Loc.Instance.Format("Tweaks_PickedUndo", PickedUndoCount);

    /// <summary>The button of the mode: Select, or while it is on, End selection (which drops the picks, as its tooltip says).</summary>
    public string TweakSelectText => Loc.Instance[TweakSelectMode ? "Tweaks_SelectEnd" : "Tweaks_Select"];

    public string TweakSelectTip => Loc.Instance[TweakSelectMode ? "Tweaks_SelectEndTip" : "Tweaks_SelectTip"];

    public Wpf.Ui.Controls.SymbolRegular TweakSelectSymbol => TweakSelectMode ? Wpf.Ui.Controls.SymbolRegular.Dismiss20 : Wpf.Ui.Controls.SymbolRegular.MultiselectLtr20;

    [RelayCommand]
    private void ToggleTweakSelectMode() => TweakSelectMode = !TweakSelectMode;

    partial void OnTweakSelectModeChanged(bool value)
    {
        if (!value) _picks.Clear();
        foreach (var group in _tweakGroups) group.ShowPick = value;
        foreach (var row in Tweaks)
        {
            row.ShowPick = value;
            if (!value) row.IsPicked = false;
        }
        UpdatePicks();
    }

    /// <summary>A rebuilt row takes its pick back; a pick whose row can no longer be picked (now on outside this app) is dropped.</summary>
    private void ShowPick(TweakItemViewModel row)
    {
        row.ShowPick = TweakSelectMode;
        if (_picks.TryGetValue(row.Tweak.Id, out var picked))
        {
            // Picked to be set back in one view, it is not picked to be applied in another.
            if (row.CanPick && (picked.Kind == PickKind.Default) == (row.Pick == PickKind.Default)) _picks[row.Tweak.Id] = (row.Tweak, row.Pick);
            else _picks.Remove(row.Tweak.Id);
        }
        row.IsPicked = _picks.ContainsKey(row.Tweak.Id);
        row.PickChanged = OnRowPicked;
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
            _picks[id] = (row.Tweak, row.Pick);
            // Alternatives that exclude each other (the power plans): picking one drops the others, as one switch would.
            foreach (var other in Tweaks.Where(o => o.IsPicked && o != row && Conflict(o.Tweak, row.Tweak)).ToList()) other.IsPicked = false;
            foreach (var key in _picks.Where(p => p.Key != id && Conflict(p.Value.Tweak, row.Tweak)).Select(p => p.Key).ToList()) _picks.Remove(key);
        }
        UpdatePicks();
    }

    // Declared or by a shared target: the engine would block the second one anyway.
    private static bool Conflict(TweakDefinition a, TweakDefinition b) => TargetOverlap.Conflict(a, b);

    private void UpdatePicks()
    {
        PickedOnCount = _picks.Values.Count(p => p.Kind == PickKind.TurnOn);
        PickedUndoCount = _picks.Values.Count(p => p.Kind == PickKind.Undo);
        PickedDefaultCount = _picks.Values.Count(p => p.Kind == PickKind.Default);
        OnPropertyChanged(nameof(HasPicks));
        OnPropertyChanged(nameof(TweaksPickedText));
        OnPropertyChanged(nameof(TurnOnPickedText));
        OnPropertyChanged(nameof(UndoPickedText));
        OnPropertyChanged(nameof(SetBackPickedText));
        // With the rebuild after a language switch the button's text too
        OnPropertyChanged(nameof(TweakSelectText));
        OnPropertyChanged(nameof(TweakSelectTip));
        OnPropertyChanged(nameof(TweakSelectSymbol));
        foreach (var group in _tweakGroups) group.PicksChanged();
    }

    /// <summary>
    /// Picks every listed row that can be picked (closed groups too), skipping alternatives to one already picked and what
    /// the profile advises against (its own group): Select all then Apply would have applied those too.
    /// </summary>
    [RelayCommand]
    private void PickAllTweaks()
    {
        var avoid = _tweakGroups.FirstOrDefault(g => g.Key == AvoidGroup)?.Items ?? [];
        AddPicks(Tweaks.Where(r => !avoid.Contains(r)));
    }

    /// <summary>
    /// The check box of a group: picks the rest of its rows, or clears them when there is nothing left to pick (all are, or
    /// what is left are alternatives to picked ones).
    /// </summary>
    [RelayCommand]
    private void PickTweakGroup(object? row)
    {
        if (row is not TweakGroupRow group) return;
        if (!AddPicks(group.Pickable))
            foreach (var item in group.Items.Where(i => i.IsPicked).ToList()) item.IsPicked = false;
        // Also without a change: the click has already turned the box itself over.
        group.PicksChanged();
    }

    /// <summary>Picks the rows that can be picked, skipping alternatives to one already picked; false when none was left.</summary>
    private bool AddPicks(IEnumerable<TweakItemViewModel> rows)
    {
        var before = _picks.Count;
        foreach (var row in rows.Where(r => r.CanPick && !r.IsPicked).ToList())
            if (!_picks.Values.Any(p => Conflict(p.Tweak, row.Tweak))) row.IsPicked = true;
        return _picks.Count > before;
    }

    [RelayCommand]
    private void ClearTweakPicks()
    {
        _picks.Clear();
        foreach (var row in Tweaks) row.IsPicked = false;
        UpdatePicks();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task TurnOnPickedAsync() => Runner.InTurnAsync(async () =>
    {
        var tweaks = Picked(PickKind.TurnOn);
        var results = await Runner.ApplyBatchAsync(tweaks, Loc.Instance["Tweaks_PickedTurnOnTitle"], Loc.Instance["Tweaks_PickedTurnOnIntro"]);
        Unpick(results.Select(r => r.Tweak));
    });

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task UndoPickedAsync() => Runner.InTurnAsync(async () => Unpick(await Runner.UndoBatchAsync(Picked(PickKind.Undo))));

    /// <summary>The Windows defaults of the picked settings, as one batch: each is a change of its own on the Changes page.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task SetBackPickedAsync() => Runner.InTurnAsync(async () =>
    {
        var picked = Picked(PickKind.Default);
        var changes = picked.Select(WindowsDefaults.Build).OfType<TweakDefinition>().ToList();
        var results = await Runner.ApplyBatchAsync(changes, Loc.Instance["Tweaks_PickedDefaultTitle"], Loc.Instance["Tweaks_PickedDefaultIntro"]);
        var handled = results.Select(r => r.Tweak.Id).ToHashSet(StringComparer.Ordinal);
        Unpick(picked.Where(t => handled.Contains(WindowsDefaults.IdFor(t.Id))));
    });

    private List<TweakDefinition> Picked(PickKind kind) => _picks.Values.Where(p => p.Kind == kind).Select(p => p.Tweak).ToList();

    /// <summary>What a run handled leaves the selection (the rows are rebuilt after the change anyway).</summary>
    private void Unpick(IEnumerable<TweakDefinition> handled)
    {
        foreach (var t in handled) _picks.Remove(t.Id);
        foreach (var row in Tweaks) row.IsPicked = _picks.ContainsKey(row.Tweak.Id);
        UpdatePicks();
    }
}
