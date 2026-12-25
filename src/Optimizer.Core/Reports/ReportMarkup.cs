using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Optimizer.Core.Reports;

/// <summary>
/// The little markup the explanation pages use inside a line (**bold**, `code`, a web address), turned into HTML, Markdown
/// or plain text. A value of this PC is never markup: its own signs are carried as private characters
/// (<see cref="Literal"/>), so a monitor called "**x**" or "&lt;script&gt;" stays what it is in every form.
/// </summary>
internal static partial class ReportMarkup
{
    private const string Signs = "*`<[\\";
    private const char Shift = '\uE000';

    /// <summary>A value of this PC for use inside a page's text: without control characters, its signs of markup marked.</summary>
    public static string Literal(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var c in value)
            if (Signs.Contains(c)) text.Append((char)(Shift + c));
            // Control characters, and the ones that turn the direction of the text around them.
            else if (!char.IsControl(c) && c is not (>= '\u202A' and <= '\u202E') and not (>= '\u2066' and <= '\u2069') && !IsMark(c)) text.Append(c);
        return text.ToString();
    }

    /// <summary>A text of Tunero's own catalog, which may use the marks; only a tag is none.</summary>
    public static string LiteralTags(string text) => text.Replace('<', (char)(Shift + '<'));

    private static bool IsMark(char c) => c >= Shift && c < Shift + 128;

    private static string Restore(string text, Func<char, string> show)
    {
        if (!text.Any(IsMark)) return text;
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
            if (IsMark(c)) result.Append(show((char)(c - Shift)));
            else result.Append(c);
        return result.ToString();
    }

    public static string Html(string text)
    {
        var html = WebUtility.HtmlEncode(text);
        html = Bold().Replace(html, "<strong>$1</strong>");
        html = Code().Replace(html, "<code>$1</code>");
        html = Address().Replace(html, m => $"<a href=\"{m.Value}\" rel=\"noopener noreferrer\">{m.Value}</a>");
        return Restore(html, c => WebUtility.HtmlEncode(c.ToString()));
    }

    /// <summary>The page's own marks stay; a value's signs get a backslash.</summary>
    public static string Markdown(string text) => Restore(text, c => c == '\\' ? "\\" : "\\" + c);

    public static string Plain(string text) => Restore(Code().Replace(Bold().Replace(text, "$1"), "$1"), c => c.ToString());

    /// <summary>Without the marks of the sources ("[1]"), which are not in a report.</summary>
    public static string WithoutSources(string text) => Sources().Replace(text, "");

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex Bold();

    [GeneratedRegex("`(.+?)`")]
    private static partial Regex Code();

    [GeneratedRegex(@"https://[^\s<>""']+[^\s<>""'.,;:)]")]
    private static partial Regex Address();

    [GeneratedRegex(@"[ ]?\[\d+\]")]
    private static partial Regex Sources();
}
