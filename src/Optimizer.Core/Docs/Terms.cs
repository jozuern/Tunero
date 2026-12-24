using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;

namespace Optimizer.Core.Docs;

/// <summary>
/// The words of the explanation pages that not everybody knows ("1 % lows", "MT/s", "CSM"), each with one or two sentences
/// (Data/terms.json). A page marks the first place of each, and the reader opens the sentences there.
/// </summary>
public sealed class TermCatalog
{
    private static readonly Lazy<TermCatalog> Loaded = new(() => CatalogData.ReadTerms());
    private readonly Dictionary<string, Regex> _words = new(StringComparer.Ordinal);

    public static TermCatalog Current => Loaded.Value;

    public List<Term> Terms { get; init; } = [];

    /// <summary>
    /// The terms in a piece of a page's text, in order, each at its first place and only once per page: <paramref name="used"/>
    /// holds the ones the page has shown already. <paramref name="page"/> is the page's id; a term is not marked on the page about it.
    /// </summary>
    public IReadOnlyList<TermPlace> In(string text, string lang, string? page, ISet<string> used)
    {
        var places = new List<TermPlace>();
        foreach (Match m in Words(lang).Matches(text))
        {
            var term = Terms.First(t => t.Forms.TryGetValue(lang, out var forms) && forms.Any(f => IsForm(f, m.Value)));
            if (page is not null && term.Except.Contains(page) || !used.Add(term.Id)) continue;
            places.Add(new TermPlace(m.Index, m.Length, term));
        }
        return places;
    }

    /// <summary>"1 % lows: How fast a game runs in its slowest moments ..." for every term in a short text; null when it has none.</summary>
    public string? Explain(string text, string lang)
    {
        var found = In(text, lang, null, new HashSet<string>(StringComparer.Ordinal));
        return found.Count == 0 ? null : string.Join("\n", found.Select(p => $"{text.Substring(p.Start, p.Length)}: {p.Term.Text[lang]}"));
    }

    /// <summary>Every form as a word of its own: not inside "Secure-Boot-Zertifikate", where only a part would be marked.</summary>
    private Regex Words(string lang)
    {
        lock (_words)
        {
            if (_words.TryGetValue(lang, out var words)) return words;
            var forms = Terms.SelectMany(t => t.Forms.GetValueOrDefault(lang) ?? []).OrderByDescending(f => f.Length).Select(Pattern);
            return _words[lang] = new Regex($@"(?<![\w-])(?:{string.Join('|', forms)})(?![\w-])", RegexOptions.CultureInvariant);
        }
    }

    /// <summary>A form in small letters also stands at the start of a sentence.</summary>
    private static string Pattern(string form) =>
        char.IsLower(form[0]) ? $"[{form[0]}{char.ToUpperInvariant(form[0])}]{Regex.Escape(form[1..])}" : Regex.Escape(form);

    private static bool IsForm(string form, string word) =>
        form.Length == word.Length && string.CompareOrdinal(form, 1, word, 1, form.Length) == 0
        && (form[0] == word[0] || char.IsLower(form[0]) && char.ToUpperInvariant(form[0]) == word[0]);
}

public sealed class Term
{
    public required string Id { get; init; }

    /// <summary>Per language: how the pages write it.</summary>
    public Dictionary<string, List<string>> Forms { get; init; } = [];

    /// <summary>Pages that explain the word themselves or use it for something else.</summary>
    public List<string> Except { get; init; } = [];

    public Dictionary<string, string> Text { get; init; } = [];
}

/// <summary>A term in a piece of text.</summary>
public readonly record struct TermPlace(int Start, int Length, Term Term);
