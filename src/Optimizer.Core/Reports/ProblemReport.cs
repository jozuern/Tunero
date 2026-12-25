using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Reports;

/// <summary>What the problem report has besides the scan and the changes.</summary>
public sealed record ProblemInput
{
    public bool ExpertMode { get; init; }

    /// <summary>The window's language, which can be another than the report's.</summary>
    public string UiLanguage { get; init; } = "en";

    /// <summary>The latest lines of this session, oldest first.</summary>
    public IReadOnlyList<LogEntry> Log { get; init; } = [];
    public IReadOnlyList<OlderLogs.Session> Older { get; init; } = [];

    /// <summary>Words of the program that may stay in a log line (the names of the pages).</summary>
    public IReadOnlyList<string> KnownWords { get; init; } = [];
}

/// <summary>
/// "Something is wrong with Tunero": one text file with what a helper needs. Tunero sends it nowhere; the user reads it,
/// saves it and gives it to somebody. Built from named fields like the report, and with the names of programs always out.
/// </summary>
public static class ProblemReport
{
    /// <summary>Lines of this session in the file.</summary>
    public const int LogLines = 200;

    public static string Write(ReportInput input, ProblemInput problem, string lang) =>
        ReportBuilder.InLanguage(lang, () => new ReportBuilder.Work(input, new ReportOptions(lang)).Problem(problem));
}

