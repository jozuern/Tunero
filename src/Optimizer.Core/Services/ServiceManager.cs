using Optimizer.Core.Actions;
using Optimizer.Core.Hardware;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Services;

public sealed class ServiceCatalog
{
    public List<ServiceNote> Services { get; init; } = [];

    public ServiceNote? Find(string name) => Services.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
}

public sealed class ServiceNote : IBilingual
{
    public string Name { get; init; } = "";

    public ServiceMode Mode { get; init; } = ServiceMode.Warn;

    /// <summary>Another vendor's service: the note says what it is for, and every start type can be chosen.</summary>
    public bool Vendor { get; init; }

    public string En { get; init; } = "";
    public string De { get; init; } = "";
}

/// <summary>
/// What services.json says about a service: Manual is fine, Manual with a warning (it does something some people need),
/// or a tweak of the catalog changes it and is the better way. Services that are never changed are in
/// <see cref="ProtectedServiceCatalog"/>.
/// </summary>
public enum ServiceMode { ManualOk, Warn, Tweak }

public enum ServiceEdit { ReadOnly, ManualOnly, Full }

public sealed record ServiceRow(
    string Name,
    string DisplayName,
    string? Description,
    ServiceStart? Start,
    bool Running,
    string? ImagePath,
    string? File,
    ServiceNote? Note)
{
    /// <summary>Filled when the signature check ran.</summary>
    public SignatureInfo? Signature { get; init; }

    /// <summary>
    /// A valid signature decides. Without one (not checked yet, file not found, check failed, not signed), a file in
    /// the Windows folder counts as a Windows service, so a failed check never unlocks Disabled for it; except in the
    /// folders there that standard users can write to (Temp, Tasks, Tracing and similar), where anything can be placed.
    /// </summary>
    public bool IsMicrosoft => IsWindowsService(Signature, File);

    /// <summary>The rule of <see cref="IsMicrosoft"/> for any service file (the Startup page's service rows use it too).</summary>
    public static bool IsWindowsService(SignatureInfo? signature, string? file) => signature is { Status: SignatureStatus.Signed } s
        ? s.IsMicrosoft
        : file is { } f && f.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)
          && !Startup.CommandLine.IsInUserWritableWindowsFolder(f);

    /// <summary>
    /// One of Windows' own services: the catalog's notes know them by name (a file that cannot be checked changes nothing
    /// about that), and one it marks as another vendor's never counts as one, also when its file is in the Windows
    /// folder (the graphics driver's).
    /// </summary>
    public bool IsWindows => IsWindowsOwn(Note, IsMicrosoft);

    private static bool IsWindowsOwn(ServiceNote? note, bool isMicrosoft) => note is null ? isMicrosoft : !note.Vendor;

    /// <summary>
    /// Why this service is not changed, null when it can be. A row that was not read from this PC (<see cref="ServiceManager.List"/>)
    /// has the catalog's protection.
    /// </summary>
    public ServiceProtection? Protection
    {
        get => field ?? (Catalog.CatalogData.Current.ProtectedServices.Find(Name) is { } group ? new ServiceProtection(group) : null);
        init;
    }

    /// <summary>The services that need this one, running ones first (<see cref="ServiceDependencies"/>).</summary>
    public IReadOnlyList<ServiceDependent> Dependents { get; init; } = [];

    /// <summary>Windows starts it on an event. On Manual it still does; only Disabled ends that.</summary>
    public bool HasStartTrigger { get; init; }

    /// <summary>
    /// A per-user service: each account gets its own at sign-in, made from the template with its start type. A change is
    /// written to the template and counts from the next sign-in on, for every account.
    /// </summary>
    public bool PerUser { get; init; }

    /// <summary>Windows refuses a delayed start for it (<see cref="ServiceConfig.StartsInOrder"/>).</summary>
    public bool NoDelayedStart { get; init; }

    /// <summary>Microsoft's guide advises against turning it off, though it is not protected here.</summary>
    public bool KeepAdvised => Catalog.CatalogData.Current.ProtectedServices.Advised.Has(ServiceManager.BaseName(Name));

    /// <summary>What the manager allows without risky changes: the rule of <see cref="EditFor"/>.</summary>
    public ServiceEdit Edit => EditWhen(allowRisky: false);

    /// <param name="allowRisky">Expert mode is on.</param>
    public ServiceEdit EditWhen(bool allowRisky) => EditFor(Note, IsMicrosoft, Protection, allowRisky);

    /// <summary>The start types that can be chosen, the one it has included.</summary>
    public IReadOnlyList<ServiceStart> Choices(bool allowRisky) => EditWhen(allowRisky) switch
    {
        ServiceEdit.Full when NoDelayedStart => [.. ServiceManager.StartTypes.Where(s => s != ServiceStart.AutomaticDelayed || s == Start)],
        ServiceEdit.Full => ServiceManager.StartTypes,
        ServiceEdit.ManualOnly => [ServiceStart.Manual],
        _ => [],
    };

    /// <summary>
    /// The rule for every page that changes a service's start type (also the Startup page's switches). A protected service
    /// is never changed. Another vendor's can get any start type. One of Windows' own can go to Manual where the catalog
    /// explains it; everything else about those is a risky change (<paramref name="allowRisky"/>).
    /// </summary>
    public static ServiceEdit EditFor(ServiceNote? note, bool isMicrosoft, ServiceProtection? protection, bool allowRisky = false) =>
        protection is not null ? ServiceEdit.ReadOnly
        : allowRisky || !IsWindowsOwn(note, isMicrosoft) ? ServiceEdit.Full
        : note?.Mode is ServiceMode.ManualOk or ServiceMode.Warn ? ServiceEdit.ManualOnly
        : ServiceEdit.ReadOnly;
}

