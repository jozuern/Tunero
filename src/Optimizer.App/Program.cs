using System.Diagnostics;
using System.IO;
using System.Resources;
using System.Runtime.InteropServices;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Updates;

namespace Optimizer.App;

/// <summary>
/// Entry point. Runs before WPF loads anything: the data folder is secured first (the log and settings live there),
/// native libraries are tied to System32 and the protected folder, and a single-file exe moves its extracted
/// libraries out of %TEMP% (see <see cref="SingleFileRuntime"/>).
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Assembly.Location is empty only inside a single-file bundle.
#pragma warning disable IL3000
        var bundle = string.IsNullOrEmpty(typeof(Program).Assembly.Location);
#pragma warning restore IL3000
        // Command line runs (the verbs of Services.CommandLineVerbs) have no window: a refusal is an exit code, never a
        // dialog a script (or the first sign-in before the desktop) waits on. The same table decides the start that follows
        // (App.CliArgs): "--apply" without a file opens the window in both. A switch nobody knows is such a run that went wrong.
        var cli = new App.CliArgs(args);
        var unknown = Services.CommandLineVerbs.Unknown(args);
        var commandLineRun = cli.IsCommandLineRun || unknown is not null;
        if (commandLineRun)
        {
            Services.CliConsole.Open();
            Services.CommandLineApply.Print = Services.CliConsole.Write;
        }
        int Refuse(string text)
        {
            if (commandLineRun) Services.CliConsole.Write(text);
            else ShowError(text);
            return commandLineRun ? Services.CommandLineApply.StartRefused : 1;
        }
        // A data folder from before the rename gets the new name first, before anything reads or secures it.
        DataPaths.MigrateLegacy();
        var runtimeBase = SingleFileRuntime.ExtractBase(DataPaths.Root);
        if (bundle)
        {
            NativeLibraryGuard.Install(SingleFileRuntime.TrustedFolders(AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string, runtimeBase));
        }

        // A profiler or diagnostic port set in the user's environment (HKCU\Environment) was active before this line; an
        // elevated app with code from a user-writable place in it must not go on. Startup hooks are off (StartupHookSupport=false).
        if (DataPaths.ProcessIsElevated && ProcessHardening.DiagnosticsRequested(Environment.GetEnvironmentVariable) is { } variable)
        {
            return Refuse(string.Format(Text("Startup_ProfilerSet"), variable));
        }

        // Files the app creates must be owned by Administrators, or the data folder would distrust them (UAC off,
        // built-in Administrator, Administrator protection).
        if (DataPaths.ProcessIsElevated) DefaultOwner.SetAdministrators();
        if (DataPaths.ProcessIsElevated && !SecureFolder.PrepareRoot(DataPaths.Root))
        {
            return Refuse(string.Format(Text("Startup_DataFolderUnsafe"), DataPaths.Root));
        }
        Log.EnableFile();
        if (unknown is not null || cli.Has(Services.CommandLineVerbs.Help))
        {
            Services.Loc.Instance.SetLanguage(Services.AppSettings.Load().Language ?? Services.Loc.Instance.Language);
            var log = new Services.CliLog(cli.Value(Services.CommandLineVerbs.Log), cli.Has(Services.CommandLineVerbs.Json));
            if (unknown is not null) return Services.CommandLineApply.RefuseUnknown(unknown, log);
            return Services.CommandLineApply.LogRefused(Services.CommandLineVerbs.Help, log.Path, DataPaths.ProcessIsElevated) ? Services.CommandLineApply.LogNotNew : Services.CommandLineApply.Help(log);
        }
        // Signature results of earlier sessions are trusted only from the locked data folder of the elevated app; without
        // elevation it is the user's own folder, which any program can write to.
        if (DataPaths.ProcessIsElevated) Optimizer.Core.Startup.SignatureVerifier.RememberIn(DataPaths.Signatures);
        if (DataPaths.MovedFrom is { } oldFolder) Log.Info("app", "data folder moved to the new name", new { from = oldFolder, to = DataPaths.Root });
        // Tools started elevated get an admin-only TEMP instead of the user's (DISM, installers and uninstallers run
        // code from their TEMP).
        if (DataPaths.ProcessIsElevated)
        {
            // Every elevated copy holds the running copies file (RunningCopies), whatever its exe is called; versions from
            // before it are still found by this exe's process name.
            _runningCopies = RunningCopies.Join(out var othersRun);
            ProcessHardening.UseTempFolder(DataPaths.Temp, empty: !othersRun && !OtherCopyRuns());
        }

        // The handoff from the first process is read once and then cleared: every program this process starts inherits
        // its environment, and a new Tunero (the one an update starts) would take itself for the restarted one and refuse.
        var restarted = Environment.GetEnvironmentVariable(SingleFileRuntime.RestartedVariable) == "1";
        LaunchedAt = long.TryParse(Environment.GetEnvironmentVariable(SingleFileRuntime.LaunchedVariable), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var ticks) && ticks > 0 ? new DateTime(ticks, DateTimeKind.Utc) : null;
        int? restartParent = int.TryParse(Environment.GetEnvironmentVariable(SingleFileRuntime.ParentVariable), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var parentId) && parentId > 0 ? parentId : null;
        _restartParent = restartParent;
        Environment.SetEnvironmentVariable(SingleFileRuntime.RestartedVariable, null);
        Environment.SetEnvironmentVariable(SingleFileRuntime.LaunchedVariable, null);
        Environment.SetEnvironmentVariable(SingleFileRuntime.ParentVariable, null);
        var start = SingleFileRuntime.Decide(bundle, Environment.GetEnvironmentVariable(SingleFileRuntime.ExtractVariable), runtimeBase,
            restarted, DataPaths.ProcessIsElevated);
        if (start == RuntimeStart.Restart)
        {
            if (RunWithProtectedRuntime(args, runtimeBase, commandLineRun) is { } exitCode) return exitCode;
            start = SingleFileRuntime.AfterFailedRestart(DataPaths.ProcessIsElevated);
        }
        if (start == RuntimeStart.Refuse)
        {
            Log.Error("app", "the native runtime folder is not the protected one; refusing to start elevated");
            return Refuse(string.Format(Text("Startup_RuntimeFolderUnsafe"), SingleFileRuntime.ExtractVariable, SingleFileRuntime.RestartedVariable));
        }

        // One window per session: a second plain start shows the open window and ends. After a self-update the new exe
        // waits for the old one to close.
        InstanceLock? instance = null;
        if (SingleInstance.Applies(args))
        {
            instance = SingleInstance.TryAcquire(SingleInstance.WaitsForOther(args) ? SingleInstance.UpdateWait : TimeSpan.Zero, out var heldByOther);
            if (heldByOther)
            {
                // Windows' Uninstall button while Tunero is open: that window's Settings > Uninstall does it.
                if (SingleInstance.IsUninstall(args)) MessageBoxW(IntPtr.Zero, Text("Uninstall_CloseFirst"), "Tunero", 0x40 /* MB_ICONINFORMATION */);
                if (SingleInstance.ShowOther(restartParent))
                {
                    Log.Info("app", "already open in this session: showed that window");
                    return 0;
                }
                // The holder may have closed meanwhile (a start right after closing the window): then this window is the
                // session's one, and a later start finds it.
                instance = SingleInstance.TryAcquire(TimeSpan.Zero, out _);
                Log.Info("app", instance is null
                    ? "the single-instance lock is taken but no other copy runs in this session; starting without it"
                    : "the earlier copy closed meanwhile: this start holds the single-instance lock");
            }
        }
        Instance = instance;
        try
        {
            // Before WPF and the window load: after an update either of them may be what fails on this PC.
            if (instance is not null && !SingleInstance.IsUninstall(args) && DataPaths.ProcessIsElevated && Environment.ProcessPath is { } runningExe
                && WentBack(new UpdateFallback(runningExe, DataPaths.Updates, AppInfo.Version))) return 0;
            // Every question and refusal is behind this start: now something to look at until WPF has drawn the window.
            Splash = Services.StartWindow.Show(args, Text);
            // The embedded catalogs take about 200 ms to read (JSON, and the serializer's first use): read beside WPF's
            // start, which loads the theme dictionaries meanwhile, instead of after it on the UI thread. A caller that
            // comes first waits for the same read; an error reaches it as before (the lazy values keep it).
            Task.Run(Preload);
            var app = new App();
            app.InitializeComponent();
            return app.Run();
        }
        finally
        {
            instance?.Release();
            instance?.Dispose();
            GC.KeepAlive(_runningCopies);
        }
    }

    /// <summary>The way back to the version before the last self-update, while this one has not finished its first scan; else null.</summary>
    public static UpdateFallback? Fallback { get; private set; }

    /// <summary>
    /// Asks when the last start of an updated version never got through its first scan. True when the previous version was
    /// put back and started: this process then ends. It waits for this one's single-instance lock, as after an update.
    /// </summary>
    private static bool WentBack(UpdateFallback fallback)
    {
        Fallback = fallback;
        if (fallback.Begin() is not { } previous) return false;
        Log.Warn("app", "the last start of this version did not finish its first scan", new { version = AppInfo.Text, previous });
        const uint yesNo = 0x4, warning = 0x30, secondIsDefault = 0x100, foreground = 0x10000;
        const int yes = 6;
        if (MessageBoxW(IntPtr.Zero, string.Format(Text("Update_LastStartFailed"), AppInfo.Text, previous), "Tunero", yesNo | warning | secondIsDefault | foreground) == yes)
        {
            if (fallback.GoBack(path => new Services.Launch().Start(Services.InstallService.ExeStart(path, [SingleInstance.AfterUpdate])))) return true;
            ShowError(string.Format(Text("Update_GoBackFailed"), previous, $"https://github.com/{ReleaseCheck.Repository}/releases"));
        }
        fallback.TryAgain();
        return false;
    }

    /// <summary>
    /// This process holds the single-instance lock: it is the one window of this session. Only that one cleans up after
    /// earlier install media builds at start (a second process never does; --build-media takes the lock for its cleanup
    /// alone, so it cleans only while no window of this session runs).
    /// </summary>
    public static bool HoldsInstanceLock => Instance is not null;

    /// <summary>This process's single-instance lock; the window says through it that it is shown (<see cref="InstanceLock.ShowsWindow"/>).</summary>
    public static InstanceLock? Instance { get; private set; }

    /// <summary>Held open until the process ends (<see cref="RunningCopies"/>).</summary>
    private static FileStream? _runningCopies;

    /// <summary>The first process of this start, which waits for this one (<see cref="SingleFileRuntime.ParentVariable"/>).</summary>
    private static int? _restartParent;

    /// <summary>
    /// Another Tunero uses the data folder, in any session and under any exe name: a process other than this one and the
    /// first one of its start holds the running copies file (<see cref="RunningCopies.Holders"/>).
    /// </summary>
    public static bool OtherCopyHoldsDataFolder() => RunningCopies.Holders().Any(id => id != Environment.ProcessId && id != _restartParent);

    /// <summary>The small window of a plain start; the main window closes it once it is drawn, and every message before that.</summary>
    public static Optimizer.Core.Interop.SplashWindow? Splash { get; private set; }

    /// <summary>The first process's start (UTC) when this one is its restart for the protected runtime folder; for the start times.</summary>
    public static DateTime? LaunchedAt { get; private set; }

    private static void Preload()
    {
        try
        {
            _ = Optimizer.Core.Tweaks.TweakCatalog.Current;
            _ = Optimizer.Core.Catalog.CatalogData.Current;
            _ = Optimizer.Core.Docs.Labels.Current;
        }
        catch (Exception)
        {
            // Reported where the app uses the catalog.
        }
    }

    /// <summary>
    /// Starts this exe again with the extraction folder inside the data folder and waits for it (developer switches
    /// such as --report wait for the exit code). Null when that is not possible.
    /// </summary>
    private static int? RunWithProtectedRuntime(string[] args, string runtimeBase, bool commandLineRun)
    {
        if (Environment.ProcessPath is not { } exe) return null;
        try
        {
            Directory.CreateDirectory(runtimeBase);
            // Hold the exe without write or delete sharing while the new process starts, so it cannot be swapped.
            using var hold = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in args) start.ArgumentList.Add(a);
            // The restarted process must not inherit startup hooks, profilers or runtime switches from the user's environment.
            ProcessHardening.RemoveCodeLoadingVariables(start.Environment, SingleFileRuntime.ExtractVariable);
            start.Environment[SingleFileRuntime.ExtractVariable] = runtimeBase;
            start.Environment[SingleFileRuntime.RestartedVariable] = "1";
            using (var self = Process.GetCurrentProcess())
            {
                start.Environment[SingleFileRuntime.LaunchedVariable] = self.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
                start.Environment[SingleFileRuntime.ParentVariable] = self.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (commandLineRun) Services.CliConsole.Lend(start);
            using var child = Process.Start(start);
            if (child is null) return null;
            hold.Dispose();
            SingleInstance.PassForeground(child.Id);
            if (commandLineRun) Services.CliConsole.WaitFor(child);
            else child.WaitForExit();
            return child.ExitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error("app", "restart with the protected runtime folder failed", ex);
            return null;
        }
    }

    /// <summary>
    /// Another process of this exe's name runs (a second window, a command line run, another account's copy). Only for
    /// versions from before <see cref="RunningCopies"/>, which finds copies under any name.
    /// </summary>
    private static bool OtherCopyRuns()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            var others = Process.GetProcessesByName(self.ProcessName);
            var count = others.Length;
            foreach (var p in others) p.Dispose();
            return count > 1;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }

    private static string Text(string key) => Text(key, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en");

    private static string Text(string key, string language) =>
        new ResourceManager("Optimizer.App.Resources.Strings", typeof(Program).Assembly).GetString(key, new System.Globalization.CultureInfo(language)) ?? key;

    private static void ShowError(string text) => MessageBoxW(IntPtr.Zero, text, "Tunero", 0x10 /* MB_ICONERROR */);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
