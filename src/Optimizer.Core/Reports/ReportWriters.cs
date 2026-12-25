using System.Net;
using System.Text;

namespace Optimizer.Core.Reports;

/// <summary>
/// The report as one HTML file: it loads nothing, runs nothing (a policy in the file forbids both, whatever a value might
/// smuggle in) and has real headings, lists and a language, so a screen reader can walk through it. Light and dark follow
/// the reader's system; on paper it is black on white.
/// </summary>
public static class ReportHtml
{
    // As Tunero's own pages: Segoe UI, quiet surfaces, one blue. No picture and no font from anywhere.
    private const string Style = """
        :root{color-scheme:light dark;--text:#1b1b1b;--quiet:#5d5d5d;--back:#f3f3f3;--card:#fff;--line:#e0e0e0;--link:#005fb8;--mark:#eef4fb}
        @media (prefers-color-scheme:dark){:root{--text:#f5f5f5;--quiet:#c5c5c5;--back:#202020;--card:#2b2b2b;--line:#404040;--link:#6cb8f6;--mark:#26323d}}
        *{box-sizing:border-box}
        body{margin:0;background:var(--back);color:var(--text);font:16px/1.5 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif}
        main{max-width:860px;margin:0 auto;padding:32px 24px 48px}
        h1{font-size:28px;line-height:1.25;margin:0 0 4px}h2{font-size:20px;line-height:1.3;margin:40px 0 8px}h3{font-size:16px;margin:0}
        p{margin:8px 0}a{color:var(--link);overflow-wrap:anywhere}code{font-family:"Cascadia Mono",Consolas,monospace;font-size:.92em}
        .quiet{color:var(--quiet)}.verdict{font-size:20px;font-weight:600;margin:24px 0 4px}
        article{background:var(--card);border:1px solid var(--line);border-radius:8px;padding:16px;margin:8px 0}
        .effort{color:var(--quiet);margin:2px 0 8px}.step{background:var(--mark);border-radius:4px;padding:8px 12px;margin:12px 0 8px}
        dl{margin:8px 0;display:grid;grid-template-columns:minmax(120px,240px) 1fr;gap:4px 16px}dt{color:var(--quiet)}dd{margin:0;overflow-wrap:anywhere}
        ul{margin:4px 0;padding-left:20px}li{margin:6px 0}
        footer{margin-top:40px;border-top:1px solid var(--line);padding-top:16px}
        @media (max-width:560px){dl{grid-template-columns:1fr;gap:0}dd{margin-bottom:8px}}
        @media print{:root{color-scheme:light;--text:#000;--quiet:#444;--back:#fff;--card:#fff;--line:#bbb;--link:#000;--mark:#fff}
        body{font-size:11pt}main{max-width:none;padding:0}article{break-inside:avoid}.step{border:1px solid var(--line)}h2,h3{break-after:avoid}}
        """;

