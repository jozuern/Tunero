using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings.Checks;

/// <summary>Advisor: BIOS microcode below a catalog threshold (Raptor Lake 0x12F, Arrow Lake 0x114). Uses the BIOS-provided revision.</summary>
public sealed class MicrocodeCheck : IPhysicalHardwareCheck
{
    public IReadOnlyList<string> DocIds => CatalogData.Current.Cpu.MicrocodeRules.Select(r => r.Id).ToList();

    public static MicrocodeRule? MatchRule(CpuInfo cpu, CatalogData c) =>
        c.Cpu.MicrocodeRules.FirstOrDefault(r =>
            string.Equals(r.Vendor, cpu.Vendor.ToString(), StringComparison.OrdinalIgnoreCase) &&
            r.Family == cpu.Family && r.Models.Contains(cpu.Model) &&
            RegexCache.Get(r.NameRegex).IsMatch(cpu.Name));

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Cpu is null) yield break;
        var rule = MatchRule(p.Cpu, c);
        if (rule is null) yield break; // CPU not affected by any rule -> nothing to show
        // The BIOS revision matters: an OS-loaded update does not fix the BIOS voltage behavior. Without it, the running
        // revision still proves a problem (an OS update only raises it, so the BIOS revision is not higher), but not a fix.
        var bios = p.Cpu.MicrocodeBios;
        // An older BIOS is a problem where the processor can take damage. Intel's fixes for the speed of Core Ultra 200S are a
        // note: all of them together changed games by about 3 % in either direction (Tom's Hardware, two boards).
        var older = rule.Critical ? FindingStatus.Problem : FindingStatus.Info;
        var status = bios is { } b ? b < rule.MinRevisionValue ? older : FindingStatus.Ok
            : p.Cpu.MicrocodeCurrent is { } current && current < rule.MinRevisionValue ? older
            : FindingStatus.Unknown;
        yield return new Finding
        {
            Id = rule.Id,
            Kind = FindingKind.Advisor,
            Status = status,
            Critical = rule.Critical && status == FindingStatus.Problem,
            Impact = rule.Critical ? null : 1,
            // The critical rule is about a processor that can become unstable, the other one about speed.
            Effects = rule.Critical ? [Effect.Stability] : [Effect.Fps],
            Facts =
            [
                new("fact.cpu", p.Cpu.Name),
                new("fact.microcodeBios", bios is null ? "@unknown" : $"0x{bios:X}"),
                new("fact.microcodeCurrent", p.Cpu.MicrocodeCurrent is { } cur ? $"0x{cur:X}" : "@unknown"),
                new("fact.microcodeRequired", $"≥ {rule.MinRevision}"),
                new("fact.bios", FactValues.Bios(p.Firmware)),
            ],
            Params = new Dictionary<string, string>
            {
                ["min"] = rule.MinRevision,
                ["board"] = p.Firmware?.Board ?? "",
            },
        };
    }
}

public enum X3dLayout { None, SingleCcd, MultiCcdAsymmetric, DualVCache }

/// <summary>
/// X3D topology: asymmetric L3 sizes (largest ≥ 2 × smallest) = one CCD with V-Cache. Only for processors named X3D:
/// mobile chips with Zen 5 and Zen 5c clusters (Ryzen AI 300: 16 MB and 8 MB of L3) are asymmetric without V-Cache.
/// </summary>
public static class X3d
{
    public static X3dLayout Classify(CpuInfo cpu, CatalogData c)
    {
        if (cpu.Vendor != Vendor.Amd) return X3dLayout.None;
        if (c.Cpu.X3dSymmetricDualModels.Any(m => cpu.Name.Contains(m, StringComparison.OrdinalIgnoreCase))) return X3dLayout.DualVCache;
        var sizes = cpu.L3Domains.Select(d => d.SizeBytes).Where(s => s > 0).ToList();
        if (cpu.Name.Contains("X3D", StringComparison.OrdinalIgnoreCase) && sizes.Count >= 2 && sizes.Max() >= c.Cpu.X3dAsymmetryFactor * sizes.Min())
            return X3dLayout.MultiCcdAsymmetric;
        if (c.Cpu.X3dMultiCcdModels.Any(m => cpu.Name.Contains(m, StringComparison.OrdinalIgnoreCase))) return X3dLayout.MultiCcdAsymmetric;
        if (c.Cpu.X3dSingleCcdModels.Any(m => cpu.Name.Contains(m, StringComparison.OrdinalIgnoreCase))) return X3dLayout.SingleCcd;
        return X3dLayout.None;
    }
}

