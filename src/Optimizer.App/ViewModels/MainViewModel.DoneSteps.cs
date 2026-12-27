using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Findings;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// "I have done this": Tunero looks again. What the check sees as it is now is gone or still there; a problem it only knows
/// from the last weeks leaves the list until a newer sign says that it is back (<see cref="ScanState.NoteDone"/>). The way
/// back is in the details, as it is for a problem whose fix the user undid.
/// </summary>
public sealed partial class MainViewModel
{
    [RelayCommand(CanExecute = nameof(CanMarkDone))]
    private async Task MarkDoneAsync(InspectorItem? row)
    {
        if (row is not FindingItemViewModel { OffersDone: true } item) return;
        _state.NoteDone(item.Finding);
        await ScanAsync();
        if (ScanFailed) return;
        var now = _state.Findings.FirstOrDefault(f => ScanState.ProblemKey(f) == ScanState.ProblemKey(item.Finding));
        var (key, severity) = now switch
        {
            { IsProblem: true } => _state.SettledOf(now) is not null ? ("Step_DoneOffList", InfoBarSeverity.Success) : ("Step_DoneStillThere", InfoBarSeverity.Warning),
            { Status: FindingStatus.Unknown } => ("Step_DoneUnread", InfoBarSeverity.Warning),
            _ => ("Scan_Solved", InfoBarSeverity.Success),
        };
        ShowResult(Loc.Instance.Format(key, NamesOf(item).Title), severity);
    }

    private bool CanMarkDone(InspectorItem? row) => CanChange;

    /// <summary>The way back from <see cref="MarkDoneAsync"/>, or from an undone fix: recommended again, with its problem.</summary>
    [RelayCommand]
    private void PutBack(InspectorItem? row)
    {
        if (row is not FindingItemViewModel { Settled: { } settled } item) return;
        if (settled.By == SettledBy.TakenBack)
        {
            _state.RecommendFixesAgain(item.Finding);
            Rebuild();
        }
        else
        {
            _state.ForgetDone(item.Finding);
            RebuildFindings();
        }
        ShowResult(Loc.Instance.Format("Step_OnListAgain", NamesOf(item).Title));
    }

    private void RecommendAgain(string tweakId, string title)
    {
        _state.RecommendAgain([tweakId]);
        Rebuild();
        ShowResult(Loc.Instance.Format("Tweaks_UnignoredResult", title));
    }
}
