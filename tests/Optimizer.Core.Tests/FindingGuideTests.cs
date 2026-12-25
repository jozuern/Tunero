using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;

namespace Optimizer.Core.Tests;

/// <summary>Catalog/Data/findings.json: who acts, how long it takes, what it costs and where the reader goes on, for every result.</summary>
public partial class FindingGuideTests
{
    private static readonly FindingGuide Guide = CatalogData.Current.Guide;

    private static List<string> Ids => DocLint.RequiredDocIds().ToList();

    /// <summary>
    /// Every variant a check's page knows has an entry or is named as one with nothing to do. A new check or variant fails
    /// here until somebody decided it.
    /// </summary>
    [Fact]
    public void EveryResultIsDecided()
    {
        var problems = new List<string>();
        foreach (var id in Ids)
        foreach (var variant in DocLint.Variants(DocStore.Get(id, "en")!.Raw))
            if (!Guide.HasNoSteps(id, variant) && Guide.Lookup(id, variant, _ => false) is null)
                problems.Add($"{id}, variant {variant ?? "default"}: no entry in findings.json, and not in noSteps");
        Assert.Empty(problems);
    }

    /// <summary>No entry for a check, variant or value that does not exist (any more), and none twice.</summary>
    [Fact]
    public void EveryEntryBelongsToAPage()
    {
        var problems = new List<string>();
        var variants = Ids.ToDictionary(id => id, id => DocLint.Variants(DocStore.Get(id, "en")!.Raw));
        foreach (var e in Guide.Entries)
        {
            if (!variants.TryGetValue(e.Id, out var known)) problems.Add($"{e.Id}: no such check");
            else if (e.Variant is not null && !known.Contains(e.Variant)) problems.Add($"{e.Id}: no variant {e.Variant} on its page");
        }
        foreach (var name in Guide.NoSteps)
        {
            var (id, variant) = name.Split(':') is [var i, var v] ? (i, v) : (name, "");
            if (!variants.TryGetValue(id, out var known) || variant != "default" && !known.Contains(variant)) problems.Add($"noSteps {name}: no such variant");
            else if (Guide.Entries.Any(e => e.Id == id && e.Variant is not null && e.Variant == variant)) problems.Add($"{name}: has an entry and is in noSteps");
        }
        problems.AddRange(Guide.Entries.GroupBy(e => (e.Id, e.Variant, e.When)).Where(g => g.Count() > 1).Select(g => $"{g.Key}: twice"));
        problems.AddRange(Guide.NoSteps.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => $"noSteps {g.Key}: twice"));
        Assert.Empty(problems);
    }

    [Fact]
    public void ANextStepLeadsToExactlyOnePlace()
    {
        string[] bios = ["update", "csm", "secureBoot", "tpm", "virtualization", "iommu", "memoryClock", "pcieSpeed", "graphicsMemory", .. CatalogData.Current.Bios.Menus.Select(m => m.Setting)];
        foreach (var e in Guide.Entries.Where(e => e.Next is not null))
        {
            var next = e.Next!;
            var places = new object?[] { next.Settings, next.Page, next.Program, next.Link, next.Bios }.Count(x => x is not null);
            Assert.True(places == 1, $"{e.Id} {e.Variant}: {places} places");
            Assert.True(next.Tab is null || next.Page is not null, $"{e.Id}: a tab without a page");
            // It is opened as it stands: a plain address of Windows Settings, nothing else.
            if (next.Settings is { } settings) Assert.Matches(SettingsAddress(), settings);
            if (next.Bios is { } wanted) Assert.All(wanted, b => Assert.Contains(b, bios));
            if (next.Link is { } link && link is not ("supportUrl" or "vendorUrl")) Assert.Contains(link, DocStore.Get(e.Id, "en")!.Raw, StringComparison.Ordinal);
        }
        // Every BIOS fix can be collected for one visit. Mixed modules are the one page with no setting to name: its steps
        // begin with "if the PC crashes".
        Assert.All(Guide.Entries.Where(e => e.Who == FixPlace.Bios && e.Id != "A.mixedRam"), e => Assert.NotEmpty(e.Next?.Bios ?? []));
        Assert.All(Guide.Entries, e => Assert.Equal(e.Who == FixPlace.Purchase, e.Cost == FixCost.Buy));
    }

    [GeneratedRegex("^ms-settings:[a-z-]+$")]
    private static partial Regex SettingsAddress();

    private static Finding F(string id, string? variant = null, FindingStatus status = FindingStatus.Problem, params string[] set) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Variant = variant, Params = set.ToDictionary(s => s, _ => "yes") };

    [Fact]
    public void TheMostExactEntryCounts()
    {
        Assert.Equal(FixRisk.MayNotStart, Guide.For(F("A.rebar", "off"))!.Risk);
        Assert.Equal(FixRisk.Data, Guide.For(F("A.rebar", "off", set: "mbr"))!.Risk);
        Assert.Equal(FixTime.TenMinutes, Guide.For(F("F23.throttling", "cpu", set: "laptop"))!.Time);
        Assert.Equal(FixPlace.Hardware, Guide.For(F("F25.wifiBand", "only24", FindingStatus.Info))!.Who);
        Assert.Equal(FixPlace.Windows, Guide.For(F("F25.wifiBand"))!.Who);
        // A set value whose text is empty is not set.
        Assert.Equal(FixRisk.MayNotStart, Guide.For(F("A.rebar", "off") with { Params = new Dictionary<string, string> { ["mbr"] = "" } })!.Risk);
    }

    [Fact]
    public void ResultsWithoutAStepHaveNoLine()
    {
        Assert.Null(Guide.For(F("A.xmp", status: FindingStatus.Ok)));
        Assert.Null(Guide.For(F("A.xmp", status: FindingStatus.Unknown)));
        Assert.Null(Guide.For(F("A.xmp", "fourDimms", FindingStatus.Info)));
        Assert.Null(Guide.For(F("A.unexpectedRestarts", "once", FindingStatus.Info)));
    }

    [Theory]
    [InlineData("en", "A.xmp", null, "In the BIOS, about 10 minutes, free.", "reset the BIOS")]
    [InlineData("de", "A.xmp", null, "Im BIOS, etwa 10 Minuten, kostenlos.", "setze das BIOS zurück")]
    [InlineData("en", "A.dualChannel", "single", "Needs a new part, about 1 hour.", "seated firmly")]
    [InlineData("de", "A.systemHdd", null, "Braucht ein neues Teil, mehr als eine Stunde.", "Sichere")]
    [InlineData("en", "F1.refresh", null, "Tunero can do this, about 1 minute, free.", "")]
    public void TheLineNamesPlaceTimeAndCost(string lang, string id, string? variant, string line, string risk)
    {
        var finding = F(id, variant);
        var entry = Guide.For(finding)!;
        Assert.Equal(line, FindingGuide.Line(entry, Labels.Current, lang));
        if (risk.Length == 0) Assert.Empty(FindingGuide.RiskLine(entry, finding, Labels.Current, lang));
        else Assert.Contains(risk, FindingGuide.RiskLine(entry, finding, Labels.Current, lang), StringComparison.Ordinal);
    }

    /// <summary>"Reset the BIOS as the board's manual describes" helps nobody with a laptop: the maker or a repair shop does.</summary>
    [Theory]
    [InlineData("en", "repair shop")]
    [InlineData("de", "Werkstatt")]
    public void TheRiskOnALaptopNamesWhoHelps(string lang, string help)
    {
        var laptop = F("A.unexpectedRestarts", "stop", set: "laptop");
        Assert.Contains(help, FindingGuide.RiskLine(Guide.For(laptop)!, laptop, Labels.Current, lang), StringComparison.Ordinal);
        // What says more than "the PC does not start" stays: a part that was touched.
        var part = F("A.dualChannel", "single", set: "laptop");
        Assert.DoesNotContain(help, FindingGuide.RiskLine(Guide.For(part)!, part, Labels.Current, lang), StringComparison.Ordinal);
        // The steps of a laptop that just switches off touch neither the BIOS nor a part.
        Assert.Equal(FixRisk.None, Guide.For(F("A.unexpectedRestarts", "power", set: "laptop"))!.Risk);
        Assert.Equal(FixRisk.MayNotStart, Guide.For(F("A.unexpectedRestarts", "power"))!.Risk);
    }

    /// <summary>The labels are built from the value names: a renamed value would show its key.</summary>
    [Fact]
    public void EveryWordOfTheLineHasALabel()
    {
        var keys = Enum.GetNames<FixPlace>().Select(n => "guide.who." + n).Concat(Enum.GetNames<FixTime>().Select(n => "guide.time." + n))
            .Concat(Enum.GetNames<FixCost>().Select(n => "guide.cost." + n)).Concat(Enum.GetNames<FixRisk>().Where(n => n != nameof(FixRisk.None)).Select(n => "guide.risk." + n));
        Assert.Empty(keys.SelectMany(k => DocStore.Languages.Where(l => !Labels.Current.Has(l, k)).Select(l => $"{l} {k}")));
    }
}
