using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>A finding/advisor item as shown in the list and the inspector, in the current language.</summary>
public sealed class FindingItemViewModel : InspectorItem
{
    /// <param name="goal">
    /// The active profile's goal ("gaming", "battery", ...): names what the impact is measured on and picks the page's
    /// sentences for it (an office PC gets none about frame rates).
    /// </param>
    /// <param name="steps">What this PC has for a next step; null: no maker's program and no way into the BIOS (tests).</param>
    /// <param name="settled">Why a problem asks nothing of the user any more (<see cref="ScanState.SettledOf"/>): the row then looks like a note.</param>
    public FindingItemViewModel(Finding finding, string lang, TweakDefinition? fix = null, string goal = "gaming", StepFacts? steps = null, Settled? settled = null)
    {
        Finding = finding;
        Fix = fix;
        Settled = settled;
        SettledText = settled is null ? null : Loc.Instance.Format($"Settled_{settled.By}", VisitText.Day(settled.At.LocalDateTime, DateTime.Now));
        var labels = Labels.Current;
        var page = DocStore.GetOrEnglish(finding.Id, lang);
        Title = TitleOf(finding, lang);
        Summary = finding.StillReading ? Loc.Instance["Scan_StillReadingDetails"] : page is null ? "" : DateText.Regional(DocStore.Summary(page, finding, goal));
        var heading = Title;
        // A result that is only worth a look has the button when it brings its own fix: its page tells the user to press it.
        // A catalog tweak that is merely linked to such a result is no advice.
        var hasFix = fix is not null && (finding.Status == FindingStatus.Problem || finding.Status == FindingStatus.Info && finding.Fix is not null);
        // Another profile or Expert mode can change both without a new scan.
        DocumentKey = $"{KeyOf(finding)}|{goal}|{hasFix}|{finding.StillReading}";
        // Its page says what to do about a check that could not run: too early while the PC may still answer.
        MarkdownFactory = () => finding.StillReading ? $"# {heading}\n\n{Loc.Instance["Scan_StillReadingDetails"]}"
            : page is null ? $"# {finding.Id}\n\n{Loc.Instance["Details_NoPage"]}"
            : $"# {heading}\n\n" + DateText.Regional(DocStore.RenderFinding(page, finding, labels, goal, hasFix));
        // A fact with nothing to do counts as passed, and its row says so: "worth a look" stood in the list of passed checks.
        var status = settled is not null ? FindingStatus.Info : CheckResults.Of(finding, CatalogData.Current.Guide) == CheckResult.Passed ? FindingStatus.Ok : finding.Status;
        StatusText = finding.StillReading ? Loc.Instance["Scan_StillReading"] : labels.Get(lang, $"status.{status}");
        Status = finding.StillReading ? StatusIcons.Reading : status.ToString();
        // Outside the gaming profiles a result has one effect, the profile's goal: "Affects: everyday use" on every row said
        // nothing per row (as on the tweak rows). The rating mark's tooltip names the goal.
        IReadOnlyList<string> effects = goal == DocStore.DefaultGoal ? finding.Effects : [];
        EffectsText = string.Join(", ", effects.Where(e => e != Effect.Prerequisite || finding.Impact is null).Select(e => labels.Get(lang, $"effect.{e}")));
        // Nothing was found where nothing could be read: bars on such a row made it look like the worst result.
        // A rating of 0 says nothing the row does not say already, and next to "worth a look" it read as "not important".
        var rated = finding.Impact is > 0 && !finding.Critical && finding.Status is not (FindingStatus.Unsupported or FindingStatus.Unknown);
        Impact = rated ? Math.Clamp(finding.Impact!.Value, 0, 5) : null;
        ImpactText = Impact is { } i ? ImpactNames.InWords(i) : "";
        ImpactTooltip = Impact is { } j ? Loc.Instance.Format("Impact_TooltipGoal", labels.Get(lang, $"effect.{goal}"), j) : "";
        CriticalText = finding.Critical ? Loc.Instance["Impact_Critical"] : null;
        // "No FPS effect" and "Needed to start games" are not things a finding affects: they stand without "Affects:".
        var plain = effects.All(e => e is Effect.None or Effect.Prerequisite);
        // The impact is the row's rating mark, not words in this line (as on tweak rows); "Critical" has no mark and stays.
        var rowImpact = CriticalText ?? "";
        Rating = Impact;
        MetaText = plain
            ? string.Join(". ", new[] { Meta(StatusText, rowImpact, ""), EffectsText }.Where(x => x.Length > 0))
            : Meta(StatusText, rowImpact, EffectsText);
        if (hasFix)
        {
            ActionText = RowActionText = Loc.Instance["Fix_Apply"];
            RowActionLabel = $"{ActionText}: {Title}";
        }
        // Every problem has one next step to click: the place where it is solved (a page of this app or of Windows, the
        // maker's program or download page), or its steps in the details.
        else if (NextStepButton.For(finding, CatalogData.Current, steps ?? StepFacts.None) is { } next)
        {
            NextStep = next;
            ActionText = next.PaneText;
            RowActionText = next.RowText;
            RowActionLabel = $"{next.RowLabel}: {Title}";
        }
        // "Tunero can do this" only where it can: with a Fix button on the row, or on a page of the app the guide names.
        if (CatalogData.Current.Guide.For(finding) is { } guide && (guide.Who != FixPlace.Tunero || hasFix || guide.Next?.Page is not null))
        {
            EffortText = FindingGuide.Line(guide, labels, lang);
            Note = string.Join(" ", new[] { EffortText, FindingGuide.RiskLine(guide, finding, labels, lang), Loc.Instance["Details_TimeIsEstimate"] }.Where(x => x.Length > 0));
        }
        if (SettledText is not null) Note = SettledText;
    }

