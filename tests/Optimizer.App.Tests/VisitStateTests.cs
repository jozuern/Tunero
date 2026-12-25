using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What the window remembers between two starts (<see cref="VisitState"/> behind <see cref="ScanState"/>): each full scan is
/// recorded, the next start compares with it, what the sign-in task did is said once, and an ignored result comes back when
/// it got worse. Canned scans, and a history in a temp folder.
/// </summary>
public sealed class VisitStateTests : IDisposable
{
    private const string Sid = "S-1-5-21-1000000001-1000000002-1000000003-1001";

    private readonly string _folder = TestFolders.Create("visits");
    private readonly AppSettings _settings = new() { Profile = "gaming", LastSeenWindowsVersion = "26300.1000" };
    private readonly FakeScanSource _source = new();
    private DateTimeOffset _now = new(new DateTime(2026, 12, 3, 16, 6, 0));

    public void Dispose() => TestFolders.Delete(_folder);

    private HistoryStore Store => new(_folder, secure: false, () => _now);
    private HistoryRecorder History(string app = "2.0.0", string sid = Sid) => new(Store, app, _source.WindowsBuild, sid, now: () => _now);

    /// <summary>A start of the window: its own state on the same settings and history.</summary>
    private ScanState Start(string app = "2.0.0") =>
        new(CatalogData.Current, _settings, () => { }, _source, () => false, () => _now.LocalDateTime, new VisitState(History(app), _settings, () => { }));

    private List<ScanRecord> Scans => Store.Read().OfType<ScanRecord>().ToList();

    private static Finding LowSpace(int step) => new()
    {
        Id = "F17.lowDiskSpace", InstanceKey = @"C:\", Subject = @"C:\", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2, Severity = step,
    };

    private static Finding TurboOk => SamplePc.Turbo with { Status = FindingStatus.Ok };

