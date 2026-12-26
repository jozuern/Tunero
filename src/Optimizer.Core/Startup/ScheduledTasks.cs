using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Startup;

/// <summary>Windows' own scheduled tasks that are never turned off here, and why (Catalog/Data/protected-tasks.json).</summary>
public sealed class ProtectedTaskCatalog
{
    public List<TaskGroup> Groups { get; init; } = [];

    /// <summary>The group that protects the task; null when none does.</summary>
    public TaskGroup? Find(string? path) => path is null ? null : Groups.FirstOrDefault(g => g.Has(path));
}

public sealed class TaskGroup : IBilingual
{
    public string Id { get; init; } = "";
    public string En { get; init; } = "";
    public string De { get; init; } = "";

    /// <summary>Paths of tasks; one that ends with a backslash is a folder with everything in it.</summary>
    public List<string> Tasks { get; init; } = [];

    public List<string> Sources { get; init; } = [];

    public bool Has(string path) => Tasks.Any(t => t.EndsWith('\\') ? path.StartsWith(t, StringComparison.OrdinalIgnoreCase) : path.Equals(t, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A scheduled task as a list shows it: what it runs, when, whose it is and whether it can be switched.</summary>
public sealed record TaskRow(ScheduledTaskInfo Task, IReadOnlyList<StartupScanner.TaskAction> Actions)
{
    /// <summary>Every task of this PC, by path. What a task runs is looked up in the registry for a COM handler: for a background thread.</summary>
    public static IReadOnlyList<TaskRow> List(ITaskScheduler tasks, StartupScanner scanner) =>
        tasks.List().Select(t => new TaskRow(t, scanner.TaskActions(t))).OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();

    public string Path => Task.Path;

    /// <summary>The path's last part.</summary>
    public string Name => Path[(Path.LastIndexOf('\\') + 1)..];

    /// <summary>Where it is, without its name ("\Microsoft\Windows\Defrag\").</summary>
    public string Folder => Path[..(Path.LastIndexOf('\\') + 1)];

    /// <summary>What it runs first, with arguments, or the DLL of its COM handler; null when neither is known.</summary>
    public string? Runs => Actions.Count > 0 ? Actions[0].Command : null;

    /// <summary>The signature of what it runs, null until it was checked.</summary>
    public SignatureInfo? Signature { get; init; }

    /// <summary>One of Windows' own, by its folder, which only administrators can write to.</summary>
    public bool IsWindows => StartupScanner.IsWindowsTask(Path);

    /// <summary>Whose it is: who signed its program, else the author its registration names.</summary>
    public string? Vendor => Signature?.Publisher ?? Task.Author;

    /// <summary>Why it stays on; null when it can be switched.</summary>
    public TaskGroup? Protection => CatalogData.Current.ProtectedTasks.Find(Path);

    /// <param name="allowRisky">Expert mode is on: Windows' own tasks that are not protected can be turned off too.</param>
    public bool CanSwitch(bool allowRisky) => Change(!Task.Enabled) is { } change && (allowRisky || change.EffectiveRisk != Risk.Expert);

    /// <summary>The change that turns it on or off, the same one as on every page (<see cref="StartupTweaks.Set"/>); null when it is not switched here.</summary>
    public TweakDefinition? Change(bool enabled) => StartupTweaks.Set(StartupScanner.TaskEntry(Task, Actions.Count > 0 ? Actions[0] : null), enabled);

    /// <summary>When it runs, in words: "At sign-in; every day at 03:00".</summary>
    /// <param name="region">How dates and times are written; the language's own way without it.</param>
    public string TriggerText(string lang, CultureInfo? region = null) => TaskTrigger.Text(Task.Triggers, lang, region);
}

/// <summary>What starts a scheduled task (Task Scheduler's trigger types; Maintenance is Windows' automatic maintenance, SystemChange a notice inside Windows).</summary>
public enum TaskTriggerKind { Startup, SignIn, Once, Daily, Weekly, Monthly, Idle, EventLog, Session, Registration, SystemChange, Maintenance, Unknown }

/// <summary>One trigger of a task.</summary>
/// <param name="At">The time of day, or the moment for one that runs once.</param>
/// <param name="Interval">Days or weeks between two runs (1: every one).</param>
/// <param name="Repeat">It runs again and again after each start, this far apart.</param>
/// <param name="Days">The days of a weekly one.</param>
public sealed record TaskTrigger(TaskTriggerKind Kind, DateTime? At = null, int Interval = 1, TimeSpan? Repeat = null, IReadOnlyList<DayOfWeek>? Days = null, bool Enabled = true)
{
    /// <summary>The triggers in a task's XML. Only what the words need is read; a part that is missing or odd leaves the plain kind.</summary>
    internal static IReadOnlyList<TaskTrigger> Read(XElement task)
    {
        var ns = task.Name.Namespace;
        var list = task.Element(ns + "Triggers")?.Elements().Select(e => Read(e, ns)).ToList() ?? [];
        if (task.Element(ns + "Settings")?.Element(ns + "MaintenanceSettings") is not null) list.Add(new TaskTrigger(TaskTriggerKind.Maintenance));
        return list;
    }

    private static TaskTrigger Read(XElement e, XNamespace ns)
    {
        var enabled = !string.Equals(e.Element(ns + "Enabled")?.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase);
        DateTime? at = DateTimeOffset.TryParse(e.Element(ns + "StartBoundary")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var start) ? start.LocalDateTime : null;
        var trigger = new TaskTrigger(TaskTriggerKind.Unknown, Repeat: Duration(e.Element(ns + "Repetition")?.Element(ns + "Interval")?.Value), Enabled: enabled);
        switch (e.Name.LocalName)
        {
            case "BootTrigger": return trigger with { Kind = TaskTriggerKind.Startup };
            case "LogonTrigger": return trigger with { Kind = TaskTriggerKind.SignIn };
            case "TimeTrigger": return trigger with { Kind = TaskTriggerKind.Once, At = at };
            case "IdleTrigger": return trigger with { Kind = TaskTriggerKind.Idle };
            case "EventTrigger": return trigger with { Kind = TaskTriggerKind.EventLog };
            case "SessionStateChangeTrigger": return trigger with { Kind = TaskTriggerKind.Session };
            case "RegistrationTrigger": return trigger with { Kind = TaskTriggerKind.Registration };
            case "WnfStateChangeTrigger": return trigger with { Kind = TaskTriggerKind.SystemChange };
            case "CalendarTrigger":
                trigger = trigger with { At = at };
                if (e.Element(ns + "ScheduleByDay") is { } daily) return trigger with { Kind = TaskTriggerKind.Daily, Interval = Number(daily.Element(ns + "DaysInterval")) };
                if (e.Element(ns + "ScheduleByWeek") is { } weekly)
                    return trigger with
                    {
                        Kind = TaskTriggerKind.Weekly, Interval = Number(weekly.Element(ns + "WeeksInterval")),
                        Days = weekly.Element(ns + "DaysOfWeek")?.Elements().Select(d => Enum.TryParse<DayOfWeek>(d.Name.LocalName, out var day) ? day : (DayOfWeek?)null).OfType<DayOfWeek>().ToList(),
                    };
                return e.Element(ns + "ScheduleByMonth") is not null || e.Element(ns + "ScheduleByMonthDayOfWeek") is not null ? trigger with { Kind = TaskTriggerKind.Monthly } : trigger;
            default: return trigger;
        }
    }

    private static int Number(XElement? e) => int.TryParse(e?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 1;

    private static TimeSpan? Duration(string? value)
    {
        try
        {
            return string.IsNullOrWhiteSpace(value) ? null : XmlConvert.ToTimeSpan(value.Trim());
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>The triggers that are on, each once: "At sign-in; every day at 03:00". Without any: only another program or a person starts it.</summary>
    public static string Text(IReadOnlyList<TaskTrigger> triggers, string lang, CultureInfo? region = null)
    {
        var texts = triggers.Where(t => t.Enabled).Select(t => t.Text(lang, region)).Distinct(StringComparer.Ordinal).ToList();
        if (texts.Count == 0) return Labels.Current.Get(lang, triggers.Count == 0 ? "trigger.none" : "trigger.allOff");
        return string.Join("; ", texts.Select((t, i) => i == 0 ? t : char.ToLower(t[0], CultureInfo.GetCultureInfo(lang)) + t[1..]));
    }

    public string Text(string lang, CultureInfo? region = null)
    {
        // The names of the days follow the language, dates and times the region.
        var culture = CultureInfo.GetCultureInfo(lang == "de" ? "de-DE" : "en-US");
        region ??= culture;
        string Label(string key, params string[] args) => Labels.Current.Render(lang, TargetText.Of("trigger." + key, args));
        string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
        // "every 6 hours"; the largest unit that divides it.
        string Every(TimeSpan t) =>
            t.TotalDays >= 1 && t.TotalDays == Math.Floor(t.TotalDays) ? t.TotalDays == 1 ? Label("everyDay") : Label("everyDays", Number((int)t.TotalDays))
            : t.TotalHours >= 1 && t.TotalHours == Math.Floor(t.TotalHours) ? t.TotalHours == 1 ? Label("everyHour") : Label("everyHours", Number((int)t.TotalHours))
            : t.TotalMinutes <= 1 ? Label("everyMinute") : Label("everyMinutes", Number((int)Math.Round(t.TotalMinutes)));
        string Time(string text) => At is { } at ? Label("at", text, at.ToString("t", region)) : text;
        var days = Days is { Count: > 0 and < 7 } ? string.Join(", ", Days.OrderBy(d => ((int)d + 6) % 7).Select(culture.DateTimeFormat.GetDayName)) : null;

        // One that runs once and then again and again: only the interval says something.
        if (Kind == TaskTriggerKind.Once && Repeat is { } every) return Every(every);
        var text = Kind switch
        {
            TaskTriggerKind.Startup => Label("startup"),
            TaskTriggerKind.SignIn => Label("signIn"),
            TaskTriggerKind.Once => At is { } at ? Label("once", at.ToString("d", region), at.ToString("t", region)) : Label("unknown"),
            TaskTriggerKind.Daily => Time(Interval == 1 ? Label("everyDay") : Label("everyDays", Number(Interval))),
            TaskTriggerKind.Weekly => Time((Interval, days) switch
            {
                (1, null) => Label("everyDay"),
                (1, _) => Label("everyWeek", days),
                (_, null) => Label("everyWeeksAll", Number(Interval)),
                _ => Label("everyWeeks", Number(Interval), days),
            }),
            TaskTriggerKind.Monthly => Time(Label("everyMonth")),
            TaskTriggerKind.Idle => Label("idle"),
            TaskTriggerKind.EventLog => Label("eventLog"),
            TaskTriggerKind.Session => Label("session"),
            TaskTriggerKind.Registration => Label("registration"),
            TaskTriggerKind.SystemChange => Label("systemChange"),
            TaskTriggerKind.Maintenance => Label("maintenance"),
            _ => Label("unknown"),
        };
        return Repeat is { } again ? Label("then", text, char.ToLower(Every(again)[0], culture) + Every(again)[1..]) : text;
    }
}
