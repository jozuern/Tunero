using System.IO;
using System.Text;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;
using Optimizer.Core.Updates;

namespace Optimizer.App.Services;

/// <summary>
/// Changes without the window, for a fresh install or several PCs:
/// <c>--apply &lt;file&gt;</c> applies an exported changes file with the rules of Import (only what is safe to apply
/// together; previews, Expert, boot-critical and anti-cheat sensitive changes need their own confirmation in the app
/// and are listed instead, unless <c>--allow</c> names them, <see cref="CliAllow"/>), <c>--plan &lt;file&gt;</c> says what that
/// would do and <c>--status</c> how every setting stands, both without changing anything, <c>--apply-recommended</c> applies the Overview's recommended list for the profile
/// (<c>--profile &lt;id&gt;</c>, else the saved one), <c>--export &lt;file&gt;</c> writes the changes file the Changes
/// page exports (<c>--include</c> adds its opt-in sections), and <c>--undo-all</c> undoes every
/// change of this app. <c>--set</c>, <c>--undo</c>, <c>--setup</c> and <c>--list</c> are in CommandLineApply.Named.cs. Removed apps in a file are listed by <c>--apply</c> and removed only with
/// <c>--allow remove-apps</c>, since that cannot be undone; programs to install are always left to the app. An apply creates a restore point
/// first, as the window does, and stops when that is not possible unless <c>--no-restore-point</c> is given. A run waits
/// for a change of another Tunero (<see cref="ChangeLock"/>). The result goes to the session log, to the terminal the run was
/// started from (<see cref="CliConsole"/>) and, with <c>--log &lt;file&gt;</c>, to a new file, as text or with <c>--json</c> as JSON (<see cref="CliReport"/>); the exit code says how
/// it went.
/// </summary>
public static partial class CommandLineApply
{
    public const int Done = 0;
    public const int SomeFailed = 1;
    public const int InvalidFile = 2;
    public const int NotElevated = 3;
    public const int NoRestorePoint = 4;
    public const int Busy = 5;
    public const int Error = 6;
    public const int NotSupported = 7;
    /// <summary>The start was refused before anything ran: a profiler variable, or an unsafe data or runtime folder.</summary>
    public const int StartRefused = 8;
    /// <summary>--profile names a profile this version does not know, or one this PC does not offer (a laptop profile on a desktop).</summary>
    public const int UnknownProfile = 9;
    /// <summary>--include names a part the export does not have, or --allow something it does not know.</summary>
    public const int UnknownSection = 10;
    /// <summary>--build-media: the catalog or the build failed (<see cref="CommandLineMedia"/>; stage and reason in the log).</summary>
    public const int MediaBuildFailed = 11;
    /// <summary>A search for the cause of a problem runs (<see cref="CulpritSearch"/>): until it ends nothing new is applied.</summary>
    public const int SearchRuns = 12;
    /// <summary>An elevated run cannot create its --log file, mostly because it is there already: refused before anything runs (<see cref="CommandLineVerbs.RunAsync"/>).</summary>
    public const int LogNotNew = 13;
    /// <summary>The start has a switch this version does not know (<see cref="CommandLineVerbs.Unknown"/>): neither a run nor the window starts.</summary>
    public const int UnknownSwitch = 14;

    /// <summary>The names --include takes, in the order of the Changes page.</summary>
    public static readonly IReadOnlyList<string> Sections = ["apps", "services", "startup", "existing", "installed", "power"];

    /// <summary>Prints the result; <see cref="Program.Main"/> sets it for a run from the command line.</summary>
    internal static Action<string>? Print { get; set; }

    /// <summary>How long a run waits for a change of another Tunero (the window, another run) to finish.</summary>
    public static TimeSpan LockWait { get; set; } = TimeSpan.FromMinutes(5);

    /// <param name="allow">The value of --allow, or null.</param>
    /// <param name="usage">The usage profile saved in the app.</param>
    /// <param name="saveUsage">Saves the profile the file names.</param>
    public static async Task<int> ApplyAsync(string path, AppServices services, CliLog? log, bool withoutRestorePoint, string? allow = null, string? usage = null, Action<string>? saveUsage = null)
    {
        var report = new CliReport("--apply");
        var (allowed, unknown) = CliAllow.Parse(allow);
        var code = unknown is not null ? UnknownAllow(report, unknown)
            : await Locked(services, report.Lines, () => ApplyCoreAsync(path, services, withoutRestorePoint, allowed, usage, saveUsage, report));
        Finish(report, code, log, services);
        return code;
    }