/// <summary>
/// F10: multi-CCD X3D: the AMD driver parks the cores of the chiplet without V-Cache while a game runs. What it needs for
/// that: core parking (a Balanced plan with CPMINCORES below 100 %: "The Core Parking algorithm is disabled if the value of
/// this setting is 100%", variant "parkingOff"), Windows' Game Mode, the Xbox Game Bar, which tells it that a game runs, and a
/// chipset package that knows these processors. A part that could not be read is shown as unknown and never a problem; a
/// missing package is F15's result. Not in a virtual machine: the guest's plan does not park the host's cores.
/// </summary>
/// <param name="registry">The session user's hive (Game Mode, Game Bar); null: both are unknown.</param>
public sealed class X3dCheck(Actions.IRegistryRoots? registry = null) : IPhysicalHardwareCheck
{
    public const string Id = "F10.x3d";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>The oldest versions AMD names for these processors.</summary>
    public static readonly Version MinGameBar = new(5, 823, 1271, 0), MinChipset = new(5, 2, 16, 347);

    private const string UserPackages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
    private const string GameBarPackage = "Microsoft.XboxGamingOverlay_";

    /// <summary>Windows' Game Mode, on unless the user turned it off; null when the user's settings could not be read.</summary>
    internal static bool? GameMode(Actions.IRegistryRoots? registry)
    {
        if (registry is null) return null;
        try
        {
            // The values the switch in Settings writes (and the tweak gpu.gameMode); a fresh Windows has neither.
            return new[] { "AutoGameModeEnabled", "AllowAutoGameMode" }
                .All(name => Actions.RegistryValue.Read(registry, Actions.Hive.User, @"Software\Microsoft\GameBar", name) is not { Existed: true, Data: "0" });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The version of the user's Xbox Game Bar: null without one; Read is false when the list of apps could not be read.</summary>
    internal static (bool Read, Version? Version) GameBar(Actions.IRegistryRoots? registry)
    {
        try
        {
            using var packages = registry?.Open(Actions.Hive.User, UserPackages, writable: false);
            // Every user has packages: an empty list is one that was not read.
            if (packages?.GetSubKeyNames() is not { Length: > 0 } names) return (false, null);
            // "Microsoft.XboxGamingOverlay_7.326.11042.0_x64__8wekyb3d8bbwe"
            return (true, names.Where(n => n.StartsWith(GameBarPackage, StringComparison.OrdinalIgnoreCase))
                .Select(n => Version.TryParse(n[GameBarPackage.Length..].Split('_')[0], out var v) ? v : null).Max());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            return (false, null);
        }
    }

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Cpu is null || X3d.Classify(p.Cpu, c) != X3dLayout.MultiCcdAsymmetric) yield break;
        // A plan whose type could not be read is not proof of a wrong plan.
        var planRead = p.Power is not null && p.Power.Personality != PowerPersonality.Unknown;
        var wrongPlan = planRead && p.Power!.Personality != PowerPersonality.Balanced;
        var parkingOff = planRead && !wrongPlan && p.Power!.CoreParkingMinCoresAc == 100;
        var gameMode = GameMode(registry);
        var (gameBarRead, gameBar) = GameBar(registry);
        var gameBarBad = gameBarRead && (gameBar is null || gameBar < MinGameBar);
        var programs = p.Extras?.Programs.Where(x => !x.SystemComponent).ToList() ?? [];
        var package = programs.FirstOrDefault(x => AmdChipsetCheck.IsChipsetPackage(x.Name));
        var chipsetOld = Version.TryParse(package?.Version, out var chipset) && chipset < MinChipset;

        // One summary per result: the power plan first, it switches the mechanism off altogether. The steps name them all.
        var variant = wrongPlan ? "plan" : parkingOff ? "parkingOff" : gameBarBad ? "gameBar" : gameMode == false ? "gameMode" : chipsetOld ? "chipset" : null;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = variant is not null ? FindingStatus.Problem : planRead ? FindingStatus.Ok : FindingStatus.Unknown,
            Variant = variant,
            Impact = 4,
            Effects = [Effect.Fps, Effect.Lows],
            Facts =
            [
                new("fact.cpu", p.Cpu.Name),
                new("fact.l3Domains", string.Join(" + ", p.Cpu.L3Domains.Select(d => $"{d.SizeBytes >> 20} MB"))),
                new("fact.powerPlan", p.Power?.ActiveSchemeName ?? "@unknown"),
                new("fact.coreParkingMinCores", p.Power?.CoreParkingMinCoresAc is { } cores ? $"{cores} %" : "@unknown"),
                new("fact.gameMode", gameMode switch { true => "@on", false => "@off", null => "@unknown" }),
                new("fact.gameBar", !gameBarRead ? "@unknown" : gameBar?.ToString() ?? "@notFound"),
                new("fact.chipsetPackage", programs.Count == 0 ? "@unknown" : package is null ? "@notFound" : package.Version is { Length: > 0 } v ? v : package.Name),
            ],
            Params = new Dictionary<string, string>
            {
                ["planWrong"] = wrongPlan ? "yes" : "",
                ["parkingOff"] = parkingOff ? "yes" : "",
                ["gameModeOff"] = gameMode == false ? "yes" : "",
                ["gameBarBad"] = gameBarBad ? "yes" : "",
                ["chipsetOld"] = chipsetOld ? "yes" : "",
                ["chipsetMissing"] = programs.Count > 0 && package is null ? "yes" : "",
            },
        };
    }
}

