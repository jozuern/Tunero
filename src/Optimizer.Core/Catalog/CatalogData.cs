using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Optimizer.Core.Catalog;

/// <summary>Typed access to the embedded catalog JSON files (Catalog/Data/*.json).</summary>
public sealed class CatalogData
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // Fixed choices (a service's mode, an app's scope) are enums: a typo in a catalog file fails when it loads,
        // which every test run does, instead of falling into a default branch.
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private static readonly Lazy<CatalogData> Lazy = new(Load);
    public static CatalogData Current => Lazy.Value;

    public required GpuCatalog Gpu { get; init; }
    public required CpuCatalog Cpu { get; init; }
    public required StopCodeCatalog StopCodes { get; init; }
    public required RamCatalog Ram { get; init; }
    public required AntiCheatCatalog AntiCheat { get; init; }
    public required BiosCatalog Bios { get; init; }
    public required SystemsCatalog Systems { get; init; }
    public required StorageCatalog Storage { get; init; }
    public required SsdFirmwareCatalog SsdFirmware { get; init; }
    public required KnownIssueCatalog KnownIssues { get; init; }
    public required ExtrasCatalog Extras { get; init; }
    public required GameCatalog Games { get; init; }
    public required Debloat.AppxCatalog Appx { get; init; }
    public required Services.ServiceCatalog Services { get; init; }
    public required Services.ProtectedServiceCatalog ProtectedServices { get; init; }
    public required Startup.ProtectedTaskCatalog ProtectedTasks { get; init; }
    public required Apps.AppCatalog Apps { get; init; }
    public required Tools.FeatureCatalog Features { get; init; }
    public required Profiles.ProfileCatalog Profiles { get; init; }
    public required NotIncludedCatalog NotIncluded { get; init; }
    public required Findings.FindingGuide Guide { get; init; }
    public required LeftoverCatalog Leftovers { get; init; }
    public required DefenderExclusionCatalog DefenderExclusions { get; init; }
    public required RemoteToolCatalog RemoteTools { get; init; }
    public required SymptomCatalog Symptoms { get; init; }
    public required WindowsSettingCatalog WindowsSettings { get; init; }
    public required StartupProgramCatalog StartupPrograms { get; init; }
    public required NewsCatalog News { get; init; }
    public required Media.MediaImageCatalog MediaImages { get; init; }
    public required Media.MediaPresetCatalog MediaPresets { get; init; }

    private HashSet<string>? _linkHosts;

    /// <summary>
    /// The hosts of the makers' pages in the catalog (support pages, drive tools, driver downloads): a button opens an
    /// address that came with a result only when it is on one of them.
    /// </summary>
    public IReadOnlySet<string> LinkHosts => _linkHosts ??= Systems.Boards.SelectMany(b => new[] { b.SupportUrl, b.BoardUrl }).Concat(Systems.Systems.Select(s => s.SupportUrl))
        .Concat(SsdFirmware.Rules.Select(r => r.ToolUrl)).Concat(KnownIssues.Downloads.Values).Concat(Findings.Checks.GpuDriverAgeCheck.DriverPages.Values)
        .Where(u => u.Length > 0).Select(u => new Uri(u).Host).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static CatalogData Load() => new()
    {
        Appx = Read<Debloat.AppxCatalog>("appx.json"),
        Services = Read<Services.ServiceCatalog>("services.json"),
        ProtectedServices = Read<Services.ProtectedServiceCatalog>("protected-services.json"),
        ProtectedTasks = Read<Startup.ProtectedTaskCatalog>("protected-tasks.json"),
        Apps = Read<Apps.AppCatalog>("apps.json"),
        Features = Read<Tools.FeatureCatalog>("features.json"),
        Profiles = Read<Profiles.ProfileCatalog>("profiles.json"),
        Gpu = Read<GpuCatalog>("gpu.json"),
        Cpu = Read<CpuCatalog>("cpu.json"),
        StopCodes = Read<StopCodeCatalog>("stopcodes.json"),
        Ram = Read<RamCatalog>("ram.json"),
        AntiCheat = Read<AntiCheatCatalog>("anticheat.json"),
        Bios = Read<BiosCatalog>("bios.json"),
        Systems = Read<SystemsCatalog>("systems.json"),
        Storage = Read<StorageCatalog>("storage.json"),
        SsdFirmware = Read<SsdFirmwareCatalog>("ssdfirmware.json"),
        KnownIssues = Read<KnownIssueCatalog>("knownissues.json"),
        Extras = Read<ExtrasCatalog>("extras.json"),
        Games = Read<GameCatalog>("games.json"),
        NotIncluded = Read<NotIncludedCatalog>("notincluded.json"),
        Guide = Read<Findings.FindingGuide>("findings.json"),
        Leftovers = Read<LeftoverCatalog>("leftovers.json"),
        DefenderExclusions = Read<DefenderExclusionCatalog>("defenderexclusions.json"),
        RemoteTools = Read<RemoteToolCatalog>("remotetools.json"),
        Symptoms = Read<SymptomCatalog>("symptoms.json"),
        WindowsSettings = Read<WindowsSettingCatalog>("windowssettings.json"),
        StartupPrograms = Read<StartupProgramCatalog>("startupapps.json"),
        News = Read<NewsCatalog>("news.json"),
        MediaImages = Read<Media.MediaImageCatalog>("mediaimages.json"),
        MediaPresets = Read<Media.MediaPresetCatalog>("mediapresets.json"),
    };

    /// <summary>The words the pages explain: text like the labels, so <see cref="Docs.TermCatalog.Current"/> holds them, not a catalog.</summary>
    internal static Docs.TermCatalog ReadTerms() => Read<Docs.TermCatalog>("terms.json");

    /// <summary>Every tweak and check in everyday words, for <see cref="Docs.PlainTexts"/>.</summary>
    internal static Dictionary<string, Docs.PlainEntry> ReadPlainTexts() => Read<Dictionary<string, Docs.PlainEntry>>("plain.json");

    public static IEnumerable<string> ResourceNames(string prefix) =>
        typeof(CatalogData).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal));

    public static string ReadResourceText(string name)
    {
        using var stream = typeof(CatalogData).Assembly.GetManifestResourceStream(name)
                           ?? throw new FileNotFoundException($"Embedded resource not found: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static T Read<T>(string file) =>
        Parse<T>(ReadResourceText("Catalog.Data." + file)) ?? throw new InvalidDataException($"Catalog file {file} is empty");

    /// <summary>A catalog file's text read as the app reads it (tests).</summary>
    internal static T? Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}

public sealed class GpuCatalog
{
    public Dictionary<string, string> PciVendors { get; init; } = [];
    public Dictionary<string, string> DiscretePatterns { get; init; } = [];

    /// <summary>Per vendor: graphics the vendor no longer releases drivers for (F15 variant "legacy").</summary>
    public Dictionary<string, string> LegacyPatterns { get; init; } = [];
    public List<string> VirtualPatterns { get; init; } = [];
    public List<string> BasicPatterns { get; init; } = [];
    public List<string> OnCardSwitchVendors { get; init; } = [];
    public List<RebarRule> Rebar { get; init; } = [];
    public required PcieLinkRule PcieLink { get; init; }
    public required VideoMemoryRule VideoMemory { get; init; }
    public List<string> Sources { get; init; } = [];
}

/// <summary>A.pcieLink: the bandwidths (<see cref="Hardware.PcieLink.Bandwidth"/>) from which fewer lanes cost next to nothing, and up to which they are a problem.</summary>
public sealed class PcieLinkRule
{
    public int Full { get; init; }
    public int Low { get; init; }
    public List<string> Sources { get; init; } = [];
}

/// <summary>A.videoMemory: how little video memory, how slow a link and how little memory make a game that needs more stutter.</summary>
public sealed class VideoMemoryRule
{
    public double LimitGb { get; init; }
    public int MaxLanes { get; init; }
    public int MaxGen { get; init; }
    public double SystemMemoryGb { get; init; }
    public List<string> Sources { get; init; } = [];
}

public sealed class RebarRule
{
    public string Vendor { get; init; } = "";
    public string Regex { get; init; } = "";
    public bool Supported { get; init; }
    public bool Critical { get; init; }
}

public sealed class CpuCatalog
{
    public List<MicrocodeRule> MicrocodeRules { get; init; } = [];
    public List<string> X3dMultiCcdModels { get; init; } = [];
    public List<string> X3dSymmetricDualModels { get; init; } = [];
    public List<string> X3dSingleCcdModels { get; init; } = [];
    public double X3dAsymmetryFactor { get; init; } = 2.0;
}

public sealed class MicrocodeRule
{
    public string Id { get; init; } = "";
    public string Vendor { get; init; } = "";
    public int Family { get; init; }
    public List<int> Models { get; init; } = [];
    public string NameRegex { get; init; } = "";
    public string MinRevision { get; init; } = "0x0";
    public bool Critical { get; init; }
    public List<string> Sources { get; init; } = [];

    public uint MinRevisionValue => Convert.ToUInt32(MinRevision, 16);
}

public sealed class RamCatalog
{
    public List<RamDecoder> Decoders { get; init; } = [];

    /// <summary>Part numbers of modules without a faster profile: no hint to compare them with their sticker.</summary>
    public List<string> PlainModules { get; init; } = [];

    /// <summary>Per memory type the standard speeds a faster kit falls back to while its profile is off.</summary>
    public Dictionary<string, List<int>> BaseSpeeds { get; init; } = [];

    /// <summary>A.usableMemory: the part of the installed memory, and the least amount, that is worth a result when Windows cannot use it.</summary>
    public required UnusableMemoryRule Unusable { get; init; }
    public List<string> ChannelPatterns { get; init; } = [];
    public double SpeedToleranceFraction { get; init; } = 0.03;

    /// <summary>
    /// Decoded speeds that stand for a JEDEC speed: part numbers round it ("26" or "266" for DDR4-2666, "29" for 2933).
    /// Keys are the decoded value, values the real speed.
    /// </summary>
    public Dictionary<string, int> RatedAliases { get; init; } = [];

    /// <summary>
    /// Intel processors and the DDR5 speed Intel specifies with two modules per channel (four modules), single-rank,
    /// from the processor datasheets (A.xmp "fourDimms" on Intel). Dual-rank modules are specified lower.
    /// </summary>
    public List<FourDimmRule> FourDimmIntel { get; init; } = [];

    /// <summary>Intel platforms where most chipsets cannot run memory above the processor's specification (A.xmp "intelLocked").</summary>
    public IntelLockedMemory? IntelLocked { get; init; }
}

public sealed class UnusableMemoryRule
{
    public double Fraction { get; init; }
    public double MinGb { get; init; }

    /// <summary>What Windows Home can use at most, however much is installed.</summary>
    public double HomeLimitGb { get; init; }
}

public sealed class FourDimmRule
{
    public string CpuPattern { get; init; } = "";
    public int Mts { get; init; }
}

/// <summary>
/// Intel 8th to 10th generation desktop processors: the H, B and Q chipsets of the 300 and 400 series do not support
/// memory overclocking (Intel's specification pages: "Supports Memory Overclocking: No"), so memory runs at the
/// processor's specified speed whatever XMP says. Only Z370, Z390, Z490, Z590, B560 and H570 boards can use XMP.
/// </summary>
public sealed class IntelLockedMemory
{
    /// <summary>
    /// Desktop processors of these generations (Core i3 to i9, Pentium Gold, Celeron) with the memory speed Intel
    /// specifies for each (DDR4-2400, 2666 or 2933); the first matching entry counts.
    /// </summary>
    public List<CpuMemorySpeed> Processors { get; init; } = [];

    /// <summary>
    /// Board names with a chipset that supports memory overclocking (Z370, Z390, Z490, Z590), including the ASUS ROG Maximus X to
    /// XIII, whose names carry no chipset.
    /// </summary>
    public string UnlockedBoardPattern { get; init; } = "";

    /// <summary>
    /// B560 and H570 support memory overclocking too, but a board can leave the setting out with a 10th generation processor:
    /// memory at the processor's speed is a note there, because a problem might never be cleared.
    /// </summary>
    public string MaybeBoardPattern { get; init; } = "";
}

/// <summary>A processor name pattern and the memory speed in MT/s Intel specifies for it.</summary>
public sealed class CpuMemorySpeed
{
    public string CpuPattern { get; init; } = "";
    public int Mts { get; init; }
}

public sealed class RamDecoder
{
    public string Brand { get; init; } = "";
    public string Regex { get; init; } = "";
    public int Multiplier { get; init; } = 1;

    /// <summary>A standard module without an XMP or EXPO profile: running slower is not a profile that is off.</summary>
    public bool Jedec { get; init; }

    /// <summary>The name fits both a standard module and a kit with a profile: a note instead of a problem.</summary>
    public bool MaybeJedec { get; init; }
}

public sealed class AntiCheatCatalog
{
    public List<AntiCheatSignature> AntiCheats { get; init; } = [];
}

public sealed class AntiCheatSignature
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public List<string> Services { get; init; } = [];
    public bool BlocksVbsOff { get; init; }
    public bool Verified { get; init; }

    /// <summary>Platform features the anti-cheat requires: uefi, secureBoot, tpm2, hvci, iommu.</summary>
    public List<string> Required { get; init; } = [];

    /// <summary>Features required only in some modes or rollout waves.</summary>
    public List<string> Sometimes { get; init; } = [];

    /// <summary>Boards the anti-cheat restricts until their BIOS is updated.</summary>
    public BoardFirmwareRule? BoardFirmware { get; init; }

    /// <summary>The oldest Windows build its maker supports; 0 where no page of theirs names one.</summary>
    public int MinBuild { get; init; }

    /// <summary>Windows features that keep it from starting while they are on: stackProtection.</summary>
    public List<string> BlockedBy { get; init; } = [];
    public List<string> Sources { get; init; } = [];

    /// <summary>When the sources were last read ("2026-12-27").</summary>
    public string Checked { get; init; } = "";
}

