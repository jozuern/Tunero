using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>What the pages Health and System info take from the results of the checks.</summary>
public sealed partial class MainViewModel
{
    [ObservableProperty] private int _healthTab;

    /// <summary>"Do the parts run as they should?": the rows, what there is to look at first.</summary>
    public ObservableCollection<PartItem> Parts { get; } = [];

    /// <summary>"All 7 run as they should."; null before the first scan and where no check speaks about a part.</summary>
    [ObservableProperty] private string? _partsSummary;

    /// <summary>"Is an upgrade enough?"; null where nothing suggests the question.</summary>
    [ObservableProperty] private UpgradeCard? _upgrade;

    /// <summary>
    /// The rows of these checks for Health: with the active profile's rating where it shows them, without one where it does
    /// not, and the ignored ones marked as such.
    /// </summary>
    private IReadOnlyList<FindingItemViewModel> HealthRows(IReadOnlyList<string> checks)
    {
        var lang = Loc.Instance.Language;
        var goal = _state.Usage.Goal;
        var ignored = _state.IgnoredKeys();
        return _state.Findings.Where(f => checks.Contains(f.Id)).Select(f =>
            IgnoredResults.IsIgnored(f, ignored) ? new FindingItemViewModel(f, lang, null, goal, _stepFacts) { IsIgnored = true }
            : _state.ProfiledFindings.FirstOrDefault(r => r.Key == f.Key) is { } rated ? new FindingItemViewModel(rated, lang, FixFor(rated), goal, _stepFacts) { ShownAgainText = ShownAgain(rated) }
            : new FindingItemViewModel(f with { Impact = null }, lang, null, goal, _stepFacts)).ToList();
    }

    /// <summary>Both cards of System info: they repeat the checks' results, so they follow them.</summary>
    private void BuildParts()
    {
        Parts.Clear();
        if (Profile is { } profile)
            foreach (var row in PartsText.Rows(PartsTable.Build(profile, _state.Findings, _catalog), _state.Usage.Goal)) Parts.Add(row);
        PartsSummary = PartsText.Summary(Parts);
        var shutdowns = IgnoredResults.Without(_state.Findings, _state.IgnoredKeys()).FirstOrDefault(f => f is { Id: UnexpectedRestartCheck.Id, IsProblem: true });
        Upgrade = Profile is { } p && UpgradeAnswer.For(p, asked: _state.Usage.Id == "lowEnd") is { } answer ? PartsText.Card(answer, p, shutdowns) : null;
    }

    /// <summary>The details of the result behind a row of the parts table.</summary>
    [RelayCommand]
    private void OpenPartDetails(string? key)
    {
        if (key is not null) RestoreSelection(key);
    }

    [RelayCommand]
    private void CopyMemoryKind()
    {
        if (Upgrade?.MemoryKind is not { } kind) return;
        if (ClipboardText.TryCopy(kind)) ShowResult(Loc.Instance.Format("Upgrade_Copied", kind));
        else ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    /// <summary>The page of Windows Settings with the screen, sleep and hibernate timeouts and the power mode.</summary>
    internal const string PowerSettings = "ms-settings:powersleep";

    [RelayCommand]
    private void OpenPowerSettings()
    {
        if (!_system.Launch.OpenAsUser(PowerSettings, null, _services.Elevation)) ShowResult(Loc.Instance["Health_SettingsFailed"], InfoBarSeverity.Warning);
    }
}
