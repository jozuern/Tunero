using System.Globalization;
using System.Resources;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Tests;

/// <summary>
/// The search's fixed entries for tools and settings name their texts by key and their page by name: a renamed key or a
/// mistyped page would drop an entry from the search, or give a result that opens nothing, with a green build.
/// </summary>
public sealed class SearchIndexTests
{
    private static readonly ResourceManager Strings = new("Optimizer.App.Resources.Strings", typeof(Loc).Assembly);

    [Fact]
    public void EveryFixedEntryHasItsTextsAndItsPage()
    {
        Assert.NotEmpty(SearchIndex.PageEntries);
        var missing = new List<string>();
        foreach (var entry in SearchIndex.PageEntries)
        {
            if (!Enum.TryParse<Page>(entry.Page, out _)) missing.Add($"{entry.TitleKey}: no page {entry.Page}");
            foreach (var key in new[] { entry.TitleKey, entry.HintKey }.OfType<string>())
                foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("de") })
                    // tryParents: false, so a key missing in German does not pass with the English text.
                    if (string.IsNullOrWhiteSpace(Strings.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(key)))
                        missing.Add($"{key} ({(culture.Name.Length == 0 ? "en" : culture.Name)})");
        }
        Assert.Empty(missing);
    }
}
