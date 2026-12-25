using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// What gets into the history: every change through <see cref="ChangeSession"/> with the run and source it belongs to, the
/// backups' first lines, a scan a day, and an update of Tunero. On the engine's fakes and a file in a temp folder.
/// </summary>
public sealed class HistoryRecorderTests : IDisposable
{
    private const string Sid = "S-1-5-21-1000000001-1000000002-1000000003-1001";
    private const string Key = @"SOFTWARE\TuneroTest\History";

    private readonly EngineFixture _fx = new();
    private DateTimeOffset _now = new(2026, 12, 23, 12, 0, 0, TimeSpan.FromHours(1));
    private readonly HistoryStore _store;

    public HistoryRecorderTests()
    {
        _fx.RestorePoints.Enabled = false;
        _store = new HistoryStore(_fx.BackupRoot, secure: false, () => _now);
    }

    public void Dispose() => _fx.Dispose();

    private static Facts Facts() => new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false);
    private static ApplyOptions Options => new() { ContinueWithoutRestorePoint = true };

    private HistoryRecorder Recorder(string app = "2.0.0", string windows = "26300.9550", bool seed = false) =>
        new(_store, app, windows, Sid, seed ? () => HistorySeed.Read(_fx.Store, _fx.Engine.Resolve) : null, () => _now);

    private ChangeSession Session(HistoryRecorder history) => new(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock, history);

    private static TweakDefinition Test(string name, int value = 1, string? subject = null, string? docs = null) => new()
    {
        Id = "test." + name, Docs = docs ?? "test." + name, Subject = subject, Category = "Test", Hidden = true, Risk = Risk.Safe,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = Key, Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(value) }],
    };

    private T Only<T>() where T : HistoryRecord => Assert.Single(_store.Read().OfType<T>());

    [Fact]
    public async Task AChangeIsRecordedWithTheRunItsBackupNames()
    {
        await Session(Recorder()).ApplyAsync(Test("a", subject: "Steam", docs: "startup.entry"), Facts(), Options, () => RestorePointChoice.Continue);
        var change = Only<ChangeRecord>();
        Assert.Equal(("test.a", "startup.entry", "Steam"), (change.Tweak, change.Page, change.Subject));
        Assert.Equal((HistorySource.Window, HistoryResult.Done), (change.Source, change.Result));
        Assert.Equal(("2.0.0", "26300.9550", _now), (change.App, change.Windows, change.Time));
        Assert.Equal(change.Run, _fx.Store.Get("test.a")!.RunId);
        // The account is told apart, not named.
        Assert.Equal(HistoryRecorder.AccountOf(Sid), change.Account);
        Assert.DoesNotContain("S-1-5", File.ReadAllText(_store.File), StringComparison.Ordinal);
    }

    /// <summary>An error names a file in the user's folder, and an updater's task its account: neither goes into the history.</summary>
    [Fact]
    public void AnErrorAndASubjectNameNobody()
    {
        Recorder().Applied([(Test("a", subject: $"ZoomUpdateTaskUser-{Sid}"), new ApplyResult(ApplyOutcome.Failed, [], @"Access to the path 'C:\Users\Anna\AppData\x.lnk' is denied."))]);
        var change = Only<ChangeRecord>();
        Assert.Equal(@"Access to the path '%USERPROFILE%\AppData\x.lnk' is denied.", change.Error);
        Assert.DoesNotContain("S-1-5", change.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABatchIsOneRunAndWhatChangedNothingIsLeftOut()
    {
        var session = Session(Recorder());
        await session.ApplyAsync(Test("a"), Facts(), Options, () => RestorePointChoice.Continue);
        var outcome = await session.ApplyBatchAsync([Test("a"), Test("b"), Test("c")], Facts(), Options, () => RestorePointChoice.Continue);
        Assert.Equal(2, outcome.Applied);
        var runs = HistoryRuns.From(_store.Read());
        Assert.Equal(2, runs.Count);
        Assert.Equal(["test.b", "test.c"], runs[0].Records.Cast<ChangeRecord>().Select(r => r.Tweak));
        Assert.Equal(runs[0].Id, _fx.Store.Get("test.c")!.RunId);
        Assert.NotEqual(runs[0].Id, _fx.Store.Get("test.a")!.RunId);
    }

    /// <summary>The first change of a session lifts Windows' limit for restore points too: that is on the Changes page, so it is in the history.</summary>
    [Fact]
    public async Task TheRestorePointLimitBelongsToTheRunThatLiftedIt()
    {
        _fx.RestorePoints.Enabled = true;
        var session = Session(Recorder());
        await session.ApplyAsync(Test("a"), Facts(), Options, () => RestorePointChoice.Continue);
        await session.ApplyAsync(Test("b"), Facts(), Options, () => RestorePointChoice.Continue);
        var runs = HistoryRuns.From(_store.Read());
        Assert.Equal([TweakEngine.RestorePointFrequencyTweak, "test.a"], runs[1].Records.Cast<ChangeRecord>().Select(r => r.Tweak));
        Assert.Equal(runs[1].Id, _fx.Store.Get(TweakEngine.RestorePointFrequencyTweak)!.RunId);
        Assert.Equal("test.b", Assert.IsType<ChangeRecord>(Assert.Single(runs[0].Records)).Tweak);
    }

    [Fact]
    public async Task UndosAreRecordedAndAHoldIsOneRun()
    {
        var session = Session(Recorder());
        await session.ApplyBatchAsync([Test("a"), Test("b"), Test("c")], Facts(), Options, () => RestorePointChoice.Continue);
        await session.ExclusiveAsync(async () =>
        {
            await session.UndoAsync(Test("a"));
            await session.UndoAsync(Test("b"));
            // Nothing was changed for this one, so nothing is undone.
            await session.UndoAsync(Test("never applied"));
        });
        await session.UndoAllAsync();
        var runs = HistoryRuns.From(_store.Read());
        Assert.Equal(3, runs.Count);
        Assert.Equal(["test.a", "test.b"], runs[1].Records.Cast<UndoRecord>().Select(r => r.Tweak));
        Assert.Equal("test.c", Assert.IsType<UndoRecord>(Assert.Single(runs[0].Records)).Tweak);
    }

    /// <summary>An import takes the lock once per part; opened around them, the run holds all of it, and what a page does outside the engine.</summary>
    [Fact]
    public async Task ARunAroundSeveralHoldsKeepsThemTogether()
    {
        var history = Recorder();
        var session = Session(history);
        using (history.BeginRun(HistorySource.CommandLine))
        {
            await session.ApplyAsync(Test("a"), Facts(), Options, () => RestorePointChoice.Continue);
            await session.ExclusiveAsync(() => Task.Run(() => history.AppRemoved("Contoso.App")));
        }
        await session.ExclusiveAsync(() => Task.Run(() => history.CleanedUp(5, "cleanup.userTemp")));
        var runs = HistoryRuns.From(_store.Read());
        Assert.Equal(2, runs.Count);
        Assert.Equal(HistorySource.CommandLine, runs[1].Source);
        Assert.Equal([HistoryKind.Change, HistoryKind.AppRemoved], runs[1].Records.Select(HistoryRuns.KindOf));
        Assert.Equal(HistorySource.Window, runs[0].Source);
    }

    /// <summary>A task a run started and that goes on after it (the rescan after a change) is not part of it any more.</summary>
    [Fact]
    public async Task ATaskThatOutlivesItsRunIsNotInIt()
    {
        var history = Recorder();
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task late;
        string id;
        using (history.BeginRun(HistorySource.CommandLine))
        {
            id = history.RunId;
            late = Task.Run(async () =>
            {
                await ended.Task;
                history.ProgramUninstalled("Contoso Tool");
            });
        }
        ended.SetResult();
        await late;
        var record = Only<ProgramUninstalledRecord>();
        Assert.NotEqual(id, record.Run);
        Assert.Equal(HistorySource.Window, record.Source);
    }

    private void ResetByUpdate(string name)
    {
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Key, name);
        var backup = _fx.Store.Get("test." + name)!;
        backup.AppliedOnVersion = "26100.1";
        _fx.Store.Save(backup);
    }

    /// <summary>The sign-in task's run says so, and the change stays in the group it was made in ("Undo this group" still finds it).</summary>
    [Fact]
    public async Task WhatTheTaskAppliesAgainIsItsOwnKind()
    {
        var history = Recorder();
        var session = Session(history);
        await session.ApplyAsync(Test("a"), Facts(), Options, () => RestorePointChoice.Continue);
        var made = _fx.Store.Get("test.a")!.RunId;
        ResetByUpdate("a");
        // The run makes a restore point and lifts the limit for it: that is a change of its own, not one Windows had reset.
        _fx.RestorePoints.Enabled = true;
        BatchOutcome outcome;
        using (history.BeginRun(HistorySource.SignInTask))
            outcome = await new ChangeSession(new TweakEngine(_fx.Context, _fx.Store, _fx.RestorePoints, "test", 26300), _fx.RestorePoints, _fx.ChangeLock, history).ReapplyResetAsync(new PcSnapshot(Facts(), [], new HashSet<string>(), []));
        Assert.Equal(1, outcome.Applied);
        var again = Only<ReapplyRecord>();
        Assert.Equal(("test.a", HistorySource.SignInTask), (again.Tweak, again.Source));
        Assert.NotEqual(made, again.Run);
        Assert.Equal(["test.a", TweakEngine.RestorePointFrequencyTweak], _store.Read().OfType<ChangeRecord>().Select(r => r.Tweak));
        Assert.Equal(made, _fx.Store.Get("test.a")!.RunId);
    }

    /// <summary>A change that fails at every sign-in is recorded once per Windows version, not once a day.</summary>
    [Fact]
    public void AFailureThatRepeatsAtEverySignInIsOneRecord()
    {
        static void Fail(HistoryRecorder history)
        {
            using var run = history.BeginRun(HistorySource.SignInTask);
            history.Applied([(Test("a"), new ApplyResult(ApplyOutcome.Failed, [], "access denied"))], again: true);
        }
        Fail(Recorder());
        Fail(Recorder());
        Assert.Equal("access denied", Only<ReapplyRecord>().Error);
        Fail(Recorder(windows: "26300.9711"));
        Assert.Equal(2, _store.Read().Count);
    }

    /// <summary>
    /// The first start of the version that keeps a history: it begins with what the backups know, the active changes and the
    /// undone ones, and not with changes that failed and were rolled back.
    /// </summary>
    [Fact]
    public async Task TheHistoryBeginsWithTheBackups()
    {
        async Task Apply(string name) => await _fx.Engine.ApplyAsync(Test(name, subject: "Subject " + name), Facts(), Options);
        await Apply("active");
        await Apply("undone");
        _fx.Engine.Revert(Test("undone"));
        // Rolled back: archived without a value that was ever applied.
        _fx.Store.Save(new TweakBackup { TweakId = "test.failed", Entries = [new BackupEntry { TargetKey = "reg:x", Description = "x", Original = new StoredValue(false, null, null) }] });
        _fx.Store.Archive("test.failed");

        var history = Recorder(seed: true);
        history.Prepare();
        var records = _store.Read().Cast<TweakRecord>().ToList();
        Assert.Equal(["test.active", "test.undone"], records.OfType<ChangeRecord>().Select(r => r.Tweak).Order());
        Assert.Equal("test.undone", Assert.Single(records.OfType<UndoRecord>()).Tweak);
        Assert.All(records, r => Assert.Equal((HistorySource.Backups, "test"), (r.Source, r.App)));
        Assert.Contains(records, r => r.Subject == "Subject active");
        // Applied within a minute: one group.
        Assert.Single(records.OfType<ChangeRecord>().Select(r => r.Run).Distinct());

        // Once only, and the version in the backups is no update of Tunero.
        Recorder(seed: true).Prepare();
        history.ProgramUninstalled("Contoso Tool");
        Assert.Equal(records.Count + 1, _store.Read().Count);
    }

    /// <summary>
    /// Two accounts used Tunero before it kept a history. Each one's start brings its own changes, once; what concerns the
    /// whole PC and what was undone is there from the first start on. After Delete history nothing of it comes back, also
    /// not for an account that starts Tunero for the first time then.
    /// </summary>
    [Fact]
    public void EveryAccountsOlderChangesAreTakenOverOnce()
    {
        const string first = "S-1-5-21-1-1-1-1001", second = "S-1-5-21-1-1-1-1002", third = "S-1-5-21-1-1-1-1003";
        BackupStore Backups(string sid) => new(_fx.BackupRoot, secure: false, userSid: sid);
        void Changed(string sid, string name, bool perUser = true, bool undone = false)
        {
            var at = _now.AddDays(-30);
            Backups(sid).Save(new TweakBackup
            {
                TweakId = "test." + name, Created = at, LastApplied = at, AppVersion = "1.8.5",
                Entries = [new BackupEntry { TargetKey = perUser ? $"reg:user:{name}" : $"reg:machine:{name}", Description = name, Original = StoredValue.Missing, Applied = new StoredValue(true, "dword", "1") }],
            });
            if (undone) Backups(sid).Archive("test." + name);
        }
        void Start(string sid) => new HistoryRecorder(_store, "2.0.0", "26300.9550", sid, () => HistorySeed.Read(Backups(sid), _fx.Engine.Resolve), () => _now).Prepare();
        List<string> Taken() => [.. _store.Read().Cast<TweakRecord>().Select(r => $"{r.Tweak[5..]} {(r is UndoRecord ? "undone" : "changed")} {(r.Account is null ? "PC" : r.Account == HistoryRecorder.AccountOf(first) ? "first" : "second")}").Order(StringComparer.Ordinal)];

        Changed(first, "a");
        Changed(first, "whole", perUser: false);
        Changed(second, "b");
        Changed(second, "c", undone: true);
        Changed(third, "d");

        Start(first);
        Start(first);
        Assert.Equal(["a changed first", "c changed second", "c undone second", "whole changed PC"], Taken());
        Start(second);
        Start(second);
        Start(first);
        Assert.Equal(["a changed first", "b changed second", "c changed second", "c undone second", "whole changed PC"], Taken());

        _store.Clear();
        Start(second);
        Start(third);
        Assert.Empty(_store.Read());
    }

    /// <summary>Started by a change instead of the window (a command line run): the change is in it once, not a second time from its new backup.</summary>
    [Fact]
    public async Task AChangeThatStartsTheHistoryIsInItOnce()
    {
        await Session(Recorder(seed: true)).ApplyAsync(Test("a"), Facts(), Options, () => RestorePointChoice.Continue);
        Assert.Equal(HistorySource.Window, Only<ChangeRecord>().Source);
    }

    [Fact]
    public void AnUpdateOfTuneroIsRecordedBeforeTheFirstRecordOfTheNewVersion()
    {
        Recorder().CleanedUp(1, "x");
        var after = Recorder(app: "2.1.0");
        after.CleanedUp(2, "x");
        after.CleanedUp(3, "x");
        Assert.Equal([HistoryKind.Cleanup, HistoryKind.Updated, HistoryKind.Cleanup, HistoryKind.Cleanup], _store.Read().Select(HistoryRuns.KindOf));
        Assert.Equal(("2.0.0", "2.1.0"), (Only<UpdatedRecord>().From, Only<UpdatedRecord>().To));
    }

    private static ScanRecord Scan(long free = 500L << 30, FindingStatus xmp = FindingStatus.Ok) => new()
    {
        Profile = "gaming", Score = 90, Results = [new ResultEntry("A.xmp", xmp)],
        Facts = new ScanFacts { Volumes = [new VolumeFact(@"C:\", 1000L << 30, free)] },
    };

    /// <summary>One scan a day, and another one when something is different: not one per press of F5.</summary>
    [Fact]
    public void AScanIsRecordedWhenItDiffersOrADayBegan()
    {
        var history = Recorder();
        int Scans() => _store.Read().OfType<ScanRecord>().Count();
        history.Scanned(Scan());
        history.Scanned(Scan(free: 499L << 30));
        Assert.Equal(1, Scans());
        history.Scanned(Scan(free: 480L << 30));
        Assert.Equal(2, Scans());
        history.Scanned(Scan(free: 480L << 30, xmp: FindingStatus.Problem));
        Assert.Equal(3, Scans());
        _now = _now.AddDays(1);
        history.Scanned(Scan(free: 480L << 30, xmp: FindingStatus.Problem));
        Assert.Equal(4, Scans());
    }

    /// <summary>Another account's scan has other sign-in programs: it is no earlier visit of this one.</summary>
    [Fact]
    public void TheLastScanIsThisAccounts()
    {
        var other = new HistoryRecorder(_store, "2.0.0", "26300.9550", "S-1-5-21-9-9-9-1002", now: () => _now);
        other.Scanned(Scan());
        var history = Recorder();
        Assert.Null(history.LastScan(_store.Read()));
        history.Scanned(Scan());
        Assert.Equal(history.Account, history.LastScan(_store.Read())!.Account);
        Assert.Equal(2, _store.Read().Count);
    }

    /// <summary>The record of a real scan: every check but the passing ones, the facts of the hardware, and nobody's name.</summary>
    [Fact]
    public void AScanRecordHoldsTheFactsAndNoNames()
    {
        var pc = SamplePcs.All["nvidiaDesktop"];
        var findings = new ScanService(Catalog.CatalogData.Current, _fx.Registry, _fx.Bcd.CurrentValues, today: () => SamplePcs.Today).Evaluate(pc);
        var usage = Catalog.CatalogData.Current.Profiles.Get("gaming");
        var scan = ScanRecord.From(pc, findings, usage, 71, ["b", "a"],
            ["Steam", $"ZoomUpdateTaskUser-{Sid}", "Updater{8A69D345-D564-463C-AFF1-A69D9E530F96}", "steam"]);
        Assert.Equal(("gaming", 71), (scan.Profile, scan.Score));
        Assert.Equal(["Steam", "Updater", "ZoomUpdateTaskUser"], scan.Facts.Startup);
        Assert.Equal(["a", "b"], scan.Facts.Changes);
        Assert.Equal(findings.Count(f => !ScanRecord.Passing.Contains(f.Id)), scan.Results.Count);
        Assert.Equal(pc.Displays!.Count, scan.Facts.Displays!.Count);
        Assert.NotNull(scan.Facts.Memory);
        Assert.All(scan.Facts.Graphics!, g => Assert.NotEmpty(g.Driver));
        var text = JsonSerializer.Serialize<HistoryRecord>(scan, HistoryStore.Json);
        Assert.DoesNotContain("S-1-5", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Player", text, StringComparison.Ordinal);
        Assert.True(scan.SameAs(ScanRecord.From(pc, findings, usage, 71, ["a", "b"], ["Steam", "Updater", "ZoomUpdateTaskUser"])));
        // A part that could not be read is left out, not zero.
        var bare = ScanRecord.From(new HardwareProfile { Os = pc.Os }, [], usage, 100, [], null);
        Assert.Null(bare.Facts.Displays);
        Assert.Null(bare.Facts.Startup);
        Assert.Null(bare.Facts.Memory);
    }
}
