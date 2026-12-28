using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Findings.Checks;

public static class RamSpeed
{
    /// <summary>Rated speed decoded from the part number (catalog decoders). Null = unknown part number -> no advice.</summary>
    public static int? DecodeRated(string partNumber, CatalogData c) => Decode(partNumber, c)?.Mts;

    /// <summary>
    /// The rated speed, and whether the module is a standard one without an XMP or EXPO profile (<see cref="RamDecoder.Jedec"/>)
    /// or may be one (<see cref="RamDecoder.MaybeJedec"/>).
    /// </summary>
    public static (int Mts, bool Jedec, bool MaybeJedec)? Decode(string partNumber, CatalogData c)
    {
        var part = partNumber.Trim().ToUpperInvariant();
        foreach (var d in c.Ram.Decoders)
        {
            var m = RegexCache.Get(d.Regex).Match(part);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var v))
                return (c.Ram.RatedAliases.TryGetValue((v * d.Multiplier).ToString(System.Globalization.CultureInfo.InvariantCulture), out var real) ? real : v * d.Multiplier, d.Jedec, d.MaybeJedec);
        }
        return null;
    }

    /// <summary>
    /// A speed a kit falls back to while its profile is off (DDR5-4800, DDR4-2666). Windows rounds some of them up by one.
    /// </summary>
    public static bool IsBaseSpeed(string type, int mts, CatalogData c) => c.Ram.BaseSpeeds.TryGetValue(type, out var speeds) && speeds.Any(s => Math.Abs(s - mts) <= 1);

    /// <summary>A module made for ready-made PCs, whose name tells that no faster profile exists.</summary>
    public static bool IsPlainModule(string partNumber, CatalogData c) =>
        partNumber.Trim() is { Length: > 0 } part && c.Ram.PlainModules.Any(pattern => RegexCache.Get(pattern).IsMatch(part));

    /// <summary>Lowest JEDEC speed of the type in MT/s (DDR4-2133, DDR5-4800).</summary>
    internal static int? JedecMinimum(string type) => type switch { "DDR4" => 2133, "DDR5" => 4800, _ => null };

    /// <summary>
    /// The configured speed in MT/s. Some firmware reports ConfiguredClockSpeed in MHz (half the MT/s rate, DDR4-3200 as
    /// "1600"), but low MT/s values are real too: four DDR5 modules on AM5 run at 3600, four dual-rank DDR4 modules on
    /// Ryzen 1000 at 1866. The module's own speed (Win32_PhysicalMemory.Speed) decides the unit: a value is MHz when the
    /// module speed is below the JEDEC minimum too (the firmware uses MHz for both), or when twice the value still fits
    /// the module speed (a real 3600 MT/s on a DDR5-4800 module does not). Without the module speed, only values no real
    /// configuration uses are doubled, and the range where both readings are plausible stays unknown. Values below the
    /// lowest real speed are doubled in every case (XMP on: DDR4-3200 as 1600 next to a module speed of 2133).
    /// </summary>
    public static int? NormalizeConfigured(int? value, string type, int? moduleSpeed)
    {
        if (value is null or <= 0) return null;
        if (JedecMinimum(type) is not { } min) return value;
        // Below the lowest speed any real configuration runs at, the value is MHz whatever the module reports. With XMP
        // or EXPO on, the module speed is the JEDEC rate, so twice an MHz value (DDR4-3200 as 1600) is above it.
        var lowestReal = type == "DDR5" ? 3600 : 1866;
        if (value < lowestReal) return value * 2;
        if (moduleSpeed is { } speed and > 0)
            return value < min && (speed < min * 0.95 || value * 2 <= speed * 1.05) ? value * 2 : value;
        return value < min ? null : value;
    }

    public static int? NormalizeConfigured(MemoryModule m) => NormalizeConfigured(m.ConfiguredMts, m.Type, m.SpeedMts);

    /// <summary>
    /// The memory channel of a module from its locator. Intel platforms since 11th gen name one channel A per memory
    /// controller ("Controller0-ChannelA-DIMM0", "Controller1-ChannelA-DIMM0"): every group of the matching pattern
    /// counts, so those are channels "0A" and "1A", not one channel A twice.
    /// </summary>
    public static string? Channel(MemoryModule m, CatalogData c)
    {
        var text = $"{m.DeviceLocator} {m.BankLabel}";
        foreach (var pattern in c.Ram.ChannelPatterns)
        {
            var match = RegexCache.Get(pattern).Match(text);
            if (match.Success) return string.Concat(match.Groups.Values.Skip(1).Select(g => g.Value.ToUpperInvariant()));
        }
        return null;
    }

    public static string Platform(CpuInfo? cpu, string ramType) => cpu?.Vendor switch
    {
        Vendor.Intel => "intel",
        Vendor.Amd => ramType == "DDR5" ? "amd-am5" : "amd-am4",
        _ => "*",
    };
}

