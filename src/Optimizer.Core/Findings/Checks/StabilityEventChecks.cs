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
    public static string Counted(int count, string what, string day, bool more = false) =>
        count == 1 && !more ? Labels.Compose("countedOne", what, day) : Labels.Compose("counted", what, Number(count, more), day);

    /// <summary>"1000+" when the log holds more than were read.</summary>
    public static string Number(int n, bool more) => more ? Number(n) + "+" : Number(n);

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
/// A.hardwareErrors: errors the processor, the memory, a PCI Express device or an unnamed part reported to Windows
/// (WHEA-Logger). A fatal one is a problem. Corrected ones cost nothing by themselves: from three in 30 days, or on the day of
/// an unexpected shutdown, they are a problem; fewer are a note. PCI Express corrects single errors all the time on some
/// boards, so they are a note from ten a day on, and a problem only when the graphics card or drive behind them has faults
/// too. Corrected ones of other parts stay a note: nobody can say what they are worth.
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
        // The worst device first, and of equal ones that with more errors: the page names it.
        var pci = errors.Where(e => e.Part == HardwarePart.PciExpress).GroupBy(e => e.Device?.DisplayName)
            .Select(g => (Device: g.First().Device, Events: g.ToList(), Status: JudgePci(g.First().Device, g.ToList(), p.Extras)))
            .OrderBy(d => Rank(d.Status)).ThenByDescending(d => d.Events.Any(e => e.Fatal)).ThenByDescending(d => d.Events.Count).ToList();
        var parts = Enum.GetValues<HardwarePart>().Select(part => (Part: part, Status: part == HardwarePart.PciExpress ? pci.Select(d => d.Status).FirstOrDefault(FindingStatus.Ok)
            : Judge(part, errors.Where(e => e.Part == part).ToList(), shutdowns)));

        // The summary speaks of the fatal error when there is one, so its part goes first.
        var worst = parts.OrderBy(x => Rank(x.Status)).ThenByDescending(x => errors.Any(e => e.Fatal && e.Part == x.Part)).First();
        var status = worst.Status;
        var fatal = errors.Any(e => e.Fatal);
        var ofWorst = errors.Count(e => e.Part == worst.Part);
        // Corrected errors of PCI Express and of the other parts were read up to a limit each: the log can hold more.
        bool More(HardwarePart part) => errors.Count(e => !e.Fatal && e.Part == HardwarePart.PciExpress == (part == HardwarePart.PciExpress)) >= StabilityReader.MostEvents;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = status == FindingStatus.Ok ? null : worst.Part switch { HardwarePart.Processor => "processor", HardwarePart.Memory => "memory", HardwarePart.PciExpress => "pcie", _ => "other" },
            LastSign = errors.Count == 0 ? null : errors.Max(e => e.Time),
            Severity = status == FindingStatus.Ok ? null : fatal ? StabilityFacts.Step(2, errors.Count(e => e.Fatal)) : StabilityFacts.Step(worst.Part is HardwarePart.PciExpress or HardwarePart.Other ? 0 : 1, ofWorst),
            Impact = status == FindingStatus.Problem ? 3 : 1,
            Effects = [Effect.Stability],
            Facts =
            [
                .. new[] { HardwarePart.Processor, HardwarePart.Memory, HardwarePart.Other }.SelectMany(part => Facts(errors.Where(e => e.Part == part), "fact.fatalErrors", "fact.correctedErrors", $"@part{part}", More(part))),
                .. pci.SelectMany(d => Facts(d.Events, "fact.fatalPcieErrors", "fact.pcieErrors", d.Device?.DisplayName ?? "PCI Express", More(HardwarePart.PciExpress))),
                .. errors.Count == 0 ? Array.Empty<Fact>()
                    : StabilityFacts.Compared(BeforeAndAfter.Compare(errors.Select(e => e.Time), p.Extras.OwnChanges, p.Extras.Stability.StartOf(p.Extras.Stability.HardwareErrorsFrom), DateTime.UtcNow)),
            ],
            Params = new Dictionary<string, string>
            {
                ["count"] = StabilityFacts.Number(ofWorst, More(worst.Part)),
                ["one"] = ofWorst == 1 ? "yes" : "",
                ["fatal"] = fatal ? "yes" : "",
                ["few"] = !fatal && errors.Count > 0 && status == FindingStatus.Ok ? "yes" : "",
                ["device"] = pci.FirstOrDefault().Device?.DisplayName ?? "",
            },
        };
    }

    private static FindingStatus Judge(HardwarePart part, List<HardwareError> errors, IReadOnlyList<UnexpectedShutdown>? shutdowns) =>
        errors.Count == 0 ? FindingStatus.Ok
            : errors.Any(e => e.Fatal) || part != HardwarePart.Other && (errors.Count >= CorrectedLimit || errors.Any(e => StabilityRules.OnDayOfShutdown(e.Time, shutdowns)))
                ? FindingStatus.Problem : FindingStatus.Info;

    private static FindingStatus JudgePci(PciErrorDevice? device, List<HardwareError> errors, HardwareExtras extras) =>
        errors.Any(e => e.Fatal) ? FindingStatus.Problem
            : StabilityRules.MostPerDay(errors.Select(e => e.Time)) < PciPerDay ? FindingStatus.Ok
            : FaultsBehind(device, extras) ? FindingStatus.Problem : FindingStatus.Info;

    private static int Rank(FindingStatus s) => s switch { FindingStatus.Problem => 0, FindingStatus.Info => 1, _ => 2 };

    /// <summary>The graphics card or drives behind the link have faults of their own in the log.</summary>
    private static bool FaultsBehind(PciErrorDevice? device, HardwareExtras extras) => device?.Use switch
    {
        PciUse.Graphics => GraphicsIncident.From(extras.Stability!.GraphicsEvents ?? [], extras.Stability.ProgramFaults, extras.UnexpectedShutdowns).Any(i => i.Confirmed),
        PciUse.Storage => extras.Stability!.DriveEvents?.Any(e => e.Kind is not (DriveEventKind.PagingError or DriveEventKind.FileSystemScan)) == true,
        _ => false,
    };

    /// <summary>One line for the fatal errors of a part or device and one for the corrected ones.</summary>
    private static IEnumerable<Fact> Facts(IEnumerable<HardwareError> errors, string fatalLabel, string correctedLabel, string what, bool more) =>
        errors.GroupBy(e => e.Fatal).OrderByDescending(g => g.Key)
            .Select(g => new Fact(g.Key ? fatalLabel : correctedLabel, StabilityFacts.Counted(g.Count(), what, StabilityFacts.Day(g.Max(e => e.Time)), more && !g.Key)));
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
        // A crash or a shutdown is what confirms an error of the driver, so their lists count here too.
        var start = data.StartOf(data.GraphicsEventsFrom, data.ProgramFaultsFrom, data.ShutdownsFrom, data.ProgramLogFrom);
        // The driver is a suspect when it was quiet for a week before its install and no longer is.
        var sinceDriver = resets.Count > 0 && driver is not null && start is { } since && (driver.Time - since).TotalDays >= BeforeAndAfter.LeastDays && times.All(t => t >= driver.Time);
        var vendor = GraphicsDrivers.VendorOf(incidents.Select(i => i.Driver).FirstOrDefault(d => d is not null)) ?? p.Gpus?.FirstOrDefault(g => g.Kind == GpuKind.Discrete)?.Vendor;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = status == FindingStatus.Ok ? null : resets.Count > 0 ? "resets" : "driverErrors",
            LastSign = incidents.Count == 0 ? null : incidents.Max(i => i.Time),
            Severity = status == FindingStatus.Ok ? null : resets.Any(i => i.BeforeShutdown) ? StabilityFacts.Step(2, resets.Count) : resets.Count > 0 ? StabilityFacts.Step(1, resets.Count) : StabilityFacts.Step(0, errors.Count),
            Impact = status == FindingStatus.Problem ? 3 : 1,
            Effects = [Effect.Stability],
            Facts =
            [
                new("fact.gpuResets", StabilityFacts.Number(resets.Count)),
                .. resets.Count == 0 ? Array.Empty<Fact>() : [new Fact("fact.lastGpuReset", StabilityFacts.Time(times[0]))],
                .. errors.Count == 0 ? Array.Empty<Fact>() : [new Fact("fact.gpuDriverErrors", StabilityFacts.Number(errors.Count, data.GraphicsEventsFrom is not null)), new Fact("fact.lastGpuDriverError", StabilityFacts.Time(errors[0].Time))],
                .. events.Count(e => e.Kind == GraphicsEventKind.ReportedByUser) is > 0 and var reported ? [new Fact("fact.blackScreenReports", StabilityFacts.Number(reported))] : Array.Empty<Fact>(),
                .. driver is null ? Array.Empty<Fact>() : [new Fact("fact.gpuDriverInstalled", $"{driver.Subject} {driver.Code}".TrimEnd() + $", {StabilityFacts.Day(driver.Time)}")],
                .. resets.Count == 0 ? [] : StabilityFacts.Compared(BeforeAndAfter.Compare(times, p.Extras.OwnChanges, start, DateTime.UtcNow)),
            ],
            Params = new Dictionary<string, string>
            {
                ["count"] = resets.Count > 0 ? StabilityFacts.Number(resets.Count) : StabilityFacts.Number(errors.Count, data.GraphicsEventsFrom is not null),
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

    /// <summary>So many late answers are listed one by one, the newest first.</summary>
    public const int Listed = 30;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Stability?.DriveEvents is not { } events)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        List<DriveEvent> Of(params DriveEventKind[] kinds) => events.Where(e => kinds.Contains(e.Kind)).ToList();
        var defects = Of(DriveEventKind.BadBlock, DriveEventKind.HardwareFailure);
        bool OnUsb(DriveEvent e) => p.Storage?.DiskOf(VolumeOf(p, e.Volume))?.BusType == DiskBus.Usb;
        // A volume that is gone cannot be checked; its number or letter may belong to another drive by now. The page names
        // the first one, so those inside the PC go first.
        var damage = Of(DriveEventKind.FileSystemDamage).Where(e => VolumeOf(p, e.Volume) is not null).OrderBy(OnUsb).ToList();
        var lateEvents = Of(DriveEventKind.ControllerReset, DriveEventKind.ControllerError, DriveEventKind.Retry).Where(e => IsInternal(p, e.Disk)).ToList();
        IReadOnlyList<DateTime> Faults(params DriveEventKind[] kinds) => StabilityRules.Incidents(lateEvents.Where(e => kinds.Length == 0 || kinds.Contains(e.Kind)).Select(e => e.Time), OneFault);
        IReadOnlyList<DateTime> retries = Faults(DriveEventKind.Retry), resets = Faults(DriveEventKind.ControllerReset), controller = Faults(DriveEventKind.ControllerError);
        // One late answer writes a reset and the retry after it: it counts once.
        var late = Faults();
        var beforeShutdown = retries.Concat(resets).Concat(controller).Any(t => StabilityRules.BeforeShutdown(t, p.Extras.UnexpectedShutdowns));
        var lateStatus = retries.Count >= Retries && StabilityRules.DaysWith(retries) >= 2 || resets.Count >= Resets || StabilityRules.MostPerDay(resets) >= 2 || controller.Count >= Resets
                || beforeShutdown ? FindingStatus.Problem
            : StabilityRules.MostPerDay(retries) >= RetriesPerDay || resets.Count >= 2 || controller.Count > 0 ? FindingStatus.Info : FindingStatus.Ok;
        var (variant, status) =
            defects.Any(e => IsInternal(p, e.Disk)) ? ("defect", FindingStatus.Problem)
            : damage.Any(e => !OnUsb(e)) ? ("fileSystem", FindingStatus.Problem)
            : lateStatus == FindingStatus.Problem ? ("timeouts", FindingStatus.Problem)
            : defects.Count > 0 ? ("defect", FindingStatus.Info)
            : damage.Count > 0 ? ("fileSystem", FindingStatus.Info)
            : lateStatus == FindingStatus.Info ? ("timeouts", FindingStatus.Info)
            : ((string?)null, FindingStatus.Ok);
        // The drives Windows names, those with the most entries first. A reset names only the controller: then nobody knows which.
        string Named(IEnumerable<DriveEvent> of) => string.Join(", ", of.GroupBy(e => e.Disk).OrderByDescending(g => IsInternal(p, g.Key)).ThenByDescending(g => g.Count())
            .Select(g => NameWithLetters(p, g.Key)).OfType<string>().Distinct().Take(2));
        var disk = variant switch
        {
            "defect" => Named(defects),
            "fileSystem" => string.Join(", ", damage.Select(e => e.Volume).Distinct().Take(3)),
            "timeouts" => Named(Of(DriveEventKind.Retry).Where(e => IsInternal(p, e.Disk))),
            _ => "",
        };
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = variant,
            Subject = disk.Length > 0 ? disk : null,
            // Known without the drive up to 1.8.5: what was ignored then stays ignored, and the history finds the result again.
            Identity = "",
            LastSign = defects.Concat(damage).Select(e => e.Time).Concat(late).Select(t => (DateTime?)t).Max(),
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
                // By drive only where that says more than the list below: another drive, or one that is not counted there.
                .. Of(DriveEventKind.Retry).GroupBy(e => e.Disk).ToList() is var byDisk && (byDisk.Count > 1 || byDisk.Any(g => !IsInternal(p, g.Key)))
                    ? byDisk.Select(g => new Fact("fact.driveRetries", Counted(g.ToList(), DiskName(p, g.Key)))) : [],
                .. late.Count == 0 ? Array.Empty<Fact>() : [new Fact("fact.driveResets", StabilityFacts.Number(late.Count)), .. Log(late, lateEvents)],
            ],
            Params = new Dictionary<string, string>
            {
                ["disk"] = disk,
                ["volume"] = damage.FirstOrDefault()?.Volume ?? "",
                ["count"] = StabilityFacts.Number(variant switch { "defect" => defects.Count, "fileSystem" => damage.Count, _ => late.Count }),
                ["beforeShutdown"] = beforeShutdown ? "yes" : "",
                ["few"] = status == FindingStatus.Ok && late.Count > 0 ? "yes" : "",
            },
        };
    }

    /// <summary>One line for each late answer, with all that Windows wrote about it: "2026-12-27 02:27: connection to the drive reset, read or write tried again".</summary>
    private static IEnumerable<Fact> Log(IReadOnlyList<DateTime> late, IReadOnlyList<DriveEvent> events)
    {
        for (var i = 0; i < Math.Min(late.Count, Listed); i++)
        {
            var (from, to) = (late[i], i == 0 ? DateTime.MaxValue : late[i - 1]);
            var kinds = events.Where(e => e.Time >= from && e.Time < to).Select(e => e.Kind).Distinct().OrderBy(k => k == DriveEventKind.Retry);
            yield return new Fact("fact.driveLog", Labels.Compose("driveLog", StabilityFacts.Time(from), Labels.PartList(kinds.Select(k => $"@drive{k}")))) { InList = true };
        }
        if (late.Count > Listed) yield return new Fact("fact.moreEntries", StabilityFacts.Number(late.Count - Listed));
    }

    private static string Counted(IReadOnlyCollection<DriveEvent> events, string what) => StabilityFacts.Counted(events.Count, what, StabilityFacts.Day(events.Max(e => e.Time)));

    /// <summary>The disk Windows gives this number today; null when there is none.</summary>
    private static PhysicalDisk? DiskOf(HardwareProfile p, int? number) => p.Storage?.Disks.FirstOrDefault(d => d.Number == number);

    /// <summary>A drive inside the PC. The controller's events name no drive (null): they count, since the drivers read here serve the built-in ones.</summary>
    private static bool IsInternal(HardwareProfile p, int? number) => number is null || DiskOf(p, number) is { BusType: not DiskBus.Usb };

    private static Volume? VolumeOf(HardwareProfile p, string? letter) => letter is null ? null : p.Storage?.Volumes.FirstOrDefault(v => v.Root.StartsWith(letter, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Samsung SSD 990 PRO (C:, D:)", or the number of a drive that is gone.</summary>
    private static string? NameWithLetters(HardwareProfile p, int? number)
    {
        if (DiskOf(p, number) is not { } disk) return number is { } n ? StabilityFacts.Number(n) : null;
        var letters = string.Join(", ", (p.Storage?.Volumes ?? []).Where(v => v.DiskNumber == number && v.Root is [_, ':', ..]).Select(v => v.Root[..2]).Order(StringComparer.Ordinal));
        return letters.Length > 0 ? $"{disk.FriendlyName} ({letters})" : disk.FriendlyName;
    }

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
            LastSign = named.Count == 0 ? null : named.Max(d => d.Time),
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
