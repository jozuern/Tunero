using System.Globalization;
using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;

namespace Optimizer.App.Tests;

/// <summary>
/// The frame rate benchmark's card, on fakes: a capture that hands out made-up numbers, a clock that does not wait, a key
/// and tones that only note what was asked. Nothing starts PresentMon, no process is read and nothing makes a sound.
/// </summary>
// With the tests that switch the app's language: some here do too.
[Collection(nameof(ChangeGateCollection))]
public sealed class BenchmarkCardTests : IDisposable
{
    private readonly FakePageHost _host = new() { CurrentPage = Page.Performance };
    private readonly FakeDialogs _dialogs = new();

    /// <summary>Saved runs of this test only; a card of the same test reads them again like the app after a restart.</summary>
    private readonly string _benchFolder = Path.Combine(Path.GetTempPath(), "tunero-bench-" + Guid.NewGuid().ToString("N"));

    /// <summary>What the user hears, what is said, and what was recorded, in order.</summary>
    private readonly List<string> _events = [];
    private readonly List<CaptureRequest> _requests = [];
    private readonly FakeKey _key = new();
    private readonly AppSettings _settings = new();
    private int _settingsSaved;

    /// <summary>Seconds the card has waited for so far; the ten minutes of the key are waited for only when a test lets them pass.</summary>
    private double _clock;
    private TaskCompletionSource _keyTime = new();

    private string? _front = "a.exe";

    /// <summary>The result of the next runs, one after the other; the last one stays.</summary>
    private readonly Queue<FrameStats?> _results = new();

    public void Dispose()
    {
        if (Directory.Exists(_benchFolder)) Directory.Delete(_benchFolder, true);
    }

    private sealed class FakeKey : IStartKey
    {
        public int? Free = 9;
        public Action? Pressed;
        public int Released;

        public int? Take(Action pressed)
        {
            if (Free is not null) Pressed = pressed;
            return Free;
        }

        public void Release()
        {
            Pressed = null;
            Released++;
        }
    }

    private static FrameStats Stats(double fps, double low = 70) => new(6000, 60, fps, low, 1000 / low, "Hardware: Independent Flip");

    private BenchmarkViewModel Card(params FrameStats?[] results)
    {
        foreach (var result in results) _results.Enqueue(result);
        return new BenchmarkViewModel(_host, _dialogs, new FakeToolRunner())
        {
            BenchFolder = _benchFolder,
            ReadConditions = Conditions,
            ListWindows = () => [new GameProcess("window.exe", "A window")],
            Key = _key,
            Settings = _settings,
            SaveSettings = () => _settingsSaved++,
            Say = text => _events.Add($"say: {text}"),
            StopSession = () => _events.Add("session stopped"),
            PlayTones = count =>
            {
                _events.Add($"tones: {count}");
                return Task.CompletedTask;
            },
            ProgramInFront = () => _front,
            Wait = async (time, ct) =>
            {
                if (time == BenchmarkViewModel.KeyTime)
                {
                    await _keyTime.Task.WaitAsync(ct);
                    return;
                }
                await Task.Yield();
                ct.ThrowIfCancellationRequested();
                _clock += time.TotalSeconds;
            },
            CaptureRun = async (request, ct) =>
            {
                _requests.Add(request);
                var end = _clock + request.Delay + PresentMon.Beginning.TotalSeconds + request.Seconds;
                request.Started!();
                while (_clock < end)
                {
                    await Task.Yield();
                    ct.ThrowIfCancellationRequested();
                }
                return _results.Count > 1 ? _results.Dequeue() : _results.Peek();
            },
        };
    }

    /// <summary>What the PC has now, where that is no longer what the last scan read.</summary>
    private HardwareProfile? _now;

    private Task<HardwareProfile> Conditions() => Task.FromResult(_now ?? _host.Profile!);

    private static string N(double value) => value.ToString("0.0", CultureInfo.CurrentCulture);

    private static async Task Before(BenchmarkViewModel card, int runs)
    {
        for (var i = 0; i < runs; i++) await card.CaptureBeforeCommand.ExecuteAsync(null);
    }

    private static async Task After(BenchmarkViewModel card, int runs)
    {
        for (var i = 0; i < runs; i++) await card.CaptureAfterCommand.ExecuteAsync(null);
    }

    private void Scan(string driver, int? update = null) => _host.Profile = _host.Profile! with
    {
        Os = _host.Profile.Os with { Ubr = update ?? _host.Profile.Os.Ubr },
        Gpus = [new GpuInfo("Radeon RX 9070", Vendor.Amd, "PCI", driver, null, null, null, null, GpuKind.Discrete, null, null, null, 0, TriState.Unknown)],
    };

    // ---------------- Sets ----------------

