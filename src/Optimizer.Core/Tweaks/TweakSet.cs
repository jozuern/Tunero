using Optimizer.Core.Catalog;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// A handful of settings for one wish ("Less advertising"), for people who don't want to read through the whole list
/// (Catalog/Data/tweak-sets.json, which states the rules for what may be in one).
/// </summary>
public sealed class TweakSet
{
    public const string Ads = "ads", Privacy = "privacy", Calm = "calm", Games = "games";

    public required string Id { get; init; }
    public required Dictionary<string, string> Title { get; init; }
    public required Dictionary<string, string> Text { get; init; }

    /// <summary>What one button turns on together.</summary>
    public required List<string> Tweaks { get; init; }

    /// <summary>What goes with it but also takes something away: each only by its own switch.</summary>
    public required List<string> More { get; init; }

    public string TitleIn(string lang) => Title.GetValueOrDefault(lang) ?? Title["en"];

    public string TextIn(string lang) => Text.GetValueOrDefault(lang) ?? Text["en"];

    public IEnumerable<string> Ids => Tweaks.Concat(More);

    private static readonly Lazy<IReadOnlyList<TweakSet>> Lazy = new(() =>
        CatalogData.Parse<SetsFile>(CatalogData.ReadResourceText("Catalog.Data.tweak-sets.json"))?.Sets ?? []);

    public static IReadOnlyList<TweakSet> All => Lazy.Value;

    public static TweakSet? Find(string? id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>The set a setting stands in; null for the many that stand in none.</summary>
    public static TweakSet? Of(string tweakId) => All.FirstOrDefault(s => s.Ids.Contains(tweakId));

    internal sealed class SetsFile
    {
        public List<TweakSet> Sets { get; init; } = [];
    }
}
