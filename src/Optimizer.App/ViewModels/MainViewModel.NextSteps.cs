using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>Where a result's button leads, and everything the open results need in the BIOS as one list.</summary>
public sealed partial class MainViewModel
{
    private StepFacts _stepFacts = StepFacts.None;

    /// <summary>What is installed can change between two scans: asked again whenever the lists are built, once per program and only when a result leads there.</summary>
    private StepFacts NewStepFacts()
    {
        var found = new Dictionary<GuideProgram, ProgramStart?>();
        return new StepFacts(program => found.TryGetValue(program, out var known) ? known : found[program] = _system.FindProgram(program), Profile?.Firmware?.IsUefi == true);
    }

    /// <summary>A change waits for a running one; a button that only leads somewhere does not.</summary>
    private bool CanRunAction(InspectorItem? item) => CanChange || item is FindingItemViewModel { NextStep: not null };

    /// <summary>
    /// The button on a result's row. Where the details' button is another one (a restart into the BIOS, nothing for a
    /// result that only has steps), the row opens the details at the steps instead: they are read before the restart.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRunAction))]
    private Task RunRowActionAsync(InspectorItem? item)
    {
        if (item is not FindingItemViewModel { NextStep.Kind: StepKind.Steps or StepKind.Bios } row) return RunActionAsync(item);
        ShowSteps(row);
        return Task.CompletedTask;
    }

    private async Task TakeNextStepAsync(NextStepButton next)
    {
        switch (next.Kind)
        {
            case StepKind.Page when next.Page is { } page:
                SelectedItem = null;
                if (next.Tab is { } tab) Views.PageRegistry.Of(page).Tabs?.Set(this, tab);
                CurrentPage = page;
                break;
            case StepKind.Settings:
                Open(next.Target, null);
                break;
            case StepKind.Program when next.Program is { } program:
                Open(program.File, program.Arguments);
                break;
            case StepKind.Link:
                OpenLink(next.Target);
                break;
            case StepKind.Bios:
                await RestartIntoBiosAsync();
                break;
        }

        void Open(string target, string? arguments)
        {
            if (!_system.Launch.OpenAsUser(target, arguments, _services.Elevation)) ShowResult(Loc.Instance.Format("Step_OpenFailed", next.Label), InfoBarSeverity.Warning);
        }
    }

    /// <summary>The row whose steps the details show next: the window scrolls to them once its page is drawn (<see cref="TakeStepsWanted"/>).</summary>
    private string? _stepsWanted;

    /// <summary>The steps of the result that is open already are asked for.</summary>
    public event EventHandler? StepsWanted;

    internal void ShowSteps(FindingItemViewModel row)
    {
        _stepsWanted = row.Key;
        SelectedItem = row;
        StepsWanted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether the page of <paramref name="item"/> opens at its steps; asked once, so a later look at it starts at the top.</summary>
    public bool TakeStepsWanted(InspectorItem item)
    {
        if (_stepsWanted != item.Key) return false;
        _stepsWanted = null;
        return true;
    }

    /// <summary>What the open results need in the BIOS; null when none does.</summary>
    [ObservableProperty] private BiosVisitCard? _biosVisit;

    private void BuildBiosVisit()
    {
        if (Profile is not { } profile)
        {
            BiosVisit = null;
            return;
        }
        var values = CommonParams.For(profile, CatalogData.Current);
        var visit = Core.Findings.BiosVisit.For(_state.ProfiledFindings, profile, CatalogData.Current);
        BiosVisit = visit.IsEmpty ? null : new BiosVisitCard(visit, values, Loc.Instance.Language, profile.Firmware?.IsUefi == true);
        Tools.Bios = new BiosFacts(profile.Firmware?.IsUefi, Core.Findings.BiosVisit.OpenKey(values, Labels.Current, Loc.Instance.Language),
            Core.Findings.BiosVisit.KeyNote(values, Labels.Current, Loc.Instance.Language));
    }

    /// <summary>The list as text: the app is not there in the BIOS, so it is read on the phone or on paper.</summary>
    [RelayCommand]
    private void CopyBiosList()
    {
        if (BiosVisit is not { } card) return;
        ShowResult(Loc.Instance[_system.CopyText(card.Text) ? "Bios_Copied" : "Log_CopyFailed"]);
    }

    /// <summary>The same repair as on Tools, with its question.</summary>
    [RelayCommand]
    private Task RestartIntoBiosAsync() => Tools.RestartIntoBiosAsync();
}