/// <summary>
/// Advisor: RAM running below its rated speed (XMP / EXPO / D.O.C.P off). Four DDR5 modules on a Ryzen are expected to
/// run slower: AMD specifies DDR5-3600 for four modules (e.g. "4x1R DDR5-3600 4x2R DDR5-3600"), so that is information
/// (variant "fourDimms"), not a missing setting. Intel 8th to 10th generation processors on a chipset without memory
/// overclocking cannot run memory above the speed Intel specifies for that processor (<see cref="IntelLockedMemory"/>): memory at
/// exactly that speed is information too (variant "intelLocked"), since XMP cannot change it there. Memory below the
/// processor's own speed stays a problem, since XMP can raise it up to that speed there too. Standard modules have no
/// profile at all (variant "standardModules"). When one of the modules is or may be such a module, nobody knows whether there
/// is a profile to turn on (variant "maybeStandard"). Modules nobody can decode that run at exactly a standard speed get a hint to
/// compare it with their sticker (variant "baseSpeed"): that is where a kit runs while its profile is off.
/// </summary>
public sealed class XmpCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.xmp";

    /// <summary>AMD's specified speed for four DDR5 modules (product pages, "4x1R DDR5-3600").</summary>
    public const int FourDimmDdr5Mts = 3600;

    /// <summary>
    /// Gaming impact of memory below its rating, by processor: TechSpot (2024, 13 games) measured 11 to 12 % on average for
    /// a Ryzen 7 7700X and a Core i7-12700K, but 4 % for a Ryzen 7 7800X3D (the large cache hides memory speed) and a Core
    /// i7-14700K. X3D and Intel 13th and 14th gen rate 1, other processors 3.
    /// </summary>
    public static int Impact(CpuInfo? cpu, CatalogData c)
    {
        if (cpu is null) return 3;
        if (X3d.Classify(cpu, c) != X3dLayout.None) return 1;
        return cpu.Vendor == Vendor.Intel && RegexCache.Get(@"\bi[3579]-1[34]\d{3}").IsMatch(cpu.Name) ? 1 : 3;
    }

    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Memory is null)
        {
            if (p.ProbeFailed("Memory")) yield return Finding.NotRead(Id);
            yield break;
        }
        if (p.Memory.Modules.Count == 0) yield break;
        var first = p.Memory.Modules[0];
        var decoded = p.Memory.Modules.Select(m => RamSpeed.Decode(m.PartNumber, c)).ToList();
        var configured = p.Memory.Modules.Select(RamSpeed.NormalizeConfigured).ToList();
        var minRated = decoded.All(d => d is not null) ? decoded.Min(d => d?.Mts) : null;
        var minConfigured = configured.All(v => v is not null) ? configured.Min() : null;

        var status = minRated is null || minConfigured is null ? FindingStatus.Unknown
            : minConfigured < minRated * (1 - c.Ram.SpeedToleranceFraction) ? FindingStatus.Problem
            : FindingStatus.Ok;

        var laptop = p.IsLaptop;
        var menu = Docs.CommonParams.Menu(p, c, "xmp");
        // Four DDR5 modules: the speed AMD (Ryzen) or Intel (datasheet, single-rank) specifies for two modules per channel.
        var fourDimmLimit = laptop || first.Type != "DDR5" || p.Memory.Modules.Count < 4 ? null
            : p.Cpu?.Vendor == Vendor.Amd ? FourDimmDdr5Mts
            : p.Cpu?.Vendor == Vendor.Intel ? c.Ram.FourDimmIntel.FirstOrDefault(r => RegexCache.Get(r.CpuPattern).IsMatch(p.Cpu.Name))?.Mts
            : (int?)null;
        var fourDimms = fourDimmLimit is { } limit && minRated > limit;
        var intelLocked = !laptop && !fourDimms && status == FindingStatus.Problem && IntelLocked(p, minConfigured, c);
        var maybe = intelLocked && c.Ram.IntelLocked?.MaybeBoardPattern is { Length: > 0 } pattern && RegexCache.Get(pattern).IsMatch(p.Firmware?.BoardProduct ?? "");
        var standardModules = !laptop && !fourDimms && !intelLocked && status == FindingStatus.Problem && decoded.All(d => d?.Jedec == true);
        // A rating that is the lowest standard speed itself needs no profile either.
        var maybeStandard = !laptop && !fourDimms && !intelLocked && !standardModules && status == FindingStatus.Problem
            && (minRated <= RamSpeed.JedecMinimum(first.Type) || decoded.Any(d => d is { Jedec: true } or { MaybeJedec: true }));
        var baseSpeed = !laptop && minRated is null && minConfigured is { } running && RamSpeed.IsBaseSpeed(first.Type, running, c)
            && !p.Memory.Modules.Any(m => string.IsNullOrWhiteSpace(m.PartNumber) || RamSpeed.IsPlainModule(m.PartNumber, c));

        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            // Laptops rarely offer XMP; four DDR5 modules on AM5 run below the kit rating by AMD's specification.
            // An Intel board of 8th to 10th generation without memory overclocking runs memory at the processor's specified speed at most.
            Status = baseSpeed || (laptop || fourDimms || intelLocked || standardModules || maybeStandard) && status == FindingStatus.Problem ? FindingStatus.Info : status,
            Variant = laptop ? "laptop" : fourDimms && status == FindingStatus.Problem ? (p.Cpu?.Vendor == Vendor.Intel ? "fourDimmsIntel" : "fourDimms")
                : maybe ? "intelMaybe" : intelLocked ? "intelLocked" : standardModules ? "standardModules" : maybeStandard ? "maybeStandard" : baseSpeed ? "baseSpeed" : null,
            Impact = Impact(p.Cpu, c),
            Effects = [Effect.Fps, Effect.Lows],
            Facts =
            [
                .. p.Memory.Modules.Select(m => new Fact("fact.ramModule", p.Memory.Describe(m))),
                new("fact.ramRated", minRated is null ? "@unknown" : $"{minRated} MT/s"),
                new("fact.ramConfigured", minConfigured is null ? "@unknown" : $"{minConfigured} MT/s"),
            ],
            Params = new Dictionary<string, string>
            {
                ["rated"] = minRated?.ToString() ?? "",
                ["configured"] = minConfigured?.ToString() ?? "",
                ["profileName"] = menu?.ProfileName ?? (first.Type == "DDR5" && p.Cpu?.Vendor == Vendor.Amd ? "EXPO" : "XMP"),
                ["menuPath"] = menu?.Path ?? "",
                ["menuUnverified"] = menu is { Verified: false } ? "yes" : "",
                ["board"] = p.Firmware?.Board ?? "",
                ["fourDimmMts"] = fourDimmLimit?.ToString() ?? "",
                ["part"] = first.PartNumber.Trim(),
            },
        };
    }

    /// <summary>
    /// An Intel 8th to 10th generation desktop processor, a board not named as a Z370, Z390, Z490 or Z590 model (OEM boards often carry only a part code; ASUS ROG Maximus X to XIII are Z boards by name), and memory at the speed Intel
    /// specifies for that processor (the first matching entry of <see cref="IntelLockedMemory.Processors"/>).
    /// </summary>
    private static bool IntelLocked(HardwareProfile p, int? configured, CatalogData c)
    {
        if (c.Ram.IntelLocked is not { } rule || p.Cpu is not { Vendor: Vendor.Intel } cpu || configured is not { } speed) return false;
        if (rule.Processors.FirstOrDefault(r => RegexCache.Get(r.CpuPattern).IsMatch(cpu.Name)) is not { } spec) return false;
        if (rule.UnlockedBoardPattern.Length > 0 && RegexCache.Get(rule.UnlockedBoardPattern).IsMatch(p.Firmware?.BoardProduct ?? "")) return false;
        return Math.Abs(speed - spec.Mts) <= spec.Mts * c.Ram.SpeedToleranceFraction;
    }
}

