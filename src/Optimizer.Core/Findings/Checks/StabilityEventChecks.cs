using System.Globalization;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Stability;

namespace Optimizer.Core.Findings.Checks;

/// <summary>Fact values the stability checks share.</summary>
internal static class StabilityFacts
{
    public static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    public static string Time(DateTime utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string Day(DateTime utc) => utc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>"0x00000124 WHEA_UNCORRECTABLE_ERROR, 3 times, last on 2026-12-20", in a template of its own for one time.</summary>
    public static string Counted(int count, string what, string day) =>
        count == 1 ? Labels.Compose("countedOne", what, day) : Labels.Compose("counted", what, Number(count), day);

    /// <summary>The first two names and how many follow ("A, B, +3"): a summary has room for no more, and the facts list all.</summary>
    public static string Names(IEnumerable<string> names, int total)
    {
        var shown = names.Take(2).ToList();
        return string.Join(", ", total > shown.Count ? shown.Append($"+{Number(total - shown.Count)}") : shown);
    }

    /// <summary>
    /// Steps of <see cref="Finding.Severity"/> for a count that grows. A check gives a worse kind of fault a higher
    /// <paramref name="kind"/>, so ignoring a loose cable does not hide a bad sector that comes later.
    /// </summary>
    public static int Step(int kind, int count) => kind * 10 + count switch { < 5 => 1, < 20 => 2, < 100 => 3, _ => 4 };

    /// <summary>Before and since the last changes with Tunero.</summary>
    public static IEnumerable<Fact> Compared(BeforeAndAfter? compared) => compared is null ? [] : [new Fact("fact.sinceOwnChanges", compared.Fact())];

    public static IEnumerable<Fact> Installed(IEnumerable<SystemChange> changes) =>
        changes.Select(c => new Fact("fact.installedBefore", $"{(c.Kind == SystemChangeKind.DriverInstall && c.Code is { } version ? $"{c.Subject} {version}" : c.Subject)}, {Day(c.Time)}"));
}

/// <summary>
/// A.hardwareErrors: errors the processor, the memory or a PCI Express device reported to Windows (WHEA-Logger). A fatal
/// one is a problem. Corrected ones cost nothing by themselves: from three in 30 days, or on the day of an unexpected
/// shutdown, they are a problem; fewer are a note. PCI Express corrects single errors all the time on some boards, so they
/// are a note from ten a day on, and a problem only when the graphics card or drive behind them has faults too.
/// </summary>
public sealed class HardwareErrorCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.hardwareErrors";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>Corrected errors of the processor or memory in 30 days that make a problem.</summary>
    public const int CorrectedLimit = 3;

