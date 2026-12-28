using System.Globalization;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Platform;
using Optimizer.Core.Setups;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

/// <summary>
/// The verbs that name what they mean: <c>--set</c> and <c>--undo</c> single changes, <c>--setup</c> a setup, and
/// <c>--list</c>, which says what there is to name. A name or a number that cannot be meant stops the run before anything
/// changes. What is named but does not fit this PC is left out by name while the rest runs, and the exit code is then
/// <see cref="SomeFailed"/>: <see cref="Done"/> means that everything named is as asked for.
/// </summary>
public static partial class CommandLineApply
{
    /// <summary>--set or --undo names a change this version does not know, or --setup a setup that is not there.</summary>
    public const int UnknownName = 15;
    /// <summary>--set has a number that the change does not take.</summary>
    public const int NumberRefused = 16;

    /// <param name="list">The value of --set: ids with commas between them, each with "=number" where another one than the recommended is wanted.</param>
    /// <param name="allow">The value of --allow, or null.</param>
    public static async Task<int> SetAsync(string list, AppServices services, CliLog? log, bool withoutRestorePoint, string? allow = null)
    {
        var report = new CliReport("--set");
        var (allowed, unknown) = CliAllow.Parse(allow);
        var changes = new List<SetupChange>();
        var code = unknown is not null ? UnknownAllow(report, unknown)
            : ReadChanges(list, TweakCatalog.Current, changes, report) is { } refused ? refused
            : await Locked(services, report.Lines, async () =>
                CannotChange(services, report) ?? await SetCoreAsync(services, (await ScanAsync(services)).Facts, changes, allowed, withoutRestorePoint, report));
        Finish(report, code, log, services);
        return code;
    }

    /// <summary>The changes --set names, or the exit code of a list with a name or number that is none; the report then says each.</summary>
    internal static int? ReadChanges(string list, TweakCatalog catalog, List<SetupChange> changes, CliReport report)
    {
        int? refused = null;
        foreach (var part in Parts(list))
        {
            var at = part.IndexOf('=', StringComparison.Ordinal);
            var (id, number) = at < 0 ? (part, null) : (part[..at].TrimEnd(), part[(at + 1)..].TrimStart());
            if (Find(catalog, id) is not { } t)
            {
                report.Lines.Add(Loc.Instance.Format("Cli_UnknownTweak", id));
                refused = UnknownName;
                continue;
            }
            if (number is null)
            {
                // Named, not left open: a change that is on with another number is not "already like this".
                changes.Add(new SetupChange(t.Id, t.RecommendedValue));
                continue;
            }
            if (long.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && t.Value?.Accepts(value) == true)
            {
                changes.Add(new SetupChange(t.Id, value));
                continue;
            }
            report.Lines.Add(t.Value is { } range ? Loc.Instance.Format("Cli_NumberRefused", t.Id, number, range.Min, range.Max) : Loc.Instance.Format("Cli_NoNumber", t.Id, number));
            refused ??= NumberRefused;
        }
        if (changes.Count > 0 || refused is not null) return refused;
        report.Lines.Add(Loc.Instance.Format("Cli_UnknownTweak", list));
        return UnknownName;
    }

