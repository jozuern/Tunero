using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Games;
using Optimizer.Core.Hardware;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace Optimizer.App.ViewModels;

/// <summary>What one anti-cheat asks of this PC, as a row: ready, a step first, or not known.</summary>
/// <param name="Games">The games that use it, as their makers write them.</param>
/// <param name="State">"Ready", or what is missing.</param>
/// <param name="Note">The one thing to know besides; null for none.</param>
public sealed record AntiCheatRow(string Id, string Name, string Games, ReadinessState Readiness, string State, string? Note)
{
    /// <summary>It, or a game that uses it, is on this PC: only then a missing step is a problem of this PC.</summary>
    public bool ConcernsThisPc { get; init; }
    public bool IsInstalled { get; init; }

    public SymbolRegular Icon => Readiness switch
    {
        ReadinessState.Ready => SymbolRegular.CheckmarkCircle20,
        ReadinessState.NeedsStep => ConcernsThisPc ? SymbolRegular.Warning20 : SymbolRegular.DismissCircle20,
        _ => SymbolRegular.QuestionCircle20,
    };

    public Tone Tone => Readiness == ReadinessState.Ready ? Tone.Success : Readiness == ReadinessState.NeedsStep && ConcernsThisPc ? Tone.Caution : Tone.Neutral;

    /// <summary>The way to the step; null where there is none to take.</summary>
    public string? ButtonText { get; init; }

    /// <summary>The page of Windows Settings with the one switch it takes; null: the steps are in the details.</summary>
    public string? SettingsPage { get; init; }
    public string ButtonName => Loc.Instance.Format("Access_ButtonName", ButtonText, Name);

    /// <summary>The maker's page and the day it was read; only in the full view.</summary>
    public string? SourceText { get; init; }
    public string? Source { get; init; }

    public override string ToString() => $"{Name}: {State}";
}

/// <summary>"Will my games start?": every anti-cheat of the catalog against the last scan, with the way to what is missing.</summary>
public sealed partial class GamesViewModel
{
    /// <summary>Opens the result about game access in the details, at its steps or at the top.</summary>
    internal Action<bool>? OpenAccess { get; init; }

    /// <summary>Opens a page of Windows Settings by its address.</summary>
    internal Action<string>? OpenSettings { get; init; }

    public ObservableCollection<AntiCheatRow> AccessRows { get; } = [];

    /// <summary>The answer in one sentence, or why there is none yet.</summary>
    [ObservableProperty] private string _accessSummary = "";

    [ObservableProperty] private bool _hasAccessRows;