    public static string Write(Report report)
    {
        var html = new StringBuilder();
        string E(string text) => ReportMarkup.Html(text);
        void Line(string text) => html.Append(text).Append('\n');
        void Lines(IEnumerable<ReportLine> lines)
        {
            Line("<dl>");
            foreach (var line in lines) Line($"<dt>{E(line.Label)}</dt><dd>{E(line.Value)}</dd>");
            Line("</dl>");
        }

        Line("<!DOCTYPE html>");
        Line($"<html lang=\"{(report.Language == "de" ? "de" : "en")}\">");
        Line("<head>");
        Line("<meta charset=\"utf-8\">");
        Line("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'\">");
        Line("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        Line("<meta name=\"referrer\" content=\"no-referrer\">");
        Line("<meta name=\"robots\" content=\"noindex\">");
        Line($"<title>{WebUtility.HtmlEncode(ReportMarkup.Plain(report.Title))}</title>");
        Line($"<style>\n{Style.ReplaceLineEndings("\n")}\n</style>");
        Line("</head>");
        Line("<body>");
        Line("<main>");
        Line($"<header><h1>{E(report.Title)}</h1><p class=\"quiet\">{E(report.Made)}</p></header>");
        Line($"<p class=\"verdict\">{E(report.Verdict)}</p>");
        Line($"<p>{E(report.Score)}</p>");
        foreach (var group in report.Groups)
        {
            Line("<section>");
            Line($"<h2>{E(group.Title)} ({group.Items.Count})</h2>");
            if (group.Intro is { } intro) Line($"<p class=\"quiet\">{E(intro)}</p>");
            foreach (var item in group.Items)
            {
                Line("<article>");
                Line($"<h3>{E(item.Title)}</h3>");
                if (string.Join(". ", new[] { item.Rating, item.Effort }.OfType<string>()) is { Length: > 0 } effort) Line($"<p class=\"effort\">{E(effort)}</p>");
                if (item.Summary.Length > 0) Line($"<p>{E(item.Summary)}</p>");
                if (item.Step is { } step) Line($"<p class=\"step\"><strong>{E(item.StepTitle!)}:</strong> {E(step)}</p>");
                if (item.Facts.Count > 0) Lines(item.Facts);
                // The words are the link: a screen reader that lists the links reads which page it is.
                Line($"<p><a href=\"{WebUtility.HtmlEncode(item.Page.Value)}\" rel=\"noopener noreferrer\">{E(item.Page.Label)}: {E(item.Title)}</a></p>");
                Line("</article>");
            }
            Line("</section>");
        }
        if (report.Ignored is { } ignored) Line($"<p class=\"quiet\">{E(ignored)}</p>");

        Line("<section>");
        Line($"<h2>{E(report.ChangesTitle)}</h2>");
        Line($"<p>{E(report.ChangesOn)} {E(report.ChangesIntro)}</p>");
        foreach (var day in report.Days)
        {
            Line($"<article><h3><time datetime=\"{day.Title}\">{day.Title}</time></h3><ul>");
            foreach (var change in day.Changes)
                Line($"<li>{E(change.What)}{string.Concat(new[] { change.Detail, change.Undo }.OfType<string>().Select(t => $"<br><span class=\"quiet\">{E(t)}</span>"))}</li>");
            Line("</ul></article>");
        }
        if (report.Undo.Count > 0)
        {
            Line($"<h2>{E(report.UndoTitle)}</h2>");
            foreach (var text in report.Undo) Line($"<p>{E(text)}</p>");
        }
        Line("</section>");

        Line($"<section><h2>{E(report.HardwareTitle)}</h2>");
        Lines(report.Hardware);
        Line("</section>");
        Line($"<section><h2>{E(report.Benchmark.Title)}</h2>");
        if (report.Benchmark.Lines.Count > 0) Lines(report.Benchmark.Lines);
        Line($"<p>{E(report.Benchmark.Result)}</p></section>");
        Line($"<footer class=\"quiet\"><p>{E(report.Privacy)}</p><p>{E(report.Signature)}</p></footer>");
        Line("</main>");
        Line("</body>");
        Line("</html>");
        return html.ToString();
    }
}

