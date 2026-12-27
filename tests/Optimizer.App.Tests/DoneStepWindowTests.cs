using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Platform;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>"I have done this" and a change the user took back, in the window: what the details offer and what the page says then.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class DoneStepWindowTests : IDisposable
{
    private const string Trim = "storage.trimOn";

    private readonly WindowFixture _window = new(Trim);
    private readonly string _language = Loc.Instance.Language;

    public DoneStepWindowTests()
    {
        Loc.Instance.SetLanguage("en");
        RegistryValue.Write(_window.App.Pc.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification", "dword", "1");
        // The history has the time of this PC.
        _window.Now = DateTime.Now.AddMinutes(1);
    }

    private MainViewModel Vm => _window.Vm;
    private FakeScanSource Scan => _window.Scan;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private Finding Drive(int days = -2) => new()
    {
        Id = "A.storageErrors", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Variant = "timeouts", Impact = 3, LastSign = _window.Now.AddDays(days).ToUniversalTime(),
    };

    private static readonly Finding Memory = new() { Id = "A.xmp", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Impact = 4 };

    private static readonly Finding TrimOff = new() { Id = "F18.trim", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2 };

    private FindingItemViewModel Row(string id) => Vm.Findings.Single(r => r.Finding.Id == id);

    /// <summary>The check reads the event log of the last weeks: the old entries stay, whatever the user repaired.</summary>
    [Fact]
    public void AStepTheCheckCannotSeeLeavesTheListAndComesBack() => SingleThread.Run(async () =>
    {
        Scan.Detect = _ => [];
        Scan.Findings = run => run < 3 ? [Drive()] : [Drive(days: 3)];
        await Vm.ScanAsync();
        var row = Row("A.storageErrors");
        Assert.Equal((true, false, "Problem"), (row.OffersDone, row.OffersPutBack, row.Status));
        Assert.Equal([row.Key], Vm.Steps().Select(r => r.Key));

        await Vm.MarkDoneCommand.ExecuteAsync(row);
        Assert.Equal(2, Scan.Runs);
        Assert.StartsWith("Off your list: ", Vm.ResultText, StringComparison.Ordinal);
        Assert.Empty(Vm.Steps());
        Assert.Null(Vm.OverviewBadge);
        row = Row("A.storageErrors");
        Assert.Equal((false, true, "Info"), (row.OffersDone, row.OffersPutBack, row.Status));
        Assert.StartsWith("You said today that this is done.", row.Note, StringComparison.Ordinal);

        // It happens again three days later.
        _window.Now = _window.Now.AddDays(4);
        await Vm.ScanAsync();
        row = Assert.Single(Vm.Steps());
        Assert.True(row.OffersDone);
        Assert.Contains("It happened again ", row.ShownAgainText, StringComparison.Ordinal);
    });

    [Fact]
    public void TheDetailsPutADoneStepBack() => SingleThread.Run(async () =>
    {
        Scan.Detect = _ => [];
        Scan.Findings = _ => [Drive()];
        await Vm.ScanAsync();
        await Vm.MarkDoneCommand.ExecuteAsync(Row("A.storageErrors"));
        Assert.Empty(Vm.Steps());
        Vm.PutBackCommand.Execute(Row("A.storageErrors"));
        Assert.Single(Vm.Steps());
        Assert.Empty(_window.Settings.DoneSteps);
        Assert.StartsWith("On your list again: ", Vm.ResultText, StringComparison.Ordinal);
    });

    /// <summary>The memory's speed is read as it is now: said done or not, what counts is what the next scan finds.</summary>
    [Theory]
    [InlineData(FindingStatus.Problem, "Tunero still finds this: ", 1)]
    [InlineData(FindingStatus.Ok, "Solved: ", 0)]
    [InlineData(FindingStatus.Unknown, "Tunero could not check this right now: ", 0)]
    public void AStepTheCheckSeesIsJustCheckedAgain(FindingStatus then, string says, int left) => SingleThread.Run(async () =>
    {
        Scan.Detect = _ => [];
        Scan.Findings = run => [run == 1 ? Memory : Memory with { Status = then }];
        await Vm.ScanAsync();
        await Vm.MarkDoneCommand.ExecuteAsync(Row("A.xmp"));
        Assert.StartsWith(says, Vm.ResultText, StringComparison.Ordinal);
        Assert.Equal(left, Vm.Steps().Count);
        Assert.Empty(_window.Settings.DoneSteps);
    });

    /// <summary>What Tunero can do itself is no step to tick off.</summary>
    [Fact]
    public void AFixOfTuneroIsNotAskedAbout() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [TrimOff];
        await Vm.ScanAsync();
        Assert.False(Row("F18.trim").OffersDone);
    });

    /// <summary>
    /// The user undid the change: the next scan recommended it again, as if they had not decided. It is not on the list, its
    /// details say why, and one click brings it back.
    /// </summary>
    [Fact]
    public void AChangeTakenBackIsNotRecommendedAgain() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [_window.App.Services.Engine.Detect(TweakCatalog.Current.Get(Trim)!, new Facts()).IsOn ? TrimOff with { Status = FindingStatus.Ok } : TrimOff];
        await Vm.ScanAsync();
        var trim = Vm.Recommendations.Single().Tweak!;
        await Vm.Runner.ApplyAsync(trim);
        await _window.Settled();
        Assert.Empty(Vm.Recommendations);
        await Vm.Runner.UndoAsync(trim);
        await _window.Settled();

        Assert.Empty(Vm.Recommendations);
        Assert.Empty(Vm.RecommendationsExcluded);
        Assert.Empty(Vm.Steps());
        Assert.Null(Vm.OverviewBadge);
        var tweak = Vm.Tweaks.Single();
        Assert.StartsWith("You turned this back today.", tweak.Note, StringComparison.Ordinal);
        Assert.Equal(("Recommend it again", true, false), (tweak.StopIgnoringText, tweak.IsIgnored, tweak.IsRecommended));
        var problem = Row("F18.trim");
        Assert.Equal((null, true, "Recommend it again", "Info"), (problem.Fix, problem.OffersPutBack, problem.PutBackText, problem.Status));
        Assert.StartsWith("You turned the change for this back today.", problem.Note, StringComparison.Ordinal);

        await Vm.StopIgnoringCommand.ExecuteAsync(tweak);
        Assert.Equal(Trim, Vm.Recommendations.Single().Tweak!.Id);
        Assert.StartsWith("Recommended again where it fits: ", Vm.ResultText, StringComparison.Ordinal);
    });

    /// <summary>The same way back from the problem's side.</summary>
    [Fact]
    public void TheProblemBringsItsUndoneFixBack() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [TrimOff];
        Scan.TakenBack = () => new Dictionary<string, DateTimeOffset> { [Trim] = new(_window.Now.AddDays(-1)) };
        await Vm.ScanAsync();
        Assert.Empty(Vm.Recommendations);
        Vm.PutBackCommand.Execute(Row("F18.trim"));
        Assert.Equal(Trim, Vm.Recommendations.Single().Tweak!.Id);
        Assert.NotNull(Row("F18.trim").Fix);
        Assert.Equal([Trim], _window.Settings.RecommendedAgain.Keys);
    });
}