    /// <summary>Corrected errors of one PCI Express device on one day that make a note.</summary>
    public const int PciPerDay = 10;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Stability?.HardwareErrors is not { } errors)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        var shutdowns = p.Extras.UnexpectedShutdowns;
        var parts = new[] { HardwarePart.Processor, HardwarePart.Memory }.Select(part => Judge(part, errors.Where(e => e.Part == part).ToList(), shutdowns)).ToList();
        var pci = errors.Where(e => e.Part == HardwarePart.PciExpress).GroupBy(e => e.Device?.DisplayName).Select(g => (Device: g.First().Device, Events: g.ToList())).ToList();
        parts.Add((HardwarePart.PciExpress, pci.Select(d => StabilityRules.MostPerDay(d.Events.Select(e => e.Time)) < PciPerDay ? FindingStatus.Ok
            : FaultsBehind(d.Device, p.Extras) ? FindingStatus.Problem : FindingStatus.Info).OrderBy(Rank).FirstOrDefault(FindingStatus.Ok)));

        var worst = parts.OrderBy(x => Rank(x.Status)).First();
        var status = worst.Status;
        var fatal = errors.Any(e => e.Fatal);
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = status == FindingStatus.Ok ? null : worst.Part switch { HardwarePart.Processor => "processor", HardwarePart.Memory => "memory", _ => "pcie" },
            Severity = status == FindingStatus.Ok ? null : fatal ? StabilityFacts.Step(2, errors.Count(e => e.Fatal)) : StabilityFacts.Step(worst.Part == HardwarePart.PciExpress ? 0 : 1, errors.Count(e => e.Part == worst.Part)),
            Impact = status == FindingStatus.Problem ? 3 : 1,
            Effects = [Effect.Stability],
            Facts =
            [
                .. Fact(errors, HardwarePart.Processor, true), .. Fact(errors, HardwarePart.Processor, false),
                .. Fact(errors, HardwarePart.Memory, true), .. Fact(errors, HardwarePart.Memory, false),
                .. pci.Select(d => new Fact("fact.pcieErrors", StabilityFacts.Counted(d.Events.Count, d.Device?.DisplayName ?? "PCI Express", StabilityFacts.Day(d.Events.Max(e => e.Time))))),
                .. errors.Count == 0 ? Array.Empty<Fact>() : StabilityFacts.Compared(BeforeAndAfter.Compare(errors.Select(e => e.Time), p.Extras.OwnChanges, p.Extras.Stability.Since, DateTime.UtcNow)),
            ],
            Params = new Dictionary<string, string>
            {
                ["count"] = StabilityFacts.Number(errors.Count(e => e.Part == worst.Part)),
                ["one"] = errors.Count(e => e.Part == worst.Part) == 1 ? "yes" : "",
                ["fatal"] = fatal ? "yes" : "",
                ["few"] = !fatal && errors.Count > 0 && status == FindingStatus.Ok ? "yes" : "",
                ["device"] = pci.OrderByDescending(d => d.Events.Count).FirstOrDefault().Device?.DisplayName ?? "",
            },
        };
    }

    private static (HardwarePart Part, FindingStatus Status) Judge(HardwarePart part, List<HardwareError> errors, IReadOnlyList<UnexpectedShutdown>? shutdowns) =>
        (part, errors.Count == 0 ? FindingStatus.Ok
            : errors.Count >= CorrectedLimit || errors.Any(e => e.Fatal || StabilityRules.OnDayOfShutdown(e.Time, shutdowns)) ? FindingStatus.Problem : FindingStatus.Info);

    private static int Rank(FindingStatus s) => s switch { FindingStatus.Problem => 0, FindingStatus.Info => 1, _ => 2 };

    /// <summary>The graphics card or drives behind the link have faults of their own in the log.</summary>
    private static bool FaultsBehind(PciErrorDevice? device, HardwareExtras extras) => device?.Use switch
    {
        PciUse.Graphics => GraphicsIncident.From(extras.Stability!.GraphicsEvents ?? [], extras.Stability.ProgramFaults, extras.UnexpectedShutdowns).Any(i => i.Confirmed),
        PciUse.Storage => extras.Stability!.DriveEvents?.Any(e => e.Kind is not (DriveEventKind.PagingError or DriveEventKind.FileSystemScan)) == true,
        _ => false,
    };

    private static IEnumerable<Fact> Fact(IReadOnlyList<HardwareError> errors, HardwarePart part, bool fatal)
    {
        var some = errors.Where(e => e.Part == part && e.Fatal == fatal).ToList();
        if (some.Count == 0) yield break;
        yield return new Fact(fatal ? "fact.fatalErrors" : "fact.correctedErrors", StabilityFacts.Counted(some.Count, $"@part{part}", StabilityFacts.Day(some.Max(e => e.Time))));
    }
}