    [Fact]
    public void ASecondVisitIsComparedWithTheFirst() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Turbo, SamplePc.Passed];
        var first = Start();
        await first.ScanAsync();
        // Nothing to compare with yet, also not with the scan of a minute ago.
        Assert.Null(first.Since);
        await first.ScanAsync();
        Assert.Null(first.Since);
        Assert.Single(Scans);

        var visited = _now;
        _now = _now.AddDays(7);
        _source.Findings = _ => [LowSpace(1), TurboOk, SamplePc.Passed];
        var second = Start();
        await second.ScanAsync();
        Assert.Equal(visited, second.Since!.Last);
        Assert.Equal([(VisitChange.NewProblem, @"F17.lowDiskSpace#C:\"), (VisitChange.Solved, "F6.turbo")], second.Since.Lines.Select(l => (l.Kind, l.Finding!)));
        Assert.Equal(2, Scans.Count);

        // F5 compares with the last visit still, not with the scan before it.
        await second.ScanAsync();
        Assert.Equal(visited, second.Since.Last);
        Assert.Equal(2, second.Since.Lines.Count);
    });

    /// <summary>
    /// The first result does not wait for the startup programs: the visit is recorded once they are in, with them, or every
    /// second start would call all of them new.
    /// </summary>
    [Fact]
    public void AVisitIsRecordedWithTheStartupProgramsThatCameLater() => SingleThread.Run(async () =>
    {
        var programs = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.Hardware = p => p with { Extras = new HardwareExtras(), Following = ScanPart.OnlyNotes };
        _source.Late = _ => programs.Task;
        var state = Start();
        await state.ScanAsync();
        Assert.Empty(Scans);
        Assert.False(state.FollowingShown.IsCompleted);

        programs.SetResult(new LateHardware(
            state.Profile! with { Extras = new HardwareExtras { StartupPrograms = ["Steam"] }, Following = new HashSet<string>() }, ScanPart.OnlyNotes, null));
        await state.FollowingShown;
        Assert.Equal(["Steam"], Assert.Single(Scans).Facts.Startup!);
    });

    /// <summary>They failed: the visit still counts.</summary>
    [Fact]
    public void AVisitIsRecordedWhenTheLatePartsFail() => SingleThread.Run(async () =>
    {
        _source.Hardware = p => p with { Extras = new HardwareExtras(), Following = ScanPart.OnlyNotes };
        _source.Late = _ => Task.FromException<LateHardware>(new InvalidOperationException("gone"));
        var state = Start();
        await state.ScanAsync();
        await state.FollowingShown;
        Assert.Single(Scans);
    });

    /// <summary>The quick rescan after a change is no visit: it is compared, so a solved problem leaves the lines, and not recorded.</summary>
    [Fact]
    public void ARescanAfterAChangeIsNotRecorded() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [SamplePc.Passed];
        await Start().ScanAsync();
        _now = _now.AddDays(1);
        _source.Findings = run => run == 2 ? [SamplePc.Turbo, SamplePc.Passed] : [TurboOk, SamplePc.Passed];
        var state = Start();
        await state.ScanAsync();
        Assert.Equal(VisitChange.NewProblem, Assert.Single(state.Since!.Lines).Kind);
        await state.ScanAsync(reuseSlowParts: true);
        Assert.Empty(state.Since.Lines);
        Assert.Equal(2, Scans.Count);
        Assert.Contains(Scans[^1].Results, r => r is { Key: "F6.turbo", Status: FindingStatus.Problem });
    });

    [Fact]
    public void AFailedScanIsNotRecorded() => SingleThread.Run(async () =>
    {
        _source.Fails = _ => true;
        await Start().ScanAsync();
        Assert.Empty(Scans);
    });

    /// <summary>Delete history: the lines go, and the next start has nothing to compare with.</summary>
    [Fact]
    public void ADeletedHistoryIsForgottenAtOnce() => SingleThread.Run(async () =>
    {
        await Start().ScanAsync();
        _now = _now.AddDays(1);
        var state = Start();
        await state.ScanAsync();
        Assert.NotNull(state.Since);
        Assert.True(History().Clear());
        state.ForgetVisits();
        Assert.Null(state.Since);
        await state.ScanAsync();
        Assert.Null(state.Since);
    });

    private void AppliedAtSignIn(string tweak, HistoryResult result = HistoryResult.Done, string sid = Sid)
    {
        var history = History(sid: sid);
        Store.Append([(HistoryRecord)((ReapplyRecord)history.Stamped(new ReapplyRecord { Tweak = tweak }) with { Run = "r", Source = HistorySource.SignInTask, Result = result })]);
    }

    /// <summary>
    /// An update reset two changes and the task put them back: the window said that every change had survived the update. It
    /// names them now, at one start.
    /// </summary>
    [Fact]
    public void WhatTheTaskAppliedAgainIsSaidOnce() => SingleThread.Run(async () =>
    {
        _settings.LastSeenWindowsVersion = "26300.900";
        _source.Backups = 3;
        AppliedAtSignIn("a", HistoryResult.Failed);
        _now = _now.AddDays(1);
        AppliedAtSignIn("a");
        AppliedAtSignIn("b");
        AppliedAtSignIn("c", HistoryResult.Failed);
        AppliedAtSignIn("of another account", sid: "S-1-5-21-9-9-9-1002");
        // Applied again by the user in the window: they know.
        Store.Append([new ReapplyRecord { Tweak = "by hand", Time = _now, Source = HistorySource.Window }]);
        var at = _now;
        _now = _now.AddDays(1);

        var state = Start();
        await state.ScanAsync();
        Assert.Null(state.UpdateNotice);
        var notice = state.Reapplied!;
        Assert.Equal((at, "26300.1000"), (notice.At, notice.Windows));
        // The change that failed first was applied at the next sign-in.
        Assert.Equal(["a", "b"], notice.Applied.Select(r => r.Tweak));
        Assert.Equal(["c"], notice.Failed.Select(r => r.Tweak));
        await state.ScanAsync();
        Assert.Same(notice, state.Reapplied);

        var next = Start();
        await next.ScanAsync();
        Assert.Null(next.Reapplied);
    });

    [Fact]
    public void WindowsSetBackIsNoUpdate() => SingleThread.Run(async () =>
    {
        _settings.LastSeenWindowsVersion = "26300.1100";
        _source.Backups = 3;
        var state = Start();
        await state.ScanAsync();
        Assert.Null(state.UpdateNotice);
        Assert.Equal("26300.1000", _settings.LastSeenWindowsVersion);
        // "Apply again" offers nothing that went with it.
        state.PreviewDrift([new DriftItem(TweakCatalog.Current.Visible.First(t => t.IsBatchSafe), new Optimizer.Core.Backup.TweakBackup { TweakId = "x" }, "26300.1100", "26300.1000")]);
        var (safe, individually) = state.DriftToReapply();
        Assert.Empty(safe);
        Assert.Empty(individually);
    });

    // Ignored results that get worse.

    [Fact]
    public void AnIgnoredResultComesBackWhenItGetsWorse() => SingleThread.Run(async () =>
    {
        _source.Findings = _ => [LowSpace(1)];
        var state = Start();
        await state.ScanAsync();
        await state.SetResultIgnoredAsync(LowSpace(1), true);
        var ignoredAt = _now;
        Assert.Empty(state.ProfiledFindings);
        _now = _now.AddDays(9);
        await state.ScanAsync();
        Assert.Empty(state.ProfiledFindings);

        _source.Findings = _ => [LowSpace(3)];
        await state.ScanAsync();
        var key = IgnoredResults.Key(LowSpace(3));
        Assert.Equal(3, Assert.Single(state.ProfiledFindings).Severity);
        Assert.Empty(state.IgnoredFindings);
        Assert.Equal(ignoredAt, state.ShownAgain[key]);
        // It counts again, so what fixes it is recommended again.
        Assert.Equal(true, state.Facts.Get("finding.F17.lowDiskSpace.problem"));
        Assert.DoesNotContain(key, _source.Reads[^1]);

        // Ignored again as it is now: quiet, and the note is gone.
        await state.SetResultIgnoredAsync(LowSpace(3), true);
        Assert.Empty(state.ShownAgain);
        await state.ScanAsync();
        Assert.Empty(state.ProfiledFindings);
        // Better and then as bad as when it was ignored: still quiet.
        _source.Findings = _ => [LowSpace(1)];
        await state.ScanAsync();
        _source.Findings = _ => [LowSpace(3)];
        await state.ScanAsync();
        Assert.Empty(state.ProfiledFindings);
    });

    /// <summary>An entry of an older version has no step: nothing pops up after the update, and the next step up counts.</summary>
    [Fact]
    public void AnOldEntryTakesTheStepOfTheNextScan() => SingleThread.Run(async () =>
    {
        var key = IgnoredResults.Key(LowSpace(2));
        _settings.IgnoredFindings.Add(key);
        _source.Findings = run => [LowSpace(run == 1 ? 2 : 3)];
        var state = Start();
        await state.ScanAsync();
        Assert.Empty(state.ProfiledFindings);
        Assert.Equal(new IgnoredStep(2, null), _settings.IgnoredSteps[key]);
        await state.ScanAsync();
        Assert.Single(state.ProfiledFindings);
        Assert.Null(state.ShownAgain[key]);
        // The problem is solved: the note goes with it.
        _source.Findings = _ => [LowSpace(1) with { Status = FindingStatus.Ok, Severity = null }];
        await state.ScanAsync();
        Assert.Empty(state.ShownAgain);
    });
}