/// <summary>The same report as Markdown, for an issue, a forum or a note.</summary>
public static class ReportMarkdown
{
    public static string Write(Report report)
    {
        var text = new StringBuilder();
        string M(string value) => ReportMarkup.Markdown(value);
        void Line(string line = "") => text.Append(line).Append('\n');
        void Heading(int level, string title)
        {
            if (text.Length > 0 && !(text.Length > 1 && text[^1] == '\n' && text[^2] == '\n')) Line();
            Line($"{new string('#', level)} {M(title)}");
            Line();
        }

        Heading(1, report.Title);
        Line(M(report.Made));
        Line();
        Line($"**{M(report.Verdict)}** {M(report.Score)}");
        foreach (var group in report.Groups)
        {
            Heading(2, $"{group.Title} ({group.Items.Count})");
            if (group.Intro is { } intro) Line(M(intro));
            foreach (var item in group.Items)
            {
                Heading(3, item.Title);
                if (string.Join(". ", new[] { item.Rating, item.Effort }.OfType<string>()) is { Length: > 0 } effort) Line($"{M(effort)}\n");
                if (item.Summary.Length > 0) Line($"{M(item.Summary)}\n");
                if (item.Step is { } step) Line($"**{M(item.StepTitle!)}:** {M(step)}\n");
                foreach (var fact in item.Facts) Line($"- {M(fact.Label)}: {M(fact.Value)}");
                if (item.Facts.Count > 0) Line();
                Line($"{M(item.Page.Label)}: {item.Page.Value}");
            }
        }
        if (report.Ignored is { } ignored) Line($"\n{M(ignored)}");
        Heading(2, report.ChangesTitle);
        Line($"{M(report.ChangesOn)} {M(report.ChangesIntro)}");
        foreach (var day in report.Days)
        {
            Heading(3, day.Title);
            foreach (var change in day.Changes) Line($"- {M(string.Join(' ', new[] { WithStop(change.What, change.Detail ?? change.Undo), change.Detail, change.Undo }.OfType<string>()))}");
        }
        if (report.Undo.Count > 0)
        {
            Heading(2, report.UndoTitle);
            Line(string.Join("\n\n", report.Undo.Select(M)));
        }
        Heading(2, report.HardwareTitle);
        foreach (var line in report.Hardware) Line($"- {M(line.Label)}: {M(line.Value)}");
        Heading(2, report.Benchmark.Title);
        foreach (var line in report.Benchmark.Lines) Line($"- {M(line.Label)}: {M(line.Value)}");
        if (report.Benchmark.Lines.Count > 0) Line();
        Line(M(report.Benchmark.Result));
        Line();
        Line($"{M(report.Privacy)}\n\n{M(report.Signature)}");
        return text.ToString();
    }

    /// <summary>"Applied: Game Mode" gets a full stop when a sentence follows.</summary>
    private static string WithStop(string text, string? next) => next is null || text.EndsWith('.') ? text : text + ".";
}

/// <summary>
/// The report in about 25 lines of plain text, for a forum or a chat: what the PC is, what holds it back, what Tunero
/// changed, and the last measurement. Long lists end in "and 3 more".
/// </summary>
public static class ReportShort
{
    private const int MaxProblems = 6, MaxNotes = 5, MaxChanges = 6;

    public static string Write(Report report)
    {
        var lines = new List<string>();
        string P(string text) => ReportMarkup.Plain(text);
        string More(int count) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Docs.Labels.Current.Get(report.Language, "report.short.more"), count);
        string Joined(IReadOnlyList<string> items, int max) => string.Join(", ", items.Take(max).Select(P)) + (items.Count > max ? $" {More(items.Count - max)}" : "");

        lines.AddRange(report.Hardware.Select(l => $"{P(l.Label)}: {P(l.Value)}"));
        lines.Add("");
        lines.Add($"{P(report.Verdict)} {P(report.Score)}");
        if (report.Groups.FirstOrDefault(g => g.Kind == ReportGroupKind.Problems) is { } problems)
        {
            lines.AddRange(problems.Items.Take(MaxProblems).Select(i => $"- {P(i.Title)}{(i.Rating is { } rating ? $" ({P(rating)})" : "")}"));
            if (problems.Items.Count > MaxProblems) lines.Add("- " + More(problems.Items.Count - MaxProblems));
        }
        foreach (var group in report.Groups.Where(g => g.Kind != ReportGroupKind.Problems))
            lines.Add($"{P(group.Title)}: {Joined([.. group.Items.Select(i => i.Title)], MaxNotes)}");
        lines.Add("");
        lines.Add(report.Active.Count == 0 ? P(report.ChangesOn) : $"{P(report.ChangesOn)} {Joined(report.Active, MaxChanges)}");
        if (report.Benchmark.Lines.Count > 0)
        {
            lines.Add("");
            lines.Add($"{P(report.Benchmark.Title)}: {string.Join("; ", report.Benchmark.Lines.Select(l => $"{P(l.Label)}: {P(l.Value)}"))}");
            lines.Add(P(report.Benchmark.Result));
        }
        lines.Add("");
        lines.Add(P(report.Signature));
        return string.Join('\n', lines) + "\n";
    }
}
