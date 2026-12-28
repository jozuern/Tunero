using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Games;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Tests;

/// <summary>"Will my games start?": what each anti-cheat asks of the PC (anticheat.json), against made-up PCs.</summary>
public class AntiCheatReadinessTests
{
    private static CatalogData C => CatalogData.Current;

    private static HardwareProfile Pc(Func<FirmwareInfo, FirmwareInfo>? firmware = null, string? installed = null, int build = 26200) => new()
    {
        Os = TestData.Os(build),
        Firmware = (firmware ?? (f => f))(TestData.Firmware() with
        {
            IsUefi = true, SecureBoot = TriState.Yes, TpmPresent = TriState.Yes, TpmSpecVersion = "2.0", TpmReady = TriState.Yes, VbsStatus = 2, HvciRunning = true,
            Iommu = TriState.Yes, StackProtection = TriState.No, BiosDate = new DateTime(2026, 6, 1),
        }),
        Software = new SoftwareInfo(installed is null ? [] : [new AntiCheatPresence(installed, installed, ["x"])], [], []),
    };

    private static AntiCheatReadiness Of(HardwareProfile pc, string id) => AntiCheatReadiness.For(pc, C).Single(r => r.AntiCheat.Id == id);

    [Fact]
    public void APcWithEverythingOnIsReadyForAll()
    {
        var all = AntiCheatReadiness.For(Pc(), C);
        Assert.Superset(new HashSet<string> { "vanguard", "faceit", "eac", "battleye" }, all.Select(r => r.AntiCheat.Id).ToHashSet());
        Assert.All(all, r => Assert.Equal(ReadinessState.Ready, r.State));
        Assert.All(all, r => Assert.Empty(r.SometimesMissing));
        Assert.Contains("VALORANT", Of(Pc(), "vanguard").Games);
    }

    /// <summary>Each of the four from the same PC without a TPM: two require it, one leaves it to the game, one asks nothing.</summary>
    [Theory]
    [InlineData("vanguard", ReadinessState.NeedsStep)]
    [InlineData("faceit", ReadinessState.NeedsStep)]
    [InlineData("eac", ReadinessState.Ready)]
    [InlineData("battleye", ReadinessState.Ready)]
    public void AMissingTpmConcernsOnlyWhoRequiresIt(string id, ReadinessState state)
    {
        var r = Of(Pc(f => f with { TpmPresent = TriState.No, TpmSpecVersion = null }), id);
        Assert.Equal(state, r.State);
        Assert.Equal(state == ReadinessState.NeedsStep ? ["tpm2"] : [], r.Missing);
        // Not hidden either: a single game can ask for it.
        Assert.Equal(id == "eac" ? ["tpm2"] : [], r.SometimesMissing);
    }

    /// <summary>What Windows did not report is not known, neither ready nor missing; a part that is certainly off decides first.</summary>
    [Fact]
    public void WhatWindowsDoesNotReportIsNotKnown()
    {
        var unread = Of(Pc(f => f with { TpmPresent = TriState.Unknown }), "vanguard");
        Assert.Equal((ReadinessState.NotKnown, "tpm2"), (unread.State, unread.Unread.Single()));
        Assert.Equal(ReadinessState.NeedsStep, Of(Pc(f => f with { TpmPresent = TriState.Unknown, SecureBoot = TriState.No }), "vanguard").State);
        Assert.Equal(ReadinessState.NotKnown, Of(Pc() with { Firmware = null }, "faceit").State);
        // Who requires nothing is ready also when nothing was read.
        Assert.Equal(ReadinessState.Ready, Of(Pc() with { Firmware = null }, "battleye").State);
    }

    /// <summary>Virtualization features are asked for only in some accounts and modes: they do not stop the start, and are named.</summary>
    [Fact]
    public void VirtualizationIsNamedAndDoesNotDecide()
    {
        var r = Of(Pc(f => f with { VbsStatus = 0, HvciRunning = false, Iommu = TriState.No }), "faceit");
        Assert.Equal(ReadinessState.Ready, r.State);
        Assert.Equal(["hvci", "iommu", "vbs"], r.SometimesMissing.Order());
        Assert.Equal(["hvci", "vbs"], Of(Pc(f => f with { VbsStatus = -1 }), "faceit").SometimesUnread.Order());
    }

