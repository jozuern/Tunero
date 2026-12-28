using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;

namespace Optimizer.Core.Docs;

/// <summary>One explanation page (Catalog/Docs/&lt;lang&gt;/&lt;id&gt;.md).</summary>
public sealed record DocPage(string Id, string Language, string Title, IReadOnlyList<DocSection> Sections, string Raw)
{
    public DocSection? Section(string heading) => Sections.FirstOrDefault(s => s.Heading == heading);

    /// <summary>
    /// The lines between the title and the first section: other titles for some results, each in a block of its own
    /// ("::: variant vsync", "# V-Sync is forced on for every game", ":::"), for a check whose results are not all about
    /// the same thing. Empty on most pages.
    /// </summary>
    public string OtherTitles { get; init; } = "";
}

public sealed record DocSection(string Heading, string Body);

/// <summary>
/// Fixed headings per language, in the order the files have them. "What we found" is generated and must not be
/// hand-written. The app shows the sections in another order (<see cref="FindingShown"/>, <see cref="TweakShown"/>).
/// </summary>
public static class DocHeadings
{
    public static readonly IReadOnlyDictionary<string, string[]> FindingRequired = new Dictionary<string, string[]>
    {
        ["en"] = ["Summary", "Why it matters", "How we detected it", "How to fix", "How to check the fix"],
        ["de"] = ["Zusammenfassung", "Warum das wichtig ist", "Wie wir es erkennen", "So behebst du es", "So prüfst du die Behebung"],
    };

    /// <summary>"How to fix" and "How to check the fix" on a result that is no problem: a note has nothing to repair.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> NoteShown = new Dictionary<string, string[]>
    {
        ["en"] = ["What you can do", "How to check"],
        ["de"] = ["Was du tun kannst", "So prüfst du es"],
    };

    /// <summary>The headings the steps of a result can stand under, whatever its state: one of them is on the page it shows.</summary>
    public static IReadOnlyCollection<string> Steps(string lang) => [FindingRequired[lang][3], NoteShown[lang][0]];

    /// <summary>The one sentence a page has where a result asks for nothing: a passed check then goes without the section.</summary>
    public static readonly IReadOnlyDictionary<string, string> NothingToDo = new Dictionary<string, string> { ["en"] = "Nothing to do.", ["de"] = "Nichts zu tun." };

    public static readonly IReadOnlyDictionary<string, string> Sources = new Dictionary<string, string> { ["en"] = "Sources", ["de"] = "Quellen" };

    public static readonly IReadOnlyDictionary<string, string> Generated = new Dictionary<string, string> { ["en"] = "What we found", ["de"] = "Was wir gefunden haben" };

    public static readonly IReadOnlyDictionary<string, string[]> TweakRequired = new Dictionary<string, string[]>
    {
        ["en"] = ["Summary", "How it works", "Why it can help", "Evidence", "Trade-offs & risks", "When not to use it"],
        ["de"] = ["Zusammenfassung", "So funktioniert es", "Warum es helfen kann", "Belege", "Nachteile & Risiken", "Wann du es nicht nutzen solltest"],
    };

    public static readonly IReadOnlyDictionary<string, string> GeneratedChanges = new Dictionary<string, string> { ["en"] = "What changes", ["de"] = "Was sich ändert" };
    public static readonly IReadOnlyDictionary<string, string> GeneratedUndo = new Dictionary<string, string> { ["en"] = "Undo", ["de"] = "Rückgängig machen" };

    public static string Summary(string lang) => FindingRequired[lang][0];

    /// <summary>
    /// A result page as the reader needs it: what to do comes right after what was found, how the check works goes last
    /// (the reader passed 220 words before the first step). Sources end every page.
    /// </summary>
    public static IReadOnlyList<string> FindingShown(string lang) => Pick(FindingRequired[lang], 0, 3, 4, 1, 2);

    /// <summary>A tweak page: what you notice and when to leave it alone before the mechanism; the exact values come after it.</summary>
    public static IReadOnlyList<string> TweakShown(string lang) => Pick(TweakRequired[lang], 0, 4, 5, 2, 3, 1);

