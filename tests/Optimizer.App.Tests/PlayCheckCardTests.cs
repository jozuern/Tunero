using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Activity;
using Optimizer.Core.Docs;
using Optimizer.Core.Measure;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>
/// The card "What limits my game", on fakes: a recorder that hands out made-up sessions, a clock that does not wait, a key and
/// tones that only note what was asked. Nothing starts PresentMon or a trace, and no process is read.
/// </summary>
// With the tests that switch the app's language: some here do too.
[Collection(nameof(ChangeGateCollection))]
public sealed class PlayCheckCardTests : IDisposable
{
    private readonly FakePageHost _host = new() { CurrentPage = Page.Performance };
    private readonly FakeDialogs _dialogs = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tunero-play-" + Guid.NewGuid().ToString("N"));

    /// <summary>What the user hears, what is said, and what happens around the recording, in order.</summary>
    private readonly List<string> _events = [];
    private readonly List<PlayRequest> _requests = [];
    private readonly List<string> _opened = [];

    /// <summary>The checks that have something to do about at the moment.</summary>
    private readonly HashSet<string> _open = [];
    private readonly FakeKey _key = new();
    private readonly AppSettings _settings = new();
    private string? _front = "game.exe", _copied;

    /// <summary>What the recorder gives back, and whether it waits for a Stop first.</summary>
    private Func<PlaySession?> _session = () => Session(300);
    private bool _untilStopped;
    private readonly TaskCompletionSource _recording = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private sealed class FakeKey : IStartKey
    {
        public int? Free = 9;
        public Action? Pressed;

        public int? Take(Action pressed)
        {
            if (Free is not null) Pressed = pressed;
            return Free;
        }

        public void Release() => Pressed = null;
    }

    /// <summary>A game at 60 FPS that the graphics card holds back, on a PC with nothing else to say.</summary>
    private static PlaySession Session(int seconds) => new("game.exe", new DateTime(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc), 0,
        new PlayFrames([.. Enumerable.Range(0, seconds / 3).Select(i => new PlayStretch(i * 3000, (i + 1) * 3000, 180, 60, FrameLimit.GraphicsCard))], [], 17),
        [.. Enumerable.Range(0, seconds + 1).Select(i => new PlayReading(i * 1000) { Processor = 40, OtherPrograms = 2, InFront = true })]);

    private BenchmarkViewModel Benchmark() => new(_host, _dialogs, new FakeToolRunner())
    {
        BenchFolder = _folder,
        ReadConditions = () => Task.FromResult(_host.Profile!),
        ListWindows = () => [new GameProcess("game.exe", "A game"), new GameProcess("other.exe", "Another game")],
        Key = _key,
        Settings = _settings,
        Say = text => _events.Add($"say: {text}"),
        PlayTones = count =>
        {
            _events.Add($"tones: {count}");
            return Task.CompletedTask;
        },
        ProgramInFront = () => _front,
        CopyText = text =>
        {
            _copied = text;
            return true;
        },
        Wait = async (time, ct) =>
        {
            if (time == BenchmarkViewModel.KeyTime) await Task.Delay(Timeout.Infinite, ct);
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
        },
    };

    /// <summary>The recorder is over before the window came to hear of the start.</summary>
    private bool _failsAtOnce;

    private PlayCheckViewModel Card(BenchmarkViewModel? benchmark = null) =>
        new(_host, _dialogs, benchmark ?? Benchmark(), () => _events.Add("pause"), () => _events.Add("go on"), _opened.Add, _open.Contains)
        {
            StopSession = () => _events.Add("session stopped"),
            Record = async (request, stop) =>
            {
                _requests.Add(request);
                var tones = Tones();
                request.Started!();
                // The countdown and the tone come first, as with the real delay.
                if (!_failsAtOnce) await SingleThread.Until(() => Tones() > tones, "the tone that marks the start");
                _recording.TrySetResult();
                if (_untilStopped)
                {
                    var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await using (stop.Register(() => stopped.TrySetResult())) await stopped.Task;
                }
                return _session();
            },
        };

    private int Tones() => _events.Count(e => e == "tones: 1");

    private static string T(string key, params object?[] args) => Loc.Instance.Format(key, args);