public static partial class ReportBuilder
{
    internal sealed partial class Work
    {
        public string Problem(ProblemInput problem)
        {
            var text = new StringBuilder();
            void Line(string line = "") => text.Append(ReportMarkup.Plain(line)).Append('\n');
            void Section(string key, params object?[] args)
            {
                Line();
                Line($"== {T("diag." + key, args)} ==");
            }
            void List(IEnumerable<string> lines)
            {
                var any = false;
                foreach (var line in lines)
                {
                    Line("- " + line);
                    any = true;
                }
                if (!any) Line(T("diag.none"));
            }

            var profile = _input.Profile;
            var log = new SharedLog(ReportCleaner.ForLog(profile, _input.Names), [.. problem.KnownWords, .. ScanPart.All]);
            Line(T("diag.title"));
            Line(T("made", Version, Day(_input.Now), _input.Scanned is { } at ? Minute(at) : Value("unknown")));
            Line(T("diag.intro"));
            Line(T("privacyNames"));

            Section("versions");
            Line($"Tunero: {Version}");
            Line($"{T("diag.language")}: {(problem.UiLanguage == "de" ? "de" : "en")}");
            Line($"{T("diag.profile")}: {ProfileName}");
            Line($"{T("diag.expert")}: {Value(problem.ExpertMode ? "on" : "off")}");
            if (profile.Elevation is { } elevation)
            {
                Line($"{T("diag.elevated")}: {Value(elevation.IsElevated ? "yes" : "no")}");
                Line($"{T("diag.otherAdmin")}: {Value(elevation.Banner == Platform.AccountBanner.None ? "no" : "yes")}");
            }
            foreach (var line in Hardware()) Line($"{line.Label}: {line.Value}");

            Section("results");
            List(_input.Findings.Select(ResultLine));
            if (_input.Ignored.Count > 0) Line(T("ignored", string.Join(", ", _input.Ignored.Select(f => KnownId(f.Id)).Distinct())));

            Section("probes");
            var cleaner = ReportCleaner.ForLog(profile, _input.Names);
            List(profile.ProbeErrors.Where(e => ScanPart.All.Contains(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal)
                .Select(e => $"{e.Key}: {(profile.IsBeingRead(e.Key) ? T("diag.stillReading") : OneLine(cleaner.CleanError(e.Value)))}"));

            Section("changes");
            foreach (var backup in _input.Changes.OrderByDescending(b => b.Created))
            {
                var definition = TweakCatalog.Current.Get(backup.TweakId);
                Line($"- {T(backup.LeftAt is null ? "diag.changeLine" : "diag.changeLineBack", $"{ChangeTitle(backup).Title} ({KnownId(backup.TweakId, (definition ?? Read(backup.Definition))?.DocId)})", Day(backup.LastApplied.LocalDateTime), VersionText().Match(backup.AppVersion).Value)}");
                foreach (var entry in backup.Entries)
                {
                    // The catalog's own words for the place; of any other one only the values, which are numbers or left out.
                    var place = definition?.Actions.FirstOrDefault(a => a.TargetKey == entry.TargetKey) is { } action ? action.TargetKey + ": " : "";
                    Line($"    {place}{T("diag.was", Number(entry.Original), Number(entry.Applied))}");
                }
            }
            if (_input.Changes.Count == 0) Line(T("diag.none"));

            Section("history", HistoryDays);
            List(_input.History.OfType<ActionRecord>()
                .Where(r => r.Time > Since && (r is UndoRecord || r.Result is HistoryResult.Failed or HistoryResult.FailedPartly or HistoryResult.NoEffect))
                .OrderByDescending(r => r.Time)
                .Select(r => $"{Minute(r.Time.LocalDateTime)} {Done(r)?.What ?? (r is TweakRecord t ? ChangeTitle(t.Tweak, t.Page, t.Subject).Title : "?")}{(r is TweakRecord k ? $" ({KnownId(k.Tweak, k.Page)})" : "")} [{r.Result}]{(Why(r, cleaner) is { Length: > 0 } why ? ": " + OneLine(why) : "")}"));

            Section("unreadable");
            List(_input.Unreadable.Select(u => $"{KnownId(u.TweakId)}: {u.Why}"));

            Section("log");
            Line(T("diag.logIntro"));
            Line();
            Line($"{T("diag.logOlder")}:");
            foreach (var session in problem.Older)
            {
                Line($"[{Minute(session.Started.LocalDateTime)}]");
                foreach (var entry in session.Problems) Line(log.Line(entry));
            }
            if (problem.Older.Count == 0) Line(T("diag.none"));
            Line();
            Line($"{T("diag.logNow", ProblemReport.LogLines)}:");
            foreach (var entry in problem.Log.TakeLast(ProblemReport.LogLines)) Line(log.Line(entry));
            return text.ToString();
        }


        private string ResultLine(Finding finding)
        {
            var safe = Gate.Of(finding);
            var state = string.Join(", ", new[]
            {
                finding.Status.ToString(), finding.Critical ? "critical" : finding.Impact is > 0 and var impact ? $"impact {impact}" : null,
                finding.Variant is { Length: > 0 } variant && Names(finding.Id, variant) ? $"variant {variant}" : null,
            }.OfType<string>());
            var facts = string.Join("; ", safe.Facts.Select(f => $"{Labels.Current.Get(_lang, f.LabelKey)}: {f.Value}"));
            return $"{KnownId(finding.Id)} [{state}]{(facts.Length > 0 ? " " + facts : "")}";
        }

        /// <summary>The result's page has a text for this variant: then it is a word of the catalog.</summary>
        private static bool Names(string id, string variant) =>
            DocStore.Get(id, "en")?.Raw.Split('\n').Any(l => l.StartsWith("::: variant ", StringComparison.Ordinal) && l["::: variant ".Length..].Split(',', StringSplitOptions.TrimEntries).Contains(variant)) == true;

        /// <summary>
        /// Why something failed. The target stands before it only when it is one of the catalog: any other holds the name of a
        /// program, a service or a task.
        /// </summary>
        private static string Why(ActionRecord record, ReportCleaner cleaner)
        {
            if (record.Failures is { Count: > 0 } failures)
            {
                var known = record is TweakRecord { Tweak: var id } && TweakCatalog.Current.Get(id) is { } t ? t.Actions.Select(a => a.TargetKey).ToHashSet(StringComparer.Ordinal) : [];
                return string.Join("; ", failures.Select(f => (f.Key is { } key && known.Contains(key) ? key + ": " : "") + cleaner.CleanError(f.Reason)));
            }
            var error = record.Error ?? "";
            // Until 1.8.58 an undo wrote "target in words: reason" for each target: what follows the last colon is no target.
            return cleaner.CleanError(record is UndoRecord ? error[(error.LastIndexOf(": ", StringComparison.Ordinal) is >= 0 and var colon ? colon + 2 : 0)..] : error);
        }

        /// <summary>An id of the catalog as it is; one built at runtime holds a name of this PC, so only which kind it is.</summary>
        /// <param name="page">The page of the change's title, where the caller knows it.</param>
        private static string KnownId(string id, string? page = null) =>
            TweakCatalog.Current.Get(id) is not null || DocStore.Ids.Contains(id) ? id
            : WindowsDefaults.IsDefaultId(id) && DocStore.Ids.Contains(id[WindowsDefaults.Prefix.Length..]) ? id
            : page is not null && DocStore.Ids.Contains(page) ? page + ".*"
            : (DocStore.Ids.Where(known => id.StartsWith(known + ".", StringComparison.Ordinal)).MaxBy(known => known.Length) ?? RuntimeKind(id)) is { } kind ? kind + ".*" : "?";

        /// <summary>The page of an id built at runtime that begins with another word than its page: a damaged backup has only its file's name.</summary>
        private static string? RuntimeKind(string id) => id.Split('.') switch
        {
            ["startup", "on" or "off", var kind, _, ..] when DocStore.Ids.Contains("startup." + kind) => "startup." + kind,
            ["service", "start", _, ..] => "service.change",
            ["priority", _, ..] => "priority.change",
            ["capability", _, ..] => "capability.change",
            ["feature", _, ..] => "feature.change",
            ["device", "msi", _, ..] => DeviceTweaks.MsiDoc,
            ["device", "affinity", _, ..] => DeviceTweaks.AffinityDoc,
            ["nvidia", "game", _, ..] => DeviceTweaks.NvidiaGameDoc,
            _ => null,
        };

        /// <summary>A number as it is, "none" for no value; every other text can be a name or a path.</summary>
        private string Number(Actions.StoredValue? value) => value switch
        {
            null => "?",
            { Existed: false } => T("diag.none"),
            { Data: { } data } when ShortNumber().IsMatch(data) => data,
            _ => SharedLog.Text,
        };

        [GeneratedRegex(@"^-?\d{1,10}\z")]
        private static partial Regex ShortNumber();

        private static string OneLine(string text) => Spaces().Replace(text, " ").Trim();
    }
}
