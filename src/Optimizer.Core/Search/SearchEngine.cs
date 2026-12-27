using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Search;

/// <summary>
/// Page is a page of the app or a group of the Tweaks page, Game an installed game, and WindowsSetting a page of Windows
/// Settings: Windows has the switch, Tunero only opens the page.
/// </summary>
public enum SearchKind { Tweak, Finding, DebloatApp, InstalledProgram, Service, ScheduledTask, StartupEntry, AppInstall, Tool, Setting, NotIncluded, Symptom, Page, Game, WindowsSetting }

/// <param name="Page">The page key as the --page switch takes it (Tweaks, Network, Advisor, Overview and so on).</param>
/// <param name="ItemId">What the page selects: a tweak or finding id (as --select takes it), a package, service or task
/// name, a startup entry key, an installed program's key, a game's key; for pages, tools and settings the resource key of
/// the title; for a symptom, a Windows setting and what the app leaves out its id.</param>
/// <param name="Url">A page outside the app (docs/not-included.md for <see cref="SearchKind.NotIncluded"/>, the address in
/// Windows Settings for <see cref="SearchKind.WindowsSetting"/>), else null.</param>
public sealed record SearchResult(SearchKind Kind, string Page, string? ItemId, string Title, string Snippet, int Score, string? Url);

/// <summary>One thing the search can find, in the language of the UI.</summary>
/// <param name="Keywords">Ids, registry value names, service names and synonyms: matched, never shown.</param>
public sealed record SearchItem(SearchKind Kind, string Page, string? ItemId, string Title, string Snippet, IReadOnlyList<string> Keywords, string? Url = null)
{
    /// <summary>The keywords somebody wrote for the search. A query that says the same as one of them means this item (null: all keywords).</summary>
    public IReadOnlyList<string>? Phrases { get; init; }

    /// <summary>Where in the registry a tweak writes: a location pasted into the search finds it.</summary>
    public IReadOnlyList<RegistryTarget> Registry { get; init; } = [];

    /// <summary>
    /// The scheduled tasks a tweak turns on or off, with their whole path: pasted into the search it finds the tweak. The path
    /// is no keyword, or "windows" would find every tweak with a task of Windows.
    /// </summary>
    public IReadOnlyList<string> Tasks { get; init; } = [];
}

/// <summary>What the results of <see cref="SearchEngine.Find"/> are.</summary>
public enum SearchMatch
{
    /// <summary>Nothing fits, not even roughly.</summary>
    None,

    /// <summary>Every word of the query matches.</summary>
    Found,

    /// <summary>Nothing matches every word: a typing error corrected, or what matches most of the words.</summary>
    Closest,

    /// <summary>A registry value no tweak writes: the tweaks that write another value of its key.</summary>
    SameRegistryKey,

    /// <summary>A registry value no tweak writes, in a key none of them writes to.</summary>
    UnknownRegistryValue,
}

public sealed record SearchAnswer(SearchMatch Match, IReadOnlyList<SearchResult> Results);

/// <summary>
/// Search over everything the app offers: its pages, catalog tweaks, findings, popular tweaks it leaves out (with the
/// reason), pages of Windows Settings, and lists the pages load at run time (services, tasks, startup entries, apps).
/// Matching ignores case, accents and umlauts ("Ubersicht" finds "Übersicht"), every word of the query that carries meaning
/// must match (<see cref="SearchVocabulary"/>), and titles weigh more than keywords and descriptions. Thread-safe: the lists
/// are immutable snapshots that a refresh swaps as a whole, so a search running on another thread sees either the old or
/// the new list, never half of one.
/// </summary>
public sealed partial class SearchEngine
{
    /// <summary>An item with its texts normalized. Title and keys have a space on each side, so a whole word is found as " word ".</summary>
    private sealed record Indexed(SearchItem Item, string Title, string Id, string Keys, string Snippet, HashSet<string> Phrases, HashSet<string> Verbatim);

