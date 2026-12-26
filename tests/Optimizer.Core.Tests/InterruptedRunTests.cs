using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// A run that a crash or a power loss cut off is found at the next start, with what is done and what is not
/// (<see cref="RunJournal"/>), and undo says when a restart or a sign-out is still needed.
/// </summary>
public sealed class InterruptedRunTests : IDisposable
{
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false);
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };

    private readonly EngineFixture _fx = new();
    private readonly ChangeSession _session;

    public InterruptedRunTests() => _session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock);

    public void Dispose() => _fx.Dispose();

    private static TweakDefinition Tweak(string id, bool restart = false, bool signOut = false, params TweakAction[] more) => new()
    {
        Id = id, Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] }, Restart = restart, SignOut = signOut,
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = @"SOFTWARE\PCOTest\Run", Name = id, Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(1) }, .. more],
    };

    private static readonly TweakDefinition[] Set = [Tweak("test.a"), Tweak("test.b"), Tweak("test.c")];

    /// <summary>Reads the note as it is on the disk at one step, to put it back later: the process ended there.</summary>
    private sealed class CutAt(int at, string file) : IProgress<BatchStep>
    {
        public string? Note { get; private set; }

        public void Report(BatchStep value)
        {
            if (value.Done == at && !value.RestorePoint) Note = File.ReadAllText(file);
        }
    }

    private string Note => Path.Combine(_fx.BackupRoot, RunJournal.FileName);

    [Fact]
    public async Task ARunThatEndsLeavesNoNote()
    {
        await _session.ApplyBatchAsync(Set, Facts, Options, () => RestorePointChoice.Continue);
        Assert.False(File.Exists(Note));
        await _session.UndoAllAsync();
        Assert.False(File.Exists(Note));
        Assert.Null(_session.InterruptedRun());
    }

    /// <summary>
    /// Windows keeps registry writes in memory for some seconds, and a record is a file: at a power loss the record would be
    /// ahead of the registry. An undone change would be in place without a backup to undo it with.
    /// </summary>
    [Fact]
    public async Task TheRegistryIsOnTheDiskBeforeTheRecordSaysDone()
    {
        // The value in the registry and whether the backup says that it was applied; the run's other change (the restore point limit) has no backup of test.a.
        var seen = new List<(string? Value, bool SaidApplied)>();
        _fx.Registry.Flushing = () =>
        {
            if (_fx.Store.Get("test.a") is { } backup) seen.Add((Value("test.a"), backup.Entries[0].Applied is not null));
        };

        await _session.ApplyBatchAsync([Set[0]], Facts, Options, () => RestorePointChoice.Continue);
        Assert.Equal([("1", false)], seen);
        Assert.NotNull(_fx.Store.Get("test.a")!.Entries[0].Applied);

        seen.Clear();
        await _session.UndoAllAsync();
        Assert.Equal((null, true), seen[^1]);
        Assert.Null(_fx.Store.Get("test.a"));

        // The second action fails: what the first wrote is put back, and only then does the backup go.
        seen.Clear();
        var fails = Tweak("test.a", more: new ServiceAction { Name = "Refuses", StartType = ServiceStart.Disabled });
        _fx.Services.Start["Refuses"] = ServiceStart.Automatic;
        _fx.Services.FailOnWrite.Add("Refuses");
        Assert.Equal(ApplyOutcome.Failed, (await _fx.Engine.ApplyAsync(fails, Facts, Options)).Outcome);
        Assert.Equal([(null, false)], seen);
        Assert.Null(_fx.Store.Get("test.a"));
    }

    private string? Value(string name) => RegistryValue.Read(_fx.Registry, Hive.Machine, @"SOFTWARE\PCOTest\Run", name) is { Existed: true } v ? v.Data : null;

    [Fact]
    public async Task ACutOffRunSaysWhatIsDone()
    {
        var cut = new CutAt(1, Note);
        await _session.ApplyBatchAsync(Set, Facts, Options, () => RestorePointChoice.Continue, cut);
        _fx.Engine.Revert(Set[1]);
        _fx.Engine.Revert(Set[2]);
        File.WriteAllText(Note, cut.Note);

        var run = _session.InterruptedRun()!;
        Assert.Equal((RunKind.Apply, 3), (run.Kind, run.Total));
        Assert.Equal(["test.a"], run.Done.Select(c => c.TweakId));
        Assert.Equal(["test.b", "test.c"], run.NotDone.Select(c => c.TweakId));
        Assert.Null(run.HalfDone);
        // Built at run time: the note has what it takes to finish it.
        Assert.All(run.NotDone, c => Assert.NotNull(c.Definition));

        // It is named until the user decided, also after another run.
        await _session.UndoAsync(Set[0]);
        Assert.Equal(2, _session.InterruptedRun()!.NotDone.Count);
        _session.DismissInterruptedRun();
        Assert.Null(_session.InterruptedRun());
    }

    /// <summary>
    /// Before a window opens, the re-apply task or a command line run changes something else: its note must not replace the
    /// one of the run that was cut off.
    /// </summary>
    [Fact]
    public async Task TheNextRunKeepsTheNoteOfACutOffOne()
    {
        var cut = new CutAt(1, Note);
        await _session.ApplyBatchAsync(Set, Facts, Options, () => RestorePointChoice.Continue, cut);
        _fx.Engine.Revert(Set[1]);
        _fx.Engine.Revert(Set[2]);
        File.WriteAllText(Note, cut.Note);

        await _session.ApplyAsync(Tweak("test.d"), Facts, Options, () => RestorePointChoice.Continue);
        Assert.False(File.Exists(Note));
        Assert.Equal(["test.b", "test.c"], _session.InterruptedRun()!.NotDone.Select(c => c.TweakId));
    }

    /// <summary>Cut off after the originals were saved and before the values were noted: Windows reset nothing there.</summary>
    [Fact]
    public async Task TheChangeItWasCutOffInIsNotResetByWindows()
    {
        var cut = new CutAt(1, Note);
        await _session.ApplyBatchAsync(Set[..2], Facts, Options, () => RestorePointChoice.Continue, cut);
        var backup = _fx.Store.Get("test.b")!;
        backup.Entries[0].Applied = null;
        _fx.Store.Save(backup);
        RegistryValue.Delete(_fx.Registry, Hive.Machine, @"SOFTWARE\PCOTest\Run", "test.b");
        File.WriteAllText(Note, cut.Note);

        Assert.Equal("test.b", _session.InterruptedRun()!.HalfDone!.TweakId);
        Assert.Equal(TweakState.NotApplied, _fx.Engine.DetectState(Set[1], Facts));
        Assert.Empty(_fx.Engine.CheckDrift(Facts));
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(Set[1], Facts, Options)).Outcome);
        Assert.True(_fx.Engine.Revert(Set[1]).Success);
    }

    [Fact]
    public async Task ACutOffUndoSaysWhatIsLeft()
    {
        await _session.ApplyBatchAsync(Set, Facts, Options, () => RestorePointChoice.Continue);
        var cut = new CutAt(1, Note);
        await _session.UndoSetAsync([Set[2], Set[1], Set[0]], cut);
        await _fx.Engine.ApplyAsync(Set[0], Facts, Options);
        File.WriteAllText(Note, cut.Note);
        var run = _session.InterruptedRun()!;
        Assert.Equal((RunKind.Undo, 2), (run.Kind, run.Done.Count));
        Assert.Equal(["test.a"], run.NotDone.Select(c => c.TweakId));
    }

    [Fact]
    public async Task ARunOfAnotherTuneroIsNotCutOff()
    {
        var cut = new CutAt(1, Note);
        await _session.ApplyBatchAsync(Set, Facts, Options, () => RestorePointChoice.Continue, cut);
        await _session.UndoAllAsync();
        File.WriteAllText(Note, cut.Note);
        _fx.ChangeLock.HeldByOther = true;
        Assert.Null(_session.InterruptedRun());
        Assert.True(File.Exists(Note));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"Format\": 99, \"Changes\": [] }")]
    [InlineData("{ \"Kind\": \"other\" }")]
    public void ANoteThatCannotBeReadIsPassedOver(string text)
    {
        File.WriteAllText(Note, text);
        Assert.Null(_session.InterruptedRun());
        Assert.Null(_session.InterruptedRun());
    }

    // ---------------- undo and the restart ----------------

    [Fact]
    public async Task UndoOfAChangeThatNeedsARestartWaitsForIt()
    {
        var boot = DateTimeOffset.Now.AddDays(-1);
        _fx.Engine.BootTime = () => boot;
        var t = Tweak("test.boot", restart: true);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        boot = DateTimeOffset.Now;
        await Task.Delay(20);
        Assert.Equal(TweakState.Applied, _fx.Engine.DetectState(t, Facts));

        Assert.True((await _session.UndoAsync(t)).Restart);
        Assert.Equal(TweakState.UndoPendingRestart, _fx.Engine.DetectState(t, Facts));
        // After the restart it is simply off, and the record is gone.
        boot = DateTimeOffset.Now.AddSeconds(1);
        Assert.Equal(TweakState.NotApplied, _fx.Engine.DetectState(t, Facts));
        Assert.Null(_fx.Store.GetPendingUndo(t.Id));
    }

    [Fact]
    public async Task UndoneBeforeTheRestartNeedsNone()
    {
        var t = Tweak("test.boot", restart: true);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.False((await _session.UndoAsync(t)).Restart);
        Assert.Equal(TweakState.NotApplied, _fx.Engine.DetectState(t, Facts));
    }

    /// <summary>Windows started with the value and runs with it all along: put back it needs no restart, taken away again it still does.</summary>
    [Fact]
    public async Task AppliedAgainBeforeTheRestartIsOnAgain()
    {
        var boot = DateTimeOffset.Now.AddDays(-1);
        _fx.Engine.BootTime = () => boot;
        var t = Tweak("test.boot", restart: true);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        boot = DateTimeOffset.Now;
        await Task.Delay(20);
        await _session.UndoAsync(t);
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(t, Facts, Options)).Outcome);
        Assert.Equal(TweakState.Applied, _fx.Engine.DetectState(t, Facts));

        Assert.True((await _session.UndoAsync(t)).Restart);
        Assert.Equal(TweakState.UndoPendingRestart, _fx.Engine.DetectState(t, Facts));
    }

    /// <summary>An update took the value back and Windows started without it: undone and put back since, it still waits for the restart.</summary>
    [Fact]
    public async Task AppliedAgainAfterAResetStillWaitsForTheRestart()
    {
        var boot = DateTimeOffset.Now.AddDays(-1);
        _fx.Engine.BootTime = () => boot;
        var t = Tweak("test.boot", restart: true);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        var action = Assert.Single(_fx.Engine.Expand(t));
        action.Restore(_fx.Context, _fx.Store.Get(t.Id)!.Entries[0].Original);
        boot = DateTimeOffset.Now;
        await Task.Delay(20);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Equal(TweakState.PendingRestart, _fx.Engine.DetectState(t, Facts));

        await _session.UndoAsync(t);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Equal(TweakState.PendingRestart, _fx.Engine.DetectState(t, Facts));
    }

    [Fact]
    public async Task UndoSaysThatASignOutIsNeeded()
    {
        var t = Tweak("test.signOut", signOut: true);
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.True((await _session.UndoAsync(t)).SignOut);
        // Changed since by the user: nothing was put back, so nothing waits.
        await _fx.Engine.ApplyAsync(t, Facts, Options);
        RegistryValue.Write(_fx.Registry, Hive.Machine, @"SOFTWARE\PCOTest\Run", t.Id, "dword", "9");
        Assert.False((await _session.UndoAsync(t)).SignOut);
    }
}
