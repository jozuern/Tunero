using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.History;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>A change the user undid is decided: it is not recommended again, as a setting or as the fix of a problem, until they ask for it.</summary>
public sealed class TakenBackTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 23, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false);
    private static readonly UsageProfile Gaming = CatalogData.Current.Profiles.Default;
    private static readonly Finding Turbo = new() { Id = "F6.turbo", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 3 };

    private readonly EngineFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    private static ChangeRecord Applied(string id, int minutes, HistoryResult result = HistoryResult.Done, string? account = "a") => new() { Tweak = id, Time = Noon.AddMinutes(minutes), Result = result, Account = account };
    private static UndoRecord Undone(string id, int minutes, HistoryResult result = HistoryResult.Done, string? account = "a") => new() { Tweak = id, Time = Noon.AddMinutes(minutes), Result = result, Account = account };

    [Fact]
    public void TheLastStepDecides()
    {
        Assert.Empty(TakenBack.Of([], "a"));
        Assert.Empty(TakenBack.Of([Applied("x", 0)], "a"));
        Assert.Equal(Noon.AddMinutes(1), TakenBack.Of([Applied("x", 0), Undone("x", 1)], "a")["x"]);
        Assert.Empty(TakenBack.Of([Applied("x", 0), Undone("x", 1), Applied("x", 2)], "a"));
        // Neither an undo nor an apply that failed changed what is on.
        Assert.Empty(TakenBack.Of([Applied("x", 0), Undone("x", 1, HistoryResult.Failed)], "a"));
        Assert.Single(TakenBack.Of([Applied("x", 0), Undone("x", 1), Applied("x", 2, HistoryResult.Failed)], "a"));
        Assert.Empty(TakenBack.Of([Undone("x", 1), new ReapplyRecord { Tweak = "x", Time = Noon.AddMinutes(2), Account = "a" }], "a"));
    }

    [Fact]
    public void AnotherAccountDecidesForItself()
    {
        Assert.Empty(TakenBack.Of([Undone("x", 1, account: "b")], "a"));
        Assert.Single(TakenBack.Of([Undone("x", 1, account: null)], "a"));
        Assert.Single(TakenBack.Of([Undone("x", 1, account: "b")], null));
    }

    /// <summary>"Recommend again" holds until the change is undone once more.</summary>
    [Fact]
    public void AskedForAgainItCountsOnlyFromTheNextUndo()
    {
        var again = new Dictionary<string, DateTimeOffset> { ["x"] = Noon.AddMinutes(5) };
        Assert.Empty(TakenBack.Of([Undone("x", 1)], "a", again));
        Assert.Single(TakenBack.Of([Undone("x", 1), Applied("x", 6), Undone("x", 7)], "a", again));
    }

    private static TweakStatus Off(string id, bool recommended, bool backup = false) =>
        new(TweakCatalog.Current.Get(id)!, TweakState.NotApplied, 1, ["none"], null, recommended, [], backup);

    private static Dictionary<string, DateTimeOffset> Taken(params string[] ids) => ids.ToDictionary(id => id, _ => Noon);

    [Fact]
    public void ItIsNotRecommendedAgain()
    {
        TweakStatus[] states = [Off("gpu.gameMode", recommended: true), Off("input.mouseAccelOff", recommended: true)];
        var before = Recommendations.ForProfile(Gaming, states, [], Facts).Plan;
        Assert.Contains("gpu.gameMode", before.Items.Concat(before.Excluded).Select(i => i.Tweak.Id));

        var after = Recommendations.ForProfile(Gaming, states, [], Facts, takenBack: Taken("gpu.gameMode"));
        Assert.DoesNotContain("gpu.gameMode", after.Plan.Items.Concat(after.Plan.Excluded).Select(i => i.Tweak.Id));
        Assert.Contains("input.mouseAccelOff", after.Plan.Items.Concat(after.Plan.Excluded).Select(i => i.Tweak.Id));
        var tweak = after.Tweaks.Single(p => p.Tweak.Id == "gpu.gameMode");
        Assert.Equal((false, true, Noon), (tweak.Recommended, tweak.Ignored, tweak.TakenBack));
    }

    /// <summary>A change nobody recommends is simply off, and one that is on again some other way was not taken back.</summary>
    [Fact]
    public void OnlyWhatWouldBeRecommendedSaysSo()
    {
        var plain = Assert.Single(Recommendations.ForProfile(Gaming, [Off("gpu.gameMode", recommended: false)], [], Facts, takenBack: Taken("gpu.gameMode")).Tweaks);
        Assert.Equal((false, null), (plain.Ignored, plain.TakenBack));
        var backup = Assert.Single(Recommendations.ForProfile(Gaming, [Off("gpu.gameMode", recommended: true, backup: true)], [], Facts, takenBack: Taken("gpu.gameMode")).Tweaks);
        Assert.Equal((true, null), (backup.Recommended, backup.TakenBack));
        // Ignored by hand: that is what the page says about it.
        var ignored = Assert.Single(Recommendations.ForProfile(Gaming, [Off("gpu.gameMode", recommended: true)], [], Facts, ignoredTweaks: new HashSet<string> { "gpu.gameMode" }, takenBack: Taken("gpu.gameMode")).Tweaks);
        Assert.Equal((true, null), (ignored.Ignored, ignored.TakenBack));
    }

    [Fact]
    public void ItIsNotOfferedAsTheFixOfAProblem()
    {
        Assert.Single(Recommendations.ForProfile(Gaming, [Off("power.turboRestore", false)], [Turbo], Facts).Plan.Items);
        var plan = Recommendations.ForProfile(Gaming, [Off("power.turboRestore", false)], [Turbo], Facts, takenBack: Taken("power.turboRestore"));
        Assert.True(plan.Plan.IsEmpty);
        Assert.Empty(plan.Plan.Excluded);
        Assert.Equal(Noon, Assert.Single(plan.Tweaks).TakenBack);
        Assert.True(Assert.Single(plan.Findings).IsProblem);
    }

    /// <summary>A fix built for this PC is in no list of tweaks: only its id says that it was undone.</summary>
    [Fact]
    public void ItIsNotOfferedAsAFixBuiltForThisPc()
    {
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        var problem = new Finding { Id = "F8.test", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 3, Fix = fix };
        var plan = Recommendations.ForProfile(Gaming, [], [problem], Facts, takenBack: Taken(fix.Id)).Plan;
        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.Excluded);
    }

    /// <summary>From the undo in the session to the history it writes: the scan after it knows.</summary>
    [Fact]
    public async Task AnUndoOfTheSessionIsReadFromItsHistory()
    {
        _fx.RestorePoints.Enabled = false;
        var history = new HistoryRecorder(new HistoryStore(_fx.BackupRoot, secure: false), "2.0.0", "26300.9550", "S-1-5-21-1-2-3-1001");
        var session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock, history);
        var ads = TweakCatalog.Current.Get("privacy.advertisingIdOff")!;
        await session.ApplyAsync(ads, Facts, new ApplyOptions { ContinueWithoutRestorePoint = true }, () => RestorePointChoice.Continue);
        Assert.Empty(TakenBack.Of(history.ReadActions(), history.Account));
        Assert.True((await session.UndoAsync(ads)).Success);
        Assert.Equal([ads.Id], TakenBack.Of(history.ReadActions(), history.Account).Keys);
    }
}