public sealed class BoardFirmwareRule
{
    /// <summary>Board makers as <see cref="BiosCatalog.NormalizeVendor"/> names them.</summary>
    public List<string> Vendors { get; init; } = [];

    /// <summary>A BIOS from before this day can have the fault.</summary>
    public DateTime Before { get; init; }
    public string Source { get; init; } = "";
}

public sealed class BiosCatalog
{
    public Dictionary<string, string> VendorAliases { get; init; } = [];
    public List<BiosMenu> Menus { get; init; } = [];

    public string? NormalizeVendor(string? manufacturer)
    {
        if (string.IsNullOrWhiteSpace(manufacturer)) return null;
        foreach (var (alias, vendor) in VendorAliases)
            if (manufacturer.Contains(alias, StringComparison.OrdinalIgnoreCase)) return vendor;
        return null;
    }

    /// <param name="board">
    /// The board's name as Windows reports it. A maker moves its menus from one series to the next, so an entry can name the
    /// chipsets its manual is about; a board of another series gets the maker's oldest known path, marked as not checked.
    /// </param>
    public BiosMenu? Find(string? vendor, string platform, string setting, string? board = null) =>
        vendor is null ? null : Best(vendor, platform, setting, board) ?? Best(vendor, "*", setting, board);

    private BiosMenu? Best(string vendor, string platform, string setting, string? board)
    {
        var known = Menus.Where(m => m.Vendor == vendor && m.Setting == setting && m.Platform == platform).ToList();
        return known.FirstOrDefault(m => m.Chipsets.Count > 0 && m.Fits(board)) ?? known.FirstOrDefault(m => m.Chipsets.Count == 0)
            ?? (known.LastOrDefault() is { } other ? other with { Verified = false } : null);
    }
}

