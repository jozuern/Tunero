using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Media;
using Optimizer.Core.Updates;

namespace Optimizer.App.ViewModels;

/// <summary>What the install media page gets of the window: the profile and theme in use, and how it shows a file in Explorer.</summary>
internal sealed record MediaWindow(Func<string> ProfileId, Func<string> Theme, Action<string> ShowInExplorer);

/// <summary>
/// What the window's view model takes from this PC beside <see cref="AppServices"/>: the scan, what is known about this copy
/// of Tunero, its setup and update, the install media build, the programs it starts and the clock. The app passes the real
/// ones (<see cref="ForThisPc"/>); tests build the window's view model on fakes (WindowFixture), so what the Overview says
/// and does is tested without a window and without touching the PC. Every member is required: a new one that reaches the
/// system cannot be forgotten in either place.
/// </summary>
internal sealed record WindowSystem
{
    /// <summary>The scan, the facts and every tweak's state.</summary>
    public required IScanSource Scan { get; init; }

    /// <summary>Where this copy runs and how it can be replaced.</summary>
    public required InstallFacts Install { get; init; }

    /// <summary>What the first start's setup decides by.</summary>
    public required SetupChecks Setup { get; init; }

    /// <summary>What the setup itself does (copy the exe, the entries, the restart), given the Start menu folder.</summary>
    public required Func<Func<string?>, InstallService.Steps> InstallSteps { get; init; }

    /// <summary>Asks for the newest release.</summary>
    public required Func<Task<ReleaseCheckResult>> CheckRelease { get; init; }

    /// <summary>The self-update's download, swap and restart.</summary>
    public required UpdateSteps Update { get; init; }

    /// <summary>How links open and how the update and the uninstall start programs.</summary>
    public required Launch Launch { get; init; }

    /// <summary>The makers' programs a result can lead to; null for one that is not installed.</summary>
    public required Func<Core.Findings.GuideProgram, ProgramStart?> FindProgram { get; init; }

    /// <summary>Another Tunero uses the data folder (the uninstall asks).</summary>
    public required Func<bool> OtherCopyRuns { get; init; }

    /// <summary>The PawnIO driver is on this PC.</summary>
    public required Func<bool> PawnIoInstalled { get; init; }

    public required IMediaCatalogSource MediaCatalog { get; init; }

    public required MediaBuilder MediaBuild { get; init; }

    public required Func<MediaWindow, InstallMediaSystem> Media { get; init; }

    /// <summary>Removes what stopped install media builds left.</summary>
    public required Func<CancellationToken, Task> CleanMediaLeftovers { get; init; }

    /// <summary>Puts a text on the clipboard; false when another program held it (<see cref="ClipboardText.TryCopy"/>).</summary>
    public required Func<string, bool> CopyText { get; init; }

    /// <summary>The same for a picture.</summary>
    public required Func<System.Windows.Media.Imaging.BitmapSource, bool> CopyPicture { get; init; }

    /// <summary>The benchmark a report names: the one of the game measured last; null for none.</summary>
    public required Func<Optimizer.Core.Measure.SavedBenchmark?> LastBenchmark { get; init; }

    /// <summary>Warnings and errors of the sessions before this one, for a problem report.</summary>
    public required Func<IReadOnlyList<Optimizer.Core.Reports.OlderLogs.Session>> OlderLogs { get; init; }

    /// <summary>Opens the Registry Editor of Windows at a key; false when it did not start.</summary>
    public required Func<Optimizer.Core.Actions.Hive, string, bool> OpenRegistryKey { get; init; }

    /// <summary>Says a text to screen readers (<see cref="Announcer.Say"/>).</summary>
    public required Action<string?> Say { get; init; }

    public required Func<DateTime> Now { get; init; }

    /// <summary>When the account signed in; null when Windows does not say.</summary>
    public required Func<DateTimeOffset?> SignedInAt { get; init; }

    /// <summary>Restarts Windows, which asks each program to close first.</summary>
    public required Action Restart { get; init; }

    /// <summary>Signs the account out that Tunero runs as; Windows asks each program to close first.</summary>
    public required Action SignOut { get; init; }

    /// <summary>The real system. Reads only where this process runs from; everything else is read when it is asked for.</summary>
    public static WindowSystem ForThisPc(AppServices services, AppSettings settings)
    {
        var install = InstallFacts.ForThisProcess(services);
        return new WindowSystem
        {
            Scan = new AppScanSource(services, CatalogData.Current, settings),
            Install = install,
            Setup = SetupChecks.ForThisPc(services.Context.Registry),
            InstallSteps = startMenuFolder => InstallService.Steps.ForThisPc(install.ExePath ?? "", startMenuFolder, services.Context.Registry),
            CheckRelease = UpdateService.CheckGitHubAsync,
            Update = new UpdateSteps(),
            Launch = new Launch(),
            FindProgram = GuidePrograms.Find,
            OtherCopyRuns = Program.OtherCopyHoldsDataFolder,
            PawnIoInstalled = () => Optimizer.Core.Tools.Sensors.PawnIoInstalled,
            MediaCatalog = InstallMediaSystem.CatalogSource(services),
            MediaBuild = InstallMediaSystem.BuildAsync,
            Media = window => InstallMediaSystem.ForThisPc(services, window.ProfileId, window.Theme, window.ShowInExplorer, install.IsPublishedExe),
            CleanMediaLeftovers = ct => InstallMediaSystem.CleanLeftoversAsync(ct),
            CopyText = ClipboardText.TryCopy,
            CopyPicture = ClipboardText.TryCopy,
            LastBenchmark = () => Optimizer.Core.Measure.BenchmarkStore.Latest(Optimizer.Core.Measure.BenchmarkStore.DefaultFolder),
            OlderLogs = () => Optimizer.Core.Reports.OlderLogs.Read(Optimizer.Core.Logging.Log.Directory, Optimizer.Core.Logging.Log.CurrentFile),
            OpenRegistryKey = (hive, path) => RegistryEditor.Open(services.Context.Registry, services.Elevation, hive, path),
            Say = Announcer.Say,
            Now = () => DateTime.Now,
            SignedInAt = Optimizer.Core.Platform.SignInTime.Read,
            Restart = () => Optimizer.Core.Platform.ProcessLauncher.StartDetached(Optimizer.Core.Platform.ProcessLauncher.Info("shutdown.exe", "/r /t 0")),
            SignOut = () => Optimizer.Core.Platform.ProcessLauncher.StartDetached(Optimizer.Core.Platform.ProcessLauncher.Info("shutdown.exe", "/l")),
        };
    }
}
