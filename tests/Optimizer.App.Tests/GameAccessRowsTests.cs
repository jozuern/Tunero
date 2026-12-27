using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Games;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>
/// "Will my games start?" on the Games page, from made-up scans: what each row says and where its button leads, before a scan,
/// without a game and in both views. What an anti-cheat asks for is tested in the Core tests (AntiCheatReadinessTests).
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class GameAccessRowsTests : IDisposable
{
    private readonly AppFixture _fx = new();
    private readonly List<string> _opened = [];

    public void Dispose() => _fx.Dispose();

    private static readonly FirmwareInfo Good = TestData.Firmware() with
    {
        IsUefi = true, SecureBoot = TriState.Yes, TpmPresent = TriState.Yes, TpmSpecVersion = "2.0", TpmReady = TriState.Yes, VbsStatus = 2, HvciRunning = true,
        Iommu = TriState.Yes, StackProtection = TriState.No, BiosDate = new DateTime(2026, 6, 1),
    };

    private async Task<GamesViewModel> PageAsync(FirmwareInfo? firmware, params InstalledGame[] games)
    {
        _fx.Host.Profile = _fx.Host.Profile! with { Firmware = firmware, Software = new SoftwareInfo([], [], []) { Games = games } };
        _fx.Host.Facts.Set("gpu.hasNvidia", false);
        var page = new GamesViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            OpenAccess = atSteps => _opened.Add(atSteps ? "steps" : "details"), OpenSettings = _opened.Add,
        };
        await page.EnsureLoadedAsync();
        return page;
    }

    private static AntiCheatRow Row(GamesViewModel page, string id) => page.AccessRows.Single(r => r.Id == id);

    /// <summary>Nothing installed and no goal chosen: the page still says whether games would start.</summary>
    [Fact]
    public void WithoutAGameThePageStillAnswers() => SingleThread.Run(async () =>
    {
        var page = await PageAsync(Good);
        Assert.Empty(page.Games);
        Assert.Equal(Loc.Instance["Games_None"], page.GamesNote);
        Assert.Equal("This PC meets what they all require.", page.AccessSummary);
        Assert.Superset(new HashSet<string> { "vanguard", "faceit", "eac", "battleye" }, page.AccessRows.Select(r => r.Id).ToHashSet());
        Assert.All(page.AccessRows, r => Assert.True(r is { State: "Ready", Tone: Tone.Success, ButtonText: null, Note: null }, r.ToString()));
        Assert.Equal("For VALORANT, League of Legends", Row(page, "vanguard").Games);
        Assert.Equal("For matches on FACEIT", Row(page, "faceit").Games);
    });

    [Fact]
    public void BeforeAScanItSaysWhenTheAnswerComes() => SingleThread.Run(async () =>
    {
        _fx.Host.Profile = null;
        _fx.Host.Facts.Set("gpu.hasNvidia", false);
        var page = new GamesViewModel(_fx.Host, _fx.Services, _fx.Dialogs);
        await page.EnsureLoadedAsync();
        Assert.Equal((false, Loc.Instance["Access_Scanning"]), (page.HasAccessRows, page.AccessSummary));
        // The parts above the games are there all the same.
        Assert.IsType<GamesTopRow>(page.Rows[0]);
    });

    /// <summary>What is missing is named, with the button to its steps. It is a problem of this PC only where one of the games is.</summary>
    [Fact]
    public void AMissingRequirementLeadsToItsSteps() => SingleThread.Run(async () =>
    {
        var off = Good with { SecureBoot = TriState.No };
        var page = await PageAsync(off);
        var vanguard = Row(page, "vanguard");
        Assert.Equal(("Not ready, missing: Secure Boot", "Show how", Tone.Neutral), (vanguard.State, vanguard.ButtonText, vanguard.Tone));
        Assert.Equal("Show how: Riot Vanguard", vanguard.ButtonName);
        Assert.Equal("3 of these 5 need a step on this PC first.", page.AccessSummary);
        page.TakeAccessStepCommand.Execute(vanguard);
        page.ShowAccessDetailsCommand.Execute(null);
        Assert.Equal(["steps", "details"], _opened);
        // One of its games asks for more than the anti-cheat itself.
        Assert.Equal("Not ready for Battlefield 6, missing: Secure Boot", Row(page, "javelin").State);
        // Asked for only sometimes: said, without a step that has to be taken.
        Assert.Equal(("Ready", "Some games, modes or accounts also ask for: Secure Boot", null), (Row(page, "eac").State, Row(page, "eac").Note, Row(page, "eac").ButtonText));

        page = await PageAsync(off, new InstalledGame("VALORANT", GameLaunchers.Riot, @"D:\Riot", @"D:\Riot\VALORANT-Win64-Shipping.exe") { CatalogId = "valorant" });
        Assert.Equal(Tone.Caution, Row(page, "vanguard").Tone);
        Assert.Equal(Tone.Neutral, Row(page, "faceit").Tone);
    });

    /// <summary>Several parts at once are named one after the other, in both languages, and never by their key in the catalog.</summary>
    [Fact]
    public void SeveralPartsAreAllNamed() => SingleThread.Run(async () =>
    {
        var bare = Good with { VbsStatus = 0, HvciRunning = false, Iommu = TriState.No };
        Assert.Equal("Some games, modes or accounts also ask for: virtualization-based security, IOMMU, memory integrity", Row(await PageAsync(bare), "faceit").Note);

        var off = bare with { SecureBoot = TriState.No, TpmPresent = TriState.No, IsUefi = false };
        var before = Loc.Instance.Language;
        try
        {
            foreach (var lang in new[] { "en", "de" })
            {
                Loc.Instance.SetLanguage(lang);
                var texts = new[] { await PageAsync(bare), await PageAsync(off) }.SelectMany(p => p.AccessRows).SelectMany(r => new[] { r.State, r.Note ?? "" }).ToList();
                Assert.Contains(texts, t => t.Contains("TPM 2.0", StringComparison.Ordinal));
                Assert.All(texts, t => Assert.DoesNotMatch(@"@|value\.|\p{C}", t));
            }
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    });

    /// <summary>A protection that keeps BattlEye out is one switch in Windows Security, not a visit to the BIOS.</summary>
    [Fact]
    public void WhatHasToBeOffLeadsToItsSwitch() => SingleThread.Run(async () =>
    {
        var page = await PageAsync(Good with { StackProtection = TriState.Yes });
        var row = Row(page, "battleye");
        Assert.StartsWith("Not ready, has to be off: ", row.State, StringComparison.Ordinal);
        Assert.Equal(Loc.Instance["Access_StackNote"], row.Note);
        page.TakeAccessStepCommand.Execute(row);
        Assert.Equal(["ms-settings:windowsdefender"], _opened);
        Assert.Equal("One of these 5 needs a step on this PC first.", page.AccessSummary);
    });

    [Fact]
    public void WhatWindowsDoesNotReportIsNotCalledReady() => SingleThread.Run(async () =>
    {
        var page = await PageAsync(Good with { TpmPresent = TriState.Unknown });
        Assert.Equal(("Windows does not report: TPM 2.0", Tone.Neutral), (Row(page, "vanguard").State, Row(page, "vanguard").Tone));
        Assert.Equal(Loc.Instance["Access_Unsure"], page.AccessSummary);
    });

    /// <summary>The maker's page and the day it was read are details: they show in the full view, and follow its switch.</summary>
    [Fact]
    public void TheSourcesShowInTheFullView() => SingleThread.Run(async () =>
    {
        _fx.Host.FullView = false;
        _fx.Host.Links = [];
        var page = await PageAsync(Good);
        Assert.All(page.AccessRows, r => Assert.Null(r.SourceText));
        _fx.Host.FullView = true;
        page.ViewSwitched();
        Assert.All(page.AccessRows, r => Assert.StartsWith("Source: ", r.SourceText, StringComparison.Ordinal));
        page.OpenAccessSourceCommand.Execute(Row(page, "battleye").Source);
        Assert.Equal(["https://www.battleye.com/support/faq/"], _fx.Host.Links);
    });

    /// <summary>A scan that found nothing new keeps the rows, and the keyboard focus on one of them.</summary>
    [Fact]
    public void AScanWithTheSameAnswerKeepsTheRows() => SingleThread.Run(async () =>
    {
        var page = await PageAsync(Good with { SecureBoot = TriState.No });
        var rows = page.AccessRows.ToList();
        _fx.Host.Profile = _fx.Host.Profile! with { Firmware = Good with { SecureBoot = TriState.No, BiosDate = new DateTime(2026, 7, 1) } };
        page.Rebuild();
        Assert.All(rows.Zip(page.AccessRows), p => Assert.Same(p.First, p.Second));
    });
}
