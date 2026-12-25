using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Stability;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>A line of a day: what happened, or what changed on the PC (<paramref name="IsChange"/>: context, no fault).</summary>
/// <param name="Note">"Close in time to an unexpected shutdown."; null for every other line.</param>
public sealed record TimelineRow(string Title, string? Detail, string When, SymbolRegular Icon, string BrushKey, bool IsChange, string? Note = null)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => string.Join(". ", new[] { Title, When, Note, Detail }.Where(s => !string.IsNullOrEmpty(s)).Select(s => s!.TrimEnd('.')));
}

/// <summary>A day with at least one line, the newest line first.</summary>
public sealed record TimelineDay(string Date, IReadOnlyList<TimelineRow> Rows)
{
    public override string ToString() => Date;
}

/// <summary>The words for the last 30 days (<see cref="StabilityTimeline"/>): kinds from labels.json, stop codes from the catalog.</summary>
internal static class TimelineText
{
    /// <summary>How many names a line about several changes holds before it says "and 3 more".</summary>
    private const int MaxNames = 4;

    /// <param name="changeTitle">The title of one of Tunero's changes by its id; null for one it no longer knows.</param>
    public static IReadOnlyList<TimelineDay> Days(StabilityTimeline timeline, Func<string, string?> changeTitle, DateTime today) =>
        timeline.Days.Select(d => new TimelineDay(DayTitle(d.Date, today),
        [
            .. d.Entries.Where(e => !e.IsChange).Select(Fault),
            // What changed that day is context: one line per kind, or a day with a new Windows would hide its faults.
            .. d.Entries.Where(e => e.IsChange).GroupBy(e => e.Kind).OrderBy(g => g.Key).Select(g => Changes(g.Key, g.ToList(), changeTitle)),
        ])).ToList();

    /// <summary>"7 faults in the last 30 days", "No faults since December 22".</summary>
    public static string Summary(StabilityTimeline timeline, DateTime now)
    {
        var faults = Faults(timeline).Sum(k => k.Count);
        var span = ShortLog(timeline, now) is { } since
            ? Loc.Instance.Format("Health_SpanSince", VisitText.Date(since, now))
            : Loc.Instance.Format("Health_SpanDays", StabilityReader.Days);
        return Loc.Instance.Format(faults switch { 0 => "Health_FaultsNone", 1 => "Health_FaultsOne", _ => "Health_Faults" }, span, faults);
    }

    /// <summary>"Program crashed: 5, Unexpected shutdown: 2"; null without a fault.</summary>
    public static string? Counts(StabilityTimeline timeline) =>
        Faults(timeline) is { Count: > 0 } kinds ? string.Join(", ", kinds.Select(k => $"{Kind(k.Kind)}: {k.Count}")) : null;

    /// <summary>What the list cannot know: logs that begin late, logs that could not be read. Null when it has everything.</summary>
    public static string? Limits(StabilityTimeline timeline, StabilityData? data, DateTime now)
    {
        var l = Loc.Instance;
        var parts = new List<string>();
        if (timeline.Unread.Count > 0) parts.Add(l.Format("Health_LogUnread", string.Join(", ", timeline.Unread.Select(Kind))));
        if (ShortLog(timeline, now) is not null) parts.Add(l["Health_LogShort"]);
        if (data?.ProgramLogFrom is { } programs) parts.Add(l.Format("Health_LogPrograms", VisitText.Date(programs.ToLocalTime(), now)));
        // A list that was cut at its newest entries: the days before are not empty, they are not known.
        foreach (var (kind, from) in new[]
                 {
                     (StabilityKind.UnexpectedShutdown, data?.ShutdownsFrom), (StabilityKind.HardwareError, data?.HardwareErrorsFrom),
                     (StabilityKind.GraphicsReset, data?.GraphicsEventsFrom), (StabilityKind.ProgramCrash, data?.ProgramFaultsFrom),
                 })
            if (from is { } start) parts.Add(l.Format("Health_LogFull", Kind(kind), VisitText.Date(start.ToLocalTime(), now)));
        return parts.Count > 0 ? string.Join(" ", parts) : null;
    }

    /// <summary>When the log begins, when that is less than the 30 days ago (a new Windows, or a small log).</summary>
    private static DateTime? ShortLog(StabilityTimeline timeline, DateTime now) =>
        timeline.Since?.ToLocalTime() is { } since && (now - since).TotalDays < StabilityReader.Days - 1 ? since : null;

    private static List<(StabilityKind Kind, int Count)> Faults(StabilityTimeline timeline) =>
        timeline.Days.SelectMany(d => d.Entries).Where(e => !e.IsChange).GroupBy(e => e.Kind).Select(g => (Kind: g.Key, Count: g.Sum(e => e.Count)))
            .OrderByDescending(k => k.Count).ThenBy(k => k.Kind).ToList();