/// <summary>F6: turbo disabled by the power plan (max processor state &lt; 100 % or boost mode off).</summary>
public sealed class TurboDisabledCheck : IFindingCheck
{
    public const string Id = "F6.turbo";

    /// <summary>Set when the plan also limits the processor state, which no change of this app does.</summary>
    public const string Capped = "capped";

    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Power is null || p.Power.MaxProcessorStateAc is null)
        {
            yield return new Finding { Id = Id, Kind = FindingKind.Finding, Status = FindingStatus.Unknown, Impact = 3, Effects = [Effect.Fps] };
            yield break;
        }
        var maxState = p.Power.MaxProcessorStateAc.Value;
        var boostOff = p.Power.BoostModeAc == 0;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = maxState < 100 || boostOff ? FindingStatus.Problem : FindingStatus.Ok,
            // An estimate: we found no published test of games without turbo.
            Impact = 3,
            Effects = [Effect.Fps, Effect.Lows],
            Facts =
            [
                new("fact.powerPlan", p.Power.ActiveSchemeName),
                new("fact.maxProcessorState", $"{maxState} %"),
                new("fact.boostMode", p.Power.BoostModeAc switch { 0 => "@off", null => "@unknown", var v => $"@boost{v}" }),
            ],
            Params = new Dictionary<string, string> { [Capped] = maxState < 100 ? "yes" : "" },
        };
    }
}

/// <summary>F9: Power saver plan on a desktop.</summary>
public sealed class PowerSaverCheck : IFindingCheck
{
    public const string Id = "F9.powerSaver";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.IsLaptop) yield break;
        if (p.Power is null)
        {
            if (p.ProbeFailed("Power")) yield return Finding.NotRead(Id);
            yield break;
        }
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = p.Power.Personality == PowerPersonality.PowerSaver ? FindingStatus.Problem
                : p.Power.Personality == PowerPersonality.Unknown ? FindingStatus.Unknown : FindingStatus.Ok,
            Impact = 2,
            Effects = [Effect.Fps, Effect.Lows],
            Facts =
            [
                new("fact.powerPlan", p.Power.ActiveSchemeName),
                new("fact.powerPersonality", $"@personality{p.Power.Personality}"),
            ],
        };
    }
}

/// <summary>F19: Energy Saver on while plugged in (exists on desktops since 24H2).</summary>
public sealed class EnergySaverCheck : IFindingCheck
{
    public const string Id = "F19.energySaver";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Power is null)
        {
            if (p.ProbeFailed("Power")) yield return Finding.NotRead(Id);
            yield break;
        }
        // On battery, Energy Saver is expected behavior; only report it on laptops known to be on AC power.
        if (p.IsLaptop && p.Power.OnAc != true) yield break;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = p.Power.EnergySaverOn ? FindingStatus.Problem : FindingStatus.Ok,
            Impact = 3,
            Effects = [Effect.Fps],
            Facts =
            [
                new("fact.energySaver", p.Power.EnergySaverOn ? "@on" : "@off"),
                new("fact.acPower", p.Power.OnAc switch { true => "@yes", false => "@no", null => "@unknown" }),
            ],
        };
    }
}
