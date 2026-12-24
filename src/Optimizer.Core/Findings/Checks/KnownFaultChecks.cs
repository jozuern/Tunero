using System.Globalization;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings.Checks;

/// <summary>What the pages of listed faults have in common: the catalog's text in both languages and the links it rests on.</summary>
internal static class ListedFault
{
    /// <summary>A page takes the text of its own language: "{{fault_en}}" stands on the English one, "{{fault_de}}" on the German one.</summary>
    public static void AddTexts(Dictionary<string, string> parameters, IReadOnlyList<IBilingual> faults)
    {
        foreach (var lang in Docs.DocStore.Languages)
        {
            // The list shows what the fault does in one sentence, the page all of it.
            parameters[$"short_{lang}"] = faults.Count == 0 ? "" : FirstSentence(faults[0].Text(lang));
            parameters[$"faults_{lang}"] = string.Join("\n", faults.Select(f => $"- {f.Text(lang)}"));
        }
    }

    internal static string FirstSentence(string text) => text.IndexOf(". ", StringComparison.Ordinal) is var end and > 0 ? text[..(end + 1)] : text;

    public static string Links(IEnumerable<string> sources) => string.Join("\n", sources.Distinct().Select(s => $"- {s}"));
}

/// <summary>
/// A.ssdFirmware: a drive that runs a firmware version with a fault its maker confirmed (<see cref="SsdFirmwareCatalog"/>).
/// Exact versions only. Drives without an entry in the list give no result: nothing is known about them.
/// </summary>
public sealed class SsdFirmwareCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.ssdFirmware";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Storage is null ? p.ProbeFailed("Storage") : p.Storage.DisksUnread)
        {
            yield return Finding.NotRead(Id);
            yield break;
        }
        foreach (var disk in p.Storage?.Disks ?? [])
        {
            var rules = c.SsdFirmware.For(disk).ToList();
            if (rules.Count == 0) continue;
            var firmware = disk.FirmwareVersion?.Trim();
            var rule = rules.FirstOrDefault(r => r.Bad.Contains(firmware ?? "", StringComparer.OrdinalIgnoreCase) && !(p.Os.Build < r.MinWindowsBuild));
            var target = rule?.Current ?? rule?.Fixed ?? "";
            var parameters = new Dictionary<string, string>
            {
                ["disk"] = disk.FriendlyName,
                ["firmware"] = firmware ?? "",
                ["fixed"] = rule?.Fixed ?? "",
                ["target"] = target,
                ["tool"] = rule?.Tool ?? "",
                ["toolUrl"] = rule?.ToolUrl ?? "",
                ["derived"] = rule?.Basis == VersionBasis.Derived ? "yes" : "",
                ["optional"] = rule?.Optional == true ? "yes" : "",
                ["listDate"] = c.SsdFirmware.Checked,
                ["faultSources"] = ListedFault.Links(rule?.Sources ?? []),
            };
            ListedFault.AddTexts(parameters, rule is null ? [] : [rule]);
            var problem = rule is { Basis: not VersionBasis.Derived, Optional: false };
            yield return new Finding
            {
                Id = Id,
                InstanceKey = $"disk{disk.Number.ToString(CultureInfo.InvariantCulture)}",
                Subject = disk.FriendlyName,
                Kind = FindingKind.Advisor,
                Status = firmware is null ? FindingStatus.Unknown : rule is null ? FindingStatus.Ok : problem ? FindingStatus.Problem : FindingStatus.Info,
                // The whole drive can be lost, and the update no longer helps then.
                Critical = problem && rule!.Severity == SsdFaultSeverity.Failure,
                Impact = 2,
                Effects = [Effect.Stability],
                Facts =
                [
                    new("fact.disk", FactValues.Disk(disk.FriendlyName, disk.MediaType, disk.BusType)),
                    new("fact.diskFirmware", firmware ?? "@unknown"),
                    .. rule is null ? (Fact[])[] : [new("fact.fixedVersion", target)],
                    new("fact.listDate", c.SsdFirmware.Checked),
                ],
                Params = parameters,
            };
        }
    }
}

