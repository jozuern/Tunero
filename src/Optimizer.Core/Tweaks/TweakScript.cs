using System.Globalization;
using System.Text;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>What <see cref="TweakEngine.ScriptValues"/> found: the values to apply, and the ones that undo it (null when they are not known).</summary>
public sealed record TweakScripts(IReadOnlyList<ScriptValue> Apply, IReadOnlyList<ScriptValue>? Undo);

/// <summary>
/// "Copy as PowerShell": the registry values of a tweak as a script for another PC. Only for tweaks that write nothing but
/// registry values, and only types PowerShell can write: a script that leaves a part out would look complete. It makes no
/// backup and checks nothing, which its comments say. Several tweaks in one script: <see cref="ScriptSet"/>.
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
            if (v.PowerShell() is not { } lines) return null;
            foreach (var line in lines) text.Append(line).Append("\r\n");
        }
        return text.ToString();
    }

    internal static (string Kind, string Data)? Literal(StoredValue value)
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
