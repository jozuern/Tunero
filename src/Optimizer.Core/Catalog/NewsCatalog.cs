namespace Optimizer.Core.Catalog;

/// <summary>What is new for the user, a few lines per version (news.json): shown once on the Overview after an update.</summary>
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

    /// <summary>The most important first.</summary>
    public List<NewsLine> Lines { get; init; } = [];

    public Version Number => System.Version.Parse(Version);
}

public sealed class NewsLine
{
    /// <summary>Per language.</summary>
    public Dictionary<string, string> Text { get; init; } = [];

    /// <summary>The page the line is about, by its name in the app's page list; null: nothing to open.</summary>
    public string? Page { get; init; }
}
