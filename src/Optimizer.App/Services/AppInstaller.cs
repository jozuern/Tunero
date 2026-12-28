using System.IO;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.App.Services;

/// <summary>What became of one app of a run.</summary>
public enum AppInstallState
{
    Installed,
    Failed,
    /// <summary>winget did not start for the user's account, or did not end in time: the app may still come.</summary>
    NoAnswer,
    /// <summary>Stop was pressed before its turn.</summary>
    NotStarted,
}

/// <param name="Code">winget's exit code; null when there is none.</param>
/// <param name="Error">Why winget could not be started.</param>
public sealed record AppInstallResult(AppEntry App, AppInstallState State, int? Code = null, string? Error = null)
{
    /// <summary>The state for the app's own row.</summary>
    public string Text => State switch
    {
        AppInstallState.Installed => Loc.Instance["Apps_Installed"],
        AppInstallState.NoAnswer => Loc.Instance["Apps_UserInstallUnknown"],
        AppInstallState.NotStarted => Loc.Instance["Apps_NotStarted"],
        _ when Code is { } code => WingetText.Failed("Apps_Failed", code),
        _ => Loc.Instance.Format("Result_Error", Error ?? "winget"),
    };
}

/// <summary>
/// Installs apps with winget and waits for the result of each: the ticked ones of Install and update, the programs of an
/// imported file, and a package from the search. An app of the reviewed list is installed as the list says (for the whole PC, or as
/// the signed-in user); of any other only the id is known, so it is tried for the whole PC first, then for the user.
/// </summary>
/// <param name="winget">winget from the protected package folder (<see cref="Winget.FindTrusted()"/>).</param>
/// <param name="wingetForUser">The copy for runs as the signed-in user; null: none was found.</param>
/// <param name="asUser">Installs an app as the signed-in user and waits for winget's exit code; tests give their own.</param>
internal sealed class AppInstaller(AppServices services, string winget, string? wingetForUser, Func<string, AppEntry, Task<int?>>? asUser = null)
{
    /// <summary>How long an install as the signed-in user may take (the first sign-in after a new installation waits as long).</summary>
    private static readonly TimeSpan UserInstallLimit = TimeSpan.FromMinutes(20);

    public async Task<AppInstallResult> InstallAsync(AppEntry app, bool reviewed, IProgress<string> lines)
    {
        try
        {
            var code = !reviewed ? await InstallAnyAsync(app, lines)
                : app.Scope == AppScope.User ? await AsUserAsync(app, lines)
                : await Winget.InstallAsync(services.Context.Processes, winget, app, lines, CancellationToken.None);
            var state = code is not { } done ? AppInstallState.NoAnswer : Winget.IsSuccess(done) ? AppInstallState.Installed : AppInstallState.Failed;
            Log.Info("apps", $"install {app.Id}: {state}", new { code });
            return new AppInstallResult(app, state, code);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or TimeoutException)
        {
            Log.Warn("apps", $"{app.Id} not installed: {ex.Message}");
            return new AppInstallResult(app, AppInstallState.Failed, Error: ex.Message);
        }
    }

    /// <summary>
    /// One after the other; <paramref name="stop"/> ends the run before the next app (an installer is never ended in the
    /// middle). Every app gets a result, one that fails does not stop the others.
    /// </summary>
    public async Task<IReadOnlyList<AppInstallResult>> InstallAllAsync(IReadOnlyList<ImportApp> apps, IProgress<string> lines, Action<int, AppEntry> starting,
        Action<AppInstallResult> ended, CancellationToken stop)
    {
        var results = new List<AppInstallResult>();
        foreach (var (app, reviewed) in apps)
        {
            AppInstallResult result;
            if (stop.IsCancellationRequested) result = new AppInstallResult(app, AppInstallState.NotStarted);
            else
            {
                starting(results.Count, app);
                result = await InstallAsync(app, reviewed, lines);
            }
            results.Add(result);
            ended(result);
        }
        return results;
    }

    /// <summary>"Installed: 7-Zip, Steam. Not installed: ..." with each app by name, and whether every one of them is there.</summary>
    public static ResultMessage Summary(IReadOnlyList<AppInstallResult> results)
    {
        string Names(AppInstallState state) => string.Join(", ", results.Where(r => r.State == state).Select(r => r.App.Name));
        var parts = new List<string>();
        void Add(string key, AppInstallState state)
        {
            if (Names(state) is { Length: > 0 } names) parts.Add(Loc.Instance.Format(key, names));
        }
        Add("Apps_ManyInstalled", AppInstallState.Installed);
        // Without a connection every app fails the same way: their names, and once why.
        bool Unreached(AppInstallResult r) => r is { State: AppInstallState.Failed, Code: { } c } && Winget.IsNoConnection(c);
        if (results.Where(Unreached).Select(r => r.App.Name).ToList() is { Count: > 0 } unreached)
            parts.Add($"{Loc.Instance.Format("Apps_ManyNotInstalled", string.Join(", ", unreached))} {WingetText.NoConnection}");
        if (results.Where(r => r.State == AppInstallState.Failed && !Unreached(r)).ToList() is { Count: > 0 } failed)
            parts.Add(Loc.Instance.Format("Apps_ManyFailed", string.Join(", ", failed.Select(r => $"{r.App.Name} ({(r.Code is { } c ? $"0x{c:X8}" : r.Error)})"))));
        Add("Apps_ManyNoAnswer", AppInstallState.NoAnswer);
        Add("Apps_ManyNotStarted", AppInstallState.NotStarted);
        return new ResultMessage(string.Join(" ", parts),
            results.All(r => r.State == AppInstallState.Installed) ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    private Task<int?> AsUserAsync(AppEntry app, IProgress<string> lines) =>
        wingetForUser is not { } forUser ? Task.FromResult<int?>(null)
        : asUser?.Invoke(forUser, app) ?? new Launch().RunAsUser(Winget.InstallScript(forUser, app), services.Elevation, lines, UserInstallLimit);

    private async Task<int?> InstallAnyAsync(AppEntry app, IProgress<string> lines)
    {
        int? code = await Winget.InstallAsync(services.Context.Processes, winget, new AppEntry { Id = app.Id, Name = app.Name, WingetScope = "machine" }, lines, CancellationToken.None);
        if (code != Winget.NoApplicableInstaller || wingetForUser is null) return code;
        // No installer for the whole PC: one for the user's own account runs as that user.
        Task<int?> AsUser(string? scope) => AsUserAsync(new AppEntry { Id = app.Id, Name = app.Name, Scope = AppScope.User, WingetScope = scope }, lines);
        code = await AsUser("user");
        if (code != Winget.NoApplicableInstaller) return code;
        // Not that either: the package's listing names no scope, and winget refuses it whenever one is asked for. Its
        // installer can still be a per-user one: under a separate administrator account it runs as the signed-in
        // user, or it would land in the administrator's profile.
        return services.Elevation.UserMismatch ? await AsUser(null)
            : await Winget.InstallAsync(services.Context.Processes, winget, new AppEntry { Id = app.Id, Name = app.Name }, lines, CancellationToken.None);
    }
}