/// <summary>
/// A.knownFaults: a graphics driver or BIOS version with a fault the maker confirmed and fixed (<see cref="KnownIssueCatalog"/>).
/// One result per graphics card and one for the BIOS, however many faults its version has. The age of a driver says
/// nothing about this: the newest one can be the bad one.
/// </summary>
public sealed class KnownFaultCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.knownFaults";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>From this impact on, a fault with versions the maker or the press names is a problem.</summary>
    private const int ProblemImpact = 3;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        foreach (var gpu in p.Gpus?.Where(g => g.Kind is GpuKind.Discrete or GpuKind.Integrated && g.Vendor is Vendor.Nvidia or Vendor.Amd && !GpuDriverAgeCheck.IsUnusedIgpu(g, p)) ?? [])
        {
            var vendor = gpu.Vendor.CatalogKey()!;
            var versions = DriverVersions(gpu, c.KnownIssues);
            // Two AMD releases can share the number Windows shows: a fault counts when every release it can be has it.
            var hits = c.KnownIssues.Issues
                .Where(i => i.Kind == KnownIssueKind.GraphicsDriver && i.Vendor == vendor && versions.Count > 0 && versions.All(v => Affects(i.Affected, v)) && Concerns(i.Affected, p, gpu))
                .OrderByDescending(i => IsProblem(i, gpu)).ThenByDescending(i => i.Impact).ToList();
            var status = string.IsNullOrEmpty(gpu.DriverVersion) ? FindingStatus.Unknown
                // An AMD release that is not in the table, or a driver from the PC maker: nothing can be said about it.
                : versions.Count == 0 ? FindingStatus.Unsupported
                : hits.Count == 0 ? FindingStatus.Ok
                : IsProblem(hits[0], gpu) ? FindingStatus.Problem : FindingStatus.Info;
            yield return Result(c.KnownIssues, "driver", gpu.PnpDeviceId, gpu.Name, new("fact.gpu", gpu.Name), "fact.driverVersion",
                versions.Count > 0 ? string.Join(" / ", versions) : gpu.DriverVersion ?? "", vendor, status, hits);
        }

        if (p.Firmware is not { BiosVersion.Length: > 0 } fw) yield break;
        foreach (var issue in c.KnownIssues.Issues.Where(i => i.Kind == KnownIssueKind.Bios))
        {
            if (RegexCache.Get(issue.Affected.BiosPattern!).Match(fw.BiosVersion.Trim()) is not { Success: true } match) continue;
            var affected = Affects(issue.Affected, match.Groups[1].Value);
            yield return Result(c.KnownIssues, "bios", "bios", fw.Board, new("fact.board", fw.Board), "fact.bios", fw.BiosVersion, issue.Vendor,
                !affected ? FindingStatus.Ok : IsProblem(issue, null) ? FindingStatus.Problem : FindingStatus.Info, affected ? [issue] : []);
        }
    }

    private static Finding Result(KnownIssueCatalog list, string variant, string instance, string subject, Fact part, string versionLabel, string version, string vendor,
        FindingStatus status, IReadOnlyList<KnownIssue> hits)
    {
        // The version that leaves all of the faults behind.
        var target = hits.Select(i => i.Recommended ?? i.Fixed).OrderByDescending(Number).FirstOrDefault() ?? "";
        var parameters = new Dictionary<string, string>
        {
            ["part"] = subject,
            ["version"] = version,
            ["fixed"] = hits.Count > 0 ? hits[0].Fixed : "",
            ["target"] = target,
            // The fault came with a version whose fix is not the one to install.
            ["other"] = hits.Count > 0 && hits[0].Fixed != target ? "yes" : "",
            ["derived"] = hits.Count > 0 && hits.All(i => i.Basis == VersionBasis.Derived) ? "yes" : "",
            ["nvidia"] = vendor == "nvidia" ? "yes" : "",
            ["download"] = list.Downloads.GetValueOrDefault(vendor, ""),
            ["listDate"] = list.Checked,
            ["faultSources"] = ListedFault.Links(hits.SelectMany(i => i.Sources)),
        };
        ListedFault.AddTexts(parameters, hits);
        var slower = hits.Any(i => i.Impact >= ProblemImpact && i.Effects.Any(e => e is Effect.Fps or Effect.Lows or Effect.Stutter));
        return new Finding
        {
            Id = Id,
            InstanceKey = instance,
            Subject = subject,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = variant,
            // The rating is about games: a fault that wears out the SSD is serious, but it costs no frames.
            Impact = slower ? 3 : 2,
            Effects = hits.Count > 0 ? hits.SelectMany(i => i.Effects).Distinct().ToList() : [Effect.Stability],
            Facts =
            [
                part,
                new(versionLabel, version.Length > 0 ? version : "@unknown"),
                .. target.Length > 0 ? [new Fact("fact.fixedVersion", target)] : (Fact[])[],
                new("fact.listDate", list.Checked),
            ],
            Params = parameters,
        };
    }

    private static bool IsProblem(KnownIssue i, GpuInfo? gpu) =>
        i.Basis != VersionBasis.Derived && i.Impact >= ProblemImpact && !(gpu is not null && i.Affected.DoubtfulGpus is { } doubtful && RegexCache.Get(doubtful).IsMatch(gpu.Name));

    /// <summary>The versions as the vendor counts them: one for NVIDIA, every release with this number for AMD, none when it is not known.</summary>
    internal static IReadOnlyList<string> DriverVersions(GpuInfo gpu, KnownIssueCatalog list) => gpu.Vendor switch
    {
        Vendor.Nvidia => gpu.NvidiaDriverVersion is { } v ? [v] : [],
        Vendor.Amd => list.AmdDriverVersions.Where(x => x.Value.Contains(gpu.DriverVersion ?? "")).Select(x => x.Key).ToList(),
        _ => [],
    };

    internal static bool Affects(KnownIssueConditions a, string version)
    {
        if (a.Versions.Count > 0) return a.Versions.Contains(version);
        return Number(version) is { } v && !(a.From is { } from && v < Number(from)) && a.Below is { } below && v < Number(below);
    }

    /// <summary>"621.40" and "26.10.2" compare part by part, a BIOS number ("327") as a whole.</summary>
    private static Version? Number(string version) => Version.TryParse(version.Contains('.') ? version : version + ".0", out var v) ? v : null;

    /// <summary>The conditions besides the version. What was not read does not hold: a fault is only shown where it can be met.</summary>
    private static bool Concerns(KnownIssueConditions a, HardwareProfile p, GpuInfo gpu)
    {
        if (a.WindowsBuilds.Count > 0 && !(a.WindowsBuilds.Contains(p.Os.Build) && p.Os.Ubr >= a.MinUpdateRevision)) return false;
        if (a.GpuPattern is { } pattern && !RegexCache.Get(pattern).IsMatch(gpu.Name)) return false;
        if (a.LaptopOnly && !p.IsLaptop) return false;
        if (a.SystemPattern is { } maker && !RegexCache.Get(maker).IsMatch(p.System?.Manufacturer ?? "")) return false;
        if (a.Programs.Count > 0 && p.Extras?.Programs.Any(x => a.Programs.Any(name => x.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))) != true) return false;
        var displays = p.Displays ?? [];
        return displays.Count >= a.MinDisplays
            && (a.Connection is not { } connection || displays.Any(d => DisplayLink.Connection(d.OutputTechnology) == connection))
            && (!a.Hdr || displays.Any(d => d.HdrSupported));
    }
}
