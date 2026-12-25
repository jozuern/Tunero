using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.App.Tests;

/// <summary>The parts table and "Is an upgrade enough?" in words.</summary>
// With the tests that switch the app's language: these do too.
[Collection(nameof(ChangeGateCollection))]
public sealed class PartsTextTests
{
    private static void In(string language, Action test)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try { test(); }
        finally { Loc.Instance.SetLanguage(before); }
    }

    private static PartRow Part(PartState state, PartKind kind = PartKind.Monitor, string? name = "27G1G4") =>
        new(kind, name, "60 Hz", state == PartState.Unknown ? "@unknown" : "144 Hz", state, new Finding { Id = RefreshRateCheck.Id, Kind = FindingKind.Advisor, Status = FindingStatus.Problem });

    [Fact]
    public void WhatNeedsALookStandsFirstWithItsReason() => In("en", () =>
    {
        var rows = PartsText.Rows([Part(PartState.Good), Part(PartState.Unknown), Part(PartState.Look)], "gaming");
        Assert.Equal(["Problem", "Unknown", "Ok"], rows.Select(r => r.Status));
        Assert.Equal("Unknown", rows[1].Possible);
        Assert.False(string.IsNullOrEmpty(rows[0].Why));
        Assert.NotNull(rows[0].FindingKey);
        Assert.Null(rows[2].Why);
        Assert.Null(rows[2].FindingKey);
        Assert.Equal("Monitor refresh rate, 27G1G4. Now: 60 Hz. Possible: 144 Hz", rows[0].ToString());
        Assert.Equal("Details: Monitor refresh rate, 27G1G4", rows[0].DetailsName);
        Assert.Equal("1 of 3 could do more. 1 could not be read.", PartsText.Summary(rows));
        Assert.Contains("60 Hz (possible: 144 Hz)", PartsText.Section(rows)!.Items.Select(r => r.Value));
    });

    /// <summary>The slot of the drive is unknown because the drives have not answered: the table says that, and the heading counts it apart.</summary>
    [Theory]
    [InlineData("en", "What could be read runs as it should. 1 is still being read. 1 could not be read.")]
    [InlineData("de", "Was sich lesen ließ, läuft, wie es soll. 1 wird noch gelesen. 1 ließ sich nicht lesen.")]
    public void WhatIsStillBeingReadSaysSo(string language, string summary) => In(language, () =>
    {
        var reading = Part(PartState.Unknown) with { Finding = Finding.NotRead(RefreshRateCheck.Id) with { StillReading = true } };
        var rows = PartsText.Rows([Part(PartState.Good), Part(PartState.Unknown), reading], "gaming");
        var row = Assert.Single(rows, r => r.StillReading);
        // What is known stays: the monitor runs at 60 Hz, whatever it could do.
        Assert.Equal(("60 Hz", Loc.Instance["Scan_StillReading"], Loc.Instance["Scan_StillReadingDetails"]), (row.Now, row.Possible, row.Why));
        Assert.Equal(summary, PartsText.Summary(rows));
        Assert.EndsWith(Loc.Instance.Format("Parts_Reading", 2), PartsText.Summary(PartsText.Rows([reading, reading], "gaming")), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("en", "All 2 run as they should.", "What could be read runs as it should. 1 could not be read.")]
    [InlineData("de", "Alle 2 laufen, wie sie sollen.", null)]
    public void TheHeadingSaysHowManyRunAsTheyShould(string language, string good, string? partly) => In(language, () =>
    {
        Assert.Null(PartsText.Summary([]));
        Assert.Null(PartsText.Section([]));
        Assert.Equal(good, PartsText.Summary(PartsText.Rows([Part(PartState.Good), Part(PartState.Good)], "gaming")));
        if (partly is not null) Assert.Equal(partly, PartsText.Summary(PartsText.Rows([Part(PartState.Good), Part(PartState.Unknown)], "gaming")));
    });

    [Fact]
    public void ALimitAtTheOtherEndIsNoFaultOfThisPc() => In("en", () =>
        Assert.Equal(Loc.Instance["Parts_OtherEnd"], PartsText.Rows([Part(PartState.Note, PartKind.Network, null) with { OtherEnd = true }], "gaming")[0].Why));

    /// <summary>An older laptop: the drive and the memory are the steps, each with its work, and the kind of memory to buy.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void AnOlderLaptopGetsItsStepsWithTheirWork(string language) => In(language, () =>
    {
        var laptop = DemoLaptop.Of(new FakePageHost().Profile!, new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc));
        var card = PartsText.Card(UpgradeAnswer.For(laptop, asked: true)!, laptop.Memory);
        Assert.Equal(["Problem", "Problem", "Unknown"], card.Lines.Select(l => l.Status));
        Assert.All(card.Lines.Take(2), l => Assert.False(string.IsNullOrEmpty(l.Effort)));
        Assert.Null(card.Lines[2].Effort);
        Assert.Contains("DDR4", card.MemoryKind, StringComparison.Ordinal);
        Assert.Contains(card.MemoryKind!, card.Lines[1].Text, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance["Upgrade_SlotsNone"], card.Lines[1].Text, StringComparison.Ordinal);
        Assert.True(card.AskForProcessor);
        Assert.False(card.LookAtStartup);
        // No price and no shop: only the work of our own guide line.
        Assert.DoesNotContain("http", string.Join(" ", card.Lines.Select(l => l.Text)), StringComparison.OrdinalIgnoreCase);
    });
}
