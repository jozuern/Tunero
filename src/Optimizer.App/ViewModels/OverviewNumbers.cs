using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>What a row of "To do" is about.</summary>
public enum TodoKind
{
    /// <summary>A problem the user solves, with the steps of its page.</summary>
    OwnStep,

    /// <summary>A problem Tunero can solve, but not in one go with the rest: the user looks at it first.</summary>
    Decision,

    /// <summary>A setting that works against what the PC is used for.</summary>
    Against,

    /// <summary>What Tunero can improve, all of it in one row.</summary>
    Settings,
}

/// <summary>A row of "To do", before it has words.</summary>
/// <param name="Weight">0 to 5, as the ratings.</param>
/// <param name="Problem">The problem of an own step or a decision.</param>
/// <param name="Item">The change a decision is about; null where the problem's own fix is meant.</param>
/// <param name="Setting">What works against the goal.</param>
internal sealed record TodoEntry(TodoKind Kind, int Weight, Finding? Problem = null, RecommendedItem? Item = null, ProfiledTweak? Setting = null);

/// <summary>
/// Every number of the Overview, counted once from the results, the plan and the settings: the sentence at the top, the list
/// "To do" under it, the bars and filters of the checks and the badge in the navigation all read it from here. Two places
/// that counted for themselves disagreed before ("3 problems" over a list of five).
/// </summary>
internal sealed class OverviewNumbers
{
    public static readonly OverviewNumbers None = new([], new RecommendationPlan([], []), [], _ => false);

    /// <param name="findings">The results as the profile sees them, without the ignored ones.</param>
    /// <param name="plan">What the checklist applies and leaves out.</param>
    /// <param name="tweaks">Every tweak as the profile sees it: the ones that work against it count.</param>
    /// <param name="hasFix">Whether Tunero can fix this problem itself (asked only for a problem the plan does not know).</param>
    /// <param name="hidden">How many problems the profile leaves out.</param>
    /// <param name="settled">Whether a problem asks nothing of the user any more (<see cref="ScanState.SettledOf"/>): it stands with the notes.</param>
    public OverviewNumbers(IReadOnlyList<Finding> findings, RecommendationPlan plan, IEnumerable<ProfiledTweak> tweaks, Func<Finding, bool> hasFix, int hidden = 0, Func<Finding, bool>? settled = null)
    {
        Hidden = hidden;
        var results = findings.Select(f => (Finding: f, Result: CheckResults.Of(f, CatalogData.Current.Guide) is CheckResult.Problem && settled?.Invoke(f) == true ? CheckResult.Note : CheckResults.Of(f, CatalogData.Current.Guide))).ToList();
        IReadOnlyList<Finding> With(CheckResult result) => results.Where(r => r.Result == result).Select(r => r.Finding).ToList();
        Problems = With(CheckResult.Problem).OrderByDescending(f => f.Critical).ThenByDescending(Weight).ThenByDescending(IsStability).ToList();
        Notes = With(CheckResult.Note).OrderByDescending(f => f.Impact ?? 0).ToList();
        Reading = With(CheckResult.Reading);
        Unread = With(CheckResult.Unread);
        Passed = With(CheckResult.Passed);

        Settings = plan.Items;
        Against = [.. tweaks.Where(p => p.Flagged).OrderBy(p => p.Impact)];
        var (own, decisions, taken) = (new List<Finding>(), new List<TodoEntry>(), new HashSet<RecommendedItem>());
        foreach (var f in Problems.Where(f => !plan.Items.Any(i => i.Solves(f))))
        {
            // One change can solve two problems: one row, for the more important one.
            if (plan.Excluded.FirstOrDefault(i => i.Solves(f)) is { } item)
            {
                if (taken.Add(item)) decisions.Add(new TodoEntry(TodoKind.Decision, Weight(f), f, item));
            }
            // A fix that sets back what somebody may have set on purpose: no part of the plan, and nothing the user does by hand.
            else if (hasFix(f)) decisions.Add(new TodoEntry(TodoKind.Decision, Weight(f), f));
            else own.Add(f);
        }
        OwnSteps = own;
        UpToYou = [.. plan.Excluded.Where(i => !taken.Contains(i))];

        var rows = own.Select(f => new TodoEntry(TodoKind.OwnStep, Weight(f), f)).Concat(decisions)
            .Concat(Against.Select(p => new TodoEntry(TodoKind.Against, Math.Min(5, -p.Impact), Setting: p))).ToList();
        NeedsYou = rows.Count;
        // What is only up to the user has no weight: it asks for nothing.
        if (Settings.Count + UpToYou.Count > 0) rows.Add(new TodoEntry(TodoKind.Settings, Settings.Select(i => i.Impact).DefaultIfEmpty(-1).Max()));
        Todo = [.. rows.OrderByDescending(r => r.Problem?.Critical == true).ThenByDescending(r => r.Weight).ThenByDescending(r => r.Problem is { } f && IsStability(f)).ThenBy(r => r.Kind)];
    }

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

    /// <summary>The problems a change of the plan solves.</summary>
    public IReadOnlyList<Finding> SolvedBy(RecommendedItem item) => Problems.Where(item.Solves).ToList();

    /// <summary>The problems the user solves, with the steps of their page.</summary>
    public IReadOnlyList<Finding> OwnSteps { get; }

    /// <summary>What Tunero can improve with one confirmation.</summary>
    public IReadOnlyList<RecommendedItem> Settings { get; }

    /// <summary>Recommended changes that solve no problem and are decided one by one, for example because one is risky.</summary>
    public IReadOnlyList<RecommendedItem> UpToYou { get; }

    /// <summary>Settings that work against the profile, the worst first.</summary>
    public IReadOnlyList<ProfiledTweak> Against { get; }

    /// <summary>"To do", the most important first. Of two alike, what only the user can do comes before what Tunero does.</summary>
    public IReadOnlyList<TodoEntry> Todo { get; }

    /// <summary>"2 things need you": the rows of <see cref="Todo"/> without the one for what Tunero can improve.</summary>
    public int NeedsYou { get; }

    /// <summary>Problems this profile leaves out, because they only matter for another one.</summary>
    public int Hidden { get; }

    /// <summary>One bar each.</summary>
    public int Checks => Problems.Count + Notes.Count + Reading.Count + Unread.Count + Passed.Count;

    public IReadOnlyList<Finding> Of(CheckResult result) => result switch
    {
        CheckResult.Problem => Problems,
        CheckResult.Note => Notes,
        CheckResult.Reading => Reading,
        CheckResult.Unread => Unread,
        _ => Passed,
    };
}
