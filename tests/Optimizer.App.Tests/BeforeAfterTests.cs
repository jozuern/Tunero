using System.Globalization;
using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Actions;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// "Before and after": the way through the test on fakes. The changes run through the engine on the sandbox of
/// <see cref="AppFixture"/>, the runs are made-up numbers, and the clock does not wait.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class BeforeAfterTests : IDisposable
{
    private const string GameMode = "gpu.gameMode", Windowed = "gpu.windowedOptimizations", PciPower = "power.pcieAspmOff";

    private readonly AppFixture _app = new();
    private readonly string _benchFolder = Path.Combine(Path.GetTempPath(), "tunero-trial-" + Guid.NewGuid().ToString("N"));
    private readonly string _language = Loc.Instance.Language;

    /// <summary>What the runs measure, one after the other: a frame rate, or null for a run without frames.</summary>
    private readonly Queue<double?> _runs = new();
    private readonly List<int> _tones = [];
    private readonly List<string> _said = [];
    private List<GameProcess> _windows = [new("game.exe", "Game")];
    private int _benchmarkOpened;

    /// <summary>Runs before a run records: the reader does something meanwhile.</summary>
    private Action<int>? _duringRun;
    private int _run;
    private string _front = "game.exe";
    private double _clock;

    /// <summary>Runs once while the games are listed: the reader does something meanwhile.</summary>
    private Action? _whileListing;

    private BenchmarkViewModel Bench { get; }
    private BeforeAfterViewModel Test { get; }

    public BeforeAfterTests()
    {
        _app.Host.CurrentPage = Page.Games;
        _app.Host.FullView = true;
        // As on most PCs: everything the test can turn on is off.
        _app.Host.Facts.Set("gpu.hasDiscrete", true).Set("display.autoHdr", false).Set("cpu.x3dMultiCcd", false);
        foreach (var name in new[] { "AutoGameModeEnabled", "AllowAutoGameMode" })
            RegistryValue.Write(_app.Pc.Registry, Hive.User, @"Software\Microsoft\GameBar", name, "dword", "0");
        Bench = new BenchmarkViewModel(_app.Host, _app.Dialogs, new FakeToolRunner())
        {
            BenchFolder = _benchFolder,
            ReadConditions = () => Task.FromResult(_app.Host.Profile!),
            ListWindows = () =>
            {
                Interlocked.Exchange(ref _whileListing, null)?.Invoke();
                return _windows;
            },
            Say = _said.Add,
            StopSession = () => { },
            PlayTones = count =>
            {
                _tones.Add(count);
                return Task.CompletedTask;
            },
            ProgramInFront = () => _front,
            Wait = async (time, ct) =>
            {
                await Task.Yield();
                ct.ThrowIfCancellationRequested();
                _clock += time.TotalSeconds;
            },
            CaptureRun = async (request, ct) =>
            {
                var end = _clock + request.Delay + PresentMon.Beginning.TotalSeconds + request.Seconds;
                request.Started!();
                _run++;
                _duringRun?.Invoke(_run);
                while (_clock < end)
                {
                    await Task.Yield();
                    ct.ThrowIfCancellationRequested();
                }
                return _runs.Dequeue() is { } fps ? new FrameStats(6000, 60, fps, fps * 0.7, 1000 / (fps * 0.7), "Hardware: Independent Flip") : null;
            },
        };
        Test = new BeforeAfterViewModel(_app.Host, Bench, () => _benchmarkOpened++);
    }

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _app.Dispose();
        if (Directory.Exists(_benchFolder)) Directory.Delete(_benchFolder, true);
    }

    private static string N(double value) => value.ToString("0.0", CultureInfo.CurrentCulture);

    private bool IsOn(string id) => _app.Services.Engine.Detect(TweakCatalog.Current.Get(id)!, _app.Host.Facts).IsOn;

    private void Measures(params double?[] runs)
    {
        foreach (var run in runs) _runs.Enqueue(run);
    }

    private async Task Setup(params string[] ticked)
    {
        Test.StartCommand.Execute(null);
        await Bench.RefreshProcessesCommand.ExecuteAsync(null);
        Bench.SelectedProcess = "game.exe";
        foreach (var row in Test.Rows) row.IsTicked = ticked.Contains(row.Tweak.Id);
    }

    /// <summary>Up to the change that is made.</summary>
    private async Task UpToTheChange(params string[] ticked)
    {
        await Setup(ticked);
        await Test.MeasureCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Change, Test.Step);
        await Test.ChangeCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Ready, Test.Step);
    }

    // ---------------- The way through ----------------

    /// <summary>The whole way: three runs with one way into the game, the change, three more, and an answer in words.</summary>
    [Fact]
    public void ItMeasuresChangesMeasuresAndSaysWhatCameOfIt() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5, 108.2, 107.5, 109);
        Bench.PlaySound = true;
        await Setup(GameMode);
        Assert.Equal(1, Test.StepNumber);
        await Test.MeasureCommand.ExecuteAsync(null);

        // One tone per run, two only at the end, where the reader comes back.
        Assert.Equal([1, 1, 1, 2], _tones);
        Assert.Equal((TrialStep.Change, 3), (Test.Step, Test.StepNumber));
        Assert.False(IsOn(GameMode));
        Assert.Contains(N(100.2), Test.StepText, StringComparison.Ordinal);
        Assert.Equal(Test.Spoken, _said[^1]);

        await Test.ChangeCommand.ExecuteAsync(null);
        Assert.True(IsOn(GameMode));
        Assert.Equal(TrialStep.Ready, Test.Step);

        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal((TrialStep.Result, 4), (Test.Step, Test.StepNumber));
        Assert.Equal(Loc.Instance.Format("Trial_Faster", N(8.053)), Test.Headline);
        Assert.Equal(Loc.Instance.Format("Trial_Better", N(8.053), N(6.339), N(9.767)), Test.SureText);
        Assert.Equal((N(100.17) + " FPS", N(108.23) + " FPS"), (Test.BeforeFps, Test.AfterFps));
        Assert.True(Test is { SpeaksForKeeping: true, SpeaksForTakingBack: false });
        Assert.NotNull(Test.Plot);
        // The runs are the benchmark's: they are saved there with both sides.
        Assert.Equal([3, 3], BenchmarkStore.Load(_benchFolder, "game.exe")!.Sets.Select(s => s.Runs.Count));

        Test.KeepCommand.Execute(null);
        Assert.Equal(TrialStep.Ended, Test.Step);
        Assert.True(IsOn(GameMode));
        Assert.Equal(Loc.Instance["Trial_KeptOn"], Test.StepText);
    });

    /// <summary>Taking back means exactly the changes of the test: one that was on before stays on.</summary>
    [Fact]
    public void TakingBackUndoesOnlyWhatTheTestChanged() => SingleThread.Run(async () =>
    {
        await _app.Runner.ApplyAsync(TweakCatalog.Current.Get(Windowed)!);
        Measures(100, 101, 99.5, 92, 91.5, 92.4);
        await UpToTheChange(GameMode);
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Trial_Slower", N(8.186)), Test.Headline);
        Assert.True(Test.SpeaksForTakingBack);

        await Test.TakeBackCommand.ExecuteAsync(null);
        Assert.False(IsOn(GameMode));
        Assert.True(IsOn(Windowed));
        Assert.Equal((TrialStep.Ended, Loc.Instance["Trial_TakenBack"]), (Test.Step, Test.StepText));
    });

    /// <summary>The other way round: what Tunero turned on goes off for the runs after, and "put it back" turns it on again.</summary>
    [Fact]
    public void AChangeThatIsOnCanBeTestedByTurningItOff() => SingleThread.Run(async () =>
    {
        await _app.Runner.ApplyAsync(TweakCatalog.Current.Get(Windowed)!);
        Measures(100, 101, 99.5, 100.4, 99.8, 100.9);
        await Setup();
        Assert.True(Test.HasBothWays);
        Test.TurnsOff = true;
        Assert.Equal([Windowed], Test.Rows.Select(r => r.Tweak.Id));
        Test.Rows[0].IsTicked = true;
        await Test.MeasureCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Trial_DoOff"], Test.ChangeText);
        await Test.ChangeCommand.ExecuteAsync(null);
        Assert.False(IsOn(Windowed));
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Trial_NotClear"], Test.Headline);
        // No side to take: neither button is the one to press.
        Assert.True(Test is { SpeaksForKeeping: false, SpeaksForTakingBack: false });

        await Test.TakeBackCommand.ExecuteAsync(null);
        Assert.True(IsOn(Windowed));
        Assert.Equal(TrialStep.Ended, Test.Step);
    });

    /// <summary>
    /// Another power plan since the first runs: faster, but maybe because of that. The test says so right under the answer and
    /// presses for neither side. What is odd about a run is said in words of this test, not of the benchmark's A and B.
    /// </summary>
    [Fact]
    public void WhatElseWasDifferentIsSaidAndTakesTheAccentAway() => SingleThread.Run(async () =>
    {
        static PowerInfo Plan(string name) => new(Guid.Empty, name, PowerPersonality.Balanced, null, null, null, null, true, false, false, null);
        _app.Host.Profile = _app.Host.Profile! with { Power = Plan("Balanced") };
        Measures(100, 101, 99.5, 108.2, 107.5, 109);
        await UpToTheChange(GameMode);
        _app.Host.Profile = _app.Host.Profile! with { Power = Plan("Another plan") };
        _duringRun = run => _front = run == 5 ? "browser.exe" : "game.exe";
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Trial_Faster", N(8.1)), Test.Headline);
        Assert.Equal(Loc.Instance.Format("Trial_AlsoDifferent", Loc.Instance["Bench_PartPowerPlan"]), Test.AlsoText);
        Assert.True(Test is { SpeaksForKeeping: false, SpeaksForTakingBack: false });
        var hint = Assert.Single(Test.Hints, h => h.StartsWith(Loc.Instance.Format("Trial_Run", 2, 3), StringComparison.Ordinal));
        Assert.DoesNotContain("B2", hint, StringComparison.Ordinal);
    });

    /// <summary>Turned off for the test and on again, a change still belongs to the setup that made it.</summary>
    [Fact]
    public void ATestDoesNotTakeAChangeOutOfItsSetup() => SingleThread.Run(async () =>
    {
        await _app.Runner.ApplyBatchAsync([TweakCatalog.Current.Get(Windowed)!], "", "", new ApplyOptions { Setup = "Play" });
        Measures(100, 101, 99.5, 100.4, 99.8, 100.9);
        await Setup();
        Test.TurnsOff = true;
        Test.Rows[0].IsTicked = true;
        await Test.MeasureCommand.ExecuteAsync(null);
        await Test.ChangeCommand.ExecuteAsync(null);
        Assert.False(IsOn(Windowed));
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        await Test.TakeBackCommand.ExecuteAsync(null);
        Assert.Equal((true, "Play"), (IsOn(Windowed), _app.Services.Store.Get(Windowed)?.Setup));
    });

    /// <summary>The tick of a change was taken away in the question: it is kept on purpose, not a change that could not be put back.</summary>
    [Fact]
    public void WhatTheReaderKeepsIsNoFailure() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await UpToTheChange(GameMode, Windowed);
        Test.StopCommand.Execute(null);
        _app.Dialogs.Confirming = request =>
        {
            request.Sheet!.Rows.Single(r => r.Tweak.Id == Windowed).IsTicked = false;
            return _app.Dialogs.ConfirmApplyResult;
        };
        await Test.TakeBackCommand.ExecuteAsync(null);
        Assert.Equal((false, true), (IsOn(GameMode), IsOn(Windowed)));
        Assert.Equal((TrialStep.Ended, Loc.Instance["Trial_KeptOn"]), (Test.Step, Test.StepText));
    });

    // ---------------- Stopped or gone wrong ----------------

    /// <summary>Closed while the games are listed again: the test does not start behind the reader's back.</summary>
    [Fact]
    public void ClosedBeforeItStartsItStaysClosed() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await Setup(GameMode);
        _whileListing = () => Test.CloseCommand.Execute(null);
        await Test.MeasureCommand.ExecuteAsync(null);
        Assert.Equal((TrialStep.Closed, 0), (Test.Step, _run));
    });

    /// <summary>Stopped during the runs before the change: nothing was changed, and it says so.</summary>
    [Fact]
    public void StoppedBeforeTheChangeNothingIsChanged() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await Setup(GameMode);
        _duringRun = run =>
        {
            if (run == 2) Test.StopCommand.Execute(null);
        };
        await Test.MeasureCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Ended, Test.Step);
        Assert.Equal(Loc.Instance["Trial_StoppedClean"], Test.StepText);
        Assert.Null(Test.Names);
        Assert.False(IsOn(GameMode));
        Assert.False(Bench.IsCapturing);
        Assert.Equal(0, _app.Dialogs.ConfirmApplyCalls);
    });

    /// <summary>Stopped after the change, at the button or during a run: it names what is on, and both ways out are there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppedAfterTheChangeItSaysWhatIsOn(bool duringARun) => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5, 108.2, 107.5, 109);
        await UpToTheChange(GameMode);
        if (duringARun)
        {
            _duringRun = run =>
            {
                if (run == 5) Test.StopCommand.Execute(null);
            };
            await Test.MeasureAgainCommand.ExecuteAsync(null);
        }
        else
        {
            Test.StopCommand.Execute(null);
        }
        Assert.Equal(TrialStep.Stopped, Test.Step);
        Assert.True(Test.Decides);
        Assert.Equal(_app.Runner.Title(TweakCatalog.Current.Get(GameMode)!), Test.Names);
        Assert.Equal(Loc.Instance["Trial_StoppedOn"], Test.StepText);
        Assert.Equal("", Test.Headline);

        await Test.TakeBackCommand.ExecuteAsync(null);
        Assert.False(IsOn(GameMode));
        Assert.Equal(Loc.Instance["Trial_TakenBack"], Test.StepText);
    });

    /// <summary>A run without frames says why, and trying again records only what is missing.</summary>
    [Fact]
    public void ARunThatFailsIsTriedAgain() => SingleThread.Run(async () =>
    {
        Measures(100, null, 101, 99.5);
        await Setup(GameMode);
        await Test.MeasureCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Before, Test.Step);
        Assert.True(Test is { HasFailed: true, IsMeasuring: false, CanStop: true });
        Assert.Equal(Loc.Instance["Bench_NoFrames"], Test.Status);

        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Change, Test.Step);
        Assert.Empty(_runs);
        Assert.Equal(3, Assert.Single(BenchmarkStore.Load(_benchFolder, "game.exe")!.Sets).Runs.Count);
    });

    /// <summary>Cancelled at the confirmation: the test waits, says that nothing was changed, and can go on or end.</summary>
    [Fact]
    public void ACancelledConfirmationChangesNothing() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await Setup(GameMode);
        await Test.MeasureCommand.ExecuteAsync(null);
        _app.Dialogs.ConfirmApplyResult = null;
        await Test.ChangeCommand.ExecuteAsync(null);
        Assert.Equal((TrialStep.Change, Loc.Instance["Trial_NotChanged"]), (Test.Step, Test.Note));
        Test.StopCommand.Execute(null);
        Assert.Equal(Loc.Instance["Trial_StoppedClean"], Test.StepText);
    });

    /// <summary>Cancelled when it should go back: the change is still on, so the choice stays too.</summary>
    [Fact]
    public void ACancelledTakeBackKeepsTheChoice() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await UpToTheChange(GameMode);
        Test.StopCommand.Execute(null);
        _app.Dialogs.ConfirmApplyResult = null;
        await Test.TakeBackCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Stopped, Test.Step);
        Assert.True(IsOn(GameMode));
    });

    /// <summary>Undone on the page Changes meanwhile: the test does not claim that it is on, and has nothing to take back.</summary>
    [Fact]
    public void WhatWasUndoneElsewhereIsNoLongerItsOwn() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await UpToTheChange(GameMode);
        await _app.Runner.UndoAsync(TweakCatalog.Current.Get(GameMode)!);
        Test.StopCommand.Execute(null);
        Assert.Equal(TrialStep.Ended, Test.Step);
        Assert.Null(Test.Names);
    });

    /// <summary>Undone before the runs after it: they would compare the same with the same, so the change comes first again.</summary>
    [Fact]
    public void WithoutItsChangeThereIsNothingToMeasure() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5);
        await UpToTheChange(GameMode);
        await _app.Runner.UndoAsync(TweakCatalog.Current.Get(GameMode)!);
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal((TrialStep.Change, Loc.Instance["Trial_NotChanged"]), (Test.Step, Test.Note));
        Assert.Equal(3, _run);

        await Test.ChangeCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Ready, Test.Step);
        Measures(108.2, 107.5, 109);
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Result, Test.Step);
    });

    /// <summary>
    /// Other sets picked on the benchmark's own card between the runs: the test takes its own again. Deleted there, the runs
    /// before the change leave nothing to compare with, and what is on waits for a decision.
    /// </summary>
    [Fact]
    public void TheBenchmarksCardCannotMixUpTheTest() => SingleThread.Run(async () =>
    {
        Measures(100, 101, 99.5, 108.2, 107.5, 109);
        await UpToTheChange(GameMode);
        var before = Bench.BeforeSet;
        Bench.BeforeSet = BenchmarkViewModel.NewSet;
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal(TrialStep.Result, Test.Step);
        Assert.Equal(before, Bench.BeforeSet);
        Assert.NotEqual(before, Bench.AfterSet);
        Test.KeepCommand.Execute(null);

        Measures(100, 101, 99.5);
        await _app.Runner.UndoAsync(TweakCatalog.Current.Get(GameMode)!);
        await UpToTheChange(GameMode);
        Bench.ClearRunsCommand.Execute(null);
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Assert.Equal((TrialStep.Stopped, Loc.Instance["Trial_RunsGone"]), (Test.Step, Test.Note));
        Assert.NotNull(Test.Names);
    });

    // ---------------- What can be tested ----------------

    /// <summary>
    /// Only what the runs can judge: it needs no restart and no new sign-in and is about the frames. A new entry of the catalog
    /// shows up here first, so somebody decides whether a frame rate says anything about it.
    /// </summary>
    [Fact]
    public void OnlyWhatTheRunsCanJudgeIsOffered()
    {
        var offered = TweakCatalog.Current.Tweaks.Where(BeforeAfterViewModel.CanTest).ToList();
        Assert.Equal(["background.backgroundAppsOff", "gpu.gameMode", "gpu.windowedOptimizations", "power.gamingPlan", "power.pcieAspmOff", "power.turboRestore", "power.ultimatePlan"],
            offered.Select(t => t.Id).Order());
        Assert.All(offered, t => Assert.False(t.Restart || t.SignOut));
    }

    /// <summary>The simple view offers what is rated to help, and says how many more the full view has.</summary>
    [Fact]
    public void TheSimpleViewOffersWhatCanHelp() => SingleThread.Run(async () =>
    {
        _app.Host.FullView = false;
        await Setup();
        Assert.DoesNotContain(Test.Rows, r => r.Tweak.Id == PciPower);
        Assert.Contains(Test.Rows, r => r.Tweak.Id == GameMode);
        Assert.NotNull(Test.MoreText);
        _app.Host.FullView = true;
        Test.Refresh();
        Assert.Contains(Test.Rows, r => r.Tweak.Id == PciPower);
        Assert.Null(Test.MoreText);
    });

    /// <summary>Nothing ticked, no game, or one that is not running: the test does not begin, and says why.</summary>
    [Fact]
    public void ItBeginsOnlyWithAGameThatRunsAndSomethingToTest() => SingleThread.Run(async () =>
    {
        await Setup();
        Assert.False(Test.MeasureCommand.CanExecute(null));
        Assert.Equal(Loc.Instance["Off_PickFirst"], Test.MeasureOff);
        Test.Rows.Single(r => r.Tweak.Id == GameMode).IsTicked = true;
        Assert.True(Test.MeasureCommand.CanExecute(null));
        Bench.SelectedProcess = null;
        Assert.False(Test.MeasureCommand.CanExecute(null));
        Assert.Equal(Loc.Instance["Off_PickGame"], Test.MeasureOff);

        _windows = [];
        await Bench.PickAsync("game.exe", "Game");
        await Test.MeasureCommand.ExecuteAsync(null);
        Assert.Equal((TrialStep.Setup, Loc.Instance["Trial_NotRunning"]), (Test.Step, Test.Note));
        Assert.True(Test.NoGameRuns);
        Test.OpenBenchmarkCommand.Execute(null);
        Assert.Equal(1, _benchmarkOpened);
    });

    /// <summary>Of two power plans only one can be active: ticking one takes the tick from the other.</summary>
    [Fact]
    public void ChangesThatExcludeEachOtherAreNotTestedTogether() => SingleThread.Run(async () =>
    {
        await Setup();
        var plans = Test.Rows.Where(r => r.Tweak.Id is "power.gamingPlan" or "power.ultimatePlan").ToList();
        if (plans.Count < 2) return;
        plans[0].IsTicked = true;
        plans[1].IsTicked = true;
        Assert.False(plans[0].IsTicked);
    });

    /// <summary>Every step has a heading and texts in both languages, and none shows a key.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryStepSaysWhatToDo(string language) => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage(language);
        Measures(100, 101, 99.5, 108.2, 107.5, 109);
        var spoken = new List<string>();
        Test.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BeforeAfterViewModel.Step)) spoken.Add(Test.Spoken);
        };
        await UpToTheChange(GameMode);
        await Test.MeasureAgainCommand.ExecuteAsync(null);
        Test.KeepCommand.Execute(null);
        Test.CloseCommand.Execute(null);
        Assert.True(Test.IsClosed);
        Assert.Equal(8, spoken.Count);
        Assert.All(spoken, s => Assert.DoesNotContain("Trial_", s, StringComparison.Ordinal));
        Assert.All(_said, s => Assert.DoesNotContain("Trial_", s, StringComparison.Ordinal));
    });
}