    /// <summary>
    /// The runs are saved per game: a card opened after a restart shows the A runs of the game measured last and picks up
    /// with B. Another game's runs stay saved when the pick changes, and nothing goes without a question.
    /// </summary>
    [Fact]
    public void RunsSurviveARestartPerGame() => SingleThread.Run(async () =>
    {
        var first = Card(Stats(100), Stats(101), Stats(99.5));
        first.SelectedProcess = "game.exe";
        await Before(first, 3);
        Assert.Equal(Loc.Instance["Bench_Done"], first.BenchmarkStatus);
        first.SelectedProcess = "other.exe";
        await Before(first, 1);
        Assert.Equal("A1", Assert.Single(first.Runs).Label);

        // "Restart": other.exe was measured last, so it shows first; picking game.exe brings its three A runs.
        _results.Clear();
        var second = Card(Stats(108.2, 90), Stats(107.5, 91), Stats(109, 90.5));
        await second.LoadAsync();
        Assert.Equal(["window.exe"], second.Processes.Select(p => p.Exe)); // the test's list, not this PC's
        Assert.Single(second.Runs);
        second.SelectedProcess = "game.exe";
        Assert.Equal(["A1", "A2", "A3"], second.Runs.Select(r => r.Label));
        Assert.Equal(3, second.BenchmarkStepNumber);
        Assert.True(second.CanCaptureAfter);
        await After(second, 3);
        Assert.Equal(Loc.Instance.Format("Bench_Better", N(8.053), N(6.339), N(9.767)), second.ComparisonText);
        Assert.StartsWith(Loc.Instance.Format("Bench_Ranges", N(100.17), N(99.5), N(101), N(108.23), N(107.5), N(109)), second.RangesText, StringComparison.Ordinal);
        Assert.EndsWith(Loc.Instance.Format("Bench_First", 5), second.RangesText, StringComparison.Ordinal);
        Assert.NotEmpty(second.LowComparisonText);

        _dialogs.Answer = false;
        second.ClearRunsCommand.Execute(null);
        Assert.Equal(6, second.Runs.Count);
        Assert.NotNull(BenchmarkStore.Load(_benchFolder, "game.exe"));
        _dialogs.Answer = true;
        second.ClearRunsCommand.Execute(null);
        Assert.Empty(second.Runs);
        Assert.Null(BenchmarkStore.Load(_benchFolder, "game.exe"));
        Assert.NotNull(BenchmarkStore.Load(_benchFolder, "OTHER.EXE"));
    });

    /// <summary>
    /// Runs belong to one game: picking another one starts over at "capture A", so A and B never mix two games. The
    /// moment the list is filled again (no game picked) clears nothing, and the same game picked again keeps its runs.
    /// </summary>
    [Fact]
    public void PickingAnotherGameStartsTheRunsOver() => SingleThread.Run(async () =>
    {
        var page = Card(Stats(100));
        page.SelectedProcess = "a.exe";
        await Before(page, 3);
        await After(page, 1);
        Assert.Equal(4, page.Runs.Count);
        Assert.Equal(4, page.BenchmarkStepNumber);

        page.SelectedProcess = null;
        page.SelectedProcess = "A.EXE";
        Assert.Equal(4, page.Runs.Count);

        page.SelectedProcess = "b.exe";
        Assert.Empty(page.Runs);
        Assert.Equal("", page.ComparisonText);
        Assert.Equal("", page.BenchmarkStatus);
        Assert.Equal(2, page.BenchmarkStepNumber);
        Assert.False(page.CanCaptureAfter);
        await Before(page, 1);
        Assert.Equal("A1", Assert.Single(page.Runs).Label);
    });

