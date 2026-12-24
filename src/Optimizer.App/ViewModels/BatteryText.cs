using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.History;
using Optimizer.Core.Profiles;
using Optimizer.Core.Stability;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The battery of a laptop in words: what it holds, how that changed, what this laptop uses on battery and how it sleeps.
/// Every number comes from the battery's driver or from Windows' own log; where there are too few of them the line says
/// so instead of showing a number.
/// </summary>
internal static class BatteryText
{
    /// <summary>With fewer times in two weeks "3 of 4" says nothing about the laptop.</summary>
    private const int LeastWakes = 5;

    /// <summary>Above this a panel runs faster than the 60 Hz every one can do.</summary>
    private const double HighRefresh = 61;

    /// <param name="usage">The battery profile: its settings are the ones a comparison before and after is made for.</param>
    /// <param name="changeTitle">The title of one of Tunero's changes by its id; null for one it no longer knows.</param>
    public static IReadOnlyList<SummaryItem> Rows(HardwareProfile p, IReadOnlyList<HistoryRecord> history, UsageProfile? usage, Func<string, string?> changeTitle, DateTime now)
    {
        if (!p.IsLaptop) return [];
        List<SummaryItem?> rows = [Capacity(p.Battery, history, now)];
        if (p.Extras?.PowerHistory is { } log)
        {
            rows.Add(Use(log.Use(), log, now));
            rows.Add(Comparison(log.Compare(p.Extras.OwnChanges, usage, now.ToUniversalTime()), changeTitle, now));
            rows.Add(Wakes(log.Wakes(now.ToUniversalTime())));
            rows.Add(Loss(log.Loss()));
        }
        rows.Add(Timeouts(p.Power?.OnBattery));
        // Windows reports the mode and the refresh rate that are in use now: on mains they say nothing about the battery.
        if (p.Power?.OnAc == false)
        {
            rows.Add(Mode(p.Extras?.PowerOverlay));
            rows.Add(Panel(p.Displays));
        }
        return rows.OfType<SummaryItem>().ToList();
    }

    private static SummaryItem Row(string label, string value, string? detail = null) => new(Loc.Instance[label], value) { Detail = detail };

    private static SummaryItem Capacity(BatteryHealth? battery, IReadOnlyList<HistoryRecord> history, DateTime now)
    {
        var l = Loc.Instance;
        if (battery is null) return Row("Health_BatteryCapacity", l["Health_BatteryUnknown"], l["Health_BatteryUnknownWhy"]);
        var earlier = ConditionTrend.Battery(history, battery, now);
        var detail = l[battery.IsWorn ? "Health_BatteryWorn" : "Health_BatteryFine"];
        return Row("Health_BatteryCapacity", l.Format("Health_BatteryHolds", battery.FullChargedMwh / 1000.0, battery.DesignedMwh / 1000.0, Math.Round(battery.Health * 100)),
            earlier is null ? detail : $"{l.Format("Health_BatteryBefore", earlier.Value / 1000.0, VisitText.Day(earlier.Since.LocalDateTime, now))} {detail}") with
        {
            Fill = Math.Clamp(battery.Health, 0, 1),
        };
    }

    private static SummaryItem Use(BatteryUse? use, PowerHistory log, DateTime now)
    {
        var l = Loc.Instance;
        if (use is null) return Row("Health_OnBattery", l["Health_TooLittleData"], l.Format("Health_OnBatteryNeeds", PowerHistory.LeastHours));
        return Row("Health_OnBattery", l.Format("Health_OnBatteryUse", use.Watts, Hours(use.Runtime)),
            log.Since is { } since ? l.Format("Health_OnBatteryBasis", Math.Round(use.Hours), VisitText.Date(since.ToLocalTime(), now)) : null);
    }