    private static string[] Parts(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The change of an id, also typed in other upper and lower case.</summary>
    private static TweakDefinition? Find(TweakCatalog catalog, string id) =>
        ChangeTransfer.Resolve(catalog, id) ?? catalog.Visible.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The exit code of a run that may not change this PC, or null.</summary>
    private static int? CannotChange(AppServices services, CliReport report)
    {
        if (NoAdministrator(services, report)) return NotElevated;
        return StoppedBySearch(services, report) ? SearchRuns : null;
    }

    private static bool NoAdministrator(AppServices services, CliReport report)
    {
        if (services.Elevation.IsElevated) return false;
        report.Lines.Add(Loc.Instance["Cli_NotElevated"]);
        return true;
    }

    /// <summary>--set after its scan: sorted, applied and reported like the changes of a file, but every one left out is named.</summary>
    internal static async Task<int> SetCoreAsync(AppServices services, Facts facts, IReadOnlyList<SetupChange> changes, CliAllow allow, bool withoutRestorePoint, CliReport report)
    {
        // The last one counts when an id is there twice.
        var plan = SetupPlan.Read(new Setup("", changes.Reverse().ToList()), services.Engine, services.Catalog, facts).Apply;
        // A switch to a setup also brings back the user's own numbers that another one replaced; nobody named those here.
        bool Named(TweakDefinition t) => changes.Any(c => c.TweakId == t.Id);
        plan = plan with { Together = [.. plan.Together.Where(Named)], OneByOne = [.. plan.OneByOne.Where(Named)] };
        return AsAsked(await ApplyPlanAsync(services, facts, plan, allow, withoutRestorePoint, null, report, nameSkipped: true), report);
    }

    /// <param name="name">A setup of this PC, or one to start from, by its id or name.</param>
    public static async Task<int> SetupAsync(string name, AppServices services, CliLog? log, bool withoutRestorePoint, string? allow = null)
    {
        var report = new CliReport("--setup");
        var (allowed, unknown) = CliAllow.Parse(allow);
        var code = unknown is not null ? UnknownAllow(report, unknown) : await Locked(services, report.Lines, async () =>
        {
            if (CannotChange(services, report) is { } stopped) return stopped;
            if (FindSetup(name, services, report) is not { } setup) return UnknownName;
            return await SwitchCoreAsync(services, (await ScanAsync(services)).Facts, setup, allowed, withoutRestorePoint, report);
        });
        Finish(report, code, log, services);
        return code;
    }

    private static SetupStore SetupsOf(AppServices services) => new(services.Store, services.Catalog, AppInfo.Text, services.Os.BuildString);

    /// <summary>One of the user's own, or a suggestion by its name in any language; null when there is none.</summary>
    internal static Setup? SetupNamed(string name, AppServices services) => SetupsOf(services).Get(name) ?? StarterSetup.Find(name)?.ToSetup(Loc.Instance.Language);

    internal static Setup? FindSetup(string name, AppServices services, CliReport report)
    {
        var lang = Loc.Instance.Language;
        if (SetupNamed(name, services) is { } found) return found;
        var store = SetupsOf(services);
        report.Lines.Add(Loc.Instance.Format("Cli_UnknownSetup", name, string.Join(", ", store.All().Select(s => s.Name).Concat(StarterSetup.All.Select(s => s.NameIn(lang))).Distinct(StringComparer.OrdinalIgnoreCase))));
        return null;
    }

    /// <summary>--setup after its scan: the switch of the window, then what --allow covers; the rest is named for the app.</summary>
    internal static async Task<int> SwitchCoreAsync(AppServices services, Facts facts, Setup setup, CliAllow allow, bool withoutRestorePoint, CliReport report)
    {
        var plan = SetupPlan.Read(setup, services.Engine, services.Catalog, facts);
        var allowed = plan.Apply.OneByOne.Where(allow.Covers).ToList();
        var inApp = plan.Apply.OneByOne.Except(allowed).ToList();
        foreach (var s in plan.Apply.Skipped) report.Skipped(s);
        var options = new ApplyOptions { ContinueWithoutRestorePoint = withoutRestorePoint, Setup = setup.Name };
        var outcome = await services.Session.SwitchSetupAsync(plan with { Apply = plan.Apply with { OneByOne = allowed } }, facts, options, () => RestorePointChoice.Cancel);
        ReportUndone(outcome.Undone, report);
        List<BatchItemResult>? more = null;
        if (!outcome.Cancelled && outcome.Refused is null && !outcome.Applied.StoppedForRestorePoint)
        {
            foreach (var r in outcome.Applied.Results) report.Applied(r.Tweak, r.Result);
            more = await ApplyAllowedAsync(services, facts, allowed, options, report);
        }
        if (more is null)
        {
            report.Lines.Add(Loc.Instance["Cli_NoRestorePoint"]);
            return NoRestorePoint;
        }
        services.Session.NoteSwitched(setup.Name);
        foreach (var t in inApp) report.NeedsApp(t);
        var all = new BatchOutcome([.. outcome.Applied.Results, .. more]);
        if (plan.Undo.Count > 0) report.Lines.Add(Loc.Instance.Format("Cli_UndoSummary", outcome.Undone.Undone, outcome.Undone.Failed));
        report.Lines.Add(Loc.Instance.Format("Cli_Summary", all.Applied, all.Failed, all.Skipped + inApp.Count + plan.Apply.SetByPolicy, plan.Apply.AlreadyOn, plan.Apply.NotForThisPc, plan.Apply.Unknown));
        return AsAsked(Done, report, setup: true);
    }

    /// <param name="list">The value of --undo: ids with commas between them.</param>
    public static async Task<int> UndoAsync(string list, AppServices services, CliLog? log)
    {
        var report = new CliReport("--undo");
        var code = await Locked(services, report.Lines, () => UndoNamedAsync(list, services, report));
        Finish(report, code, log, services);
        return code;
    }

    private static async Task<int> UndoNamedAsync(string list, AppServices services, CliReport report)
    {
        if (NoAdministrator(services, report)) return NotElevated;
        var lang = Loc.Instance.Language;
        var undo = new List<(TweakDefinition Tweak, DateTimeOffset Applied)>();
        var nothing = new List<TweakDefinition>();
        var parts = Parts(list);
        var unknown = parts.Length == 0 ? [list] : new List<string>();
        foreach (var id in parts.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // The backup knows the changes that are in no catalog: a service, a startup entry, a game's setting.
            var backup = services.Store.Get(id);
            if ((backup is null ? Find(services.Catalog, id) : services.Engine.Resolve(backup)) is not { } t) unknown.Add(id);
            else if (backup is null && !services.Store.Exists(t.Id)) nothing.Add(t);
            else undo.Add((t, backup?.LastApplied ?? default));
        }
        if (unknown.Count > 0)
        {
            report.Lines.AddRange(unknown.Select(id => Loc.Instance.Format("Cli_UnknownTweak", id)));
            return UnknownName;
        }
        foreach (var t in nothing)
        {
            var title = ChangeRunner.TitleOf(t, lang);
            var other = services.Store.HeldByAnotherAccount(t.Id);
            var text = other ? $"{title}: {Labels.Current.Get(lang, "block.otherAccount")}" : Loc.Instance.Format("Cli_NothingToUndo", title);
            report.Lines.Add(text);
            report.Items.Add(new CliItem("change", t.Id, title, other ? "notUndone" : CliReport.Word(ApplyOutcome.NothingToDo)) { Text = text });
        }
        // The newest change first: an older one may have been the state it was made on.
        var outcome = await services.Session.UndoSetAsync(undo.OrderByDescending(u => u.Applied).Select(u => u.Tweak).ToList());
        ReportUndone(outcome, report);
        report.Lines.Add(Loc.Instance.Format("Cli_UndoSummary", outcome.Undone, outcome.Failed));
        return AsAsked(Done, report);
    }

    /// <summary>
    /// <see cref="SomeFailed"/> when something named is not as asked for, whatever the reason: a script that names a change
    /// wants to know. What was that way before counts as done. A <paramref name="setup"/> is one list for different PCs: what
    /// does not exist on this one is named in the log and is no failure, or the same switch would end with 1 here every time.
    /// </summary>
    private static int AsAsked(int code, CliReport report, bool setup = false) =>
        code == Done && report.Items.Any(i => i.Result is not ("applied" or "appliedIneffective" or "nothingToDo" or "undone") && i.Reason != CliReport.Word(SkipReason.AlreadySet)
            && !(setup && i.Reason == CliReport.Word(SkipReason.NotForThisPc))) ? SomeFailed : code;

    /// <summary>--list: every change of the catalog with what --set needs to know of it. It reads and changes nothing.</summary>
    public static async Task<int> ListAsync(AppServices services, CliLog? log)
    {
        var report = new CliReport("--list");
        var code = await Guarded(report.Lines, async () =>
        {
            List((await ScanAsync(services)).States, services.Engine.CompareWithDefault, report);
            return Done;
        });
        Finish(report, code, log, services);
        return code;
    }

    internal static void List(IReadOnlyList<TweakStatus> states, Func<TweakDefinition, DefaultMatch> compare, CliReport report)
    {
        var lang = Loc.Instance.Language;
        List<string[]> rows = [[.. new[] { "Id", "State", "Risk", "Restart", "Number", "Title" }.Select(c => Loc.Instance[$"Cli_List{c}"])]];
        foreach (var s in states)
        {
            var range = s.Tweak.Value;
            rows.Add([s.Tweak.Id, CliReport.StateText(s, lang), Labels.Current.Get(lang, $"risk.{s.Tweak.EffectiveRisk}"), s.Tweak.Restart ? Loc.Instance["Cli_ListRestartYes"] : "",
                range is null ? "" : s.CurrentValue is { } now && range.Accepts(now) ? $"{range.Text(lang, now)} ({range.RangeText(lang)})" : $"({range.RangeText(lang)})",
                ChangeRunner.TitleOf(s.Tweak, lang)]);
            report.StatusItem(s, compare(s.Tweak));
        }
        var widths = Enumerable.Range(0, rows[0].Length - 1).Select(c => rows.Max(r => r[c].Length)).ToList();
        report.Lines.AddRange(rows.Select(r => string.Join("  ", r.Select((text, c) => c < widths.Count ? text.PadRight(widths[c]) : text))));
        report.Lines.Add("");
        report.Lines.Add(StatusSummary(states));
    }

    /// <summary>--help: every verb and switch with one line each.</summary>
    internal static int Help(CliLog? log)
    {
        var report = new CliReport(CommandLineVerbs.Help);
        report.Lines.AddRange(HelpLines());
        Finish(report, Done, log, null);
        return Done;
    }

    internal static IReadOnlyList<string> HelpLines()
    {
        List<(string Usage, string Name)> rows = [.. CommandLineVerbs.Verbs.OrderBy(v => v.Help).Select(v => (v.Usage, v.Name)), .. CommandLineVerbs.Switches.Select(s => (s.Usage, s.Name))];
        var width = rows.Max(r => r.Usage.Length);
        return
        [
            Loc.Instance.Format("Cli_HelpTitle", AppInfo.Text), "",
            .. rows.Select(r => $"  {r.Usage.PadRight(width)}  {Loc.Instance[HelpKey(r.Name)]}"), "",
            Loc.Instance.Format("Cli_HelpMore", $"https://github.com/{Optimizer.Core.Updates.ReleaseCheck.Repository}/blob/main/docs/command-line.md"),
        ];
    }

    /// <summary>The text of a switch: "--apply-recommended" is Cli_Help_ApplyRecommended.</summary>
    internal static string HelpKey(string name) => "Cli_Help_" + string.Concat(name.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
}
