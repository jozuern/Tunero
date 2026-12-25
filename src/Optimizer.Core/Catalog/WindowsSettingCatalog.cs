namespace Optimizer.Core.Catalog;

/// <summary>What people search for that Windows switches itself (windowssettings.json): the search opens the page of Windows Settings, nothing is changed.</summary>
public sealed class WindowsSettingCatalog
{
    public List<WindowsSetting> Settings { get; init; } = [];
}

public sealed class WindowsSetting
{
    public required string Id { get; init; }

    /// <summary>Per language.</summary>
    public Dictionary<string, string> Title { get; init; } = [];

    /// <summary>What can be set there, in one or two sentences.</summary>
    public Dictionary<string, string> Text { get; init; } = [];

    /// <summary>Other words for it, in both languages.</summary>
    public List<string> Keywords { get; init; } = [];

    /// <summary>The page's address ("ms-settings:nightlight"), from Microsoft's list.</summary>
    public required string Uri { get; init; }

    /// <summary>The page of Microsoft's that describes the setting.</summary>
    public required string Source { get; init; }
}
