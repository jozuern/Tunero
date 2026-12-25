using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Every number of the Overview, counted once from the results, the plan and the settings: the sentence, the bars, the
/// filters, the lists, the badge in the navigation and the readiness score all read it from here. Two places that counted
/// for themselves disagreed before ("3 problems" over a list of five).
/// </summary>
internal sealed class OverviewNumbers
{
    public static readonly OverviewNumbers None = new([], new RecommendationPlan([], []), [], _ => false);

    /// <param name="findings">The results as the profile sees them, without the ignored ones.</param>
    /// <param name="plan">What the checklist applies and leaves out.</param>
    /// <param name="tweaks">Every tweak as the profile sees it: the ones that work against it count.</param>
    /// <param name="hasFix">Whether Tunero can fix this problem itself (asked only for a problem the plan does not know).</param>
    /// <param name="hidden">How many problems the profile leaves out.</param>
    public OverviewNumbers(IReadOnlyList<Finding> findings, RecommendationPlan plan, IEnumerable<ProfiledTweak> tweaks, Func<Finding, bool> hasFix, int hidden = 0)
    {
        Hidden = hidden;
        var results = findings.Select(f => (Finding: f, Result: CheckResults.Of(f, CatalogData.Current.Guide))).ToList();
        IReadOnlyList<Finding> With(CheckResult result) => results.Where(r => r.Result == result).Select(r => r.Finding).ToList();
        Problems = With(CheckResult.Problem).OrderByDescending(f => f.Critical).ThenByDescending(Weight).ThenByDescending(IsStability).ToList();
        Notes = With(CheckResult.Note).OrderByDescending(f => f.Impact ?? 0).ToList();
        Reading = With(CheckResult.Reading);
        Unread = With(CheckResult.Unread);
        Passed = With(CheckResult.Passed);

        var inPlan = plan.Items.Concat(plan.Excluded).ToList();
        // A fix belongs to the problem it solves, which is counted already; one change can solve two of them.
        var alone = inPlan.Where(i => SolvedBy(i).Count == 0).ToHashSet();
        Recommended = alone.Count;
        Applicable = Problems.Count(f => plan.Items.Any(i => Solves(i, f))) + plan.Items.Count(alone.Contains);
        Against = tweaks.Count(p => p.Flagged);
        var outside = Problems.Where(f => !inPlan.Any(i => Solves(i, f))).ToLookup(hasFix);
        FixedAlone = outside[true].ToList();
        OwnSteps = outside[false].ToList();

        Score = ReadinessScore.Compute(findings);
        Deductions = ReadinessScore.Parts(findings);
    }

    private static bool Solves(RecommendedItem item, Finding f) =>
        item.FixesFinding?.Key == f.Key || (f.Fix is { } own ? own.Id == item.Tweak.Id : item.Tweak.Fixes.Contains(f.Id));

    /// <summary>Missing protection has no rating: among the problems it stands with those of a medium impact.</summary>
    private static int Weight(Finding f) => f.Kind == FindingKind.Protection ? 3 : f.Impact ?? 0;

    /// <summary>A PC that crashes or a drive that fails comes before a lost frame of the same rating.</summary>
    private static bool IsStability(Finding f) => f.Effects.Contains(Effect.Stability) || f.Id == Core.Findings.Checks.DiskHealthCheck.Id;

    /// <summary>The first is the one to start with: critical, then by impact.</summary>
    public IReadOnlyList<Finding> Problems { get; }

    /// <summary>Worth a look, the highest rating first.</summary>
    public IReadOnlyList<Finding> Notes { get; }

    /// <summary>The checks whose part has not answered yet.</summary>
    public IReadOnlyList<Finding> Reading { get; }

    /// <summary>The checks that could not be read.</summary>
    public IReadOnlyList<Finding> Unread { get; }
    public IReadOnlyList<Finding> Passed { get; }

    /// <summary>The problems a line of the plan solves.</summary>
    public IReadOnlyList<Finding> SolvedBy(RecommendedItem item) => Problems.Where(f => Solves(item, f)).ToList();

    /// <summary>The problems the user solves, with the steps of their page.</summary>
    public IReadOnlyList<Finding> OwnSteps { get; }

    /// <summary>Problems with a fix the plan leaves to a decision of its own (values that somebody may have set on purpose).</summary>
    public IReadOnlyList<Finding> FixedAlone { get; }

    /// <summary>How many of the <see cref="Improvements"/> the checklist takes care of with every line ticked.</summary>
    public int Applicable { get; }

    /// <summary>Recommended changes that solve no listed problem, also those that are applied one by one.</summary>
    public int Recommended { get; }

    /// <summary>Settings that work against the profile.</summary>
    public int Against { get; }

    /// <summary>"8 things to improve": what the Overview's lists of problems, recommendations and settings against the profile hold.</summary>
    public int Improvements => Problems.Count + Recommended + Against;

    /// <summary>Problems this profile leaves out, because they only matter for another one.</summary>
    public int Hidden { get; }

    /// <summary>One bar each.</summary>
    public int Checks => Problems.Count + Notes.Count + Reading.Count + Unread.Count + Passed.Count;

    /// <summary>Readiness for the profile: 100 minus the <see cref="Deductions"/>.</summary>
    public int Score { get; }
    public IReadOnlyList<ScorePart> Deductions { get; }

    public IReadOnlyList<Finding> Of(CheckResult result) => result switch
    {
        CheckResult.Problem => Problems,
        CheckResult.Note => Notes,
        CheckResult.Reading => Reading,
        CheckResult.Unread => Unread,
        _ => Passed,
    };
}