    [Fact]
    public void AFeatureThatKeepsBattlEyeOutHasToBeTurnedOff()
    {
        var pc = Pc(f => f with { StackProtection = TriState.Yes });
        var r = Of(pc, "battleye");
        Assert.Equal((ReadinessState.NeedsStep, "stackProtection"), (r.State, r.TurnOff.Single()));
        Assert.Equal(ReadinessState.Ready, Of(pc, "vanguard").State);
        // Not read: nothing to say, since almost no PC has it on.
        Assert.Equal(ReadinessState.Ready, Of(Pc(f => f with { StackProtection = TriState.Unknown }), "battleye").State);
        // The result about game access says the same in its row.
        Assert.Contains("accessBlocked", Findings.Checks.GameAccessCheck.Readiness(pc.Firmware, r.AntiCheat).Value, StringComparison.Ordinal);
    }

    [Fact]
    public void AWindowsThatIsTooOldNeedsAStep()
    {
        Assert.True(Of(Pc(build: 18363), "vanguard") is { State: ReadinessState.NeedsStep, WindowsTooOld: true });
        Assert.False(Of(Pc(build: 19045), "vanguard").WindowsTooOld);
        // Its maker names no build.
        Assert.Equal(ReadinessState.Ready, Of(Pc(build: 18363), "battleye").State);
    }

    [Fact]
    public void AnOldPawnIoStopsFaceitAndOldBoardFirmwareIsAHint()
    {
        var pc = Pc() with { Extras = new HardwareExtras { Programs = [new("PawnIO", "2.0.1", "namazso", false)] } };
        Assert.True(Of(pc, "faceit") is { State: ReadinessState.NeedsStep, OldPawnIo: "2.0.1" });
        Assert.Null(Of(pc, "vanguard").OldPawnIo);

        var board = Pc(f => f with { BoardManufacturer = "ASUSTeK COMPUTER INC.", BiosDate = new DateTime(2025, 6, 1) });
        Assert.True(Of(board, "vanguard") is { State: ReadinessState.Ready, OldBoardBios: true });
        Assert.False(Of(board, "faceit").OldBoardBios);
    }

    /// <summary>Battlefield 6 does not start without Secure Boot, though its anti-cheat leaves that to each game.</summary>
    [Fact]
    public void AGameThatAsksForMoreThanItsAntiCheatIsNamed()
    {
        var r = Of(Pc(f => f with { SecureBoot = TriState.No }), "javelin");
        Assert.Equal(ReadinessState.NeedsStep, r.State);
        Assert.Equal(("Battlefield 6", "secureBoot"), (Assert.Single(r.GamesNotReady).Game, r.GamesNotReady[0].Missing.Single()));
        Assert.Contains("Apex Legends", r.Games);
        Assert.Empty(Of(Pc(), "javelin").GamesNotReady);
        // Not reported is not missing, and not ready either.
        var unread = Of(Pc(f => f with { SecureBoot = TriState.Unknown }), "javelin");
        Assert.Empty(unread.GamesNotReady);
        Assert.Equal((ReadinessState.NotKnown, "secureBoot"), (unread.State, Assert.Single(unread.Unread)));
    }

    /// <summary>The installed one is on top, then what needs a step.</summary>
    [Fact]
    public void WhatConcernsTheReaderComesFirst()
    {
        var all = AntiCheatReadiness.For(Pc(f => f with { SecureBoot = TriState.No }, installed: "eac"), C);
        Assert.Equal(("eac", true), (all[0].AntiCheat.Id, all[0].Installed));
        Assert.Equal(["faceit", "vanguard"], all.Skip(1).Take(2).Select(r => r.AntiCheat.Id).Order());
    }

    /// <summary>Every requirement comes with its maker's page and the day it was read, and every part has its words.</summary>
    [Fact]
    public void EveryRequirementHasASourceAndADate()
    {
        foreach (var a in C.AntiCheat.AntiCheats)
        {
            Assert.True(a.Sources.Count > 0 && a.Sources.All(s => s.StartsWith("https://", StringComparison.Ordinal)), a.Id);
            Assert.True(DateOnly.TryParseExact(a.Checked, "yyyy-MM-dd", out var read) && read >= new DateOnly(2026, 10, 1), $"{a.Id}: {a.Checked}");
            foreach (var part in a.Required.Concat(a.Sometimes).Concat(a.BlockedBy))
            foreach (var lang in DocStore.Languages)
                Assert.True(Labels.Current.Has(lang, $"value.part.{part}"), $"{a.Id}: {part} in {lang}");
            Assert.Empty(a.Required.Intersect(a.Sometimes));
            Assert.Empty(a.Required.Concat(a.Sometimes).Except(Findings.Checks.GameAccessCheck.Parts));
        }
    }
}