    private static string[] Pick(string[] headings, params int[] order) => [.. order.Select(i => headings[i])];
}

public static partial class DocStore
{
    public static readonly string[] Languages = ["en", "de"];

    /// <summary>
    /// The goals a "::: goal" block can name (<see cref="Profiles.UsageProfile.Goal"/>). Text for another goal than the
    /// active profile's is left out; where no profile is known (the search index, the report), the gaming text shows.
    /// </summary>
    public static readonly string[] Goals = [DefaultGoal, "everyday", "battery", "quiet"];

    public const string DefaultGoal = "gaming";

    private static readonly Dictionary<string, DocPage?> Cache = [];
    private static readonly Lock Gate = new();

    private const string EnglishPages = "Catalog.Docs.en.";

    /// <summary>The ids of all explanation pages.</summary>
    public static IReadOnlySet<string> Ids { get; } = CatalogData.ResourceNames(EnglishPages)
        .Where(n => n.EndsWith(".md", StringComparison.Ordinal)).Select(n => n[EnglishPages.Length..^".md".Length]).ToHashSet(StringComparer.Ordinal);

    /// <summary>The page in <paramref name="lang"/>, else the English one (a page not translated yet).</summary>
    public static DocPage? GetOrEnglish(string id, string lang) => Get(id, lang) ?? Get(id, "en");

