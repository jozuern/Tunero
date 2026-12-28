using Optimizer.Core.Docs;

namespace Optimizer.Core.Findings;

/// <summary>Where the first real step of a fix happens.</summary>
public enum FixPlace { Tunero, Windows, Driver, Bios, Hardware, Purchase, Game, Program }

/// <summary>How long the fix takes, in coarse classes: our own estimate, rounded up.</summary>
public enum FixTime { Minute, TenMinutes, Hour, Longer }

/// <summary><see cref="PartMaybe"/>: looking for the fault costs nothing, a broken part does.</summary>
public enum FixCost { Free, PartMaybe, Buy }

/// <summary>The worst that can happen in the normal steps: the PC does not start until something is set back, or files are lost.</summary>
public enum FixRisk { None, MayNotStart, Data }

/// <summary>A program a next step can open (only when it is installed).</summary>
public enum GuideProgram { Nvidia, AmdSoftware, Steam }

/// <summary>
/// The one place where the reader goes on, for the button of a result. Exactly one of the values is set
/// (<see cref="Tab"/> only names a tab of <see cref="Page"/>).
/// </summary>
public sealed class NextStep
{
    /// <summary>A page of Windows Settings ("ms-settings:startupapps").</summary>
    public string? Settings { get; init; }

    /// <summary>A page of this app, by its name in the window's page list.</summary>
    public string? Page { get; init; }

    /// <summary>The tab on it, by the key of a string there ("Programs_Title"), as a search result finds its tab.</summary>
    public string? Tab { get; init; }
    public GuideProgram? Program { get; init; }

    /// <summary>A web address, or the name of the result's value that holds one ("supportUrl", "vendorUrl").</summary>
    public string? Link { get; init; }

    /// <summary>
    /// What to set in the BIOS: settings as bios.json names them ("xmp", "rebar"), or "update" for a new version. One visit
    /// to the BIOS collects them over all results.
    /// </summary>
    public IReadOnlyList<string>? Bios { get; init; }
}

/// <summary>What the fix of one result asks of the reader (Catalog/Data/findings.json).</summary>
public sealed class GuideEntry
{
    /// <summary>The check's explanation page id.</summary>
    public required string Id { get; init; }

    /// <summary>Only for this variant of the result; null: for every variant without an entry of its own.</summary>
    public string? Variant { get; init; }

    /// <summary>Only while this value of the result is set (a system disk with MBR turns a BIOS setting into a conversion).</summary>
    public string? When { get; init; }
    public required FixPlace Who { get; init; }
    public required FixTime Time { get; init; }
    public required FixCost Cost { get; init; }
    public required FixRisk Risk { get; init; }
    public NextStep? Next { get; init; }
}

/// <summary>
/// Who acts, how long it takes, what it costs and what can go wrong, per result: "Memory in single channel" (buy a module)
/// and "Refresh rate" (one click) looked alike in the list. Kept as data, so the window, a report and the website read the
/// same table. Times are estimates, and the details say so.
/// </summary>
public sealed class FindingGuide
{
    public List<GuideEntry> Entries { get; init; } = [];

    /// <summary>
    /// "id:variant" of results whose page says that there is nothing to do, and of variants that are no open result: they
    /// get no line. A variant is in one of the two lists, so a new one is never forgotten (a test compares with the pages).
    /// </summary>
    public List<string> NoSteps { get; init; } = [];

    /// <summary>What the fix of this result asks for; null for a result without one (passed, unread, or nothing to do).</summary>
    public GuideEntry? For(Finding finding) =>
        finding.Status is not (FindingStatus.Problem or FindingStatus.Info) ? null
        : Lookup(finding.Id, finding.Variant, name => finding.Params.TryGetValue(name, out var value) && value.Length > 0);

    /// <summary>The most exact entry: variant and value, then variant, then value, then the check's general one.</summary>
    internal GuideEntry? Lookup(string id, string? variant, Func<string, bool> isSet) =>
        HasNoSteps(id, variant) ? null
        : Entries.Where(e => e.Id == id && (e.Variant is null || e.Variant == variant) && (e.When is null || isSet(e.When)))
            .MaxBy(e => (e.Variant is null ? 0 : 2) + (e.When is null ? 0 : 1));

    public bool HasNoSteps(string id, string? variant) => NoSteps.Contains($"{id}:{variant ?? "default"}");

    /// <summary>
    /// One plain line for the row: "In the BIOS, about 10 minutes, free." A new part names no price: what it costs
    /// depends on the part.
    /// </summary>
    public static string Line(GuideEntry entry, Labels labels, string lang) =>
        labels.Get(lang, $"guide.who.{entry.Who}") + ", " + labels.Get(lang, $"guide.time.{entry.Time}")
        + (entry.Who == FixPlace.Purchase ? "" : ", " + labels.Get(lang, $"guide.cost.{entry.Cost}")) + ".";

    /// <summary>
    /// What can go wrong, in a sentence of its own; empty when nothing can. A board that does not start after a changed
    /// setting is reset, a new part is checked in its slot: the words depend on where the fix happens. The owner of a
    /// laptop has no manual of a board: there the maker or a repair shop helps.
    /// </summary>
    public static string RiskLine(GuideEntry entry, Finding finding, Labels labels, string lang)
    {
        if (entry.Risk == FixRisk.None) return "";
        var general = $"guide.risk.{entry.Risk}";
        var laptop = finding.Params.GetValueOrDefault(CommonParams.Laptop) is { Length: > 0 };
        string[] keys = [$"{general}.{entry.Who}", .. laptop ? [$"{general}.Laptop"] : Array.Empty<string>()];
        return labels.Get(lang, keys.FirstOrDefault(k => labels.Has(lang, k)) ?? general);
    }
}
