using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.History;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Reports;

/// <summary>
/// The one place that turns a scan, the changes and the last benchmark into a report. Pure: the same input gives the same
/// words. Every value of this PC goes through <see cref="ReportGate"/>; the rest is Tunero's own text.
/// </summary>
public static partial class ReportBuilder
{
    public const string Website = "https://tunero.dev";

    /// <summary>How far back the changes that are no longer on, the cleanups and the repairs go.</summary>
    public const int HistoryDays = 90;

    public static Report Build(ReportInput input, ReportOptions options) => InLanguage(options.Language, () => new Work(input, options).Report());

    /// <summary>Numbers read in the report's language, also when the window has another one.</summary>
    internal static T InLanguage<T>(string lang, Func<T> build)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(lang == "de" ? "de-DE" : "en-US");
        try
        {
            return build();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>The explanation page of a result or a change on the website.</summary>
    internal static string PageAddress(string id, string lang) =>
        $"{Website}/{(lang == "de" ? "de/" : "")}{(CheckId().IsMatch(id) ? "checks" : "tweaks")}/{id}/";

    // The website's own rule (website/src/lib/repo.ts, isCheck).
    [GeneratedRegex(@"^[AFGP]\d*\.[^.]+$")]
    private static partial Regex CheckId();

    internal static string Day(DateTime time) => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    internal static string Minute(DateTime time) => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>One report in the making: the input, the gate and the words of its language.</summary>
    internal sealed partial class Work
    {
        private readonly ReportInput _input;
        private readonly string _lang;

        public Work(ReportInput input, ReportOptions options)
        {
            _input = input;
            _lang = options.Language;
            Gate = new ReportGate(input.Profile, ReportCleaner.For(input.Profile, input.Names), _lang, options.ProgramNames);
        }

        public ReportGate Gate { get; }

        public string T(string key) => Labels.Current.Get(_lang, "report." + key);
        public string T(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
        private string Value(string key) => Labels.Current.Get(_lang, "value." + key).ToLower(CultureInfo.CurrentCulture);

        /// <summary>The version of this Tunero, a number of its own; anything else is not shown.</summary>
        public string Version => VersionText().Match(_input.AppVersion).Value;

        [GeneratedRegex(@"^\d+\.\d+(\.\d+)?(?![\d.])")]
        private static partial Regex VersionText();

        public Report Report()
        {
            var shown = _input.Findings.Where(f => f.Status != FindingStatus.Unsupported).ToList();
            int problems = shown.Count(f => f.IsProblem), unknown = shown.Count(f => f.Status == FindingStatus.Unknown), passed = shown.Count(f => f.Status == FindingStatus.Ok);
            var score = ReadinessScore.Compute(shown);
            // One the user leaves turned back is not on.
            var active = _input.Changes.Where(b => b.LeftAt is null).OrderByDescending(b => b.Created).ToList();
            return new Report
            {
                Language = _lang,
                Title = T("title"),
                Made = T("made", Version, Day(_input.Now), _input.Scanned is { } at ? Minute(at) : Value("unknown")),
                Verdict = Count("verdict", problems, "none"),
                Score = unknown == 0 ? T("score", ProfileName, score, passed) : T("scoreUnknown", ProfileName, score, passed, unknown),
                Groups = [.. Groups(shown).Where(g => g.Items.Count > 0)],
                Ignored = _input.Ignored.Count == 0 ? null : T("ignored", string.Join(", ", _input.Ignored.Select(f => TitleOf(f, Gate.Of(f))).Distinct())),
                ChangesTitle = T("changes"),
                ChangesIntro = Days() is { Count: > 0 } days ? T("changesIntro", HistoryDays) : T("changesNone", HistoryDays),
                ChangesOn = ChangesOn(active.Count),
                Days = Days(),
                Active = Counted(active.Select(b => ChangeTitle(b).Title)),
                UndoTitle = T("undo.title"),
                Undo = _input.Changes.Count == 0 ? [] : [T("undo.text"), T("undo.gone", Website)],
                HardwareTitle = T("hardware"),
                Hardware = Hardware(),
                Benchmark = Benchmark(),
                Privacy = T(Gate.ProgramNames ? "privacy" : "privacyNames"),
                Signature = T("short.last", Version, Day(_input.Now), Website),
            };
        }

        public string ProfileName => _input.ProfileName(_lang);

        /// <summary>"No problems found.", "One problem found.", "3 problems found."</summary>
        private string Count(string key, int count, string none) => count switch { 0 => T($"{key}.{none}"), 1 => T($"{key}.one"), _ => T($"{key}.many", count) };

        public string ChangesOn(int count) => count switch { 0 => T("changeNone"), 1 => T("changeOne"), _ => T("changeMany", count) };

        // ---------------- Results ----------------

        private IEnumerable<ReportGroup> Groups(IReadOnlyList<Finding> shown)
        {
            ReportGroup Group(ReportGroupKind kind, string title, Func<Finding, bool> which) => new(kind, title, [.. shown.Where(which).Select(Item)]);
            yield return Group(ReportGroupKind.Problems, T("problems"), f => f.IsProblem);
            yield return Group(ReportGroupKind.Notes, Labels.Current.Get(_lang, "status.Info"), f => f.Status == FindingStatus.Info);
            yield return Group(ReportGroupKind.Unknown, Labels.Current.Get(_lang, "status.Unknown"), f => f.Status == FindingStatus.Unknown) with { Intro = T("unknownHow") };
        }

        private ReportItem Item(Finding finding)
        {
            var safe = Gate.Of(finding);
            var page = DocStore.GetOrEnglish(finding.Id, _lang);
            var item = new ReportItem(TitleOf(finding, safe), page is null ? "" : Sentence(DocStore.Summary(page, safe, _input.Goal)))
            {
                Rating = finding.Critical ? T("critical") : finding.Impact is > 0 and var impact && finding.IsProblem ? T("impact", impact) : null,
                Page = new ReportLine(T("allSteps"), PageAddress(finding.Id, _lang)),
            };
            if (finding.Status is not (FindingStatus.Problem or FindingStatus.Info)) return item;
            var hasFix = _input.CanFix(finding);
            var step = hasFix ? T("fixStep") : page is null ? "" : FirstStep(DocStore.Steps(page, safe, _input.Goal), page.Id == StepPerProgram ? safe.Params.GetValueOrDefault("overlays") ?? "" : null);
            var guide = CatalogData.Current.Guide.For(finding);
            return item with
            {
                Facts = [.. safe.Facts.Select(f => new ReportLine(Labels.Current.Get(_lang, f.LabelKey), f.Value))],
                Effort = guide is null ? null : string.Join(' ', new[] { FindingGuide.Line(guide, Labels.Current, _lang), FindingGuide.RiskLine(guide, finding, Labels.Current, _lang) }.Where(s => s.Length > 0)),
                StepTitle = step.Length == 0 ? null : T(finding.IsProblem ? "firstStep" : "canDo"),
                Step = step.Length == 0 ? null : step,
            };
        }

        /// <summary>The page's title for the result and, when the gate lets it through, what it is about.</summary>
        public string TitleOf(Finding finding, Finding safe)
        {
            var title = DocStore.GetOrEnglish(finding.Id, _lang) is { } page ? DocStore.Title(page, safe) : Labels.Current.Get(_lang, "status." + finding.Status);
            return safe.Subject is { Length: > 0 } subject ? $"{title}: {subject}" : title;
        }

        /// <summary>
        /// The first step of a page's steps as one line, without the sources: the "1." of the list with the lines that belong
        /// to it, or the first paragraph of a page that has no list. Before a change in the BIOS the page first asks for the
        /// recovery key: then the step after it follows, or nobody would know what the key is for.
        /// </summary>
        /// <param name="programs">The page has one step per program (<see cref="StepPerProgram"/>): the programs that were found.</param>
        internal static string FirstStep(string steps, string? programs = null)
        {
            var lines = steps.Split('\n').Select(l => l.TrimEnd()).ToList();
            var starts = lines.Select((line, i) => (line, i)).Where(x => x.line.StartsWith("1. ", StringComparison.Ordinal)).Select(x => x.i).ToList();
            if (starts.Count == 0) return Sentence(string.Join(' ', lines.SkipWhile(l => l.Length == 0).TakeWhile(l => l.Length > 0)));
            string Step(int from) => string.Join(' ', lines.Skip(from + 1).TakeWhile(l => l.StartsWith("   ", StringComparison.Ordinal)).Select(l => l.Trim()).Prepend(lines[from][3..]));
            if (programs is not null)
            {
                var all = lines.Select(l => ProgramStep().Match(l)).Where(m => m.Success).ToList();
                var fits = all.FirstOrDefault(m => m.Groups["program"] is { Success: true } g && programs.Contains(g.Value, StringComparison.OrdinalIgnoreCase))
                    ?? all.FirstOrDefault(m => !m.Groups["program"].Success);
                if (fits is not null) return Sentence(fits.Groups["step"].Value);
            }
            var first = Step(starts[0]);
            return Sentence(starts.Count > 1 && first.Contains(RecoveryKeyPage, StringComparison.Ordinal) ? $"{first} {Step(starts[1])}" : first);
        }

        private const string RecoveryKeyPage = "aka.ms/myrecoverykey";

        /// <summary>The page whose steps are one per program: "1." is Discord's, whatever runs here.</summary>
        internal const string StepPerProgram = "F14.overlays";

        /// <summary>One line without the sources; what points at a button of the window says where it is instead.</summary>
        private static string Sentence(string text) =>
            Spaces().Replace(InTheWindow().Replace(ReportMarkup.WithoutSources(text), "").Replace(" in this app", " in Tunero", StringComparison.Ordinal), " ").Trim();

        [GeneratedRegex(@"^\d+\. (?<step>(?:\*\*(?<program>[^*:]+):\*\* )?.+)$")]
        private static partial Regex ProgramStep();

        [GeneratedRegex(@"\s+")]
        private static partial Regex Spaces();

        [GeneratedRegex(" \\((?:Open page above|oben \u201ESeite öffnen\u201C)\\)")]
        private static partial Regex InTheWindow();

        // ---------------- Changes ----------------

        /// <summary>What a change is called and what it does; of an unknown one only that it is there, never its id (it can hold a name).</summary>
        public (string Title, string? Summary) ChangeTitle(TweakBackup backup)
        {
            var definition = TweakCatalog.Current.Get(backup.TweakId) ?? Read(backup.Definition);
            return ChangeTitle(backup.TweakId, definition?.DocId, definition?.Subject);
        }

        public (string Title, string? Summary) ChangeTitle(string id, string? pageId, string? subject)
        {
            if (TweakCatalog.Current.Get(id) is { } known) (pageId, subject) = (known.DocId, known.Subject);
            else if (pageId is null && WindowsDefaults.IsDefaultId(id)) pageId = id[WindowsDefaults.Prefix.Length..];
            if (DocStore.GetOrEnglish(pageId ?? id, _lang) is not { } page || page.Id == "retired") return (T("change.unknown"), null);
            var title = SubjectOf(id, page.Id, subject) is { Length: > 0 } about ? $"{page.Title}: {about}" : page.Title;
            // The page says what turning it on does: setting it back does the opposite.
            return WindowsDefaults.IsDefaultId(id) ? (T("change.default", title), null)
                : (title, Sentence(page.Section(DocHeadings.Summary(page.Language))?.Body ?? "") is { Length: > 0 } summary && !summary.Contains("{{", StringComparison.Ordinal) ? summary : null);
        }

        /// <summary>
        /// What a shared page is about here. Windows' own parts and those of the hardware have names of their own; a startup
        /// entry, a game or a program is only named when the user allows it.
        /// </summary>
        private string? SubjectOf(string id, string page, string? subject)
        {
            if (subject is not { Length: > 0 }) return null;
            if (subject.StartsWith(PowerChoices.SubjectPrefix, StringComparison.Ordinal)) return Labels.Current.Has(_lang, subject[1..]) ? Labels.Current.Get(_lang, subject[1..]) : null;
            // Windows' own name of a power setting, with its side.
            if (page == Power.PowerSettings.DocId) return Gate.Text(Labels.Current.Subject(_lang, subject));
            var windowsPart = page is "feature.change" or "capability.change"
                || page == "service.change" && CatalogData.Current.Services.Services.Any(s => Services.ServiceManager.ChangeId(s.Name) == id);
            return windowsPart ? Gate.Text(subject) : Gate.Part(subject) ?? Gate.Program(subject);
        }

        private static TweakDefinition? Read(string? definition)
        {
            try
            {
                return definition is null ? null : JsonSerializer.Deserialize<TweakDefinition>(definition, TweakCatalog.JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private IReadOnlyList<ReportDay>? _days;

        /// <summary>By day, the latest first: the changes that can be undone, whenever they were made, and what else was done lately.</summary>
        private IReadOnlyList<ReportDay> Days() => _days ??=
        [
            .. _input.Changes.Select(b => (Time: b.Created, Change: Applied(b)))
                .Concat(_input.History.Where(r => r.Time > Since).Select(r => (r.Time, Change: Done(r)!)).Where(x => x.Change is not null))
                .OrderByDescending(x => x.Time)
                .GroupBy(x => DateOnly.FromDateTime(x.Time.LocalDateTime))
                .Select(d => new ReportDay(d.Key, [.. d.GroupBy(x => x.Change).Select(g => g.Count() == 1 ? g.Key : g.Key with { What = T("times", g.Key.What, g.Count()) })])),
        ];

        public DateTimeOffset Since => new DateTimeOffset(_input.Now).AddDays(-HistoryDays);

        private ReportChange Applied(TweakBackup backup)
        {
            var (title, summary) = ChangeTitle(backup);
            return new ReportChange(T(backup.LeftAt is null ? "applied" : "appliedBack", title), summary);
        }

        /// <summary>A line of the history that is no change that is on; null for what is listed as one, a scan or an update.</summary>
        public ReportChange? Done(HistoryRecord record)
        {
            var failed = record is ActionRecord { Result: HistoryResult.Failed or HistoryResult.FailedPartly };
            string Title(TweakRecord r) => ChangeTitle(r.Tweak, r.Page, r.Subject).Title;
            return record switch
            {
                ChangeRecord c when failed => new ReportChange(T("notApplied", Title(c))),
                UndoRecord u => new ReportChange(T(failed || u.Result == HistoryResult.NoEffect ? "notUndone" : "undone", Title(u))),
                ReapplyRecord r => new ReportChange(T(failed ? "notReapplied" : "reapplied", Title(r))),
                CleanupRecord c => new ReportChange(c.Bytes is { } bytes ? T("cleanedBytes", ByteSize.Format(bytes), Areas(c)) : T("cleaned", Areas(c)), null, T("undo.files")),
                AppRemovedRecord a => Removed(a.Name),
                ProgramUninstalledRecord p => new ReportChange(Gate.Program(p.Name) is { Length: > 0 } name ? T("uninstalled", name) : T("uninstalledUnnamed"), null, T("undo.program")),
                // Without the device: some carry the name of a person ("Anna's headset").
                DriverRecord d => new ReportChange(T((d.Back, failed) switch { (false, false) => "driverUpdated", (false, true) => "driverNotUpdated", (true, false) => "driverBack", _ => "driverNotBack" })),
                QuickFixRecord q => new ReportChange(T(failed ? "fixFailed" : "fixed", _input.RepairTitle(q.Fix, _lang) ?? T("fixUnnamed"))),
                _ => null,
            };
        }

        private string Areas(CleanupRecord record) => string.Join(", ", record.Areas.Select(a =>
            a == OtherAreas.ComponentStore ? T("area.componentStore") : Labels.Current.Has(_lang, OtherAreas.LabelKey(a)) ? Labels.Current.Get(_lang, OtherAreas.LabelKey(a)) : T("area.other")).Distinct());

        private ReportChange Removed(string package)
        {
            if (CatalogData.Current.Appx.Apps.FirstOrDefault(a => a.Matches(package)) is { } known)
                return new ReportChange(T("appRemoved", known.Label(_lang)), null, T(known.CanReinstall ? "undo.store" : "undo.storeNone"));
            return new ReportChange(Gate.Program(package) is { Length: > 0 } name ? T("appRemoved", name) : T("appRemovedUnnamed"));
        }

        /// <summary>Each title once, with how often when it is there several times.</summary>
        private List<string> Counted(IEnumerable<string> titles) =>
            [.. titles.GroupBy(t => t).Select(g => g.Count() == 1 ? g.Key : T("times", g.Key, g.Count()))];
    }
}
