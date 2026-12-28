using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.History;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// The search for the change a problem came together with (<see cref="CulpritSearch"/>): every way through it, also a
/// restart in the middle, a step cut off by a crash and a change that cannot be turned on again. Whatever happens, the
/// backups keep the first originals, and cancelling ends in the state before the search.
/// </summary>
public sealed class CulpritSearchTests : IDisposable
{
    private const string Key = @"SOFTWARE\PCOTest\Search";
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false);
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };

    private readonly EngineFixture _fx = new();
    private readonly HistoryStore _historyFile;
    private readonly ChangeSession _session;
    private DateTimeOffset _boot = DateTimeOffset.Now.AddDays(-1);

    public CulpritSearchTests()
    {
        _historyFile = new HistoryStore(Path.Combine(_fx.BackupRoot, "history.jsonl"), secure: false);
        _session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock, new HistoryRecorder(_historyFile, "test", "26300.1"));
        _fx.Engine.BootTime = () => _boot;
    }

    public void Dispose() => _fx.Dispose();

    private static TweakDefinition Tweak(string id, params TweakAction[] actions) => new()
    {
        Id = id, Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] }, Actions = [.. actions],
    };

    private static RegistryAction Reg(string name, int value = 1) => new()
    {
        Hive = Hive.Machine, Path = Key, Name = name, Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(value),
    };

    private async Task Apply(TweakDefinition t) => Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(t, Facts, Options)).Outcome);

    /// <summary>Changes t0, t1, ...; every second one replaces a value that was there before.</summary>
    private async Task Changes(int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (i % 2 == 0) RegistryValue.Write(_fx.Registry, Hive.Machine, Key, $"v{i}", "dword", "7");
            await Apply(Tweak($"test.t{i}", Reg($"v{i}")));
        }
    }

    private string? Value(string name) => RegistryValue.Read(_fx.Registry, Hive.Machine, Key, name) is { Existed: true } v ? v.Data : null;

    private bool IsOn(int i) => Value($"v{i}") == "1";

    /// <summary>Every backup file with its content.</summary>
    private Dictionary<string, string> Backups() => Directory.EnumerateFiles(_fx.Store.BackupFolder, "*.json").ToDictionary(f => Path.GetFileName(f), File.ReadAllText);

    private SearchState? OnDisk => CulpritSearch.Load(_fx.Store);

    private Task<SearchStep> Start(Symptom? symptom = null) => _session.SearchAsync(s => s.Start(symptom));
    private Task<SearchStep> Answer(bool gone) => _session.SearchAsync(s => s.Answer(gone));

    /// <summary>
    /// A power setting has one number for mains and one for battery, and a change can write only one of them. The other one
    /// changed since: the search left the change out, so it could not find it.
    /// </summary>
    [Fact]
    public async Task AChangeForMainsIsSearchedAlsoWhenTheBatteryValueChangedSince()
    {
        PowerSettingAction Power(uint? ac, uint? dc) => new() { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = ac, Dc = dc };
        await Apply(Tweak("test.mains", Power(2, null)));
        await Apply(Tweak("test.battery", Power(null, 0)));
        await Apply(Tweak("test.other", Reg("other")));
        var power = _fx.Power;
        var key = (FakePower.Balanced, FakePowerSettings.Processor, FakePowerSettings.Boost);
        (uint?, uint?) Now() => (power.ReadAc(key.Item1, key.Item2, key.Item3), power.ReadDc(key.Item1, key.Item2, key.Item3));
        Assert.Equal((2u, 0u), Now());

        await Start();
        Assert.Equal(["test.battery", "test.mains", "test.other"], OnDisk!.Items.Select(i => i.TweakId).Order());
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal((2u, 0u), Now());

        // The battery value is the user's own by now: the change for mains is searched all the same, and leaves it alone.
        power.WriteDc(key.Item1, key.Item2, key.Item3, 1);
        await Start();
        Assert.Equal(["test.mains", "test.other"], OnDisk!.Items.Select(i => i.TweakId).Order());
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal((2u, 1u), Now());
    }

    public static TheoryData<int, int> EveryCulprit()
    {
        var data = new TheoryData<int, int>();
        foreach (var count in new[] { 1, 2, 3, 5, 8, 9 })
            for (var culprit = 0; culprit < count; culprit++) data.Add(count, culprit);
        return data;
    }

    [Theory, MemberData(nameof(EveryCulprit))]
    public async Task TheAnswersLeadToTheChange(int count, int culprit)
    {
        await Changes(count);
        var before = Backups();
        var step = await Start();
        var most = step.State!.QuestionsLeft;
        Assert.Equal(1 + (int)Math.Ceiling(Math.Log2(count)), most);
        Assert.All(Enumerable.Range(0, count), i => Assert.False(IsOn(i)));

        var asked = 0;
        while (step.State!.Phase != SearchPhase.Found)
        {
            Assert.True(++asked <= most);
            step = await Answer(gone: !IsOn(culprit));
        }
        Assert.Equal([$"test.t{culprit}"], step.State.Suspects);
        // It is off, everything else is on again, and no backup was written.
        Assert.All(Enumerable.Range(0, count), i => Assert.Equal(i != culprit, IsOn(i)));
        Assert.Equal(before, Backups());

        var end = await _session.SearchAsync(s => s.KeepOff());
        Assert.Null(end.State);
        Assert.Equal(SearchEnd.KeptOff, end.End);
        Assert.Null(OnDisk);
        Assert.Equal(culprit % 2 == 0 ? "7" : null, Value($"v{culprit}"));
        before.Remove($"test.t{culprit}.json");
        Assert.Equal(before, Backups());
        var undone = Assert.IsType<UndoRecord>(Assert.Single(_historyFile.Read()));
        Assert.Equal(($"test.t{culprit}", HistoryResult.Done), (undone.Tweak, undone.Result));
        // The rest can be undone as ever, to the first originals.
        Assert.All(_fx.Engine.RevertAll(), r => Assert.True(r.Result.Success));
        Assert.All(Enumerable.Range(0, count), i => Assert.Equal(i % 2 == 0 ? "7" : null, Value($"v{i}")));
    }

    /// <summary>A step is noted as done only once the registry is on the disk (<see cref="IRegistryRoots.Flush"/>).</summary>
    [Fact]
    public async Task AStepIsOnTheDiskBeforeItsNote()
    {
        await Changes(3);
        var seen = new List<(bool On, bool Switching)>();
        _fx.Registry.Flushing = () => seen.Add((IsOn(0), OnDisk!.Switching));
        await Start();
        Assert.Equal([(false, true)], seen);
        Assert.False(OnDisk!.Switching);
        seen.Clear();
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal([(true, true)], seen);
    }

    [Fact]
    public async Task StillThereWithEverythingOffIsNotTunero()
    {
        await Changes(4);
        var before = Backups();
        await Start();
        var end = await Answer(gone: false);
        Assert.Equal(SearchEnd.NotTunero, end.End);
        Assert.Null(OnDisk);
        Assert.All(Enumerable.Range(0, 4), i => Assert.True(IsOn(i)));
        Assert.Equal(before, Backups());
        Assert.Empty(_historyFile.Read());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task CancelEndsInTheStateBefore(int answers)
    {
        await Changes(7);
        // Two the user or Windows changed since: they stay as they are the whole time.
        RegistryValue.Write(_fx.Registry, Hive.Machine, Key, "v3", "dword", "5");
        RegistryValue.Delete(_fx.Registry, Hive.Machine, Key, "v4");
        var before = Backups();
        var step = await Start();
        Assert.Equal(["test.t3", "test.t4"], step.State!.LeftOut.Where(l => l.Reason == LeftOutReason.NotInPlace).Select(l => l.TweakId).Order());
        for (var i = 0; i < answers; i++) step = await Answer(gone: !IsOn(6));
        Assert.Equal(("5", null), (Value("v3"), Value("v4")));
        var end = await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(SearchEnd.Cancelled, end.End);
        Assert.Null(OnDisk);
        Assert.Equal(["1", "1", "1", "5", null, "1", "1"], Enumerable.Range(0, 7).Select(i => Value($"v{i}")));
        Assert.Equal(before, Backups());
    }

    /// <summary>
    /// Windows keeps the time a startup program was switched off at in the same value. The search switches it off anew, at
    /// another time: undo took that for somebody else's value, left the program off and said it was undone.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStartupProgramIsOnAgainAfterASearchAndAnUndo(bool found)
    {
        const string approved = @"SOFTWARE\PCOTest\StartupApproved\Run";
        const string on = "020000000000000000000000";
        RegistryValue.Write(_fx.Registry, Hive.User, approved, "Steam", "binary", on);
        StoredValue Raw() => RegistryValue.Read(_fx.Registry, Hive.User, approved, "Steam");
        var off = Tweak("startup.off.steam", new Startup.StartupApprovedAction { Hive = Hive.User, Path = approved, Name = "Steam", Enabled = false });
        await Apply(off);
        var written = Raw().Data;
        await Start();
        Assert.Equal(on, Raw().Data);
        if (found)
        {
            for (var step = await Answer(gone: true); step.State!.Phase != SearchPhase.Found;) step = await Answer(gone: true);
            await _session.SearchAsync(s => s.TurnOn());
        }
        else await _session.SearchAsync(s => s.Cancel());
        Assert.False(Startup.StartupApprovedAction.IsEnabled(Raw()));
        Assert.NotEqual(written, Raw().Data);

        var result = await _session.UndoAsync(off);
        Assert.Equal((true, false), (result.Success, result.Kept));
        Assert.Empty(result.AlreadyRevertedByWindows);
        Assert.Equal(on, Raw().Data);
    }

    [Fact]
    public async Task TheFoundChangeCanGoOnAgain()
    {
        await Changes(2);
        var before = Backups();
        await Start();
        await Answer(gone: true);
        var step = await Answer(gone: true);
        Assert.Equal(SearchPhase.Found, step.State!.Phase);
        var end = await _session.SearchAsync(s => s.TurnOn());
        Assert.Equal(SearchEnd.TurnedOn, end.End);
        Assert.True(IsOn(0) && IsOn(1));
        Assert.Equal(before, Backups());
    }

    /// <summary>A restart ends the process between two steps: the next one reads the state from the disk.</summary>
    [Fact]
    public async Task ARestartInTheMiddleChangesNothing()
    {
        await Changes(5);
        await Start();
        await Answer(gone: true);
        var engine = new TweakEngine(_fx.Context, _fx.Store, _fx.RestorePoints, "test", 26300);
        var later = new ChangeSession(engine, _fx.RestorePoints, _fx.ChangeLock);
        // Off for the test is neither reset by Windows nor a change to apply again.
        Assert.Empty(engine.CheckDrift(Facts));
        Assert.All(Enumerable.Range(0, 5), i => Assert.Equal(IsOn(i) ? TweakState.Applied : TweakState.NotApplied, engine.DetectState(Tweak($"test.t{i}", Reg($"v{i}")), Facts)));
        SearchStep step;
        do step = await later.SearchAsync(s => s.Answer(!IsOn(3)));
        while (step.State!.Phase != SearchPhase.Found);
        Assert.Equal(["test.t3"], step.State.Suspects);
    }

    private sealed class PowerLoss(int at) : IProgress<BatchStep>
    {
        public void Report(BatchStep value)
        {
            if (value.Done == at) throw new OperationCanceledException("power loss");
        }
    }

    /// <summary>Cut off after some of the changes were switched, in the first step, a later one and the last.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 3)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    public async Task AStepThatWasCutOffGoesOn(int answers, int at)
    {
        await Changes(6);
        var before = Backups();
        if (answers == 0)
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() => _session.SearchAsync(s => s.Start(null, new PowerLoss(at))));
        }
        else
        {
            await Start();
            for (var i = 1; i < answers; i++) await Answer(!IsOn(5));
            await Assert.ThrowsAsync<OperationCanceledException>(() => _session.SearchAsync(s => s.Answer(!IsOn(5), new PowerLoss(at))));
        }
        Assert.True(OnDisk!.Switching);
        // What is switched is not known: nothing counts as reset, and no answer is taken.
        Assert.Empty(_fx.Engine.CheckDrift(Facts));
        Assert.True((await Answer(true)).State!.Switching);
        var step = await _session.SearchAsync(s => s.Continue());
        Assert.False(step.State!.Switching);
        while (step.State!.Phase != SearchPhase.Found) step = await Answer(!IsOn(5));
        Assert.Equal(["test.t5"], step.State.Suspects);
        Assert.Equal(5, Enumerable.Range(0, 6).Count(IsOn));
        Assert.Equal(before, Backups());
    }

    [Fact]
    public async Task AStepThatWasCutOffCanBeCancelled()
    {
        await Changes(6);
        var before = Backups();
        await Assert.ThrowsAsync<OperationCanceledException>(() => _session.SearchAsync(s => s.Start(null, new PowerLoss(3))));
        Assert.Equal(3, Enumerable.Range(0, 6).Count(IsOn));
        var end = await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(SearchEnd.Cancelled, end.End);
        Assert.Equal(6, Enumerable.Range(0, 6).Count(IsOn));
        Assert.Equal(before, Backups());
    }

    private static readonly Guid Own = Guid.Parse("11111111-2222-3333-4444-555555555555");

    /// <summary>A change that switches to a plan of the user's, which is deleted while it is off.</summary>
    private async Task<TweakDefinition> PlanChange()
    {
        _fx.Power.SchemeNames[Own] = "Mine";
        var t = Tweak("test.plan", new PowerSchemeAction { Activate = Own.ToString() });
        await Apply(t);
        return t;
    }

    [Fact]
    public async Task AChangeThatCannotBeTurnedOnAgainIsNamedAndKeepsItsBackup()
    {
        await Changes(2);
        await PlanChange();
        await Start();
        Assert.Equal(FakePower.Balanced, _fx.Power.Active);
        _fx.Power.SchemeNames.Remove(Own);

        var step = await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(SearchPhase.Ending, step.State!.Phase);
        Assert.Equal("test.plan", Assert.Single(step.State.Failed).Key);
        Assert.True(IsOn(0) && IsOn(1));
        Assert.NotNull(_fx.Store.Get("test.plan"));
        Assert.NotNull(OnDisk);

        // Still not: it stays with it.
        Assert.NotNull((await _session.SearchAsync(s => s.Continue())).State);
        _fx.Power.SchemeNames[Own] = "Mine";
        var end = await _session.SearchAsync(s => s.Continue());
        Assert.Equal((null, SearchEnd.Cancelled), (end.State, end.End));
        Assert.Equal(Own, _fx.Power.Active);
        Assert.Null(OnDisk);
    }

    [Fact]
    public async Task WhatCannotBeTurnedOnAgainCanBeUndoneForGood()
    {
        await Changes(2);
        await PlanChange();
        await Start();
        _fx.Power.SchemeNames.Remove(Own);
        await Answer(gone: false);
        var end = await _session.SearchAsync(s => s.KeepOff());
        Assert.Equal((null, SearchEnd.NotTunero), (end.State, end.End));
        Assert.Equal("test.plan", Assert.Single(end.Undone).Tweak.Id);
        Assert.Null(_fx.Store.Get("test.plan"));
        Assert.Equal(["test.t0", "test.t1"], _fx.Store.All().Select(b => b.TweakId).Where(id => id.StartsWith("test.", StringComparison.Ordinal)).Order());
    }

    /// <summary>It was off in the test like the half that was meant to be, so the answer counts for it too.</summary>
    [Fact]
    public async Task AChangeThatStaysOffMeanwhileIsJudgedByWhatItReallyIs()
    {
        await PlanChange(); // the oldest, so in the half that goes on again
        await Changes(3);
        await Start();
        _fx.Power.SchemeNames.Remove(Own);
        var step = await Answer(gone: true);
        Assert.Contains("test.plan", step.State!.Failed.Keys);
        // Gone: the plan can be it, although only the other half was meant to be off.
        while (step.State!.Phase != SearchPhase.Found) step = await Answer(gone: _fx.Power.Active != Own);
        Assert.Contains("test.plan", step.State.Suspects);
        // Kept off for good is only what was found.
        var end = await _session.SearchAsync(s => s.KeepOff());
        Assert.Null(end.State);
        Assert.Null(_fx.Store.Get("test.plan"));
    }

    [Fact]
    public async Task AFoundChangeIsDecidedApartFromOneThatFailed()
    {
        await PlanChange();
        await Changes(3);
        await Start();
        await Answer(gone: true); // t2 and t1 off, the plan and t0 on
        _fx.Power.SchemeNames.Remove(Own);
        var state = OnDisk!;
        Assert.Equal(["test.t1", "test.t2"], state.OffNow.Select(i => i.TweakId).Order());
        _fx.Power.SchemeNames[Own] = "Mine";
        var step = await Answer(gone: true);
        step = await Answer(gone: !IsOn(1));
        Assert.Equal(SearchPhase.Found, step.State!.Phase);
        Assert.Equal(["test.t1"], step.State.Suspects);
        Assert.Equal(Own, _fx.Power.Active);
    }

    [Fact]
    public async Task ChangesThatWriteOneValueStayTogether()
    {
        await Changes(3);
        // Two changes on one value, as versions before the conflict check could make them.
        await Apply(Tweak("test.a", new PowerSchemeAction { Activate = "highPerformance" }));
        _fx.Engine.Revert(Tweak("test.a"));
        var plan = await PlanChange();
        var twin = _fx.Store.Get(plan.Id)!;
        _fx.Store.Save(new TweakBackup { TweakId = "test.twin", Definition = twin.Definition!.Replace("test.plan", "test.twin"), Entries = twin.Entries, LastApplied = twin.LastApplied });
        var step = await Start();
        Assert.Equal(4, step.State!.Items.Select(i => i.Group).Distinct().Count());
        while (step.State!.Phase != SearchPhase.Found) step = await Answer(_fx.Power.Active != Own);
        Assert.Equal(["test.plan", "test.twin"], step.State.Suspects.Order());
    }

    /// <summary>The plan a change created is only switched away from: its settings would be lost with it.</summary>
    [Fact]
    public async Task ACreatedPowerPlanStaysUntilTheChangeIsUndone()
    {
        await Apply(Tweak("test.created", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Made" }));
        var made = _fx.Power.Active;
        await Start();
        Assert.Equal(FakePower.Balanced, _fx.Power.Active);
        Assert.True(_fx.Power.SchemeExists(made));
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(made, _fx.Power.Active);
        await Start();
        await Answer(gone: true);
        await _session.SearchAsync(s => s.KeepOff());
        Assert.False(_fx.Power.SchemeExists(made));
    }

    [Fact]
    public async Task WhatCannotBeTestedIsNamed()
    {
        await Changes(1);
        var permanent = new TweakDefinition
        {
            Id = "test.permanent", Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Reversibility = Reversibility.Permanent, Actions = [Reg("p")],
        };
        await Apply(permanent);
        File.WriteAllText(Path.Combine(_fx.Store.BackupFolder, "test.cut.json"), "{\"TweakId\":\"test.c");
        var state = (await Start()).State!;
        Assert.Equal([("test.cut", LeftOutReason.Unreadable), ("test.permanent", LeftOutReason.NoWayBack)], state.LeftOut.Select(l => (l.TweakId, l.Reason)).Order());
        Assert.Equal("1", Value("p"));
    }

    [Fact]
    public async Task WithNothingToTurnOffThereIsNoSearch()
    {
        Assert.Equal(SearchEnd.NothingToTest, (await Start()).End);
        Assert.Null(OnDisk);
    }

    /// <summary>What the symptom points to goes into the half that is tested first.</summary>
    [Fact]
    public async Task TheSymptomDecidesWhatIsTestedFirst()
    {
        var sound = new TweakDefinition
        {
            Id = "test.sound", Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            CanAffect = [Symptom.Sound], Actions = [Reg("sound")],
        };
        await Apply(sound); // the oldest
        await Changes(3);
        Assert.Equal("test.sound", (await Start(Symptom.Sound)).State!.Items[0].TweakId);
        await Answer(gone: true);
        Assert.Null(Value("sound"));
    }

    [Fact]
    public async Task NothingElseIsAppliedMeanwhile()
    {
        await Changes(2);
        await Start();
        var result = await _fx.Engine.ApplyAsync(Tweak("test.t0", Reg("v0")), Facts, Options);
        Assert.Equal("block.search", Assert.Single(result.Blocks!).ReasonKey);
        Assert.False(IsOn(0));
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(ApplyOutcome.NothingToDo, (await _fx.Engine.ApplyAsync(Tweak("test.t0", Reg("v0")), Facts, Options)).Outcome);
    }

    [Fact]
    public async Task ChangesUndoneMeanwhileLeaveTheSearch()
    {
        await Changes(3);
        await Start();
        await _session.UndoAsync(Tweak("test.t2", Reg("v2")));
        var step = await Answer(gone: true);
        Assert.DoesNotContain(step.State!.Items, i => i.TweakId == "test.t2");
        await _session.UndoAllAsync();
        Assert.Null(OnDisk);
        Assert.Equal(["7", null, "7"], Enumerable.Range(0, 3).Select(i => Value($"v{i}")));
    }

    /// <summary>
    /// An undo restores one value and fails at the other: the backup no longer has the restored original, so no later step of
    /// the search may write Tunero's value over it, neither when the next step fails too nor when it works again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUndoThatStoppedHalfwayKeepsWhatItRestored(bool failsAgain)
    {
        _fx.Services.Start["PcoSvc"] = ServiceStart.Automatic;
        RegistryValue.Write(_fx.Registry, Hive.Machine, Key, "v0", "dword", "7");
        var both = Tweak("test.t0", new ServiceAction { Name = "PcoSvc", StartType = ServiceStart.Disabled }, Reg("v0"));
        await Apply(both);
        await Apply(Tweak("test.t1", Reg("v1")));
        await Start();
        await Answer(gone: true); // t1, the newer one, stays off and t0 is on again
        Assert.Equal("1", Value("v0"));

        _fx.Services.FailOnWrite.Add("PcoSvc");
        Assert.False((await _session.UndoAsync(both)).Success);
        Assert.Equal("7", Value("v0"));

        if (!failsAgain) _fx.Services.FailOnWrite.Clear();
        await Answer(gone: false); // now t0 is to go off
        Assert.Equal("7", Value("v0"));
        if (OnDisk is not null) await _session.SearchAsync(s => s.Cancel());
        Assert.Null(OnDisk);
        Assert.Equal(("7", ServiceStart.Disabled), (Value("v0"), _fx.Services.Start["PcoSvc"]));

        _fx.Services.FailOnWrite.Clear();
        Assert.True(_fx.Engine.Revert(both).Success);
        Assert.Equal(("7", ServiceStart.Automatic), (Value("v0"), _fx.Services.Start["PcoSvc"]));
    }

    /// <summary>The backups of another account are not to be seen from here: its changes are not undone, only out of sight.</summary>
    [Fact]
    public async Task AnUndoOfAnotherAccountLeavesTheSearchAlone()
    {
        RegistryAction Own(string name) => new() { Hive = Hive.User, Path = Key, Name = name, Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(1) };
        (TweakEngine Engine, ChangeSession Session, BackupStore Store) As(string sid)
        {
            var store = new BackupStore(_fx.BackupRoot, secure: false, userSid: sid);
            var engine = new TweakEngine(_fx.Context, store, _fx.RestorePoints, "test", 26300);
            return (engine, new ChangeSession(engine, _fx.RestorePoints, _fx.ChangeLock, new HistoryRecorder(_historyFile, "test", "26300.1")), store);
        }
        var (first, second) = (As("S-1-5-21-1-1-1-1001"), As("S-1-5-21-1-1-1-1002"));
        await second.Engine.ApplyAsync(Tweak("test.second", Own("b")), Facts, Options);
        await second.Engine.ApplyAsync(Tweak("test.third", Own("c")), Facts, Options);
        await first.Engine.ApplyAsync(Tweak("test.first", Own("a")), Facts, Options);
        await first.Session.SearchAsync(s => s.Start(null));

        Assert.True((await second.Session.UndoAsync(Tweak("test.second", Own("b")))).Success);
        Assert.NotNull(CulpritSearch.Load(first.Store));
        await second.Session.UndoAllAsync();
        await second.Session.SearchAsync(s => s.Cancel());
        Assert.NotNull(CulpritSearch.Load(first.Store));

        await first.Session.SearchAsync(s => s.Cancel());
        Assert.Null(CulpritSearch.Load(first.Store));
        Assert.Equal("1", RegistryValue.Read(_fx.Registry, Hive.User, Key, "a").Data);
    }

    /// <summary>What the search asks or offers is about a change that is gone: there is nothing left to answer.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UndoingTheFoundChangeEndsTheSearch(bool all)
    {
        await Changes(3);
        var step = await Start();
        while (step.State!.Phase != SearchPhase.Found) step = await Answer(gone: !IsOn(1));
        if (all) await _session.UndoSetAsync([Tweak("test.t1", Reg("v1"))]);
        else await _session.UndoAsync(Tweak("test.t1", Reg("v1")));
        Assert.Null(OnDisk);
        Assert.True(IsOn(0) && IsOn(2));
        Assert.Equal(SearchEnd.Cancelled, (await _session.SearchAsync(s => s.TurnOn())).End);
        Assert.Equal(SearchEnd.Cancelled, (await _session.SearchAsync(s => s.KeepOff())).End);
    }

    /// <summary>The one change that could not be turned on again is undone on its own row: nothing else holds the search open.</summary>
    [Fact]
    public async Task UndoingWhatStayedOffEndsTheSearch()
    {
        await Changes(2);
        var plan = await PlanChange();
        await Start();
        _fx.Power.SchemeNames.Remove(Own);
        Assert.Equal(SearchPhase.Ending, (await _session.SearchAsync(s => s.Cancel())).State!.Phase);
        await _session.UndoAsync(plan);
        Assert.Null(OnDisk);
        Assert.False(_fx.Engine.SearchRuns);
    }

    /// <summary>A crash in the step that turns the others on again, then the found change is undone: they still come back.</summary>
    [Fact]
    public async Task WhatACutOffStepLeftOffStillComesBack()
    {
        await Changes(3);
        var step = await Start();
        while (step.State!.Phase != SearchPhase.Found) step = await Answer(gone: !IsOn(1));
        RegistryValue.Write(_fx.Registry, Hive.Machine, Key, "v0", "dword", "7");
        var file = Path.Combine(_fx.BackupRoot, CulpritSearch.FileName);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"Switching\": false", "\"Switching\": true"));
        Assert.True(OnDisk!.Switching);

        await _session.UndoAsync(Tweak("test.t1", Reg("v1")));
        Assert.NotNull(OnDisk);
        var end = await _session.SearchAsync(s => s.Continue());
        Assert.Equal((null, SearchEnd.Cancelled), (end.State, end.End));
        Assert.True(IsOn(0) && IsOn(2));
        Assert.Null(OnDisk);
    }

    /// <summary>
    /// Off in the search, but Windows still runs with it until the restart: an undo now finds the original in place, and only
    /// the search knows that the restart is still needed.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUndoDuringTheSearchStillAsksForTheRestart(bool all)
    {
        var t = new TweakDefinition
        {
            Id = "test.boot", Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Restart = true, Actions = [Reg("boot")],
        };
        await Apply(t);
        await Changes(1);
        _boot = DateTimeOffset.Now; // restarted since
        await Task.Delay(20);
        await Start();
        var result = all ? (await _session.UndoAllAsync()).Results.Single(r => r.Tweak.Id == t.Id).Result : await _session.UndoAsync(t);
        Assert.True(result is { Success: true, Restart: true });
        Assert.Empty(result.AlreadyRevertedByWindows);
        Assert.Null(_fx.Store.Get(t.Id));
        Assert.NotNull(_fx.Store.GetPendingUndo(t.Id));
        await _session.SearchAsync(s => s.Cancel());
    }

    /// <summary>
    /// A program that starts at sign-in, or no longer does, shows only after the next one whether it was the cause: the round asks
    /// for it. The change by itself asks for no sign-out.
    /// </summary>
    [Fact]
    public async Task AStartupProgramIsJudgedAfterTheNextSignIn()
    {
        var steam = StartupTweaks.Set(new StartupEntry(StartupKind.RunKey, "Steam", "steam.exe", null, "HKCU", Hive.User, true, "run:Steam")
            { Target = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" }, enabled: false)!;
        await Apply(steam);
        Assert.False(steam.SignOut);
        await Start();
        Assert.True(OnDisk!.WaitsForSignOut(_boot));
        Assert.False(OnDisk!.WaitsForRestart(_boot));
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(TweakState.Applied, _fx.Engine.DetectState(steam, Facts));
    }

    /// <summary>
    /// A change Windows takes over at the start: off and on again before a restart changes nothing, off and restarted does.
    /// </summary>
    [Fact]
    public async Task ARestartIsAskedForOnlyWhenOneIsNeeded()
    {
        var t = new TweakDefinition
        {
            Id = "test.boot", Category = "Test", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Restart = true, Actions = [Reg("boot")],
        };
        await Apply(t);
        _boot = DateTimeOffset.Now; // restarted since
        await Start();
        Assert.True(OnDisk!.WaitsForRestart(_boot));
        await _session.SearchAsync(s => s.Cancel());
        Assert.Equal(TweakState.Applied, _fx.Engine.DetectState(t, Facts));

        await Start();
        _boot = DateTimeOffset.Now.AddSeconds(1); // and now the restart it asked for
        Assert.False(OnDisk!.WaitsForRestart(_boot));
        _boot = DateTimeOffset.Now;
        await Task.Delay(20);
        var end = await _session.SearchAsync(s => s.Cancel());
        Assert.True(end.Restart);
        Assert.Equal(TweakState.PendingRestart, _fx.Engine.DetectState(t, Facts));
    }

    [Fact]
    public async Task ADamagedStateFileLosesNothing()
    {
        await Changes(2);
        await Start();
        File.WriteAllText(Path.Combine(_fx.BackupRoot, CulpritSearch.FileName), "{ \"Format\": 1, \"Items\": [");
        Assert.Null(OnDisk);
        // The backups still have every original, and the changes read as gone: they can be applied again or undone.
        Assert.Equal(2, _fx.Engine.CheckDrift(Facts).Count);
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(Tweak("test.t0", Reg("v0")), Facts, Options)).Outcome);
        Assert.True(_fx.Engine.Revert(Tweak("test.t0", Reg("v0"))).Success);
        Assert.Equal("7", Value("v0"));
    }
}
