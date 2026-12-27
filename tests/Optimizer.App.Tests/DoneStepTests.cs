using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>
/// "I have done this" on a problem: a check that looks back over weeks cannot see it, so the problem leaves the list until a
/// newer sign says that it is back; any other check just looks again.
/// </summary>
public sealed class DoneStepTests
{
    private static readonly DateTime Today = new(2026, 12, 23, 18, 0, 0, DateTimeKind.Local);

    private DateTime _now = Today;
    private readonly AppSettings _settings = new() { Profile = "gaming", LastSeenWindowsVersion = "26300.1000" };
    private readonly FakeScanSource _source = new();
    private int _saves;

    private ScanState State() => new(CatalogData.Current, _settings, () => _saves++, _source, () => false, () => _now);

    /// <summary>A drive that stopped answering, last at <paramref name="last"/> (the time of the user's clock).</summary>
    private static Finding Drive(DateTime last) => new()
    {
        Id = "A.storageErrors", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Variant = "timeouts", Impact = 3, LastSign = last.ToUniversalTime(),
    };

    private static Finding Monitor => new() { Id = "F1.refresh", InstanceKey = "DISPLAY1", Subject = "LG", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 4 };

    [Fact]
    public void AProblemTheCheckCannotSeeSolvedLeavesTheList() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [Drive(Today.AddDays(-2))];
        var state = State();
        await state.ScanAsync();
        var problem = Assert.Single(state.ProfiledFindings);
        Assert.Null(state.SettledOf(problem));

        state.NoteDone(problem);
        Assert.Equal(new Settled(SettledBy.Done, new DateTimeOffset(Today)), state.SettledOf(problem));
        Assert.Equal(1, _saves);

        // The same old sign at the next scan is no news.
        await state.ScanAsync();
        Assert.NotNull(state.SettledOf(Assert.Single(state.ProfiledFindings)));
        Assert.Equal(1, _saves);
    });

    [Fact]
    public void ANewerSignBringsItBackAndSaysSo() => SingleThread.Run(async () =>
    {
        _source.Findings = run => [Drive(run == 1 ? Today.AddDays(-2) : Today.AddDays(3))];
        var state = State();
        await state.ScanAsync();
        state.NoteDone(state.ProfiledFindings[0]);
        _now = Today.AddDays(4);
        await state.ScanAsync();
        var back = Assert.Single(state.ProfiledFindings);
        Assert.Null(state.SettledOf(back));
        Assert.Equal(new DoneStep(new DateTimeOffset(Today), Back: true), state.DoneOf(back));

        // Done once more: from now on only something newer counts.
        state.NoteDone(back);
        await state.ScanAsync();
        Assert.NotNull(state.SettledOf(state.ProfiledFindings[0]));
    });

    [Fact]
    public void AProblemThatIsGoneIsForgotten() => SingleThread.Run(async () =>
    {
        _source.Findings = run => run == 1 ? [Drive(Today.AddDays(-2))] : [Drive(Today.AddDays(-2)) with { Status = FindingStatus.Ok, Variant = null, LastSign = null }];
        var state = State();
        await state.ScanAsync();
        state.NoteDone(state.ProfiledFindings[0]);
        await state.ScanAsync();
        Assert.Empty(_settings.DoneSteps);
    });

    /// <summary>The event log could not be read this time: that says nothing about the drive.</summary>
    [Fact]
    public void ACheckThatCouldNotLookForgetsNothing() => SingleThread.Run(async () =>
    {
        _source.Findings = run => run == 1 ? [Drive(Today.AddDays(-2))] : [Finding.NotRead("A.storageErrors")];
        var state = State();
        await state.ScanAsync();
        state.NoteDone(state.ProfiledFindings[0]);
        await state.ScanAsync();
        Assert.Single(_settings.DoneSteps);
    });

    /// <summary>The monitor's rate is read as it is now: still found means still there, whatever was said.</summary>
    [Fact]
    public void ACheckThatSeesTheStateOfNowDecidesItself() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [Monitor];
        var state = State();
        await state.ScanAsync();
        state.NoteDone(state.ProfiledFindings[0]);
        Assert.Null(state.SettledOf(state.ProfiledFindings[0]));
        Assert.Empty(_settings.DoneSteps);
        Assert.Equal(0, _saves);
    });

    [Fact]
    public void NotSolvedAfterAllItIsOnTheListAgain() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [Drive(Today.AddDays(-2))];
        var state = State();
        await state.ScanAsync();
        state.NoteDone(state.ProfiledFindings[0]);
        state.ForgetDone(state.ProfiledFindings[0]);
        Assert.Null(state.SettledOf(state.ProfiledFindings[0]));
    });

    [Fact]
    public void ItSurvivesTheSettingsFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"tunero-done-{Guid.NewGuid():N}.json");
        try
        {
            new AppSettings { DoneSteps = { ["A.storageErrors|"] = new DoneStep(new DateTimeOffset(Today), true) }, RecommendedAgain = { ["gpu.gameMode"] = new DateTimeOffset(Today) } }.Save(file);
            var read = AppSettings.Load(file);
            Assert.Equal(new DoneStep(new DateTimeOffset(Today), true), read.DoneSteps["A.storageErrors|"]);
            Assert.Equal(new DateTimeOffset(Today), read.RecommendedAgain["gpu.gameMode"]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // A fix the user undid.

    [Fact]
    public void AProblemWhoseFixWasUndoneAsksForNothing() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        Assert.Contains("power.turboRestore", state.Plan.Items.Select(i => i.Tweak.Id));
        Assert.Null(state.SettledOf(state.ProfiledFindings[0]));

        _source.TakenBack = () => new Dictionary<string, DateTimeOffset> { ["power.turboRestore"] = new DateTimeOffset(Today) };
        await state.ScanAsync();
        Assert.DoesNotContain("power.turboRestore", state.Plan.Items.Concat(state.Plan.Excluded).Select(i => i.Tweak.Id));
        Assert.Equal(new Settled(SettledBy.TakenBack, new DateTimeOffset(Today)), state.SettledOf(state.ProfiledFindings[0]));

        // The user wants it recommended after all: nothing is read for that.
        var reads = _source.Reads.Count;
        _now = Today.AddMinutes(1);
        state.RecommendAgain(["power.turboRestore"]);
        Assert.Contains("power.turboRestore", state.Plan.Items.Select(i => i.Tweak.Id));
        Assert.Null(state.SettledOf(state.ProfiledFindings[0]));
        Assert.Equal(reads, _source.Reads.Count);
    });

    /// <summary>What is critical stays on the list, whoever undid what.</summary>
    [Fact]
    public void ACriticalProblemIsNotSettledByAnUndo() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo with { Critical = true }];
        _source.TakenBack = () => new Dictionary<string, DateTimeOffset> { ["power.turboRestore"] = new DateTimeOffset(Today) };
        var state = State();
        await state.ScanAsync();
        Assert.Null(state.SettledOf(state.ProfiledFindings[0]));
    });
}