    /// <summary>A word of the query as the texts are searched for it.</summary>
    private readonly record struct Term(string Word, string Start, string Whole, string[] Family)
    {
        /// <summary>A short word inside another one is chance ("ram" in "Programme"): it counts from the start of a word only.</summary>
        public string Inside => Word.Length > 3 ? Word : Start;
    }

    /// <summary>Results kept for tweaks the app leaves out, however many other items match.</summary>
    public const int MaxNotIncluded = 3;

    /// <summary>The results <see cref="Find"/> shows when nothing matches every word.</summary>
    private const int MaxClosest = 5;

    /// <summary>From this score on a word matched in the title, a keyword or the id, not only in the description.</summary>
    private const int Named = 15;

    private static SearchVocabulary Vocabulary => SearchVocabulary.Current;

    private Indexed[] _static = [];
    /// <summary>The words of the fixed part's titles and keywords, with how many items have each.</summary>
    private Dictionary<string, int> _words = [];
    private ImmutableDictionary<SearchKind, ImmutableArray<Indexed>> _runtime = ImmutableDictionary<SearchKind, ImmutableArray<Indexed>>.Empty;

    /// <summary>Replaces the fixed part of the index (catalog, tools, settings), for example after a language switch.</summary>
    public void SetStatic(IEnumerable<SearchItem> items)
    {
        var indexed = items.Select(Index).ToArray();
        Volatile.Write(ref _words, KnownWords(indexed));
        Volatile.Write(ref _static, indexed);
    }

    /// <summary>Replaces the items of one kind that a page loaded (services after a refresh, for example).</summary>
    public void UpdateRuntime(SearchKind kind, IEnumerable<SearchItem> items)
    {
        var indexed = items.Select(Index).ToImmutableArray();
        ImmutableInterlocked.AddOrUpdate(ref _runtime, kind, indexed, (_, _) => indexed);
    }

    private IEnumerable<Indexed> Everything => Volatile.Read(ref _static).Concat(Volatile.Read(ref _runtime).Values.SelectMany(v => v));

    /// <summary>What matches every word of the query, best first; for a pasted registry location or task path the tweaks that change it.</summary>
    public IReadOnlyList<SearchResult> Search(string query, int max = 30)
    {
        if (max <= 0) return [];
        if (RegistryQuery.Parse(query) is { } location)
        {
            var writes = Everything.Select(e => (Entry: e, Score: location.Score(e.Item.Registry))).Where(x => x.Score > RegistryQuery.SameKey).ToList();
            if (writes.Count > 0) return Order(writes, max);
            // No tweak writes it, but there can be a reason why ("Win32PrioritySeparation"), or it is the key of a service.
            // Only by exactly that name: the last part of a path is often an everyday word ("Start", "Enabled").
            var name = Normalize(location.Word);
            return Order(Everything.Where(e => IsNamed(e, name)).Select(e => (Entry: e, Score: Named)).ToList(), max);
        }
        if (TasksAt(query) is { Count: > 0 } tasks) return Order(tasks, max);
        var whole = Normalize(query);
        var words = Vocabulary.Terms(whole);
        if (words.Length == 0) return [];
        var terms = TermsOf(words);
        var stripped = string.Join(' ', words);
        var phrase = Vocabulary.Canonical(words);
        return Order(Everything.Select(e => (Entry: e, Score: Score(e, terms, whole, stripped, phrase))).Where(x => x.Score > 0).ToList(), max);
    }

    /// <summary>The tweaks that switch the scheduled task at a pasted path, then the task itself. Task Scheduler writes a backslash in front, guides often do not.</summary>
    private List<(Indexed Entry, int Score)> TasksAt(string query)
    {
        if (!query.Contains('\\', StringComparison.Ordinal)) return [];
        var path = '\\' + query.Trim().Trim('"', '\'').Trim('\\');
        return path.Length == 1 ? []
            : Everything.Where(e => (e.Item.Kind == SearchKind.ScheduledTask ? [e.Item.ItemId ?? ""] : e.Item.Tasks).Any(t => t.EndsWith(path, StringComparison.OrdinalIgnoreCase)))
                .Select(e => (e, e.Item.Kind == SearchKind.ScheduledTask ? RegistryQuery.Key : RegistryQuery.Value)).ToList();
    }

