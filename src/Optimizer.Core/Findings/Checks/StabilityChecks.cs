using System.Globalization;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Stability;

namespace Optimizer.Core.Findings.Checks;

/// <summary>
/// A.virtualization: hardware virtualization off in the firmware. Memory integrity and virtualization-based security
/// need it, and anti-cheats that can ask for either (catalog: "hvci" or "vbs", required or sometimes) make it a problem.
/// </summary>
public sealed class VirtualizationCheck : IFindingCheck
{
    public const string Id = "A.virtualization";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        var v = p.Extras?.Virtualization;
        var needing = (p.Software?.AntiCheats ?? [])
            .Where(a => c.AntiCheat.AntiCheats.FirstOrDefault(s => s.Id == a.Id) is { } sig &&
                        sig.Required.Concat(sig.Sometimes).Any(part => part is "hvci" or "vbs"))
            .Select(a => a.DisplayName).ToList();
        FindingStatus status;
        string? variant = null;
        if (v is null) status = FindingStatus.Unknown;
        else if (v.Enabled) status = FindingStatus.Ok;
        else if (!v.CpuSupport) status = FindingStatus.Unsupported;
        else if (needing.Count > 0) { status = FindingStatus.Problem; variant = "antiCheat"; }
        else { status = FindingStatus.Info; variant = "off"; }

        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = variant,
            Impact = needing.Count > 0 ? 3 : 1,
            Effects = [Effect.Prerequisite],
            Facts = v is null
                ? []
                :
                [
                    new("fact.hypervisor", v.HypervisorPresent ? "@yes" : "@no"),
                    new("fact.virtualizationFirmware", v.Enabled ? "@yes" : v.CpuSupport ? "@no" : "@unsupported"),
                ],
            Params = new Dictionary<string, string>
            {
                ["antiCheats"] = string.Join(", ", needing),
                ["board"] = p.Firmware?.Board ?? "",
                ["intel"] = p.Cpu?.Vendor == Vendor.Intel ? "yes" : "",
            },
        };
    }
}

/// <summary>A.mixedRam: memory modules with different part numbers or sizes (not one matched kit).</summary>
public sealed class MixedMemoryCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.mixedRam";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Memory is null)
        {
            if (p.ProbeFailed("Memory")) yield return Finding.NotRead(Id);
            yield break;
        }
        if (p.Memory.Modules.Count < 2) yield break;
        var modules = p.Memory.Modules;
        var parts = modules.Select(m => m.PartNumber.Trim()).ToList();
        var status = parts.Any(string.IsNullOrEmpty) ? FindingStatus.Unknown
            : parts.Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 || modules.Select(m => m.CapacityBytes).Distinct().Count() > 1 ? FindingStatus.Info
            : FindingStatus.Ok;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Impact = 2,
            Effects = [Effect.Stability, Effect.Fps],
            Facts =
            [
                .. modules.Select(m => new Fact("fact.ramModule",
                    $"{p.Memory.SlotOf(m)}: {m.Manufacturer} {m.PartNumber.Trim()}, {m.CapacityBytes >> 30} GB {m.Type}")),
            ],
        };
    }
}