    public static DocPage? Get(string id, string lang)
    {
        var key = $"{lang}/{id}";
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var resource = $"Catalog.Docs.{lang}.{id}.md";
            var page = CatalogData.ResourceNames(resource).Any() ? Parse(id, lang, CatalogData.ReadResourceText(resource)) : null;
            Cache[key] = page;
            return page;
        }
    }

    public static DocPage Parse(string id, string lang, string markdown)
    {
        var text = Include(markdown.Replace("\r\n", "\n"), lang);
        var title = "";
        var sections = new List<DocSection>();
        var otherTitles = new StringBuilder();
        string? heading = null;
        var body = new StringBuilder();
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("# ", StringComparison.Ordinal) && title.Length == 0)
            {
                title = line[2..].Trim();
                continue;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (heading is not null) sections.Add(new DocSection(heading, body.ToString().Trim()));
                heading = line[3..].Trim();
                body.Clear();
                continue;
            }
            if (heading is not null) body.AppendLine(line);
            else if (title.Length > 0) otherTitles.AppendLine(line);
        }
        if (heading is not null) sections.Add(new DocSection(heading, body.ToString().Trim()));
        return new DocPage(id, lang, title, sections, markdown) { OtherTitles = otherTitles.ToString().Trim() };
    }

    /// <summary>The page's title for this result: the one in a block that fits it (<see cref="DocPage.OtherTitles"/>), else the page's own.</summary>
    public static string Title(DocPage page, Finding finding)
    {
        var other = page.OtherTitles.Length == 0 ? null
            : ApplyBlocks(page.OtherTitles, finding).Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim();
        return Substitute(other ?? page.Title, finding.Params);
    }

    /// <summary>
    /// Text several pages share word for word (the recovery key step before a BIOS change) stands once, in
    /// "shared.&lt;name&gt;.md": "::: include recoveryKey 3 4" puts it there and gives its marks [$1] and [$2] the page's
    /// own source numbers. "::: include menuPath SecureBoot" puts the word in for $name, so one text serves every setting.
    /// Done when a page is read, so the lint sees the text the reader sees.
    /// </summary>
    private static string Include(string text, string lang) =>
        IncludeRegex().Replace(text, m =>
        {
            var shared = Shared(m.Groups[1].Value, lang);
            var numbers = m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            shared = SharedSourceRegex().Replace(shared, s => $"[{numbers[int.Parse(s.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) - 1]}]");
            return m.Groups[3].Success ? shared.Replace("$name", m.Groups[3].Value, StringComparison.Ordinal) : shared;
        });

    private static string Shared(string name, string lang) => CatalogData.ReadResourceText($"Catalog.Docs.{lang}.shared.{name}.md").Replace("\r\n", "\n").Trim();

    [GeneratedRegex(@"^::: include (\w+)((?: \d+)*)(?: ([A-Za-z]\w*))?[ \t]*$", RegexOptions.Multiline)]
    private static partial Regex IncludeRegex();

    [GeneratedRegex(@"\[\$(\d)\]")]
    private static partial Regex SharedSourceRegex();

    /// <summary>The page's sections in the order the app shows them; one with another heading keeps its place before the sources.</summary>
    private static IEnumerable<DocSection> InOrder(DocPage page, IReadOnlyList<string> shown)
    {
        var sources = DocHeadings.Sources[page.Language];
        return page.Sections.OrderBy(s => s.Heading == sources ? shown.Count + 1 : shown.IndexOf(s.Heading) is >= 0 and var i ? i : shown.Count);
    }

    private static int IndexOf(this IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i] == value) return i;
        return -1;
    }

    /// <summary>
    /// The finding with the values a page can use in its language: a value the scan stores as a label key gets its words
    /// ("Del or F2"), "fix" says whether the row has a Fix button, and a result without the common values (a check that
    /// threw) counts as "encryption unknown": the page then warns instead of staying silent about the recovery key.
    /// </summary>
    private static Finding ForPage(DocPage page, Finding finding, bool? hasFix)
    {
        var values = new Dictionary<string, string>(finding.Params, StringComparer.Ordinal);
        foreach (var name in CommonParams.Worded)
            if (values.TryGetValue(name, out var value)) values[name] = Labels.Current.Value(page.Language, value);
        if (!values.ContainsKey(CommonParams.Encrypted)) values[CommonParams.EncryptionUnknown] = "yes";
        values["fix"] = hasFix ?? finding.Fix is not null ? "yes" : "";
        return finding with { Params = values };
    }

    /// <summary>
    /// Builds the final Markdown for a finding: applies ":::variant x", ":::if param" and ":::goal x" blocks and {{param}}
    /// placeholders, inserts the generated "What we found" section after the summary and puts the steps right behind it.
    /// </summary>
    /// <param name="goal">The active profile's goal: an office PC gets no sentences about frame rates.</param>
    /// <param name="hasFix">The row shows a Fix button, which the page then names; null: when the finding brings its own fix.</param>
    public static string RenderFinding(DocPage page, Finding finding, Labels labels, string goal = DefaultGoal, bool? hasFix = null)
    {
        finding = ForPage(page, finding, hasFix);
        var (fix, check, note) = (DocHeadings.FindingRequired[page.Language][3], DocHeadings.FindingRequired[page.Language][4], DocHeadings.NoteShown[page.Language]);
        var problem = finding.Status == FindingStatus.Problem;
        var steps = page.Section(fix) is { } todo ? Steps(page.Language, todo.Body, finding, goal) : "";
        // Only what was changed can be checked: nothing after a passed check, an unread result or a note that asks for nothing.
        var checks = problem || finding.Status == FindingStatus.Info && !AsksNothing(steps, page.Language);
        var sb = new StringBuilder();
        foreach (var section in InOrder(page, DocHeadings.FindingShown(page.Language)))
        {
            var body = section.Heading == fix ? steps : section.Heading == check && !checks ? "" : Text(section.Body, finding, goal);
            if (body.Length == 0) continue;
            var heading = problem ? section.Heading : section.Heading == fix ? note[0] : section.Heading == check ? note[1] : section.Heading;
            sb.Append("## ").AppendLine(heading).AppendLine().AppendLine(body).AppendLine();
            if (section.Heading == DocHeadings.Summary(page.Language) && finding.Facts.Count > 0)
            {
                sb.Append("## ").AppendLine(DocHeadings.Generated[page.Language]).AppendLine();
                Fact? above = null;
                foreach (var fact in finding.Facts)
                {
                    if (fact.InList && above?.LabelKey != fact.LabelKey) sb.Append("- **").Append(labels.Get(page.Language, fact.LabelKey)).AppendLine(":**");
                    sb.Append("- ");
                    if (!fact.InList) sb.Append("**").Append(labels.Get(page.Language, fact.LabelKey)).Append(":** ");
                    sb.AppendLine(labels.Value(page.Language, fact.Value));
                    above = fact;
                }
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    /// <summary>What the reader can do about a result, by hand: the steps as the page has them on a row without a Fix button (a report).</summary>
    public static string Steps(DocPage page, Finding finding, string goal = DefaultGoal)
    {
        finding = ForPage(page, finding, hasFix: false);
        var steps = page.Section(DocHeadings.FindingRequired[page.Language][3]) is { } todo ? Steps(page.Language, todo.Body, finding, goal) : "";
        return AsksNothing(steps, page.Language) ? "" : steps;
    }

    /// <summary>
    /// What the reader can do about a result. The steps are written for the problem: a passed check has none unless the page
    /// has a text of its own for it, and a result that could not be read first says how to get an answer and gives the
    /// steps only for the case that the reader finds the problem ("shared.unread.md").
    /// </summary>
    private static string Steps(string lang, string section, Finding finding, string goal)
    {
        var text = Text(section, finding, goal);
        if (finding.Status is FindingStatus.Problem or FindingStatus.Info) return text;
        var nothing = AsksNothing(text, lang);
        var own = !nothing && HasOwnText(section, finding.Status);
        if (own || finding.Status != FindingStatus.Unknown) return own ? text : "";
        var values = new Dictionary<string, string>(finding.Params, StringComparer.Ordinal) { ["steps"] = nothing ? "" : "yes" };
        var unread = Text(Shared("unread", lang), finding with { Params = values }, goal);
        return nothing ? unread : unread + "\n\n" + text;
    }

    private static bool AsksNothing(string text, string lang) => text.Length == 0 || text == DocHeadings.NothingToDo[lang];

    /// <summary>
    /// The section has a block made for this state: it names the state without the problem, and for an unread result without
    /// the passed check too (a block for both only says that there is nothing to do).
    /// </summary>
    internal static bool HasOwnText(string section, FindingStatus status) =>
        StatusRegex().Matches(section).Select(m => m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries)).Any(names =>
            names.Contains(status.ToString(), StringComparer.OrdinalIgnoreCase) && !names.Contains(nameof(FindingStatus.Problem), StringComparer.OrdinalIgnoreCase)
            && (status != FindingStatus.Unknown || !names.Contains(nameof(FindingStatus.Ok), StringComparer.OrdinalIgnoreCase)));

    [GeneratedRegex(@"^[ \t]*:::[ \t]*status[ \t]+(.+?)[ \t]*$", RegexOptions.Multiline)]
    private static partial Regex StatusRegex();

    private static string Text(string body, Finding finding, string goal) => Substitute(ApplyBlocks(body, finding, goal), finding.Params).Trim();

    /// <summary>
    /// Tweak page: inserts the generated "What changes" (exact targets, current -> new) after the explanation of how it
    /// works and the generated "Undo" before the sources, so text and behavior cannot drift apart. What the reader will
    /// notice comes right after the summary: registry values are for the few who look for them.
    /// </summary>
    /// <param name="valuesFirst">The exact values right after the summary, for who came for them; else where the explanation gets to them.</param>
    /// <param name="withoutSummary">Something above the page says it already.</param>
    public static string RenderTweak(DocPage page, IReadOnlyList<Actions.ChangeLine> changes, IReadOnlyList<string> notes, string undoText,
        IReadOnlyDictionary<string, string>? values = null, bool valuesFirst = false, bool withoutSummary = false)
    {
        var lang = page.Language;
        var dummy = new Finding { Id = page.Id, Kind = FindingKind.Finding, Status = FindingStatus.Info, Params = values ?? new Dictionary<string, string>() };
        var sb = new StringBuilder();
        void Generated(string heading, Action body)
        {
            sb.Append("## ").AppendLine(heading).AppendLine();
            body();
            sb.AppendLine();
        }
        var sourcesHeading = DocHeadings.Sources[lang];
        var shown = DocHeadings.TweakShown(lang);
        // A page without the section before it (a test's short one) still lists what changes.
        var changesAfter = valuesFirst && page.Section(shown[0]) is not null ? shown[0] : page.Section(shown[^1]) is not null ? shown[^1] : page.Sections.LastOrDefault(s => s.Heading != sourcesHeading)?.Heading;
        foreach (var section in InOrder(page, shown))
        {
            if (section.Heading == sourcesHeading)
                Generated(DocHeadings.GeneratedUndo[lang], () => sb.AppendLine(undoText));
            var body = Substitute(ApplyBlocks(section.Body, dummy), dummy.Params).Trim();
            if (body.Length > 0 && !(withoutSummary && section.Heading == DocHeadings.Summary(lang))) sb.Append("## ").AppendLine(section.Heading).AppendLine().AppendLine(body).AppendLine();
            if (section.Heading == changesAfter)
            {
                Generated(DocHeadings.GeneratedChanges[lang], () =>
                {
                    // "from Power saver to Tunero Gaming" reads as one change; a value that already is the target says so.
                    var labels = Labels.Current;
                    var (from, to, already, keeps) = (labels.Get(lang, "change.from"), labels.Get(lang, "change.to"), labels.Get(lang, "change.already"), labels.Get(lang, "change.keeps"));
                    var (now, original, sets) = (labels.Get(lang, "change.now"), labels.Get(lang, "change.original"), labels.Get(lang, "change.sets"));
                    foreach (var c in changes)
                    {
                        string before = labels.Display(lang, c.Before), after = labels.Display(lang, c.After);
                        sb.Append("- `").Append(c.Label is { } label ? labels.Render(lang, label) : c.Target).Append("`: ");
                        if (c.Kept) sb.Append(keeps).Append(" **").Append(after).AppendLine("**");
                        // Changed by this app: both values, and what it wrote where something else changed it since.
                        else if (c.Original is { } was)
                        {
                            sb.Append(now).Append(c.Unchanged ? $" **{after}**" : $" {before}").Append(", ").Append(original).Append(' ').Append(labels.Display(lang, was));
                            if (!c.Unchanged) sb.Append(", ").Append(sets).Append($" **{after}**");
                            sb.AppendLine();
                        }
                        else if (c.Unchanged) sb.Append(already).Append(" **").Append(after).AppendLine("**");
                        else sb.Append(from).Append(' ').Append(before).Append(' ').Append(to).Append(" **").Append(after).AppendLine("**");
                    }
                    foreach (var n in notes) sb.Append("- ").AppendLine(n);
                });
            }
        }
        if (!page.Sections.Any(s => s.Heading == sourcesHeading)) Generated(DocHeadings.GeneratedUndo[lang], () => sb.AppendLine(undoText));
        return sb.ToString();
    }

    public static string Summary(DocPage page, Finding finding, string goal = DefaultGoal)
    {
        finding = ForPage(page, finding, null);
        return Text(page.Section(DocHeadings.Summary(page.Language))?.Body ?? "", finding, goal);
    }

    /// <summary>
    /// Keeps ":::variant v" blocks only for the finding's variant, ":::if p" only when param p is non-empty and ":::goal g"
    /// only when the text is made for one of the named goals.
    /// </summary>
    public static string ApplyBlocks(string body, Finding finding, string goal = DefaultGoal)
    {
        var sb = new StringBuilder();
        var keep = new Stack<bool>();
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.StartsWith(":::", StringComparison.Ordinal))
            {
                var directive = trimmed[3..].Trim();
                // Keep block boundaries as paragraph breaks, so conditional text never runs into the paragraph before it.
                if (keep.Count == 0 || keep.Peek()) sb.AppendLine();
                if (directive.Length == 0)
                {
                    if (keep.Count > 0) keep.Pop();
                    continue;
                }
                var parts = directive.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var arg = parts.Length > 1 ? parts[1] : "";
                var parentKeep = keep.Count == 0 || keep.Peek();
                var cond = parts[0] switch
                {
                    "variant" => arg.Split(',', StringSplitOptions.TrimEntries).Contains(finding.Variant ?? "default"),
                    "status" => arg.Split(',', StringSplitOptions.TrimEntries).Contains(finding.Status.ToString(), StringComparer.OrdinalIgnoreCase),
                    "goal" => arg.Split(',', StringSplitOptions.TrimEntries).Contains(goal),
                    "if" => finding.Params.TryGetValue(arg, out var v) && !string.IsNullOrEmpty(v),
                    "ifnot" => !finding.Params.TryGetValue(arg, out var v2) || string.IsNullOrEmpty(v2),
                    _ => true,
                };
                keep.Push(parentKeep && cond);
                continue;
            }
            if (keep.Count == 0 || keep.Peek()) sb.AppendLine(line);
        }
        return sb.ToString();
    }

    public static string Substitute(string text, IReadOnlyDictionary<string, string> values) =>
        PlaceholderRegex().Replace(text, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    internal static partial Regex PlaceholderRegex();
}

