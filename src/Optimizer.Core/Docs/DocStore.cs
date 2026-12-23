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
}

public sealed record DocSection(string Heading, string Body);

/// <summary>Fixed headings per language, in this order. "What we found" is generated and must not be hand-written.</summary>
public static class DocHeadings
{
    public static readonly IReadOnlyDictionary<string, string[]> FindingRequired = new Dictionary<string, string[]>
    {
        ["en"] = ["Summary", "Why it matters", "How we detected it", "How to fix", "How to check the fix"],
        ["de"] = ["Zusammenfassung", "Warum das wichtig ist", "Wie wir es erkennen", "So behebst du es", "So prüfst du die Behebung"],
    };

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
}

public static partial class DocStore
{
    public static readonly string[] Languages = ["en", "de"];

    private static readonly Dictionary<string, DocPage?> Cache = [];
    private static readonly Lock Gate = new();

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
        var text = markdown.Replace("\r\n", "\n");
        var title = "";
        var sections = new List<DocSection>();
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
        }
        if (heading is not null) sections.Add(new DocSection(heading, body.ToString().Trim()));
        return new DocPage(id, lang, title, sections, markdown);
    }

    /// <summary>
    /// Builds the final Markdown for a finding: applies ":::variant x" / ":::if param" blocks and {{param}} placeholders,
    /// and inserts the generated "What we found" section after the summary.
    /// </summary>
    public static string RenderFinding(DocPage page, Finding finding, Labels labels)
    {
        var sb = new StringBuilder();
        foreach (var section in page.Sections)
        {
            var body = Substitute(ApplyBlocks(section.Body, finding), finding.Params).Trim();
            if (body.Length == 0) continue;
            sb.Append("## ").AppendLine(section.Heading).AppendLine().AppendLine(body).AppendLine();
            if (section.Heading == DocHeadings.Summary(page.Language) && finding.Facts.Count > 0)
            {
                sb.Append("## ").AppendLine(DocHeadings.Generated[page.Language]).AppendLine();
                foreach (var fact in finding.Facts)
                    sb.Append("- **").Append(labels.Get(page.Language, fact.LabelKey)).Append(":** ").AppendLine(labels.Value(page.Language, fact.Value));
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Tweak page: inserts the generated "What changes" (exact targets, current -> new) after the summary and the
    /// generated "Undo" before the sources, so text and behavior cannot drift apart.
    /// </summary>
    public static string RenderTweak(DocPage page, IReadOnlyList<Actions.ChangeLine> changes, IReadOnlyList<string> notes, string undoText,
        IReadOnlyDictionary<string, string>? values = null)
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
        foreach (var section in page.Sections)
        {
            if (section.Heading == sourcesHeading)
                Generated(DocHeadings.GeneratedUndo[lang], () => sb.AppendLine(undoText));
            var body = Substitute(ApplyBlocks(section.Body, dummy), dummy.Params).Trim();
            if (body.Length == 0) continue;
            sb.Append("## ").AppendLine(section.Heading).AppendLine().AppendLine(body).AppendLine();
            if (section.Heading == DocHeadings.Summary(lang))
            {
                Generated(DocHeadings.GeneratedChanges[lang], () =>
                {
                    // "from Power saver to Tunero Gaming" reads as one change; a value that already is the target says so.
                    var labels = Labels.Current;
                    var (from, to, already) = (labels.Get(lang, "change.from"), labels.Get(lang, "change.to"), labels.Get(lang, "change.already"));
                    foreach (var c in changes)
                    {
                        string before = labels.Display(lang, c.Before), after = labels.Display(lang, c.After);
                        sb.Append("- `").Append(c.Label is { } label ? labels.Render(lang, label) : c.Target).Append("`: ");
                        if (c.Before.Length > 0 && c.Before != "?" && c.Before == c.After) sb.Append(already).Append(" **").Append(after).AppendLine("**");
                        else sb.Append(from).Append(' ').Append(before).Append(' ').Append(to).Append(" **").Append(after).AppendLine("**");
                    }
                    foreach (var n in notes) sb.Append("- ").AppendLine(n);
                });
            }
        }
        if (!page.Sections.Any(s => s.Heading == sourcesHeading)) Generated(DocHeadings.GeneratedUndo[lang], () => sb.AppendLine(undoText));
        return sb.ToString();
    }

    public static string Summary(DocPage page, Finding finding) =>
        Substitute(ApplyBlocks(page.Section(DocHeadings.Summary(page.Language))?.Body ?? "", finding), finding.Params).Trim();

    /// <summary>Keeps ":::variant v" blocks only for the finding's variant, ":::if p" only when param p is non-empty.</summary>
    public static string ApplyBlocks(string body, Finding finding)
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
        new Labels(JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(CatalogData.ReadResourceText("Catalog.Data.labels.json"))
                   ?? []));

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
        // A large whole number also in hex, as guides and explanation pages write it: "4294967295 (0xFFFFFFFF)".
        _ when value.Length > 4 && ulong.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var big) && big >= 0x10000 =>
            FormattableString.Invariant($"{value} (0x{big:X})"),
        "(unavailable)" or "(unreadable)" => Get(lang, "value.unknown"),
        // Windows' own power plans, named in the language of the app (PowerSchemeAction)
        _ when value.StartsWith("@plan.", StringComparison.Ordinal) => Value(lang, value),
        // A whole registry key (RegistryKeyAction): its size instead of the saved JSON
        _ when value.StartsWith("@regkey:", StringComparison.Ordinal) && value.Split(':') is [_, var values, var keys] =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(lang, "value.regkey"), Count(lang, "value.regkey.values", values), Count(lang, "value.regkey.subkeys", keys)),
        // A deleted startup file (StartupFileDeleteAction) and a deleted task without a program (a COM handler)
        _ when value.StartsWith("@file:", StringComparison.Ordinal) && long.TryParse(value.AsSpan(6), out var bytes) =>
            string.Format(System.Globalization.CultureInfo.GetCultureInfo(lang), Get(lang, "value.file"), bytes),
        "@task" => Get(lang, "value.task"),
        // The states actions store ("Disabled", a service's "Manual"), as Windows names them in that language
        _ when Has(lang, "state." + value) => Get(lang, "state." + value),
        _ => value,
    };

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
        var parts = value[(cut + 1)..].Split(PartSeparator).Select(p => p.StartsWith('@') && Has("en", "value." + p[1..]) ? Value(lang, p) : p).ToList();
        return Placeholder().Replace(Get(lang, "value." + value[1..cut]),
            m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) is var i && i < parts.Count ? parts[i] : m.Value);
    }

    private const char PartSeparator = '\u001F', ItemSeparator = '\u001E';

    /// <summary>
    /// A fact value from a "value.*" template and its parts, so its words follow the UI language ("ramSlotChannel" with
    /// "DIMM_A1", "BANK 0", "A"). A part that is a label key ("@mediaSsd") is resolved too.
    /// </summary>
    public static string Compose(string key, params string[] parts) => "@" + key + PartSeparator + string.Join(PartSeparator, parts);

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
            foreach (var part in parts.Skip(1).Where(p => p.StartsWith('@')))
                yield return "value." + part[1..];
        }
    }
}