/// <summary>Where one maker's BIOS has a setting: menu &gt; menu &gt; item = value.</summary>
public sealed record BiosMenu
{
    public string Vendor { get; init; } = "";
    public string Platform { get; init; } = "";
    public string Setting { get; init; } = "";

    /// <summary>The chipsets the manual in <see cref="Sources"/> is about ("X870"); empty: every board of the platform.</summary>
    public List<string> Chipsets { get; init; } = [];
    public string Path { get; init; } = "";
    public string ProfileName { get; init; } = "";
    public bool Verified { get; init; }
    public List<string> Sources { get; init; } = [];

    public bool Fits(string? board) => Chipsets.Count == 0 || board is not null && Chipsets.Any(c => board.Contains(c, StringComparison.OrdinalIgnoreCase));
}

public sealed class StorageCatalog
{
    public List<string> SmrModels { get; init; } = [];
    public double LowFreeSpaceFraction { get; init; } = 0.10;
    public required NvmeHeatRule NvmeHeat { get; init; }
    public List<string> Sources { get; init; } = [];

    public bool IsSmr(string model) => SmrModels.Any(m => model.Contains(m, StringComparison.OrdinalIgnoreCase));
}

/// <summary>F28: minutes over an NVMe drive's life above its own limits from which better cooling is suggested.</summary>
public sealed class NvmeHeatRule
{
    public int WarningMinutes { get; init; }
    public int CriticalMinutes { get; init; }
}

