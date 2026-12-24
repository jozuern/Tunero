using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;

namespace Optimizer.Core.Tests;

/// <summary>The words the explanation pages explain (Data/terms.json, Docs/Terms.cs).</summary>
public sealed class TermTests
{
    private static readonly TermCatalog Terms = TermCatalog.Current;

    private static string[] Marked(string text, string lang = "en", string? page = null, HashSet<string>? used = null) =>
        [.. Terms.In(text, lang, page, used ?? []).Select(p => text.Substring(p.Start, p.Length))];

    [Fact]
    public void ATermIsMarkedOnceAndAsAWholeWord()
    {
        var used = new HashSet<string>();
        Assert.Equal(["CSM"], Marked("Turn off CSM. Without CSM the PC starts in UEFI mode.", used: used));
        Assert.Empty(Marked("CSM again, in the next paragraph.", used: used));
        // A part of a longer word is another word, and a small letter in the list also matches at the start of a sentence.
        Assert.Empty(Marked("Die Secure-Boot-Zertifikate laufen ab.", "de"));
        Assert.Equal(["Memory integrity"], Marked("Memory integrity costs a few percent."));
        Assert.Empty(Marked("Trim the text."));
        // The longest form wins.
        Assert.Equal(["XMP or EXPO"], Marked("Turn on XMP or EXPO."));
        Assert.Equal(["1-%-Lows"], Marked("Die 1-%-Lows steigen.", "de"));
    }

    [Fact]
    public void APageDoesNotExplainItsOwnSubject()
    {
        Assert.Empty(Marked("Resizable BAR lets the processor reach all video memory.", page: "A.rebar"));
        Assert.Equal(["Resizable BAR"], Marked("Resizable BAR lets the processor reach all video memory.", page: "A.biosAge"));
    }

    [Fact]
    public void AnEffectOfARowIsExplained()
    {
        Assert.StartsWith("1 % lows: How fast", Terms.Explain("FPS, 1 % lows", "en"), StringComparison.Ordinal);
        Assert.StartsWith("1-%-Lows: So schnell", Terms.Explain("FPS, 1-%-Lows", "de"), StringComparison.Ordinal);
        Assert.Null(Terms.Explain("FPS, Latency", "en"));
    }

    /// <summary>At least the ten the pages use most, each complete in both languages, short enough for a tip, and in use.</summary>
    [Fact]
    public void EveryTermIsCompleteAndInUse()
    {
        Assert.True(Terms.Terms.Count >= 10);
        Assert.Equal(Terms.Terms.Count, Terms.Terms.Select(t => t.Id).Distinct().Count());
        foreach (var lang in DocStore.Languages)
        {
            Assert.All(Terms.Terms, t => Assert.True(t.Forms[lang].Count > 0 && t.Text[lang].Length is > 20 and <= 170, $"{lang} {t.Id}"));
            var prefix = $"Catalog.Docs.{lang}.";
            var pages = CatalogData.ResourceNames(prefix).Select(n => n[prefix.Length..^".md".Length]).Where(id => !id.StartsWith("shared.", StringComparison.Ordinal))
                .ToDictionary(id => id, id => Plain(DocStore.Get(id, lang)!.Raw));
            var used = pages.SelectMany(p => Terms.In(p.Value, lang, p.Key, new HashSet<string>())).Select(p => p.Term.Id).ToHashSet();
            Assert.Empty(Terms.Terms.Select(t => t.Id).Except(used).Select(id => $"{lang} {id}"));
            Assert.Empty(Terms.Terms.SelectMany(t => t.Except).Except(pages.Keys));
        }
    }

    /// <summary>One word, one meaning.</summary>
    [Fact]
    public void NoFormBelongsToTwoTerms()
    {
        foreach (var lang in DocStore.Languages)
        {
            var forms = Terms.Terms.SelectMany(t => t.Forms[lang]).ToList();
            Assert.Equal(forms.Count, forms.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    /// <summary>What the app marks: no headings, bold text, code and sources.</summary>
    private static string Plain(string page) =>
        Regex.Replace(Regex.Replace(page, @"(?s)\n## (Sources|Quellen).*", ""), @"\*\*.*?\*\*|`[^`]*`|(?m:^#.*$)", " ");
}