    /// <summary>--plan: what --apply would do with this file and these switches. It reads and changes nothing, so it waits for nobody.</summary>
    public static async Task<int> PlanAsync(string path, AppServices services, CliLog? log, string? allow = null, string? usage = null)
    {
        var report = new CliReport("--plan");
        var (allowed, unknown) = CliAllow.Parse(allow);
        var code = unknown is not null ? UnknownAllow(report, unknown) : await Guarded(report.Lines, async () =>
        {
            if (await ReadAsync(path, report.Lines) is not { } file) return InvalidFile;
            var (pc, plan) = await PlanOfAsync(file, services, usage);
            Describe(plan, allowed, t => BlockOf(services, pc.Facts, t), report);
            return Done;
        });
        Finish(report, code, log, services);
        return code;
    }

    /// <summary>--status: every tweak of the catalog with its state. It reads and changes nothing.</summary>
    public static async Task<int> StatusAsync(AppServices services, CliLog? log)
    {
        var report = new CliReport("--status");
        var code = await Guarded(report.Lines, async () =>
        {
            var pc = await ScanAsync(services);
            Describe(pc.States, services.Engine.CompareWithDefault, report);
            return Done;
        });
        Finish(report, code, log, services);
        return code;
    }

    internal static void Describe(IReadOnlyList<TweakStatus> states, Func<TweakDefinition, DefaultMatch> compare, CliReport report)
    {
        foreach (var s in states) report.Status(s, compare(s.Tweak));
        report.Lines.Add(StatusSummary(states));
    }

    private static string StatusSummary(IReadOnlyList<TweakStatus> states) => Loc.Instance.Format("Cli_StatusSummary", states.Count, states.Count(s => s.IsOn), states.Count(s => s.HasBackup));

    /// <summary>The plan of a file as --apply would carry it out, one entry each.</summary>
    /// <param name="block">Why the engine would refuse a change that fits this PC (a conflict with another one), or null.</param>
    internal static void Describe(ImportPlan plan, CliAllow allow, Func<TweakDefinition, string?> block, CliReport report)
    {
        var lang = Loc.Instance.Language;
        int would = 0, inApp = 0;
        void Would(TweakDefinition t)
        {
            var title = ChangeRunner.TitleOf(t, lang);
            if (block(t) is { } why)
            {
                report.Lines.Add(Loc.Instance.Format("Cli_NotAppliedNamed", title, why));
                report.Items.Add(new CliItem("change", t.Id, title, Blocked) { Text = why });
                return;
            }
            would++;
            report.Lines.Add(Loc.Instance.Format("Cli_WouldApply", title));
            report.Items.Add(new CliItem("change", t.Id, title, "wouldApply") { Restart = t.Restart ? true : null });
        }
        foreach (var t in plan.Together) Would(t);
        foreach (var t in plan.OneByOne)
            if (allow.Covers(t)) Would(t);
            else
            {
                inApp++;
                report.NeedsApp(t);
            }
        if (plan.Profile is { } profile)
        {
            report.Lines.Add(Loc.Instance.Format("Cli_WouldSetProfile", ProfileNames.Of(profile)));
            report.Items.Add(new CliItem("profile", profile.Id, ProfileNames.Of(profile), "wouldApply"));
        }
        foreach (var app in plan.Apps)
        {
            var title = app.Entry.Label(lang);
            report.Lines.Add(Loc.Instance.Format(allow.RemoveApps ? "Cli_WouldRemove" : "Cli_NeedsApp", title));
            report.Items.Add(new CliItem("removedApp", app.Entry.Name, title, allow.RemoveApps ? "wouldRemove" : "needsApp"));
            if (allow.RemoveApps) would++;
            else inApp++;
        }
        InstallsInApp(plan, report);
        inApp += plan.Install.Count;
        foreach (var s in plan.Skipped) report.Skipped(s);
        report.Lines.Add(Loc.Instance.Format("Cli_PlanSummary", would, inApp, plan.Skipped.Count));
    }

    private static readonly string Blocked = CliReport.Word(ApplyOutcome.Blocked);

    /// <summary>Programs are never installed without the window: the download starts only after its question there.</summary>
    private static void InstallsInApp(ImportPlan plan, CliReport report)
    {
        if (plan.Install.Count == 0) return;
        report.Lines.Add(Loc.Instance.Format("Cli_InstallInApp", string.Join(", ", plan.Install.Select(a => a.App.Id))));
        report.Items.AddRange(plan.Install.Select(a => new CliItem("installedApp", a.App.Id, a.App.Name, "needsApp")));
    }

    /// <summary>What would stop the change here besides missing administrator rights, which --apply says on its own.</summary>
    internal static string? BlockOf(AppServices services, Facts facts, TweakDefinition t) =>
        services.Engine.SearchRuns ? ChangeRunner.BlockText(new Block(TweakEngine.SearchBlock), Loc.Instance.Language)
            : services.Engine.Detect(t, facts).Blocks.FirstOrDefault(b => !b.CanOverride && b.ReasonKey != "block.notElevated") is { } b ? ChangeRunner.BlockText(b, Loc.Instance.Language) : null;

