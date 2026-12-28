using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Catalog;

/// <summary>What people come with, "Games stutter", and what they and the app can do about it (symptoms.json).</summary>
public sealed class SymptomCatalog
{
    /// <summary>The headings of the page, in their order; <see cref="GroupsFor"/> puts the games first for who plays.</summary>
    public List<SymptomGroup> Groups { get; init; } = [];

    /// <summary>What the reader does without Tunero: a cable, a restart, a page of Windows Settings.</summary>
    public List<SymptomAdvice> Advice { get; init; } = [];
    public List<Symptom> Symptoms { get; init; } = [];

    /// <summary>The ones for this kind of PC.</summary>
    public IEnumerable<Symptom> For(bool laptop) => Symptoms.Where(s => laptop || !s.LaptopOnly);

    /// <summary>The headings with something under them on this kind of PC. The games come first for who plays, and last for everybody else.</summary>
    public IReadOnlyList<SymptomGroup> GroupsFor(bool laptop, bool gaming)
    {
        var used = For(laptop).Select(s => s.Group).ToHashSet(StringComparer.Ordinal);
        return [.. Groups.Where(g => used.Contains(g.Id)).OrderBy(g => g.Id == SymptomGroup.Games ? gaming ? 0 : 2 : 1)];
    }

    public Symptom? Get(string? id) => Symptoms.FirstOrDefault(s => s.Id == id);
    public SymptomAdvice? AdviceOf(string id) => Advice.FirstOrDefault(a => a.Id == id);
}

/// <summary>A heading over symptoms that belong together.</summary>
public sealed class SymptomGroup
{
    public const string Games = "games";

    public required string Id { get; init; }

    /// <summary>Per language.</summary>
    public Dictionary<string, string> Title { get; init; } = [];
}

/// <summary>Something to do by hand, with the page of the maker that recommends it.</summary>
public sealed class SymptomAdvice
{
    public required string Id { get; init; }

    /// <summary>What to do, per language.</summary>
    public Dictionary<string, string> Title { get; init; } = [];

    /// <summary>How, or why it can help, per language.</summary>
    public Dictionary<string, string> Text { get; init; } = [];

    /// <summary>The page of Windows Settings where it is done ("ms-settings:sound"), from Microsoft's list.</summary>
    public string? Settings { get; init; }

    /// <summary>The page of the app where it is done, by its name.</summary>
    public string? Page { get; init; }
    public required string Source { get; init; }

    /// <summary>A second page, where the first does not say all of the text.</summary>
    public string? AlsoFrom { get; init; }
}

public sealed class Symptom
{
    public required string Id { get; init; }

    /// <summary>The <see cref="SymptomGroup"/> it stands under.</summary>
    public required string Group { get; init; }

    /// <summary>The picture of its tile, a name of the icon library.</summary>
    public required string Icon { get; init; }
    public bool LaptopOnly { get; init; }

    /// <summary>Per language.</summary>
    public Dictionary<string, string> Title { get; init; } = [];

    /// <summary>Other words for it on its tile, separated by commas, per language: the reader finds their own there, and so does the search.</summary>
    public Dictionary<string, string> Examples { get; init; } = [];

    /// <summary>What the reader notices, in one sentence; never a cause.</summary>
    public Dictionary<string, string> Sentence { get; init; } = [];

    /// <summary>Other words for it, in both languages, for the search.</summary>
    public List<string> Keywords { get; init; } = [];

    /// <summary>In the order to show them within their part.</summary>
    public List<SymptomStep> Steps { get; init; } = [];

    /// <summary>The words of <see cref="Examples"/> one by one, in every language.</summary>
    public IEnumerable<string> ExampleWords => Examples.Values.SelectMany(e => e.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}

public enum SymptomStepKind { Check, Test, Tool, Tweak, TweakGroup, TweakSet, Page, Advice, Windows }

/// <summary>The parts of the list for a symptom, in their order: free and now, what Tunero can change, a closer look, and what costs time or money.</summary>
public enum SymptomPart { First, Change, Measure, Later }

public sealed class SymptomStep
{
    public SymptomStepKind Kind { get; init; }

    /// <summary>A check or tweak id, the title key of a card, a page's name, a key of the Tweaks page's groups or sets, an advice's id or an entry of windowssettings.json.</summary>
    public required string Id { get; init; }

    /// <summary>The part of the list when it is not the usual one of its kind (<see cref="In"/>).</summary>
    public SymptomPart? Part { get; init; }

    /// <summary>The part of the list; null for a check, whose result comes before all of them.</summary>
    public SymptomPart? In => Kind switch
    {
        SymptomStepKind.Check => null,
        SymptomStepKind.Tweak or SymptomStepKind.TweakGroup or SymptomStepKind.TweakSet => SymptomPart.Change,
        SymptomStepKind.Advice or SymptomStepKind.Page or SymptomStepKind.Windows => Part ?? SymptomPart.First,
        _ => Part ?? SymptomPart.Measure,
    };

    public bool LaptopOnly { get; init; }

    /// <summary>For a check that finds more than one kind of thing (a driver fault costs speed or crashes games): only a result with one of these effects belongs here. Empty: every result.</summary>
    public List<string> Effects { get; init; } = [];

    /// <summary>For the check of devices that do not work: only when one of this kind is among them. Null: every device.</summary>
    public DeviceUse? Device { get; init; }
}
