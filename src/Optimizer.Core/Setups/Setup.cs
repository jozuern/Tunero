using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Setups;

/// <summary>One change of a setup: a tweak of the catalog, with its number where it takes one (null: the recommended one).</summary>
public sealed record SetupChange(string TweakId, long? Value = null);

/// <summary>
/// A named list of changes to switch to as a whole (<see cref="SetupPlan"/>). Making or changing one changes nothing on the
/// PC. As a file it is a changes file with a name (<see cref="TransferFile.Setup"/>): every Tunero can import it as changes,
/// and like such a file it only selects what the catalog of this version offers.
/// </summary>
public sealed record Setup(string Name, IReadOnlyList<SetupChange> Changes)
{
    public const int MaxNameLength = 60;

    /// <summary>
    /// The name as a setup can have it: without characters nobody sees and spaces around it, and not longer than a line.
    /// Null when nothing is left.
    /// </summary>
    public static string? CleanName(string? name)
    {
        var text = ChangeTransfer.Shown(name ?? "");
        if (text.Length > MaxNameLength) text = text[..MaxNameLength].TrimEnd();
        return text.Length > 0 ? text : null;
    }

    public static bool SameName(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A setup of these tweaks, each with the number it has on this PC, or the one switching it on would write
    /// (<see cref="TweakStatus.NextValue"/>). For the ticked rows, and with <see cref="MadeByTunero"/> for what is on now.
    /// </summary>
    public static Setup Of(string name, IEnumerable<TweakStatus> tweaks) =>
        new(name, tweaks.DistinctBy(s => s.Tweak.Id).Select(s => new SetupChange(s.Tweak.Id, s.NextValue)).ToList());

    /// <summary>What Tunero turned on and is on: "from what is on now". A setting that Windows ships that way is no change.</summary>
    public static IEnumerable<TweakStatus> MadeByTunero(IEnumerable<TweakStatus> states) => states.Where(s => s is { HasBackup: true, IsOn: true, Tweak.Hidden: false });

    public bool Contains(string tweakId) => Changes.Any(c => c.TweakId == tweakId);

    /// <summary>
    /// The setup as a changes file. Every number stays in it, also one this version does not accept, so that the switch can
    /// refuse it by name instead of writing another one.
    /// </summary>
    public TransferFile ToFile(TweakCatalog catalog, string appVersion, string windowsBuild)
    {
        var changes = Changes.DistinctBy(c => c.TweakId).OrderBy(c => c.TweakId, StringComparer.Ordinal).ToList();
        var numbers = changes.Where(c => c.Value is not null).ToDictionary(c => c.TweakId, c => c.Value!.Value, StringComparer.Ordinal);
        var plain = changes.Where(c => c.Value is null || catalog.Get(c.TweakId)?.RecommendedValue == c.Value).Select(c => c.TweakId).ToList();
        return new TransferFile(ChangeTransfer.FileKind, ChangeTransfer.CurrentFormat, appVersion, windowsBuild, DateTimeOffset.Now, plain, [])
        {
            Values = numbers.Count > 0 ? numbers : null, Setup = Name,
        };
    }

    /// <summary>The changes of a file as a setup, also of an export that was none. Services, startup entries and apps stay out of it.</summary>
    /// <param name="name">Its name when the file has none (the file's own name).</param>
    public static Setup FromFile(TransferFile file, string name)
    {
        var ids = file.AllTweaks.Concat(file.Existing ?? []).Concat(file.ExistingValues?.Keys ?? []).Distinct(StringComparer.Ordinal);
        return new Setup(CleanName(file.Setup) ?? CleanName(name) ?? "1", ids.Select(id => new SetupChange(id, Number(file.Values, id) ?? Number(file.ExistingValues, id))).ToList());

        static long? Number(IReadOnlyDictionary<string, long>? values, string id) => values is not null && values.TryGetValue(id, out var number) ? number : null;
    }
}

/// <summary>A setup to start from (Catalog/Data/setups.json). It is offered, and becomes a setup only when the user takes it.</summary>
public sealed class StarterSetup
{
    public required string Id { get; init; }
    public required Dictionary<string, string> Name { get; init; }
    public required List<string> Tweaks { get; init; }

    private static readonly Lazy<IReadOnlyList<StarterSetup>> Lazy = new(() =>
        CatalogData.Parse<SetupsFile>(CatalogData.ReadResourceText("Catalog.Data.setups.json"))?.Setups ?? []);

    public static IReadOnlyList<StarterSetup> All => Lazy.Value;

    public string NameIn(string lang) => Name.GetValueOrDefault(lang) ?? Name["en"];

    public Setup ToSetup(string lang) => new(NameIn(lang), Tweaks.Select(id => new SetupChange(id)).ToList());

    /// <summary>By its id or its name in any language.</summary>
    public static StarterSetup? Find(string name) =>
        All.FirstOrDefault(s => Setup.SameName(s.Id, name) || s.Name.Values.Any(n => Setup.SameName(n, name)));

    internal sealed class SetupsFile
    {
        public List<StarterSetup> Setups { get; init; } = [];
    }
}
