using System.IO;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.Services;

/// <summary>
/// The first start's setup (<see cref="AppInstall"/>): Install copies the exe into Program Files, adds the Start menu
/// entry for the copy, starts it with <see cref="InstalledFrom"/> and ends this one; "Use without installing" keeps the exe
/// where it is. A step that fails undoes the install, and the app keeps running from here.
/// </summary>
/// <param name="save">Saves <paramref name="settings"/> (tests pass a counter: nothing is written).</param>
public sealed class InstallService(string runningExe, AppSettings settings, Action save, IShell shell, InstallService.Steps steps, Launch? launch = null)
{
    /// <summary>Passed to the installed copy with the downloaded exe's path: it waits for this one to close, then deletes it.</summary>
    public const string InstalledFrom = "--installed-from";

    /// <summary>The steps that change the PC; the app passes the real ones, tests record them.</summary>
    /// <param name="Install">Copies, checks and registers (<see cref="AppInstall.Install"/>).</param>
    /// <param name="Undo">Removes an install again (<see cref="AppInstall.Undo"/>).</param>
    /// <param name="AddStartMenu">Writes the Start menu entry for an exe.</param>
    public sealed record Steps(Func<InstallResult> Install, Action<string> Undo, Action<string> AddStartMenu)
    {
        /// <summary>Removes the Start menu entry when the exe it was written for is gone; an earlier install that is back keeps it.</summary>
        public Action<string>? RemoveStartMenu { get; init; }

        /// <summary>An installed Tunero newer than this one, which an install would replace with an older version; null when none.</summary>
        public Func<string?>? NewerInstalled { get; init; }

        /// <summary>
        /// The exe may be started elevated: only administrators can change it and its folders, and it is signed by Tunero's
        /// publisher (the checks an install makes on its copy). Null: no exe is trusted.
        /// </summary>
        public Func<string, bool>? TrustedExe { get; init; }

        /// <summary>
        /// The real steps for <paramref name="runningExe"/>: into <see cref="AppInstall.DefaultFolder"/>, checked there
        /// (Tunero's signature, the version, folders only administrators can change), with the entry under HKLM of
        /// <paramref name="machine"/> (the app's registry: <see cref="AppServices.Context"/>), and the Start menu entry in
        /// <paramref name="startMenuFolder"/>.
        /// </summary>
        public static Steps ForThisPc(string runningExe, Func<string?> startMenuFolder, Optimizer.Core.Actions.IRegistryRoots machine)
        {
            return new Steps(
                () => AppInstall.Install(new InstallRequest(runningExe, AppInstall.DefaultFolder, AppInfo.Text, AppInstall.IsTrustedFile,
                    path => System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion, TrustedPath.IsAdminOnlyWritableFolder,
                    TrustedPath.IsAdminOnlyBelowSharedFolders), machine),
                exe => AppInstall.Undo(exe, machine),
                exe => StartMenuShortcut.Create(startMenuFolder() ?? throw new DirectoryNotFoundException("no Start menu folder"), exe, Loc.Instance["StartMenu_Description"]))
            {
                RemoveStartMenu = exe =>
                {
                    if (!File.Exists(exe) && startMenuFolder() is { } folder) StartMenuShortcut.Remove(folder);
                },
                NewerInstalled = () => NewerInstalledCopy(machine),
                TrustedExe = exe => TrustedPath.IsAdminOnlyBelowSharedFolders(exe) && AppInstall.IsTrustedFile(exe),
            };
        }
    }

    /// <summary>The installed exe (the Installed apps entry's, else the default place) when it is newer than this one; null otherwise.</summary>
    public static string? NewerInstalledCopy(Optimizer.Core.Actions.IRegistryRoots machine)
    {
        var installed = AppInstall.InstalledExe(machine) ?? (File.Exists(DefaultExe) ? DefaultExe : null);
        return installed is not null && AppInstall.IsDowngrade(System.Diagnostics.FileVersionInfo.GetVersionInfo(installed).ProductVersion, AppInfo.Text)
            ? installed : null;
    }

    private static string DefaultExe => Path.Combine(AppInstall.DefaultFolder, AppInstall.ExeName);

    /// <summary>
    /// The installed copy's first start: deletes the exe it was installed from (<see cref="AppInstall.DeleteOldCopy"/>), or,
    /// when that was the copy Windows Setup put into %WINDIR%\Setup\Tunero (<see cref="FirstSignInStart"/>), that whole
    /// folder. True when the old exe is gone.
    /// </summary>
    public static bool RemoveOldCopy(string oldExe, string installedExe) => RemoveOldCopy(oldExe, installedExe, FirstSignIn.Folder);

    /// <param name="setupFolder">The setup folder (tests pass a temp stand-in).</param>
    internal static bool RemoveOldCopy(string oldExe, string installedExe, string setupFolder)
    {
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(oldExe)), Path.GetFullPath(setupFolder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            return AppInstall.DeleteOldCopy(oldExe, installedExe);
        // The setup folder holds only what Windows Setup copied from the media, and only administrators can change it: its
        // exe goes also when it differs from the installed one (a newer installed copy was kept), so the content check of a
        // downloaded exe does not apply here.
        RemoveSetupFolder(setupFolder);
        var removed = !File.Exists(oldExe);
        Log.Info("install", removed ? "the setup copy is removed with its folder" : "the setup copy stays", new { oldExe, installedExe });
        return removed;
    }