/// <summary>Language-neutral labels for generated content (facts, values, statuses): Catalog/Data/labels.json.</summary>
public sealed partial class Labels
{
    private readonly Dictionary<string, Dictionary<string, string>> _byLang;

    /// <summary>The English names that target texts take as a part ("@nvidia.setting.*"), to their label key.</summary>
    private readonly Lazy<Dictionary<string, string>> _named;

    /// <summary>The English "target.*" templates as patterns, the most specific (most fixed text) first.</summary>
    private readonly Lazy<IReadOnlyList<(string Key, Regex Pattern)>> _targets;

    private Labels(Dictionary<string, Dictionary<string, string>> byLang)
    {
        _byLang = byLang;
        _named = new(() => (_byLang.TryGetValue("en", out var en) ? en : [])
            .Where(kv => kv.Key.StartsWith("nvidia.setting.", StringComparison.Ordinal))
            .GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key));
        _targets = new(() => (_byLang.TryGetValue("en", out var en) ? en : [])
            .Where(kv => kv.Key.StartsWith("target.", StringComparison.Ordinal))
            .OrderByDescending(kv => Placeholder().Replace(kv.Value, "").Length)
            .Select(kv => (kv.Key, new Regex("^" + EscapedPlaceholder().Replace(Regex.Escape(kv.Value), "(?<p$1>.+?)") + "$", RegexOptions.CultureInvariant)))
            .ToList());
    }

    /// <summary>
    /// A change target in a language: its "target.*" template with the parts filled in ("Dienst Spooler (Starttyp)"),
    /// or the text itself for a target without a key (a registry path). A missing template falls back to English.
    /// </summary>
    public string Render(string lang, Actions.TargetText target)
    {
        if (target.Key is null) return target.Args.Count > 0 ? target.Args[0] : "";
        // A part that is itself a label ("@nvidia.setting.007BA09E") is said in the language too.
        var args = target.Args.Select(a => a.StartsWith('@') && Has(lang, a[1..]) ? Get(lang, a[1..]) : a).ToList();
        return Placeholder().Replace(Get(lang, target.Key), p => int.Parse(p.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) is var i && i < args.Count ? args[i] : p.Value);
    }

    /// <summary>
    /// A target only known as English text in the UI language ("Service Spooler (start type)" becomes "Dienst Spooler
    /// (Starttyp)"): backups and change logs written before targets carried their label key (1.0.0 and older). A
    /// "target.*" template is matched as a pattern; registry paths and targets without a template stay as they are.
    /// </summary>
    public string Target(string lang, string target)
    {
        if (lang == "en" || !_byLang.TryGetValue(lang, out var local)) return target;
        foreach (var (key, pattern) in _targets.Value)
            if (local.TryGetValue(key, out var template) && pattern.Match(target) is { Success: true } m)
                return Placeholder().Replace(template, p => Part(m.Groups["p" + p.Groups[1].Value].Value));
        return target;

        // A part that is a label in English (an NVIDIA setting's name) in the language too.
        string Part(string english) => _named.Value.TryGetValue(english, out var key) && local.TryGetValue(key, out var text) ? text : english;
    }

    [GeneratedRegex(@"\{(\d)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\\\{(\d)\}")]
    private static partial Regex EscapedPlaceholder();

    private static readonly Lazy<Labels> Lazy = new(() =>
    {
        var texts = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(CatalogData.ReadResourceText("Catalog.Data.labels.json")) ?? [];
        // The leftovers of other tools keep their two texts beside the value they are about.
        foreach (var (lang, key, text) in CatalogData.Current.Leftovers.Labels())
            if (texts.TryGetValue(lang, out var map)) map[key] = text;
        return new Labels(texts);
    });

    public static Labels Current => Lazy.Value;

    public IReadOnlyCollection<string> Keys(string lang) => _byLang.TryGetValue(lang, out var d) ? d.Keys : [];

    public bool Has(string lang, string key) => _byLang.TryGetValue(lang, out var d) && d.ContainsKey(key);

    public string Get(string lang, string key) =>
        _byLang.TryGetValue(lang, out var d) && d.TryGetValue(key, out var v) ? v
        : _byLang.TryGetValue("en", out var en) && en.TryGetValue(key, out var e) ? e
        : key;

    /// <summary>"1 value" or "{0} values": the ".one" label for a count of 1.</summary>
    private string Count(string lang, string key, string count) =>
        count == "1" ? Get(lang, key + ".one") : string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(lang, key), count);

    /// <summary>Stored-value placeholders ("(not set)", "(unavailable)") and stored states ("Disabled") in the UI language.</summary>
    public string Display(string lang, string value) => value switch
    {
        "(not set)" => Get(lang, "value.notSet"),
        "(driver default)" => Get(lang, "value.driverDefault"),
        "(empty)" => Get(lang, "value.empty"),
        "(removed)" => Get(lang, "value.removed"),
        // A large whole number also in hex, as guides and explanation pages write it: "4294967295 (0xFFFFFFFF)".
        _ when value.Length > 4 && ulong.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var big) && big >= 0x10000 =>
            FormattableString.Invariant($"{value} (0x{big:X})"),
        "(unavailable)" or "(unreadable)" => Get(lang, "value.unknown"),
        "(not here)" => Get(lang, "value.notHere"),
        "(nothing to do)" => Get(lang, "value.nothingToDo"),
        // Windows' own power plans, named in the language of the app (PowerSchemeAction)
        _ when value.StartsWith("@plan.", StringComparison.Ordinal) => Value(lang, value),
        // Times and buttons a new power plan takes over (PowerSchemeAction), and a hibernation file with a size or type of its own
        _ when value.StartsWith("@after:", StringComparison.Ordinal) => MainsAndBattery(lang, value[7..], v => After(lang, v)),
        _ when value.StartsWith("@button:", StringComparison.Ordinal) => MainsAndBattery(lang, value[8..], v => Has(lang, "value.button." + v) ? Get(lang, "value.button." + v) : v),
        // A value made of parts, such as a power setting that differs on mains and on battery
        _ when value.StartsWith('@') && value.Contains(PartSeparator) => Value(lang, value),
        "@hibernation:reduced" => Get(lang, "value.hibernationReduced"),
        _ when value.StartsWith("@hibernation:", StringComparison.Ordinal) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(lang, "value.hibernationFile"), value[13..]),
        // A whole registry key (RegistryKeyAction): its size instead of the saved JSON
        _ when value.StartsWith("@regkey:", StringComparison.Ordinal) && value.Split(':') is [_, var values, var keys] =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(lang, "value.regkey"), Count(lang, "value.regkey.values", values), Count(lang, "value.regkey.subkeys", keys)),
        // A deleted startup file (StartupFileMoveAction) and a deleted task without a program (a COM handler)
        _ when value.StartsWith("@file:", StringComparison.Ordinal) && long.TryParse(value.AsSpan(6), out var bytes) =>
            string.Format(System.Globalization.CultureInfo.GetCultureInfo(lang), Get(lang, "value.file"), bytes),
        "@task" => Get(lang, "value.task"),
        // The states actions store ("Disabled", a service's "Manual"), as Windows names them in that language
        _ when Has(lang, "state." + value) => Get(lang, "state." + value),
        _ => value,
    };

    /// <summary>"mains;battery": one value when both are the same.</summary>
    private string MainsAndBattery(string lang, string pair, Func<string, string> show) =>
        pair.Split(';') is [var mains, var battery] && mains != battery
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(lang, "value.onBattery"), show(mains), show(battery))
            : show(pair.Split(';')[0]);

    /// <summary>A time in seconds, 0 for never.</summary>
    private string After(string lang, string seconds) =>
        !uint.TryParse(seconds, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var s) ? seconds
        : s == 0 ? Get(lang, "value.after.never")
        : s % 60 == 0 ? Count(lang, "value.after", (s / 60).ToString(System.Globalization.CultureInfo.InvariantCulture))
        : string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(lang, "value.after.seconds"), s);

    /// <summary>
    /// What a change is about (<see cref="Tweaks.TweakDefinition.Subject"/>): a name as it is, a label key
    /// (<see cref="Tools.PowerChoices.SubjectPrefix"/>) or a template with a name in it (<see cref="Compose"/>).
    /// </summary>
    public string Subject(string lang, string subject) =>
        !subject.StartsWith('@') ? subject
        : subject.Contains(PartSeparator) ? Value(lang, subject)
        : subject.StartsWith(Tools.PowerChoices.SubjectPrefix, StringComparison.Ordinal) ? Get(lang, subject[1..])
        : subject;

    /// <summary>
    /// Values starting with '@' are label keys ("@yes" -> "Yes"/"Ja"); a value from <see cref="Compose"/> fills its
    /// template in the language, and one from <see cref="List"/> resolves each item.
    /// </summary>
    public string Value(string lang, string value)
    {
        if (value.Contains(ItemSeparator)) return string.Join(", ", value.Split(ItemSeparator).Select(item => Value(lang, item)));
        if (!value.StartsWith('@')) return value;
        var cut = value.IndexOf(PartSeparator);
        if (cut < 0) return Get(lang, "value." + value[1..]);
        // A part is a label key only when there is one (a device name could start with '@' too).
        string Part(string p) => p.StartsWith('@') && Has("en", "value." + p[1..]) ? Value(lang, p) : p;
        var parts = value[(cut + 1)..].Split(PartSeparator).Select(p => string.Join(", ", p.Split(PartItemSeparator).Select(Part))).ToList();
        return Placeholder().Replace(Get(lang, "value." + value[1..cut]),
            m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) is var i && i < parts.Count ? parts[i] : m.Value);
    }

    private const char PartSeparator = '\u001F', ItemSeparator = '\u001E', PartItemSeparator = '\u001D';

    /// <summary>
    /// A fact value from a "value.*" template and its parts, so its words follow the UI language ("ramSlotChannel" with
    /// "DIMM_A1", "BANK 0", "A"). A part that is a label key ("@mediaSsd") is resolved too.
    /// </summary>
    public static string Compose(string key, params string[] parts) => "@" + key + PartSeparator + string.Join(PartSeparator, parts);

    /// <summary>One part of <see cref="Compose"/> made of several values, each resolved on its own and joined with ", ". By itself it is no value: <see cref="List"/>.</summary>
    public static string PartList(IEnumerable<string> items) => string.Join(PartItemSeparator, items);

    /// <summary>Several values in one fact, each resolved on its own and joined with ", ".</summary>
    public static string List(IEnumerable<string> items) => string.Join(ItemSeparator, items);

    /// <summary>The "value.*" labels a fact value needs (label checks).</summary>
    public static IEnumerable<string> ValueKeys(string value)
    {
        foreach (var item in value.Split(ItemSeparator))
        {
            if (!item.StartsWith('@')) continue;
            var parts = item[1..].Split(PartSeparator);
            yield return "value." + parts[0];
            foreach (var part in parts.Skip(1).SelectMany(p => p.Split(PartItemSeparator)).Where(p => p.StartsWith('@')))
                yield return "value." + part[1..];
        }
    }
}
