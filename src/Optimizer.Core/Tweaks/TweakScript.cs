using System.Globalization;
using System.Text;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>One registry value a script writes; a missing <paramref name="Value"/> is deleted.</summary>
/// <param name="RemoveKeyUpTo">
/// Deleting the value also removes the empty keys from its path up to this one: for settings where the key itself counts.
/// </param>
public sealed record ScriptValue(Hive Hive, string Path, string Name, StoredValue Value, string? RemoveKeyUpTo = null);

/// <summary>What <see cref="TweakEngine.ScriptValues"/> found: the values to apply, and the ones that undo it (null when they are not known).</summary>
public sealed record TweakScripts(IReadOnlyList<ScriptValue> Apply, IReadOnlyList<ScriptValue>? Undo);

/// <summary>
/// "Copy as PowerShell": the registry values of a tweak as a script for another PC. Only for tweaks that write nothing but
/// registry values, and only types PowerShell can write: a script that leaves a part out would look complete. It makes no
/// backup and checks nothing, which its comments say.
/// </summary>
public static class TweakScript
{
    /// <summary>The tweak writes only registry values, of this PC or of the user who runs the script.</summary>
    public static bool Offers(TweakDefinition t) =>
        t.Actions.Count > 0 && t.Actions.All(a => a is RegistryAction { Hive: Hive.Machine or Hive.User });

    /// <summary>The script, each comment on a line of its own at the top; null when a value cannot be written this way.</summary>
    public static string? Write(IReadOnlyList<ScriptValue> values, IEnumerable<string> comments)
    {
        if (values.Count == 0) return null;
        var text = new StringBuilder();
        if (values.Any(v => v.Hive == Hive.Machine)) text.Append("#Requires -RunAsAdministrator\r\n");
        foreach (var comment in comments) text.Append("# ").Append(comment.ReplaceLineEndings(" ")).Append("\r\n");
        text.Append("\r\n");
        foreach (var v in values)
        {
            if (v.Hive is not (Hive.Machine or Hive.User)) return null;
            if (v.Value.Existed)
            {
                if (Literal(v.Value) is not (var kind, var data)) return null;
                if (Quote($@"{Root(v.Hive)}\{v.Path}") is not { } key || Quote(v.Name) is not { } name) return null;
                text.Append(CultureInfo.InvariantCulture, $"[Microsoft.Win32.Registry]::SetValue({key}, {name}, {data}, '{kind}')\r\n");
            }
            else
            {
                if (Quote(v.Path) is not { } path || Quote(v.Name) is not { } name) return null;
                text.Append(CultureInfo.InvariantCulture, $"$key = {RootKey(v.Hive)}.OpenSubKey({path}, $true)\r\n");
                text.Append(CultureInfo.InvariantCulture, $"if ($key) {{ $key.DeleteValue({name}, $false); $key.Close() }}\r\n");
                foreach (var empty in KeysUpTo(v.Path, v.RemoveKeyUpTo))
                {
                    if (Quote(empty) is not { } sub) return null;
                    text.Append(CultureInfo.InvariantCulture, $"$key = {RootKey(v.Hive)}.OpenSubKey({sub})\r\n");
                    text.Append("if ($key) { $empty = $key.ValueCount -eq 0 -and $key.SubKeyCount -eq 0; $key.Close(); ");
                    text.Append(CultureInfo.InvariantCulture, $"if ($empty) {{ {RootKey(v.Hive)}.DeleteSubKey({sub}, $false) }} }}\r\n");
                }
            }
        }
        return text.ToString();
    }

    private static string Root(Hive hive) => hive == Hive.Machine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";

    private static string RootKey(Hive hive) => $"[Microsoft.Win32.Registry]::{(hive == Hive.Machine ? "LocalMachine" : "CurrentUser")}";

    /// <summary>The path and its parents up to <paramref name="top"/>, the deepest first; none when it is not one of them.</summary>
    private static List<string> KeysUpTo(string path, string? top)
    {
        var keys = new List<string>();
        if (top is null) return keys;
        for (var key = path.TrimEnd('\\'); key.Length > 0; key = key[..Math.Max(key.LastIndexOf('\\'), 0)])
        {
            keys.Add(key);
            if (key.Equals(top.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return keys;
        }
        return [];
    }

    private static (string Kind, string Data)? Literal(StoredValue value)
    {
        var data = value.Data ?? "";
        switch (value.Kind)
        {
            case "dword" when uint.TryParse(data, NumberStyles.None, CultureInfo.InvariantCulture, out var d):
                return ("DWord", $"[int]({unchecked((int)d).ToString(CultureInfo.InvariantCulture)})");
            case "qword" when ulong.TryParse(data, NumberStyles.None, CultureInfo.InvariantCulture, out var q):
                return ("QWord", $"[long]({unchecked((long)q).ToString(CultureInfo.InvariantCulture)})");
            case "string" when Quote(data) is { } s:
                return ("String", s);
            case "expandString" when Quote(data) is { } s:
                return ("ExpandString", s);
            case "multiString":
                var parts = data.Length == 0 ? [] : data.Split('\n').Select(Quote).ToList();
                return parts.Contains(null) ? null : ("MultiString", $"([string[]]@({string.Join(", ", parts)}))");
            case "binary" when data.Length % 2 == 0 && data.All(char.IsAsciiHexDigit):
                return ("Binary", $"([byte[]]@({string.Join(", ", data.Chunk(2).Select(b => $"0x{new string(b)}"))}))");
            default:
                return null;
        }
    }

    /// <summary>
    /// A single-quoted PowerShell string, in which nothing is expanded. PowerShell ends it at the typographic single quotes
    /// too, so each of them is doubled as well. Null for text with control characters.
    /// </summary>
    internal static string? Quote(string text)
    {
        if (text.Any(char.IsControl)) return null;
        var quoted = new StringBuilder("'");
        foreach (var c in text)
        {
            quoted.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') quoted.Append(c);
        }
        return quoted.Append('\'').ToString();
    }
}
