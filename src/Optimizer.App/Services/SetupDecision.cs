using System.IO;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>What the start shows with the first results: the offer to install, or the Start menu question.</summary>
public enum SetupOffer
{
    /// <summary>The Start menu question (<see cref="ViewModels.MainViewModel.OfferStartMenuEntry"/>), as for every copy the setup is not for.</summary>
    StartMenuQuestion,

    /// <summary>The card on the Overview (<see cref="ViewModels.MainViewModel.InstallOffered"/>), until it is answered.</summary>
    InstallCard,
}

/// <param name="Offer">What to show.</param>
/// <param name="CanInstall">
/// Settings offers the install; null where the decision did not look: Settings asks for itself (<see cref="SetupDecision.CanInstallAsync"/>).
/// </param>
public sealed record SetupChoice(SetupOffer Offer, bool? CanInstall)
{
    /// <summary>This copy lies on a stick or a share: an install leaves it there (<see cref="ExeDrive"/>).</summary>
    public bool Portable { get; init; }
}

/// <summary>
/// The checks the first start's setup decides by. The app passes the real ones (<see cref="ForThisPc"/>); tests pass their
/// answers, so nothing reads this PC's registry or signatures.
/// </summary>
/// <param name="InstalledExe">Where the setup puts the exe (C:\Program Files\Tunero\Tunero.exe).</param>
/// <param name="AdminOnlyFolder">Only administrators can change the exe and the folders above it (<see cref="TrustedPath.IsAdminOnlyBelowSharedFolders"/>).</param>
/// <param name="NewerInstalled">An installed Tunero newer than this one (<see cref="InstallService.NewerInstalledCopy"/>), or null.</param>
/// <param name="TrustedFile">The exe is signed by Tunero's publisher (<see cref="AppInstall.IsTrustedFile"/>).</param>
/// <param name="RefreshEntry">Writes the Installed apps entry for the installed copy again (its version after an update).</param>
public sealed record SetupChecks(string InstalledExe, Func<string, bool> AdminOnlyFolder, Func<string?> NewerInstalled, Func<string, bool> TrustedFile,
    Action<string> RefreshEntry)
{
    /// <summary>Whether an exe lies on a stick or a share (<see cref="ExeDrive.IsPortable(string)"/>).</summary>
    public Func<string, bool> Portable { get; init; } = _ => false;

    /// <summary>The publisher an exe's signature names (<see cref="AppInstall.PublisherOf"/>), or null.</summary>
    public Func<string, string?> Publisher { get; init; } = _ => null;

    public static string DefaultInstalledExe => Path.Combine(AppInstall.DefaultFolder, AppInstall.ExeName);

    /// <summary>This process runs the copy the setup installed (<paramref name="installedExe"/>).</summary>
    public static bool IsInstalledCopy(string? exe, string installedExe) =>
        exe is not null && string.Equals(Path.GetFullPath(exe), installedExe, StringComparison.OrdinalIgnoreCase);

    /// <summary>The real checks: Program Files, the HKLM entry, the file's signature.</summary>
    public static SetupChecks ForThisPc(Optimizer.Core.Actions.IRegistryRoots machine) => new(DefaultInstalledExe, TrustedPath.IsAdminOnlyBelowSharedFolders,
        () => InstallService.NewerInstalledCopy(machine), AppInstall.IsTrustedFile, exe => WriteEntry(machine, exe))
    {
        Portable = ExeDrive.IsPortable, Publisher = AppInstall.PublisherOf,
    };

    private static void WriteEntry(Optimizer.Core.Actions.IRegistryRoots machine, string exe)
    {
        // The entry's uninstall command runs with administrator rights: only for an exe users cannot replace.
        if (!TrustedPath.IsAdminOnlyBelowSharedFolders(exe)) return;
        try
        {
            AppInstall.WriteEntry(machine, exe, AppInfo.Text, new FileInfo(exe).Length / 1024);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warn("install", $"Installed apps entry not refreshed: {ex.Message}");
        }
    }
}

/// <summary>
/// At start, with the first results: the offer to install for a signed copy run from where it was downloaded, else the Start
/// menu question. The installed copy refreshes its Installed apps entry (the version after an update).
/// </summary>
public sealed class SetupDecision(InstallFacts install, AppSettings settings, SetupChecks checks)
{
    /// <summary>This process runs the copy the setup installed into Program Files.</summary>
    public bool RunsInstalled(string? exe) => SetupChecks.IsInstalledCopy(exe, checks.InstalledExe);

    /// <summary>This copy may get the offer once its signature is checked: the note for a first start waits for that.</summary>
    public bool MayOffer => install is { ExePath: not null, IsPublishedExe: true, Elevated: true } && !settings.SetupDeclined && !RunsInstalled(install.ExePath);

    /// <summary>The publisher this copy's signature names, or null. Reads the whole exe.</summary>
    public string? Publisher() => install.ExePath is { } exe ? checks.Publisher(exe) : null;

    /// <summary><paramref name="exe"/> lies on a stick or a share: it stays there.</summary>
    public bool IsPortable(string exe) => checks.Portable(exe);

    /// <param name="plainStart">The start had no switches (<see cref="SingleInstance.Applies"/>).</param>
    public async Task<SetupChoice> DecideAsync(bool plainStart)
    {
        var exe = install.ExePath;
        if (exe is null || !install.IsPublishedExe || !install.Elevated) return new(SetupOffer.StartMenuQuestion, null);
        if (RunsInstalled(exe))
        {
            await Task.Run(() => checks.RefreshEntry(exe));
            return new(SetupOffer.StartMenuQuestion, null);
        }
        // The signature check reads the whole exe (about 70 MB): off the UI thread, and only when the rest allows the offer.
        var (installable, installedHere, portable) = await Task.Run(() =>
        {
            var (possible, here) = MayInstall(exe);
            return (!possible ? false : plainStart && !settings.SetupDeclined ? checks.TrustedFile(exe) : (bool?)null, here, checks.Portable(exe));
        });
        var offer = AppInstall.ShouldOffer(true, true, plainStart, false, settings.SetupDeclined, installedHere, installable == true);
        return new(offer ? SetupOffer.InstallCard : SetupOffer.StartMenuQuestion, installable) { Portable = portable };
    }

    /// <summary>This copy can install itself: Settings asks when it is opened, where the start left it open.</summary>
    public async Task<bool> CanInstallAsync() =>
        install is { ExePath: { } exe, IsPublishedExe: true, Elevated: true } && !RunsInstalled(exe) && await Task.Run(() => MayInstall(exe).Possible && checks.TrustedFile(exe));

    /// <summary>What an install needs besides the signature: a copy of its own in a folder of the user, and no newer one installed, which an older download does not replace.</summary>
    private (bool Possible, bool InstalledHere) MayInstall(string exe)
    {
        var here = checks.AdminOnlyFolder(exe);
        return (!here && install.Package is null && checks.NewerInstalled() is null, here);
    }
}