/// <summary>Advisor: single channel or both DIMMs in the same channel.</summary>
public sealed class DualChannelCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.dualChannel";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Memory is null)
        {
            if (p.ProbeFailed("Memory")) yield return Finding.NotRead(Id);
            yield break;
        }
        if (p.Memory.Modules.Count == 0) yield break;
        var modules = p.Memory.Modules;
        var channels = modules.Select(m => RamSpeed.Channel(m, c)).ToList();
        FindingStatus status;
        string? variant = null;
        if (modules.Count == 1)
        {
            // Only a socketed module (Win32_PhysicalMemory.FormFactor 8 = DIMM, 12 = SODIMM) proves single channel.
            // Anything else may be soldered memory, which can be dual channel internally -> Unknown, with the default
            // texts: the "single" summary and its "add a second module" steps hold only for the proven case.
            status = modules[0].FormFactor is 8 or 12 ? FindingStatus.Problem : FindingStatus.Unknown;
            variant = status == FindingStatus.Problem ? "single" : null;
        }
        else if (channels.Any(ch => ch is null))
        {
            status = FindingStatus.Unknown;
        }
        else if (channels.Distinct().Count() == 1)
        {
            status = FindingStatus.Problem;
            variant = "sameChannel";
        }
        else
        {
            status = FindingStatus.Ok;
        }

        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Variant = variant,
            Impact = Impact(p, c),
            Effects = [Effect.Fps, Effect.Lows],
            Facts =
            [
                new("fact.ramModuleCount", modules.Count.ToString()),
                .. modules.Select((m, i) => new Fact("fact.ramSlot",
                    channels[i] is { } ch ? Docs.Labels.Compose("ramSlotChannel", m.DeviceLocator, m.BankLabel, ch.ToString()) : $"{m.DeviceLocator} / {m.BankLabel}: ?")),
            ],
            Params = new Dictionary<string, string> { ["board"] = p.Firmware?.Board ?? "", ["x3d"] = IsX3d(p, c) ? "yes" : "" },
        };
    }

    private static bool IsX3d(HardwareProfile p, CatalogData c) => p.Cpu is { } cpu && X3d.Classify(cpu, c) != X3dLayout.None;

    /// <summary>
    /// Measured with one module against two: 8 to 11 % slower in games, 2.8 % with a Ryzen 7 9800X3D, whose large cache hides
    /// it (Tom's Hardware, 13 games at 1080p). Integrated graphics live from this memory: two modules were about 80 % ahead
    /// (GamersNexus, Ryzen 5 2400G).
    /// </summary>
    private static int Impact(HardwareProfile p, CatalogData c)
    {
        if (p.Gpus is { Count: > 0 } gpus && gpus.All(g => g.Kind == GpuKind.Integrated)) return 4;
        return IsX3d(p, c) ? 1 : 3;
    }
}

