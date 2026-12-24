using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Catalog;

/// <summary>
/// What a leftover of another tweak tool does to the PC, one result each (F21). Boot options are a group of their own,
/// because setting them back is an Expert change.
/// </summary>
public enum LeftoverGroup { Security, Breaks, Useless, Boot }

/// <summary>Who can set a leftover back: this app, nobody but Windows itself, or the user by hand.</summary>
public enum LeftoverRepair { Action, Protected, Advice }

/// <summary>Another product that does the job, so the setting is no leftover while it runs.</summary>
public enum LeftoverCover { Antivirus, Firewall }

/// <summary>Settings other tweak tools and scripts leave behind (Catalog/Data/leftovers.json), for the check F21.</summary>
public sealed class LeftoverCatalog
{
    public List<LeftoverEntry> Entries { get; init; } = [];

    /// <summary>Label key of an entry's title ("Windows Update service turned off"), and value label of what it does.</summary>
    public static string LabelKey(string id) => "leftover." + id;

    /// <summary>The texts of the entries as labels, so facts name them by key like every other fact.</summary>
    internal IEnumerable<(string Lang, string Key, string Text)> Labels() =>
        Entries.SelectMany(e => e.Title.Select(t => (t.Key, LabelKey(e.Id), t.Value)).Concat(e.Effect.Select(t => (t.Key, "value." + LabelKey(e.Id), t.Value))));
}

/// <summary>One value another tool sets. Exactly one of the places is given; what each property means stands in the file.</summary>
public sealed class LeftoverEntry
{
    public required string Id { get; init; }
    public required LeftoverGroup Group { get; init; }

    /// <summary>For boot options: it turns a protection off, which makes the result a problem and not a note.</summary>
    public bool Security { get; init; }

    public LeftoverValue? Registry { get; init; }
    public string? Service { get; init; }
    public string? Boot { get; init; }
    public LeftoverPowerSetting? Power { get; init; }

    /// <summary>Host names of Microsoft that no line of the hosts file may block.</summary>
    public List<string>? Hosts { get; init; }

    public LeftoverMatch Found { get; init; } = new();
    public LeftoverRequirement? Requires { get; init; }

    /// <summary>Values that belong to this one and are removed with it.</summary>
    public List<LeftoverValue> Also { get; init; } = [];

    public required LeftoverDefault WindowsDefault { get; init; }
    public LeftoverCover? CoveredBy { get; init; }
    public LeftoverRepair Repair { get; init; }
    public bool CanBeChoice { get; init; }
    public bool Restart { get; init; }

    /// <summary>The entry of notincluded.json that says why Tunero does not offer the same tweak.</summary>
    public string? NotIncluded { get; init; }

    public Dictionary<string, string> Title { get; init; } = [];
    public Dictionary<string, string> Effect { get; init; } = [];
    public List<string> Sources { get; init; } = [];

    /// <summary>What the value is called where it is stored ("NoAutoUpdate", "wuauserv", "testsigning").</summary>
    public string Name => Registry?.Name ?? Service ?? Boot ?? (Power is not null ? "IDLEDISABLE" : "hosts");

    /// <summary>
    /// The actions that set it back to the Windows default, on the adapters every other change uses; empty for the hosts
    /// file. <see cref="Repair"/> says whether they may be offered.
    /// </summary>
    public IReadOnlyList<TweakAction> Reset()
    {
        TweakAction? main = this switch
        {
            { Registry: { } r } => new RegistryAction { Path = r.Path, Name = r.Name, Kind = r.Type, Value = WindowsDefault.Delete ? default : WindowsDefault.Value, Delete = WindowsDefault.Delete },
            { Service: { } s } => new ServiceAction { Name = s, StartType = WindowsDefault.StartType },
            { Boot: { } b } => new BcdAction { Element = b, Delete = WindowsDefault.Delete, Value = WindowsDefault.Delete ? null : WindowsDefault.Value.GetString() },
            { Power: { } p } => new PowerSettingAction { Subgroup = p.Subgroup, Setting = p.Setting, Ac = WindowsDefault.Value.GetUInt32(), Dc = WindowsDefault.Value.GetUInt32() },
            _ => null,
        };
        return main is null ? [] : [main, .. Also.Select(a => new RegistryAction { Path = a.Path, Name = a.Name, Kind = a.Type, Delete = true })];
    }
}

/// <summary>A value under HKLM.</summary>
public sealed class LeftoverValue
{
    public required string Path { get; init; }
    public required string Name { get; init; }
    public string Type { get; init; } = "dword";
}

public sealed class LeftoverPowerSetting
{
    public required string Subgroup { get; init; }
    public required string Setting { get; init; }
}

public class LeftoverMatch
{
    /// <summary>The values that count, as numbers or text (compared without case).</summary>
    [JsonPropertyName("equals")]
    public List<JsonElement> AnyOf { get; init; } = [];

    /// <summary>Every other value counts, when one is set.</summary>
    public JsonElement? NotEquals { get; init; }

    public bool Matches(string value) =>
        NotEquals is { } other ? !Same(other, value) : AnyOf.Any(e => Same(e, value));

    private static bool Same(JsonElement expected, string value) =>
        string.Equals(expected.ValueKind == JsonValueKind.String ? expected.GetString() : expected.GetRawText(), value, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A second registry value (HKLM) without which the first one does nothing.</summary>
public sealed class LeftoverRequirement : LeftoverMatch
{
    public required string Path { get; init; }
    public required string Name { get; init; }
}

/// <summary>What Windows ships: no value at all, or this one, and the page that says so.</summary>
public sealed class LeftoverDefault
{
    public bool Delete { get; init; }
    public JsonElement Value { get; init; }
    public string Source { get; init; } = "";

    /// <summary>For a service.</summary>
    public ServiceStart StartType => Enum.Parse<ServiceStart>(Value.GetString() ?? "", ignoreCase: true);
}