    private static string Kind(StabilityKind kind) => Labels.Current.Get(Loc.Instance.Language, new StabilityEntry(default, kind, null, null, 1).LabelKey);

    /// <summary>"Today", "Yesterday", "Friday, December 18".</summary>
    private static string DayTitle(DateTime day, DateTime today)
    {
        var l = Loc.Instance;
        return (today.Date - day.Date).Days switch
        {
            0 => l["Health_Today"],
            1 => l["Health_Yesterday"],
            _ => $"{day.ToString("dddd", System.Globalization.CultureInfo.GetCultureInfo(l.Language))}, {VisitText.Date(day, today)}",
        };
    }

    private static TimelineRow Fault(StabilityEntry e)
    {
        var l = Loc.Instance;
        var clock = Clock(e.Time);
        var stop = e.Kind == StabilityKind.StopError && e.Code is { } code ? CatalogData.Current.StopCodes.Find(Convert.ToUInt32(code, 16)) : null;
        var subject = e.Kind switch
        {
            StabilityKind.StopError => stop?.Name ?? e.Code,
            // Windows' number of the disk at that time: it can belong to another disk today, so no name.
            StabilityKind.DriveError when e.Subject is { } number => $"{Labels.Current.Get(l.Language, "fact.disk")} {number}",
            _ => e.Subject,
        };
        var detail = e.Kind switch
        {
            StabilityKind.StopError => stop?.TextIn(l.Language),
            StabilityKind.HardwareError => HardwarePartText(e.Code),
            StabilityKind.DriveError => e.Code is { } kind ? l[$"Health_Drive{kind}"] : null,
            _ => null,
        };
        var severe = e.Kind is StabilityKind.UnexpectedShutdown or StabilityKind.StopError or StabilityKind.HardwareError or StabilityKind.DriveError or StabilityKind.FileSystemError;
        return new TimelineRow(subject is null ? Kind(e.Kind) : $"{Kind(e.Kind)}: {subject}", detail,
            e.Count > 1 ? l.Format("Health_TimesLast", e.Count, clock) : clock,
            severe ? SymbolRegular.ErrorCircle20 : SymbolRegular.Warning20, severe ? "SystemFillColorCriticalBrush" : "SystemFillColorCautionBrush", IsChange: false,
            e.CloseToShutdown ? l["Health_CloseToShutdown"] : null);
    }

    private static string? HardwarePartText(string? part) => part switch
    {
        nameof(HardwarePart.PciExpress) => "PCI Express",
        nameof(HardwarePart.Processor) or nameof(HardwarePart.Memory) or nameof(HardwarePart.Other) => Labels.Current.Get(Loc.Instance.Language, $"value.part{part}"),
        _ => null,
    };

    private static TimelineRow Changes(StabilityKind kind, IReadOnlyList<StabilityEntry> entries, Func<string, string?> changeTitle)
    {
        var l = Loc.Instance;
        var own = kind is StabilityKind.TuneroChange or StabilityKind.TuneroUndo;
        var names = entries.Select(e => own ? changeTitle(e.Subject!) ?? e.Subject! : Name(e)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var icon = kind switch
        {
            StabilityKind.WindowsUpdate => SymbolRegular.ArrowSync20,
            StabilityKind.DriverInstall => SymbolRegular.DeveloperBoard20,
            StabilityKind.TuneroUndo => SymbolRegular.ArrowUndo20,
            _ => SymbolRegular.Wrench20,
        };
        var last = Clock(entries.Max(e => e.Time));
        return names is [var one]
            ? new TimelineRow($"{Kind(kind)}: {one}", null, last, icon, "TextFillColorSecondaryBrush", IsChange: true)
            : new TimelineRow(l.Format($"Health_Many{kind}", names.Count), Names(names), l.Format("Health_LastAt", last), icon, "TextFillColorSecondaryBrush", IsChange: true);
    }

    /// <summary>An update's title names its KB number itself; a driver gets its version.</summary>
    private static string Name(StabilityEntry e) =>
        e.Code is { Length: > 0 } code && e.Subject?.Contains(code, StringComparison.OrdinalIgnoreCase) != true ? $"{e.Subject} ({code})" : e.Subject ?? "";

    private static string Names(IReadOnlyList<string> names) =>
        string.Join("; ", names.Take(MaxNames)) + (names.Count > MaxNames ? " " + Loc.Instance.Format("Drift_More", names.Count - MaxNames) : "");

    private static string Clock(DateTime utc) => DateText.Clock(utc.ToLocalTime());
}