/// <summary>
/// A.gpuResets: the graphics card stopped answering and Windows reset it (Display 4101, live dumps), in the last 30 days.
/// Once is a note; three times, twice on one day or right before an unexpected shutdown is a problem. Errors only NVIDIA's
/// driver logged stay a note whatever their number, since NVIDIA does not say what they mean, and a single one passes: the
/// driver writes one now and then on a PC that works.
/// </summary>
public sealed class GraphicsResetCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.gpuResets";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>Resets in 30 days that make a problem.</summary>
    public const int Limit = 3;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Stability is not { GraphicsEvents: { } events } data)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        var incidents = GraphicsIncident.From(events, data.ProgramFaults, p.Extras.UnexpectedShutdowns);
        var resets = incidents.Where(i => i.Confirmed).ToList();
        var errors = incidents.Where(i => !i.Confirmed).ToList();
        var times = resets.Select(i => i.Time).ToList();
        var status = resets.Count >= Limit || StabilityRules.MostPerDay(times) >= 2 || resets.Any(i => i.BeforeShutdown) ? FindingStatus.Problem
            : resets.Count > 0 || errors.Count > 1 ? FindingStatus.Info : FindingStatus.Ok;
        var driver = data.Changes?.FirstOrDefault(d => d.Graphics);
        // The driver is a suspect when it was quiet for a week before its install and no longer is.
        var sinceDriver = resets.Count > 0 && driver is not null && data.Since is { } since && (driver.Time - since).TotalDays >= BeforeAndAfter.LeastDays && times.All(t => t >= driver.Time);
        var vendor = GraphicsDrivers.VendorOf(incidents.Select(i => i.Driver).FirstOrDefault(d => d is not null)) ?? p.Gpus?.FirstOrDefault(g => g.Kind == GpuKind.Discrete)?.Vendor;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = status == FindingStatus.Ok ? null : resets.Count > 0 ? "resets" : "driverErrors",
            Severity = status == FindingStatus.Ok ? null : resets.Any(i => i.BeforeShutdown) ? StabilityFacts.Step(2, resets.Count) : resets.Count > 0 ? StabilityFacts.Step(1, resets.Count) : StabilityFacts.Step(0, errors.Count),
            Impact = status == FindingStatus.Problem ? 3 : 1,
            Effects = [Effect.Stability],
            Facts =
            [
                new("fact.gpuResets", StabilityFacts.Number(resets.Count)),
                .. resets.Count == 0 ? Array.Empty<Fact>() : [new Fact("fact.lastGpuReset", StabilityFacts.Time(times[0]))],
                .. errors.Count == 0 ? Array.Empty<Fact>() : [new Fact("fact.gpuDriverErrors", StabilityFacts.Number(errors.Count)), new Fact("fact.lastGpuDriverError", StabilityFacts.Time(errors[0].Time))],
                .. events.Count(e => e.Kind == GraphicsEventKind.ReportedByUser) is > 0 and var reported ? [new Fact("fact.blackScreenReports", StabilityFacts.Number(reported))] : Array.Empty<Fact>(),
                .. driver is null ? Array.Empty<Fact>() : [new Fact("fact.gpuDriverInstalled", $"{driver.Subject} {driver.Code}".TrimEnd() + $", {StabilityFacts.Day(driver.Time)}")],
                .. resets.Count == 0 ? [] : StabilityFacts.Compared(BeforeAndAfter.Compare(times, p.Extras.OwnChanges, data.Since, DateTime.UtcNow)),
            ],
            Params = new Dictionary<string, string>
            {
                ["count"] = StabilityFacts.Number(resets.Count > 0 ? resets.Count : errors.Count),
                ["one"] = resets.Count == 1 ? "yes" : "",
                ["beforeShutdown"] = resets.Any(i => i.BeforeShutdown) ? "yes" : "",
                ["sinceDriver"] = sinceDriver ? StabilityFacts.Day(driver!.Time) : "",
                ["driverUrl"] = vendor switch
                {
                    Vendor.Nvidia => "https://www.nvidia.com/en-us/drivers/", Vendor.Amd => "https://www.amd.com/en/support/download/drivers.html",
                    Vendor.Intel => "https://www.intel.com/content/www/us/en/download-center/home.html", _ => "",
                },
                ["nvidia"] = vendor == Vendor.Nvidia ? "yes" : "",
            },
        };
    }
}

