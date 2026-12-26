using System.Globalization;
using System.Text;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>The parts of a .reg file, as regedit itself writes them (ScriptSetTests compares each type with an export).</summary>
internal static class RegFile
{
    public const string Header = "Windows Registry Editor Version 5.00";

    /// <summary>"[key]"; with a minus in front of the path the key is deleted. Null for a path that would end the line.</summary>
    public static string? Key(string path) => path.Any(char.IsControl) ? null : $"[{path.TrimEnd('\\')}]";

    /// <summary>"name" in quotation marks, @ for the key's default value.</summary>
    public static string? Name(string name) => name.Length == 0 ? "@" : Text(name);

    private static string? Text(string text) => text.Any(char.IsControl) ? null : $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    /// <summary>The data of a value that is written; null for a text with a line break, which has no place in a line.</summary>
    public static string? Data(StoredValue value)
    {
        var data = value.Data ?? "";
        switch (value.Kind)
        {
            case "dword" when uint.TryParse(data, NumberStyles.None, CultureInfo.InvariantCulture, out var d):
                return $"dword:{d:x8}";
            case "qword" when ulong.TryParse(data, NumberStyles.None, CultureInfo.InvariantCulture, out var q):
                return Hex("(b)", BitConverter.GetBytes(q));
            case "string":
                return Text(data);
            case "expandString" when !data.Contains('\0'):
                return Hex("(2)", Encoding.Unicode.GetBytes(data + "\0"));
            case "multiString" when !data.Contains('\0'):
                return Hex("(7)", Encoding.Unicode.GetBytes(data.Length == 0 ? "\0" : string.Concat(data.Split('\n').Select(line => line + "\0")) + "\0"));
            case "binary" when IsHex(data):
                return Hex("", Convert.FromHexString(data));
            case "none" when IsHex(data):
                return Hex("(0)", Convert.FromHexString(data));
            default:
                return null;
        }
    }

    private static bool IsHex(string data) => data.Length % 2 == 0 && data.All(char.IsAsciiHexDigit);

    private static string Hex(string type, byte[] bytes) => $"hex{type}:{string.Join(",", bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)))}";
}
