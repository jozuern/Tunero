using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Power;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

/// <summary>The opt-in parts of an export, as ticked on the Changes page or named with --include.</summary>
public sealed record ExportParts(bool RemovedApps = false, bool Services = false, bool Startup = false, bool Existing = false, bool Installed = false, bool Power = false);

/// <param name="SetOutside">How many settings are on without a change of Tunero, whether or not the export takes them.</param>
/// <param name="DefaultUnknown">For how many of those no source states the Windows default, so they may be Windows' own.</param>
/// <param name="ProgramsPartly">winget could not list the installed programs: only those on Tunero's own list are in the file.</param>
public sealed record ExportContent(ExportSections Sections, int SetOutside, int DefaultUnknown, bool ProgramsPartly);

/// <summary>
/// What the opt-in sections of the changes file need from this PC, for the window and the command line alike: the
/// sections for an export, and for an import what this PC has (only for the sections the file brings). All of it reads
/// the system for seconds: call it off the UI thread.
/// </summary>
public static class TransferData
{
    /// <summary>
    /// The chosen sections: removed reviewed apps, the service and startup changes of this app that are in place, the settings
    /// that are on without it, the installed programs winget or Tunero's app list knows, and the power plan settings it changed.
    /// </summary>
    /// <param name="states">The catalog tweaks of the scan.</param>
    /// <param name="winget">winget from the protected package folder; asked only for the installed programs.</param>
    public static async Task<ExportContent> SectionsAsync(AppServices services, Facts facts, HardwareProfile? profile, IReadOnlyList<TweakStatus> states, ExportParts parts, string? winget)
    {
        var applied = parts.Services || parts.Startup || parts.Power
            ? services.Store.All().Select(services.Engine.Resolve).OfType<TweakDefinition>()
                .Where(t => services.Engine.DetectState(t, facts) is TweakState.Applied or TweakState.PendingRestart).ToList()
            : [];
        var (outside, unsure) = ChangeTransfer.SetOutside(states, services.Engine.CompareWithDefault);
        (IReadOnlySet<string> Ids, bool FromWinget)? programs = parts.Installed ? await InstalledAsync(services, profile, winget) : null;
        return new ExportContent(new ExportSections(
            parts.RemovedApps ? ChangeTransfer.AppSection(new DebloatService(services.Context.Processes, AppServices.DataFolder).Removed(), CatalogData.Current.Appx) : null,
            parts.Services ? ChangeTransfer.ServiceSection(applied) : null,
            parts.Startup ? ChangeTransfer.StartupSection(applied) : null)
        {
            Existing = parts.Existing ? outside : null,
            Installed = programs?.Ids.ToList(),
            Power = parts.Power ? ChangeTransfer.PowerSection(applied) : null,
            Values = ChangeTransfer.ValuesOf(states),
        }, outside.Count, unsure, programs is { FromWinget: false });
    }

    /// <summary>The installed programs winget or Tunero's app list knows, with the trusted winget.</summary>
    public static async Task<IReadOnlySet<string>> InstalledIdsAsync(AppServices services, HardwareProfile? profile) =>
        (await InstalledAsync(services, profile, Winget.FindTrusted())).Ids;

    /// <summary>The installed programs as winget ids: what winget lists, and the apps of the reviewed list the scan found.</summary>
    private static async Task<(IReadOnlySet<string> Ids, bool FromWinget)> InstalledAsync(AppServices services, HardwareProfile? profile, string? winget)
    {
        var programs = profile?.Extras?.Programs ?? [];
        var ids = CatalogData.Current.Apps.Apps.Where(a => a.IsInstalled(programs)).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (winget is null) return (ids, false);
        try
        {
            ids.UnionWith((await Winget.ListInstalledAsync(services.Context.Processes, winget, CancellationToken.None)).Select(p => p.Id));
            return (ids, true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Log.Warn("transfer", $"installed programs not read from winget: {ex.Message}");
            return (ids, false);
        }
    }

    /// <summary>
    /// <paramref name="applied"/> with the "set back to the Windows default" changes among <paramref name="ids"/> that are in
    /// place: the scan reads the catalog's own tweaks only.
    /// </summary>
    public static IReadOnlySet<string> WithDefaults(AppServices services, Facts facts, IReadOnlySet<string> applied, IEnumerable<string> ids) =>
        ids.Where(WindowsDefaults.IsDefaultId).Distinct(StringComparer.Ordinal)
            .Where(id => ChangeTransfer.Resolve(services.Catalog, id) is { } t && services.Engine.DetectState(t, facts) is TweakState.Applied or TweakState.PendingRestart)
            .Concat(applied).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// What this PC has for the file's sections; null when the file has none. A part that cannot be read (Get-AppxPackage
    /// failed) stays null, so its entries count as not for this PC and the rest of the file still applies.
    /// </summary>
    /// <param name="winget">winget from the protected package folder; asked only when the file names installed programs.</param>
    /// <param name="usage">The usage profile chosen on this PC.</param>
    public static async Task<TransferTargets?> TargetsAsync(AppServices services, TransferFile file, HardwareProfile? profile, string? winget, string? usage)
    {
        var numbers = (file.Values?.Keys ?? []).Concat(file.ExistingValues?.Keys ?? []).ToList();
        if (file.Apps is null && file.Services is null && file.Startup is null && file.Installed is null && file.Power is null && file.Profile is null && numbers.Count == 0) return null;
        // The services also for a startup entry of a service: the import keeps to the Services page's rules for it.
        var rows = file.Services is { Count: > 0 } || file.Startup?.Any(s => s.Kind == StartupKind.Service) == true
            ? Read("services", () => ServiceManager.List(services.Context.Services, CatalogData.Current.Services)) : null;
        var entries = file.Startup is { Count: > 0 }
            ? Read("startup", () => new StartupScanner(services.Context.Registry, services.Context.Tasks, services.ProfilePath).ScanAll()) : null;
        var apps = file.Apps is { Count: > 0 } && profile is not null
            ? Read("apps", () => DebloatService.Offer(CatalogData.Current.Appx,
                new DebloatService(services.Context.Processes, AppServices.DataFolder).ListInstalled(allUsers: services.Elevation.IsElevated), profile, CatalogData.Current))
            : null;
        return new TransferTargets(rows, entries, apps)
        {
            AppList = CatalogData.Current.Apps,
            InstalledIds = file.Installed is { Count: > 0 } && winget is not null ? (await InstalledAsync(services, profile, winget)).Ids : null,
            Power = file.Power is { Count: > 0 } && services.Context.PowerSettings is { } reader
                ? PowerSettings.Read(services.Context.Power, reader, services.Catalog, Loc.Instance.Language) : null,
            Profiles = CatalogData.Current.Profiles,
            CurrentProfile = usage,
            Values = numbers.Count > 0 ? services.Engine.ValuesOf(numbers.Select(services.Catalog.Get).OfType<TweakDefinition>()) : null,
        };
    }

    private static IReadOnlyList<T>? Read<T>(string part, Func<IReadOnlyList<T>> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Warn("transfer", $"{part} not read for the import: {ex.Message}");
            return null;
        }
    }
}
