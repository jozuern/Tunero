using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Logging;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Findings.Checks;

/// <summary>What <see cref="LeftoverCheck"/> reads besides the registry and the boot options.</summary>
public sealed record LeftoverReads
{
    public IServiceManager? Services { get; init; }
    public IPowerManager? Power { get; init; }

    /// <summary>The text of the hosts file; null when it cannot be read.</summary>
    public Func<string?> HostsFile { get; init; } = () => null;

    /// <summary>
    /// The question whether a change of this app that is not undone wrote what an action writes. Asked for once per check,
    /// because the answer reads every backup file.
    /// </summary>
    public Func<Func<TweakAction, bool>> OwnChanges { get; init; } = () => _ => false;

    /// <summary>The adapters and the backups every change goes through.</summary>
    public static LeftoverReads From(TweakEngine engine) => new()
    {
        Services = engine.Context.Services,
        Power = engine.Context.Power,
        HostsFile = ReadHosts,
        OwnChanges = () => engine.OwnTargets(LeftoverFixes.IsId),
    };

    private static string? ReadHosts()
    {
        var file = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
        return File.Exists(file) ? File.ReadAllText(file) : "";
    }
}

/// <summary>"Set back to Windows default" for a group of leftovers: one change with backup and undo.</summary>
public static class LeftoverFixes
{
    public const string Doc = "fix.leftovers";
    public const string BootDoc = "fix.leftoverBoot";
    private const string Prefix = "fix.leftovers.";

    public static IReadOnlyList<string> DocIds => [Doc, BootDoc];

    public static bool IsId(string tweakId) => tweakId.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>
    /// The change for the leftovers of <paramref name="group"/> this app may set back; null when there is none. One id per
    /// group, so what was set back earlier keeps its first originals when another tool's value is found later.
    /// </summary>
    public static TweakDefinition? For(LeftoverGroup group, IEnumerable<LeftoverEntry> found)
    {
        var entries = found.Where(e => e.Repair == LeftoverRepair.Action).ToList();
        if (entries.Count == 0) return null;
        var boot = group == LeftoverGroup.Boot;
        return new TweakDefinition
        {
            Id = Prefix + group.ToString().ToLowerInvariant(),
            Docs = boot ? BootDoc : Doc,
            Category = "Fixes",
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = [Effect.None] },
            Risk = boot ? Risk.Expert : Risk.Moderate,
            // Boot options: not tried on a real Windows yet, like the catalog tweak for one of them.
            Preview = boot,
            Restart = entries.Any(e => e.Restart),
            Hidden = true,
            Actions = [.. entries.SelectMany(e => e.Reset()).DistinctBy(a => a.TargetKey)],
            Fixes = [LeftoverCheck.Id],
            Sources = [.. entries.Select(e => e.WindowsDefault.Source).Distinct(StringComparer.Ordinal)],
        };
    }
}

/// <summary>
/// F21: values other tweak tools and scripts left behind (Catalog/Data/leftovers.json), one result per group with every
/// value found, its Windows default and what it does. A value this app wrote is never one, and what another antivirus
/// program or firewall covers is not either. On a PC an organization manages the values are listed without a fix: they are
/// probably its own.
/// </summary>
/// <param name="bcd">BCD elements of {current} with their values (the app passes a reader only when elevated); null = unknown.</param>
public sealed class LeftoverCheck(IRegistryRoots? registry = null, Func<IReadOnlyDictionary<string, string>?>? bcd = null, LeftoverReads? reads = null) : IFindingCheck
{
    public const string Id = "F21.leftovers";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>A leftover that was found and the value it has.</summary>
    /// <param name="Value">As a fact shows it: a value, or a label key.</param>
    private sealed record Hit(LeftoverEntry Entry, string Value);

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        var unread = false;
        // A place that cannot be read never hides what the others show.
        T? Try<T>(string what, Func<T?> read) where T : class
        {
            try
            {
                return read();
            }
            catch (Exception ex)
            {
                Log.Warn("findings", $"leftovers: {what} not read: {ex.Message}");
                return null;
            }
        }
        var boot = bcd is null ? null : Try("boot options", bcd);
        var hosts = reads is null ? null : Try("hosts file", reads.HostsFile);
        var own = (reads is null ? null : Try("backups", reads.OwnChanges)) ?? (_ => false);
        var hits = new List<Hit>();
        foreach (var e in c.Leftovers.Entries)
        {
            if (IsCovered(e, p.Extras?.Protection)) continue;
            string? value;
            try
            {
                if (!CanRead(e, boot, hosts))
                {
                    unread = true;
                    continue;
                }
                value = Find(e, boot, hosts);
            }
            catch (Exception ex)
            {
                Log.Warn("findings", $"leftovers: {e.Id} not read: {ex.Message}");
                unread = true;
                continue;
            }
            if (value is not null && !e.Reset().Any(own)) hits.Add(new Hit(e, value));
        }

