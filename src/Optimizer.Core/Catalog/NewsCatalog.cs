namespace Optimizer.Core.Catalog;

/// <summary>What is new for the user, one sentence and a few pages to try per version (news.json): shown once on the Overview after an update.</summary>
public sealed class NewsCatalog
{
    public List<NewsVersion> Versions { get; init; } = [];

    /// <summary>The news of this version: patches have none of their own, 2.0.3 shows those of 2.0.</summary>
    public NewsVersion? For(Version running) => Versions.FirstOrDefault(v => v.Number.Major == running.Major && v.Number.Minor == running.Minor);
}

public sealed class NewsVersion
{
    /// <summary>"2.0"</summary>
    public required string Version { get; init; }

    /// <summary>The most important news in one sentence, per language.</summary>
    public required Dictionary<string, string> Summary { get; init; }

    /// <summary>The most important first.</summary>
    public List<NewsLine> Lines { get; init; } = [];

    public Version Number => System.Version.Parse(Version);
}

public sealed class NewsLine
{
    /// <summary>A few words, per language.</summary>
    public required Dictionary<string, string> Title { get; init; }

    /// <summary>One sentence, per language.</summary>
    public required Dictionary<string, string> Text { get; init; }

    /// <summary>The page the line opens, by its name in the app's page list.</summary>
    public required string Page { get; init; }
}
