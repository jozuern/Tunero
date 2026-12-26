using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>Where a switch is explained: README's Command line table, or CONTRIBUTING's switches for the install media.</summary>
internal enum CliHelp { Readme, Contributing }

/// <summary>What a run gets: the switches, the app's services and saved settings, the --log file and the verb's own value.</summary>
internal sealed record CliRun(App.CliArgs Args, AppServices Services, AppSettings Settings, string? Log, string? Value)
{
    /// <summary>The --log file, as JSON with --json.</summary>
    public CliLog? Result => Log is null ? null : new CliLog(Log, Args.Has(CommandLineVerbs.Json));
}

/// <summary>A verb: the start runs it without a window, and its exit code ends the process.</summary>
/// <param name="TakesValue">The verb needs a value after it (a file); without one it is no verb, and the window opens.</param>
/// <param name="HoldsSignOut">
/// Whether the run shows its small window that holds a sign-out (<see cref="ShutdownBlock"/>): only runs a person starts
/// and that change the PC. The automatic ones (the first sign-in, the re-apply at every sign-in) take seconds and show
/// nothing, and an export only reads.
/// </param>
internal sealed record CliVerb(string Name, bool TakesValue, CliHelp Help, Func<CliRun, Task<int>> Run, bool HoldsSignOut = true);

/// <summary>A switch that changes a verb (or, for --uninstall, the window) and is explained with the verbs.</summary>
internal sealed record CliSwitch(string Name, bool TakesValue, CliHelp Help);

/// <summary>
/// The one table of the command line: parsing (<see cref="App.CliArgs.IsCommandLineRun"/>, which also decides in
/// <see cref="Program.Main"/> that a refusal is an exit code, not a dialog), dispatch (<see cref="Find"/>, in App) and the
/// help (README's Command line table and CONTRIBUTING, which a test compares with this table) all use it. The first verb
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

    public static IReadOnlyList<CliVerb> Verbs { get; } =
    [
        // The first sign-in on a PC installed from Tunero's media (FirstSignInStart): before the desktop appears, nothing
        // is shown; it installs this exe, starts the installed copy with the profile and ends. A failure is logged and ends
        // the run, so Windows always goes on to the desktop.
        new(Optimizer.Core.Media.FirstSignIn.Switch, false, CliHelp.Contributing, FirstSignInAsync, HoldsSignOut: false),
        // Developer switch for the VM tests: an install media ISO from a request file (CommandLineMedia).
        new(CommandLineMedia.Switch, true, CliHelp.Contributing,
            r => CommandLineMedia.BuildAsync(r.Value!, r.Log, MediaCommandLineSystem.ForThisPc(r.Services, r.Settings.Theme))),
        new("--apply", true, CliHelp.Readme, r => CommandLineApply.ApplyAsync(r.Value!, r.Services, r.Result, r.Args.Has(NoRestorePoint), r.Args.Value(Allow), r.Settings.Profile, id =>
        {
            r.Settings.Profile = id;
            r.Settings.SaveAndWait();
        })),
        new("--plan", true, CliHelp.Readme, r => CommandLineApply.PlanAsync(r.Value!, r.Services, r.Result, r.Args.Value(Allow), r.Settings.Profile), HoldsSignOut: false),
        new("--status", false, CliHelp.Readme, r => CommandLineApply.StatusAsync(r.Services, r.Result), HoldsSignOut: false),
        new("--apply-recommended", false, CliHelp.Readme,
            r => CommandLineApply.ApplyRecommendedAsync(r.Services, r.Args.Value(Profile), r.Settings.Profile, r.Settings.IgnoredFindings, r.Settings.IgnoredTweaks, r.Result, r.Args.Has(NoRestorePoint),
                r.Settings.IgnoredSteps)),
        new("--export", true, CliHelp.Readme, r => CommandLineApply.ExportAsync(r.Value!, r.Services, r.Result, r.Args.Value(Include), r.Settings.Profile), HoldsSignOut: false),
        new(Optimizer.Core.Tweaks.ReapplyTask.Argument, false, CliHelp.Readme, r => CommandLineApply.ReapplyAsync(r.Services, r.Result), HoldsSignOut: false),
        new("--undo-all", false, CliHelp.Readme, r => CommandLineApply.UndoAllAsync(r.Services, r.Result)),
    ];

    /// <summary>The switches README explains with the verbs.</summary>
    public static IReadOnlyList<CliSwitch> Switches { get; } =
    [
        new(Profile, true, CliHelp.Readme),
        new(Include, true, CliHelp.Readme),
        new(Allow, true, CliHelp.Readme),
        new(SingleInstance.Uninstall, false, CliHelp.Readme),
        new(NoRestorePoint, false, CliHelp.Readme),
        new(Optimizer.Core.Tweaks.ReapplyTask.AccountArgument, true, CliHelp.Readme),
        new(Log, true, CliHelp.Readme),
        new(Json, false, CliHelp.Readme),
    ];

    /// <summary>
    /// The other switches a start can have: the developer switches (CONTRIBUTING; read where they are used) and those the
    /// setup, the first sign-in and an update start the window with. A test compares the list with the code that reads them.
    /// </summary>
    public static IReadOnlyList<string> OtherSwitches { get; } =
    [
        SingleInstance.AfterUpdate, InstallService.InstalledFrom, FirstSignInStart.ApplySwitch,
        "--activity-demo", "--bench-demo", "--category", "--changes-demo", "--confirm", "--confirm-shot", "--connection-demo", "--drift-shot",
        "--driver-delays", "--driver-delays-out",
        "--expert", "--height", "--impact", "--import-shot", "--lang", "--laptop-demo", "--licenses-shot", "--list-search", "--measure-demo", "--media-demo",
        "--media-iso", "--message-shot", "--more-options", "--open-game", "--overview-demo", "--page", "--page-tab", "--pane", "--perf", "--pick",
        "--play-demo", "--pm-demo", "--preview-drift", "--preview-uninstall", "--region", "--report", "--report-shot", "--results", "--results-demo",
        "--scan-hangs", "--screenshot", "--scroll", "--search", "--select", "--select-program", "--sensors", "--setup-shot", "--shot-scale",
        "--shot-scanning", "--smoke", "--splash-shot", "--steps", "--storage-compare", "--storage-out", "--storage-reader", "--storage-scan",
        "--storage-select", "--storage-since", "--storage-tab", "--storage-type", "--switch-theme", "--symptom", "--tab-order",
        "--text-size", "--theme", "--tweak-filters", "--tweak-view", "--update-shot", "--view", "--width", "--work-area", "--work-demo",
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
    /// Runs the verb this start names with the app's services and settings. An elevated run never writes over a file, so one
    /// whose --log file cannot be created is refused before it changes anything: at its end the result would be lost, and
    /// the file that is there would pass for it.
    /// </summary>
    public static Task<int> RunAsync(CliVerb verb, App.CliArgs args, AppServices services, AppSettings settings)
    {
        var log = args.Value(Log);
        if (log is not null && services.Elevation.IsElevated && !CommandLineApply.CanCreate(log))
        {
            Optimizer.Core.Logging.Log.Warn("cli", $"{verb.Name} not run: the log file exists or cannot be created", new { log, exitCode = CommandLineApply.LogNotNew });
            return Task.FromResult(CommandLineApply.LogNotNew);
        }
        return verb.Run(new CliRun(args, services, settings, log, verb.TakesValue ? args.Value(verb.Name) : null));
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
