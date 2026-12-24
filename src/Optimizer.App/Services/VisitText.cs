using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.History;
using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>One line of "Since your last visit", in the user's language.</summary>
/// <param name="FindingKey">The result the line is about (<see cref="FindingItemViewModel.KeyOf"/>): opened by the line, before a page.</param>
/// <param name="Page">The page that shows more, when no result does.</param>
/// <param name="IsWarning">Something got worse; the others are news.</param>
internal sealed record VisitRow(string Text, string? FindingKey, Page? Page, bool IsWarning)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Text;
}

/// <summary>
/// The words for what the app remembers: the lines of "Since your last visit" (<see cref="VisitComparison"/>), when a scan
/// was, what the sign-in task did, and why an ignored result is back.
/// </summary>
internal static class VisitText
{
    /// <summary>More than this many lines are a list to work through, not news.</summary>
    public const int MaxRows = 6;

    /// <summary>How many names (sign-in programs, changes) a sentence holds before it says "and 3 more".</summary>
    private const int MaxNames = 4;

    public static string Title(DateTimeOffset last, DateTimeOffset now) => Loc.Instance.Format("Since_Title", When(last.LocalDateTime, now.LocalDateTime));

    /// <summary>The first <see cref="MaxRows"/> lines, the most important first.</summary>
    /// <param name="findings">The results of the current scan: the lines take their titles from them.</param>
    /// <param name="shown">False for a result the window does not show (ignored, or left out by the profile): no line points to it.</param>
    public static IReadOnlyList<VisitRow> Rows(VisitComparison since, IReadOnlyList<Finding> findings, Func<Finding, bool> shown) =>
        since.Lines.Select(l => Row(l, l.Finding is { } key ? findings.FirstOrDefault(f => ResultEntry.KeyOf(f) == key) : null, shown)).OfType<VisitRow>().Take(MaxRows).ToList();

    private static VisitRow? Row(VisitLine l, Finding? finding, Func<Finding, bool> shown)
    {
        var t = Loc.Instance;
        // A fact is worth its line even when the result it belongs to is hidden; it then opens a page.
        var visible = finding is not null && shown(finding) ? finding : null;
        var title = visible is null ? null : new FindingItemViewModel(visible, t.Language).Title;
        (string? Text, Page Page) line = l.Kind switch
        {
            VisitChange.BiosAndMemory => (t.Format("Since_BiosAndMemory", l.From, l.To, l.FromValue, l.ToValue), Page.Hardware),
            VisitChange.MemorySlower => (t.Format("Since_MemorySlower", l.FromValue, l.ToValue), Page.Hardware),
            VisitChange.NewProblem => (Of("Since_NewProblem"), Page.Overview),
            VisitChange.Worse => (Of("Since_Worse"), Page.Overview),
            VisitChange.DisplaySlower => (t.Format("Since_DisplaySlower", l.Name, l.FromValue, l.ToValue), Page.Hardware),
            VisitChange.LessMemory => (t.Format("Since_LessMemory", l.FromValue, l.ToValue), Page.Hardware),
            VisitChange.Solved => (Of("Since_Solved"), Page.Overview),
            VisitChange.LessFreeSpace => (t.Format("Since_LessFreeSpace", l.Name?.TrimEnd('\\'), ByteSize.Format((l.FromValue - l.ToValue) ?? 0), ByteSize.Format(l.ToValue ?? 0)), Page.Storage),
            VisitChange.NewStartup => (t.Format(l.Names.Count == 1 ? "Since_NewStartupOne" : "Since_NewStartup", List(l.Names, ", ")), Page.Startup),
            VisitChange.NewDisplay => (l.ToValue is null ? t.Format("Since_NewDisplay", l.Name, l.FromValue) : t.Format("Since_NewDisplayBelow", l.Name, l.FromValue, l.ToValue), Page.Hardware),
            VisitChange.GraphicsDriver => (t.Format("Since_GraphicsDriver", l.Name, l.From, l.To), Page.Hardware),
            VisitChange.Bios => (t.Format("Since_Bios", l.From, l.To), Page.Hardware),
            VisitChange.NewCheck => (Of("Since_NewCheck"), Page.Overview),
            VisitChange.Windows => (t.Format("Since_Windows", l.From, l.To), Page.Hardware),
            _ => (null, Page.Overview),
        };
        if (line.Text is null) return null;
        var warning = l.Kind is VisitChange.BiosAndMemory or VisitChange.MemorySlower or VisitChange.NewProblem or VisitChange.Worse or VisitChange.DisplaySlower
            or VisitChange.LessMemory or VisitChange.NewCheck;
        return new VisitRow(line.Text, visible is null ? null : FindingItemViewModel.KeyOf(visible), visible is null ? line.Page : null, warning);

        // A line that only names a result says nothing without it.
        string? Of(string key) => title is null ? null : t.Format(key, title);
    }

