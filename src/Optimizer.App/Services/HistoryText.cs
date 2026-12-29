using System.Text;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;

namespace Optimizer.App.Services;

/// <summary>The words for what the history holds (<see cref="HistoryRecord"/>), in the user's language.</summary>
internal static class HistoryText
{
    /// <summary>"Applied: Mouse acceleration off", with the reason behind it when it did not work.</summary>
    public static string Of(HistoryRecord record, string lang)
    {
        var t = Loc.Instance;
        var result = (record as ActionRecord)?.Result ?? HistoryResult.Done;
        // An app or program that was not removed, and a cleanup that did not run, leave no record: only these can fail.
        var failed = result is HistoryResult.Failed or HistoryResult.FailedPartly;
        var text = record switch
        {
            ScanRecord s => t.Format("Past_Scan", s.Results.Count(r => r.Status is Core.Findings.FindingStatus.Problem), s.Score),
            ChangeRecord c => t.Format(failed ? "Past_NotApplied" : "Past_Applied", ChangeRunner.TitleOf(c, lang)),
            UndoRecord u => t.Format(failed || result == HistoryResult.NoEffect ? "Past_NotUndone" : "Past_Undone", ChangeRunner.TitleOf(u, lang)),
            ReapplyRecord r => t.Format(failed ? "Past_NotReapplied" : "Past_Reapplied", ChangeRunner.TitleOf(r, lang)),
            CleanupRecord c => c.Bytes is { } bytes ? t.Format("Past_CleanedBytes", ByteSize.Format(bytes), Areas(c, lang)) : t.Format("Past_Cleaned", Areas(c, lang)),
            AppRemovedRecord a => t.Format("Past_AppRemoved", CatalogData.Current.Appx.Apps.FirstOrDefault(k => k.Matches(a.Name))?.Label(lang) ?? a.Name),
            ProgramUninstalledRecord p => t.Format("Past_Uninstalled", p.Name),
            DriverRecord d => t.Format((d.Back, failed) switch { (false, false) => "Past_DriverUpdated", (false, true) => "Past_DriverNotUpdated", (true, false) => "Past_DriverBack", _ => "Past_DriverNotBack" }, d.Device),
            QuickFixRecord q => t.Format(failed ? "Past_FixFailed" : "Past_Fixed", Fix(q.Fix)),
            UpdatedRecord u => t.Format("Past_Updated", u.From, u.To),
            _ => throw new ArgumentOutOfRangeException(nameof(record), record.GetType().Name, null),
        };
        return (result, (record as ActionRecord)?.Error) switch
        {
            (HistoryResult.NoEffect, _) => $"{text} ({t[record is UndoRecord ? "Past_ChangedSince" : "Past_NoEffect"]})",
            (HistoryResult.FailedPartly, { Length: > 0 } why) => $"{text} ({t["Past_Partly"]}: {why.TrimEnd('.')})",
            (HistoryResult.FailedPartly, _) => $"{text} ({t["Past_Partly"]})",
            (HistoryResult.Failed, { Length: > 0 } why) => $"{text} ({why.TrimEnd('.')})",
            _ => text,
        };
    }

    public static bool Failed(HistoryRecord record) => record is ActionRecord { Result: HistoryResult.Failed or HistoryResult.FailedPartly };

    /// <summary>Who did it; null for the window, the usual case.</summary>
    public static string? Source(HistorySource? source) =>
        source is null or HistorySource.Window or HistorySource.Unknown ? null : Loc.Instance[$"Past_By{source}"];

    /// <summary>The data folder is one for all accounts of the PC: what another one did is marked.</summary>
    public static string? Account(string? account, string? own) => account is null || own is null || account == own ? null : Loc.Instance["Past_OtherAccount"];

    private static string Areas(CleanupRecord record, string lang) => string.Join(", ", record.Areas.Select(a =>
        a == OtherAreas.ComponentStore ? Loc.Instance["Cleanup_ComponentTitle"] : Labels.Current.Get(lang, OtherAreas.LabelKey(a))));

    // A repair of another version: its id is better than a key.
    private static string Fix(string fix) => RepairTitle(fix, Loc.Instance.Language) ?? fix;

    /// <summary>What a repair is called, in a language of its own (a report in English); null for one this version does not know.</summary>
    public static string? RepairTitle(string fix, string language)
    {
        var key = fix switch
        {
            OtherFixes.UpdateRepair => "Repair_Title",
            OtherFixes.Sfc => "Past_FixSfc",
            OtherFixes.DismRestore => "Past_FixDism",
            _ => $"Quick_{fix}",
        };
        return Loc.In(language, key) is var title && title != key ? title : null;
    }

    /// <summary>One line per record, for a spreadsheet or a forum post.</summary>
    public static string Csv(IEnumerable<HistoryRecord> records, string lang, char separator)
    {
        var csv = new StringBuilder();
        Line(Loc.Instance["Past_ExportHeaders"].Split('|'));
        foreach (var r in records)
            Line([r.Time.LocalDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), Of(r, lang),
                Loc.Instance[Failed(r) ? "Past_ResultFailed" : "Past_ResultDone"], Source((r as ActionRecord)?.Source) ?? "", r.Windows, r.App]);
        return csv.ToString();

        void Line(IEnumerable<string> cells) => csv.AppendLine(string.Join(separator, cells.Select(c => StartupExport.Cell(c, separator))));
    }
}
