using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Tests;

/// <summary>Shared checks for the findings of the advisor and health checks (used with <c>using static</c>).</summary>
internal static class FindingAssert
{
    /// <summary>The one finding <paramref name="check"/> gives for <paramref name="profile"/>.</summary>
    public static Finding One(IFindingCheck check, HardwareProfile profile) => check.Evaluate(profile, CatalogData.Current).Single();

    /// <summary>
    /// The finding has an explanation page in every language that renders without unresolved placeholders or block
    /// markers, and every fact it lists has a label (and, for an "@" value, a value label) in that language: a missing
    /// label would show its raw key in the fact list.
    /// </summary>
    public static void AssertRenders(Finding f)
    {
        foreach (var lang in DocStore.Languages)
        {
            var page = DocStore.Get(f.Id, lang);
            Assert.True(page is not null, $"no {lang} page for {f.Id}");
            var md = DocStore.RenderFinding(page, f, Labels.Current);
            Assert.DoesNotContain("{{", md);
            Assert.DoesNotContain(":::", md);
            foreach (var key in Labels.ValueKeys(f.Subject ?? "")) Assert.True(Labels.Current.Has(lang, key), $"value {key} missing ({lang})");
            foreach (var fact in f.Facts)
            {
                Assert.True(Labels.Current.Has(lang, fact.LabelKey), $"label {fact.LabelKey} missing ({lang})");
                foreach (var key in Labels.ValueKeys(fact.Value)) Assert.True(Labels.Current.Has(lang, key), $"value {key} missing ({lang})");
            }
        }
    }
}
