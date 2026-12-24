using System.Diagnostics;
using System.Globalization;
using Optimizer.Core.Actions;
using Optimizer.Core.Activity;
using Optimizer.Core.Measure;
using Optimizer.Core.Tools;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>The recording of a play check with made-up frames, readings, clocks and a PresentMon that never starts.</summary>
public sealed class PlayRecorderTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _folder = TestFolders.Create("playcheck");

    public void Dispose() => TestFolders.Delete(_folder);

    // ---------------- One time line ----------------

    /// <summary>A clock that only the fakes move. The readings and the frames run on two threads, so it is locked.</summary>
    private sealed class FakeTime
    {
        private readonly Lock _gate = new();
        private double _now = 1_000_000;
        public double Now { get { lock (_gate) return _now; } }
        public void Add(double ms) { lock (_gate) _now += ms; }
    }

    private static FrameCapture Frames(double from, double seconds, double ms = 10) =>
        new([.. Enumerable.Range(1, (int)(seconds * 1000 / ms)).Select(i => new FrameSample(ms) { Time = from + i * ms })], null);

    private sealed class FakeFrames(Func<FramePart, RecordedFrames?> record) : IFrameSource
    {
        public List<FramePart> Parts { get; } = [];

        public Task<RecordedFrames?> RecordAsync(FramePart part, CancellationToken stop)
        {
            Parts.Add(part);
            part.Started?.Invoke();
            return Task.FromResult(record(part));
        }
    }

    private sealed class FakeReader(Func<double, PlayReading> read) : IPlayReader
    {
        public int Reads { get; private set; }
        public int Disposed { get; private set; }

        public PlayReading Read(double time)
        {
            Reads++;
            return read(time);
        }

        public void Dispose() => Disposed++;
    }

    private static Func<TimeSpan, CancellationToken, Task> UntilOver => (_, over) => Task.Delay(Timeout.Infinite, over);

    [Fact]
    public async Task AShortRecordingIsOnePart()
    {
        var time = new FakeTime();
        var frames = new FakeFrames(part =>
        {
            time.Add((part.Delay + part.Length.TotalSeconds) * 1000);
            return new RecordedFrames(Frames(1_005_000, 300), Lost: true);
        });
        var reader = new FakeReader(t => new PlayReading(t));
        var started = 0;
        var session = await new PlayRecorder(frames, () => reader) { Clock = () => time.Now, Wait = UntilOver, Now = () => new DateTime(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc) }
            .RecordAsync(new PlayRequest("game.exe", TimeSpan.FromMinutes(5), 5) { Started = () => started++ }, CancellationToken.None);
        var part = Assert.Single(frames.Parts);
        Assert.Equal(("game.exe", TimeSpan.FromMinutes(5), 5, 1), (part.Program, part.Length, part.Delay, started));
        Assert.Equal((100, true, 10.0), (session!.Frames.Stretches.Count, session.Frames.Lost, session.Frames.LongestMs));
        Assert.All(session.Frames.Stretches, s => Assert.Equal(100, s.Fps, 0.001));
        Assert.Equal(1_000_000, session.StartTime);
        Assert.Equal(1, reader.Disposed);
    }

    /// <summary>Hours are recorded in parts of a quarter of an hour, with one delay and one start, and end with the time asked for.</summary>
    [Fact]
    public async Task ALongRecordingIsMadeOfParts()
    {
        var time = new FakeTime();
        var frames = new FakeFrames(part =>
        {
            var from = time.Now + part.Delay * 1000;
            // PresentMon needs a moment to start and to end: the parts get no longer for it.
            time.Add((part.Delay + part.Length.TotalSeconds) * 1000 + 2000);
            return new RecordedFrames(Frames(from, part.Length.TotalSeconds, 100));
        });
        var started = 0;
        var session = await new PlayRecorder(frames, () => new FakeReader(t => new PlayReading(t))) { Clock = () => time.Now, Wait = UntilOver }
            .RecordAsync(new PlayRequest("game.exe", TimeSpan.FromHours(1), 5) { Started = () => started++ }, CancellationToken.None);
        Assert.Equal([15.0, 15, 15, 14.9], frames.Parts.Select(p => p.Length.TotalMinutes));
        Assert.Equal([5, 0, 0, 0], frames.Parts.Select(p => p.Delay));
        Assert.Equal(1, started);
        Assert.InRange(session!.Frames.Stretches.Count, 358, 362); // ten seconds each
    }

    [Fact]
    public async Task ItEndsWithTheGameAndGoesOnAfterAFullFile()
    {
        var time = new FakeTime();
        var count = 0;
        // The first part ends early because its file is full, the second because the game was closed.
        var frames = new FakeFrames(part =>
        {
            time.Add(100_000);
            return new RecordedFrames(Frames(time.Now - 100_000, 100), Full: ++count == 1);
        });
        var recorder = new PlayRecorder(frames, () => new FakeReader(t => new PlayReading(t))) { Clock = () => time.Now, Wait = UntilOver };
        var session = await recorder.RecordAsync(new PlayRequest("game.exe", TimeSpan.FromHours(3), 0), CancellationToken.None);
        Assert.Equal(2, frames.Parts.Count);
        Assert.Equal(20, session!.Frames.Stretches.Count);

        Assert.Null(await new PlayRecorder(new FakeFrames(_ => null), () => new FakeReader(t => new PlayReading(t))) { Wait = UntilOver }
            .RecordAsync(new PlayRequest("game.exe", TimeSpan.FromMinutes(5), 0), CancellationToken.None));
    }

    /// <summary>A failure of the first part is the answer; one after an hour keeps the hour.</summary>
    [Fact]
    public async Task AFailureLaterKeepsWhatThereIs()
    {
        var time = new FakeTime();
        var parts = 0;
        IFrameSource Failing(int at) => new FakeFrames(part =>
        {
            if (++parts == at) throw new CaptureFailedException(6);
            time.Add(part.Length.TotalMilliseconds);
            return new RecordedFrames(Frames(time.Now - part.Length.TotalMilliseconds, part.Length.TotalSeconds, 100));
        });
        PlayRecorder Recorder(int at) => new(Failing(at), () => new FakeReader(t => new PlayReading(t))) { Clock = () => time.Now, Wait = UntilOver };
        var request = new PlayRequest("game.exe", TimeSpan.FromHours(1), 0);
        Assert.Equal(180, (await Recorder(3).RecordAsync(request, CancellationToken.None))!.Frames.Stretches.Count);
        parts = 0;
        await Assert.ThrowsAsync<CaptureFailedException>(() => Recorder(1).RecordAsync(request, CancellationToken.None));
    }

    // ---------------- What the readings may cost ----------------

    /// <summary>
    /// The pause follows from how long a reading took: 5 ms leave the second as it is, 100 ms make it five seconds, so the
    /// readings never take more than a fiftieth of one thread. They run below the game's priority.
    /// </summary>
    [Theory]
    [InlineData(5, 5, 1000)]
    [InlineData(5, 100, 5000)]
    [InlineData(60, 5, 5000)]
    [InlineData(60, 400, 20000)]
    public async Task AReadingThatTakesLongMakesTheOthersRarer(int minutes, double costMs, double pauseMs)
    {
        var time = new FakeTime();
        var priorities = new List<ThreadPriority>();
        var reader = new FakeReader(t =>
        {
            priorities.Add(Thread.CurrentThread.Priority);
            time.Add(costMs);
            return new PlayReading(t);
        });
        var pauses = new List<double>();
        var enough = new TaskCompletionSource();
        var frames = new WaitingFrames(enough.Task, new RecordedFrames(Frames(1_000_000, 60)));
        var session = await new PlayRecorder(frames, () => reader)
        {
            Clock = () => time.Now,
            Wait = async (pause, over) =>
            {
                pauses.Add(pause.TotalMilliseconds);
                time.Add(pause.TotalMilliseconds);
                if (pauses.Count < 4) return;
                enough.TrySetResult();
                await Task.Delay(Timeout.Infinite, over);
            },
        }.RecordAsync(new PlayRequest("game.exe", TimeSpan.FromMinutes(minutes), 0), CancellationToken.None);
        Assert.All(pauses, p => Assert.Equal(pauseMs, p, 0.001));
        Assert.All(priorities, p => Assert.Equal(ThreadPriority.BelowNormal, p));
        // The first reading only gives the counters their start.
        Assert.Equal((4, 3), (reader.Reads, session!.Readings.Count));
    }

    private sealed class WaitingFrames(Task until, RecordedFrames result) : IFrameSource
    {
        public async Task<RecordedFrames?> RecordAsync(FramePart part, CancellationToken stop)
        {
            await until.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
            return result;
        }
    }

    [Fact]
    public async Task ReadersThatFailDoNotEndTheRecording()
    {
        var gaveUp = new TaskCompletionSource();
        var reader = new FakeReader(_ => throw new InvalidOperationException("no counters"));
        var recorder = new PlayRecorder(new WaitingFrames(gaveUp.Task, new RecordedFrames(Frames(0, 60))), () => reader)
        {
            Wait = (_, _) =>
            {
                if (reader.Reads == 5) gaveUp.TrySetResult();
                return Task.CompletedTask;
            },
        };
        var session = await recorder.RecordAsync(new PlayRequest("game.exe", TimeSpan.FromMinutes(1), 0), CancellationToken.None);
        Assert.Equal((5, 1, 0, 20), (reader.Reads, reader.Disposed, session!.Readings.Count, session.Frames.Stretches.Count));

        session = await new PlayRecorder(new FakeFrames(_ => new RecordedFrames(Frames(0, 60))), () => throw new InvalidOperationException("no counters"))
            .RecordAsync(new PlayRequest("game.exe", TimeSpan.FromMinutes(1), 0), CancellationToken.None);
        Assert.Empty(session!.Readings);
    }

    // ---------------- The frames in a few numbers ----------------

    [Fact]
    public void FramesBecomeStretchesAndSpikes()
    {
        var samples = Enumerable.Range(1, 900).Select(i => new FrameSample(10) { Time = 50_000 + i * 10.0, GpuBusy = i <= 600 ? 9.9 : 4 }).ToList();
        // One frame of 60 ms: everything after it comes 50 ms later.
        for (var i = 449; i < samples.Count; i++) samples[i] = samples[i] with { Time = samples[i].Time + 50 };
        samples[449] = samples[449] with { BetweenPresents = 60 };
        var frames = PlayFrames.Of(new FrameCapture(samples, null), KnownLimits.None, TimeSpan.FromSeconds(3), lost: true);
        Assert.Equal((4, 900, true), (frames.Stretches.Count, frames.Stretches.Sum(s => s.Frames), frames.Lost));
        Assert.Equal((FrameLimit.GraphicsCard, FrameLimit.Steady), (frames.Stretches[0].Limit, frames.Stretches[2].Limit));
        Assert.Equal((100, 60), (Math.Round(frames.Stretches[0].Fps), frames.LongestMs));
        var spike = Assert.Single(frames.Spikes);
        Assert.Equal((54_550, 60, 10, 54_520), (spike.Time, spike.Ms, spike.Usual, spike.Middle));
        // Without a clock the frames belong to no reading.
        Assert.Empty(PlayFrames.Of(new FrameCapture([.. samples.Select(s => s with { Time = null })], null), KnownLimits.None, TimeSpan.FromSeconds(3)).Stretches);
    }

    // ---------------- PresentMon ----------------

    /// <summary>A PresentMon that writes its rows and ends when its trace session is gone, as the real one does, or never.</summary>
    private sealed class RecordingTool(int rows, bool endsWithSession, long padding = 0) : IProcessRunner
    {
        private readonly TaskCompletionSource<int> _over = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Running { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> Arguments { get; } = [];
        public int Stops { get; private set; }

        public void StopSession()
        {
            Stops++;
            if (endsWithSession) _over.TrySetResult(0);
        }

        public (int ExitCode, string Output) Run(string file, string arguments, TimeSpan? timeout = null) => throw new NotSupportedException();

        public async Task<int> RunAsync(string file, string arguments, TimeSpan? timeout, CancellationToken ct, IProgress<string>? lines, RunOptions? options = null)
        {
            Arguments.Add(arguments);
            if (arguments.EndsWith("--terminate_existing_session", StringComparison.Ordinal)) return 0;
            options?.Started?.Invoke();
            var step = Stopwatch.Frequency / 100;
            var csv = arguments.Split("--output_file \"")[1].Split('"')[0];
            await File.WriteAllLinesAsync(csv, ["Application,ProcessID,PresentMode,TimeInQPC,MsBetweenPresents",
                .. Enumerable.Range(1, rows).Select(i => string.Create(CultureInfo.InvariantCulture, $"game.exe,1,Hardware: Independent Flip,{i * step},10"))], CancellationToken.None);
            if (padding > 0) await File.AppendAllTextAsync(csv, new string(' ', (int)padding), CancellationToken.None);
            Running.TrySetResult();
            return await _over.Task.WaitAsync(ct);
        }
    }

    private Task<RecordedFrames?> Record(RecordingTool tool, FramePart part, CancellationToken stop) =>
        PresentMon.RecordAsync(tool, PresentMon.Extract(Path.Combine(_folder, "tools")), part, Path.Combine(_folder, "captures"), tool.StopSession, stop);

    /// <summary>Stop ends the trace session and not the program, which then writes its file to the end: what was recorded stays.</summary>
    [Fact]
    public async Task AStoppedRecordingKeepsItsFrames()
    {
        var captures = Directory.CreateDirectory(Path.Combine(_folder, "captures")).FullName;
        // Left behind by a Tunero that was ended during a recording; the saved results beside it stay.
        File.WriteAllText(Path.Combine(captures, "capture-20261224-180000-old.csv"), "x");
        File.WriteAllText(Path.Combine(captures, "play-old.exe.json"), "x");
        var tool = new RecordingTool(500, endsWithSession: true);
        using var stop = new CancellationTokenSource();
        var recording = Record(tool, new FramePart("game.exe", TimeSpan.FromMinutes(5), 10), stop.Token);
        await tool.Running.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await stop.CancelAsync();
        var recorded = await recording.WaitAsync(TimeSpan.FromSeconds(30));
        // The first second is the start of the trace.
        Assert.Equal((400, false, false), (recorded!.Capture.Frames.Count, recorded.Lost, recorded.Full));
        Assert.Equal(5000, recorded.Capture.Frames[^1].Time!.Value, 0.5);
        Assert.Equal(1, tool.Stops);
        Assert.Equal(["play-old.exe.json"], Directory.GetFiles(captures).Select(Path.GetFileName));
        var arguments = Assert.Single(tool.Arguments);
        Assert.Contains("--session_name \"Tunero PresentMon\"", arguments);
        Assert.Contains(" --delay 10 --timed 301 --terminate_after_timed ", arguments);
        Assert.EndsWith(" --qpc_time --no_track_input --terminate_on_proc_exit", arguments);
    }

    /// <summary>The size of the file ends a part too: the disk never fills up.</summary>
    [Fact]
    public async Task AFullFileEndsThePart()
    {
        var tool = new RecordingTool(500, endsWithSession: true, padding: 4000);
        var recorded = await Record(tool, new FramePart("game.exe", TimeSpan.FromMinutes(5), 0) { MaxBytes = 4000, SizeGlance = TimeSpan.FromMilliseconds(20) }, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((400, true, 1), (recorded!.Capture.Frames.Count, recorded.Full, tool.Stops));
    }

    // ---------------- The readings ----------------

    private static ProgramActivity Program(string image, double now, int pid = 10) =>
        new(new ProgramIdentity(new ProgramKey(image), image, null, image, []), [new ProcessRef(pid, 1)], now, 0, 0, now, 0, null, false);

    [Fact]
    public void AReadingKeepsTheOtherProgramsThatDidSomething()
    {
        DeviceKey processor = new(DeviceKind.Processor, 0), drive = new(DeviceKind.Drive, 0), card = new(DeviceKind.Gpu, 7), other = new(DeviceKind.Gpu, 8), memory = new(DeviceKind.Memory, 0);
        DeviceActivity Device(DeviceKey key, params ProgramActivity[] programs) => new(key, programs, 0, 0);
        var use = new ActivityResult(new[]
        {
            Device(processor, Program("Game.exe", 40, 1), Program("a.exe", 5, 2), Program("b.exe", 0.2, 3), Program("Tunero.exe", 1, 99), Program("PresentMon-2.6.0-x64.exe", 2, 4)),
            Device(drive, Program("Game.exe", 5e6, 1), Program("a.exe", 100, 2), Program("c.exe", 1e6, 5)),
            Device(card, Program("Game.exe", 90, 1)), Device(other, Program("Game.exe", 2, 1), Program("dwm.exe", 5, 6)), Device(memory, Program("a.exe", 1e9, 2)),
        }.ToDictionary(d => d.Device), true, null);
        var (trimmed, all, others) = PlayReader.Trim(use, "game.exe", ownPid: 99);
        Assert.Equal((48.2, 5.2), (Math.Round(all, 3), Math.Round(others, 3)));
        Assert.Equal([processor, drive], trimmed.Devices.Keys);
        Assert.Equal(["a.exe"], trimmed.Devices[processor].Programs.Select(p => p.Program.Name));
        Assert.Equal(["c.exe"], trimmed.Devices[drive].Programs.Select(p => p.Program.Name));
        GpuAdapter[] adapters = [new(8, "Processor graphics"), new(7, "Card") { DedicatedMemory = 8 }];
        Assert.Equal("Card", PlayReader.CardOf(use, "game.exe", adapters)!.Name);
        Assert.Null(PlayReader.CardOf(use, "other.exe", adapters));
    }

    [Theory]
    [InlineData("luid_0x00000000_0x0000C2F5_phys_0", 0xC2F5L)]
    [InlineData("luid_0x00000001_0x00000002_phys_1", 0x1_0000_0002L)]
    public void GraphicsMemoryIsReadPerAdapter(string instance, long luid) => Assert.Equal(new GpuMemoryUse(luid, 5), GpuMemoryUse.Parse(instance, 5));

    [Fact]
    public void AnotherInstanceNameIsNoAdapter() => Assert.Null(GpuMemoryUse.Parse("pid_4_luid_0x00000000_0x0000C2F5_phys_0", 5));

    /// <summary>
    /// Read-only: what one reading costs on this PC. Without the drive trace, which needs administrator rights and which no test starts.
    /// </summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public async Task AReadingOnThisPcIsCheap()
    {
        var names = new ProgramNames(ProcessSnapshotReader.ImagePath, path => FileVersionInfo.GetVersionInfo(path).FileDescription, ServiceHosts.Read, s => string.Join(", ", s));
        using var reader = PlayReader.Open("explorer.exe", names, drivePrograms: false, () => null);
        reader.Read(PlayClock.Now);
        var (wall, cpu) = (new List<double>(), new List<double>());
        PlayReading? last = null;
        using var own = Process.GetCurrentProcess();
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(1000);
            own.Refresh();
            var (before, began) = (own.TotalProcessorTime, PlayClock.Now);
            last = reader.Read(began);
            wall.Add(PlayClock.Now - began);
            own.Refresh();
            cpu.Add((own.TotalProcessorTime - before).TotalMilliseconds);
        }
        output.WriteLine($"one reading: {string.Join(", ", wall.Select(w => w.ToString("0.0", CultureInfo.InvariantCulture)))} ms; processor time {string.Join(", ", cpu)} ms");
        output.WriteLine($"{last}");
        Assert.InRange(last!.Processor!.Value, 0, 100);
        Assert.InRange(wall.Order().ElementAt(3), 0, 500);
    }

    // ---------------- The saved result ----------------

    [Fact]
    public void AResultIsKeptPerGame()
    {
        var folder = Path.Combine(_folder, "captures");
        Assert.Null(PlayStore.Load(folder, "game.exe"));
        Assert.True(PlayStore.Delete(folder, "game.exe"));
        var verdict = new PlayVerdict(new(PlayFinding.TooShort) { Seconds = 12 }, [], [new(PlayFinding.BusyProgram) { Name = "sync.exe", Count = 3, Of = 4, Share = 0.01 }],
            [new(PlayFinding.Drop) { At = new DateTime(2026, 12, 25, 18, 3, 0, DateTimeKind.Utc), Seconds = 20, With = [new(PlayFinding.Steady) { Value = 30 }] }], []) { Seconds = 12, AverageFps = 99.5, SpikeCount = 7 };
        var result = new PlayResult("Game.exe", new DateTime(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc), verdict, new PlayPlot([10, double.NaN, 12], [new PlayMark(0, 55)], 60, 9)) { Title = "A game" };
        PlayStore.Save(folder, result);
        Assert.Equal("play-game.exe.json", Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
        var back = PlayStore.Load(folder, "GAME.exe")!;
        Assert.Equal((result.Game, result.Started, result.Title, 12, 99.5, 7), (back.Game, back.Started, back.Title, back.Verdict.Seconds, back.Verdict.AverageFps, back.Verdict.SpikeCount));
        Assert.Equal(DateTimeKind.Utc, back.Started.Kind);
        Assert.Equal(PlayFinding.TooShort, back.Verdict.Pace.Kind);
        Assert.Equal(verdict.Spikes[0] with { With = [] }, back.Verdict.Spikes[0] with { With = [] });
        Assert.Equal((PlayFinding.Steady, 30, 20), (back.Verdict.Drops[0].With[0].Kind, back.Verdict.Drops[0].With[0].Value, back.Verdict.Drops[0].Seconds));
        Assert.Equal(result.Plot!.Values, back.Plot!.Values);
        Assert.Equal(result.Plot.Marks, back.Plot.Marks);
        Assert.True(PlayStore.Delete(folder, "game.exe"));
        Assert.Null(PlayStore.Load(folder, "game.exe"));

        // The first look after a start of the app: the newest one that can be read, whatever its game.
        Assert.Null(PlayStore.Latest(folder));
        Assert.Null(PlayStore.Latest(Path.Combine(folder, "none")));
        foreach (var (game, day) in new[] { ("old.exe", 1), ("new.exe", 3), ("other.exe", 2) })
        {
            PlayStore.Save(folder, result with { Game = game });
            File.SetLastWriteTimeUtc(Path.Combine(folder, $"play-{game}.json"), new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc));
        }
        File.WriteAllText(Path.Combine(folder, "play-damaged.exe.json"), "{");
        Assert.Equal("new.exe", PlayStore.Latest(folder)!.Game);
        foreach (var file in Directory.GetFiles(folder)) File.Delete(file);

        // A name that is no plain file name gets no file.
        PlayStore.Save(folder, result with { Game = @"..\..\x.exe" });
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("{\"Format\":1,\"Game\":\"game.exe\",\"Verdict\":{\"Pace\":{\"Kind\":\"FromTheFuture\"}}}")]
    [InlineData("{\"Format\":1,\"Game\":\"game.exe\",\"Verdict\":{\"Pace\":{\"Kind\":\"Steady\"}}}")]
    [InlineData("{\"Format\":1,\"Game\":\"other.exe\",\"Verdict\":{\"Pace\":{},\"Strain\":[],\"Spikes\":[],\"Drops\":[],\"Notes\":[]}}")]
    public void ADamagedResultIsNone(string text)
    {
        File.WriteAllText(Path.Combine(_folder, "play-game.exe.json"), text);
        Assert.Null(PlayStore.Load(_folder, "game.exe"));
    }
}