    /// <summary>
    /// Nothing is to be done and nothing to be known about any of them: one sentence says it all, and five times "Ready" stood
    /// between the reader and their games. The rows are one click away.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAccessRows), nameof(AccessFoldText))]
    private bool _canFoldAccess;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAccessRows), nameof(AccessFoldText))]
    private bool _accessOpen;

    public bool ShowsAccessRows => HasAccessRows && (!CanFoldAccess || AccessOpen);

    public string AccessFoldText => AccessOpen ? Loc.Instance["Access_HideRows"] : Loc.Instance.Format("Access_ShowRows", AccessRows.Count);

    [RelayCommand]
    private void FoldAccess() => AccessOpen = !AccessOpen;

    [RelayCommand]
    private void TakeAccessStep(AntiCheatRow row)
    {
        if (row.SettingsPage is { } page) OpenSettings?.Invoke(page);
        else OpenAccess?.Invoke(true);
    }

    [RelayCommand]
    private void ShowAccessDetails() => OpenAccess?.Invoke(false);

    [RelayCommand]
    private void OpenAccessSource(string? url)
    {
        if (url is not null) OpenSource(url);
    }

    private void BuildAccess()
    {
        IReadOnlyList<AntiCheatRow> rows = Owner.Profile is { } p && (p.Firmware is not null || !p.IsBeingRead(ScanPart.Firmware))
            ? [.. AntiCheatReadiness.For(p, CatalogData.Current).Select(r => RowOf(r, p))] : [];
        // Compared by what they say: a scan that found nothing new leaves the rows, and the focus on one of them.
        ActivityList.Sync(AccessRows, rows);
        HasAccessRows = rows.Count > 0;
        CanFoldAccess = rows.Count > 0 && rows.All(r => r is { Readiness: ReadinessState.Ready, Note: null });
        OnPropertyChanged(nameof(ShowsAccessRows));
        OnPropertyChanged(nameof(AccessFoldText));
        var steps = rows.Count(r => r.Readiness == ReadinessState.NeedsStep);
        AccessSummary = Owner.Profile is null ? Loc.Instance["Access_Scanning"] : rows.Count == 0 ? Loc.Instance["Scan_StillReadingDetails"]
            : steps > 0 ? Loc.Instance.Format(steps == 1 ? "Access_StepsOne" : "Access_Steps", rows.Count, steps)
            : Loc.Instance[rows.Any(r => r.Readiness == ReadinessState.NotKnown) ? "Access_Unsure" : rows.Any(r => r.Note is not null) ? "Access_AllReadySome" : "Access_AllReady"];
    }

    private AntiCheatRow RowOf(AntiCheatReadiness r, HardwareProfile p)
    {
        var a = r.AntiCheat;
        // What only has to be turned off in Windows Security is one switch there; everything else is in the guide.
        var switchOnly = r is { State: ReadinessState.NeedsStep, Missing.Count: 0, TurnOff.Count: > 0, OldPawnIo: null, WindowsTooOld: false };
        var update = r.WindowsTooOld && r.Missing.Count == 0;
        return new AntiCheatRow(a.Id, a.Name, r.Games.Count > 0 ? Loc.Instance.Format("Access_ForGames", string.Join(", ", r.Games)) : a.Id == "faceit" ? Loc.Instance["Access_ForFaceit"] : "", r.State, StateOf(r), NoteOf(r))
        {
            IsInstalled = r.Installed,
            ConcernsThisPc = r.Installed || p.Software?.Games.Any(g => CatalogData.Current.Games.Get(g.CatalogId)?.AntiCheat == a.Id) == true,
            ButtonText = r.State != ReadinessState.NeedsStep ? null : Loc.Instance[switchOnly || update ? "Step_SettingsRow" : "Todo_ShowHow"],
            SettingsPage = update ? "ms-settings:windowsupdate" : switchOnly ? "ms-settings:windowsdefender" : null,
            Source = Owner.FullView && a.Sources.Count > 0 ? a.Sources[0] : null,
            SourceText = Owner.FullView && a.Sources.Count > 0
                ? Loc.Instance.Format("Access_Source", new Uri(a.Sources[0]).Host, DateText.Date(DateTime.ParseExact(a.Checked, "yyyy-MM-dd", CultureInfo.InvariantCulture))) : null,
        };
    }

    private string StateOf(AntiCheatReadiness r)
    {
        var states = new List<string>();
        if (r.WindowsTooOld) states.Add(Loc.Instance["Access_WindowsOld"]);
        if (r.Missing.Count > 0) states.Add(Label("accessMissing", r.Missing));
        if (r.TurnOff.Count > 0) states.Add(Label("accessBlocked", r.TurnOff));
        if (r.OldPawnIo is { } driver) states.Add(Loc.Instance.Format("Access_PawnIo", driver));
        // The games that miss the same are named together.
        foreach (var same in r.GamesNotReady.GroupBy(g => Parts(g.Missing), g => g.Game)) states.Add(Loc.Instance.Format("Access_GameNeeds", string.Join(", ", same), same.Key));
        if (states.Count == 0) states.Add(r.State == ReadinessState.Ready ? Labels.Current.Value(Lang, "@accessReady") : Label("accessNotReported", r.Unread));
        return string.Join(". ", states);
    }

    private string? NoteOf(AntiCheatReadiness r)
    {
        if (r.TurnOff.Contains("stackProtection")) return Loc.Instance["Access_StackNote"];
        var also = r.SometimesMissing.Except(r.GamesNotReady.SelectMany(g => g.Missing)).ToList();
        return also.Count > 0 ? Loc.Instance.Format("Access_Sometimes", Parts(also)) : r.OldBoardBios ? Loc.Instance["Access_BoardBios"] : null;
    }

    private string Label(string key, IReadOnlyList<string> parts) => Labels.Current.Value(Lang, Labels.Compose(key, Labels.PartList([.. parts.Select(x => $"@part.{x}")])));

    private string Parts(IReadOnlyList<string> parts) => Labels.Current.Value(Lang, Labels.List(parts.Select(x => $"@part.{x}")));
}
