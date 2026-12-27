using System.Globalization;
using System.Text;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>Values as PowerShell writes them, for the steps of a script (<see cref="ScriptStep"/>).</summary>
internal static class TweakScript
{
    /// <summary>The type and the value; null for one PowerShell cannot write.</summary>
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
