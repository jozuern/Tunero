using System.Globalization;
using System.Text.RegularExpressions;

namespace Optimizer.App.Services;

/// <summary>
/// Dates and times as Windows' regional settings write them, whatever the app's language: "12/25/2026" is the 25th for one
/// reader and no date at all for another, and 23:25 beside 11:25 PM looks like two clocks. Every date and time the window
/// shows goes through here; the names of days and months in a sentence follow the app's language (<see cref="VisitText"/>).
/// </summary>
internal static partial class DateText
{
    private static readonly string[] Written = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm"];

    /// <summary>Another one only for pictures (--region) and tests.</summary>
    internal static CultureInfo Region { get; set; } = Loc.Regional;

    /// <summary>"25.12.2026", "12/25/2026".</summary>
    public static string Date(DateTime local) => local.ToString("d", Region);

    /// <summary>"16:06", "4:06 PM".</summary>
    public static string Clock(DateTime local) => local.ToString("t", Region);

    /// <summary>"16:06:31", "4:06:31 PM".</summary>
    public static string ClockSeconds(DateTime local) => local.ToString("T", Region);

    /// <summary>"25.12.2026 16:06", "12/25/2026 4:06 PM".</summary>
    public static string DateAndClock(DateTime local) => local.ToString("g", Region);

    /// <summary>Not inside an address, a file name or a longer number.</summary>
    [GeneratedRegex(@"(?<![\w/\-.=%])\d{4}-\d{2}-\d{2}( \d{2}:\d{2})?(?![\w/\-])")]
    private static partial Regex Dates();

    /// <summary>
    /// The dates in a result's text. The checks write "2026-12-22 15:37" in every language, because a report has to be
    /// clear to whoever reads it; in the window it looked like a log file.
    /// </summary>
    public static string Regional(string text) => Dates().Replace(text, m =>
        DateTime.TryParseExact(m.Value, Written, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? m.Groups[1].Success ? DateAndClock(date) : Date(date)
            : m.Value);
}