/// <summary>Service list for the services manager: WMI for state and paths, the registry for the exact start type.</summary>
public static class ServiceManager
{
    /// <summary>The start types a service can be set to (Boot and System are for drivers).</summary>
    public static readonly IReadOnlyList<ServiceStart> StartTypes = [ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled];

    public static IReadOnlyList<ServiceRow> List(IServiceManager services, ServiceCatalog catalog, ProtectedServiceCatalog? protectedServices = null)
    {
        var rows = new List<ServiceRow>();
        foreach (var s in Wmi.Query("SELECT Name, DisplayName, Description, State, PathName, ServiceType FROM Win32_Service"))
        {
            var name = s.Str("Name");
            if (name.Length == 0) continue;
            var image = s.Str("PathName");
            // The service manager expands the path with the machine's variables, not the signed-in user's.
            var file = CommandLine.ImagePath(image, Platform.PathExpander.Machine.Expand);
            if (file is not null && Path.GetFileName(file).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase))
                file = CommandLine.FilePath(Platform.Reg.HklmUnexpanded($@"SYSTEM\CurrentControlSet\Services\{name}\Parameters", "ServiceDll"), Platform.PathExpander.Machine.Expand) ?? file;
            // WMI hands a name or description on as "@file,-id" when Windows cannot resolve it.
            rows.Add(new ServiceRow(name, StartupScanner.ReadableName(s.Str("DisplayName"), file, name), NullIfEmpty(StartupScanner.ResolveIndirect(s.Str("Description"))), services.GetStartType(name),
                string.Equals(s.Str("State"), "Running", StringComparison.OrdinalIgnoreCase), NullIfEmpty(image), file, catalog.Find(BaseName(name))));
        }
        var facts = new ServiceFacts(services.Configs(), rows.Where(r => r.Running).Select(r => r.Name), protectedServices);
        return rows.Select(facts.AddTo).OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// What to know before <paramref name="change"/> turns a service off: the services that need it, and that Microsoft
    /// advises against it. Nothing for the other start types: Windows starts a service on Manual when another one needs it.
    /// </summary>
    public static IReadOnlyList<string> Warnings(ServiceAction change, IServiceManager services, string lang, ProtectedServiceCatalog? protectedServices = null) =>
        Warnings(change, DependenciesNow(services), lang, protectedServices);

    /// <summary>The same for one of several, which share what was read about all services (<see cref="DependenciesNow"/>).</summary>
    public static IReadOnlyList<string> Warnings(ServiceAction change, Lazy<ServiceDependencies> all, string lang, ProtectedServiceCatalog? protectedServices = null)
    {
        if (change.StartType != ServiceStart.Disabled) return [];
        var warnings = new List<string>();
        if (ServiceDependencies.Text(all.Value.Of(change.Name), lang) is { } text) warnings.Add(text);
        var advised = (protectedServices ?? Catalog.CatalogData.Current.ProtectedServices).Advised;
        if (advised.Has(change.Name)) warnings.Add(advised.Text(lang));
        return warnings;
    }

    /// <summary>Which service needs which one and what runs, read when it is asked for the first time.</summary>
    public static Lazy<ServiceDependencies> DependenciesNow(IServiceManager services) =>
        new(() => new ServiceDependencies(services.Configs(), name => services.IsRunning(name) == true));

