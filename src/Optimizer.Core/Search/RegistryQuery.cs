using System.Text.RegularExpressions;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Search;

/// <summary>A registry value a tweak writes (Name "" for the default value), or the key it removes (Name null).</summary>
public sealed record RegistryTarget(Hive Hive, string Path, string? Name);

/// <summary>
/// A registry location pasted into the search, as guides and other tools write it: with or without the hive, as a path to
/// a value or a key, in square brackets from a .reg file, or a whole command line that names the value after /v.
/// </summary>
internal sealed partial class RegistryQuery
{
    /// <summary>What a hit scores: the value itself, its key, and another value of the same key (only among the closest results).</summary>
    public const int Value = 300, Key = 200, SameKey = 1;

    /// <summary>Null: the text does not say which one, and any counts.</summary>
    private readonly Hive? _hive;
    private readonly string[] _path;
    private readonly string? _name;

    private RegistryQuery(Hive? hive, string[] path, string? name) => (_hive, _path, _name) = (hive, path, name);

    /// <summary>
    /// Null for a text that is no registry location: one without a backslash, and a path that names neither a hive nor starts
    /// with one of the first keys (a file, a folder, a task of Task Scheduler).
    /// </summary>
    public static RegistryQuery? Parse(string query)
    {
        if (!query.Contains('\\', StringComparison.Ordinal)) return null;
        var root = Root().Match(query);
        // Without a hive the whole text is the path. After it, a quote or a bracket ends the path, and so does the first switch.
        var text = root.Success ? root.Groups["path"].Value : query.Trim().Trim('"', '\'', '[', ']');
        text = Switch().Split(text)[0].Trim().Trim('\\');
        text = ControlSet().Replace(text, @"SYSTEM\CurrentControlSet\");
        if (text.Length == 0 || !root.Success && !FirstKey().IsMatch(text)) return null;
        string? name = null;
        if (ValueName().Match(query) is { Success: true } v) name = v.Groups["quoted"].Success ? v.Groups["quoted"].Value : v.Groups["plain"].Value;
        Hive? hive = root.Groups["hive"].Value.ToUpperInvariant() switch
        {
            "HKEY_CURRENT_USER" or "HKCU" => Hive.User,
            "HKEY_LOCAL_MACHINE" or "HKLM" => Hive.Machine,
            // None named, or an account below HKEY_USERS: the signed-in one, the sign-in screen (.DEFAULT) or another.
            _ => null,
        };
        return new RegistryQuery(hive, text.Split('\\'), name);
    }

    /// <summary>The name to look for when no tweak writes the location: its value name, else the last part of the path.</summary>
    public string Word => _name is { Length: > 0 } ? _name : _path[^1];

    public int Score(IReadOnlyList<RegistryTarget> targets)
    {
        var best = 0;
        foreach (var target in targets)
        {
            if (_hive is { } hive && hive != target.Hive) continue;
            var key = target.Path.Split('\\');
            if (IsKey(key, _path)) best = Math.Max(best, _name is null ? Key : SameName(_name, target.Name) ? Value : SameKey);
            // The last part can be a value name as well as a key.
            else if (_name is null && target.Name is not null && IsKey(key, _path.AsSpan(0, _path.Length - 1)))
                best = Math.Max(best, SameName(_path[^1], target.Name) ? Value : SameKey);
        }
        return best;
    }

    private static bool SameName(string pasted, string? name) => string.Equals(pasted, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>A part in braces of the catalog's path stands for any one part: {nic} is the id of a network adapter.</summary>
    private static bool IsKey(string[] key, ReadOnlySpan<string> path)
    {
        if (key.Length != path.Length) return false;
        for (var i = 0; i < key.Length; i++)
            if (!string.Equals(key[i], path[i], StringComparison.OrdinalIgnoreCase) && key[i] is not ['{', .., '}']) return false;
        return true;
    }

    [GeneratedRegex(@"\b(?<hive>HKEY_LOCAL_MACHINE|HKEY_CURRENT_USER|HKLM|HKCU|(?:HKEY_USERS|HKU):?\\[^\\]+):?\\(?<path>[^""'\]\r\n]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Root();

    /// <summary>
    /// A path that starts below the hive, as some guides write it, or names one that no tweak writes to (HKEY_CLASSES_ROOT).
    /// </summary>
    [GeneratedRegex(@"^(?:(?:Computer\\)?HK\w+:?|SYSTEM|SOFTWARE|HARDWARE|SAM|SECURITY|Control Panel|Keyboard Layout|Environment|Console|AppEvents|Volatile Environment)(?:\\|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstKey();

    /// <summary>The start of a command's switches: a path may hold a slash, but not after a space.</summary>
    [GeneratedRegex(@"\s+/\w+(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex Switch();

    [GeneratedRegex(@"\s/v\s+(?:""(?<quoted>[^""]*)""|(?<plain>\S+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ValueName();

    [GeneratedRegex(@"^SYSTEM\\ControlSet\d+\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlSet();
}
