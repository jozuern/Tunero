using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>Which table of docs/command-line.md explains a switch: the one under Switches, or the one of the install media.</summary>
internal enum CliHelp { Switches, Media }

/// <summary>What a run gets: the switches, the app's services and saved settings, the --log file and the verb's own value.</summary>
internal sealed record CliRun(App.CliArgs Args, AppServices Services, AppSettings Settings, string? Log, string? Value)
{
    /// <summary>The --log file, and whether the result is JSON.</summary>
    public CliLog Result => new(Log, Args.Has(CommandLineVerbs.Json));
}

/// <summary>A verb: the start runs it without a window, and its exit code ends the process.</summary>
/// <param name="Takes">What the verb needs after it ("&lt;file&gt;", as the help shows it), or null; without its value it is no verb, and the window opens.</param>
/// <param name="HoldsSignOut">
/// Whether the run shows its small window that holds a sign-out (<see cref="ShutdownBlock"/>): only runs a person starts
/// and that change the PC. The automatic ones (the first sign-in, the re-apply at every sign-in) take seconds and show
/// nothing, and an export only reads.
/// </param>
/// <param name="Joins">
/// The value goes on over the arguments up to the next switch, put together with this. PowerShell makes two arguments of
/// "a, b", and a name of two words may come without quotation marks: half of what was named would run without a word.
/// </param>
internal sealed record CliVerb(string Name, string? Takes, CliHelp Help, Func<CliRun, Task<int>> Run, bool HoldsSignOut = true, string? Joins = null)
{
    public bool TakesValue => Takes is not null;
    public string Usage => Takes is null ? Name : $"{Name} {Takes}";
}

/// <summary>A switch that changes a verb (or, for --uninstall, the window) and is explained with the verbs.</summary>
internal sealed record CliSwitch(string Name, string? Takes, CliHelp Help)
{
    public bool TakesValue => Takes is not null;
    public string Usage => Takes is null ? Name : $"{Name} {Takes}";
}

/// <summary>
/// The one table of the command line: parsing (<see cref="App.CliArgs.IsCommandLineRun"/>, which also decides in
/// <see cref="Program.Main"/> that a refusal is an exit code, not a dialog), dispatch (<see cref="Find"/>, in App) and the
/// help (--help, and docs/command-line.md, which a test compares with this table) all use it. The first verb
/// in the list that the start names wins.
/// </summary>
internal static class CommandLineVerbs
{
    public const string Log = "--log";
    public const string Profile = "--profile";
    public const string Include = "--include";
    public const string Allow = "--allow";
    public const string Json = "--json";
    public const string NoRestorePoint = "--no-restore-point";
    public const string Help = "--help";

    public static IReadOnlyList<CliVerb> Verbs { get; } =
    [
        // Whatever else the start names, it only prints. Program.Main answers it before the runtime of the window is needed.
        new(Help, null, CliHelp.Switches, r => Task.FromResult(CommandLineApply.Help(r.Result)), HoldsSignOut: false),
        // The first sign-in on a PC installed from Tunero's media (FirstSignInStart): before the desktop appears, nothing
        // is shown; it installs this exe, starts the installed copy with the profile and ends. A failure is logged and ends
        // the run, so Windows always goes on to the desktop.
        new(Optimizer.Core.Media.FirstSignIn.Switch, null, CliHelp.Media, FirstSignInAsync, HoldsSignOut: false),
        // Developer switch for the VM tests: an install media ISO from a request file (CommandLineMedia).
        new(CommandLineMedia.Switch, "<request.json>", CliHelp.Media,
            r => CommandLineMedia.BuildAsync(r.Value!, r.Log, MediaCommandLineSystem.ForThisPc(r.Services, r.Settings.Theme))),
        new("--apply", "<file>", CliHelp.Switches, r => CommandLineApply.ApplyAsync(r.Value!, r.Services, r.Result, r.Args.Has(NoRestorePoint), r.Args.Value(Allow), r.Settings.Profile, id =>
        {
            r.Settings.Profile = id;
            r.Settings.SaveAndWait();
        })),
        new("--plan", "<file>", CliHelp.Switches, r => CommandLineApply.PlanAsync(r.Value!, r.Services, r.Result, r.Args.Value(Allow), r.Settings.Profile), HoldsSignOut: false),
        new("--set", "<id[=number],...>", CliHelp.Switches, r => CommandLineApply.SetAsync(r.Value!, r.Services, r.Result, r.Args.Has(NoRestorePoint), r.Args.Value(Allow)), Joins: ","),
        new("--undo", "<id,...>", CliHelp.Switches, r => CommandLineApply.UndoAsync(r.Value!, r.Services, r.Result), Joins: ","),
        new("--setup", "<name>", CliHelp.Switches, r => CommandLineApply.SetupAsync(r.Value!, r.Services, r.Result, r.Args.Has(NoRestorePoint), r.Args.Value(Allow)), Joins: " "),
        new("--list", null, CliHelp.Switches, r => CommandLineApply.ListAsync(r.Services, r.Result), HoldsSignOut: false),
        new("--status", null, CliHelp.Switches, r => CommandLineApply.StatusAsync(r.Services, r.Result), HoldsSignOut: false),
        new("--apply-recommended", null, CliHelp.Switches,
            r => CommandLineApply.ApplyRecommendedAsync(r.Services, r.Args.Value(Profile), r.Settings.Profile, r.Settings.IgnoredFindings, r.Settings.IgnoredTweaks, r.Result, r.Args.Has(NoRestorePoint),
                r.Settings.IgnoredSteps, r.Settings.RecommendedAgain)),
        new("--export", "<file>", CliHelp.Switches, r => CommandLineApply.ExportAsync(r.Value!, r.Services, r.Result, r.Args.Value(Include), r.Settings.Profile), HoldsSignOut: false),
        new(Optimizer.Core.Tweaks.ReapplyTask.Argument, null, CliHelp.Switches, r => CommandLineApply.ReapplyAsync(r.Services, r.Result), HoldsSignOut: false),
        new("--undo-all", null, CliHelp.Switches, r => CommandLineApply.UndoAllAsync(r.Services, r.Result)),
    ];