    /// <summary>Per-user services have a suffix (CDPUserSvc_1a2b3c); the catalog uses the template name.</summary>
    public static string BaseName(string name)
    {
        var i = name.LastIndexOf('_');
        return i > 0 && name.Length - i - 1 is >= 4 and <= 8 && name[(i + 1)..].All(char.IsAsciiHexDigit) ? name[..i] : name;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>
    /// The service whose start type counts. A per-user service instance (SERVICE_USERSERVICE_INSTANCE, 0x80 in its
    /// type) is created from its template at each sign-in with a new suffix: Windows reads the start type from the
    /// template, so a change and its backup belong there.
    /// </summary>
    public static string StartTypeOwner(string serviceName) =>
        Platform.Reg.HklmInt($@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Type") is { } type && (type & 0x80) != 0 ? BaseName(serviceName) : serviceName;

    /// <summary>
    /// One id per service, whatever start type is chosen: the backup keeps the true original across several changes,
    /// and only the latest choice counts for detection (an earlier choice is not reported as reset by Windows).
    /// </summary>
    public static string ChangeId(string serviceName) => $"service.start.{Tweaks.TweakIds.Slug(serviceName)}";

    /// <summary>
    /// Engine tweak for a start type change (backup and undo). Null for a protected service. A change that is a risky one
    /// (<see cref="ServiceRow.EditFor"/>) is Expert: the engine applies it only in Expert mode, whoever asks.
    /// </summary>
    public static TweakDefinition? Change(ServiceRow row, ServiceStart start)
    {
        if (row.Start == start || !row.Choices(allowRisky: true).Contains(start)) return null;
        var risky = !row.Choices(allowRisky: false).Contains(start);
        var owner = row.PerUser ? BaseName(row.Name) : StartTypeOwner(row.Name);
        return new TweakDefinition
        {
            Id = ChangeId(owner),
            Docs = "service.change",
            Subject = row.DisplayName,
            Category = "Services",
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Risk = risky ? Risk.Expert : row.Note?.Mode == ServiceMode.Warn || start == ServiceStart.Disabled ? Risk.Moderate : Risk.Safe,
            // Disabling a service nobody reviewed can break the program it belongs to.
            Preview = start == ServiceStart.Disabled,
            Hidden = true,
            // The accounts' own instances are made from the template at sign-in; there is nothing to stop or start before.
            SignOut = row.PerUser,
            Actions = [new ServiceAction { Name = owner, StartType = start, StopNow = start == ServiceStart.Disabled && !row.PerUser }],
            Sources = ["https://learn.microsoft.com/en-us/windows/win32/api/winsvc/nf-winsvc-changeserviceconfigw"],
        };
    }
}

/// <summary>
/// What the registration of this PC's services says about one of them, for its row: why it is protected, which services
/// need it, whether an event starts it, and whether each account has its own.
/// </summary>
/// <param name="running">The names of the services that run now.</param>
public sealed class ServiceFacts(IReadOnlyList<ServiceConfig> configs, IEnumerable<string> running, ProtectedServiceCatalog? protectedServices = null)
{
    private readonly Dictionary<string, ServiceConfig> _byName = configs.DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyDictionary<string, ServiceProtection> _protections = ServiceProtections.Of(configs, protectedServices ?? Catalog.CatalogData.Current.ProtectedServices);
    private readonly ServiceDependencies _dependencies = new(configs, running.ToHashSet(StringComparer.OrdinalIgnoreCase).Contains);

    /// <summary>
    /// The row with these facts. The name of a per-user service loses the number of this sign-in, and its start type is the one
    /// of the template: that is what a change writes, while the instance keeps its own until the next sign-in.
    /// </summary>
    public ServiceRow AddTo(ServiceRow row)
    {
        var config = _byName.GetValueOrDefault(row.Name);
        var perUser = config is { IsPerUserInstance: true } or { IsPerUserTemplate: true };
        var owner = perUser ? ServiceManager.BaseName(row.Name) : row.Name;
        return row with
        {
            DisplayName = perUser ? ServiceManager.BaseName(row.DisplayName) : row.DisplayName,
            Start = perUser ? _byName.GetValueOrDefault(owner)?.Start ?? row.Start : row.Start,
            Protection = _protections.GetValueOrDefault(owner),
            Dependents = _dependencies.Of(owner),
            HasStartTrigger = (_byName.GetValueOrDefault(owner) ?? config)?.HasStartTrigger == true,
            NoDelayedStart = (_byName.GetValueOrDefault(owner) ?? config)?.StartsInOrder == true,
            PerUser = perUser,
        };
    }
}
