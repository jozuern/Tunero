using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The window's scan and plan state without the window: one scan at a time, the background CPU sample, the profile
/// after a scan, ignored results and recommendations, and the changes no longer in place. The system is a fake source with
/// canned results (<see cref="FakeScanSource"/>), settings are saved through a counter, and every test runs on one
/// thread with a synchronization context, as the window does (<see cref="SingleThread"/>).
/// </summary>
public sealed class ScanStateTests
{
    private static readonly DateTime Now = new(2026, 10, 20, 8, 0, 0);

    // The Windows version the fake reports is already seen: saving it does not count.
    private readonly AppSettings _settings = new() { Profile = "gaming", LastSeenWindowsVersion = "26300.1000" };
    private readonly FakeScanSource _source = new();
    private readonly List<ScanUpdate> _updates = [];
    private readonly HashSet<int> _updateThreads = [];
    private int _saves;
    private bool _changeBusy;

    private ScanState State()
    {
        var state = new ScanState(CatalogData.Current, _settings, () => _saves++, _source, () => _changeBusy, () => Now);
        state.Updated += update =>
        {
            _updates.Add(update);
            _updateThreads.Add(Environment.CurrentManagedThreadId);
        };
        return state;
    }

    private static Finding LowDiskSpace => new()
    {
        Id = "F17.lowDiskSpace", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2,
    };

    private static IEnumerable<string> PlanIds(ScanState state) => state.Plan.Items.Concat(state.Plan.Excluded).Select(i => i.Tweak.Id);

    // The scan loop.

    [Fact]
    public void ASecondScanWhileOneRunsJoinsIt() => SingleThread.Run(async () =>
    {
        var state = State();
        var gate = _source.Hold(1);
        var first = state.ScanAsync();
        await _source.Started(1);
        Assert.Same(first, state.ScanAsync());
        Assert.Same(first, state.ScanAsync(reuseSlowParts: true));
        Assert.Same(first, state.ScanInProgress);
        gate.SetResult();
        await first;
    });

    [Fact]
    public void RequestsDuringARunGiveExactlyOneMoreScan() => SingleThread.Run(async () =>
    {
        var state = State();
        var gate = _source.Hold(1);
        var scan = state.ScanAsync();
        await _source.Started(1);
        _ = state.ScanAsync();
        _ = state.ScanAsync();
        _ = state.ScanAsync();
        gate.SetResult();
        await scan;
        Assert.Equal(2, _source.Runs);
        Assert.Equal(1, _source.MaxRunning);
        Assert.Equal([ScanUpdate.Started, ScanUpdate.StatesRead, ScanUpdate.Scanned, ScanUpdate.Ended,
            ScanUpdate.Started, ScanUpdate.StatesRead, ScanUpdate.Scanned, ScanUpdate.Ended], _updates);
    });

    [Fact]
    public void ARequestDuringTheFollowUpGivesAThird() => SingleThread.Run(async () =>
    {
        var state = State();
        var gate1 = _source.Hold(1);
        var gate2 = _source.Hold(2);
        var scan = state.ScanAsync();
        await _source.Started(1);
        _ = state.ScanAsync();
        gate1.SetResult();
        await _source.Started(2);
        Assert.Same(scan, state.ScanAsync());
        gate2.SetResult();
        await scan;
        Assert.Equal(3, _source.Runs);
        Assert.Equal(1, _source.MaxRunning);
    });

    [Fact]
    public void TheNewestResultWins() => SingleThread.Run(async () =>
    {
        var state = State();
        var gate = _source.Hold(1);
        var scan = state.ScanAsync();
        await _source.Started(1);
        _ = state.ScanAsync();
        gate.SetResult();
        await scan;
        Assert.Same(_source.Profiles[2], state.Profile);
        Assert.Equal(2, _updates.Count(u => u == ScanUpdate.Scanned));
    });

    [Fact]
    public void IsScanningCoversTheScan() => SingleThread.Run(async () =>
    {
        var state = State();
        bool? scanningAtStart = null, scanningAtResult = null, scanningAtEnd = null;
        state.Updated += update =>
        {
            if (update == ScanUpdate.Started) scanningAtStart = state.IsScanning;
            if (update == ScanUpdate.Scanned) scanningAtResult = state.IsScanning;
            if (update == ScanUpdate.Ended) scanningAtEnd = state.IsScanning;
        };
        var gate = _source.Hold(1);
        var scan = state.ScanAsync();
        await _source.Started(1);
        Assert.True(state.IsScanning);
        Assert.False(state.ScanInProgress.IsCompleted);
        gate.SetResult();
        await scan;
        Assert.False(state.IsScanning);
        Assert.True(state.ScanInProgress.IsCompleted);
        Assert.Equal((true, true, false), (scanningAtStart, scanningAtResult, scanningAtEnd));
    });