    /// <summary>
    /// Deletes the setup folder's files one by one through <see cref="SafeDelete"/> (never following a link), then the
    /// empty folder. A subfolder or link in it stays, and so does the folder then; the log says why. The copy that started
    /// this one may hold its exe for a moment after it ended: each file is tried for up to five seconds.
    /// </summary>
    private static void RemoveSetupFolder(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            if (!SafeDelete.HasNoLinks(folder))
            {
                Log.Warn("install", $"{folder} is or lies under a link: not removed");
                return;
            }
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }).ToList())
            {
                if (entry is FileInfo && (entry.Attributes & FileAttributes.ReparsePoint) == 0) DeleteWithRetry(entry.FullName);
                else Log.Warn("install", $"{entry.FullName} is a folder or a link: left in place");
            }
            SafeDelete.DeleteEmptyDirectory(folder);
            Log.Info("install", "setup folder removed", new { folder });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("install", $"setup folder {folder} not removed: {ex.Message}");
        }
    }

    private static void DeleteWithRetry(string file)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                SafeDelete.DeleteFile(file);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 20)
            {
                Thread.Sleep(250);
            }
        }
    }

    /// <summary>
    /// The start of a Tunero exe the setup or the self-update put in place (or of this one again, <see cref="FirstSignInStart"/>):
    /// no shell, and none of the variables that load code into a process.
    /// </summary>
    internal static System.Diagnostics.ProcessStartInfo ExeStart(string exe, IEnumerable<string> arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in arguments) start.ArgumentList.Add(a);
        ProcessHardening.RemoveCodeLoadingVariables(start.Environment);
        return start;
    }

    private readonly Launch _launch = launch ?? new Launch();

    /// <summary>
    /// True when the installed copy was started and this app is closing. The copy and its checks (about 70 MB, the
    /// signature) run off the UI thread. While a change, scan or update runs the install is refused with Setup_Busy (the
    /// offer stays for a second try), since the app closes afterwards.
    /// While the install runs it holds the change gate: closing the window or signing out then would stop it between
    /// moving the earlier exe aside and putting the new one in place.
    /// </summary>
    /// <param name="portable">This exe lies on a stick or a share: no entry ever starts it, it would lead nowhere without the stick.</param>
    public async Task<bool> InstallAsync(bool toProgramFiles, bool startMenu, bool portable = false)
    {
        if (!toProgramFiles)
        {
            if (startMenu && !portable) StartMenuStep(() => steps.AddStartMenu(runningExe));
            Remember(declined: true);
            return false;
        }
        if (!ChangeGate.Instance.CanChange)
        {
            shell.ShowResult(Loc.Instance["Setup_Busy"], InfoBarSeverity.Warning);
            return false;
        }
        bool started;
        ChangeGate.Instance.Busy = true;
        try
        {
            started = await InstallAndStartAsync(startMenu, portable);
        }
        finally
        {
            ChangeGate.Instance.Busy = false;
        }
        if (!started) return false;
        Remember(declined: false);
        shell.Shutdown();
        return true;
    }

    private async Task<bool> InstallAndStartAsync(bool startMenu, bool portable)
    {
        var result = await Task.Run(steps.Install);
        if (result.InstalledExe is not { } installed)
        {
            Log.Error("install", $"not installed: {result.FailedAt} {result.Error}");
            shell.ShowResult(Loc.Instance.Format("Setup_Failed", StepName(result.FailedAt), result.Error ?? ""), InfoBarSeverity.Warning);
            return false;
        }
        if (startMenu)
        {
            try
            {
                steps.AddStartMenu(installed);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                Log.Error("install", "installed, but the Start menu entry failed; undone", ex);
                steps.Undo(installed);
                shell.ShowResult(Loc.Instance.Format("Setup_Failed", Loc.Instance["Setup_StepStartMenu"], ex.Message), InfoBarSeverity.Warning);
                return false;
            }
        }
        try
        {
            _launch.Start(ExeStart(installed, [InstalledFrom, runningExe]));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("install", "installed, but the installed copy did not start; undone", ex);
            steps.Undo(installed);
            // The new entry started the copy that is gone now: the app keeps running from here, so the entry starts this exe,
            // or goes where this one lies on a stick.
            if (startMenu) StartMenuStep(() =>
            {
                if (portable) steps.RemoveStartMenu?.Invoke(installed);
                else steps.AddStartMenu(runningExe);
            });
            shell.ShowResult(Loc.Instance.Format("Setup_Failed", Loc.Instance["Setup_StepStart"], ex.Message), InfoBarSeverity.Warning);
            return false;
        }
        Log.Info("install", "installed, starting the installed copy", new { installed });
        return true;
    }

    private void StartMenuStep(Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Log.Error("startmenu", "entry not changed", ex);
            shell.ShowResult(Loc.Instance.Format("StartMenu_Failed", ex.Message), InfoBarSeverity.Warning);
        }
    }

    private void Remember(bool declined)
    {
        settings.SetupDeclined = declined;
        settings.StartMenuAsked = true;
        // The card also says how the app works: the installed copy does not say it a second time.
        settings.IntroSeen = true;
        save();
    }

    private static string StepName(InstallStep? step) => Loc.Instance[step switch
    {
        InstallStep.Folder => "Setup_StepFolder",
        InstallStep.Copy => "Setup_StepCopy",
        InstallStep.Check => "Setup_StepCheck",
        _ => "Setup_StepEntry",
    }];
}