    [Fact]
    public void ARecordingEndsWithASavedResult() => SingleThread.Run(async () =>
    {
        var benchmark = Benchmark();
        var card = Card(benchmark);
        await benchmark.LoadAsync();
        await card.LoadAsync();
        Assert.False(card.CanToggle);
        Assert.Equal((T("Off_PickGame"), T("Off_PickGame"), T("Off_PickGameAndA")), (card.StartOff, benchmark.BeforeOff, benchmark.AfterOff));
        Assert.Equal("", card.Head);
        benchmark.SelectedProcess = "game.exe";
        Assert.True(card.CanToggle);
        Assert.Equal((null, null, T("Off_CaptureA")), (card.StartOff, benchmark.BeforeOff, benchmark.AfterOff));
        await card.ToggleCommand.ExecuteAsync(null);

        var request = Assert.Single(_requests);
        Assert.Equal(("game.exe", TimeSpan.FromMinutes(15), 10, false), (request.Program, request.Length, request.Delay, request.IsLong));
        // The page's readers close first; tones mark the recording; the end is said with the first sentences.
        Assert.Equal(["pause", $"say: {T("Bench_GoBackTones", 10)}", "tones: 1", "go on", "tones: 2"], _events.Take(5));
        Assert.Equal(6, _events.Count);
        Assert.Contains(T("Play_GraphicsCard", "100"), _events[5]);
        Assert.Equal([T("Play_GraphicsCard", "100"), T("Play_NoSpikes")], card.Rows.Select(r => r.Text));
        Assert.Equal([true, false], card.Rows.Select(r => r.IsMain));
        Assert.Contains("A game", card.Head);
        Assert.Equal("", card.Status);
        Assert.NotNull(card.Plot);
        Assert.False(card.IsRecording);

        // Nobody heard it in the game: it is said again when Tunero comes to the front, once.
        card.WindowActivated();
        card.WindowActivated();
        Assert.Equal(7, _events.Count);
        Assert.Equal(_events[5], _events[6]);

        // "Restart": the result is there again.
        var second = Card(Benchmark());
        await second.LoadAsync();
        Assert.Equal(card.Head, second.Head);
        Assert.Equal(2, second.Rows.Count);
    });

    /// <summary>With the key: one press in the game starts it, the next one ends it, and the key goes back.</summary>
    [Fact]
    public void TheKeyStartsAndEndsIt() => SingleThread.Run(async () =>
    {
        _settings.BenchmarkStart = BenchmarkViewModel.WithKey;
        _untilStopped = true;
        var benchmark = Benchmark();
        var card = Card(benchmark);
        benchmark.SelectedProcess = "game.exe";
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.True(card.IsArmed);
        Assert.Empty(_requests);
        Assert.Equal(T("Play_Armed", BenchmarkViewModel.KeyName(9)), card.Status);
        Assert.Equal(Loc.Instance["Common_Stop"], card.ButtonText);
        _key.Pressed!();
        await _recording.Task;
        Assert.True(card.IsRecording);
        // The card says so a moment after the recorder has begun.
        await Until(() => card.Status.Contains(BenchmarkViewModel.KeyName(9), StringComparison.Ordinal));
        Assert.False(benchmark.CanPickGame);
        Assert.False(benchmark.CanCaptureBefore);
        // The game is chosen: what keeps the captures off is this recording.
        var wait = T("Off_WaitRecording", T("Play_Title"));
        Assert.Equal((null, wait, wait), (card.StartOff, benchmark.BeforeOff, benchmark.AfterOff));
        _key.Pressed!();
        Assert.Equal(Loc.Instance["Play_Ending"], card.Status);
        await Until(() => !card.IsRecording);
        Assert.Equal("", card.Status);
        Assert.Null(_key.Pressed);
        Assert.False(card.IsArmed);
        Assert.Equal(2, card.Rows.Count);
        Assert.Equal(1, Assert.Single(_requests).Delay);
        Assert.True(benchmark.CanCaptureBefore);
        Assert.Null(benchmark.BeforeOff);

        // Stop, or another page, gives a key back that nobody pressed.
        await card.ToggleCommand.ExecuteAsync(null);
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Null(_key.Pressed);
        Assert.Equal(Loc.Instance["Bench_KeyStopped"], card.Status);
        await card.ToggleCommand.ExecuteAsync(null);
        card.PageShown(false);
        Assert.Null(_key.Pressed);
        _key.Free = null;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.False(card.IsArmed);
        Assert.Equal(T("Bench_KeyTaken", BenchmarkViewModel.KeyName(9), BenchmarkViewModel.KeyName(10), BenchmarkViewModel.KeyName(11)), card.Status);
    });