    /// <summary>
    /// Any two sets compare: B becomes the new A for the next driver, a set picked on one side leaves the other, and a
    /// driver that changed starts a new set by itself, so no set mixes two of them.
    /// </summary>
    [Fact]
    public void ASetIsKeptForTheNextDriver() => SingleThread.Run(async () =>
    {
        Scan("32.0.1");
        var card = Card(Stats(100), Stats(101), Stats(99.5), Stats(108.2), Stats(107.5), Stats(109), Stats(90));
        card.SelectedProcess = "a.exe";
        await Before(card, 3);
        await After(card, 3);
        Assert.Equal("", card.NewDriverText);
        Assert.Equal(Loc.Instance["Bench_DiffNone"], card.DifferencesText);
        int a = card.BeforeSet!.Value, b = card.AfterSet!.Value;

        // The new driver arrives with a scan.
        Scan("32.0.2", update: 77);
        card.ShowRuns();
        Assert.Equal($"{Loc.Instance.Format("Bench_DriverNew", "32.0.1", "32.0.2")} {Loc.Instance["Bench_NewContinue"]}", card.NewDriverText);
        card.ContinueCommand.Execute(null);
        Assert.Equal((b, BenchmarkViewModel.NewSet, 3), (card.BeforeSet!.Value, card.AfterSet!.Value, card.BenchmarkStepNumber));
        Assert.EndsWith(Loc.Instance["Bench_NewCaptureB"], card.NewDriverText, StringComparison.Ordinal);
        await After(card, 1);
        Assert.Equal("", card.NewDriverText);
        Assert.Contains(Loc.Instance.Format("Bench_DiffPair", Loc.Instance["Bench_PartGraphicsDriver"], "32.0.1", "32.0.2"), card.DifferencesText, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Bench_DiffPair", "Windows", "26300.0", "26300.77"), card.DifferencesText, StringComparison.Ordinal);

        // One more A with the new driver: not into the set of the old one.
        await Before(card, 1);
        Assert.Equal(4, card.SavedSets.Count);
        Assert.NotEqual(b, card.BeforeSet);
        Assert.Contains(Loc.Instance.Format("Bench_NewSetDriver", "A"), card.Hints);

        // The first set against the last, and turned around by picking the set of the other side.
        var last = card.BeforeSet!.Value;
        card.AfterSet = a;
        Assert.Equal((last, a), (card.BeforeSet!.Value, card.AfterSet!.Value));
        card.BeforeSet = a;
        Assert.Equal((a, last), (card.BeforeSet!.Value, card.AfterSet!.Value));
        card.BeforeSet = null; // the list is filled again
        card.BeforeSet = a;
        Assert.Equal(["A1", "A2", "A3", "B1"], card.Runs.Select(r => r.Label));
        Assert.Equal((a, last), BenchmarkStore.Load(_benchFolder, "a.exe") is { } saved ? (saved.Before!.Value, saved.After!.Value) : default);
    });

    /// <summary>
    /// A driver installed just before the run, which no scan has seen: the run is saved with it and starts a set of its own,
    /// and the card does not call the driver of the old scan the new one. The changes come from the scan that still runs.
    /// </summary>
    [Fact]
    public void ARunIsSavedWithWhatThePcHasNow() => SingleThread.Run(async () =>
    {
        Scan("32.0.1");
        var card = Card(Stats(100));
        card.SelectedProcess = "a.exe";
        await Before(card, 1);
        var old = _host.Profile!;
        Scan("32.0.2");
        _now = _host.Profile! with
        {
            Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, null, null, null, null, true, false, false, null),
            Extras = new HardwareExtras { Nvidia = new NvidiaInfo(null, 90, null, null, null, null, new Dictionary<string, NvidiaVrr>()) },
        };
        _host.Profile = old;
        var scan = new TaskCompletionSource();
        _host.ScanInProgress = scan.Task;
        var run = card.CaptureAfterCommand.ExecuteAsync(null);
        await SingleThread.Until(() => _requests.Count == 2, "the recording");
        Assert.Equal(90, _requests[^1].Limits.DriverCap);
        for (var i = 0; i < 3000; i++) await Task.Yield();
        Assert.False(run.IsCompleted);
        _host.Profile = old with { Memory = new MemoryInfo(32, [new MemoryModule(32, 6000, 6000, "", "", "A", "", 34, 9)]) };
        scan.SetResult();
        await run;

        var context = BenchmarkStore.Load(_benchFolder, "a.exe")!.Sets[1].Runs[0].Context!;
        Assert.Equal(("32.0.2", "Balanced", 6000), (context.GraphicsDriver, context.PowerPlan, context.MemoryMts));
        Assert.Contains(Loc.Instance.Format("Bench_DiffPair", Loc.Instance["Bench_PartGraphicsDriver"], "32.0.1", "32.0.2"), card.DifferencesText, StringComparison.Ordinal);
        Assert.Equal("", card.NewDriverText);
        // The next scan is newer than the run.
        Scan("32.0.3");
        card.ShowRuns();
        Assert.Contains("32.0.3", card.NewDriverText, StringComparison.Ordinal);
    });

    /// <summary>A name is saved and shows in the lists; a set and a run go only after a question.</summary>
    [Fact]
    public void SetsAreNamedAndDeletedOneByOne() => SingleThread.Run(async () =>
    {
        var card = Card(Stats(100), Stats(90), Stats(100.2), Stats(110));
        card.SelectedProcess = "a.exe";
        await Before(card, 3);
        await After(card, 1);
        Assert.Contains(Loc.Instance.Format("Bench_HintOutlier", "A2"), card.Hints);

        card.SavedSets[0].Name = "  Baseline ";
        Assert.Equal("Baseline", card.SetChoices[0].Name);
        Assert.Equal("Baseline", BenchmarkStore.Load(_benchFolder, "a.exe")!.Sets[0].Name);
        card.SavedSets[0].Name = " ";
        Assert.Null(BenchmarkStore.Load(_benchFolder, "a.exe")!.Sets[0].Name);
        Assert.Equal(card.SavedSets[0].AutomaticName, card.SetChoices[0].Name);

        _dialogs.Answer = false;
        card.DeleteRunCommand.Execute(card.Runs[1]);
        card.DeleteSetCommand.Execute(card.SavedSets[1]);
        Assert.Equal((4, 2), (card.Runs.Count, _dialogs.Asked.Count));
        _dialogs.Answer = true;
        card.DeleteRunCommand.Execute(card.Runs[1]);
        Assert.Equal([N(100), N(100.2)], BenchmarkStore.Load(_benchFolder, "a.exe")!.Sets[0].Stats.Select(s => N(s.AverageFps)));
        Assert.DoesNotContain(Loc.Instance.Format("Bench_HintOutlier", "A2"), card.Hints);
        card.DeleteSetCommand.Execute(card.SavedSets[1]);
        Assert.Equal((BenchmarkViewModel.NewSet, 2), (card.AfterSet!.Value, card.Runs.Count));
        Assert.Single(BenchmarkStore.Load(_benchFolder, "a.exe")!.Sets);
    });