    /// <summary>The switches explained with the verbs.</summary>
    public static IReadOnlyList<CliSwitch> Switches { get; } =
    [
        new(Profile, "<id>", CliHelp.Switches),
        new(Include, "<parts>", CliHelp.Switches),
        new(Allow, "<kinds>", CliHelp.Switches),
        new(SingleInstance.Uninstall, null, CliHelp.Switches),
        new(NoRestorePoint, null, CliHelp.Switches),
        new(Optimizer.Core.Tweaks.ReapplyTask.AccountArgument, "<SID>", CliHelp.Switches),
        new(Log, "<file>", CliHelp.Switches),
        new(Json, null, CliHelp.Switches),
    ];

    /// <summary>
    /// The other switches a start can have: the developer switches (read where they are used, the most useful ones in CONTRIBUTING) and those the
    /// setup, the first sign-in and an update start the window with. A test compares the list with the code that reads them.
    /// </summary>
    public static IReadOnlyList<string> OtherSwitches { get; } =
    [
        SingleInstance.AfterUpdate, InstallService.InstalledFrom, FirstSignInStart.ApplySwitch,
        "--activity-demo", "--bench-demo", "--category", "--changes-demo", "--confirm", "--confirm-as", "--confirm-shot", "--connection-demo", "--delays-demo", "--drift-shot",
        "--driver-delays", "--driver-delays-out",
        "--expert", "--height", "--impact", "--import-shot", "--lang", "--laptop-demo", "--licenses-shot", "--list-filter", "--list-search", "--list-sort", "--measure-demo", "--media-demo",
        "--media-iso", "--message-shot", "--more-options", "--open-game", "--overview-demo", "--page", "--page-tab", "--pane", "--perf", "--pick",
        "--play-demo", "--pm-demo", "--power-setting", "--preview-drift", "--preview-uninstall", "--region", "--report", "--report-shot", "--results", "--results-demo",
        "--scan-hangs", "--screenshot", "--script-shot", "--scroll", "--search", "--select", "--select-program", "--sensors", "--setup-shot", "--setups-demo", "--shot-scale",
        "--shot-scanning", "--smoke", "--splash-shot", "--steps", "--storage-compare", "--storage-out", "--storage-reader", "--storage-scan",
        "--storage-select", "--storage-since", "--storage-tab", "--storage-type", "--switch-theme", "--symptom", "--tab-order",
        "--text-size", "--theme", "--trial-demo", "--tweak-filters", "--tweak-sort", "--tweak-view", "--update-shot", "--view", "--width", "--work-area", "--work-demo",
    ];

    /// <summary>
    /// The first switch of this start that neither the table nor the list has, or null. Such a start is refused with
    /// <see cref="CommandLineApply.UnknownSwitch"/> and opens no window: a script with a misspelled switch would wait for the
    /// window and take the exit code 0 of its close for a finished run.
    /// </summary>
    public static string? Unknown(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || IsKnown(args[i])) continue;
            // The value of the switch before it, such as a file whose name starts like this.
            if (i > 0 && (Verbs.Any(v => v.TakesValue && Same(v.Name, args[i - 1])) || Switches.Any(s => s.TakesValue && Same(s.Name, args[i - 1])))) continue;
            return args[i];
        }
        return null;
    }

    private static bool IsKnown(string name) => Verbs.Any(v => Same(v.Name, name)) || Switches.Any(s => Same(s.Name, name)) || OtherSwitches.Any(o => Same(o, name));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The verb this start runs, or null for a start with the window.</summary>
    public static CliVerb? Find(App.CliArgs args) => Verbs.FirstOrDefault(v => v.TakesValue ? args.Value(v.Name) is not null : args.Has(v.Name));

    /// <summary>
    /// Runs the verb this start names with the app's services and settings, unless its result could not be written
    /// (<see cref="CommandLineApply.LogRefused"/>).
    /// </summary>
    public static Task<int> RunAsync(CliVerb verb, App.CliArgs args, AppServices services, AppSettings settings)
    {
        var log = args.Value(Log);
        if (CommandLineApply.LogRefused(verb.Name, log, services.Elevation.IsElevated)) return Task.FromResult(CommandLineApply.LogNotNew);
        return verb.Run(new CliRun(args, services, settings, log, !verb.TakesValue ? null : verb.Joins is { } joins ? args.Values(verb.Name, joins) : args.Value(verb.Name)));
    }

    private static Task<int> FirstSignInAsync(CliRun r)
    {
        try
        {
            var running = Environment.ProcessPath;
            FirstSignInStart.Run(running, r.Settings, r.Settings.SaveAndWait,
                InstallService.Steps.ForThisPc(running ?? "", () => StartMenuShortcut.ProgramsFolder(r.Services.Elevation, r.Services.ProfilePath), r.Services.Context.Registry),
                new Launch());
            return Task.FromResult(0);
        }
        catch (Exception ex)
        {
            Optimizer.Core.Logging.Log.Error("firstsignin", "the first sign-in run failed", ex);
            return Task.FromResult(CommandLineApply.Error);
        }
    }
}