    /// <summary>What the re-apply task did since the window was last open.</summary>
    /// <param name="title">The title of a change.</param>
    public static string Reapplied(ReapplyNotice notice, DateTimeOffset now, Func<ReapplyRecord, string> title)
    {
        var t = Loc.Instance;
        var day = Day(notice.At.LocalDateTime, now.LocalDateTime);
        string Names(IReadOnlyList<ReapplyRecord> records) => List(records.Select(title).ToList(), "; ");
        if (notice.Applied.Count == 0) return t.Format("Reapplied_OnlyFailed", notice.Windows, day, Names(notice.Failed));
        var text = notice.Applied.Count == 1
            ? t.Format("Reapplied_One", notice.Windows, day, Names(notice.Applied))
            : t.Format("Reapplied_Many", notice.Windows, notice.Applied.Count, day, Names(notice.Applied));
        return notice.Failed.Count == 0 ? text : $"{text} {t.Format("Reapplied_AlsoFailed", Names(notice.Failed))}";
    }

    /// <param name="ignored">When it was ignored; null when that is not known.</param>
    public static string ShownAgain(DateTimeOffset? ignored, DateTimeOffset now) => ignored is { } at
        ? Loc.Instance.Format("Findings_ShownAgain", Day(at.LocalDateTime, now.LocalDateTime))
        : Loc.Instance["Findings_ShownAgainUndated"];

    /// <summary><see cref="When"/> or <see cref="Day"/> at the start of a line.</summary>
    public static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..];

    /// <summary>"today at 16:06", "yesterday at 09:12", "on December 3 at 16:06".</summary>
    public static string When(DateTime time, DateTime now)
    {
        var clock = time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return DaysAgo(time, now) switch
        {
            0 => Loc.Instance.Format("When_TodayAt", clock),
            1 => Loc.Instance.Format("When_YesterdayAt", clock),
            _ => Loc.Instance.Format("When_DayAt", DateText(time, now), clock),
        };
    }

    /// <summary>"today", "yesterday", "on December 3".</summary>
    public static string Day(DateTime time, DateTime now) => DaysAgo(time, now) switch
    {
        0 => Loc.Instance["When_Today"],
        1 => Loc.Instance["When_Yesterday"],
        _ => Loc.Instance.Format("When_Day", DateText(time, now)),
    };

    /// <summary>"December 3", "3. Dezember": the day alone, for a sentence or a heading of its own.</summary>
    public static string Date(DateTime time, DateTime now) => DateText(time, now);

    private static int DaysAgo(DateTime time, DateTime now) => (now.Date - time.Date).Days;

    /// <summary>The day in words, with the year only when it is another one.</summary>
    private static string DateText(DateTime time, DateTime now)
    {
        var german = Loc.Instance.Language == "de";
        var format = (german, time.Year == now.Year) switch
        {
            (true, true) => "d. MMMM",
            (true, false) => "d. MMMM yyyy",
            (false, true) => "MMMM d",
            (false, false) => "MMMM d, yyyy",
        };
        return time.ToString(format, System.Globalization.CultureInfo.GetCultureInfo(Loc.Instance.Language));
    }

    private static string List(IReadOnlyList<string> names, string separator) =>
        string.Join(separator, names.Take(MaxNames)) + (names.Count > MaxNames ? " " + Loc.Instance.Format("Drift_More", names.Count - MaxNames) : "");
}
