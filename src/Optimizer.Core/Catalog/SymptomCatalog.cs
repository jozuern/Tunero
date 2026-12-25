namespace Optimizer.Core.Catalog;

/// <summary>What people come with, "Games stutter", and which checks, tests, tools and tweaks have to do with it (symptoms.json).</summary>
public sealed class SymptomCatalog
{
    public List<Symptom> Symptoms { get; init; } = [];

    /// <summary>The ones for this kind of PC.</summary>
    public IEnumerable<Symptom> For(bool laptop) => Symptoms.Where(s => laptop || !s.LaptopOnly);
}

public sealed class Symptom
{
    public required string Id { get; init; }
    public bool LaptopOnly { get; init; }

    /// <summary>Per language.</summary>
    public Dictionary<string, string> Title { get; init; } = [];

    /// <summary>What the reader notices, in one sentence; never a cause.</summary>
    public Dictionary<string, string> Sentence { get; init; } = [];

    /// <summary>Other words for it, in both languages, for the search.</summary>
    public List<string> Keywords { get; init; } = [];

    /// <summary>In the order to show them.</summary>
    public List<SymptomStep> Steps { get; init; } = [];
}

public enum SymptomStepKind { Check, Test, Tool, Tweak, TweakGroup, Page }

public sealed class SymptomStep
{
    public SymptomStepKind Kind { get; init; }

    /// <summary>A check or tweak id, the title key of a card, a page's name or a key of the Tweaks page's groups.</summary>
    public required string Id { get; init; }
    public bool LaptopOnly { get; init; }

    /// <summary>For a check that finds more than one kind of thing (a driver fault costs speed or crashes games): only a result with one of these effects belongs here. Empty: every result.</summary>
    public List<string> Effects { get; init; } = [];
}
