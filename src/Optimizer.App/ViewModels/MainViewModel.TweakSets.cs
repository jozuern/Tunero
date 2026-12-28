using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The Tweaks page in the simple view: four sets of settings, each for one wish, instead of a table of two hundred. One set is
/// open: its settings in everyday words with a switch each, one button for all of them, and below what goes further. What
/// Tunero changed outside the sets stands at the end, so every change can be taken back here too. A link or a search result
/// that leads to anything else opens the table for this visit.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The table was asked for in the simple view; until the page is left.</summary>
    private bool _tableWanted;

    /// <summary>The Tweaks page shows the table of every setting, not the sets.</summary>
    public bool ShowsTweakTable => FullView || _tableWanted;

    /// <summary>The table stands in for the sets: there is a way back to them.</summary>
    public bool CanCloseTweakTable => _tableWanted && !FullView;

    private void WantTweakTable(bool wanted)
    {
        if (_tableWanted == wanted) return;
        _tableWanted = wanted;
        TweakTableChanged();
    }

    /// <summary>From a link that leads to the list of all settings, in the simple view as well.</summary>
    private void OpenTweakTable()
    {
        WantTweakTable(!FullView);
        CurrentPage = Page.Tweaks;
    }

    private void TweakTableChanged()
    {
        OnPropertyChanged(nameof(ShowsTweakTable));
        OnPropertyChanged(nameof(CanCloseTweakTable));
        OnPropertyChanged(nameof(CanSavePicks));
        OnPropertyChanged(nameof(IsBeyondView));
        OnPropertyChanged(nameof(MoreInFullView));
    }

    [RelayCommand]
    private void CloseTweakTable()
    {
        SelectedItem = null;
        WantTweakTable(false);
    }

    // ---- the sets ----

    private readonly List<TweakSetTile> _setTiles = [.. TweakSet.All.Select(s => new TweakSetTile(s))];

    /// <summary>The tiles, the one for games first where the PC is for games. The same list until that changes: a new one would take the keyboard focus from its tile.</summary>
    [ObservableProperty] private IReadOnlyList<TweakSetTile> _tweakSetTiles = [];

    /// <summary>The set whose settings are listed under the tiles.</summary>
    public TweakSetTile? OpenSet => TweakSetTiles.FirstOrDefault(t => t.IsOpen);

    /// <summary>The website's page about popular tweaks that are not here, for somebody who looks for them in the set for games; null in every other set.</summary>
    public string? LeftOutPage => OpenSet?.Set.Id == TweakSet.Games ? $"{Core.Reports.ReportBuilder.Website}/{(Loc.Instance.Language == "de" ? "de/" : "")}left-out/" : null;

    /// <summary>The settings of the open set that one button turns on together.</summary>
    public ObservableCollection<TweakSetRow> SetRows { get; } = [];

    /// <summary>What goes further: each only with its own switch.</summary>
    public ObservableCollection<TweakSetRow> SetMoreRows { get; } = [];

    /// <summary>What Tunero changed and no set has.</summary>
    public ObservableCollection<TweakSetRow> OtherChangedRows { get; } = [];

    /// <summary>"Apply all (5)"; null when nothing is left to apply.</summary>
    [ObservableProperty] private string? _applySetText;

    /// <summary>Every setting of the open set is in place.</summary>
    [ObservableProperty] private bool _setIsDone;

    /// <summary>Before the first scan has read the settings.</summary>
    [ObservableProperty] private bool _setsReading;

    /// <summary>Nothing of the open set can be changed on this PC.</summary>
    [ObservableProperty] private bool _setIsEmpty;

    private List<TweakDefinition> _setToApply = [];

    /// <summary>The sets as the last scan says. A setting for another edition of Windows is left out, unless this app changed it.</summary>
    private void FillTweakSets()
    {
        var order = _setTiles.OrderByDescending(t => InGamingProfile && t.Id == TweakSet.Games).ToList();
        if (!order.SequenceEqual(TweakSetTiles)) TweakSetTiles = order;
        if (OpenSet is null && order.Count > 0) order[0].IsOpen = true;

        var lang = Loc.Instance.Language;
        var inPlan = PlanTweakIds();
        var byId = _state.Profiled.ToDictionary(p => p.Tweak.Id, StringComparer.Ordinal);
        List<TweakSetRow> Rows(IEnumerable<string> ids) =>
        [
            .. ids.Select(id => byId.GetValueOrDefault(id)).OfType<ProfiledTweak>().Where(p => BelongsHere(p) && !HiddenAsExpert(p, ExpertMode))
                .Select(p => TweakSetRow.Of(TweakRow(p, lang, OffersIgnore(p, inPlan)), lang)),
        ];

        foreach (var tile in _setTiles)
        {
            // What only Windows Settings can change here has no state to count.
            var states = tile.Set.Tweaks.Select(id => byId.GetValueOrDefault(id)?.Status).OfType<TweakStatus>().Where(s => s.State != TweakState.NotApplicable || s.HasBackup).ToList();
            var on = states.Count(s => s.IsOn && s.State != TweakState.Partial);
            tile.Fact = states.Count == 0 ? null : on == states.Count ? Loc.Instance["TweakSet_AllOn"] : Loc.Instance.Format("TweakSet_On", on, states.Count);
            tile.NotifyWords();
        }

        var open = OpenSet?.Set;
        var rows = open is null ? [] : Rows(open.Tweaks);
        ActivityList.Sync(SetRows, rows);
        ActivityList.Sync(SetMoreRows, open is null ? [] : Rows(open.More));
        ActivityList.Sync(OtherChangedRows, Rows(_state.Profiled.Where(p => p.Status.HasBackup && TweakSet.Of(p.Tweak.Id) is null && !IsDnsServer(p.Tweak)).Select(p => p.Tweak.Id)));

        _setToApply = [.. TweakBatch.Of(rows.Select(r => r.Tweak)).Select(r => r.Tweak)];
        ApplySetText = _setToApply.Count > 0 ? Loc.Instance.Format("TweakSet_ApplyAll", _setToApply.Count) : null;
        SetsReading = byId.Count == 0;
        SetIsEmpty = byId.Count > 0 && rows.Count == 0;
        SetIsDone = rows.Count > 0 && rows.All(r => r.Tweak.IsOn && !r.Tweak.NeedsAttention);
        OnPropertyChanged(nameof(OpenSet));
        OnPropertyChanged(nameof(LeftOutPage));
        OnPropertyChanged(nameof(MoreInFullView));
    }

    /// <summary>A tile was clicked: its settings show under the tiles.</summary>
    [RelayCommand]
    private void ShowTweakSet(TweakSetTile? tile)
    {
        if (tile is null || tile.IsOpen) return;
        SelectedItem = null;
        OpenSetOf(tile.Id);
    }

    private void OpenSetOf(string id)
    {
        foreach (var t in _setTiles) t.IsOpen = t.Id == id;
        FillTweakSets();
    }

    /// <summary>All of the open set that is not on yet, with one confirmation that names each change.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task ApplySetAsync() => Runner.InTurnAsync(async () =>
    {
        if (OpenSet is { } set) await Runner.ApplyBatchAsync(_setToApply, set.Title, Loc.Instance["TweakSet_ApplyIntro"]);
    });

    /// <summary>From another page: the set in the simple view, its settings in the table in the full one.</summary>
    [RelayCommand]
    private void OpenTweakSet(string? id)
    {
        if (TweakSet.Find(id) is not { } set) return;
        if (FullView) ShowTweaksUnfiltered(TweakView.All, "", set);
        else
        {
            WantTweakTable(false);
            OpenSetOf(set.Id);
        }
        CurrentPage = Page.Tweaks;
    }

    /// <summary>The settings the table is narrowed to by a link; null: all.</summary>
    private TweakSet? _onlySet;

    /// <summary>
    /// The simple view has the tweak on this page: in a set, which opens, or among what Tunero changed. False: only the table
    /// has it.
    /// </summary>
    private bool ShowsInSets(ProfiledTweak p)
    {
        if (!BelongsHere(p) || HiddenAsExpert(p, ExpertMode)) return false;
        if (TweakSet.Of(p.Tweak.Id) is not { } set) return p.Status.HasBackup;
        OpenSetOf(set.Id);
        return true;
    }

    /// <summary>How many settings of this PC the table has: "All 214 settings of this PC".</summary>
    private int TweaksOfThisPc => _state.Profiled.Count(p => !IsDnsServer(p.Tweak) && BelongsHere(p) && !HiddenAsExpert(p, AllowRisky));
}