    private static bool IsNamed(Indexed e, string name) =>
        name.Length > 0 && (e.Id.AsSpan(1).SequenceEqual(name) || (e.Item.Kind is SearchKind.NotIncluded or SearchKind.Finding && e.Verbatim.Contains(name)));

    /// <summary>
    /// What <see cref="Search"/> finds, and when that is nothing the closest there is: the same words with a typing error
    /// corrected, else what matches at least half of them.
    /// </summary>
    public SearchAnswer Find(string query, int max = 30)
    {
        if (Search(query, max) is { Count: > 0 } found) return new(SearchMatch.Found, found);
        max = Math.Min(max, MaxClosest);
        if (RegistryQuery.Parse(query) is { } location)
        {
            var neighbors = Order(Everything.Select(e => (Entry: e, Score: location.Score(e.Item.Registry))).Where(x => x.Score > 0).ToList(), max);
            return new(neighbors.Count > 0 ? SearchMatch.SameRegistryKey : SearchMatch.UnknownRegistryValue, neighbors);
        }
        var closest = Closest(Vocabulary.Terms(Normalize(query)), max);
        return new(closest.Count > 0 ? SearchMatch.Closest : SearchMatch.None, closest);
    }

    private IReadOnlyList<SearchResult> Closest(string[] words, int max)
    {
        if (words.Length == 0 || max <= 0) return [];
        var all = Everything.ToList();
        var known = KnownNow();
        var corrected = new List<string>();
        foreach (var term in TermsOf(words))
        {
            if (!all.Any(e => WordScore(e, term) >= Named) && Correct(term.Word, known) is { } better) corrected.AddRange(better);
            else corrected.Add(term.Word);
        }
        if (!corrected.SequenceEqual(words) && Search(string.Join(' ', corrected), max) is { Count: > 0 } meant) return meant;
        // Two words of the query that are one word here: "dunkel modus".
        for (var i = 0; i + 1 < words.Length; i++)
        {
            var joined = words[i] + words[i + 1];
            if (!known.ContainsKey(joined)) continue;
            string[] query = [.. words[..i], joined, .. words[(i + 2)..]];
            if (Search(string.Join(' ', query), max) is { Count: > 0 } hit) return hit;
        }
        if (corrected.Count < 2) return [];
        var terms = TermsOf([.. corrected]);
        var hits = new List<(Indexed Entry, int Score)>();
        foreach (var e in all)
        {
            var (count, sum) = (0, 0);
            foreach (var term in terms)
            {
                var score = WordScore(e, term);
                if (score >= Named) (count, sum) = (count + 1, sum + score);
            }
            // The number of words weighs more than how well each of them matches.
            if (2 * count >= terms.Length) hits.Add((e, 1000 * count + sum));
        }
        return Order(hits, max);
    }

    /// <summary>The words of everything in the index now, counted again only after a part of it changed and not for every key.</summary>
    private Dictionary<string, int> KnownNow()
    {
        var (fixedPart, runtime) = (Volatile.Read(ref _static), Volatile.Read(ref _runtime));
        if (Volatile.Read(ref _known) is { } last && ReferenceEquals(last.Static, fixedPart) && ReferenceEquals(last.Runtime, runtime)) return last.Words;
        var words = KnownWords(fixedPart.Concat(runtime.Values.SelectMany(v => v)));
        Volatile.Write(ref _known, new(fixedPart, runtime, words));
        return words;
    }

    private sealed record Known(Indexed[] Static, ImmutableDictionary<SearchKind, ImmutableArray<Indexed>> Runtime, Dictionary<string, int> Words);

    private Known? _known;

