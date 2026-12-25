using System.Text;
using System.Text.RegularExpressions;
using Optimizer.Core.Platform;
using Optimizer.Core.Reports;

namespace Optimizer.Core.Logging;

/// <summary>
/// Error reports without telemetry: an unexpected error is written to the data folder, and the app offers to open a
/// GitHub bug report filled in with the app version, the Windows build and the error. Nothing leaves the PC unless the
/// user submits that report on GitHub. The text becomes public there, so it is cleaned like the problem report: of an error
/// message no path, no name and no address, of the stack trace only the methods and their lines (<see cref="ReportCleaner"/>).
/// </summary>
public static partial class CrashReport
{
    /// <summary>The last report not offered yet (admin-only data folder when elevated).</summary>
    public static string FilePath => Path.Combine(DataPaths.Root, "last-error.txt");

    /// <summary>GitHub accepts long issue links, but browsers and proxies cut them; the error text is shortened to this.</summary>
    public const int MaxReportChars = 3500;

    public static string Describe(Exception error, string appVersion, string windowsBuild, DateTimeOffset at) =>
        Describe(error, appVersion, windowsBuild, at, new ReportCleaner(ReportCleaner.NamesOfThisPc(null)));

    internal static string Describe(Exception error, string appVersion, string windowsBuild, DateTimeOffset at, ReportCleaner cleaner)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{Heading(appVersion)}{windowsBuild}, {at:yyyy-MM-dd HH:mm:ss zzz}");
        for (var e = error; e is not null; e = e.InnerException)
        {
            sb.AppendLine($"{e.GetType().FullName}: {cleaner.CleanError(e.Message)}");
            foreach (var line in SharedLog.Frames(e.StackTrace ?? "")) sb.AppendLine($"    {cleaner.Clean(line)}");
        }
        return sb.ToString();
    }

    /// <summary>What a report starts with.</summary>
    private static string Heading(string appVersion) => $"Tunero {appVersion}, Windows ";

    /// <summary>
    /// For the history, which stays on the PC and keeps the rest of an error: removes profile paths, account SIDs, the account
    /// name and the computer name. The names are replaced only as whole words, so an account called "Tim" leaves
    /// "TimeoutException" readable.
    /// </summary>
    public static string Sanitize(string text, string? userName, string? machineName)
    {
        text = ProfilePath().Replace(text, "%USERPROFILE%");
        text = AccountSid().Replace(text, "<sid>");
        if (userName is { Length: >= 3 }) text = WholeWord(userName).Replace(text, "<user>");
        if (machineName is { Length: >= 3 }) text = WholeWord(machineName).Replace(text, "<pc>");
        return text;
    }

    /// <summary>The name, ignoring case, with no letter, digit or underscore right before or after it.</summary>
    private static Regex WholeWord(string name) =>
        new(@"(?<![\p{L}\p{N}_])" + Regex.Escape(name) + @"(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // S-1-5-21: local and domain accounts; S-1-12-1: Microsoft Entra accounts.
    [GeneratedRegex(@"S-1-(?:5-21|12-1)(-\d+){3,4}")]
    private static partial Regex AccountSid();

    /// <summary>Writes the report for the next start; never throws (it runs while the app fails).</summary>
    public static void Save(string report)
    {
        try
        {
            Directory.CreateDirectory(DataPaths.Root);
            File.WriteAllText(FilePath, report, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("crash", $"error report not saved: {ex.Message}");
        }
    }

    /// <summary>
    /// The saved report, removed so it is offered once; null when there is none. One that another version left is only removed:
    /// 1.x took fewer names and paths out of it than the privacy document promises now.
    /// </summary>
    public static string? Take(string appVersion) => Take(FilePath, appVersion);

    internal static string? Take(string file, string appVersion)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var text = File.ReadAllText(file);
            File.Delete(file);
            return text.StartsWith(Heading(appVersion), StringComparison.Ordinal) ? text : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("crash", $"error report not read: {ex.Message}");
            return null;
        }
    }

    /// <summary>The bug report form of the repository, filled in (field ids of .github/ISSUE_TEMPLATE/bug_report.yml).</summary>
    public static string IssueUrl(string repository, string appVersion, string windowsBuild, string what, string report)
    {
        if (report.Length > MaxReportChars) report = report[..MaxReportChars] + "\n(shortened)";
        return $"https://github.com/{repository}/issues/new?template=bug_report.yml&labels=bug,crash" +
               $"&version={Uri.EscapeDataString(appVersion)}&windows={Uri.EscapeDataString(windowsBuild)}" +
               $"&what={Uri.EscapeDataString(what)}&log={Uri.EscapeDataString(report)}";
    }

    [GeneratedRegex(@"[A-Za-z]:\\Users\\[^\\\r\n""]+", RegexOptions.IgnoreCase)]
    private static partial Regex ProfilePath();
}