/// <summary>
/// A.usableMemory: a large part of the installed memory that Windows cannot use (more than a quarter of it and more than
/// 2 GB). When integrated graphics reserve about that much, it is a setting and no fault (variant "graphics"); when nobody
/// knows how much they reserve, a note that names all of the causes (variant "unclear"). Otherwise a module is not used, or a
/// memory limit is set in Windows' boot options. What is installed above the limit of Windows Home is not missing (variant
/// "edition").
/// </summary>
public sealed class UsableMemoryCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.usableMemory";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Memory is not { } memory)
        {
            if (p.ProbeFailed("Memory")) yield return Finding.NotRead(Id);
            yield break;
        }
        var rule = c.Ram.Unusable;
        var margin = rule.MinGb * (1L << 30);
        // Home (EditionID "Core", with its variants for one language or country) uses only a part of a very large memory.
        var limit = p.Os.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase) ? rule.HomeLimitGb * (1L << 30) : double.MaxValue;
        var possible = Math.Min(memory.TotalBytes, limit);
        var gap = possible - (memory.UsableBytes ?? possible);
        var large = gap > possible * rule.Fraction && gap > margin;
        // Without the adapters, or without the size of what they reserve, nobody knows whether they took it.
        var integrated = p.Gpus?.Where(g => g.Kind == GpuKind.Integrated).ToList();
        var variant = !large ? memory.UsableBytes <= limit && memory.TotalBytes > limit ? "edition" : null
            : integrated is null || integrated.Any(g => g.VramBytes is null) ? "unclear"
            : integrated.Count > 0 && gap <= integrated.Sum(g => g.VramBytes!.Value) + margin ? "graphics" : null;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Advisor,
            Status = memory.MissingBytes is null ? FindingStatus.Unknown : variant is not null ? FindingStatus.Info : large ? FindingStatus.Problem : FindingStatus.Ok,
            Variant = variant,
            Impact = 3,
            Effects = [Effect.Stutter, Effect.Lows],
            Facts =
            [
                new("fact.ramTotal", RebarCheck.FormatBytes(memory.TotalBytes)),
                new("fact.ramUsable", memory.UsableBytes is { } usable ? RebarCheck.FormatBytes(usable) : "@unknown"),
                new("fact.ramModuleCount", memory.Modules.Count.ToString()),
            ],
            Params = new Dictionary<string, string>
            {
                ["installed"] = RebarCheck.FormatBytes(memory.TotalBytes),
                ["usable"] = memory.UsableBytes is { } left ? RebarCheck.FormatBytes(left) : "",
                ["homeLimit"] = $"{rule.HomeLimitGb} GB",
                ["laptop"] = p.IsLaptop ? "yes" : "",
            },
        };
    }
}