/// <summary>How the affected versions of a listed fault are known. Derived: concluded, so the result is a note and never a problem.</summary>
public enum VersionBasis { Vendor, Reported, Derived }

/// <summary>A.ssdFirmware (ssdfirmware.json).</summary>
public sealed class SsdFirmwareCatalog
{
    /// <summary>The day the list was last compared with its sources, shown on the page.</summary>
    public string Checked { get; init; } = "";
    public List<SsdFirmwareRule> Rules { get; init; } = [];

    /// <summary>The program of a maker for every drive of theirs, faulty firmware or not.</summary>
    public List<DriveTool> Tools { get; init; } = [];

    public DriveTool? ToolFor(string drive) => Tools.FirstOrDefault(t => RegexCache.Get(t.Model).IsMatch(drive.Trim()));

    /// <summary>The rules for a drive, whatever firmware it runs.</summary>
    public IEnumerable<SsdFirmwareRule> For(Hardware.PhysicalDisk disk) =>
        Rules.Where(r => RegexCache.Get(r.Model) is var model && (model.IsMatch(disk.Model.Trim()) || model.IsMatch(disk.FriendlyName.Trim())));
}

public sealed class DriveTool
{
    /// <summary>A pattern for the drive's name.</summary>
    public required string Model { get; init; }
    public required string Tool { get; init; }
    public required string ToolUrl { get; init; }
}

