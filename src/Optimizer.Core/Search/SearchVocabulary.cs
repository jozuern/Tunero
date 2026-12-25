using System.Text.RegularExpressions;

namespace Optimizer.Core.Search;

/// <summary>
/// What the words of a query mean (Catalog/Data/search.json): which ones can go ("why is my pc so slow"), and which ones
/// say the same ("turn off", "disable", "ausschalten"). Titles and keywords stay as they are written.
/// </summary>
public sealed partial class SearchVocabulary
{
    private readonly HashSet<string> _fillers;

    /// <summary>A word to its whole family, the word that stands for it first.</summary>
    private readonly Dictionary<string, string[]> _families = new(StringComparer.Ordinal);

    /// <summary>Spellings of several words and the one word they become, longest first ("windows update" before "windows").</summary>
    private readonly (string Phrase, string Word)[] _joins;

    public SearchVocabulary(IEnumerable<string> fillers, IEnumerable<IReadOnlyList<string>> families)
    {
        _fillers = fillers.Select(SearchEngine.Normalize).ToHashSet(StringComparer.Ordinal);
        var joins = new List<(string Phrase, string Word)>();
        foreach (var family in families)
        {
            var words = family.Select(SearchEngine.Normalize).ToList();
            var single = words.Where(w => !w.Contains(' ')).Distinct().ToArray();
            foreach (var word in single) _families[word] = single;
            joins.AddRange(words.Where(w => w.Contains(' ')).Select(w => ($" {w} ", $" {single[0]} ")));
        }
        _joins = [.. joins.OrderByDescending(j => j.Phrase.Length)];
    }

    public static SearchVocabulary Current => LazyCurrent.Value;

    private static readonly Lazy<SearchVocabulary> LazyCurrent = new(() =>
        new(SearchEngine.SearchWords.Current.Fillers.Values.SelectMany(f => f), SearchEngine.SearchWords.Current.Families));

    /// <summary>
    /// The words of a normalized text that have to match: a number split from its unit ("144hz"), spellings of several words
    /// joined ("wi fi"), filler words and plain numbers left out while another word is left.
    /// </summary>
    public string[] Terms(string normalized)
    {
        if (normalized.Length == 0) return [];
        var words = Join($" {normalized} ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var left = Array.FindAll(words, w => !_fillers.Contains(w) && !w.All(char.IsAsciiDigit));
        return left.Length > 0 ? left : words;
    }

    /// <summary>A normalized text, with a space on each side, in the spelling the words of a query get: "usb stick" as "usbstick".</summary>
    public string Join(string text)
    {
        text = Unit().Replace(text, "$1 $2");
        foreach (var (phrase, word) in _joins)
            if (text.Contains(phrase, StringComparison.Ordinal)) text = text.Replace(phrase, word, StringComparison.Ordinal);
        return text;
    }

    /// <summary>One form for everything that says the same: "Fan is too loud", "loud fan" and "fan noise" are equal in it.</summary>
    public string Canonical(string[] terms) =>
        string.Join(' ', terms.Select(t => _families.TryGetValue(t, out var family) ? family[0] : t).Distinct().Order(StringComparer.Ordinal));

    /// <summary>
    /// The words that count as <paramref name="term"/>, itself included. The last word of a query may still be typed: from its
    /// fourth letter on, "deakt" counts as "deaktivieren".
    /// </summary>
    public IReadOnlyList<string> Family(string term, bool last)
    {
        if (_families.TryGetValue(term, out var family)) return family;
        return last && term.Length >= 4 ? _families.Where(f => f.Key.StartsWith(term, StringComparison.Ordinal)).SelectMany(f => f.Value).Distinct().ToList() : [];
    }

    /// <summary>Whether a family holds this word.</summary>
    public bool Knows(string word) => _families.ContainsKey(word);

    [GeneratedRegex(@"(?<= )(\d+)(hz|gb|tb|mb|fps|ms|mhz|ghz)(?= )")]
    private static partial Regex Unit();
}