/// <summary>
/// A.unexpectedRestarts: Kernel-Power event 41 in the last 30 days (crash, power loss or forced power off). A problem from
/// two events on, or with any Stop error. One event without a Stop error (variant "once") is a note: a power cut is enough
/// for it, and nobody can fix one that happened. With the power button held down it was the user's own action: passed.
/// Every Stop code is named with what it says, and the steps are those for the part the codes point to.
/// </summary>
public sealed class UnexpectedRestartCheck : IFindingCheck
{
    public const string Id = "A.unexpectedRestarts";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>The only event is a PC turned off with the power button held down: no crash, wherever they are counted.</summary>
    public static bool IsOwnDoing(IReadOnlyList<UnexpectedShutdown>? events) => events is [{ PowerButton: true, IsStopError: false }];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        var events = p.Extras?.UnexpectedShutdowns;
        var stops = events?.Where(e => e.IsStopError).ToList() ?? [];
        var once = events is { Count: 1 } && stops.Count == 0;
        var status = events is null ? FindingStatus.Unknown
            : events.Count == 0 || IsOwnDoing(events) ? FindingStatus.Ok
            : once ? FindingStatus.Info : FindingStatus.Problem;
        var last = events?.FirstOrDefault();
        // Most frequent first, the newest of equally frequent ones first.
        var codes = stops.GroupBy(e => e.BugcheckCode).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(e => e.Time)).ToList();
        var known = codes.Select(g => c.StopCodes.Find(g.Key)).OfType<StopCode>().ToList();
        var steps = c.StopCodes.StepsFor(stops.Select(e => e.BugcheckCode)).Where(s => !s.Desktop || !p.IsLaptop).ToList();
        // The page puts the step about the recovery key between the two: a driver update asks for no key.
        var beforeBios = steps.TakeWhile(s => !s.Bios).ToList();
        var fromBios = steps.Skip(beforeBios.Count).ToList();
        var data = p.Extras?.Stability;
        var since = data?.StartOf(data.ShutdownsFrom);
        var compared = events is null ? null : BeforeAndAfter.Compare(events.Select(e => e.Time), p.Extras?.OwnChanges, since, DateTime.UtcNow);
        var installed = status == FindingStatus.Problem ? StabilityRules.InstalledBefore(events!.Min(e => e.Time), data?.Changes, since) : [];
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = events is null or { Count: 0 } ? null : once ? "once" : stops.Count > 0 ? "stop" : "power",
            Impact = once ? 0 : 3,
            LastSign = events is { Count: > 0 } ? events.Max(e => e.Time) : null,
            Severity = events is { Count: > 0 } ? SeverityOf(events) : null,
            Effects = [Effect.Stability],
            Facts = events is null
                ? []
                :
                [
                    new("fact.unexpectedCount", StabilityFacts.Number(events.Count)),
                    .. last is null ? Array.Empty<Fact>() : [new Fact("fact.lastUnexpected", StabilityFacts.Time(last.Time))],
                    .. codes.Select(g => new Fact("fact.stopCode", StabilityFacts.Counted(g.Count(),
                        $"{StopCode(g.Key)} {c.StopCodes.Find(g.Key)?.Name}".TrimEnd(), StabilityFacts.Day(g.Max(e => e.Time))))),
                    .. StabilityFacts.Compared(compared),
                    .. StabilityFacts.Installed(installed),
                ],
            Params = new Dictionary<string, string>
            {
                ["count"] = events is null ? "" : StabilityFacts.Number(events.Count),
                ["stopCode"] = string.Join(", ", codes.Take(3).Select(g => StopCode(g.Key))),
                ["powerButton"] = events?.Any(e => e.PowerButton) == true ? "yes" : "",
                // Both languages: a finding does not know in which one its page is read.
                ["meaning_en"] = Meaning(known, "en"),
                ["meaning_de"] = Meaning(known, "de"),
                ["steps_en"] = StopCodeCatalog.List(beforeBios, "en"),
                ["steps_de"] = StopCodeCatalog.List(beforeBios, "de"),
                ["biosSteps_en"] = StopCodeCatalog.List(fromBios, "en"),
                ["biosSteps_de"] = StopCodeCatalog.List(fromBios, "de"),
                ["mixed"] = StopCodeCatalog.IsMixed(known) ? "yes" : "",
                ["bios"] = fromBios.Count > 0 || stops.Count > 0 && steps.Count == 0 ? "yes" : "",
                ["installed"] = installed.Count > 0 ? "yes" : "",
                ["windowsUpdate"] = installed.Any(i => i.Kind == SystemChangeKind.WindowsUpdate) ? "yes" : "",
                // For the step "it began after your changes": only when it never happened before them.
                ["onlySinceChanges"] = compared?.OnlySince == true ? "yes" : "",
                ["changesDay"] = compared?.Changed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            },
        };
    }

    /// <summary>
    /// A Stop error is worse than any number of power losses, and more of either is worse than a few: up to 2 without a
    /// Stop error, more; one Stop error, up to 3, more.
    /// </summary>
    internal static int SeverityOf(IReadOnlyList<Hardware.Probes.UnexpectedShutdown> events) => events.Count(e => e.IsStopError) switch
    {
        0 => events.Count <= 2 ? 1 : 2,
        1 => 3,
        <= 3 => 4,
        _ => 5,
    };

    /// <summary>One line per code: its name, what it says and Microsoft's page for it.</summary>
    private static string Meaning(IEnumerable<StopCode> codes, string lang) =>
        string.Join("\n", codes.Select(s => $"- **{s.Code} {s.Name}**: {s.TextIn(lang)} ([Microsoft]({s.Source}))"));

    /// <summary>Event 41 stores the bug check code in decimal; documentation lists it as 0x0000009F.</summary>
    public static string StopCode(uint code) => StopCodeCatalog.Format(code);
}

/// <summary>
/// A.restartPending: Windows waits for a restart to finish updates or a feature change. Read from the two keys
/// Configuration Manager uses for its "Pending Restart" column (Windows Update's RebootRequired and component based
/// servicing's RebootPending). PendingFileRenameOperations is left out on purpose: programs queue file deletions there
/// all the time, and a restart is not needed for them.
/// </summary>
public sealed class RestartPendingCheck(IRegistryRoots? registry) : IFindingCheck
{
    public const string Id = "A.restartPending";
    public IReadOnlyList<string> DocIds => [Id];

    public const string WindowsUpdateKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired";
    public const string ServicingKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending";

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (registry is null) yield break;
        var updates = Exists(registry, WindowsUpdateKey);
        var servicing = Exists(registry, ServicingKey);
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = updates || servicing ? FindingStatus.Info : FindingStatus.Ok,
            Variant = updates ? "update" : servicing ? "servicing" : null,
            Impact = 1,
            Effects = [Effect.Stability],
            Facts =
            [
                new("fact.restartForUpdates", updates ? "@yes" : "@no"),
                new("fact.restartForServicing", servicing ? "@yes" : "@no"),
            ],
        };
    }

    private static bool Exists(IRegistryRoots registry, string path)
    {
        using var key = registry.Open(Hive.Machine, path, writable: false);
        return key is not null;
    }
}