    private static SummaryItem? Comparison(BatteryComparison c, Func<string, string?> changeTitle, DateTime now)
    {
        if (c.State == BatteryComparisonState.NoChange || c.Changed is not { } changed || c.TweakId is not { } id) return null;
        var l = Loc.Instance;
        var change = l.Format(c.Undone ? "Health_CompareUndone" : "Health_CompareChanged", changeTitle(id) ?? id, VisitText.Day(changed.ToLocalTime(), now));
        return c is { State: BatteryComparisonState.Compared, Before: { } before, After: { } after }
            ? Row("Health_Compare", l.Format("Health_CompareValue", before.Watts, after.Watts),
                $"{change} {l.Format("Health_CompareRuntime", Hours(before.Runtime), Hours(after.Runtime))} {l["Health_CompareHonest"]}")
            : Row("Health_Compare", l["Health_TooLittleData"], $"{change} {l.Format("Health_CompareNeeds", BeforeAndAfter.LeastDays, PowerHistory.LeastHours)}");
    }

    /// <summary>Only a laptop that did wake from hibernation: "0 of 40" explains nothing.</summary>
    private static SummaryItem? Wakes(WakeSummary? wakes) => wakes is not { FromHibernation: > 0, All: >= LeastWakes } w ? null
        : Row("Health_Wakes", Loc.Instance.Format("Health_WakesValue", w.FromHibernation, w.All, w.Days), Loc.Instance["Health_WakesWhy"]);

    private static SummaryItem? Loss(StandbyLoss? loss) => loss is null ? null
        : Row("Health_Standby", Loc.Instance.Format("Health_StandbyValue", loss.PercentPerHour), Loc.Instance.Format("Health_StandbyBasis", loss.Times, Math.Round(loss.Hours)));

    private static SummaryItem? Timeouts(BatteryTimes? times)
    {
        if (times is null) return null;
        var l = Loc.Instance;
        string? Part(string key, uint? seconds) => seconds switch
        {
            null => null,
            0 => l[$"{key}Never"],
            { } s => l.Format(key, Duration(TimeSpan.FromSeconds(s))),
        };
        var parts = new[] { Part("Health_IdleScreen", times.ScreenOff), Part("Health_IdleSleep", times.Sleep), Part("Health_IdleHibernate", times.Hibernate) }.OfType<string>().ToList();
        return parts.Count == 0 ? null : Row("Health_Idle", string.Join(", ", parts),
            times.ScreenOff == 0 || times is { Sleep: 0, Hibernate: 0 } ? l["Health_IdleAdvice"] : null);
    }

    private static SummaryItem? Mode(Guid? overlay)
    {
        var mode = PowerModeCheck.Label(overlay);
        if (mode is "@unknown" || !mode.StartsWith('@')) return null;
        return Row("Health_Mode", Labels.Current.Value(Loc.Instance.Language, mode), mode == "@powerModeBest" ? Loc.Instance["Health_ModeAdvice"] : null);
    }

    private static SummaryItem? Panel(IReadOnlyList<DisplayInfo>? displays) =>
        displays?.FirstOrDefault(d => d.IsInternal) is not { CurrentRefresh.Hz: >= HighRefresh } panel ? null
        : Row("Hw_BuiltInDisplay", $"{panel.CurrentRefresh.Hz:0.##} Hz", Loc.Instance["Health_PanelAdvice"]);

    /// <summary>"about 5 h 20 min": the minutes in tens, as the value is an estimate.</summary>
    private static string Hours(TimeSpan time)
    {
        var minutes = (int)Math.Round(time.TotalMinutes / 10) * 10;
        return minutes >= 60 && minutes % 60 > 0 ? Loc.Instance.Format("Health_HoursMinutes", minutes / 60, minutes % 60)
            : minutes >= 60 ? Loc.Instance.Format("Health_HoursOnly", minutes / 60) : Loc.Instance.Format("Health_MinutesOnly", minutes);
    }

    private static string Duration(TimeSpan time) =>
        time.TotalHours >= 1 && time.Minutes > 0 ? Loc.Instance.Format("Health_HoursMinutes", (int)time.TotalHours, time.Minutes)
        : time.TotalHours >= 1 ? Loc.Instance.Format("Health_HoursOnly", (int)time.TotalHours)
        : time.TotalMinutes >= 1 ? Loc.Instance.Format("Health_MinutesOnly", (int)time.TotalMinutes) : Loc.Instance.Format("Health_SecondsOnly", (int)time.TotalSeconds);
}