        if (hits.Count == 0)
        {
            yield return new Finding
            {
                Id = Id,
                Kind = FindingKind.Protection,
                Status = unread ? FindingStatus.Unknown : FindingStatus.Ok,
                Facts = [new("fact.leftoverValue", unread ? "@unknown" : "@none")],
            };
            yield break;
        }
        var managed = p.Managed?.IsManaged == true;
        foreach (var group in hits.GroupBy(h => h.Entry.Group).OrderBy(g => g.Key)) yield return Result(group.Key, [.. group], managed);
    }

    private static Finding Result(LeftoverGroup group, IReadOnlyList<Hit> hits, bool managed)
    {
        var problem = !managed && (group == LeftoverGroup.Security || hits.Any(h => h.Entry.Security));
        var fix = managed ? null : LeftoverFixes.For(group, hits.Select(h => h.Entry));
        var variant = group.ToString().ToLowerInvariant();
        return new Finding
        {
            Id = Id,
            InstanceKey = variant,
            Subject = "@leftoverGroup." + variant,
            Kind = FindingKind.Protection,
            Status = problem ? FindingStatus.Problem : FindingStatus.Info,
            Variant = variant,
            Facts = [.. hits.Select(h => new Fact(LeftoverCatalog.LabelKey(h.Entry.Id),
                Labels.Compose("leftoverFound", h.Entry.Name, h.Value, DefaultText(h.Entry), "@" + LeftoverCatalog.LabelKey(h.Entry.Id))))],
            Fix = fix,
            // Only what clearly turns protection or updates off goes back without being asked for: with one value among
            // them that can be the user's own decision, the user decides about all of them.
            RecommendsFix = problem && fix is not null && group == LeftoverGroup.Security && !hits.Any(h => h.Entry.CanBeChoice),
            Contents = string.Join(",", hits.Select(h => h.Entry.Id).Order(StringComparer.Ordinal)),
            Params = new Dictionary<string, string>
            {
                ["managed"] = managed ? "yes" : "",
                ["protected"] = !managed && hits.Any(h => h.Entry.Repair == LeftoverRepair.Protected) ? "yes" : "",
                ["hosts"] = !managed && hits.Any(h => h.Entry.Hosts is not null) ? "yes" : "",
                ["defender"] = !managed && hits.Any(h => h.Entry.CoveredBy == LeftoverCover.Antivirus) ? "yes" : "",
                ["choice"] = hits.Any(h => h.Entry.CanBeChoice) ? "yes" : "",
                ["testSigning"] = hits.Any(h => h.Entry.Boot == "testsigning") ? "yes" : "",
                ["fix"] = fix is null ? "" : "yes",
            },
        };
    }

    /// <summary>
    /// Another product does the job: Windows then turns its own protection off by itself. When Windows does not say what
    /// protects the PC, a stopped Defender service is no evidence either, but a policy that turns Defender off still is.
    /// </summary>
    private static bool IsCovered(LeftoverEntry e, ProtectionInfo? protection) => e.CoveredBy switch
    {
        LeftoverCover.Antivirus => protection?.OtherAntivirus is { } other ? other : e.Service is not null,
        LeftoverCover.Firewall => protection?.Health?.Firewall == ProviderHealth.Good,
        _ => false,
    };

    private bool CanRead(LeftoverEntry e, IReadOnlyDictionary<string, string>? boot, string? hosts) => e switch
    {
        { Registry: not null } => registry is not null,
        { Service: not null } => reads?.Services is not null,
        { Boot: not null } => boot is not null,
        { Power: not null } => reads?.Power is not null,
        _ => hosts is not null,
    };

    /// <summary>The value of the entry when it is a leftover, else null.</summary>
    private string? Find(LeftoverEntry e, IReadOnlyDictionary<string, string>? boot, string? hosts)
    {
        if (e.Registry is { } r)
        {
            if (Read(r.Path, r.Name) is not { } value || !e.Found.Matches(value)) return null;
            return e.Requires is { } also && !(Read(also.Path, also.Name) is { } second && also.Matches(second)) ? null : value;
        }
        if (e.Service is { } service)
            return reads!.Services!.GetStartType(service) is { } start && e.Found.Matches(start.ToString()) ? StartText(start) : null;
        if (e.Boot is { } element)
            return boot!.TryGetValue(element, out var set) && e.Found.Matches(BcdAction.Normalize(set)) ? BcdAction.Normalize(set) : null;
        if (e.Power is { } setting)
        {
            var power = reads!.Power!;
            var scheme = power.ActiveScheme();
            Guid group = new(setting.Subgroup), id = new(setting.Setting);
            uint?[] sides = [power.ReadAc(scheme, group, id), power.ReadDc(scheme, group, id)];
            return sides.FirstOrDefault(v => v is { } n && e.Found.Matches(n.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                ?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        var blocked = BlockedHosts(hosts!, e.Hosts ?? []);
        return blocked.Count == 0 ? null : string.Join(" ", blocked.Take(5));
    }

    private string? Read(string path, string name) => RegistryValue.Read(registry!, Hive.Machine, path, name) is { Existed: true, Data: { } data } ? data : null;

    /// <summary>The names of <paramref name="wanted"/>, or below them, that a line of the hosts file sends nowhere.</summary>
    internal static IReadOnlyList<string> BlockedHosts(string hostsFile, IReadOnlyCollection<string> wanted)
    {
        string[] nowhere = ["0.0.0.0", "127.0.0.1", "::", "::1"];
        var found = new List<string>();
        foreach (var line in hostsFile.Split('\n'))
        {
            var parts = line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !nowhere.Contains(parts[0])) continue;
            found.AddRange(parts.Skip(1).Where(host => wanted.Any(w => host.Equals(w, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + w, StringComparison.OrdinalIgnoreCase))));
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string StartText(ServiceStart start) => "@start" + start;

    private static string DefaultText(LeftoverEntry e) =>
        e.WindowsDefault.Delete ? e.Hosts is null ? "@leftoverNotSet" : "@leftoverNoLine"
        : e.Service is not null ? StartText(e.WindowsDefault.StartType)
        : e.WindowsDefault.Value.ValueKind == System.Text.Json.JsonValueKind.String ? e.WindowsDefault.Value.GetString()! : e.WindowsDefault.Value.GetRawText();
}
