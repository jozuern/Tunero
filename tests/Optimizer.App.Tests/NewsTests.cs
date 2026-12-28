using System.IO;
using System.Text.RegularExpressions;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Tests;
using Optimizer.Core.Updates;

namespace Optimizer.App.Tests;

/// <summary>"What's new" (news.json): complete in both languages, short, and there for the version that is being built.</summary>
public sealed class NewsTests
{
    private static NewsCatalog News => CatalogData.Current.News;

    [Fact]
    public void EveryLineIsReadableAndLeadsSomewhere()
    {
        Assert.NotEmpty(News.Versions);
        Assert.Equal(News.Versions.OrderByDescending(v => v.Number), News.Versions);
        foreach (var version in News.Versions)
        {
            Assert.InRange(version.Lines.Count, 1, 4);
            Fits(version.Summary, 20, 120);
            foreach (var line in version.Lines)
            {
                Fits(line.Title, 4, 40);
                Fits(line.Text, 20, 120);
                Assert.NotNull(PageRegistry.Named(line.Page));
            }
        }
    }

    private static void Fits(Dictionary<string, string> text, int least, int most)
    {
        foreach (var lang in new[] { "en", "de" }) Assert.InRange(text.GetValueOrDefault(lang)?.Length ?? 0, least, most);
        Assert.NotEqual(text["en"], text["de"]);
    }

    /// <summary>A new minor version is what an update announces: from 2.0 on its entry has to be there before the release.</summary>
    [Fact]
    public void TheVersionBeingBuiltHasItsNews()
    {
        var project = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Optimizer.App", "Optimizer.App.csproj"));
        var building = Version.Parse(Regex.Match(project, "<Version>([0-9.]+)").Groups[1].Value);
        if (building >= News.Versions[^1].Number) Assert.NotNull(News.For(building));
        Assert.Same(News.Versions[0], News.For(new Version(News.Versions[0].Number.Major, News.Versions[0].Number.Minor, 9)));
        Assert.Null(News.For(new Version(1, 8, 43)));
    }

    [Fact]
    public void AReleaseHasItsPage() =>
        Assert.Equal("https://github.com/jozuern/Tunero/releases/tag/v2.0.1", ReleaseCheck.PageOf(new Version(2, 0, 1)));
}