/// <summary>
/// A.storageErrors: what Windows logged about the drives in the last 30 days. A bad sector or a failed read or write, and
/// damage in a file system, is a problem on a drive inside the PC from the first time on. A drive that answers late
/// (retries, resets of its controller) is one only when it happens again and again or right before an unexpected shutdown:
/// Microsoft calls an occasional timeout part of the normal operation. On an external drive all of it is a note.
/// </summary>
public sealed class StorageErrorCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.storageErrors";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>Repeated reads or writes in 30 days, on at least two days, that make a problem; on one day this many make a note.</summary>
    public const int Retries = 5, RetriesPerDay = 3;

    /// <summary>Resets or errors of a storage controller in 30 days that make a problem.</summary>
    public const int Resets = 3;

    /// <summary>Events of one fault: a reset is followed by the retries it caused.</summary>
    private static readonly TimeSpan OneFault = TimeSpan.FromSeconds(60);

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Stability?.DriveEvents is not { } events)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        List<DriveEvent> Of(params DriveEventKind[] kinds) => events.Where(e => kinds.Contains(e.Kind)).ToList();
        var defects = Of(DriveEventKind.BadBlock, DriveEventKind.HardwareFailure);
        // A volume that is gone cannot be checked; its number or letter may belong to another drive by now.
        var damage = Of(DriveEventKind.FileSystemDamage).Where(e => VolumeOf(p, e.Volume) is not null).ToList();
        IReadOnlyList<DateTime> Faults(DriveEventKind kind) => StabilityRules.Incidents(Of(kind).Where(e => IsInternal(p, e.Disk)).Select(e => e.Time), OneFault);
        IReadOnlyList<DateTime> retries = Faults(DriveEventKind.Retry), resets = Faults(DriveEventKind.ControllerReset), controller = Faults(DriveEventKind.ControllerError);
        var late = retries.Concat(resets).Concat(controller).ToList();
        var lateStatus = retries.Count >= Retries && StabilityRules.DaysWith(retries) >= 2 || resets.Count >= Resets || StabilityRules.MostPerDay(resets) >= 2 || controller.Count >= Resets
                || late.Any(t => StabilityRules.BeforeShutdown(t, p.Extras.UnexpectedShutdowns)) ? FindingStatus.Problem
            : StabilityRules.MostPerDay(retries) >= RetriesPerDay || resets.Count >= 2 || controller.Count > 0 ? FindingStatus.Info : FindingStatus.Ok;
        var (variant, status) =
            defects.Any(e => IsInternal(p, e.Disk)) ? ("defect", FindingStatus.Problem)
            : damage.Any(e => p.Storage?.DiskOf(VolumeOf(p, e.Volume))?.BusType != DiskBus.Usb) ? ("fileSystem", FindingStatus.Problem)
            : lateStatus == FindingStatus.Problem ? ("timeouts", FindingStatus.Problem)
            : defects.Count > 0 ? ("defect", FindingStatus.Info)
            : damage.Count > 0 ? ("fileSystem", FindingStatus.Info)
            : lateStatus == FindingStatus.Info ? ("timeouts", FindingStatus.Info)
            : ((string?)null, FindingStatus.Ok);
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = variant,
            Severity = variant switch
            {
                "defect" => StabilityFacts.Step(2, defects.Count), "fileSystem" => StabilityFacts.Step(1, damage.Count), "timeouts" => StabilityFacts.Step(0, late.Count), _ => null,
            },
            Impact = status == FindingStatus.Problem ? variant == "timeouts" ? 3 : 4 : 1,
            Effects = [Effect.Stability],
            Facts =
            [
                .. defects.GroupBy(e => e.Disk).Select(g => new Fact("fact.driveDefects", Counted(g.ToList(), DiskName(p, g.Key)))),
                .. damage.GroupBy(e => e.Volume).Select(g => new Fact("fact.fileSystemDamage", Counted(g.ToList(), g.Key!))),
                .. Of(DriveEventKind.Retry).GroupBy(e => e.Disk).Select(g => new Fact("fact.driveRetries", Counted(g.ToList(), DiskName(p, g.Key)))),
                .. resets.Count + controller.Count == 0 ? Array.Empty<Fact>()
                    : [new Fact("fact.driveResets", StabilityFacts.Number(resets.Count + controller.Count)), new Fact("fact.lastDriveReset", StabilityFacts.Time(resets.Concat(controller).Max()))],
            ],
            Params = new Dictionary<string, string>
            {
                ["disk"] = variant switch
                {
                    "defect" => string.Join(", ", defects.OrderByDescending(e => IsInternal(p, e.Disk)).Select(e => ShortName(p, e.Disk)).OfType<string>().Distinct().Take(2)),
                    "fileSystem" => string.Join(", ", damage.Select(e => e.Volume).Distinct().Take(3)),
                    _ => "",
                },
                ["volume"] = damage.FirstOrDefault()?.Volume ?? "",
                ["count"] = StabilityFacts.Number(variant switch { "defect" => defects.Count, "fileSystem" => damage.Count, _ => late.Count }),
                ["beforeShutdown"] = late.Any(t => StabilityRules.BeforeShutdown(t, p.Extras.UnexpectedShutdowns)) ? "yes" : "",
                ["few"] = status == FindingStatus.Ok && late.Count > 0 ? "yes" : "",
            },
        };
    }

    private static string Counted(IReadOnlyCollection<DriveEvent> events, string what) => StabilityFacts.Counted(events.Count, what, StabilityFacts.Day(events.Max(e => e.Time)));

    /// <summary>The disk Windows gives this number today; null when there is none.</summary>
    private static PhysicalDisk? DiskOf(HardwareProfile p, int? number) => p.Storage?.Disks.FirstOrDefault(d => d.Number == number);

    /// <summary>A drive inside the PC. The controller's events name no drive (null): they count, since the drivers read here serve the built-in ones.</summary>
    private static bool IsInternal(HardwareProfile p, int? number) => number is null || DiskOf(p, number) is { BusType: not DiskBus.Usb };

    private static Volume? VolumeOf(HardwareProfile p, string? letter) => letter is null ? null : p.Storage?.Volumes.FirstOrDefault(v => v.Root.StartsWith(letter, StringComparison.OrdinalIgnoreCase));

    private static string? ShortName(HardwareProfile p, int? number) => DiskOf(p, number)?.FriendlyName ?? (number is { } n ? StabilityFacts.Number(n) : null);

    /// <summary>"Samsung SSD 990 PRO (disk 0)": the number can have moved to another drive since, so the page says to compare.</summary>
    private static string DiskName(HardwareProfile p, int? number) =>
        number is not { } n ? "@unknown" : DiskOf(p, n) is { } disk ? $"{disk.FriendlyName} (#{StabilityFacts.Number(n)})" : $"#{StabilityFacts.Number(n)}";
}