    /// <summary>The window's dispatcher owns the state: every update and every continuation comes back to its thread.</summary>
    [Fact]
    public void UpdatesComeOnTheCallersThread() => SingleThread.Run(async () =>
    {
        var thread = Environment.CurrentManagedThreadId;
        var sample = new TaskCompletionSource<IReadOnlyList<ProcessCpu>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.Sample = run => run == 1 ? sample.Task : null;
        var probes = new List<int>();
        var state = State();
        state.Probed += _ => probes.Add(Environment.CurrentManagedThreadId);
        await state.ScanAsync();
        Assert.Equal(thread, Environment.CurrentManagedThreadId);
        _ = Task.Run(() => sample.SetResult([]));
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.FindingsChanged), "the sample");
        Assert.Equal([thread], _updateThreads);
        Assert.Equal([thread], probes.Distinct());
    });

    [Fact]
    public void TheWindowsRefreshAfterAScanIsPartOfIt() => SingleThread.Run(async () =>
    {
        var state = State();
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshes = 0;
        state.AfterScan = () =>
        {
            refreshes++;
            Assert.Equal(ScanUpdate.Ended, _updates[^1]);
            return refreshed.Task;
        };
        var scan = state.ScanAsync();
        await SingleThread.Until(() => refreshes == 1, "the refresh");
        Assert.False(scan.IsCompleted);
        refreshed.SetResult();
        await scan;
    });

    [Fact]
    public void AChangeRescanReusesTheSlowPartsOnce() => SingleThread.Run(async () =>
    {
        var state = State();
        await state.ScanAsync();
        var first = state.Profile;
        await state.ScanAsync(reuseSlowParts: true);
        await state.ScanAsync();
        Assert.Null(_source.RunArgs[0].Previous);
        Assert.Same(first, _source.RunArgs[1].Previous);
        Assert.Null(_source.RunArgs[2].Previous);
    });

    [Fact]
    public void AReuseRequestDuringAFullScanReachesTheFollowUp() => SingleThread.Run(async () =>
    {
        var state = State();
        await state.ScanAsync();
        var gate = _source.Hold(2);
        var scan = state.ScanAsync();
        await _source.Started(2);
        _ = state.ScanAsync(reuseSlowParts: true);
        gate.SetResult();
        await scan;
        Assert.Null(_source.RunArgs[1].Previous);
        Assert.Same(_source.Profiles[2], _source.RunArgs[2].Previous);
    });

    /// <summary>"Scan again" asked for while the rescan after a change waits its turn: the scan that follows reads everything.</summary>
    [Fact]
    public void AFullScanAskedForToWinsOverAQuickOne() => SingleThread.Run(async () =>
    {
        var state = State();
        await state.ScanAsync();
        var gate = _source.Hold(2);
        var scan = state.ScanAsync(reuseSlowParts: true);
        await _source.Started(2);
        Assert.True(state.IsRefresh);
        _ = state.ScanAsync();
        _ = state.ScanAsync(reuseSlowParts: true);
        gate.SetResult();
        await scan;
        Assert.Equal(3, _source.Runs);
        Assert.Null(_source.RunArgs[2].Previous);
        Assert.False(state.IsRefresh);
    });

    /// <summary>What a change made out of date is handed to the next scan once, and again when that scan failed.</summary>
    [Fact]
    public void StalePartsAreReadByTheNextScan() => SingleThread.Run(async () =>
    {
        _source.Fails = run => run == 2;
        var state = State();
        await state.ScanAsync();
        Assert.Equal(StaleParts.None, state.Stale);
        state.MarkStale(StaleParts.Current);
        state.MarkStale(StaleParts.Programs);
        await state.ScanAsync(reuseSlowParts: true);
        Assert.Equal(StaleParts.Current | StaleParts.Programs, state.Stale);
        await state.ScanAsync(reuseSlowParts: true);
        Assert.Equal(StaleParts.None, state.Stale);
        await state.ScanAsync(reuseSlowParts: true);
        Assert.Equal([StaleParts.None, StaleParts.Current | StaleParts.Programs, StaleParts.Current | StaleParts.Programs, StaleParts.None], _source.Stale);
    });

    /// <summary>A change that ends while a scan runs may have come too late for it: the part stays marked.</summary>
    [Fact]
    public void AChangeDuringAScanStaysStale() => SingleThread.Run(async () =>
    {
        var state = State();
        await state.ScanAsync();
        var gate = _source.Hold(2);
        var scan = state.ScanAsync(reuseSlowParts: true);
        await _source.Started(2);
        state.MarkStale(StaleParts.Current);
        gate.SetResult();
        await scan;
        Assert.Equal(StaleParts.Current, state.Stale);
    });

    [Fact]
    public void SolvedProblemsAreCountedFromBeforeTheFirstOfSeveralRescans() => SingleThread.Run(async () =>
    {
        _source.Findings = run => run switch { 1 => [SamplePc.Turbo, LowDiskSpace], 2 => [SamplePc.Turbo], _ => [] };
        var state = State();
        await state.ScanAsync();
        Assert.Empty(state.Solved);
        var gate = _source.Hold(2);
        var scan = state.ScanAsync(reuseSlowParts: true);
        await _source.Started(2);
        _ = state.ScanAsync(reuseSlowParts: true);
        gate.SetResult();
        await scan;
        Assert.Equal(["F6.turbo", "F17.lowDiskSpace"], state.Solved.Select(f => f.Id).Order(StringComparer.Ordinal).Reverse());
        // A full scan compares with nothing: what the user did since is not known to it.
        await state.ScanAsync();
        Assert.Empty(state.Solved);
    });

    /// <summary>Passed or gone is solved; could not be read, still there on another drive, or ignored meanwhile is not.</summary>
    [Fact]
    public void OnlyWhatWasLookedAtAndIsGoneIsSolved()
    {
        Finding On(string drive) => LowDiskSpace with { InstanceKey = drive };
        var pc = new HardwareProfile { Os = TestData.Os() };
        string Solved(IReadOnlyList<Finding> before, params Finding[] after) => string.Join(",", ScanState.SolvedBy(before, after, pc).Select(f => f.Key));
        Assert.Equal("F17.lowDiskSpace#C", Solved([On("C"), On("D")], On("D")));
        Assert.Equal("F17.lowDiskSpace#C", Solved([On("C")], LowDiskSpace with { Status = FindingStatus.Ok }));
        Assert.Equal("", Solved([On("C")], LowDiskSpace with { Status = FindingStatus.Unknown }));
        Assert.Equal("", Solved([On("C")], On("C")));
        Assert.Equal("", Solved([SamplePc.Passed]));
        // Better, but still a problem: part of what the result lists is gone (two services that only Windows can turn on
        // again stay off), or it is no longer critical.
        Assert.Equal("", Solved([On("C") with { Contents = "a,b,c" }], On("C") with { Contents = "b" }));
        Assert.Equal("", Solved([On("C") with { Critical = true }], On("C")));

        // A check that is silent without its part has solved nothing (the power limits need to know the processor).
        var limits = SamplePc.Turbo with { Id = "A.raptorlake" };
        Assert.Equal("A.raptorlake", Solved([limits]));
        foreach (var reading in new[] { true, false })
        {
            pc = pc with { ProbeErrors = new Dictionary<string, string> { [ScanPart.Cpu] = "x" }, StillReading = reading ? new HashSet<string> { ScanPart.Cpu } : new HashSet<string>() };
            Assert.Equal("", Solved([limits]));
            Assert.Equal("F6.turbo", Solved([limits, SamplePc.Turbo]));
        }
    }

    [Fact]
    public void AFailedScanKeepsTheLastResult() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        var (profile, plan, facts) = (state.Profile, state.Plan, state.Facts);
        _source.Fails = run => run == 2;
        _updates.Clear();
        await state.ScanAsync();
        Assert.True(state.ScanFailed);
        Assert.Equal([ScanUpdate.Started, ScanUpdate.Ended], _updates);
        Assert.Same(profile, state.Profile);
        Assert.Same(plan, state.Plan);
        Assert.Same(facts, state.Facts);

        _source.Fails = _ => false;
        await state.ScanAsync();
        Assert.False(state.ScanFailed);
    });

    [Fact]
    public void AFailureInTheFollowUpEndsTheLoop() => SingleThread.Run(async () =>
    {
        var state = State();
        _source.Fails = run => run == 2;
        var gate = _source.Hold(1);
        var scan = state.ScanAsync();
        await _source.Started(1);
        _ = state.ScanAsync();
        gate.SetResult();
        await scan;
        Assert.Equal(2, _source.Runs);
        Assert.True(state.ScanFailed);
        Assert.True(state.ScanInProgress.IsCompleted);
        Assert.Same(_source.Profiles[1], state.Profile);
    });

    [Fact]
    public void LastScanTimeUsesTheClock() => SingleThread.Run(async () =>
    {
        var state = State();
        Assert.Null(state.LastScanTime);
        await state.ScanAsync();
        Assert.Equal(Now, state.LastScanTime);
    });

    // The background CPU sample.

    private TaskCompletionSource<IReadOnlyList<ProcessCpu>> SampleOfRun(int run)
    {
        var sample = new TaskCompletionSource<IReadOnlyList<ProcessCpu>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.Sample = r => r == run ? sample.Task : null;
        return sample;
    }

    private static readonly Finding BackgroundCpu = new()
    {
        Id = "F11.backgroundCpu", Kind = FindingKind.Advisor, Status = FindingStatus.Info,
    };

    [Fact]
    public void TheSampleUpdatesFindingsWithoutReadingTweaks() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        _source.WithSampleFindings = f => [.. f, BackgroundCpu];
        var state = State();
        await state.ScanAsync();
        var scanned = state.Profile;
        sample.SetResult([new ProcessCpu("game.exe", 42, 0.3, 1 << 20)]);
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.FindingsChanged), "the sample");
        Assert.Equal(1, _source.WithSampleCalls);
        Assert.Single(_source.Reads);
        Assert.Contains(BackgroundCpu, state.Findings);
        Assert.NotSame(scanned, state.Profile);
        Assert.Equal("info", state.Facts.Get("finding.F11.backgroundCpu.status"));
        Assert.Equal([ScanUpdate.SampleAdded, ScanUpdate.FindingsChanged], _updates.TakeLast(2));
        Assert.Single(state.LastBackgroundSample!);
    });

    // Parts of the scan that come after its result.

    private static readonly IReadOnlySet<string> Storage = new HashSet<string> { ScanPart.Storage };

    /// <summary>A PC whose drives do not answer: the check of the free space is unknown, and passes once they are read.</summary>
    private TaskCompletionSource<LateHardware> DrivesHang()
    {
        var answer = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.Hardware = p => p with { StillReading = Storage, ProbeErrors = new Dictionary<string, string> { [ScanPart.Storage] = "still being read" } };
        _source.Evaluate = p => p.ProbeErrors.Count == 0 ? [SamplePc.Passed, LowDiskSpace] :
            [SamplePc.Passed, Finding.NotRead(LowDiskSpace.Id) with { StillReading = p.StillReading.Count > 0 }];
        _source.Late = run => run == 1 ? answer.Task : null;
        return answer;
    }

    private static HardwareProfile Read(HardwareProfile p) => p with { StillReading = new HashSet<string>(), ProbeErrors = new Dictionary<string, string>() };

    [Fact]
    public void AHangingPartLeavesTheOtherResultsAndJoinsWhenItAnswers() => SingleThread.Run(async () =>
    {
        var drives = DrivesHang();
        var state = State();
        await state.ScanAsync();
        Assert.Contains(state.Findings, f => f.Id == SamplePc.Passed.Id && f.Status == FindingStatus.Ok);
        Assert.True(state.Findings.Single(f => f.Id == LowDiskSpace.Id) is { Status: FindingStatus.Unknown, StillReading: true });
        Assert.Equal(Storage, state.StillReading);
        // A part that may never answer is nothing to wait for.
        Assert.True(state.FollowingShown.IsCompleted);

        _updates.Clear();
        drives.SetResult(new LateHardware(Read(state.Profile!), Storage, null));
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.Scanned), "the drives");
        Assert.Equal(FindingStatus.Problem, state.Findings.Single(f => f.Id == LowDiskSpace.Id).Status);
        Assert.Empty(state.StillReading);
        // The tweaks of this PC can depend on it: their states are read again, without a scan.
        Assert.Equal(2, _source.Reads.Count);
        Assert.Equal(1, _source.Runs);
    });

    /// <summary>The pictures and measurements keep no visit, and wait for the startup programs all the same.</summary>
    [Fact]
    public void AScanWithoutAVisitTellsWhenTheFollowingPartsAreShown() => SingleThread.Run(async () =>
    {
        var answer = DrivesHang();
        _source.Hardware = p => p with { StillReading = Storage, Following = Storage };
        var state = State();
        await state.ScanAsync();
        Assert.False(state.FollowingShown.IsCompleted);
        answer.SetResult(new LateHardware(state.Profile! with { StillReading = new HashSet<string>(), Following = new HashSet<string>() }, Storage, null));
        await state.FollowingShown;
        Assert.Empty(state.StillReading);
    });

    /// <summary>Its limit is over first: "still being read" becomes "could not be read", and the answer still counts after that.</summary>
    [Fact]
    public void APartPastItsLimitCouldNotBeReadUntilItAnswers() => SingleThread.Run(async () =>
    {
        var drives = DrivesHang();
        var state = State();
        await state.ScanAsync();
        var answer = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        drives.SetResult(new LateHardware(state.Profile! with { StillReading = new HashSet<string>() }, Storage, answer.Task));
        await SingleThread.Until(() => state.StillReading.Count == 0, "the limit");
        Assert.True(state.Findings.Single(f => f.Id == LowDiskSpace.Id) is { Status: FindingStatus.Unknown, StillReading: false });

        answer.SetResult(new LateHardware(Read(state.Profile!), Storage, null));
        await SingleThread.Until(() => state.Findings.Any(f => f.IsProblem), "the drives");
    });

    [Fact]
    public void APartOfAReplacedScanIsDropped() => SingleThread.Run(async () =>
    {
        var drives = DrivesHang();
        var state = State();
        await state.ScanAsync();
        var old = state.Profile!;
        await state.ScanAsync();
        var shown = state.Profile;
        drives.SetResult(new LateHardware(Read(old), Storage, null));
        await Task.Delay(50);
        Assert.Same(shown, state.Profile);
    });

    /// <summary>The sample and a late part can come together: neither takes the place of the other's result.</summary>
    [Fact]
    public void TheSampleAndALatePartBothArrive() => SingleThread.Run(async () =>
    {
        var drives = DrivesHang();
        var sample = SampleOfRun(1);
        var state = State();
        await state.ScanAsync();
        _source.WithSampleFindings = f => [.. f, BackgroundCpu];
        sample.SetResult([new ProcessCpu("game.exe", 42, 0.3, 1 << 20)]);
        drives.SetResult(new LateHardware(Read(state.Profile!), Storage, null));
        await SingleThread.Until(() => state.StillReading.Count == 0 && _updates.Contains(ScanUpdate.Scanned), "both");
        await SingleThread.Until(() => _source.WithSampleCalls == 2, "both evaluated");
        Assert.Contains(BackgroundCpu, state.Findings);
        Assert.Contains(state.Findings, f => f.Id == LowDiskSpace.Id && f.IsProblem);
    });

    /// <summary>
    /// The drives answer while a confirmation is open: nothing is read behind it. It was cancelled, so no scan follows, and the
    /// rows, the facts and the plan of this PC would have missed them until the next one.
    /// </summary>
    [Fact]
    public void APartThatAnswersDuringAChangeWithoutAScanIsShownAfterIt() => SingleThread.Run(async () =>
    {
        var drives = DrivesHang();
        var state = State();
        await state.ScanAsync();
        _changeBusy = true;
        _updates.Clear();
        drives.SetResult(new LateHardware(Read(state.Profile!), Storage, null));
        await SingleThread.Until(() => state.StillReading.Count == 0, "the drives");
        await state.CatchUpAsync();
        Assert.Equal([ScanUpdate.SampleAdded], _updates);
        Assert.Single(_source.Reads);

        _changeBusy = false;
        await state.CatchUpAsync();
        Assert.Equal([ScanUpdate.SampleAdded, ScanUpdate.StatesRead, ScanUpdate.Scanned], _updates);
        Assert.Equal(true, state.Facts.Get("finding.F17.lowDiskSpace.problem"));
        Assert.Contains(state.ProfiledFindings, f => f.Id == LowDiskSpace.Id && f.IsProblem);
        Assert.Equal((2, 1), (_source.Reads.Count, _source.Runs));
        // Once: the next change that ends finds nothing left to show.
        await state.CatchUpAsync();
        Assert.Equal(2, _source.Reads.Count);
    });

    /// <summary>The change did bring its scan: that one has read everything, and nothing is shown twice.</summary>
    [Fact]
    public void AScanAfterTheChangeTakesThePlaceOfWhatWasLeft() => SingleThread.Run(async () =>
    {
        var drives = DrivesHang();
        var state = State();
        await state.ScanAsync();
        _changeBusy = true;
        drives.SetResult(new LateHardware(Read(state.Profile!), Storage, null));
        await SingleThread.Until(() => state.StillReading.Count == 0, "the drives");
        _source.Hardware = p => p;
        await state.ScanAsync(reuseSlowParts: true);
        _changeBusy = false;
        _updates.Clear();
        await state.CatchUpAsync();
        Assert.Empty(_updates);
    });

    /// <summary>
    /// A laptop whose chassis did not answer looks like a desktop, a PC whose programs are missing like one without an Office:
    /// the profile of this scan is not kept for good.
    /// </summary>
    [Theory]
    [InlineData(ScanPart.System)]
    [InlineData(ScanPart.Software)]
    [InlineData(ScanPart.Storage)]
    public void AProfileIsNotSavedFromHalfOfTheHardware(string part) => SingleThread.Run(async () =>
    {
        _settings.Profile = null;
        _source.Hardware = p => p with { StillReading = new HashSet<string> { part }, ProbeErrors = new Dictionary<string, string> { [part] = "still being read" } };
        var answer = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.Late = _ => answer.Task;
        var state = State();
        await state.ScanAsync();
        Assert.Null(_settings.Profile);
        Assert.False(state.ProfileAutoSet);
        // Everything is known now, and no second scan is needed for it.
        answer.SetResult(new LateHardware(Read(state.Profile!), new HashSet<string> { part }, null));
        await SingleThread.Until(() => _settings.Profile is not null, "the profile");
        Assert.True(state.ProfileAutoSet);
    });

    /// <summary>
    /// After a language switch the checks run again (their facts hold numbers in the old format); the profile object
    /// stays, so the background sample still on its way completes it afterwards.
    /// </summary>
    [Fact]
    public void ALanguageSwitchEvaluatesTheChecksAgainAndKeepsTheProfile() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        var state = State();
        await state.ScanAsync();
        var scanned = state.Profile;
        await state.ReevaluateForLanguageAsync();
        Assert.Equal(1, _source.WithSampleCalls);
        Assert.Same(scanned, state.Profile);
        Assert.Equal([ScanUpdate.SampleAdded, ScanUpdate.FindingsChanged], _updates.TakeLast(2));

        _source.WithSampleFindings = f => [.. f, BackgroundCpu];
        sample.SetResult([new ProcessCpu("game.exe", 42, 0.3, 1 << 20)]);
        await SingleThread.Until(() => _source.WithSampleCalls == 2 && state.Findings.Contains(BackgroundCpu), "the sample");
        Assert.NotSame(scanned, state.Profile);
    });

    [Fact]
    public void ASampleForAReplacedScanIsDropped() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        var state = State();
        await state.ScanAsync();
        var gate = _source.Hold(2);
        var scan = state.ScanAsync();
        await _source.Started(2);
        sample.SetResult([]);
        await SingleThread.Until(() => state.LastBackgroundSample is not null, "the sample");
        gate.SetResult();
        await scan;
        Assert.Equal(0, _source.WithSampleCalls);
        Assert.Same(_source.Profiles[2], state.Profile);
        Assert.DoesNotContain(ScanUpdate.SampleAdded, _updates);
    });

    [Fact]
    public void AFaultedSampleChangesNothing() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        var state = State();
        await state.ScanAsync();
        var profile = state.Profile;
        var count = _updates.Count;
        sample.SetException(new InvalidOperationException("no counters"));
        await Task.Delay(100);
        Assert.Null(state.LastBackgroundSample);
        Assert.Equal(count, _updates.Count);
        Assert.Same(profile, state.Profile);
    });

    [Fact]
    public void AFinishedSampleFeedsTheQuickRescan() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        var state = State();
        await state.ScanAsync();
        IReadOnlyList<ProcessCpu> processes = [new ProcessCpu("game.exe", 42, 0.3, 1 << 20)];
        sample.SetResult(processes);
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.FindingsChanged), "the sample");
        await state.ScanAsync(reuseSlowParts: true);
        Assert.Null(_source.RunArgs[0].LastSample);
        Assert.Same(processes, _source.RunArgs[1].LastSample);
    });

    [Fact]
    public void ASampleATweakReadsRereadsStates() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        _source.SampleFacts = f => f.Set("os.build", 26301);
        var state = State();
        await state.ScanAsync();
        sample.SetResult([]);
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.TweaksRead), "the states read again");
        Assert.Equal(2, _source.Reads.Count);
        Assert.Equal(26301, state.Facts.Get("os.build"));
        Assert.DoesNotContain(ScanUpdate.FindingsChanged, _updates);
    });

    [Fact]
    public void ASampleDuringAChangeLeavesTheStates() => SingleThread.Run(async () =>
    {
        var sample = SampleOfRun(1);
        _source.SampleFacts = f => f.Set("os.build", 26301);
        var state = State();
        await state.ScanAsync();
        _changeBusy = true;
        sample.SetResult([]);
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.SampleAdded), "the sample");
        await Task.Delay(50);
        Assert.Single(_source.Reads);
        Assert.Equal(26300, state.Facts.Get("os.build"));
        Assert.NotSame(_source.Profiles[1], state.Profile);
        Assert.DoesNotContain(ScanUpdate.TweaksRead, _updates);
        Assert.DoesNotContain(ScanUpdate.FindingsChanged, _updates);
    });

    // Which fact changes make the tweak states worth reading again.

    private static bool DependOn(Facts before, Facts after) =>
        ScanState.TweaksDependOn(before, after, TweakCatalog.Current.Visible, CatalogData.Current.Profiles);

    [Fact]
    public void NoChangedFactIsNoDependency() => Assert.False(DependOn(SamplePc.Desktop(), SamplePc.Desktop()));

    [Fact]
    public void AHardwareFactAlwaysCounts() => Assert.True(DependOn(SamplePc.Desktop(), SamplePc.Desktop().Set("os.build", 26301)));

    [Fact]
    public void AFindingNoTweakReadsDoesNotCount() =>
        Assert.False(DependOn(SamplePc.Desktop(), SamplePc.Desktop().Set("finding.F11.backgroundCpu.status", "info")));

    /// <summary>Result ids have a dot of their own (F31.memoryIntegrity): the whole id counts, not its first part.</summary>
    [Fact]
    public void AFindingATweakFixesCounts()
    {
        var fixer = TweakCatalog.Current.Visible.First(t => t.Fixes.Count > 0 && t.Conditions().All(c => !c.ReferencedFacts().Any(f => f.StartsWith("finding.", StringComparison.Ordinal))));
        var id = fixer.Fixes[0];
        Assert.DoesNotContain(CatalogData.Current.Profiles.Profiles.SelectMany(p => p.Tweaks), pt => pt.RecommendWhen?.ReferencedFacts().Contains($"finding.{id}.problem") == true);
        Assert.True(ScanState.TweaksDependOn(SamplePc.Desktop(), SamplePc.Desktop().Set($"finding.{id}.problem", true), [fixer], CatalogData.Current.Profiles));
    }

    [Fact]
    public void AFindingAProfileConditionReadsCounts() =>
        Assert.True(DependOn(SamplePc.Desktop(), SamplePc.Desktop().Set("finding.A.systemHdd.problem", true)));

    // The profile after a scan.

    [Fact]
    public void NothingSavedSavesTheSuggestionOnce() => SingleThread.Run(async () =>
    {
        _settings.Profile = null;
        _source.BaseFacts = SamplePc.LowEndDesktop();
        var state = State();
        await state.ScanAsync();
        Assert.Equal("lowEnd", state.Usage.Id);
        Assert.Equal("lowEnd", _settings.Profile);
        Assert.Equal(1, _saves);
        Assert.True(state.ProfileAutoSet);

        await state.ScanAsync();
        Assert.Equal(1, _saves);
        Assert.Equal("lowEnd", state.Usage.Id);
    });

    /// <summary>A laptop profile copied to a desktop: Gaming for the session; what is saved stays for the laptop.</summary>
    [Fact]
    public void ALaptopProfileOnADesktopIsGamingForTheSessionOnly() => SingleThread.Run(async () =>
    {
        _settings.Profile = "laptopGaming";
        _source.BaseFacts = SamplePc.LowEndDesktop();
        var state = State();
        await state.ScanAsync();
        Assert.Equal("gaming", state.Usage.Id);
        Assert.Equal("lowEnd", state.Suggested?.Id);
        Assert.Equal("laptopGaming", _settings.Profile);
        Assert.Equal(0, _saves);
        Assert.False(state.ProfileAutoSet);

        _source.BaseFacts = SamplePc.Laptop();
        await state.ScanAsync();
        Assert.Equal("laptopGaming", state.Usage.Id);
        Assert.Equal(0, _saves);
    });

    [Fact]
    public void AnOfferedOverrideIsUsedWithoutSaving() => SingleThread.Run(async () =>
    {
        var state = State();
        state.ProfileOverride = "office";
        await state.ScanAsync();
        Assert.Equal("office", state.Usage.Id);
        Assert.Equal("gaming", _settings.Profile);
        Assert.Equal(0, _saves);
    });

    /// <summary>--profile with a profile this PC does not offer: the window opens with the saved one (the command line stops).</summary>
    [Fact]
    public void AnOverrideThisPcDoesNotOfferFallsBackToTheSaved() => SingleThread.Run(async () =>
    {
        _settings.Profile = "office";
        var state = State();
        state.ProfileOverride = "battery";
        await state.ScanAsync();
        Assert.Equal("office", state.Usage.Id);
        Assert.Equal(0, _saves);
    });

    [Fact]
    public void PickingAProfileSavesAndRatesAgainWithoutReading() => SingleThread.Run(async () =>
    {
        _settings.Profile = null;
        var state = State();
        await state.ScanAsync();
        Assert.True(state.ProfileAutoSet);
        var (saves, plan) = (_saves, state.Plan);
        state.SetProfile("office", save: true);
        Assert.Equal("office", state.Usage.Id);
        Assert.Equal("office", _settings.Profile);
        Assert.Equal(saves + 1, _saves);
        Assert.False(state.ProfileAutoSet);
        Assert.NotSame(plan, state.Plan);
        Assert.Single(_source.Reads);
    });

    [Fact]
    public void ASessionProfileIsNotSaved() => SingleThread.Run(async () =>
    {
        var state = State();
        await state.ScanAsync();
        state.SetProfile("office", save: false);
        Assert.Equal("office", state.Usage.Id);
        Assert.Equal("gaming", _settings.Profile);
        Assert.Equal(0, _saves);
    });

    // Ignored results and recommendations.

    [Fact]
    public void IgnoringAResultReadsTheStatesWithoutIt() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        Assert.Equal("power.turboRestore", state.Plan.Items[0].Tweak.Id);
        Assert.Equal(true, state.Facts.Get("finding.F6.turbo.problem"));

        await state.SetResultIgnoredAsync(SamplePc.Turbo, true);
        var key = IgnoredResults.Key(SamplePc.Turbo);
        Assert.Equal([key], _settings.IgnoredFindings);
        Assert.Equal(1, _saves);
        Assert.Equal(2, _source.Reads.Count);
        Assert.Contains(key, _source.Reads[^1]);
        Assert.Null(state.Facts.Get("finding.F6.turbo.problem"));
        // Out of the plan and the list, still under "Ignored" with the profile's impact.
        Assert.DoesNotContain(state.Plan.Items, i => i.FixesFinding?.Id == SamplePc.Turbo.Id);
        Assert.DoesNotContain(state.ProfiledFindings, f => f.Id == SamplePc.Turbo.Id);
        Assert.Equal(SamplePc.Turbo.Impact, Assert.Single(state.IgnoredFindings).Impact);

        await state.SetResultIgnoredAsync(SamplePc.Turbo, true);
        Assert.Equal([key], _settings.IgnoredFindings);
    });

    // Where the search opens a check.

    /// <summary>
    /// The search lists every check, also those without a result here: only a passed check needs "Show passed checks"
    /// (it was turned on for every check in no list, and the details pane then stayed empty).
    /// </summary>
    [Fact]
    public void TheSearchOpensACheckWhereItsResultShows() => SingleThread.Run(async () =>
    {
        var note = new Finding { Id = "F10.x3d", Kind = FindingKind.Finding, Status = FindingStatus.Info };
        var access = new Finding { Id = "G.access", Kind = FindingKind.GameAccess, Status = FindingStatus.Ok };
        _source.Findings = _ => [SamplePc.Turbo, SamplePc.Passed, note, access];
        _settings.IgnoredFindings.Add(IgnoredResults.Key(SamplePc.Turbo));
        var state = State();
        Assert.Equal(FindingPlace.NoResult, state.PlaceOf(SamplePc.Passed.Id));
        await state.ScanAsync();

        Assert.Equal(FindingPlace.Listed, state.PlaceOf(note.Id));
        // The game access card shows a passed result too.
        Assert.Equal(FindingPlace.Listed, state.PlaceOf(access.Id));
        Assert.Equal(FindingPlace.Passed, state.PlaceOf(SamplePc.Passed.Id));
        Assert.Equal(FindingPlace.Ignored, state.PlaceOf(SamplePc.Turbo.Id));
        // A battery check on a desktop has no result at all.
        Assert.Equal(FindingPlace.NoResult, state.PlaceOf("F29.onBattery"));
    });

    /// <summary>
    /// Battery wear on a laptop whose battery reports no capacity: the result is in no list, also not among the passed checks,
    /// which the search opened. With a second result that passed (another drive) it is there.
    /// </summary>
    [Fact]
    public void ACheckThatIsNotForThisHardwareIsNotPassed() => SingleThread.Run(async () =>
    {
        var none = new Finding { Id = "F30.batteryWear", Kind = FindingKind.Finding, Status = FindingStatus.Unsupported };
        _source.Findings = run => run == 1 ? [none] : [none, none with { InstanceKey = "2", Status = FindingStatus.Ok }];
        var state = State();
        await state.ScanAsync();
        Assert.Equal(FindingPlace.NotForThisPc, state.PlaceOf(none.Id));
        await state.ScanAsync();
        Assert.Equal(FindingPlace.Passed, state.PlaceOf(none.Id));
    });

    [Fact]
    public void ACheckTheProfileHidesIsNamedAsSuch() => SingleThread.Run(async () =>
    {
        // The Office profile shows only the checks it lists.
        var hidden = new Finding { Id = "F10.x3d", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2 };
        _settings.Profile = "office";
        _source.Findings = _ => [hidden, SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        Assert.Equal("office", state.Usage.Id);
        Assert.Equal(FindingPlace.HiddenByProfile, state.PlaceOf(hidden.Id));
        Assert.Equal(FindingPlace.Listed, state.PlaceOf(SamplePc.Turbo.Id));
    });

    /// <summary>
    /// The details of a check the profile hides, opened from the search: once ignored they offer Stop ignoring. They went on
    /// offering Ignore, and no list of the profile showed the check to take it back.
    /// </summary>
    [Fact]
    public void ACheckTheProfileHidesKnowsThatItIsIgnored() => SingleThread.Run(async () =>
    {
        var hidden = new Finding { Id = "F10.x3d", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2 };
        _settings.Profile = "office";
        _source.Findings = _ => [hidden, SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        Assert.True(MainViewModel.HiddenByProfile(state, f => f.Id == hidden.Id) is { OffersIgnore: true, IsIgnored: false });

        await state.SetResultIgnoredAsync(hidden, true);
        Assert.Equal(FindingPlace.HiddenByProfile, state.PlaceOf(hidden.Id));
        Assert.True(MainViewModel.HiddenByProfile(state, f => f.Id == hidden.Id) is { OffersIgnore: false, IsIgnored: true });
        // A check the lists show has its row there.
        Assert.Null(MainViewModel.HiddenByProfile(state, f => f.Id == SamplePc.Turbo.Id));
    });

    [Fact]
    public void APassedCheckCannotBeIgnored() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Passed];
        var state = State();
        await state.ScanAsync();
        await state.SetResultIgnoredAsync(SamplePc.Passed, true);
        Assert.Empty(_settings.IgnoredFindings);
        Assert.Equal(0, _saves);
        Assert.Single(_source.Reads);
    });

    /// <summary>A settings file of an older version can hold a key twice: Stop ignoring removes both.</summary>
    [Fact]
    public void StopIgnoringRemovesEveryCopy() => SingleThread.Run(async () =>
    {
        var key = IgnoredResults.Key(SamplePc.Turbo);
        _settings.IgnoredFindings.AddRange([key, key]);
        _source.Findings = _ => [SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        Assert.DoesNotContain(state.ProfiledFindings, f => f.Id == SamplePc.Turbo.Id);

        await state.SetResultIgnoredAsync(SamplePc.Turbo, false);
        Assert.Empty(_settings.IgnoredFindings);
        Assert.Equal(2, _source.Reads.Count);
        Assert.Empty(_source.Reads[^1]);
        Assert.Contains(state.ProfiledFindings, f => f.Id == SamplePc.Turbo.Id);
        Assert.Equal("power.turboRestore", state.Plan.Items[0].Tweak.Id);
    });

    [Fact]
    public void IgnoringATweakReadsNothing() => SingleThread.Run(async () =>
    {
        var state = State();
        await state.ScanAsync();
        var tweak = state.Plan.Items[0].Tweak.Id;
        state.SetTweakIgnored(tweak, true);
        state.SetTweakIgnored(tweak, true);
        Assert.Equal([tweak], _settings.IgnoredTweaks);
        Assert.Single(_source.Reads);
        Assert.DoesNotContain(tweak, PlanIds(state));
        Assert.True(state.Profiled.Single(p => p.Tweak.Id == tweak).Ignored);

        state.SetTweakIgnored(tweak, false);
        Assert.Empty(_settings.IgnoredTweaks);
        Assert.Contains(tweak, state.Plan.Items.Select(i => i.Tweak.Id));
        Assert.Equal(3, _saves);
    });

    /// <summary>
    /// A result ignored while a scan runs: the scan read the facts before the ignore, so it reads the states again with
    /// it, and the change that fixes the result (Restore processor turbo) is not in the plan for it after the scan. While
    /// the scan runs nothing is read beside it.
    /// </summary>
    [Fact]
    public void AResultIgnoredDuringAScanHoldsAfterIt() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo];
        var state = State();
        await state.ScanAsync();
        Assert.Contains(state.Plan.Items, i => i.FixesFinding?.Id == SamplePc.Turbo.Id);

        var gate = _source.Hold(2);
        var scan = state.ScanAsync();
        await _source.Started(2);
        await state.SetResultIgnoredAsync(SamplePc.Turbo, true);
        gate.SetResult();
        await scan;
        var key = IgnoredResults.Key(SamplePc.Turbo);
        // The first scan, the second before the ignore, and the second again with it; nothing beside the scan.
        Assert.Equal(3, _source.Reads.Count);
        Assert.Contains(key, _source.Reads[^1]);
        Assert.Null(state.Facts.Get("finding.F6.turbo.problem"));
        Assert.DoesNotContain(state.Plan.Items, i => i.FixesFinding is not null);
        Assert.Equal(1, _source.MaxRunning);
    });

    /// <summary>
    /// A result ignored while the background sample is merged, and the sample lands while that read runs: the read is
    /// dropped (its profile was replaced) and the facts built with the sample still hold the result, so the states are
    /// read again with it.
    /// </summary>
    [Fact]
    public void AResultIgnoredDuringTheSampleHoldsAfterIt() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo];
        var sample = SampleOfRun(1);
        var state = State();
        await state.ScanAsync();
        _source.WithSampleGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.ReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sample.SetResult([]);
        await SingleThread.Until(() => _source.WithSampleCalls == 1, "the sample");
        var ignore = state.SetResultIgnoredAsync(SamplePc.Turbo, true);
        await SingleThread.Until(() => _source.Reads.Count == 2, "the read after the ignore");
        _source.WithSampleGate.SetResult();
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.SampleAdded), "the sample merged");
        _source.ReadGate.SetResult();
        await ignore;
        await SingleThread.Until(() => _updates.Contains(ScanUpdate.TweaksRead) || _updates.Contains(ScanUpdate.FindingsChanged), "the sample's lists");
        Assert.Contains(IgnoredResults.Key(SamplePc.Turbo), _source.Reads[^1]);
        Assert.Null(state.Facts.Get("finding.F6.turbo.problem"));
        Assert.DoesNotContain(state.Plan.Items, i => i.FixesFinding is not null);
    });

    // Changes no longer in place, and the notice after a Windows update.

    [Fact]
    public void WhatTheUserLeavesIsApartFromWhatIsOpen() => SingleThread.Run(async () =>
    {
        _settings.LastSeenWindowsVersion = "26300.900";
        _source.Backups = 2;
        var tweak = TweakCatalog.Current.Visible.First(t => t.IsBatchSafe);
        _source.CheckDrift = _ => [new DriftItem(tweak, new Optimizer.Core.Backup.TweakBackup { TweakId = tweak.Id, LeftAt = DateTimeOffset.Now }, "26300.900", "26300.1000")];
        var state = State();
        await state.ScanAsync();
        Assert.Empty(state.Drift);
        Assert.Equal([tweak], state.Left.Select(d => d.Tweak));
        // The update reset nothing: the notice counts the changes that are in place.
        Assert.Equal(2, state.UpdateNotice!.Backups);
    });

    [Fact]
    public void AllChangesSurvivedAWindowsUpdate() => SingleThread.Run(async () =>
    {
        _settings.LastSeenWindowsVersion = "26300.900";
        _source.Backups = 3;
        var state = State();
        await state.ScanAsync();
        Assert.Equal(new WindowsUpdateNotice("26300.900", "26300.1000", 3), state.UpdateNotice);
        Assert.Equal("26300.1000", _settings.LastSeenWindowsVersion);
        Assert.Equal(1, _saves);

        await state.ScanAsync();
        Assert.Equal(1, _saves);
    });

    [Fact]
    public void AResetAfterAnUpdateGivesNoAllGoodNotice() => SingleThread.Run(async () =>
    {
        _settings.LastSeenWindowsVersion = "26300.900";
        _source.Backups = 3;
        _source.DriftTweaks.Add(TweakCatalog.Current.Visible.First(t => t.IsBatchSafe));
        var state = State();
        await state.ScanAsync();
        Assert.Null(state.UpdateNotice);
        Assert.Single(state.Drift);
        Assert.Equal("26300.1000", _settings.LastSeenWindowsVersion);
    });

    [Fact]
    public void NoBackupsNoNotice() => SingleThread.Run(async () =>
    {
        _settings.LastSeenWindowsVersion = "26300.900";
        var state = State();
        await state.ScanAsync();
        Assert.Null(state.UpdateNotice);
    });

    [Fact]
    public void TheSameBuildSavesNothing() => SingleThread.Run(async () =>
    {
        _source.Backups = 3;
        var state = State();
        await state.ScanAsync();
        Assert.Null(state.UpdateNotice);
        Assert.Equal(0, _saves);
    });
}