    /// <summary>
    /// Runs of Tunero 1.x are shown, compared and named as what they are; a new run never joins them, because they hold the
    /// way back into the game.
    /// </summary>
    [Fact]
    public void OldRunsStayApart() => SingleThread.Run(async () =>
    {
        Directory.CreateDirectory(_benchFolder);
        const string run = """{ "Side": "A", "Captured": "2026-12-01T10:00:00Z", "Stats": { "Frames": 6000, "Seconds": 60, "AverageFps": 100, "OnePercentLowFps": 70, "P99FrameTimeMs": 14.3 } }""";
        File.WriteAllText(Path.Combine(_benchFolder, "bench-a.exe.json"), $$"""{ "Game": "a.exe", "Updated": "2026-12-01T10:00:00Z", "Runs": [{{run}}, {{run}}, {{run}}] }""");
        var card = Card(Stats(100));
        await card.LoadAsync();
        card.SelectedProcess = "a.exe";
        Assert.Equal(3, card.Runs.Count);
        Assert.Contains(Loc.Instance.Format("Bench_HintOld", "A"), card.Hints);
        await Before(card, 1);
        Assert.Single(card.Runs);
        Assert.Equal(2, card.SavedSets.Count);
        Assert.Contains(Loc.Instance.Format("Bench_NewSetOld", "A"), card.Hints);
    });

    // ---------------- The start ----------------

    /// <summary>
    /// The run starts after the delay, one tone marks its start and two its end, and each state is said: the way back to the
    /// game, then the end with what is next.
    /// </summary>
    [Fact]
    public void ARunIsAnnouncedFromTheStartToTheEnd() => SingleThread.Run(async () =>
    {
        var card = Card(Stats(100));
        card.SelectedProcess = "a.exe";
        var states = new List<string>();
        card.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(card.BenchmarkStatus)) states.Add(card.BenchmarkStatus);
        };
        Assert.Equal(10, card.StartAfter);
        await Before(card, 1);

        var request = Assert.Single(_requests);
        Assert.Equal(("a.exe", 60, 10), (request.Program, request.Seconds, request.Delay));
        Assert.Equal(Enumerable.Range(1, 10).Reverse().Select(s => Loc.Instance.Format("Bench_GoBackTones", s)), states.Take(10));
        Assert.Equal([Loc.Instance.Format("Bench_Capturing", "a.exe", 60), Loc.Instance["Bench_Done"]], states.Skip(10));
        Assert.Equal(
        [
            $"say: {Loc.Instance.Format("Bench_GoBackTones", 10)}", "tones: 1", "tones: 2",
            $"say: {Loc.Instance["Bench_Done"]} {Loc.Instance.Format("Bench_SideDone", "A", 1)} {Loc.Instance.Format("Bench_Step2", 1)}",
        ], _events);

        // The game was in front, so a screen reader dropped the end: it is said once more in Tunero.
        card.WindowActivated();
        card.WindowActivated();
        Assert.Equal(5, _events.Count);
        Assert.Equal(_events[3], _events[4]);