/// <summary>
/// A.driverPolicy: drivers Windows refuses. The Windows Driver Policy no longer trusts old cross-signed drivers: it first
/// only takes note of them (a note here), then blocks them (a problem: what needs the driver stops working). Drivers on
/// Microsoft's list of vulnerable drivers are blocked for another reason and get a text of their own.
/// </summary>
public sealed class DriverPolicyCheck : IFindingCheck
{
    public const string Id = "A.driverPolicy";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Stability?.RefusedDrivers is not { } refused)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        // The same driver is noted at every start: its newest entry counts, and "blocked" after "would be blocked".
        var drivers = refused.GroupBy(d => d.File, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(d => d.Time)!).ToList();
        List<RefusedDriver> Of(DriverRefusal r) => drivers.Where(d => d.Refusal == r).ToList();
        var (variant, named, status) =
            Of(DriverRefusal.Blocked) is { Count: > 0 } blocked ? ("blocked", blocked, FindingStatus.Problem)
            : Of(DriverRefusal.Vulnerable) is { Count: > 0 } vulnerable ? ("vulnerable", vulnerable, FindingStatus.Info)
            : Of(DriverRefusal.WouldBlock) is { Count: > 0 } later ? ("later", later, FindingStatus.Info)
            : ((string?)null, new List<RefusedDriver>(), FindingStatus.Ok);
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = variant,
            // One more driver is worse: ignoring one does not hide the next.
            Severity = variant is null ? null : (variant == "vulnerable" ? 100 : 0) + named.Count,
            Impact = status == FindingStatus.Problem ? 3 : 1,
            Effects = [Effect.Stability],
            Facts =
            [
                .. drivers.Select(d => new Fact(d.Refusal switch
                {
                    DriverRefusal.Blocked => "fact.driverBlocked", DriverRefusal.Vulnerable => "fact.driverVulnerable", _ => "fact.driverBlockedLater",
                }, $"{d.DisplayName}, {StabilityFacts.Day(d.Time)}")),
                .. p.Extras.Stability.PolicyStage is { } stage ? [new Fact("fact.driverPolicyStage", stage == DriverPolicyStage.Enforced ? "@policyEnforced" : "@policyEvaluation")] : Array.Empty<Fact>(),
            ],
            Params = new Dictionary<string, string>
            {
                ["drivers"] = StabilityFacts.Number(named.Count),
                ["names"] = StabilityFacts.Names(named.Select(d => d.File), named.Count),
                ["one"] = named.Count == 1 ? "yes" : "",
            },
        };
    }
}

