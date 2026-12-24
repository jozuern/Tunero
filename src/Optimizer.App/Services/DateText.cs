using System.Globalization;
using System.Text.RegularExpressions;

namespace Optimizer.App.Services;

/// <summary>
/// The dates in a result's text, in the format Windows uses for this user. The checks write "2026-12-22 15:37" in every
/// language, because a report has to be clear to whoever reads it; in the window it looked like a log file.
/// </summary>
internal static partial class DateText
{
    private static readonly string[] Written = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm"];

    /// <summary>Not inside an address, a file name or a longer number.</summary>
    [GeneratedRegex(@"(?<![\w/\-.=%])\d{4}-\d{2}-\d{2}( \d{2}:\d{2})?(?![\w/\-])")]
    private static partial Regex Dates();

    public static string Regional(string text) => Dates().Replace(text, m =>
        DateTime.TryParseExact(m.Value, Written, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString(m.Groups[1].Success ? "g" : "d", CultureInfo.CurrentCulture)
            : m.Value);
}
