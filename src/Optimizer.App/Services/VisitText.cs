using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.History;
using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>One line of "Since your last visit", in the user's language.</summary>
/// <param name="FindingKey">The result the line is about (<see cref="FindingItemViewModel.KeyOf"/>): opened by the line, before a page.</param>
/// <param name="Page">The page that shows more, when no result does.</param>
/// <param name="IsWarning">Something got worse; the others are news.</param>
public sealed record VisitRow(string Text, string? FindingKey, Page? Page, bool IsWarning)
{
    public Wpf.Ui.Controls.SymbolRegular Icon => StatusIcons.Symbol(IsWarning ? "Problem" : "Info");
    public string BrushKey => IsWarning ? StatusIcons.BrushKey("Problem") : "TextFillColorSecondaryBrush";

    // What screen readers announce for this item in a list.
    public override string ToString() => Text;
}

/// <summary>What is different since a Windows update, counted: said as "since" the update, never as its work.</summary>
/// <param name="Settings">Changes of Tunero that are no longer in place.</param>
/// <param name="Apps">Removed apps that are installed again.</param>
/// <param name="Startup">New programs at sign-in.</param>
/// <param name="Kept">Changes of Tunero that are all still in place; 0: not checked, or some are not.</param>
internal sealed record UpdateReport(int Settings, int Apps, int Startup, int Kept)
{
    public bool HasChanges => Settings + Apps + Startup > 0;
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

    /// <summary>The first <see cref="MaxRows"/> lines, the most important first, and always the one about a Windows update: no other notice tells of it then.</summary>
    /// <param name="findings">The results of the current scan: the lines take their titles from them.</param>
    /// <param name="shown">False for a result the window does not show (ignored, or left out by the profile): no line points to it.</param>
    /// <param name="update">What is different since the Windows update among the lines; it comes first when something is.</param>
    public static IReadOnlyList<VisitRow> Rows(VisitComparison since, IReadOnlyList<Finding> findings, Func<Finding, bool> shown, UpdateReport? update = null)
    {
        var rows = since.Lines.OrderByDescending(l => l.Kind == VisitChange.Windows && update?.HasChanges == true)
            .Select(l => (l.Kind, Row: Row(l, l.Finding is { } key ? findings.FirstOrDefault(f => ResultEntry.KeyOf(f) == key) : null, shown, update)))
            .Where(r => r.Row is not null).ToList();
        while (rows.Count > MaxRows) rows.RemoveAt(rows.FindLastIndex(r => r.Kind != VisitChange.Windows));
        return rows.Select(r => r.Row!).ToList();
    }

    /// <summary>"Windows was updated from 26200.7171 to 26200.7309. Changed since then: settings 2, new startup entries 1."</summary>
    private static VisitRow UpdateRow(VisitLine l, UpdateReport update)
    {
        var t = Loc.Instance;
        var text = t.Format("Since_WindowsUpdated", l.From, l.To);
        var parts = new[] { (update.Settings, "Since_WindowsSettings"), (update.Apps, "Since_WindowsApps"), (update.Startup, "Since_WindowsStartup") }
            .Where(p => p.Item1 > 0).Select(p => t.Format(p.Item2, p.Item1)).ToList();
        if (parts.Count > 0) text += " " + t.Format("Since_WindowsChanged", string.Join(", ", parts));
        else if (update.Kept > 0) text += " " + t.Format("Since_WindowsKept", update.Kept);
        return new VisitRow(text, null, update.Settings > 0 ? Page.Changes : update.Apps > 0 ? Page.Debloat : update.Startup > 0 ? Page.Startup
            : update.Kept > 0 ? Page.Changes : Page.Hardware, update.Settings > 0);
    }

    /// <summary>A newer build; Windows can be set back too, which is no update.</summary>
    private static bool IsUpdate(VisitLine l) => Version.TryParse(l.From, out var from) && Version.TryParse(l.To, out var to) && to > from;

    private static VisitRow? Row(VisitLine l, Finding? finding, Func<Finding, bool> shown, UpdateReport? update)
    {
        if (l.Kind == VisitChange.Windows && update is not null && IsUpdate(l)) return UpdateRow(l, update);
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
            VisitChange.NewStartup => (t.Format(l.Names.Count == 1 ? "Since_NewStartupOne" : "Since_NewStartup", List([.. l.Names.Select(ViewModels.StartupRow.TaskTitle)], ", ")), Page.Startup),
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
        var clock = DateText.Clock(time);
        return DaysAgo(time, now) switch
        {
            0 => Loc.Instance.Format("When_TodayAt", clock),
            1 => Loc.Instance.Format("When_YesterdayAt", clock),
            _ => Loc.Instance.Format("When_DayAt", InWords(time, now), clock),
        };
    }

    /// <summary>"today", "yesterday", "on December 3".</summary>
    public static string Day(DateTime time, DateTime now) => DaysAgo(time, now) switch
    {
        0 => Loc.Instance["When_Today"],
        1 => Loc.Instance["When_Yesterday"],
        _ => Loc.Instance.Format("When_Day", InWords(time, now)),
    };

    /// <summary>"December 3", "3. Dezember": the day alone, for a sentence or a heading of its own.</summary>
    public static string Date(DateTime time, DateTime now) => InWords(time, now);

    private static int DaysAgo(DateTime time, DateTime now) => (now.Date - time.Date).Days;

    /// <summary>The day in words, with the year only when it is another one.</summary>
    private static string InWords(DateTime time, DateTime now)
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
