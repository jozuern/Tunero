using Optimizer.Core.Catalog;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Docs;

/// <summary>A tweak or check in everyday words.</summary>
/// <param name="Title">What happens, or for a check what is wrong: a short phrase without a full stop.</param>
/// <param name="Notice">What somebody will notice afterwards, or honestly that they will notice nothing.</param>
public sealed record PlainText(string Title, string Notice);

/// <summary>
/// What every tweak and check means for somebody who knows nothing about PCs (Data/plain.json). The explanation page keeps
/// its technical title and its details; these two sentences stand in front of it.
/// </summary>
public static class PlainTexts
{
    private static readonly Lazy<Dictionary<string, PlainEntry>> Loaded = new(CatalogData.ReadPlainTexts);

    /// <summary>Pages of tweaks built at run time whose name differs from the start of the tweaks' ids: a search result knows only the page.</summary>
    private static readonly Dictionary<string, string> Pages = new(StringComparer.Ordinal)
    {
        [DeviceTweaks.MsiDoc] = "device.msi",
        [DeviceTweaks.AffinityDoc] = "device.affinity",
        [DeviceTweaks.NvidiaGameDoc] = "nvidia.game",
    };

    internal static IReadOnlyDictionary<string, PlainEntry> Entries => Loaded.Value;

    /// <summary>
    /// The words for a tweak or check. A tweak built for a device, game, program or service of this PC has the subject at the
    /// end of its id and shares the words of its kind ("startup.off.runkey.steam" those of "startup.off"): the caller names the
    /// subject. Null for an id without words, such as one that sets a tweak back to the Windows default.
    /// </summary>
    public static PlainText? Of(string id, string lang)
    {
        if (Pages.TryGetValue(id, out var family)) id = family;
        while (true)
        {
            if (Entries.TryGetValue(id, out var entry)) return entry.In(lang);
            // A first word alone ("priority") is a kind only when it has an entry of its own.
            if (id.LastIndexOf('.') is var dot && dot <= 0) return null;
            id = id[..dot];
        }
    }

    /// <summary>
    /// The words for a result: those of its variant where the entry has them ("A.unexpectedRestarts.once"), with the values the
    /// check found in the place of "{{count}}".
    /// </summary>
    public static PlainText? Of(Findings.Finding f, string lang) =>
        Of(f.Variant is { Length: > 0 } variant ? $"{f.Id}.{variant}" : f.Id, lang) is not { } plain ? null
            : new PlainText(DocStore.Substitute(plain.Title, f.Params), DocStore.Substitute(plain.Notice, f.Params));
}

/// <summary>An entry of Data/plain.json, by language.</summary>
internal sealed class PlainEntry
{
    public required Dictionary<string, string> Title { get; init; }
    public required Dictionary<string, string> Notice { get; init; }

    public PlainText In(string lang) => new(Title.GetValueOrDefault(lang) ?? Title["en"], Notice.GetValueOrDefault(lang) ?? Notice["en"]);
}
