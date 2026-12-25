using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>The button of a result row. Nothing reads or changes the system: the results are made here.</summary>
public sealed class FindingRowTests
{
    private static FindingItemViewModel Row(FindingStatus status, TweakDefinition? own, TweakDefinition? shown) =>
        new(new Finding { Id = "F7.nvidiaGlobal", Kind = FindingKind.Finding, Status = status, Impact = 2, Fix = own }, "en", shown);

    /// <summary>
    /// A result that is only worth a look but brings its own fix (the frame cap for G-SYNC with V-Sync) has the button its
    /// page tells the user to press. A catalog tweak that is only linked to such a result adds none.
    /// </summary>
    [Fact]
    public void AResultWithItsOwnFixHasTheButtonItsPageNames()
    {
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        Assert.Equal(Loc.Instance["Fix_Apply"], Row(FindingStatus.Info, fix, fix).ActionText);
        Assert.Equal(Loc.Instance["Fix_Apply"], Row(FindingStatus.Problem, fix, fix).ActionText);
        // Not allowed in this profile: the caller hands over no fix, and the row has no Fix button.
        foreach (var row in new[] { Row(FindingStatus.Info, fix, null), Row(FindingStatus.Info, null, TweakCatalog.Current.Tweaks.First(t => t.IsBatchSafe && !t.Hidden)), Row(FindingStatus.Ok, null, null) })
            Assert.Equal((null, null, false), (row.ActionText, row.RowActionText, row.HasRowAction));
    }

    /// <summary>A button that only opens a page goes without the accent: it was the one filled button on the Overview, on a note rated 1.</summary>
    [Fact]
    public void OnlyAFixHasTheAccent()
    {
        var opens = new FindingItemViewModel(new Finding { Id = "F16.startupPrograms", Kind = FindingKind.Finding, Status = FindingStatus.Info, Impact = 1 }, "en", null);
        Assert.Equal(Loc.Instance["Fix_OpenPage"], opens.ActionText);
        Assert.True(opens.OnlyLeads);
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        Assert.False(Row(FindingStatus.Problem, fix, fix).OnlyLeads);
    }