    private static int UnknownAllow(CliReport report, string name)
    {
        report.Lines.Add(Loc.Instance.Format("Cli_UnknownAllow", name, string.Join(", ", CliAllow.Names)));
        return UnknownSection;
    }

    /// <param name="profileId">The profile named with --profile; it must exist and fit this PC.</param>
    /// <param name="savedProfileId">The profile saved in the app, used without --profile; none saved, the one that fits this PC best; saved but no longer offered here, Gaming, as in the window.</param>
    /// <param name="ignored">The results ignored in the app: nothing is applied for them, as on the Overview.</param>
    /// <param name="ignoredSteps">How bad they were then: one that got worse since counts again, as on the Overview.</param>
    /// <param name="recommendedAgain">The undone changes the user wants recommended again: the other undone ones are left out, as on the Overview.</param>
    public static async Task<int> ApplyRecommendedAsync(AppServices services, string? profileId, string? savedProfileId, IReadOnlyCollection<string> ignored,
        IReadOnlyCollection<string> ignoredTweaks, CliLog? log, bool withoutRestorePoint, IReadOnlyDictionary<string, IgnoredStep>? ignoredSteps = null,
        IReadOnlyDictionary<string, DateTimeOffset>? recommendedAgain = null)
    {
        var report = new CliReport("--apply-recommended");
        var code = await Locked(services, report.Lines, () => ApplyRecommendedCoreAsync(services, profileId, savedProfileId, ignored, ignoredSteps, ignoredTweaks, recommendedAgain, withoutRestorePoint, report));
        Finish(report, code, log, services);
        return code;
    }