        // Without tones the text promises none, and the choice is saved.
        _events.Clear();
        card.PlaySound = false;
        card.StartAfter = 5;
        Assert.Equal((2, 5, false), (_settingsSaved, _settings.BenchmarkStart, _settings.BenchmarkSound));
        await Before(card, 2);
        await After(card, 3);
        Assert.Equal($"say: {Loc.Instance.Format("Bench_GoBack", 5)}", _events[0]);
        Assert.DoesNotContain(_events, e => e.StartsWith("tones", StringComparison.Ordinal));
        Assert.Contains(card.ComparisonText, _events[^1], StringComparison.Ordinal);
    });

    /// <summary>
    /// With the key the run starts on a press, and the key works for the next run too. It goes back with Stop, when the page
    /// is left, after ten minutes, and when the start is changed.
    /// </summary>
    [Fact]
    public void TheKeyIsTakenOnlyWhileItIsWaitedFor() => SingleThread.Run(async () =>
    {
        _settings.BenchmarkStart = BenchmarkViewModel.WithKey;
        var card = Card(Stats(100));
        card.SelectedProcess = "a.exe";
        await card.CaptureBeforeCommand.ExecuteAsync(null);
        var key = Loc.Instance.Format("Bench_Key", 9);
        Assert.True(card is { IsArmed: true, CanStop: true, IsCapturing: false, CanCaptureBefore: true });
        Assert.Equal(Loc.Instance.Format("Bench_Armed", key), card.BenchmarkStatus);
        Assert.Empty(_requests);

        for (var i = 1; i <= 2; i++)
        {
            _key.Pressed!();
            _key.Pressed!(); // a second press during the run does nothing
            await SingleThread.Until(() => !card.IsCapturing, "the run");
            Assert.Equal((i, 1), (card.Runs.Count, _requests[^1].Delay));
            Assert.Equal(Loc.Instance.Format("Bench_DoneKey", key), card.BenchmarkStatus);
            Assert.NotNull(_key.Pressed);
        }

        card.StopCommand.Execute(null);
        Assert.True(card is { IsArmed: false, CanStop: false });
        Assert.Null(_key.Pressed);
        Assert.Equal(Loc.Instance["Bench_KeyStopped"], card.BenchmarkStatus);

        await card.CaptureBeforeCommand.ExecuteAsync(null);
        card.PageShown(true);
        Assert.NotNull(_key.Pressed);
        card.PageShown(false);
        Assert.Null(_key.Pressed);
        Assert.Equal("", card.BenchmarkStatus);

        await card.CaptureBeforeCommand.ExecuteAsync(null);
        _keyTime.SetResult();
        await SingleThread.Until(() => !card.IsArmed, "the ten minutes");
        Assert.Null(_key.Pressed);
        Assert.Equal(Loc.Instance["Bench_KeyReleased"], card.BenchmarkStatus);

        _keyTime = new TaskCompletionSource();
        await card.CaptureBeforeCommand.ExecuteAsync(null);
        card.StartAfter = 20;
        Assert.Null(_key.Pressed);

        // All three combinations belong to other programs.
        card.StartAfter = BenchmarkViewModel.WithKey;
        _key.Free = null;
        await card.CaptureBeforeCommand.ExecuteAsync(null);
        Assert.False(card.IsArmed);
        Assert.Contains(Loc.Instance.Format("Bench_Key", 11), card.BenchmarkStatus, StringComparison.Ordinal);
    });

    /// <summary>The app is closed during a run: PresentMon and its trace session end with it.</summary>
    [Fact]
    public void TheEndOfTheAppEndsARun() => SingleThread.Run(async () =>
    {
        var over = new TaskCompletionSource();
        var card = Card(Stats(100));
        card.CaptureRun = async (_, ct) =>
        {
            over.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return null;
        };
        var page = new PerformanceViewModel(_host, _dialogs, null, new FakeToolRunner()) { Benchmark = card, PawnIoInstalled = () => false };
        page.CloseSensors();
        Assert.Empty(_events);
        card.SelectedProcess = "a.exe";
        var run = card.CaptureBeforeCommand.ExecuteAsync(null);
        await over.Task;
        page.CloseSensors();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("session stopped", _events);
        Assert.Equal(Loc.Instance["Bench_Stopped"], card.BenchmarkStatus);
        Assert.Empty(card.Runs);
    });

    /// <summary>A run that lacks a part says so beside its numbers.</summary>
    [Fact]
    public void ARunThatLacksAPartIsMarked()
    {
        var run = new SavedRun(DateTime.UtcNow, Stats(100) with { LeftOutShare = 0.33 }, null);
        Assert.Equal(Loc.Instance.Format("Bench_MarkLeftOut", "33"), BenchmarkText.Row("A1", 1, 0, run).Note);
        Assert.Equal("", BenchmarkText.Row("A1", 1, 0, run with { Stats = Stats(100) with { LeftOutShare = 0.02 } }).Note);
    }

    /// <summary>The page is left during a run that a press started: the run goes on and is kept, the key is not.</summary>
    [Fact]
    public void LeavingThePageDuringARunKeepsTheRun() => SingleThread.Run(async () =>
    {
        _settings.BenchmarkStart = BenchmarkViewModel.WithKey;
        var card = Card(Stats(100));
        card.SelectedProcess = "a.exe";
        await card.CaptureBeforeCommand.ExecuteAsync(null);
        _key.Pressed!();
        card.PageShown(false);
        Assert.Null(_key.Pressed);
        await SingleThread.Until(() => !card.IsCapturing, "the run");
        Assert.Single(card.Runs);
        Assert.False(card.IsArmed);
        Assert.Equal(Loc.Instance["Bench_Done"], card.BenchmarkStatus);
    });

    /// <summary>A run during which another program was in front for a while says so; nobody who could tell is no mark.</summary>
    [Fact]
    public void ARunWithAnotherProgramInFrontIsMarked() => SingleThread.Run(async () =>
    {
        var card = Card(Stats(100));
        card.SelectedProcess = "a.exe";
        var looks = 0;
        var watched = new BenchmarkViewModel(_host, _dialogs, new FakeToolRunner())
        {
            BenchFolder = _benchFolder, ReadConditions = Conditions, ListWindows = card.ListWindows, Key = _key, Say = _ => { }, PlayTones = _ => Task.CompletedTask, Wait = card.Wait, CaptureRun = card.CaptureRun,
            ProgramInFront = () => looks++ < 30 ? "Tunero.exe" : "A.exe",
        };
        watched.SelectedProcess = "a.exe";
        await Before(watched, 1);
        Assert.Equal(0.25, BenchmarkStore.Load(_benchFolder, "a.exe")!.Sets[0].Runs[0].Stats.BehindShare); // 30 of 120 looks
        Assert.Equal(Loc.Instance.Format("Bench_MarkBehind", 25), watched.Runs[0].Note);

        // Windows does not name a Store game's window: the looks without an answer count as looks, or 4 of 120 would be "100 %".
        looks = 26;
        var store = new BenchmarkViewModel(_host, _dialogs, new FakeToolRunner())
        {
            BenchFolder = _benchFolder, ReadConditions = Conditions, ListWindows = card.ListWindows, Key = _key, Say = _ => { }, PlayTones = _ => Task.CompletedTask, Wait = card.Wait, CaptureRun = card.CaptureRun,
            ProgramInFront = () => looks++ < 30 ? "Tunero.exe" : null,
        };
        store.SelectedProcess = "b.exe";
        await Before(store, 1);
        Assert.Equal(Loc.Instance.Format("Bench_MarkBehind", 3), store.Runs[0].Note);

        _front = null;
        card.SelectedProcess = "c.exe";
        await Before(card, 1);
        Assert.Equal("", card.Runs[0].Note);
        Assert.Null(BenchmarkStore.Load(_benchFolder, "c.exe")!.Sets[0].Runs[0].Stats.BehindShare);
    });

    /// <summary>Stop, no frames and a recording that did not start keep no run; only Stop makes no sound, because the user is not in the game.</summary>
    [Fact]
    public void AFailedRunIsSaidAndNotKept() => SingleThread.Run(async () =>
    {
        var card = Card((FrameStats?)null);
        card.SelectedProcess = "a.exe";
        await Before(card, 1);
        Assert.Equal(Loc.Instance["Bench_NoFrames"], card.BenchmarkStatus);
        Assert.Equal("tones: 2", _events[^2]);

        _events.Clear();
        var recording = false;
        card.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(card.BenchmarkStatus) || card.BenchmarkStatus != Loc.Instance.Format("Bench_Capturing", "a.exe", 60)) return;
            recording = card is { CanStop: true, CanCaptureBefore: false };
            card.StopCommand.Execute(null);
        };
        await Before(card, 1);
        Assert.True(recording);
        Assert.Equal(Loc.Instance["Bench_Stopped"], card.BenchmarkStatus);
        Assert.DoesNotContain("tones: 2", _events);

        card.CaptureRun = (_, _) => throw new CaptureFailedException(6);
        await Before(card, 1);
        Assert.Equal(Loc.Instance.Format("Bench_TraceFailed", 6), card.BenchmarkStatus);
        Assert.Empty(card.Runs);
        Assert.False(Directory.Exists(_benchFolder));
        Assert.True(card.CanCaptureBefore);
    });

    /// <summary>A run that fails at once: the countdown, which hears of the start only afterwards, no longer writes over the reason.</summary>
    [Fact]
    public void TheReasonOfAFastFailureStays() => SingleThread.Run(async () =>
    {
        var card = Card((FrameStats?)null);
        card.SelectedProcess = "a.exe";
        card.CaptureRun = (request, _) =>
        {
            request.Started!();
            // The window is busy until the start has been reported.
            Thread.Sleep(200);
            throw new CaptureFailedException(6);
        };
        await Before(card, 1);
        for (var i = 0; i < 100; i++) await Task.Yield();
        Assert.Equal(Loc.Instance.Format("Bench_TraceFailed", 6), card.BenchmarkStatus);
    });

    /// <summary>The capture goes to the program the picked game really runs as; the runs stay under the picked one.</summary>
    [Fact]
    public void TheCaptureFollowsTheGameToItsRunningProgram() => SingleThread.Run(async () =>
    {
        var game = new InstalledGame("Example", "Steam", @"D:\Games\Example", @"D:\Games\Example\Example.exe");
        _host.Profile = _host.Profile! with { Software = _host.Profile.Software! with { Games = [game] } };
        IReadOnlyList<GameProcess> windows = [new("Example_Vulkan.exe", "Example", @"D:\Games\Example\Example_Vulkan.exe")];
        var asked = new List<string>();
        var page = new BenchmarkViewModel(_host, new FakeDialogs(), new FakeToolRunner())
        {
            BenchFolder = _benchFolder, ReadConditions = Conditions, ListWindows = () => windows, Key = _key, Say = _ => { }, PlayTones = _ => Task.CompletedTask, ProgramInFront = () => null,
            CaptureRun = (request, _) =>
            {
                asked.Add(request.Program);
                return Task.FromResult<FrameStats?>(null);
            },
        };
        page.SelectedProcess = "Example.exe";
        await Before(page, 1);
        windows = [.. windows, new("Example.exe", "Example", @"D:\Games\Example\Example.exe")];
        await Before(page, 1);
        Assert.Equal(["Example_Vulkan.exe", "Example.exe"], asked);
        Assert.Equal("Example.exe", page.SelectedProcess);
    });

    // ---------------- Words ----------------

    /// <summary>After a language switch the run rows, the comparison, the lists and the status line are in the new language too.</summary>
    [Fact]
    public void RunsFollowALanguageSwitch()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("en");
        try
        {
            SingleThread.Run(async () =>
            {
                var page = Card(Stats(100) with { Spikes = 1 });
                page.SelectedProcess = "a.exe";
                await Before(page, 1);
                Assert.Equal("1 spike", page.Runs[0].Spikes);
                Loc.Instance.SetLanguage("de");
                page.ShowRuns();
                var row = Assert.Single(page.Runs);
                Assert.Equal("1-%-Low 70,0 FPS", row.Low);
                Assert.Equal("1 Ruckler", row.Spikes);
                Assert.Contains("6.000 Frames", row.Details, StringComparison.Ordinal);
                Assert.EndsWith("Hardware: Independent Flip", row.Details, StringComparison.Ordinal);
                Assert.Equal(Loc.Instance["Bench_Done"], page.BenchmarkStatus);
                Assert.Equal(Loc.Instance.Format("Bench_NeedRuns", RunComparer.MinRuns), page.ComparisonText);
                Assert.Equal(Loc.Instance.Format("Bench_Step2", 1), page.BenchmarkStep);
                Assert.Equal(["nach 5 Sekunden", "nach 10 Sekunden", "nach 20 Sekunden", "mit einer Taste im Spiel"], page.StartOptions.Select(o => o.Name));
                Assert.Equal("Neue Messreihe", page.SetChoices[^1].Name);
            });
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>A comparison that a frame limit decided says so instead of "no difference", and a limit on one side only as a hint.</summary>
    [Fact]
    public void AFrameLimitIsNamedInsteadOfAVerdict()
    {
        FrameStats[] Held(double fps) => [.. new[] { fps, fps + 0.1, fps - 0.1 }.Select(f => Stats(f) with { Limit = FrameLimit.FrameCap, LimitFps = 141 })];
        FrameStats[] Free(double fps) => [.. new[] { fps, fps + 0.3, fps - 0.3 }.Select(f => Stats(f) with { Limit = FrameLimit.GraphicsCard })];
        Assert.Equal(Loc.Instance.Format("Bench_Capped", N(141)), BenchmarkText.Average(Held(141), Held(141)));
        Assert.Equal(Loc.Instance.Format("Bench_LimitCap", 141), BenchmarkText.Limit(Held(141), Held(141)));
        Assert.Equal($"A: {Loc.Instance["Bench_LimitGpu"]} B: {Loc.Instance.Format("Bench_LimitCap", 141)}", BenchmarkText.Limit(Free(120), Held(141)));
        Assert.StartsWith($"B", BenchmarkText.Average(Free(120), Held(141)), StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Bench_HintHeld", "B", N(141)), BenchmarkText.Hints(Set(1, Free(120)), Set(2, Held(141))));
        Assert.DoesNotContain(Loc.Instance.Format("Bench_HintHeld", "A", N(141)), BenchmarkText.Hints(Set(1, Held(141)), Set(2, Held(150))));
        Assert.Null(BenchmarkText.Limit([Stats(100)], []));
    }

    private static RunSet Set(int id, params FrameStats[] runs) =>
        new(id, [.. runs.Select((r, i) => new SavedRun(new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc).AddMinutes(id * 60 + i), r, new MeasureContext { GraphicsDriver = "610.47" }))]);

    /// <summary>Latency and spikes are compared where both sides have them and mean the same; fewer of them is better.</summary>
    [Fact]
    public void TheOtherValuesKnowWhatIsBetter()
    {
        FrameStats Run(double latency, int spikes, string source = LatencySource.Frame) => Stats(100) with { LatencyMs = latency, LatencySource = source, Spikes = spikes };
        FrameStats[] a = [Run(20, 9), Run(20.2, 10), Run(19.8, 11)], b = [Run(16, 10), Run(16.1, 9), Run(15.9, 11)];
        var lines = BenchmarkText.Others(a, b);
        Assert.Equal(
        [
            Loc.Instance.Format("Bench_OtherNone", Loc.Instance["Bench_ValueSpikes"], N(10), N(10)),
            Loc.Instance.Format("Bench_OtherBetter", Loc.Instance["Bench_LatencyFrame"], $"{N(20)} ms", $"{N(16)} ms"),
        ], lines);
        Assert.Single(BenchmarkText.Others(a, [.. b.Select(r => r with { LatencySource = LatencySource.Input })]));
        Assert.Empty(BenchmarkText.Others([Stats(1), Stats(2), Stats(3)], b));
        Assert.Contains(Loc.Instance.Format("Bench_HintGenerated", N(100), N(200)), BenchmarkText.Hints(
            Set(1, Stats(100) with { DisplayedFps = 100, GeneratedShare = 0 }), Set(2, Stats(100) with { DisplayedFps = 200, GeneratedShare = 0.5 })));
    }

    /// <summary>Before B exists the spread of A says what a comparison will be able to show.</summary>
    [Fact]
    public void TheRunsOfAForecastWhatShows()
    {
        var hints = BenchmarkText.Hints(Set(1, Stats(99), Stats(101), Stats(100)), null);
        Assert.Equal([Loc.Instance.Format("Bench_HintForecast", N(3.0), N(2.0))], hints);
        Assert.Empty(BenchmarkText.Hints(null, null));
    }

    /// <summary>The copied text has what somebody else needs to judge the result, and the changes by their names.</summary>
    [Fact]
    public void TheCopiedResultStandsOnItsOwn()
    {
        var before = Set(1, Stats(100), Stats(101), Stats(99.5)) with { Name = "Baseline" };
        var after = Set(2, Stats(108.2), Stats(107.5), Stats(109));
        after = after with { Runs = [.. after.Runs.Select(r => r with { Context = r.Context! with { GraphicsDriver = "621.10", Changes = ["a", "b", "c", "d", "e", "f", "g"] } })] };
        var text = BenchmarkText.Report(new SavedBenchmark("game.exe", DateTime.UtcNow, [before, after]) { Title = "The Game" }, before, after, id => id.ToUpperInvariant());
        Assert.Contains("The Game (game.exe)", text, StringComparison.Ordinal);
        Assert.Contains("A: Baseline", text, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Bench_Better", N(8.053), N(6.339), N(9.767)), text, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Bench_DiffPair", Loc.Instance["Bench_PartGraphicsDriver"], "610.47", "621.10"), text, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Bench_DiffOnlyB", Loc.Instance.Format("Bench_AndMore", "A, B, C, D, E", 2)), text, StringComparison.Ordinal);
        Assert.Contains("  B3: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bench_", text, StringComparison.Ordinal);
    }

    // ---------------- The list of games ----------------

    /// <summary>
    /// Running games first under the scan's names, then the other programs with a window, then the installed games that
    /// are not running, marked; each part by name, one row per exe.
    /// </summary>
    [Fact]
    public void GameListPutsWhatRunsFirst()
    {
        var games = new[]
        {
            new InstalledGame("Fortnite", "Epic", @"D:\Games\Fortnite", @"D:\Games\Fortnite\FortniteClient-Win64-Shipping.exe"),
            new InstalledGame("Counter-Strike 2", "Steam", @"D:\Steam\cs2", @"D:\Steam\cs2\game\bin\win64\cs2.exe"),
            new InstalledGame("No exe found", "Steam", @"D:\Steam\x", null),
        };
        var windows = new[]
        {
            new GameProcess("explorer.exe", "Windows Explorer"),
            new GameProcess("cs2.exe", "Counter-Strike 2 window"),
            new GameProcess("chrome.exe", "Google Chrome"),
        };
        var list = BenchmarkViewModel.GameList(games, windows);
        Assert.Equal(["Counter-Strike 2", "Google Chrome", "Windows Explorer", "Fortnite"], list.Select(g => g.Title));
        Assert.Equal("Counter-Strike 2 (cs2.exe)", list[0].ToString());
        Assert.Equal($"Fortnite (FortniteClient-Win64-Shipping.exe), {Loc.Instance["Bench_NotRunning"]}", list[3].ToString());
    }

    /// <summary>
    /// A game that runs as a program the scan did not name is still one row, under the scan's program (the key of its saved
    /// runs), and its starter's window is a program of its own. Roblox is in no launcher's list and known by its file.
    /// </summary>
    [Fact]
    public void AGameIsRecognizedByItsFolder()
    {
        var game = new InstalledGame("Example", "Steam", @"D:\Games\Example", @"D:\Games\Example\Example.exe");
        GameProcess vulkan = new("Example_Vulkan.exe", "Example", @"D:\Games\Example\Example_Vulkan.exe"), starter = new("ExampleLauncher.exe", "Start Example", @"D:\Games\Example\ExampleLauncher.exe");
        var running = BenchmarkViewModel.GameList([game], [vulkan, starter]);
        Assert.Equal([("Example.exe", "Example", ""), ("ExampleLauncher.exe", "Start Example", "")], running.Select(r => (r.Exe, r.Title, r.Status)));
        var onlyStarter = BenchmarkViewModel.GameList([game], [starter, new("RobloxPlayerBeta.exe", "Roblox Game Client")]);
        Assert.Equal([("RobloxPlayerBeta.exe", "Roblox"), ("ExampleLauncher.exe", "Start Example"), ("Example.exe", "Example")], onlyStarter.Select(r => (r.Exe, r.Title)));
        Assert.NotEmpty(onlyStarter[2].Status);

        // Two games with the same file name: the folder decides.
        InstalledGame first = new("Exile", "Steam", @"D:\Exile", @"D:\Exile\Exile.exe"), second = new("Exile 2", "Steam", @"D:\Exile 2", @"D:\Exile 2\Exile.exe");
        Assert.Equal("Exile 2", Assert.Single(BenchmarkViewModel.GameList([first, second], [new("Exile.exe", "x", @"D:\Exile 2\Exile.exe")])).Title);
    }

    /// <summary>A program's name: its description, else its window title (a description that repeats the exe says nothing), else the exe.</summary>
    [Theory]
    [InlineData("chrome.exe", "Google Chrome", "Inbox", "Google Chrome")]
    [InlineData("FortniteClient-Win64-Shipping.exe", "FortniteClient-Win64-Shipping", "Fortnite  ", "Fortnite")]
    [InlineData("game.exe", null, "", "game.exe")]
    [InlineData("game.exe", " ", null, "game.exe")]
    [InlineData("javaw.exe", "OpenJDK Platform binary", "Minecraft 1.21.4", "Minecraft 1.21.4")]
    [InlineData("java.exe", "OpenJDK Platform binary", "", "OpenJDK Platform binary")]
    public void WindowNameIsTheNamePeopleKnow(string exe, string? description, string? title, string expected) =>
        Assert.Equal(expected, BenchmarkViewModel.WindowName(exe, description, title));

    /// <summary>The chart has the runs and the interval of the sentence, and says the same in words; without a measurable difference no large number stands there.</summary>
    [Fact]
    public void TheComparisonHasAChartWithTheSameInWords()
    {
        var card = Card();
        card.ShowDemo();
        Assert.StartsWith("+4.", card.ChangeText);
        Assert.Equal((3, 3), (card.AveragePlot!.Before.Count, card.AveragePlot.After.Count));
        Assert.NotNull(card.LowPlot!.Difference);
        Assert.Contains("141.2, 142.6, 140.9 FPS", card.AveragePlotText);
        Assert.Contains(card.ChangeText, card.AveragePlotText);
        FrameStats[] same = [new(1000, 60, 100, 70, 14, ""), new(1000, 60, 104, 70, 14, ""), new(1000, 60, 102, 70, 14, "")];
        Assert.Equal("", BenchmarkText.Change(same, same));
        Assert.Equal("", BenchmarkText.Plot(null, "Bench_ChartLow"));
    }
}