    private static Finding Result(string id, FindingStatus status, string? variant = null, int? impact = 3, params string[] effects) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Variant = variant, Impact = impact, Effects = effects };

    /// <summary>One plain line says where the fix happens, how long it takes and what it costs; the details add the risk.</summary>
    [Theory]
    [InlineData("en", "In the BIOS, about 10 minutes, free.")]
    [InlineData("de", "Im BIOS, etwa 10 Minuten, kostenlos.")]
    public void ARowSaysWhatItsFixAsksFor(string lang, string line)
    {
        var row = new FindingItemViewModel(Result("A.xmp", FindingStatus.Problem), lang);
        Assert.Equal(line, row.EffortText);
        Assert.StartsWith(line, row.Note, StringComparison.Ordinal);
        Assert.EndsWith(Loc.Instance["Details_TimeIsEstimate"], row.Note, StringComparison.Ordinal);
        Assert.Contains("BIOS", row.Note![line.Length..], StringComparison.Ordinal);
        Assert.Contains(line, row.SpokenText, StringComparison.Ordinal);
    }

    /// <summary>Nothing to do, passed or not read: no line. "Tunero can do this" needs a Fix button or a page that does it.</summary>
    [Fact]
    public void ARowWithoutAStepHasNoLine()
    {
        Assert.Null(new FindingItemViewModel(Result("A.xmp", FindingStatus.Ok), "en").EffortText);
        Assert.Null(new FindingItemViewModel(Result("A.xmp", FindingStatus.Unknown), "en").EffortText);
        Assert.Null(new FindingItemViewModel(Result("A.xmp", FindingStatus.Info, "fourDimms"), "en").EffortText);
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        Assert.StartsWith("Tunero can do this", Row(FindingStatus.Problem, fix, fix).EffortText, StringComparison.Ordinal);
        Assert.Null(Row(FindingStatus.Problem, fix, null).EffortText);
        Assert.StartsWith("Tunero can do this", new FindingItemViewModel(Result("F16.startupPrograms", FindingStatus.Info), "en").EffortText, StringComparison.Ordinal);
    }

    /// <summary>A check that could not be read found nothing: no bars and no number beside it, in the row and in the details.</summary>
    [Fact]
    public void AnUnreadCheckHasNoRating()
    {
        var unread = new FindingItemViewModel(Result("F2.edidRefresh", FindingStatus.Unknown, impact: 4), "en");
        Assert.Equal((null, null, ""), (unread.Rating, unread.Impact, unread.ImpactText));

        // "Worth a look, impact 0 of 5" above a page about a crash read as "not important".
        var once = new FindingItemViewModel(new Finding { Id = "A.unexpectedRestarts", Kind = FindingKind.Advisor, Status = FindingStatus.Info, Variant = "once", Impact = 0, Effects = [Effect.Stability] }, "en");
        Assert.Equal((null, null, ""), (once.Rating, once.Impact, once.ImpactText));
        Assert.Equal(4, new FindingItemViewModel(Result("F2.edidRefresh", FindingStatus.Problem, impact: 4), "en").Rating);
    }

    /// <summary>
    /// Another profile shows its own sentences, also in the details, whose documents are kept between rebuilds, and names no
    /// effects: "1 % lows" says nothing to somebody who does not play.
    /// </summary>
    [Fact]
    public async Task ARowSpeaksForTheProfilesGoal()
    {
        var finding = Result("F13.lowRam", FindingStatus.Problem, null, 4, Effect.Stutter, Effect.Lows);
        var gaming = new FindingItemViewModel(finding, "en");
        var office = new FindingItemViewModel(finding, "en", goal: "everyday");
        Assert.Contains("games", gaming.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("games", office.Summary, StringComparison.Ordinal);
        Assert.Contains("1 % lows", gaming.MetaText, StringComparison.Ordinal);
        Assert.Equal("Problem", office.MetaText);
        Assert.Contains("while gaming", await gaming.MarkdownAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain("while gaming", await office.MarkdownAsync(), StringComparison.Ordinal);
    }

    /// <summary>The row's button opens the page the guide names for its variant: a full data drive leads to Storage, the system drive to Cleanup.</summary>
    [Fact]
    public void TheRowOpensThePageTheGuideNames()
    {
        foreach (var entry in Optimizer.Core.Catalog.CatalogData.Current.Guide.Entries.Where(e => e.Next?.Page is not null))
        {
            Assert.True(Enum.TryParse<Page>(entry.Next!.Page, out var page), $"{entry.Id}: no page {entry.Next.Page}");
            var next = new FindingItemViewModel(new Finding { Id = entry.Id, Kind = FindingKind.Finding, Status = FindingStatus.Problem, Variant = entry.Variant }, "en").NextStep;
            Assert.Equal((StepKind.Page, page), (next!.Kind, next.Page));
        }
    }

    /// <summary>The results of the group Protection carry no rating, and lead to the page of this app that has the next step.</summary>
    [Theory]
    [InlineData(UnusualAutostartCheck.Id, Page.Startup)]
    [InlineData(RemoteToolsCheck.Id, Page.Debloat)]
    [InlineData(RescueCheck.Id, Page.Tools)]
    public void AProtectionResultOpensThePageWithItsNextStep(string id, Page page)
    {
        var row = new FindingItemViewModel(new Finding { Id = id, Kind = FindingKind.Protection, Status = FindingStatus.Info }, "en");
        Assert.Equal((page, (int?)null), (row.NextStep?.Page, row.Rating));
        Assert.True(row.CanIgnore);
        Assert.Null(new FindingItemViewModel(new Finding { Id = id, Kind = FindingKind.Protection, Status = FindingStatus.Ok }, "en").NextStep);
    }

    /// <summary>Several groups of leftovers can be listed at once: each title names its own, in the language of the window.</summary>
    [Fact]
    public void EveryGroupOfLeftoversHasItsOwnTitle()
    {
        static string Title(string lang) => new FindingItemViewModel(
            new Finding { Id = LeftoverCheck.Id, InstanceKey = "boot", Subject = "@leftoverGroup.boot", Kind = FindingKind.Protection, Status = FindingStatus.Info, Variant = "boot" }, lang).Title;
        Assert.Equal("What other tools left behind: boot options", Title("en"));
        Assert.Equal("Was andere Tools hinterlassen haben: Startoptionen", Title("de"));
    }
}
