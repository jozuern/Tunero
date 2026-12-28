using Optimizer.Core.Catalog;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>The numbers in the README come from the catalog, so they cannot drift.</summary>
public class DocsConsistencyTests
{
    public static int VisibleTweaks => TweakCatalog.Current.Tweaks.Count(t => !t.Hidden);
    public static int Checks => FindingEngine.CreateChecks(null).SelectMany(c => c.DocIds).Distinct(StringComparer.Ordinal).Count();
    public static int InboxApps => CatalogData.Current.Appx.Apps.Count;
    public static int CleanupCategories => CleanupEngine.Categories(@"C:\Users\Example", "S-1-5-21-0-0-0-1001").Count;

    [Fact]
    public void ReadmeCountsMatchTheCatalog()
    {
        var readme = File.ReadAllText(Path.Combine(RepoPaths.Root, "README.md"));
        var missing = new[] { $"{VisibleTweaks} catalog tweaks", $"{Checks} read-only checks", $"{InboxApps} removable apps", $"{CleanupCategories} cleanup categories" }
            .Where(phrase => !readme.Contains(phrase, StringComparison.Ordinal)).ToList();
        Assert.True(missing.Count == 0, "README.md must say: " + string.Join("; ", missing));
    }
}