/// <summary>F13: low RAM (≤ 8 GB).</summary>
public sealed class LowRamCheck : IFindingCheck
{
    public const string Id = "F13.lowRam";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Memory is null)
        {
            if (p.ProbeFailed("Memory")) yield return Finding.NotRead(Id);
            yield break;
        }
        var gb = p.Memory.TotalBytes / (double)(1L << 30);
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = gb <= 8.5 ? FindingStatus.Problem : FindingStatus.Ok,
            Impact = 4,
            Effects = [Effect.Stutter, Effect.Lows],
            Facts = [new("fact.ramTotal", $"{gb:0.#} GB")],
            Params = new Dictionary<string, string> { ["total"] = $"{gb:0.#}" },
        };
    }
}

/// <summary>
/// F17: low free space (&lt; 10 %). Problem on the system drive, on drives with games and on the drive OBS records to;
/// other fixed drives (data or backup disks) are information.
/// </summary>
public sealed class LowDiskSpaceCheck : IFindingCheck
{
    public const string Id = "F17.lowDiskSpace";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Storage is null)
        {
            if (p.ProbeFailed("Storage")) yield return Finding.NotRead(Id);
            yield break;
        }
        var gameRoots = (p.Software?.GameLibraryPaths ?? []).Select(Path.GetPathRoot).Concat((p.Software?.Games ?? []).Select(g => g.DriveRoot))
            .Where(r => r is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var v in p.Storage.Volumes)
        {
            var recordings = (p.Software?.RecordingFolders ?? []).Where(f => string.Equals(Path.GetPathRoot(f), v.Root, StringComparison.OrdinalIgnoreCase)).ToList();
            var variant = v.IsSystem ? "system" : gameRoots.Contains(v.Root) ? "games" : recordings.Count > 0 ? "recordings" : "other";
            var low = v.FreeFraction < c.Storage.LowFreeSpaceFraction;
            yield return new Finding
            {
                Id = Id,
                InstanceKey = v.Root,
                Subject = v.Root,
                Kind = FindingKind.Finding,
                Status = !low ? FindingStatus.Ok : variant != "other" ? FindingStatus.Problem : FindingStatus.Info,
                Variant = variant,
                Severity = !low ? null : v.FreeFraction < 0.02 ? 3 : v.FreeFraction < 0.05 ? 2 : 1,
                Impact = v.IsSystem ? 2 : 1,
                Effects = [Effect.Stability, Effect.Stutter],
                Facts =
                [
                    new("fact.volume", $"{v.Root} {v.Label}".Trim()),
                    new("fact.freeSpace", $"{RebarCheck.FormatBytes(v.FreeBytes)} / {RebarCheck.FormatBytes(v.SizeBytes)} ({v.FreeFraction:P0})"),
                    .. recordings.Select(f => new Fact("fact.recordingFolder", f)),
                ],
                Params = new Dictionary<string, string> { ["volume"] = v.Root, ["recordings"] = string.Join(", ", recordings) },
            };
        }
    }
}