    /// <summary>The words of all titles and keywords, with how many items have each.</summary>
    private static Dictionary<string, int> KnownWords(IEnumerable<Indexed> all)
    {
        var words = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var e in all)
            foreach (var word in (e.Title + e.Keys).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct()) words[word] = words.GetValueOrDefault(word) + 1;
        return words;
    }

    /// <summary>
    /// What an unknown word was probably meant to be: a word with one letter different (the one most items have), the word
    /// without a plural ending, or the two words a compound is made of ("treiberupdate"). Null when none is known.
    /// </summary>
    private static string[]? Correct(string word, Dictionary<string, int> known)
    {
        if (word.Length < 5) return null;
        // An umlaut typed as two letters: "luefter".
        var plain = word.Replace("ae", "a", StringComparison.Ordinal).Replace("oe", "o", StringComparison.Ordinal).Replace("ue", "u", StringComparison.Ordinal);
        if (plain != word && IsKnown(plain)) return [plain];
        if (known.Where(k => IsNear(k.Key, word)).OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key).FirstOrDefault() is { } near) return [near];
        if (Singular(word) is { } singular) return [singular];
        // The longest known ending first.
        for (var at = 4; at <= word.Length - 4; at++)
        {
            if (!IsKnown(word[at..])) continue;
            var first = IsKnown(word[..at]) ? word[..at] : Singular(word[..at]);
            if (first is not null) return [first, word[at..]];
        }
        return null;

        bool IsKnown(string w) => known.ContainsKey(w) || Vocabulary.Knows(w);

        // Also the letters German puts between the parts of a compound: "Grafikkarten-", "Einrichtungs-".
        string? Singular(string w) => PluralEndings.Where(e => w.Length - e.Length >= 4 && w.EndsWith(e, StringComparison.Ordinal)).Select(e => w[..^e.Length]).FirstOrDefault(IsKnown);
    }

    private static readonly string[] PluralEndings = ["n", "s", "e", "en", "er", "es", "ern"];

    /// <summary>The same first letter, and one letter added, missing or wrong, or two neighbors swapped.</summary>
    internal static bool IsNear(string a, string b)
    {
        if (a == b || a.Length == 0 || b.Length == 0 || a[0] != b[0] || Math.Abs(a.Length - b.Length) > 1) return false;
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        var (restA, restB) = (a[i..], b[i..]);
        // One is the other with a letter more at the end.
        if (restA.Length == 0 || restB.Length == 0) return true;
        return restA[1..] == restB[1..] || restA[1..] == restB || restA == restB[1..]
            || (restA.Length > 1 && restB.Length > 1 && restA[0] == restB[1] && restA[1] == restB[0] && restA[2..] == restB[2..]);
    }

    private static List<SearchResult> Order(List<(Indexed Entry, int Score)> found, int max)
    {
        var hits = found.OrderByDescending(x => x.Score).ThenBy(x => Rank(x.Entry.Item.Kind)).ThenBy(x => x.Entry.Item.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        // What the app leaves out stays in view: "defender" matches dozens of services and startup entries, and the
        // reason Defender off is not offered must still show. It comes first when it matches better than the best thing the
        // app offers (the search was probably for it), otherwise after everything the app offers.
        var leftOut = hits.Where(x => x.Entry.Item.Kind == SearchKind.NotIncluded).Take(Math.Min(MaxNotIncluded, max)).ToList();
        var offered = hits.Where(x => x.Entry.Item.Kind != SearchKind.NotIncluded).Take(max - leftOut.Count).ToList();
        var leftOutFirst = leftOut.Count > 0 && (offered.Count == 0 || leftOut[0].Score > offered[0].Score);
        return (leftOutFirst ? leftOut.Concat(offered) : offered.Concat(leftOut))
            .Select(x => new SearchResult(x.Entry.Item.Kind, x.Entry.Item.Page, x.Entry.Item.ItemId, x.Entry.Item.Title, x.Entry.Item.Snippet, x.Score, x.Entry.Item.Url))
            .ToList();
    }

    /// <summary>With the same score: what shows the way (a symptom, a page) before the things on it.</summary>
    private static int Rank(SearchKind kind) => kind switch
    {
        SearchKind.Symptom => 0,
        SearchKind.Page => 1,
        SearchKind.Tool => 2,
        SearchKind.Setting => 3,
        _ => 4,
    };

    private Term[] TermsOf(string[] words) =>
        [.. words.Select((w, i) => new Term(w, " " + w, $" {w} ",
            [.. Vocabulary.Family(w, last: i == words.Length - 1).Concat(OtherForms(w)).Where(f => f != w).Distinct().Select(f => $" {f} ")]))];

    /// <summary>The singular or plural of a word that no family has, as far as the titles and keywords know it: "points" for "point".</summary>
    private IEnumerable<string> OtherForms(string word)
    {
        if (Vocabulary.Knows(word)) return [];
        var known = Volatile.Read(ref _words);
        return PluralEndings.Select(e => word + e)
            .Concat(PluralEndings.Where(e => word.Length - e.Length >= 4 && word.EndsWith(e, StringComparison.Ordinal)).Select(e => word[..^e.Length]))
            .Where(known.ContainsKey);
    }

    /// <summary>
    /// 0 when a word of the query matches nowhere; otherwise higher for matches in the title.
    /// <paramref name="stripped"/> is the query without its filler words, <paramref name="phrase"/> the one form of everything
    /// that says the same.
    /// </summary>
    private static int Score(Indexed e, Term[] terms, string whole, string stripped, string phrase)
    {
        var (score, best) = (0, 0);
        foreach (var term in terms)
        {
            var word = WordScore(e, term);
            if (word == 0) return 0;
            score += word;
            best = Math.Max(best, word);
        }
        // Words that stand only in the reason: "pc langsam" showed why Windows' search index is not turned off, and nothing else.
        if (e.Item.Kind == SearchKind.NotIncluded && best < Named) return 0;
        // Tunero's own answer comes first when it fits about as well: the title of a Windows setting earns nothing extra.
        score += e.Item.Kind == SearchKind.WindowsSetting ? -10 : TitleBonus(e.Title.Trim(), whole, stripped);
        return score + PhraseBonus(e, whole, phrase);
    }

    /// <summary>
    /// A query that says the same as a keyword somebody wrote means this item. For a symptom that settles it: its keywords
    /// are what people come with ("pc slow"), and it shows the way to everything else. Several words exactly as they are
    /// written count more than the same thing said otherwise.
    /// </summary>
    private static int PhraseBonus(Indexed e, string whole, string phrase) =>
        !e.Phrases.Contains(phrase) ? 0
        : e.Item.Kind == SearchKind.Symptom ? 200
        : e.Item.Kind != SearchKind.WindowsSetting && whole.Contains(' ') && e.Verbatim.Contains(whole) ? 120
        : 60;

    private static int TitleBonus(string title, string whole, string stripped) =>
        title == whole || title == stripped ? 100
        : title.StartsWith(whole, StringComparison.Ordinal) || title.StartsWith(stripped, StringComparison.Ordinal) ? 50
        : whole.Contains(' ') && title.Contains(whole, StringComparison.Ordinal) ? 25 : 0;

    /// <summary>
    /// How well one word matches. A whole word beats the start of one: "temp" is a keyword of Cleanup and only the start of
    /// "Template" in a task's title. A key or id matches from the start of a word ("hwsch" finds HwSchMode), never inside
    /// one: "gsync" found "SettingSync" and nothing about G-SYNC. Another word of the same family counts almost as much as
    /// the word itself, but not in the description.
    /// </summary>
    private static int WordScore(Indexed e, in Term term)
    {
        if (e.Title.Contains(term.Whole, StringComparison.Ordinal)) return 35;
        if (e.Keys.Contains(term.Whole, StringComparison.Ordinal)) return 32;
        foreach (var word in term.Family)
            if (e.Title.Contains(word, StringComparison.Ordinal) || e.Keys.Contains(word, StringComparison.Ordinal)) return 31;
        if (e.Title.Contains(term.Start, StringComparison.Ordinal)) return 30;
        if (e.Title.Contains(term.Inside, StringComparison.Ordinal)) return 20;
        if (e.Id.Contains(term.Start, StringComparison.Ordinal) || e.Keys.Contains(term.Start, StringComparison.Ordinal)) return Named;
        return e.Snippet.Contains(term.Inside, StringComparison.Ordinal) ? 5 : 0;
    }

    private static Indexed Index(SearchItem item)
    {
        var title = $" {Normalize(item.Title)} ";
        var keys = $" {Normalize(string.Join(' ', item.Keywords))} ";
        var phrases = (item.Phrases ?? item.Keywords).Select(Normalize).ToList();
        // A query with "usb stick" looks for "usbstick": the keys hold what title and keywords become that way too.
        var joined = new[] { title, keys }.Select(t => (Text: t, Joined: Vocabulary.Join(t))).Where(t => t.Joined != t.Text).Select(t => t.Joined);
        return new(item, title, " " + Normalize(item.ItemId ?? ""), string.Concat(joined.Prepend(keys)), " " + Normalize(item.Snippet),
            phrases.Select(k => Vocabulary.Canonical(Vocabulary.Terms(k))).Where(p => p.Length > 0).ToHashSet(StringComparer.Ordinal), phrases.ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>
    /// Lower case without accents, ß as ss, and everything that is not a letter or digit as one space, so ids,
    /// registry names and paths split into words ("HideFileExt" stays one word, "8.3" becomes "8 3").
    /// </summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = text.Replace("ß", "ss", StringComparison.Ordinal).ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var space = true;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(c);
                space = false;
            }
            else if (!space)
            {
                sb.Append(' ');
                space = true;
            }
        }
        return sb.ToString().TrimEnd();
    }

    // ---------------- items from the catalog ----------------

    /// <summary>Catalog tweaks, findings and the tweaks left out, in <paramref name="lang"/> (English where a page is missing).</summary>
    public static IEnumerable<SearchItem> CatalogItems(TweakCatalog tweaks, NotIncludedCatalog notIncluded, string lang) =>
        TweakItems(tweaks, lang).Concat(ScanTweakItems(lang)).Concat(FindingItems(lang)).Concat(NotIncludedItems(notIncluded, lang));

    /// <summary>Search words by explanation page id, and the pages of the tweaks a scan builds (Catalog/Data/search.json).</summary>
    public sealed class SearchWords
    {
        public Dictionary<string, List<string>> Keywords { get; init; } = [];
        public List<string> ScanTweaks { get; init; } = [];

        /// <summary>Words a query can do without, by language (<see cref="SearchVocabulary"/>).</summary>
        public Dictionary<string, List<string>> Fillers { get; init; } = [];

        /// <summary>Words that count as the same one.</summary>
        public List<List<string>> Families { get; init; } = [];

        public static SearchWords Current => LazyWords.Value;

        private static readonly Lazy<SearchWords> LazyWords = new(() =>
            CatalogData.Parse<SearchWords>(CatalogData.ReadResourceText("Catalog.Data.search.json")) ?? new SearchWords());

        public IReadOnlyList<string> For(string docId) => Keywords.TryGetValue(docId, out var words) ? words : [];
    }

    /// <summary>
    /// The tweaks a scan builds for this PC's devices and games (MSI mode, interrupt affinity, an NVIDIA profile per game):
    /// one entry each, from its page, on Games where they show.
    /// </summary>
    public static IEnumerable<SearchItem> ScanTweakItems(string lang)
    {
        foreach (var docId in SearchWords.Current.ScanTweaks)
            if (DocStore.GetOrEnglish(docId, lang) is { } page)
                yield return new SearchItem(SearchKind.Tweak, "Games", docId, page.Title, Summary(page), [docId, .. SearchWords.Current.For(docId)]) { Phrases = SearchWords.Current.For(docId) };
    }

    public static IEnumerable<SearchItem> TweakItems(TweakCatalog tweaks, string lang)
    {
        foreach (var t in tweaks.Visible)
        {
            var page = DocStore.GetOrEnglish(t.DocId, lang);
            var title = page?.Title ?? t.Id;
            if (t.Subject is { Length: > 0 } subject) title = $"{title}: {subject}";
            yield return new SearchItem(SearchKind.Tweak, PageOf(t.Id), t.Id, title, Summary(page), TweakWords(t))
            {
                Phrases = SearchWords.Current.For(t.DocId),
                Registry = t.Actions.Select(TargetOf).OfType<RegistryTarget>().ToList(),
                Tasks = t.Actions.OfType<ScheduledTaskAction>().Select(a => a.Path).ToList(),
            };
        }
    }

    /// <summary>
    /// The words a tweak is found by besides its title and summary: id, category, subject, the registry value and service
    /// names it works on and the guide words of its page. The Tweaks page's own search box uses them too, so it finds
    /// HwSchMode as the search in the title bar does.
    /// </summary>
    public static List<string> TweakWords(TweakDefinition t)
    {
        var keywords = new List<string> { t.Id, t.Category };
        if (t.Subject is { Length: > 0 }) keywords.Add(t.Subject);
        // What it does, from its id: "disable telemetry" finds "Telemetry to minimum" (privacy.telemetryOff) in every language.
        if (t.Id.EndsWith("Off", StringComparison.Ordinal)) keywords.Add("off");
        else if (t.Id.EndsWith("On", StringComparison.Ordinal)) keywords.Add("enable");
        keywords.AddRange(t.Actions.SelectMany(ActionWords));
        keywords.AddRange(SearchWords.Current.For(t.DocId));
        return keywords;
    }

    /// <summary>
    /// The page a search result for this tweak names and opens: Games for the NVIDIA settings, Tools for the DNS presets (they
    /// are one choice there, not rows of the Tweaks page), the Tweaks page for every other tweak.
    /// </summary>
    public static string PageOf(string tweakId) =>
        tweakId.StartsWith("nvidia.", StringComparison.Ordinal) ? "Games" : tweakId.StartsWith("network.dns.", StringComparison.Ordinal) ? "Tools" : "Tweaks";

    /// <summary>Findings have pages named after their check: A.* are BIOS and hardware advice, P.* protection. Every one shows on the Overview.</summary>
    public static IEnumerable<SearchItem> FindingItems(string lang)
    {
        const string prefix = "Catalog.Docs.en.";
        foreach (var name in CatalogData.ResourceNames(prefix))
        {
            var id = name[prefix.Length..^".md".Length];
            if (!FindingId().IsMatch(id)) continue;
            var page = DocStore.GetOrEnglish(id, lang);
            if (page is null) continue;
            // Whether games with an anti-cheat start is said on their page, the one result that has no place on the Overview.
            yield return new SearchItem(SearchKind.Finding, id == Findings.Checks.GameAccessCheck.Id ? "Games" : "Overview", id,
                Placeholder().Replace(page.Title, "").Trim(), Summary(page), [id, .. SearchWords.Current.For(id)]) { Phrases = SearchWords.Current.For(id) };
        }
    }

    public static IEnumerable<SearchItem> NotIncludedItems(NotIncludedCatalog catalog, string lang) =>
        catalog.Entries.Select(e => new SearchItem(SearchKind.NotIncluded, "Tweaks", e.Id, e.TitleIn(lang), e.ReasonIn(lang), [e.Id, .. e.Keywords],
            string.IsNullOrEmpty(catalog.Url) ? null : catalog.Url));

    /// <summary>
    /// The page's summary as a plain result line. A check's summary holds one text per status or variant (":::" blocks)
    /// and {{placeholders}} for the facts of this PC, which a search result does not have: it shows the text for a
    /// problem when that needs no fact, or else the first sentence on why it matters. The other summaries are results
    /// ("We could not read ..."), which would be untrue for a check that never ran here.
    /// </summary>
    private static string Summary(DocPage? page)
    {
        var body = page?.Section(DocHeadings.Summary(page.Language))?.Body;
        if (string.IsNullOrWhiteSpace(body)) return "";
        var problem = new Finding { Id = page!.Id, Kind = FindingKind.Finding, Status = FindingStatus.Problem, Params = new Dictionary<string, string>() };
        if (FirstComplete(DocStore.ApplyBlocks(body, problem)) is { } text
            && (!body.Contains(":::", StringComparison.Ordinal) || text != FirstComplete(DocStore.ApplyBlocks(body, problem with { Status = FindingStatus.Unknown })))) return text;
        var why = page.Section(DocHeadings.FindingShown(page.Language)[3])?.Body ?? "";
        return FirstComplete(Citation().Replace(DocStore.ApplyBlocks(why, problem), ""), firstSentence: true) ?? "";

        static string? FirstComplete(string text, bool firstSentence = false) => ParagraphBreak().Split(text)
            .Select(p => string.Join(' ', p.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
            .Select(p => firstSentence ? FirstSentence().Match(p).Value : p)
            .FirstOrDefault(p => p.Length > 0 && !p.Contains("{{", StringComparison.Ordinal));
    }

    /// <summary>A {{placeholder}} with the space before it: titles like "BIOS update with microcode {{min}}" lose it.</summary>
    [GeneratedRegex(@"\s*\{\{\w+\}\}")]
    private static partial Regex Placeholder();

    /// <summary>A source mark ("[3]") with the space before it: a result line has no list of sources.</summary>
    [GeneratedRegex(@"\s*\[\d+\]")]
    private static partial Regex Citation();

    /// <summary>Up to the first full stop that ends a sentence.</summary>
    [GeneratedRegex(@"^.*?(?:[.!?](?=\s)|$)")]
    private static partial Regex FirstSentence();

    [GeneratedRegex(@"\r?\n[ \t]*\r?\n")]
    private static partial Regex ParagraphBreak();

    /// <summary>
    /// The names an action works on (registry value and key names, services, tasks): the words people search for. Left
    /// out: the target key and the key removed on undo, which repeat the whole path (every folder in it became a word,
    /// so "windows" or "explorer" listed every tweak below such a key), and the value type and refresh, which are
    /// internal words ("dword", "settings").
    /// </summary>
    private static IEnumerable<string> ActionWords(object action)
    {
        foreach (var p in action.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.PropertyType != typeof(string) || p.GetIndexParameters().Length > 0) continue;
            if (p.Name is nameof(TweakAction.TargetKey) or nameof(RegistryAction.RemoveKeyOnUndo)
                or nameof(RegistryAction.Kind) or nameof(RegistryAction.Notify)) continue;
            if (p.GetValue(action) is not string { Length: > 0 and < 200 } value) continue;
            // A key path contributes its last part ("Advanced"), not every folder above it.
            yield return p.Name == "Path" ? value.TrimEnd('\\').Split('\\')[^1] : value;
        }
    }

    /// <summary>The registry value or key an action works on; a service's start type is one too, and guides give its path.</summary>
    private static RegistryTarget? TargetOf(TweakAction action) => action switch
    {
        RegistryAction a => new(a.Hive, a.Path, a.Name),
        RegistryBitsAction a => new(a.Hive, a.Path, a.Name),
        RegistryBinaryBitsAction a => new(a.Hive, a.Path, a.Name),
        RegistryTokenAction a => new(a.Hive, a.Path, a.Name),
        RegistryKeyAction a => new(a.Hive, a.Path, null),
        ServiceAction a => new(Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{a.Name}", "Start"),
        _ => null,
    };

    [GeneratedRegex(@"^(A\.|F\d+\.|G\.|P\.)[A-Za-z0-9]+$")]
    private static partial Regex FindingId();
}
