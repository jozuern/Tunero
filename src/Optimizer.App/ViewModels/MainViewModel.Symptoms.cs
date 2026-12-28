using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;
using Symptom = Optimizer.Core.Catalog.Symptom;

namespace Optimizer.App.ViewModels;

/// <summary>"What do you notice?": from what the user notices to this PC's results, and to what they and Tunero can do about it (<see cref="SymptomsViewModel"/>).</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// The page "What do you notice?", from anywhere: with a symptom's id its list, with a group's id the tiles from that
    /// group on, with null the tiles.
    /// </summary>
    [RelayCommand]
    public void OpenSymptoms(string? groupOrSymptomId)
    {
        var catalog = CatalogData.Current.Symptoms;
        if (catalog.Get(groupOrSymptomId) is { } symptom)
        {
            if (symptom.LaptopOnly && Profile is { IsLaptop: false })
            {
                ShowResult(Loc.Instance["Symptom_LaptopOnly"]);
                return;
            }
            CurrentPage = Page.Symptoms;
            Symptoms.Open(symptom.Id, fromTile: false);
            return;
        }
        CurrentPage = Page.Symptoms;
        Symptoms.Close(catalog.Groups.Any(g => g.Id == groupOrSymptomId) ? groupOrSymptomId : null);
    }

    /// <summary>The tiles for this kind of PC, and the open symptom's list from the newest results.</summary>
    internal void BuildSymptoms()
    {
        var lang = Loc.Instance.Language;
        // Before the scan the kind of PC is not known: every symptom is offered.
        var laptop = Profile?.IsLaptop != false;
        // Every profile's results: who picks "Games stutter" wants them in the office profile too. Not what the user ignores.
        var all = IgnoredResults.Without(_state.Findings, _state.IgnoredKeys()).ToLookup(f => f.Id);
        var symptoms = CatalogData.Current.Symptoms;
        var groups = symptoms.GroupsFor(laptop, _state.Usage.Goal == "gaming").Select(g => new SymptomGroupRow(g.Id, g.Title[lang],
            [.. symptoms.For(laptop).Where(s => s.Group == g.Id).Select(s => new SymptomTile(s.Id, Enum.Parse<SymbolRegular>(s.Icon), s.Title[lang], s.Examples[lang],
                ResultsFor(s, all, laptop).Count(r => r.Result == CheckResult.Problem) > 0 ? Loc.Instance["Symptom_TileFound"] : null))])).ToList();
        Symptoms.Show(groups, symptoms.Get(Symptoms.OpenId) is { } open ? GuideFor(open, all, laptop) : null);
    }

    /// <summary>The row of a setting of the open list, in the details.</summary>
    internal void ShowSymptomTweak(string id)
    {
        if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == id) is { } p) SelectedItem = Tweaks.FirstOrDefault(t => t.Tweak.Id == id) ?? PaneRow(p);
    }

    /// <summary>A setting opened from the list stays open after a scan, also one that no list of the Tweaks page shows now.</summary>
    private InspectorItem? SymptomRowOf(string key) =>
        CurrentPage == Page.Symptoms && SelectedItem is TweakItemViewModel row && row.Key == key && _state.Profiled.FirstOrDefault(p => p.Tweak.Id == row.Tweak.Id) is { } p ? PaneRow(p) : null;

    /// <summary>
    /// The results of a symptom's checks, counted as in the lists of the Overview. A check that is not for this hardware checked
    /// nothing, and one that finds more than one kind of thing belongs here only with the kind that fits.
    /// </summary>
    private List<(Finding Finding, CheckResult Result)> ResultsFor(Symptom symptom, ILookup<string, Finding> all, bool laptop) =>
        [.. symptom.Steps.Where(s => s.Kind == SymptomStepKind.Check && (laptop || !s.LaptopOnly))
            .SelectMany(s => all[s.Id].Select(f => (Finding: f, Result: CheckResults.Of(f, CatalogData.Current.Guide), Step: s)))
            .Where(r => r.Result is not null && (r.Step.Effects.Count == 0 || r.Result is not (CheckResult.Problem or CheckResult.Note) || r.Finding.Effects.Intersect(r.Step.Effects).Any()))
            // Another device does not work: for this symptom the check found nothing.
            .Select(r => (r.Finding, r.Result is CheckResult.Problem or CheckResult.Note && r.Step.Device is { } device && Profile?.Extras?.ProblemDevices?.Any(d => d.Use == device) != true
                ? CheckResult.Passed : r.Result!.Value))];

    private static bool IsOpen((Finding Finding, CheckResult Result) r) => r.Result is CheckResult.Problem or CheckResult.Note;

    private SymptomGuide GuideFor(Symptom symptom, ILookup<string, Finding> all, bool laptop)
    {
        var lang = Loc.Instance.Language;
        var results = ResultsFor(symptom, all, laptop);
        var open = results.Where(IsOpen).OrderBy(r => r.Result == CheckResult.Problem ? 0 : 1).Select(r => Row(r.Finding)).ToList();
        var passed = Names(CheckResult.Passed);
        var (reading, unread) = (Names(CheckResult.Reading), Names(CheckResult.Unread));

        var steps = symptom.Steps.Where(s => laptop || !s.LaptopOnly).ToLookup(s => s.In);
        // What a result above offers with its own button is not offered a second time.
        var fixes = open.Select(r => r.Fix?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var changes = ChangeRows(steps[SymptomPart.Change].Where(s => s.Kind == SymptomStepKind.Tweak && !fixes.Contains(s.Id)));
        var number = 0;
        return new SymptomGuide(symptom.Id, Enum.Parse<SymbolRegular>(symptom.Icon), symptom.Title[lang], symptom.Sentence[lang],
            [.. open.Select(r => PlainResult(r, lang))],
            Profile is null || results.Count == 0 || open.Count > 0 ? null
                // A check that could not be read did not find nothing, and one that is still being read not yet.
                : reading.Count > 0 ? Loc.Instance[passed.Count > 0 ? "Symptom_NoResultsYet" : "Symptom_NoneYet"]
                : Loc.Instance[unread.Count == 0 ? "Symptom_NoResults" : passed.Count > 0 ? "Symptom_NoResultsRead" : "Symptom_NoneRead"],
            // Where the sentence above says it already, the number is for who wants to look closer.
            passed.Count > 0 && (FullView || open.Count > 0) ? Loc.Instance.Format("Symptom_Passed", passed.Count) : null,
            passed.Count > 0 ? string.Join("\n", passed) : null,
            reading.Count + unread.Count == 0 ? null : string.Join("\n", new[] { ("Dash_ChipReading", reading), ("Symptom_Unread", unread) }
                .Where(x => x.Item2.Count > 0).Select(x => Loc.Instance.Format(x.Item1, string.Join(", ", x.Item2)))))
        {
            First = Part(SymptomPart.First),
            Change = Part(SymptomPart.Change, changes),
            Measure = Part(SymptomPart.Measure),
            Later = Part(SymptomPart.Later),
        };

        // Numbered in the order of the parts; one with nothing in it is left out.
        SymptomPartView? Part(SymptomPart part, IReadOnlyList<SymptomChangeRow>? settings = null)
        {
            var rows = steps[part].Select(s => StepRow(s, settings is { Count: > 0 })).OfType<SymptomStepRow>().ToList();
            if (rows.Count == 0 && settings is null or { Count: 0 }) return null;
            // "Tick what you want" only where there is a box.
            var hint = settings is not null && !settings.Any(s => s.CanTick) ? "Symptom_ChangeHintNoBox" : $"Symptom_{part}Hint";
            return new SymptomPartView(++number, Loc.Instance[$"Symptom_{part}"], Loc.Instance[hint], rows) { Changes = settings ?? [] };
        }

        // The row the Overview shows for it already, so both are marked while its details are open.
        FindingItemViewModel Row(Finding f) => Findings.FirstOrDefault(r => r.Key == FindingItemViewModel.KeyOf(f))
            ?? new FindingItemViewModel(f, lang, FixFor(f), _state.Usage.Goal, _stepFacts);

        List<string> Names(CheckResult result) => results.Where(r => r.Result == result).Select(r => PlainResult(Row(r.Finding), lang).Title).Distinct().ToList();
    }

    /// <summary>A result in the words of the view: everyday ones in the simple view, those of its page in the full one.</summary>
    private SymptomResultRow PlainResult(FindingItemViewModel row, string lang)
    {
        if (FullView || PlainTexts.Of(row.Finding, lang) is not { } plain) return new SymptomResultRow(row, row.Title, row.Summary);
        var subject = row.Finding.Subject is { } own ? Labels.Current.Value(lang, own) : null;
        return new SymptomResultRow(row, subject is { Length: > 0 } ? $"{plain.Title}: {subject}" : plain.Title, plain.Notice);
    }

    /// <summary>
    /// The settings of a symptom that Tunero can change here: not one that is on already, does not fit this PC, works against
    /// the profile or is ignored. One that was changed from this list stays in it, with its way back.
    /// </summary>
    private List<SymptomChangeRow> ChangeRows(IEnumerable<SymptomStep> steps)
    {
        var lang = Loc.Instance.Language;
        var rows = new List<SymptomChangeRow>();
        foreach (var step in steps)
        {
            if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == step.Id) is not { } p) continue;
            var t = p.Tweak;
            var tried = Symptoms.MadeOf(t.Id);
            var made = tried is { Result.Outcome: ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective } && p.Status is { IsOn: true, HasBackup: true };
            if (!made && (p is not { Ignored: false, WorksAgainst: false, Status.State: TweakState.NotApplied } || HiddenAsExpert(p, ExpertMode)
                || p.Status.Blocks.Any(b => !b.CanOverride && b.ReasonKey != "block.notElevated"))) continue;
            var plain = FullView ? null : PlainTexts.Of(t.Id, lang);
            var canTick = !made && t.IsBatchSafe;
            // Ticked from the start: what the profile recommends and what is in a set that suits everybody.
            var usual = p.Recommended || TweakSet.All.Any(s => s.Tweaks.Contains(t.Id));
            rows.Add(new SymptomChangeRow(t, plain?.Title ?? Runner.Title(t), plain?.Notice ?? DocStore.GetOrEnglish(t.DocId, lang)?.Section(DocHeadings.Summary(lang))?.Body.Trim())
            {
                CanTick = canTick,
                IsMade = made,
                IsTicked = canTick && Symptoms.TickOf(t.Id, usual) && !rows.Any(r => r.IsTicked && TargetOverlap.Conflict(r.Tweak, t)),
                Outcome = made ? tried!.Result.Outcome == ApplyOutcome.AppliedIneffective ? ChangeRunner.ResultText(t, Runner.Title(t), tried.Result)
                        : Loc.Instance[t.Restart ? "Symptom_OnRestart" : t.SignOut ? "Symptom_OnSignOut" : "Symptom_On"]
                    // Undone since: there is nothing to say any more.
                    : tried is { Result.Outcome: not (ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective) } ? ChangeRunner.ResultText(t, Runner.Title(t), tried.Result)
                    : canTick ? null : Loc.Instance["Symptom_Alone"],
                Ticked = Symptoms.OnTicked,
            });
        }
        return rows;
    }

    /// <summary>A step that is neither a check nor a setting.</summary>
    /// <param name="afterSettings">Settings stand above it: a list of others is "more", else it is all there is.</param>
    private SymptomStepRow? StepRow(SymptomStep step, bool afterSettings)
    {
        var lang = Loc.Instance.Language;
        switch (step.Kind)
        {
            case SymptomStepKind.Tool when ToolsViewModel.IsRepair(step.Id):
                // One that only starts something again runs from here; one that costs time or resets something opens at its card.
                var here = step.In == SymptomPart.First;
                var done = here && Symptoms.WasRepaired(step.Id);
                return new SymptomStepRow(step.Id, done ? SymbolRegular.CheckmarkCircle24 : SymbolRegular.Wrench24, RepairText.Title(step.Id, FullView),
                    done ? Loc.Instance["Symptom_RepairDone"] : here ? RepairText.Effect(step.Id) : RepairText.Hint(step.Id, FullView),
                    here ? RepairText.Action(step.Id, FullView) : Loc.Instance["Symptom_Open"],
                    here ? new AsyncRelayCommand(() => Symptoms.RepairAsync(step.Id)) : new RelayCommand(() => OpenCard(step.Id))) { IsDone = done };
            case SymptomStepKind.Test or SymptomStepKind.Tool:
                var card = SearchIndex.PageEntries.First(e => e.TitleKey == step.Id);
                return new SymptomStepRow(step.Id, step.Kind == SymptomStepKind.Test ? SymbolRegular.TopSpeed24 : SymbolRegular.Toolbox24, Plain(card.TitleKey) ?? Loc.Instance[card.TitleKey], Plain(card.HintKey) ?? Text(card.HintKey),
                    Loc.Instance["Symptom_Open"], new RelayCommand(() => OpenCard(card.TitleKey)));
            case SymptomStepKind.Page:
                var page = Views.PageRegistry.Named(step.Id)!;
                var at = Views.PlaceRegistry.At(page.Id);
                return new SymptomStepRow(step.Id, at.Place.Icon, Views.PlaceRegistry.NameOf(at), Text(SearchIndex.PageEntries.FirstOrDefault(e => e.Page == step.Id && e.HintKey is not null).HintKey),
                    Loc.Instance["Symptom_Open"], new RelayCommand(() => OpenPage(page.Id)));
            case SymptomStepKind.TweakGroup:
                return new SymptomStepRow(step.Id, SymbolRegular.Options24, Loc.Instance.Format(afterSettings ? "Symptom_MoreTweaks" : "Symptom_FitTweaks", GroupTitle(step.Id)), Loc.Instance["Symptom_FitHint"],
                    Loc.Instance["Symptom_Open"], new RelayCommand(() => RevealTweakGroup(step.Id)));
            case SymptomStepKind.TweakSet when TweakSet.Find(step.Id) is { } set:
                return new SymptomStepRow(step.Id, SymbolRegular.Options24, Loc.Instance.Format("Symptom_FitSet", set.TitleIn(lang)), Loc.Instance["Symptom_FitHint"],
                    Loc.Instance["Symptom_Open"], new RelayCommand(() => OpenTweakSet(step.Id)));
            case SymptomStepKind.Advice when CatalogData.Current.Symptoms.AdviceOf(step.Id) is { } advice:
                var place = advice.Page is { } name ? Views.PageRegistry.Named(name) : null;
                return new SymptomStepRow(step.Id, SymbolRegular.HandRight24, advice.Title[lang], advice.Text[lang],
                    advice.Settings is not null ? Loc.Instance["Step_SettingsRow"] : place is not null ? Loc.Instance["Symptom_Open"] : null,
                    advice.Settings is { } settings ? new RelayCommand(() => OpenWindowsSettings(settings)) : place is not null ? new RelayCommand(() => OpenPage(place.Id)) : null);
            case SymptomStepKind.Windows when CatalogData.Current.WindowsSettings.Settings.FirstOrDefault(s => s.Id == step.Id) is { } setting:
                return new SymptomStepRow(step.Id, SymbolRegular.HandRight24, setting.Title[lang], setting.Text[lang], Loc.Instance["Step_SettingsRow"], new RelayCommand(() => OpenWindowsSettings(setting.Uri)));
            default:
                return null;
        }

        static string? Text(string? key) => key is null ? null : Loc.Instance[key];

        // Everyday words of the simple view for a test whose name is a technical term; most have one name for both views.
        string? Plain(string? key) => !FullView && key is not null && Loc.Instance[key + "Plain"] is var text && text != key + "Plain" ? text : null;
    }

    /// <summary>The result about game access in the details, at its steps or at the top.</summary>
    private void ShowGameAccess(bool atSteps)
    {
        if (GameAccess is not { } row) return;
        if (atSteps) ShowSteps(row);
        else SelectedItem = row;
    }

    /// <summary>Only opens the page of Windows Settings, as the signed-in user; Tunero changes nothing there.</summary>
    private void OpenWindowsSettings(string address)
    {
        if (!_system.Launch.OpenAsUser(address, null, _services.Elevation)) ShowResult(Loc.Instance["Tweak_SettingsNotOpened"], InfoBarSeverity.Warning);
    }

    /// <summary>The page with this card, which comes into view as from the search: by the title key of its entry in <see cref="SearchIndex.PageEntries"/>.</summary>
    [RelayCommand]
    private void OpenCard(string titleKey)
    {
        var card = SearchIndex.PageEntries.First(e => e.TitleKey == titleKey);
        var page = Views.PageRegistry.Named(card.Page)!;
        SelectedItem = null;
        if (page.Tabs?.TabOf(titleKey) is { } tab) page.Tabs.Set(this, tab);
        if (page.Id == Page.Tools) Tools.Reveal(titleKey);
        CurrentPage = page.Id;
        PlaceWanted?.Invoke(this, new SearchResult(card.Kind, card.Page, titleKey, Loc.Instance[titleKey], "", 0, null));
    }
}