    /// <param name="include">The value of --include: a comma separated list of <see cref="Sections"/>, or null.</param>
    /// <param name="usage">The usage profile saved in the app: it goes into the file.</param>
    public static async Task<int> ExportAsync(string path, AppServices services, CliLog? log, string? include = null, string? usage = null)
    {
        var report = new CliReport("--export");
        var parts = (include ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var code = parts.FirstOrDefault(p => !Sections.Contains(p, StringComparer.OrdinalIgnoreCase)) is { } unknown
            ? Unknown(report.Lines, unknown)
            : await Locked(services, report.Lines, () => ExportCoreAsync(path, services, parts.ToHashSet(StringComparer.OrdinalIgnoreCase), usage, report.Lines));
        Finish(report, code, log, services);
        return code;
    }

    /// <summary>--reapply (the re-apply task, <see cref="ReapplyTask"/>): applies again what Windows reset.</summary>
    public static async Task<int> ReapplyAsync(AppServices services, CliLog? log)
    {
        var report = new CliReport(ReapplyTask.Argument);
        var code = await Locked(services, report.Lines, async () =>
        {
            var done = await ReapplyCoreAsync(services, report);
            await RenewTaskAsync(services, Environment.ProcessPath);
            return done;
        }, HistorySource.SignInTask);
        Finish(report, code, log, services);
        return code;
    }

    /// <summary>
    /// The run of a task that an earlier version registered works as before and then replaces the task with today's
    /// (<see cref="ChangeSession.RenewReapplyTaskAsync"/>), so an update of Tunero reaches a PC where nobody opens the window.
    /// Not while the version before the update can still come back (<see cref="UpdateFallback.IsOpen"/>): 1.8.5 does not know
    /// the account in the new form's arguments and would only find the changes to the whole PC, not the user's.
    /// </summary>
    internal static async Task RenewTaskAsync(AppServices services, string? exe)
    {
        if (!services.Elevation.IsElevated || services.Elevation.UserMismatch || exe is null || services.Elevation.SessionUserSid is not { } sid) return;
        if (UpdateFallback.IsOpen(exe)) return;
        try
        {
            await services.Session.RenewReapplyTaskAsync(exe, sid);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The old task keeps working; the next run or the next start of the window tries again.
            Log.Warn("reapply", $"the task was not renewed: {ex.Message}");
        }
    }

    /// <summary>
    /// The signed-in account's registry part is there. The task starts two minutes after the sign-in: by then the user may
    /// have signed out again, and SYSTEM keeps running.
    /// </summary>
    private static bool AccountIsSignedIn(AppServices services)
    {
        if (services.Elevation.SystemWithoutAccount) return false;
        try
        {
            services.Context.Registry.Open(Optimizer.Core.Actions.Hive.User, "Software", writable: false)?.Dispose();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static int Unknown(List<string> lines, string section)
    {
        lines.Add(Loc.Instance.Format("Cli_UnknownSection", section, string.Join(", ", Sections)));
        return UnknownSection;
    }

    private static async Task<int> ReapplyCoreAsync(AppServices services, CliReport report)
    {
        var lines = report.Lines;
        if (!services.Elevation.IsElevated)
        {
            lines.Add(Loc.Instance["Cli_NotElevated"]);
            return NotElevated;
        }
        if (!AccountIsSignedIn(services))
        {
            lines.Add(Loc.Instance["Cli_AccountNotSignedIn"]);
            return Done;
        }
        var outcome = await services.Session.ReapplyResetAsync(await ScanAsync(services));
        if (outcome.Results.Count == 0)
        {
            lines.Add(Loc.Instance["Cli_NothingReset"]);
            return Done;
        }
        foreach (var r in outcome.Results) report.Applied(r.Tweak, r.Result);
        lines.Add(Loc.Instance.Format("Cli_ReapplySummary", outcome.Applied, outcome.Failed));
        return outcome.Failed > 0 ? SomeFailed : Done;
    }

    public static async Task<int> UndoAllAsync(AppServices services, CliLog? log)
    {
        var report = new CliReport("--undo-all");
        var code = await Locked(services, report.Lines, () => UndoCoreAsync(services, report));
        Finish(report, code, log, services);
        return code;
    }

    /// <summary>
    /// Runs <paramref name="work"/> as the only change on this PC (the session's lock, <see cref="ChangeSession.ExclusiveAsync"/>),
    /// or returns <see cref="Busy"/>. What it changes is in the history as one run of <paramref name="source"/>.
    /// </summary>
    private static Task<int> Locked(AppServices services, List<string> lines, Func<Task<int>> work, HistorySource source = HistorySource.CommandLine) => Guarded(lines, async () =>
    {
        var code = Busy;
        using var run = services.History.BeginRun(source);
        if (await services.Session.ExclusiveAsync(async () => code = await work(), LockWait)) return code;
        lines.Add(Loc.Instance["Cli_Busy"]);
        return Busy;
    });

    /// <summary>
    /// An unexpected error ends the run with its own exit code and a line in the log file; a run without a window must never
    /// wait on an error dialog.
    /// </summary>
    private static async Task<int> Guarded(List<string> lines, Func<Task<int>> work)
    {
        try
        {
            return await work();
        }
        catch (ChangeBusyException)
        {
            lines.Add(Loc.Instance["Cli_Busy"]);
            return Busy;
        }
        catch (Exception ex)
        {
            Log.Error("cli", "the run failed", ex);
            lines.Add(Loc.Instance.Format("Cli_Error", ex.Message));
            return Error;
        }
    }

    /// <summary>The changes file at <paramref name="path"/>; null when it cannot be read or is none, which a line then says.</summary>
    private static async Task<TransferFile?> ReadAsync(string path, List<string> lines)
    {
        try
        {
            if (await ChangeTransfer.ReadFileAsync(path) is { } file) return file;
            lines.Add(Loc.Instance.Format("Cli_FileInvalid", path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            lines.Add(Loc.Instance.Format("Cli_FileUnreadable", path, ex.Message));
        }
        return null;
    }

    private static async Task<(PcSnapshot Pc, ImportPlan Plan)> PlanOfAsync(TransferFile file, AppServices services, string? usage)
    {
        var pc = await ScanAsync(services);
        var winget = file.Installed is { Count: > 0 } ? Optimizer.Core.Apps.Winget.FindTrusted() : null;
        var targets = await TransferData.TargetsAsync(services, file, pc.Profile, winget, usage);
        return (pc, ChangeTransfer.Plan(file, services.Catalog, pc.Facts, TransferData.WithDefaults(services, pc.Facts, pc.Applied, file.Tweaks), targets,
            t => services.Engine.IsLeftToPolicy(t, pc.Facts)));
    }

    private static async Task<int> ApplyCoreAsync(string path, AppServices services, bool withoutRestorePoint, CliAllow allow, string? usage, Action<string>? saveUsage, CliReport report)
    {
        if (!services.Elevation.IsElevated)
        {
            report.Lines.Add(Loc.Instance["Cli_NotElevated"]);
            return NotElevated;
        }
        if (StoppedBySearch(services, report)) return SearchRuns;
        if (await ReadAsync(path, report.Lines) is not { } file) return InvalidFile;
        var (pc, plan) = await PlanOfAsync(file, services, usage);
        Log.Info("cli", "apply plan", new { together = plan.Together.Count, oneByOne = plan.OneByOne.Count, apps = plan.Apps.Count, install = plan.Install.Count, plan.AlreadyOn, plan.NotForThisPc, plan.SetByPolicy, plan.Unknown, allow });
        return await ApplyPlanAsync(services, pc.Facts, plan, allow, withoutRestorePoint, saveUsage, report);
    }

    /// <summary>
    /// A search for a cause runs: every change would be refused, but the profile would be saved and apps removed. Asked while
    /// this run holds the change lock, so none can start meanwhile.
    /// </summary>
    private static bool StoppedBySearch(AppServices services, CliReport report)
    {
        if (!services.Engine.SearchRuns) return false;
        report.Lines.Add(Loc.Instance["Cli_SearchRuns"]);
        return true;
    }

    /// <summary>
    /// --apply after its scan: what applies together in one go, then what --allow covers one by one, each named as such in the
    /// log, then the profile and the apps to remove. The rest is listed for the app.
    /// </summary>
    /// <param name="nameSkipped">Everything left out is named in the log (--set), not only counted.</param>
    internal static async Task<int> ApplyPlanAsync(AppServices services, Facts facts, ImportPlan plan, CliAllow allow, bool withoutRestorePoint, Action<string>? saveUsage, CliReport report,
        bool nameSkipped = false)
    {
        var lang = Loc.Instance.Language;
        var allowed = plan.OneByOne.Where(allow.Covers).ToList();
        if (nameSkipped)
            foreach (var s in plan.Skipped) report.Skipped(s);
        // Named in the log, not only counted: an administrator wants to see that the run kept to the policies of the PC.
        else report.Lines.AddRange(plan.Skipped.Where(s => s.Reason == SkipReason.SetByPolicy)
            .Select(s => Loc.Instance.Format("Cli_NotAppliedNamed", ViewModels.ImportChecklist.TitleOf(s, lang), ViewModels.ImportChecklist.ReasonOf(s, lang))));
        var code = await ApplyTogetherAsync(Apply(services, facts, withoutRestorePoint), plan.Together, plan.OneByOne.Except(allowed).ToList(), report,
            () => ApplyAllowedAsync(services, facts, allowed, new ApplyOptions { ContinueWithoutRestorePoint = withoutRestorePoint }, report), (ok, failed, skipped) => Loc.Instance.Format("Cli_Summary", ok, failed, skipped + plan.SetByPolicy, plan.AlreadyOn, plan.NotForThisPc, plan.Unknown));
        if (code == NoRestorePoint) return code;
        if (plan.Profile is { } profile && saveUsage is not null)
        {
            saveUsage(profile.Id);
            report.Lines.Add(Loc.Instance.Format("Cli_Profile", ProfileNames.Of(profile)));
            report.Items.Add(new CliItem("profile", profile.Id, ProfileNames.Of(profile), CliReport.Word(ApplyOutcome.Applied)));
        }
        if (plan.Apps.Count > 0 && allow.RemoveApps)
        {
            var failed = await ViewModels.AppRemoval.RunAsync(new Optimizer.Core.Debloat.DebloatService(services.Context.Processes, AppServices.DataFolder), plan.Apps, lang, services.History);
            foreach (var app in plan.Apps)
            {
                var title = app.Entry.Label(lang);
                var error = failed.Where(f => f.Name == title).Select(f => f.Error).FirstOrDefault();
                report.Lines.Add(error is null ? Loc.Instance.Format("Cli_AppRemoved", title) : Loc.Instance.Format("Cli_AppNotRemoved", title, error));
                report.Items.Add(new CliItem("removedApp", app.Entry.Name, title, error is null ? "removed" : CliReport.Word(ApplyOutcome.Failed)) { Text = error });
            }
            if (failed.Count > 0) code = SomeFailed;
        }
        else if (plan.Apps.Count > 0)
        {
            // Removing an app cannot be undone: without the switch the run only names them, the app's Import asks for them.
            report.Lines.Add(Loc.Instance.Format("Cli_AppsInApp", string.Join(", ", plan.Apps.Select(a => a.Entry.Label(lang)))));
            report.Items.AddRange(plan.Apps.Select(a => new CliItem("removedApp", a.Entry.Name, a.Entry.Label(lang), "needsApp")));
        }
        InstallsInApp(plan, report);
        // The text of the log keeps to its counts; the reasons are in the entries, and --plan lists them.
        if (!nameSkipped) report.Items.AddRange(plan.Skipped.Select(s => new CliItem(CliReport.Word(s.Part), s.Tweak?.Id ?? s.Name, ViewModels.ImportChecklist.TitleOf(s, lang), "skipped")
            { Reason = CliReport.Word(s.Reason), Text = ViewModels.ImportChecklist.ReasonOf(s, lang) }));
        return code;
    }

    /// <summary>What --allow covers, one by one, each named as such in the log; null when no restore point came of it.</summary>
    private static async Task<List<BatchItemResult>?> ApplyAllowedAsync(AppServices services, Facts facts, IReadOnlyList<TweakDefinition> allowed, ApplyOptions options, CliReport report)
    {
        var results = new List<BatchItemResult>();
        foreach (var t in allowed)
        {
            var result = await services.Session.ApplyAsync(t, facts, options with { ExpertMode = true }, () => RestorePointChoice.Cancel);
            if (result is null) return null;
            if (result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective)
                report.Lines.Add(Loc.Instance.Format("Cli_AllowedBySwitch", ChangeRunner.TitleOf(t, Loc.Instance.Language), string.Join(", ", CliReport.NeedsOf(t))));
            report.Applied(t, result);
            results.Add(new BatchItemResult(t, result));
        }
        return results;
    }

    /// <summary>
    /// The Overview's "Apply recommended" without the window: the same plan for the same profile (fixes of problems
    /// first, then what the profile recommends for this PC), the same rule for what applies together, and the rest
    /// listed for the app.
    /// </summary>
    private static async Task<int> ApplyRecommendedCoreAsync(AppServices services, string? profileId, string? savedProfileId, IReadOnlyCollection<string> ignored,
        IReadOnlyDictionary<string, IgnoredStep>? ignoredSteps, IReadOnlyCollection<string> ignoredTweaks, IReadOnlyDictionary<string, DateTimeOffset>? recommendedAgain, bool withoutRestorePoint, CliReport report)
    {
        if (!services.Elevation.IsElevated)
        {
            report.Lines.Add(Loc.Instance["Cli_NotElevated"]);
            return NotElevated;
        }
        if (StoppedBySearch(services, report)) return SearchRuns;
        var pc = await ScanAsync(services, ignored, ignoredSteps, recommendedAgain);
        return await ApplyRecommendedPlanAsync(pc, profileId, savedProfileId, Apply(services, pc.Facts, withoutRestorePoint), report, ignoredTweaks);
    }

    /// <summary>
    /// --apply-recommended after its scan: the plan of <see cref="RecommendedPlan"/>, its batch-safe part applied with
    /// <paramref name="apply"/>, the rest listed. Tests pass a recording <paramref name="apply"/>.
    /// </summary>
    internal static async Task<int> ApplyRecommendedPlanAsync(PcSnapshot pc, string? profileId, string? savedProfileId,
        Func<IReadOnlyList<TweakDefinition>, Task<BatchOutcome>> apply, CliReport report, IReadOnlyCollection<string>? ignoredTweaks = null)
    {
        var lines = report.Lines;
        if (RecommendedPlan(pc, profileId, savedProfileId, ignoredTweaks) is not { } plan)
        {
            var profiles = CatalogData.Current.Profiles;
            lines.Add(Loc.Instance.Format("Cli_UnknownProfile", profileId ?? "", string.Join(", ", profiles.Profiles.Where(p => p.IsAvailable(pc.Facts)).Select(p => p.Id))));
            return UnknownProfile;
        }
        lines.Add(Loc.Instance.Format("Cli_Profile", ProfileNames.Of(plan.Profile)));
        return await ApplyTogetherAsync(apply, plan.Together, plan.InApp, report, null,
            (ok, failed, skipped) => Loc.Instance.Format("Cli_RecommendedSummary", ok, failed, skipped));
    }

    /// <summary>
    /// The scan and plan of <see cref="RecommendedPlan"/>, for the window's first sign-in (Windows install media) and
    /// --apply-recommended alike, so both always pick the same changes.
    /// </summary>
    public static async Task<(PcSnapshot Pc, RecommendedSelection? Plan)> RecommendedPlanAsync(AppServices services, string? profileId, string? savedProfileId,
        IReadOnlyCollection<string> ignored, IReadOnlyCollection<string> ignoredTweaks, bool newPc = false)
    {
        var pc = await ScanAsync(services, ignored);
        return (pc, RecommendedPlan(pc, profileId, savedProfileId, ignoredTweaks, newPc));
    }

    /// <summary>
    /// The Overview's recommended list for the profile (<paramref name="profileId"/>, which must exist and fit this PC;
    /// without it the window's rule, <see cref="Optimizer.Core.Profiles.ProfileCatalog.Choose(string?, Facts)"/>):
    /// <see cref="RecommendedSelection.Together"/> is what applies without a confirmation, <see cref="RecommendedSelection.InApp"/>
    /// the previews, Expert, boot-critical and anti-cheat sensitive changes that need their own. Null when the profile is
    /// unknown or not offered here. The results ignored in the scan (<see cref="PcSnapshot.Ignored"/>) and the tweaks
    /// whose recommendation the user ignores (<paramref name="ignoredTweaks"/>) are left out, as in the window.
    /// <paramref name="newPc"/>: the first sign-in after an install from Tunero's media, where the profile fits this PC
    /// first (<see cref="Optimizer.Core.Profiles.ProfileCatalog.ForNewPc"/>); a run that names a profile gets that one.
    /// </summary>
    public static RecommendedSelection? RecommendedPlan(PcSnapshot pc, string? profileId, string? savedProfileId, IReadOnlyCollection<string>? ignoredTweaks = null,
        bool newPc = false)
    {
        var profiles = CatalogData.Current.Profiles;
        if (newPc && profileId is not null) profileId = profiles.ForNewPc(profileId, pc.Facts);
        if (profiles.Choose(profileId, savedProfileId, pc.Facts) is not { } choice) return null;
        var profile = choice.Profile;
        var plan = Recommendations.ForProfile(profile, pc.States, pc.Findings, pc.Facts, pc.Ignored, ignoredTweaks?.ToHashSet(StringComparer.Ordinal), pc.Left, pc.TakenBack).Plan;
        Log.Info("cli", "recommended plan", new { profile = profile.Id, source = choice.Source.ToString(), items = plan.Items.Count, excluded = plan.Excluded.Count });
        return new RecommendedSelection(profile, plan.Items.Select(i => i.Tweak).ToList(), plan.Excluded.Select(i => i.Tweak).ToList());
    }

    /// <summary>The changes file of the Changes page's Export, written to <paramref name="path"/>.</summary>
    private static async Task<int> ExportCoreAsync(string path, AppServices services, IReadOnlySet<string> include, string? usage, List<string> lines)
    {
        if (!services.Elevation.IsElevated)
        {
            lines.Add(Loc.Instance["Cli_NotElevated"]);
            return NotElevated;
        }
        var pc = await ScanAsync(services);
        var parts = new ExportParts(include.Contains("apps"), include.Contains("services"), include.Contains("startup"), include.Contains("existing"), include.Contains("installed"), include.Contains("power"));
        var content = await TransferData.SectionsAsync(services, pc.Facts, pc.Profile, pc.States, parts, parts.Installed ? Optimizer.Core.Apps.Winget.FindTrusted() : null);
        var backedUp = services.Store.All().Select(b => b.TweakId).ToList();
        var (file, pcSpecific) = ChangeTransfer.Create(backedUp, TransferData.WithDefaults(services, pc.Facts, ChangeTransfer.Exportable(pc.States), backedUp), services.Catalog,
            Optimizer.Core.Tools.ProgramPriority.Read(services.Context.Registry), AppInfo.Text, services.Os.BuildString, content.Sections, usage);
        try
        {
            // Only a new file when elevated: whoever starts the exe names the path, and the app writes with administrator rights.
            await using var stream = new FileStream(path, DataPaths.ProcessIsElevated ? FileMode.CreateNew : FileMode.Create, FileAccess.Write, FileShare.None);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteAsync(ChangeTransfer.Serialize(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            lines.Add(Loc.Instance.Format("Cli_FileUnwritable", path, ex.Message));
            return InvalidFile;
        }
        lines.Add(Loc.Instance.Format("Cli_Exported", file.Count, path, pcSpecific));
        if (content.SetOutside > 0 && !parts.Existing) lines.Add(Loc.Instance.Format("Cli_ExistingLeftOut", content.SetOutside));
        if (parts.Existing && content.DefaultUnknown > 0) lines.Add(Loc.Instance.Format("Transfer_DefaultUnknown", content.DefaultUnknown));
        if (content.ProgramsPartly) lines.Add(Loc.Instance.Format("Transfer_ProgramsPartly", file.Installed?.Count ?? 0));
        return Done;
    }

    /// <summary>The scan the window runs: the facts decide what applies to this PC and what is on already.</summary>
    /// <param name="recommendedAgain">The undone changes the user wants recommended again (<see cref="AppSettings.RecommendedAgain"/>).</param>
    private static async Task<PcSnapshot> ScanAsync(AppServices services, IReadOnlyCollection<string>? ignored = null, IReadOnlyDictionary<string, IgnoredStep>? ignoredSteps = null,
        IReadOnlyDictionary<string, DateTimeOffset>? recommendedAgain = null) =>
        await ChangeSession.ScanAsync(CatalogData.Current, services.Catalog, services.Engine, services.Context.Registry, services.BcdValues, ignored, ignoredSteps)
            with { TakenBack = Optimizer.Core.History.TakenBack.Of(services.History.ReadActions(), services.History.Account, recommendedAgain) };

    /// <summary>
    /// Applies a set in one go with one restore point. Without a restore point the run stops, unless --no-restore-point
    /// said to go on (there is nobody to ask).
    /// </summary>
    private static Func<IReadOnlyList<TweakDefinition>, Task<BatchOutcome>> Apply(AppServices services, Facts facts, bool withoutRestorePoint) =>
        together => services.Session.ApplyBatchAsync(together, facts, new ApplyOptions { ContinueWithoutRestorePoint = withoutRestorePoint },
            () => RestorePointChoice.Cancel);

    /// <summary>Applies the batch-safe changes with <paramref name="apply"/> and lists the rest for the app.</summary>
    /// <param name="then">More changes after them (what --allow covers), with their results; null when no restore point came of it.</param>
    private static async Task<int> ApplyTogetherAsync(Func<IReadOnlyList<TweakDefinition>, Task<BatchOutcome>> apply, IReadOnlyList<TweakDefinition> together,
        IReadOnlyList<TweakDefinition> inApp, CliReport report, Func<Task<List<BatchItemResult>?>>? then, Func<int, int, int, string> summary)
    {
        var outcome = await apply(together);
        if (together.Count > 0 && (outcome.Results.Count == 0 || outcome.StoppedForRestorePoint))
        {
            report.Lines.Add(Loc.Instance["Cli_NoRestorePoint"]);
            return NoRestorePoint;
        }
        foreach (var r in outcome.Results) report.Applied(r.Tweak, r.Result);
        IReadOnlyList<BatchItemResult> more = [];
        if (then is not null)
        {
            if (await then() is not { } results)
            {
                report.Lines.Add(Loc.Instance["Cli_NoRestorePoint"]);
                return NoRestorePoint;
            }
            more = results;
        }
        foreach (var t in inApp) report.NeedsApp(t);
        var all = new BatchOutcome([.. outcome.Results, .. more]);
        report.Lines.Add(summary(all.Applied, all.Failed, all.Skipped + inApp.Count));
        return all.Failed > 0 ? SomeFailed : Done;
    }

    private static async Task<int> UndoCoreAsync(AppServices services, CliReport report)
    {
        var lines = report.Lines;
        if (!services.Elevation.IsElevated)
        {
            lines.Add(Loc.Instance["Cli_NotElevated"]);
            return NotElevated;
        }
        var outcome = await services.Session.UndoAllAsync();
        ReportUndone(outcome, report);
        lines.Add(Loc.Instance.Format("Cli_UndoSummary", outcome.Undone, outcome.Failed));
        return outcome.Failed > 0 ? SomeFailed : Done;
    }

    private static void ReportUndone(UndoAllOutcome outcome, CliReport report)
    {
        foreach (var (tweak, result) in outcome.Results)
        {
            var title = ChangeRunner.TitleOf(tweak, Loc.Instance.Language);
            report.Lines.Add(ChangeRunner.UndoneText(title, result));
            report.Items.Add(new CliItem("change", tweak.Id, title, result is { Success: true, Kept: false } ? "undone" : "notUndone")
                { Restart = result.Restart ? true : null, Text = result is { Success: true, Kept: false } ? null : ChangeRunner.UndoneText(title, result) });
        }
    }

    /// <summary>Ends a start with a switch nobody knows; the --log file, if it has one, says which.</summary>
    internal static int RefuseUnknown(string name, CliLog? log)
    {
        var report = new CliReport(name);
        report.Lines.Add(Loc.Instance.Format("Cli_UnknownSwitch", name));
        Finish(report, UnknownSwitch, log, null);
        return UnknownSwitch;
    }

    /// <summary>
    /// An elevated run never writes over a file, so one whose --log file cannot be created is refused before it changes
    /// anything: at its end the result would be lost, and the file that is there would pass for it.
    /// </summary>
    internal static bool LogRefused(string verb, string? log, bool elevated)
    {
        if (log is null || !elevated || CanCreate(log)) return false;
        Log.Warn("cli", $"{verb} not run: the log file exists or cannot be created", new { log, exitCode = LogNotNew });
        Print?.Invoke(Loc.Instance.Format("Cli_LogNotNew", log));
        return true;
    }

    /// <summary>A new file can be created at <paramref name="path"/>: tried with an empty one that is gone again at once.</summary>
    internal static bool CanCreate(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Logs and prints every line and writes them to the file of --log. JSON goes to that file, or without one to whoever
    /// reads what the run prints. An elevated run only creates a new file there, never overwrites one: whoever starts the exe names the path, and the app writes with administrator rights.
    /// </summary>
    private static void Finish(CliReport report, int code, CliLog? log, AppServices? services)
    {
        foreach (var line in report.Lines) Log.Info("cli", line);
        Log.Info("cli", $"{report.Command} finished", new { exitCode = code });
        Print?.Invoke(log is { Path: null, Json: true } ? report.ToJson(code, services?.Os.BuildString, ascii: true)
            : string.Join("\r\n", code == Done ? report.Lines : [.. report.Lines, Loc.Instance.Format("Cli_ExitCode", code)]));
        if (log?.Path is null) return;
        try
        {
            using var file = new FileStream(log.Path, DataPaths.ProcessIsElevated ? FileMode.CreateNew : FileMode.Create, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(file, new UTF8Encoding(false));
            if (log.Json)
            {
                writer.WriteLine(report.ToJson(code, services?.Os.BuildString));
                return;
            }
            foreach (var line in report.Lines) writer.WriteLine(line);
            writer.WriteLine(Loc.Instance.Format("Cli_ExitCode", code));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Warn("cli", $"log file not written: {ex.Message}");
        }
    }
}

/// <summary>
/// The profile and its recommended list (<see cref="CommandLineApply.RecommendedPlan"/>): <paramref name="Together"/>
/// applies without a confirmation, <paramref name="InApp"/> needs its own and is only listed.
/// </summary>
public sealed record RecommendedSelection(Optimizer.Core.Profiles.UsageProfile Profile, IReadOnlyList<TweakDefinition> Together, IReadOnlyList<TweakDefinition> InApp);
