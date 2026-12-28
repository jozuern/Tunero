using Optimizer.Core.Platform;
using Optimizer.Core.Updates;
using Wpf.Ui.Controls;

namespace Optimizer.App.Services;

/// <summary>
/// What services and pages may ask of the window, so they do not need the window or its view model: a result line, a
/// link in the signed-in user's browser, and closing the app (after an update or uninstall took over).
/// </summary>
public interface IShell
{
    void ShowResult(string text, InfoBarSeverity severity = InfoBarSeverity.Informational);

    /// <summary>A result line that says how far the work is, after <see cref="ShowResult"/> said that it started: shown, but not read out.</summary>
    void ShowProgress(string text) => ShowResult(text);

    void OpenLink(string url);

    void Shutdown();
}

/// <summary>Where this copy runs and how it can be replaced: what the update and the uninstall decide by.</summary>
/// <param name="isAdminOnly">Whether only administrators can change a program and its folder; null: asks this PC.</param>
public sealed class InstallFacts(string? exePath, bool isPublishedExe, bool elevated, Func<PackageInstall?> package, ElevationInfo? elevation, Func<string, bool>? isAdminOnly = null)
{
    private readonly Lazy<PackageInstall?> _package = new(package);

    public string? ExePath { get; } = exePath;

    /// <summary>The published single-file exe (a Debug or Release build has Tunero.dll next to its exe).</summary>
    public bool IsPublishedExe { get; } = isPublishedExe;

    public bool Elevated { get; } = elevated;

    /// <summary>Installed with winget, Chocolatey or Scoop; null for a downloaded copy. Read once, when first needed.</summary>
    public PackageInstall? Package => _package.Value;

    public ElevationInfo? Elevation { get; } = elevation;

    /// <summary>A task may start this copy elevated without asking (<see cref="Optimizer.Core.Tweaks.ReapplyTask.CanRegister"/>).</summary>
    public bool CanStartElevated => Optimizer.Core.Tweaks.ReapplyTask.CanRegister(ExePath, isAdminOnly ?? TrustedPath.IsAdminOnlyBelowSharedFolders);

    public static bool PublishedExe(string? exe) => exe is not null &&
        System.IO.Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
        !System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? "", typeof(InstallFacts).Assembly.GetName().Name + ".dll"));

    public static InstallFacts ForThisProcess(AppServices services)
    {
        var exe = Environment.ProcessPath;
        var published = PublishedExe(exe);
        return new InstallFacts(exe, published, DataPaths.ProcessIsElevated,
            () => exe is not null && published ? PackageInstall.Detect(exe, services.ProfilePath) : null, services.Elevation);
    }
}

/// <summary>How the update and the uninstall start programs; tests replace both so nothing starts.</summary>
public sealed class Launch
{
    /// <summary>Starts a hardened program (<see cref="ProcessLauncher"/>) and returns its process id.</summary>
    public Func<System.Diagnostics.ProcessStartInfo, int> Start { get; init; } = psi =>
    {
        using var p = ProcessLauncher.Start(psi);
        return p.Id;
    };

    /// <summary>Opens a program as the signed-in user (<see cref="DeElevatedLauncher"/>); false when that failed.</summary>
    public Func<string, string?, ElevationInfo?, bool> OpenAsUser { get; init; } =
        (file, arguments, elevation) => DeElevatedLauncher.Open(file, arguments, elevation) != DeElevatedLauncher.Path.Failed;

    /// <summary>
    /// Runs a PowerShell script as the signed-in user without a window and reads what it prints (<see cref="UserRun"/>). Its exit
    /// code; null when it did not start or did not end within the limit (null: none).
    /// </summary>
    public Func<string, ElevationInfo?, IProgress<string>?, TimeSpan?, Task<int?>> RunAsUser { get; init; } =
        (script, elevation, lines, limit) => Task.Run(() => UserRun.RunAsync(
            (file, arguments) => DeElevatedLauncher.Open(file, arguments, elevation) != DeElevatedLauncher.Path.Failed, script, elevation?.SessionUserSid, lines, limit, CancellationToken.None));
}
