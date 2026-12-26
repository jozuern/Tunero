using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>"Is something bothering you?" on the Overview: from what the user notices to the checks, tests and settings that have to do with it.</summary>
public sealed partial class MainViewModel
{
    public ObservableCollection<SymptomEntry> SymptomChoices { get; } = [];

    [ObservableProperty] private SymptomEntry? _selectedSymptom;

    /// <summary>What there is for the chosen symptom; null while none is chosen.</summary>
    [ObservableProperty] private SymptomCard? _symptom;

    /// <summary>The search opened a symptom: the card scrolls into view.</summary>
    public event EventHandler? SymptomWanted;

    /// <summary>The list is filled again: the box clears its choice meanwhile, which is not the user's.</summary>
    private bool _fillingSymptoms;

    partial void OnSelectedSymptomChanged(SymptomEntry? value)
    {
        if (_fillingSymptoms) return;
        Symptom = SymptomFor(value?.Id);
        // The rows appear below the box, which keeps the focus.
        if (Symptom is { } card) _system.Say(card.ResultsText is not { } text ? card.Sentence : card.UnreadText is { } unread ? $"{text}. {unread}" : text);
    }

    /// <summary>From the search: the Overview with this symptom chosen.</summary>
    internal void ShowSymptom(string? id)
    {
        if (SymptomChoices.FirstOrDefault(c => c.Id == id) is not { } choice)
        {
            ShowResult(Loc.Instance["Symptom_LaptopOnly"]);
            return;
        }
        CurrentPage = Page.Overview;
        SelectedSymptom = choice;
        SymptomWanted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The choices for this kind of PC, and the chosen one's rows from the newest results.</summary>
    private void BuildSymptoms()
    {
        var lang = Loc.Instance.Language;
        // Before the scan the kind of PC is not known: every symptom is offered.
        List<SymptomEntry> choices = [new("", Loc.Instance["Symptom_None"]), .. CatalogData.Current.Symptoms.For(Profile?.IsLaptop != false).Select(s => new SymptomEntry(s.Id, s.Title[lang]))];
        var chosen = SelectedSymptom?.Id ?? "";
        if (!choices.SequenceEqual(SymptomChoices))
        {
            _fillingSymptoms = true;
            SymptomChoices.Clear();
            foreach (var c in choices) SymptomChoices.Add(c);
            SelectedSymptom = SymptomChoices.FirstOrDefault(c => c.Id == chosen) ?? SymptomChoices[0];
            _fillingSymptoms = false;
        }
        Symptom = SymptomFor(SelectedSymptom?.Id);
    }

    private SymptomCard? SymptomFor(string? id)
    {
        if (CatalogData.Current.Symptoms.Symptoms.FirstOrDefault(s => s.Id == id) is not { } symptom) return null;
        var lang = Loc.Instance.Language;
        var laptop = Profile?.IsLaptop != false;
        var steps = symptom.Steps.Where(s => laptop || !s.LaptopOnly).ToList();

        // Every profile's results: who picks "Games stutter" wants them in the office profile too. Not what the user ignores.
        var all = IgnoredResults.Without(_state.Findings, _state.IgnoredKeys()).ToLookup(f => f.Id);
        // Counted as in the lists of the page. A check that is not for this hardware checked nothing.
        var results = steps.Where(s => s.Kind == SymptomStepKind.Check).SelectMany(s => all[s.Id].Select(f => (Finding: f, Result: CheckResults.Of(f, CatalogData.Current.Guide), s.Effects)))
            .Where(r => r.Result is not null && (r.Effects.Count == 0 || r.Result is not (CheckResult.Problem or CheckResult.Note) || r.Finding.Effects.Intersect(r.Effects).Any())).ToList();
        var open = results.Where(r => r.Result is CheckResult.Problem or CheckResult.Note).OrderBy(r => r.Result == CheckResult.Problem ? 0 : 1).Select(r => Row(r.Finding)).ToList();
        var passed = Names(CheckResult.Passed);
        var (reading, unread) = (Names(CheckResult.Reading), Names(CheckResult.Unread));
        return new SymptomCard(symptom.Sentence[lang],
            Profile is null || results.Count == 0 ? null : open.Count switch
            {
                // A check that could not be read did not find nothing, and one that is still being read not yet.
                0 when reading.Count > 0 => Loc.Instance[passed.Count > 0 ? "Symptom_NoResultsYet" : "Symptom_NoneYet"],
                0 => Loc.Instance[unread.Count == 0 ? "Symptom_NoResults" : passed.Count > 0 ? "Symptom_NoResultsRead" : "Symptom_NoneRead"],
                1 => Loc.Instance["Symptom_ResultsOne"],
                var n => Loc.Instance.Format("Symptom_Results", n),
            },
            open,
            passed.Count > 0 ? Loc.Instance.Format("Symptom_Passed", passed.Count) : null,
            passed.Count > 0 ? string.Join("\n", passed) : null,
            reading.Count + unread.Count == 0 ? null : string.Join("\n", new[] { ("Dash_ChipReading", reading), ("Symptom_Unread", unread) }
                .Where(x => x.Item2.Count > 0).Select(x => Loc.Instance.Format(x.Item1, string.Join(", ", x.Item2)))),
            [.. steps.Select(StepRow).OfType<SymptomStepRow>()]);

        // The row the page shows for it already, so both are marked while its details are open.
        FindingItemViewModel Row(Finding f) => Findings.FirstOrDefault(r => r.Key == FindingItemViewModel.KeyOf(f))
            ?? new FindingItemViewModel(f, lang, FixFor(f), _state.Usage.Goal, _stepFacts);

        List<string> Names(CheckResult result) => results.Where(r => r.Result == result).Select(r => Row(r.Finding).Title).Distinct().ToList();
    }

    /// <summary>A step that is not a check; null where it has nothing to offer on this PC (a tweak that is on already, does not fit or is blocked).</summary>
    private SymptomStepRow? StepRow(SymptomStep step)
    {
        var lang = Loc.Instance.Language;
        switch (step.Kind)
        {
            case SymptomStepKind.Test or SymptomStepKind.Tool:
                var card = SearchIndex.PageEntries.First(e => e.TitleKey == step.Id);
                return new SymptomStepRow(step.Kind == SymptomStepKind.Test ? SymbolRegular.TopSpeed24 : SymbolRegular.Toolbox24, Loc.Instance[card.TitleKey], Text(card.HintKey),
                    new RelayCommand(() => OpenCard(card.TitleKey)));
            case SymptomStepKind.Page:
                var page = Views.PageRegistry.Named(step.Id)!;
                var at = Views.PlaceRegistry.At(page.Id);
                return new SymptomStepRow(at.Place.Icon, Views.PlaceRegistry.NameOf(at), Text(SearchIndex.PageEntries.FirstOrDefault(e => e.Page == step.Id && e.HintKey is not null).HintKey),
                    new RelayCommand(() => OpenPage(page.Id)));
            case SymptomStepKind.TweakGroup:
                return new SymptomStepRow(SymbolRegular.Options24, Loc.Instance.Format("Symptom_MoreTweaks", GroupTitle(step.Id)), null, new RelayCommand(() => RevealTweakGroup(step.Id)));
            case SymptomStepKind.Tweak:
                if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == step.Id) is not { Ignored: false, WorksAgainst: false, Status.State: TweakState.NotApplied } p || HiddenAsExpert(p, ExpertMode)
                    || p.Status.Blocks.Any(b => !b.CanOverride && b.ReasonKey != "block.notElevated")) return null;
                var doc = DocStore.GetOrEnglish(p.Tweak.DocId, lang);
                return new SymptomStepRow(SymbolRegular.Wrench24, Runner.Title(p.Tweak), doc?.Section(DocHeadings.Summary(lang))?.Body.Trim(), new RelayCommand(() => RevealTweak(step.Id)));
            default:
                return null;
        }

        static string? Text(string? key) => key is null ? null : Loc.Instance[key];
    }

    /// <summary>The page with this card, which comes into view as from the search: by the title key of its entry in <see cref="SearchIndex.PageEntries"/>.</summary>
    private void OpenCard(string titleKey)
    {
        var card = SearchIndex.PageEntries.First(e => e.TitleKey == titleKey);
        var page = Views.PageRegistry.Named(card.Page)!;
        SelectedItem = null;
        if (page.Tabs?.TabOf(titleKey) is { } tab) page.Tabs.Set(this, tab);
        CurrentPage = page.Id;
        PlaceWanted?.Invoke(this, new SearchResult(card.Kind, card.Page, titleKey, Loc.Instance[titleKey], "", 0, null));
    }
}