    /// <summary>The title of a result with what it is about: "Display refresh rate below its maximum: DELL S2721DGF".</summary>
    internal static string TitleOf(Finding finding, string lang)
    {
        var title = DocStore.GetOrEnglish(finding.Id, lang) is { } page ? DocStore.Title(page, finding) : finding.Id;
        var subject = finding.Subject is { } own ? Labels.Current.Value(lang, own) : null;
        return subject is { Length: > 0 } s && !title.Contains(s, StringComparison.OrdinalIgnoreCase) ? $"{title}: {s}" : title;
    }

    /// <summary>
    /// "In the BIOS, about 10 minutes, free.": where the fix happens, how long it takes and whether it costs money, under the
    /// row's text. Null when there is nothing to do. The details add what can go wrong (<see cref="InspectorItem.Note"/>).
    /// </summary>
    public string? EffortText { get; }

    /// <summary>Where the button leads when it does not fix the result itself; null with a Fix button, and without any.</summary>
    public NextStepButton? NextStep { get; }

    /// <summary>
    /// The button on the row: the short text of <see cref="NextStep"/> ("Settings"), or Fix. The details have their own
    /// (<see cref="InspectorItem.ActionText"/>): "Show steps" is nothing to press where the steps are.
    /// </summary>
    public string? RowActionText { get; }

    /// <summary>What a screen reader says for that button: "Settings" alone does not tell which row it belongs to.</summary>
    public string? RowActionLabel { get; }

    public bool HasRowAction => RowActionText is not null;

    /// <summary>The button leads somewhere and fixes nothing itself: drawn without the accent.</summary>
    public override bool OnlyLeads => NextStep is not null;

    public Finding Finding { get; }

    /// <summary>One-click fix for this finding (runtime fix or catalog tweak), if any.</summary>
    public TweakDefinition? Fix { get; }

    public bool IsProblem => Finding.Status == FindingStatus.Problem;

    public Settled? Settled { get; }

    /// <summary>"You did this on December 3. ...": why the problem is not on the user's list; null when it is, and for everything else.</summary>
    public string? SettledText { get; }

    /// <summary>A step of the user's own that is still open: the details ask whether it is done.</summary>
    public bool OffersDone => IsProblem && Settled is null && !IsIgnored && Fix is null;

    /// <summary>The details lead back from "I have done this", or from an undone change.</summary>
    public bool OffersPutBack => Settled is not null;

    public string PutBackText => Loc.Instance[Settled?.By == SettledBy.TakenBack ? "Tweak_RecommendAgain" : "Step_PutBack"];

    /// <summary>
    /// The row keeps the button's place even without a button of its own: another row of its list has one, and the
    /// rating marks of a list stand in one column. Set before the row is added to its list.
    /// </summary>
    public bool ReservesActionColumn
    {
        get => _reservesActionColumn || HasRowAction;
        set => _reservesActionColumn = value;
    }

    private bool _reservesActionColumn;

    /// <summary>A result the user can ignore: a problem, a note or an unknown on the Overview (not a passed check).</summary>
    public bool CanIgnore => IgnoredResults.CanIgnore(Finding);

    /// <summary>"Shown again: it got worse since you ignored it on December 3", or that it happened again after the user solved it: why it is back; null otherwise.</summary>
    public string? ShownAgainText { get; init; }

    public override string SpokenText => Sentences(MetaText, ImpactText, SettledText ?? Summary, EffortText, ShownAgainText);

    /// <summary>Listed under "Ignored": the details pane offers Stop ignoring instead.</summary>
    public bool IsIgnored { get; init; }

    public bool OffersIgnore => CanIgnore && !IsIgnored;

    public string IgnoreText => Loc.Instance["Findings_Ignore"];
    public string StopIgnoringText => Loc.Instance["Findings_StopIgnoring"];
    public override string Key => KeyOf(Finding);
    public override string? PageId => Finding.Id;
    protected override string DocumentKey { get; }

    /// <summary>The <see cref="Key"/> of the row for <paramref name="finding"/>.</summary>
    internal static string KeyOf(Finding finding) => "finding:" + finding.Key;
}