public enum SsdFaultSeverity { Failure, Wear, DataErrors, Crash, Hang }

public sealed class SsdFirmwareRule : IBilingual
{
    public string Model { get; init; } = "";
    public List<string> Bad { get; init; } = [];
    public string Fixed { get; init; } = "";
    public string? Current { get; init; }
    public SsdFaultSeverity Severity { get; init; }
    public VersionBasis Basis { get; init; }

    /// <summary>The maker calls the update optional: a note.</summary>
    public bool Optional { get; init; }
    public int? MinWindowsBuild { get; init; }
    public string En { get; init; } = "";
    public string De { get; init; } = "";
    public string Tool { get; init; } = "";
    public string ToolUrl { get; init; } = "";

    /// <summary>For maintainers: how the versions are known.</summary>
    public string? Note { get; init; }
    public List<string> Sources { get; init; } = [];
}

/// <summary>A.knownFaults (knownissues.json).</summary>
public sealed class KnownIssueCatalog
{
    /// <summary>The day the list was last compared with its sources, shown on the page.</summary>
    public string Checked { get; init; } = "";

    /// <summary>Where a vendor's current version is offered.</summary>
    public Dictionary<string, string> Downloads { get; init; } = [];

    /// <summary>AMD's software versions and the driver numbers Windows shows for them.</summary>
    public Dictionary<string, List<string>> AmdDriverVersions { get; init; } = [];
    public List<KnownIssue> Issues { get; init; } = [];
}

public enum KnownIssueKind { GraphicsDriver, Bios }

public sealed class KnownIssue : IBilingual
{
    public string Id { get; init; } = "";
    public string Vendor { get; init; } = "";
    public KnownIssueKind Kind { get; init; }
    public KnownIssueConditions Affected { get; init; } = new();
    public string Fixed { get; init; } = "";
    public string? Recommended { get; init; }
    public VersionBasis Basis { get; init; }

    /// <summary>1 (cosmetic) to 4 (wear, heat or crashes for many).</summary>
    public int Impact { get; init; }
    public List<string> Effects { get; init; } = [];
    public string En { get; init; } = "";
    public string De { get; init; } = "";

    /// <summary>For maintainers: how the versions are known.</summary>
    public string? Note { get; init; }
    public List<string> Sources { get; init; } = [];
}

/// <summary>What has to be true for a listed fault to concern a PC; all of it (knownissues.json explains each one).</summary>
public sealed class KnownIssueConditions
{
    public List<string> Versions { get; init; } = [];
    public string? From { get; init; }
    public string? Below { get; init; }
    public List<int> WindowsBuilds { get; init; } = [];
    public int MinUpdateRevision { get; init; }
    public string? GpuPattern { get; init; }
    public string? DoubtfulGpus { get; init; }
    public string? SystemPattern { get; init; }
    public bool LaptopOnly { get; init; }
    public string? BiosPattern { get; init; }
    public List<string> Programs { get; init; } = [];
    public string? Connection { get; init; }
    public bool Hdr { get; init; }
    public int MinDisplays { get; init; }
}

public sealed class ExtrasCatalog
{
    public List<OverlayProcess> OverlayProcesses { get; init; } = [];
    public Dictionary<string, ServiceGroup> ServiceGroups { get; init; } = [];
    public ApoCpus ApoCpus { get; init; } = new();

    public IEnumerable<string> AllServiceNames => ServiceGroups.Values.SelectMany(g => g.Services).Distinct(StringComparer.OrdinalIgnoreCase);
}

public sealed class OverlayProcess
{
    public string Process { get; init; } = "";
    public string Name { get; init; } = "";
}

public sealed class ServiceGroup
{
    public List<string> Services { get; init; } = [];
    public bool Verified { get; init; }
}

public sealed class ApoCpus
{
    public string Regex { get; init; } = "$^";
    public List<string> Sources { get; init; } = [];
}

internal static class RegexCache
{
    private static readonly Dictionary<string, Regex> Cache = [];
    private static readonly Lock Gate = new();

    public static Regex Get(string pattern)
    {
        lock (Gate)
        {
            if (!Cache.TryGetValue(pattern, out var regex))
                Cache[pattern] = regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
            return regex;
        }
    }
}