    /// <summary>A run of the benchmark keeps this card off, and not a missing game; the benchmark's own card says what it does.</summary>
    [Fact]
    public void ARunOfTheBenchmarkIsTheReasonToWait() => SingleThread.Run(async () =>
    {
        var benchmark = Benchmark();
        var card = Card(benchmark);
        benchmark.SelectedProcess = "game.exe";
        List<string?> heard = [];
        card.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(card.StartOff)) heard.Add(card.StartOff);
        };
        benchmark.IsCapturing = true;
        Assert.False(card.CanToggle);
        Assert.Equal((null, null), (benchmark.BeforeOff, benchmark.AfterOff));
        benchmark.IsCapturing = false;
        Assert.Equal([T("Off_WaitRecording", T("Bench_Title")), null], heard);
        await Task.CompletedTask;
    });

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; !done(); i++)
        {
            Assert.True(i < 2000, "it did not end");
            await Task.Delay(5);
        }
    }

    /// <summary>Another page does not end a recording, the end of the app does, with its trace session at once.</summary>
    [Fact]
    public void ARecordingOutlivesThePageAndNotTheApp() => SingleThread.Run(async () =>
    {
        _untilStopped = true;
        _session = () => null;
        var benchmark = Benchmark();
        var card = Card(benchmark);
        card.Close();
        Assert.Empty(_events);
        benchmark.SelectedProcess = "game.exe";
        var run = card.ToggleCommand.ExecuteAsync(null);
        await _recording.Task;
        card.PageShown(false);
        Assert.True(card.IsRecording);
        card.Close();
        Assert.Contains("session stopped", _events);
        await run;
        Assert.Equal(Loc.Instance["Play_Stopped"], card.Status);
        Assert.Empty(card.Rows);
    });

    [Fact]
    public void WhatWentWrongIsSaid() => SingleThread.Run(async () =>
    {
        var benchmark = Benchmark();
        var card = Card(benchmark);
        benchmark.SelectedProcess = "game.exe";
        _session = () => null;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Bench_NoFrames"], card.Status);
        _session = () => throw new CaptureFailedException(6);
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(T("Bench_TraceFailed", 6), card.Status);
        _session = () => throw new InvalidOperationException("no trace");
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(T("Result_Error", "no trace"), card.Status);
        Assert.False(card.IsRecording);
        Assert.Equal(3, _events.Count(e => e == "go on"));
    });

    /// <summary>A recording that fails at once: the countdown, which hears of the start only afterwards, no longer writes over the reason.</summary>
    [Fact]
    public void TheReasonOfAFastFailureStays() => SingleThread.Run(async () =>
    {
        var benchmark = Benchmark();
        var card = Card(benchmark);
        benchmark.SelectedProcess = "game.exe";
        _failsAtOnce = true;
        _session = () =>
        {
            // The window is busy until the start has been reported.
            Thread.Sleep(200);
            throw new CaptureFailedException(6);
        };
        await card.ToggleCommand.ExecuteAsync(null);
        for (var i = 0; i < 100; i++) await Task.Yield();
        Assert.Equal(T("Bench_TraceFailed", 6), card.Status);
    });

    /// <summary>Each game has its own last result; it goes only after a question.</summary>
    [Fact]
    public void EveryGameHasItsResult() => SingleThread.Run(async () =>
    {
        var benchmark = Benchmark();
        var card = Card(benchmark);
        benchmark.SelectedProcess = "game.exe";
        await card.ToggleCommand.ExecuteAsync(null);
        var head = card.Head;
        // Filling the list again is no choice.
        benchmark.SelectedProcess = null;
        Assert.Equal(head, card.Head);
        benchmark.SelectedProcess = "other.exe";
        Assert.Equal("", card.Head);
        Assert.Empty(card.Rows);
        Assert.Null(card.Plot);
        benchmark.SelectedProcess = "game.exe";
        Assert.Equal(head, card.Head);

        card.CopyCommand.Execute(null);
        Assert.Equal([T("Play_Title"), head], _copied!.Split(Environment.NewLine).Take(2));
        _dialogs.Answer = false;
        card.DeleteCommand.Execute(null);
        Assert.Equal((head, 0), (card.Head, card.Deleted));
        _dialogs.Answer = true;
        card.DeleteCommand.Execute(null);
        Assert.Equal(("", 1), (card.Head, card.Deleted));
        Assert.Null(PlayStore.Load(_folder, "game.exe"));
    });

    /// <summary>From the Games page the game is picked and the card shown; during a recording it is only shown.</summary>
    [Fact]
    public void AGameFromElsewhereIsPicked() => SingleThread.Run(async () =>
    {
        var benchmark = Benchmark();
        var card = Card(benchmark);
        await card.ChooseGameAsync("new.exe", "A new game");
        Assert.Equal(("new.exe", 1, 0), (benchmark.SelectedProcess, card.GamesChosen, benchmark.GamesChosen));
        _untilStopped = true;
        var run = card.ToggleCommand.ExecuteAsync(null);
        await _recording.Task;
        await card.ChooseGameAsync("other.exe", "Another game");
        Assert.Equal(("new.exe", 2), (benchmark.SelectedProcess, card.GamesChosen));
        await card.ToggleCommand.ExecuteAsync(null);
        await run;
        Assert.Single(_requests);
    });

    /// <summary>While it records, the live readings do not open the programs' readers again, and the end of the app ends it.</summary>
    [Fact]
    public void ThePageLeavesTheReadersToTheRecording() => SingleThread.Run(async () =>
    {
        _untilStopped = true;
        PlayCheckViewModel? card = null;
        var page = new PerformanceViewModel(_host, _dialogs, null, new FakeToolRunner()) { Benchmark = Benchmark(), PawnIoInstalled = () => false, NewPlayCheck = b => card = Card(b) };
        await page.EnsureLoadedAsync();
        Assert.Same(card, page.PlayCheck);
        page.Benchmark.SelectedProcess = "game.exe";
        var run = page.PlayCheck.ToggleCommand.ExecuteAsync(null);
        await _recording.Task;
        page.CloseSensors();
        await run;
        Assert.Contains("session stopped", _events);
    });

    /// <summary>The graph begins with the first frames, not with the delay before them.</summary>
    [Fact]
    public void TheGraphSaysWhenItBegan()
    {
        var session = Session(300) with { StartTime = -70_000 };
        var result = PlayResult.Of(session, "game.exe", null);
        Assert.Equal(session.Started.AddSeconds(70), result.PlotStarted);
        PlayStore.Save(_folder, result);
        SingleThread.Run(async () =>
        {
            var card = Card();
            await card.LoadAsync();
            Assert.Equal((DateText.Clock(session.Started.AddSeconds(70).ToLocalTime()), DateText.Clock(session.Started.AddSeconds(370).ToLocalTime())), (card.PlotStart, card.PlotEnd));
        });
    }

    // ---------------- What stands first, and what it leads to ----------------

    private static PlayLine Line(PlayFinding kind) => new(kind) { Name = "Backup", Share = 0.02, Value = 60, Total = 123, Count = 6, Of = 7 };

    /// <summary>Who has a game that stutters reads the reason first: what came together with the spikes, then what set the pace.</summary>
    [Fact]
    public void WhatCameTogetherWithTheSpikesStandsFirst()
    {
        var rows = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.GraphicsCard) { Share = 0.8 }, [Line(PlayFinding.GraphicsMemoryFull)],
            [Line(PlayFinding.Spikes), Line(PlayFinding.BusyProgram), Line(PlayFinding.BusyDrive), Line(PlayFinding.Unexplained)], [], []));
        Assert.Equal([T("Play_WithBusyProgram", "Backup"), T("Play_WithBusyDrive", "Backup")],
            rows.Take(2).Select(r => new[] { "Play_WithBusyProgram", "Play_WithBusyDrive" }.Select(k => T(k, "Backup")).First(c => r.Text.Contains(c, StringComparison.Ordinal))));
        Assert.Equal(T("Play_GraphicsCard", "80"), rows[2].Text);
        Assert.Equal([true, false, true, false, false, false], rows.Select(r => r.IsMain));
        // The program has a name: the advice says it.
        Assert.Equal(T("Play_BusyProgramDo", "Backup"), rows[0].Advice);
    }

    /// <summary>
    /// A check looked at the PC for some seconds during the scan, not at the game: when it passed, its page would say the
    /// opposite of the sentence beside the button.
    /// </summary>
    [Fact]
    public void OnlyACheckWithSomethingToDoIsOffered()
    {
        var session = Session(300);
        PlayStore.Save(_folder, PlayResult.Of(session, "game.exe", null) with { Verdict = new(new(PlayFinding.GraphicsCard) { Share = 1 }, [Line(PlayFinding.GraphicsMemoryFull)], [], [], []) });
        SingleThread.Run(async () =>
        {
            var card = Card();
            await card.LoadAsync();
            Assert.Equal([null, null], card.Rows.Select(r => r.Check));
            // A scan found the same.
            _open.Add("A.videoMemory");
            card.ResultsChanged();
            Assert.Equal([null, "A.videoMemory"], card.Rows.Select(r => r.Check));
            card.OpenCheckCommand.Execute(card.Rows[1]);
            Assert.Equal(["A.videoMemory"], _opened);
            _open.Clear();
            card.ResultsChanged();
            Assert.Equal([null, null], card.Rows.Select(r => r.Check));
        });
    }

    /// <summary>One check has one button, also when two sentences lead to it.</summary>
    [Fact]
    public void ACheckIsOfferedOnce()
    {
        var rows = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.GraphicsCard) { Share = 1 }, [Line(PlayFinding.OtherPrograms)], [Line(PlayFinding.BusyProgram)], [], []));
        Assert.Equal(["F11.backgroundCpu", null, null], rows.Select(r => r.Check));
        Assert.NotEqual("", rows[2].Advice);
    }

    /// <summary>
    /// V-Sync has no limit to raise. A frame limit below the refresh rate is what Tunero itself sets with G-SYNC: the
    /// advice does not undo it, and the check is the one that judges the limit.
    /// </summary>
    [Fact]
    public void AFrameLimitAndVSyncHaveTheirOwnAdvice()
    {
        PlayRow Pace(PlayFinding kind) => PlayCheckText.Rows(new PlayVerdict(new(kind) { Value = 141, Share = 0.9 }, [], [], [], []))[0];
        Assert.Equal((T("Play_VSyncDo"), "F1.refresh"), (Pace(PlayFinding.VSync).Advice, Pace(PlayFinding.VSync).Check));
        foreach (var kind in new[] { PlayFinding.FrameCap, PlayFinding.Steady })
            Assert.Equal((T("Play_CapDo"), "F7.nvidiaGlobal"), (Pace(kind).Advice, Pace(kind).Check));
        Assert.Contains("G-SYNC", T("Play_CapDo"), StringComparison.Ordinal);
    }

    /// <summary>The marks in the graph and the sentences after it count moments: the first sentence names both numbers.</summary>
    [Theory]
    [InlineData(23, 14, "Play_SpikesAt")]
    [InlineData(23, 1, "Play_SpikesAtOne")]
    [InlineData(14, 14, "Play_Spikes")]
    // A result an earlier version saved.
    [InlineData(23, 0, "Play_Spikes")]
    public void SpikesAndTheirMomentsAreBothNamed(int count, int moments, string key)
    {
        var row = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.GraphicsCard) { Share = 1 }, [], [new(PlayFinding.Spikes) { Count = count, Of = moments, Share = 19.2, Value = 98 }], [], []))[1];
        Assert.Equal(T(key, count, "19", "98", moments), row.Text);
    }

    /// <summary>What only looks like a limit is not called one, and a menu with its own limit is named.</summary>
    [Theory]
    [InlineData(PlayFinding.Steady, "Play_WithSteady")]
    [InlineData(PlayFinding.FrameCap, "Play_WithCap")]
    [InlineData(PlayFinding.VSync, "Play_WithVSync")]
    public void ADropAtALimitSaysWhatElseLooksLikeIt(PlayFinding kind, string clause)
    {
        var rows = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.GraphicsCard) { Share = 1 }, [], [],
            [new(PlayFinding.Drop) { Value = 30, Total = 84, Seconds = 36, With = [new(kind) { Value = 30 }] }, new(PlayFinding.Drop) { Value = 30, Total = 84, Seconds = 36, With = [Line(PlayFinding.MemoryFull)] }], []));
        Assert.Contains(T(clause, "30"), rows[1].Text, StringComparison.Ordinal);
        Assert.Equal([T("Play_DropCapDo"), ""], rows.Skip(1).Select(r => r.Advice));
    }

    // ---------------- Words ----------------

    /// <summary>
    /// A frame limit Tunero cannot know (one in the game or of another program) also leaves the graphics card time to spare:
    /// both cards say so, and nobody is sent to the memory profile for it.
    /// </summary>
    [Theory]
    [InlineData("en", "or a frame limit Tunero does not know")]
    [InlineData("de", "oder ein FPS-Limit, das Tunero nicht kennt")]
    public void AnUnknownFrameLimitIsNamed(string language, string limit)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try
        {
            Assert.Contains(limit, Loc.Instance["Bench_LimitNotGpu"], StringComparison.Ordinal);
            var row = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.NotGraphicsCard) { Share = 0.9 }, [], [], [], []))[0];
            Assert.Contains(limit, row.Advice, StringComparison.Ordinal);
            Assert.Null(row.Check);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>Two limits with their frame rates, and what is left of them without one.</summary>
    [Fact]
    public void EachLimitHasItsFrameRate()
    {
        PlayLine Cap(double fps, double share) => new(PlayFinding.FrameCap) { Value = fps, Share = share };
        var text = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.Changing) { With = [Cap(141, 0.4), Cap(60, 0.25), Cap(0, 0.1)] }, [], [], [], []))[0].Text;
        Assert.Contains(string.Join(", ", T("Play_PartFrameCapAt", "141", "40"), T("Play_PartFrameCapAt", "60", "25"), T("Play_PartFrameCap", "10")), text, StringComparison.Ordinal);
    }

    /// <summary>Every finding has a sentence in both languages, with all its numbers in, and every check it names exists.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryFindingHasItsWords(string language)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try
        {
            PlayLine Line(PlayFinding kind, int count = 4) => new(kind)
            {
                Name = "Backup", Share = 0.42, Value = 77, Total = 123, Count = count, Of = 9, Seconds = 45, At = new DateTime(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc), With = [],
            };
            PlayFinding[] together = [PlayFinding.BusyProgram, PlayFinding.BusyDrive, PlayFinding.ProcessorFull, PlayFinding.ProcessorHeld, PlayFinding.GraphicsHeat, PlayFinding.GraphicsHeld,
                PlayFinding.GraphicsMemoryFull, PlayFinding.MemoryFull];
            PlayFinding[] parts = [PlayFinding.GraphicsCard, PlayFinding.FrameCap, PlayFinding.NotGraphicsCard, PlayFinding.Unclear];
            var texts = new List<string>();
            foreach (var kind in Enum.GetValues<PlayFinding>().Where(k => k is not (PlayFinding.BusyProgram or PlayFinding.BusyDrive or PlayFinding.Unclear)))
                foreach (var count in new[] { 1, 4, 9 })
                {
                    var line = Line(kind, count) with { With = kind == PlayFinding.Changing ? [.. parts.Select(p => Line(p))] : kind == PlayFinding.Drop ? [.. together.Append(PlayFinding.VSync).Select(p => Line(p))] : [] };
                    var rows = PlayCheckText.Rows(new PlayVerdict(line, [], [], [], [line]));
                    texts.AddRange(PlayCheckText.Notes(new PlayVerdict(line, [], [], [], [line])));
                    texts.Add(Assert.Single(rows).ToString());
                }
            texts.Add(PlayCheckText.Rows(new PlayVerdict(Line(PlayFinding.NotGraphicsCard), [], [], [Line(PlayFinding.Drop)], []))[1].ToString());
            foreach (var share in new[] { 0, 0.03 })
                texts.AddRange(PlayCheckText.Rows(new PlayVerdict(Line(PlayFinding.GraphicsCard), [], [.. together.Select(k => Line(k) with { Share = share })], [], [])).Select(r => r.ToString()));
            Assert.All(texts, text =>
            {
                Assert.DoesNotContain("Play_", text, StringComparison.Ordinal);
                Assert.DoesNotContain("{", text, StringComparison.Ordinal);
                Assert.True(text.Length > 15, text);
            });
            Assert.Contains(texts, t => t.Contains("Backup", StringComparison.Ordinal));
            foreach (var check in Enum.GetValues<PlayFinding>().Select(PlayCheckText.Check).OfType<string>().Distinct())
                Assert.NotNull(DocStore.GetOrEnglish(check, language));
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>The same advice stands once, at the first sentence it belongs to.</summary>
    [Fact]
    public void AdviceIsNotRepeated()
    {
        PlayLine Heat(int count) => new(PlayFinding.GraphicsHeat) { Share = 0.2, Value = 88, Count = count, Of = 5 };
        var rows = PlayCheckText.Rows(new PlayVerdict(new(PlayFinding.GraphicsCard) { Share = 1 }, [Heat(0)], [Heat(5)], [], []));
        Assert.Equal([true, true, false], rows.Select(r => r.Advice.Length > 0));
        Assert.Equal(["F23.throttling", null, null], rows.Select(r => r.Check));
    }

    [Theory]
    [InlineData(45, "Play_Seconds", "45")]
    [InlineData(300, "Play_Minutes", "5")]
    [InlineData(3600, "Play_Hours", "1")]
    [InlineData(10800, "Play_Hours", "3")]
    public void LengthsReadAsSomebodyWouldSayThem(double seconds, string key, string number) => Assert.Equal(T(key, number), PlayCheckText.Length(seconds));
}