/// <summary>
/// F12: games on a hard disk (extra note for SMR drives), one result per disk that holds games or a library. An empty
/// library on a hard disk slows nothing down yet, so it is information. The folder OBS records to counts on a shingled
/// (SMR) disk only: a normal hard disk writes a recording fast enough.
/// </summary>
public sealed class GamesOnHddCheck : IFindingCheck
{
    public const string Id = "F12.gamesOnHdd";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>The launchers the page has steps for, by the parameter that shows them; the others share the last one.</summary>
    private static readonly IReadOnlyDictionary<string, string> MoveSteps = new Dictionary<string, string>
    {
        [GameLaunchers.Steam] = "moveSteam", [GameLaunchers.Xbox] = "moveXbox", [GameLaunchers.Epic] = "moveEpic",
        [GameLaunchers.Ubisoft] = "moveUbisoft", [GameLaunchers.Ea] = "moveEa",
    };

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Software is null && p.ProbeFailed("Software")) yield return Finding.NotRead(Id);
        if (p.Software is not { } software) yield break;
        var games = software.Games.Where(g => g.DriveRoot is not null).ToList();
        var recordings = software.RecordingFolders ?? [];
        if (software.GameLibraryPaths.Count + games.Count + recordings.Count == 0) yield break;
        if (p.Storage is null || p.Storage.DisksUnread)
        {
            var asked = software.GameLibraryPaths.Count + games.Count > 0;
            if (asked && (p.ProbeFailed("Storage") || p.Storage?.DisksUnread == true)) yield return Finding.NotRead(Id);
            yield break;
        }
        var storage = p.Storage;
        PhysicalDisk? DiskOf(string folder) => storage.DiskAt(Path.GetPathRoot(folder));

        // One finding per disk: two libraries on the same hard disk are one problem, not two.
        foreach (var disk in software.GameLibraryPaths.Select(DiskOf).Concat(games.Select(g => storage.DiskAt(g.DriveRoot))).Concat(recordings.Select(DiskOf)).OfType<PhysicalDisk>().Distinct())
        {
            var here = games.Where(g => storage.DiskAt(g.DriveRoot) == disk).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var libraries = software.GameLibraryPaths.Where(l => DiskOf(l) == disk).ToList();
            var recorded = recordings.Where(r => DiskOf(r) == disk).ToList();
            var shingledRecording = disk.MediaType == DiskMedia.Hdd && disk.IsSmrSuspect && recorded.Count > 0;
            if (here.Count + libraries.Count == 0 && !shingledRecording) continue;

            var onHdd = disk.MediaType == DiskMedia.Hdd;
            var variant = here.Count > 0 ? disk.IsSmrSuspect ? "smr" : null : shingledRecording ? "recordings" : "empty";
            // The names in front: "Fortnite" says more than the folder it is in. A few, the facts list more.
            var names = string.Join(", ", here.Take(3).Select(g => g.Name)) + (here.Count > 3 ? $" (+{here.Count - 3})" : "");
            var library = string.Join(", ", libraries);
            var instance = libraries.FirstOrDefault() ?? here.FirstOrDefault()?.DriveRoot ?? Path.GetPathRoot(recorded[0]);
            yield return new Finding
            {
                Id = Id,
                InstanceKey = instance,
                Subject = here.Count > 0 ? names : variant == "recordings" ? string.Join(", ", recorded) : library,
                // The disk stays the subject when a game is installed or removed. The library, as in earlier versions: results
                // ignored then stay ignored.
                Identity = here.Count == 0 ? null : library.Length > 0 ? library : instance,
                Kind = FindingKind.Finding,
                Status = disk.MediaType == DiskMedia.Unspecified ? FindingStatus.Unknown : !onHdd ? FindingStatus.Ok : here.Count > 0 ? FindingStatus.Problem : FindingStatus.Info,
                Variant = variant,
                // SMR mainly slows sustained writes (installs, updates), not the reads during play: same impact. A recording
                // on such a disk can lose frames of its own, the game loses none.
                Impact = variant == "recordings" ? 0 : here.Count > 0 || !onHdd ? 3 : 1,
                Effects = [variant == "recordings" ? Effect.None : Effect.Stutter],
                Facts =
                [
                    .. here.Take(FactValues.MaxGames).Select(g => new Fact("fact.gameOnDisk", g.NameWithLauncher)),
                    .. FactValues.MoreGames(here.Count),
                    .. libraries.Select(l => new Fact("fact.library", l)),
                    .. recorded.Select(r => new Fact("fact.recordingFolder", r)),
                    new("fact.disk", FactValues.Disk(disk.FriendlyName, disk.MediaType, disk.BusType)),
                    new("fact.smr", disk.IsSmrSuspect ? "@yes" : "@no"),
                ],
                Params = new Dictionary<string, string>(here.Select(g => MoveSteps.GetValueOrDefault(g.Launcher, "moveOther")).Distinct().Select(s => KeyValuePair.Create(s, "1")))
                {
                    ["games"] = names,
                    ["library"] = library,
                    ["recordings"] = string.Join(", ", recorded),
                    ["disk"] = disk.FriendlyName,
                },
            };
        }
    }
}

/// <summary>
/// F18: TRIM disabled for NTFS (DisableDeleteNotification = 1). The probe reads the registry (no fsutil call); a missing
/// value means TRIM is on, the NTFS default.
/// </summary>
public sealed class TrimCheck : IFindingCheck
{
    public const string Id = "F18.trim";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Storage is null || p.Storage.DisksUnread)
        {
            if (p.ProbeFailed("Storage") || p.Storage?.DisksUnread == true) yield return Finding.NotRead(Id);
            yield break;
        }
        if (!p.Storage.Disks.Any(d => d.MediaType == DiskMedia.Ssd)) yield break;
        var trim = p.Extras?.Trim;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = trim is null ? FindingStatus.Unknown : trim.TrimOn ? FindingStatus.Ok : FindingStatus.Problem,
            Impact = 1,
            Effects = [Effect.Stutter],
            Facts = [new("fact.trim", trim is null ? "@unknown" : trim.TrimOn ? "@on" : "@off")],
        };
    }
}