/// <summary>
/// A.problemDevices: connected devices that do not work, with the code Device Manager shows. A problem for graphics,
/// network, Bluetooth, sound and storage; a note for the rest (board devices nobody misses, devices made by programs).
/// </summary>
public sealed class ProblemDeviceCheck : IFindingCheck
{
    public const string Id = "A.problemDevices";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.ProblemDevices is not { } devices)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        var important = devices.Any(d => d.IsImportant);
        // The summary speaks of the devices that decide the result.
        var named = (important ? devices.Where(d => d.IsImportant) : devices).ToList();
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = devices.Count == 0 ? FindingStatus.Ok : important ? FindingStatus.Problem : FindingStatus.Info,
            Variant = devices.Count == 0 ? null : named.Any(d => d.HasNoDriver) ? "noDriver" : "failed",
            // One more device is worse: ignoring one that is not needed does not hide the next.
            Severity = devices.Count == 0 ? null : named.Count,
            Impact = important ? 3 : 1,
            Effects = [Effect.Stability],
            Facts = [.. devices.Select(d => new Fact("fact.problemDevice", StateText(d)))],
            Params = new Dictionary<string, string>
            {
                ["count"] = StabilityFacts.Number(devices.Count),
                ["one"] = devices.Count == 1 ? "yes" : "",
                ["names"] = StabilityFacts.Names(named.Select(d => d.DisplayName), devices.Count),
                ["virtual"] = devices.Any(d => d.IsVirtual) ? "yes" : "",
                ["blocked"] = devices.Any(d => d.Code is 48 or 52) ? "yes" : "",
                ["stopped"] = devices.Any(d => d.Code == 43) ? "yes" : "",
            },
        };
    }

    /// <summary>"Ethernet Controller (PCI 8086:15F3): no driver installed (code 28)", in the words of the language.</summary>
    public static string StateText(ProblemDevice d) => Labels.Compose(d.Code switch
    {
        ProblemDevice.NoDriver => "deviceNoDriver",
        10 => "deviceNotStarted",
        43 => "deviceStopped",
        48 or 52 => "deviceDriverBlocked",
        _ => "deviceDriverFailed",
    }, d.DisplayName, StabilityFacts.Number(d.Code));
}
