using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings;

/// <summary>Every check returns OK / Problem / Unsupported / Unknown. Unknown never produces advice.</summary>
public enum FindingStatus { Ok, Problem, Unsupported, Unknown, Info }

public enum FindingKind { Finding, Advisor, GameAccess }

public static class FindingKinds
{
    /// <summary>The kind of a result from its explanation page id: "A." advisor, "G." game access, everything else a finding.</summary>
    public static FindingKind FromId(string? id) =>
        id?.StartsWith("A.", StringComparison.Ordinal) == true ? FindingKind.Advisor
        : id?.StartsWith("G.", StringComparison.Ordinal) == true ? FindingKind.GameAccess
        : FindingKind.Finding;
}

/// <summary>Fact values several checks share, as label keys or composed values so their words follow the UI language.</summary>
public static class FactValues
{
    /// <summary>"Samsung SSD 990 PRO (SSD, NVMe)".</summary>
    public static string Disk(string name, DiskMedia media, DiskBus bus) => Docs.Labels.Compose("diskType", name, $"@media{media}", $"@bus{bus}");

    /// <summary>Most games a result names one by one; a library can hold hundreds.</summary>
    public const int MaxGames = 12;

    /// <summary>The line that says how many games more than <see cref="MaxGames"/> a result is about.</summary>
    public static IEnumerable<Fact> MoreGames(int count) =>
        count > MaxGames ? [new Fact("fact.moreGames", (count - MaxGames).ToString(System.Globalization.CultureInfo.InvariantCulture))] : [];

    /// <summary>The graphics card a display is connected to: its name, else its maker, else unknown.</summary>
    public static string Adapter(string? name, Vendor vendor) => name ?? vendor.Name() ?? "@unknown";

    /// <summary>"GPT" or "MBR"; unknown when it was not read.</summary>
    public static string PartitionStyle(PartitionStyle? style) =>
        style is null or Hardware.PartitionStyle.Unknown ? "@unknown" : style.Value.ToString().ToUpperInvariant();

    /// <summary>The BIOS version with its date; unknown without firmware data.</summary>
    public static string Bios(FirmwareInfo? firmware) => firmware?.BiosLabel is { Length: > 0 } label ? label : "@unknown";
}

/// <summary>Effect tags.</summary>
public static class Effect
{
    public const string Fps = "fps", Lows = "lows", Latency = "latency", Stutter = "stutter",
        Stability = "stability", Input = "input", Prerequisite = "prerequisite", None = "none";
}

/// <summary>
/// One line of the generated "What we found" section. <see cref="LabelKey"/> resolves through labels.json;
/// a value starting with '@' is a label key too (e.g. "@yes"), so facts stay language-neutral.
/// </summary>
public sealed record Fact(string LabelKey, string Value);

public sealed record Finding
{
    /// <summary>Explanation page id (Catalog/Docs/&lt;lang&gt;/&lt;Id&gt;.md).</summary>
    public required string Id { get; init; }

    /// <summary>Distinguishes several results of one check (e.g. one per display).</summary>
    public string? InstanceKey { get; init; }

    /// <summary>Shown after the title, e.g. the monitor name.</summary>
    public string? Subject { get; init; }

    public required FindingKind Kind { get; init; }
    public required FindingStatus Status { get; init; }

    /// <summary>0-5 ⚡; null for Game access items (shown separately from ⚡).</summary>
    public int? Impact { get; init; }

    public IReadOnlyList<string> Effects { get; init; } = [];
    public bool Critical { get; init; }

    /// <summary>
    /// How bad the result is, in a few steps of the check's own scale (higher is worse), where the value behind it moves:
    /// free space, unexpected shutdowns, drive wear, battery capacity, throttling. An ignored result that reaches a worse
    /// step shows again (<see cref="IgnoredResults"/>), and the history compares it. Null: the check has no steps. The
    /// steps are stored with ignored results and scans, so a check may add finer ones only above the ones it has.
    /// </summary>
    public int? Severity { get; init; }

    /// <summary>Variant of the explanation, e.g. "slotLimited" vs "trainedDown" (selects a ":::variant" block in the page).</summary>
    public string? Variant { get; init; }

    public IReadOnlyList<Fact> Facts { get; init; } = [];

    /// <summary>Placeholder values for the explanation page ({{name}}).</summary>
    public IReadOnlyDictionary<string, string> Params { get; init; } = new Dictionary<string, string>();

    /// <summary>One-click fix built for this PC (e.g. the exact display mode); catalog fixes are linked via TweakDefinition.Fixes.</summary>
    public Tweaks.TweakDefinition? Fix { get; init; }

    public bool IsProblem => Status == FindingStatus.Problem;
    public string Key => InstanceKey is null ? Id : $"{Id}#{InstanceKey}";

    /// <summary>
    /// What the result is about, for the ignored results and the history: set where <see cref="Subject"/> shows something that
    /// changes while the result stays the same (the names of the games on a disk). Otherwise Subject.
    /// </summary>
    public string? Identity { get => field ?? Subject; init; }

    /// <summary>
    /// The result of a check whose data could not be read (its probe failed or timed out): Unknown, with no advice. Without
    /// it the check would simply be missing, and the score would rise as if it had passed.
    /// </summary>
    public static Finding NotRead(string id) => new()
    {
        Id = id,
        Kind = FindingKinds.FromId(id),
        Status = FindingStatus.Unknown,
    };
}

public interface IFindingCheck
{
    /// <summary>Ids of the explanation pages this check can produce (used by the docs lint).</summary>
    IReadOnlyList<string> DocIds { get; }

    /// <summary>Kind of the results (used for the Unknown result when the check fails). Default: from the doc id prefix.</summary>
    FindingKind Kind => FindingKinds.FromId(DocIds.FirstOrDefault());

    IEnumerable<Finding> Evaluate(HardwareProfile profile, CatalogData catalog);
}

/// <summary>
/// A check whose advice concerns physical hardware, its firmware or its drivers (memory modules and channels, BIOS,
/// chipset drivers and core parking on X3D processors, PCIe links, disks, microcode). In a virtual machine that
/// hardware is the host's or emulated: the check does not run there.
/// </summary>
public interface IPhysicalHardwareCheck : IFindingCheck
{
}
