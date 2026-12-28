using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Profiles;
using Optimizer.Core.Setups;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// Setups: a switch applies and undoes exactly the difference, what the user turned on alone stays, and making, changing,
/// importing or deleting a setup changes nothing on the PC.
/// </summary>
public sealed class SetupTests : IDisposable
{
    private const string Extensions = "explorer.fileExtensions", EndTask = "explorer.endTask", ThisPc = "office.launchToThisPc", Dark = "personalize.darkMode", Updates = "updates.qualityUpdatesWeekLater";

    private static readonly TweakCatalog Catalog = TweakCatalog.Current;
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("os.edition", "Professional").Set("system.laptop", false)
        .Set("gpu.hasDiscrete", true).Set("power.modernStandby", false).Set("cpu.x3dMultiCcd", false).Set("os.insider", false).Set("ucpd.running", false).Set("memory.totalGb", 32.0);
    private static readonly ApplyOptions Options = new();

    private readonly EngineFixture _fx = new();
    private readonly ChangeSession _session;
    private readonly SetupStore _setups;

    public SetupTests()
    {
        _session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock);
        _setups = new SetupStore(_fx.Store, Catalog, "2.0.0", "26300.1");
    }

    public void Dispose() => _fx.Dispose();

    private static Setup Make(string name, params string[] ids) => new(name, ids.Select(id => new SetupChange(id)).ToList());

    private Task<SetupOutcome> Switch(Setup setup, RestorePointChoice choice = RestorePointChoice.Continue) =>
        _session.SwitchSetupAsync(SetupPlan.Read(setup, _fx.Engine, Catalog, Facts), Facts, Options, () => choice);

    private Task ByHand(string id) => _session.ApplyAsync(Catalog.Get(id)!, Facts, Options, () => RestorePointChoice.Continue);

    private bool IsOn(string id) => _fx.Engine.Detect(Catalog.Get(id)!, Facts).State == TweakState.Applied;

    // ---------------- switching ----------------

    [Fact]
    public async Task ASwitchAppliesAndUndoesExactlyTheDifference()
    {
        await Switch(Make("One", Extensions, EndTask));
        Assert.Equal((true, true, false), (IsOn(Extensions), IsOn(EndTask), IsOn(ThisPc)));
        var writes = _fx.Store.Get(Extensions)!.LastApplied;

        var plan = SetupPlan.Read(Make("Two", Extensions, ThisPc), _fx.Engine, Catalog, Facts);
        Assert.Equal([ThisPc], plan.Apply.Together.Select(t => t.Id));
        Assert.Equal([EndTask], plan.Undo.Select(t => t.Id));
        Assert.Equal([(Extensions, SkipReason.AlreadySet)], plan.Apply.Skipped.Select(s => (s.Tweak!.Id, s.Reason)));

        var outcome = await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Cancel);
        Assert.Equal((1, 1, 0), (outcome.Undone.Undone, outcome.Applied.Applied, outcome.Failed));
        Assert.Equal((true, false, true), (IsOn(Extensions), IsOn(EndTask), IsOn(ThisPc)));
        Assert.Equal(writes, _fx.Store.Get(Extensions)!.LastApplied); // what both have was not touched
        Assert.True(SetupPlan.Read(Make("Two", Extensions, ThisPc), _fx.Engine, Catalog, Facts).IsEmpty);
        Assert.Equal("Two", _setups.Current);
    }

    [Fact]
    public async Task WhatTheUserTurnedOnAloneStaysAlsoWhenASetupHasIt()
    {
        await ByHand(Extensions);
        await ByHand(Dark);
        await Switch(Make("One", Extensions, EndTask));
        await Switch(Make("Two", ThisPc));
        Assert.Equal((true, true, false, true), (IsOn(Extensions), IsOn(Dark), IsOn(EndTask), IsOn(ThisPc)));
        Assert.Null(_fx.Store.Get(Extensions)!.Setup);
        Assert.Equal("Two", _fx.Store.Get(ThisPc)!.Setup);
    }

    [Fact]
    public async Task WhatWasTurnedOnByOneSetupGoesWithALaterOneThatHasItNot()
    {
        await Switch(Make("One", Extensions));
        await Switch(Make("Two", Extensions, EndTask));
        await Switch(Make("Three", ThisPc));
        Assert.Equal((false, false, true), (IsOn(Extensions), IsOn(EndTask), IsOn(ThisPc)));
    }

    /// <summary>The user took a change out of the setup they are on: the next switch to it takes it back.</summary>
    [Fact]
    public async Task AChangeTakenOutOfASetupGoesWithTheNextSwitchToIt()
    {
        await Switch(Make("One", Extensions, EndTask));
        await Switch(Make("One", Extensions));
        Assert.Equal((true, false), (IsOn(Extensions), IsOn(EndTask)));
    }

    [Fact]
    public async Task AChangeOfASetupThatTheUserAppliesByHandIsTheirs()
    {
        await Switch(new Setup("One", [new SetupChange(Updates, 14)]));
        Assert.Equal((14L, "One"), (_fx.Store.Get(Updates)!.Value, _fx.Store.Get(Updates)!.Setup));
        await _session.ApplyAsync(Catalog.Get(Updates)!, Facts, Options with { Values = new Dictionary<string, long> { [Updates] = 21 } }, () => RestorePointChoice.Continue);
        await Switch(Make("Two", Extensions));
        Assert.True(IsOn(Updates));
        Assert.Null(_fx.Store.Get(Updates)!.Setup);
    }

    private Task ByHand(string id, long number) =>
        _session.ApplyAsync(Catalog.Get(id)!, Facts, Options with { Values = new Dictionary<string, long> { [id] = number } }, () => RestorePointChoice.Continue);

    private long? NumberOf(string id) => _fx.Engine.Detect(Catalog.Get(id)!, Facts).CurrentValue;

    /// <summary>A setup may write its number over the user's, for as long as the PC is on it.</summary>
    [Fact]
    public async Task TheUsersOwnNumberComesBackWithASetupWithoutIt()
    {
        await ByHand(Updates, 14);
        await Switch(new Setup("One", [new SetupChange(Updates, 5)]));
        Assert.Equal(5, NumberOf(Updates));
        await Switch(new Setup("Two", [new SetupChange(Updates, 9)]));
        Assert.Equal(9, NumberOf(Updates));
        var plan = SetupPlan.Read(Make("Three", Extensions), _fx.Engine, Catalog, Facts);
        Assert.Equal([(Extensions, null), (Updates, 14L)], plan.Apply.Together.Select(t => (t.Id, t.WrittenValue)));
        Assert.Empty(plan.Undo);
        await Switch(Make("Three", Extensions));
        Assert.Equal((14L, null, null), (NumberOf(Updates), _fx.Store.Get(Updates)!.Setup, _fx.Store.Get(Updates)!.OwnValue));
        Assert.True(SetupPlan.Read(Make("Three", Extensions), _fx.Engine, Catalog, Facts).IsEmpty);
        // Another number by hand is the new own one.
        await Switch(new Setup("One", [new SetupChange(Updates, 5)]));
        await ByHand(Updates, 21);
        await Switch(Make("Three", Extensions));
        Assert.Equal(21, NumberOf(Updates));
    }

    /// <summary>The number that is there counts, also when it was changed in Windows since: the one Tunero wrote before that is not the user's any more.</summary>
    [Fact]
    public async Task ANumberChangedInWindowsIsTheUsersOwn()
    {
        void InWindows(int number)
        {
            var action = Assert.IsType<RegistryAction>(Catalog.Get(Updates)!.Actions.First(a => Catalog.Get(Updates)!.Value!.TargetOf(a) is not null));
            RegistryValue.Write(_fx.Registry, action.Hive, action.Path, action.Name, action.Kind, number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(number, NumberOf(Updates));
        }
        await ByHand(Updates, 14);
        InWindows(21);
        await Switch(new Setup("One", [new SetupChange(Updates, 5)]));
        await Switch(Make("Two", Extensions));
        Assert.Equal(21, NumberOf(Updates));

        // Changed while a setup's number was there: that is the newest one of the user, and stays.
        await Switch(new Setup("One", [new SetupChange(Updates, 5)]));
        InWindows(9);
        await Switch(Make("Two", Extensions));
        Assert.Equal(9, NumberOf(Updates));
    }

    /// <summary>One that needs a confirmation of its own gets it here too: together with the others the engine refuses it, and the number never came back.</summary>
    [Fact]
    public async Task AnOwnNumberThatNeedsAConfirmationIsAskedForByItself()
    {
        const string window = "updates.maintenanceWindow";
        Assert.False(Catalog.Get(window)!.IsBatchSafe);
        var (own, other) = (Catalog.Get(window)!.RecommendedValue!.Value, Catalog.Get(window)!.Value!.Min);
        Assert.NotEqual(own, other);
        var expert = Options with { ExpertMode = true };
        Task Set(long number, string? setup) => _session.ApplyAsync(Catalog.Get(window)!, Facts, expert with { Setup = setup, Values = new Dictionary<string, long> { [window] = number } }, () => RestorePointChoice.Continue);
        await Set(own, null);
        await Set(other, "One");
        Assert.Equal((other, own), (NumberOf(window), _fx.Store.Get(window)!.OwnValue));
        var plan = SetupPlan.Read(Make("Two", Extensions), _fx.Engine, Catalog, Facts);
        Assert.Equal([Extensions], plan.Apply.Together.Select(t => t.Id));
        Assert.Equal([(window, own)], plan.Apply.OneByOne.Select(t => (t.Id, t.WrittenValue!.Value)));
    }

    /// <summary>A run that fails and is rolled back leaves the change to the setup that made it.</summary>
    [Fact]
    public async Task AFailedChangeByHandDoesNotTakeItOutOfItsSetup()
    {
        await Switch(Make("One", EndTask, ThisPc));
        var values = _fx.Store.Get(ThisPc)!;
        var other = Catalog.Get(ThisPc)!.Actions.OfType<Actions.RegistryAction>().First();
        // The same change with a second action that Windows refuses.
        var changed = new TweakDefinition
        {
            Id = ThisPc, Docs = Catalog.Get(ThisPc)!.DocId, Category = "Explorer", Impact = Catalog.Get(ThisPc)!.Impact, Sources = ["https://example.com"],
            Actions = [other, new Actions.ServiceAction { Name = "Refused", StartType = Actions.ServiceStart.Manual }],
        };
        _fx.Services.Start["Refused"] = Actions.ServiceStart.Automatic;
        _fx.Services.FailOnWrite.Add("Refused");
        Assert.Equal(ApplyOutcome.Failed, (await _fx.Engine.ApplyAsync(changed, Facts, Options)).Outcome);
        Assert.Equal(("One", values.Entries.Count), (_fx.Store.Get(ThisPc)!.Setup, _fx.Store.Get(ThisPc)!.Entries.Count));
        await Switch(Make("Two", EndTask));
        Assert.False(IsOn(ThisPc));
    }

    [Fact]
    public async Task TheNumberOfASetupIsWrittenAlsoOverAnother()
    {
        await Switch(new Setup("One", [new SetupChange(Updates, 14)]));
        var two = new Setup("Two", [new SetupChange(Updates, 5)]);
        var plan = SetupPlan.Read(two, _fx.Engine, Catalog, Facts);
        Assert.Equal(5, Assert.Single(plan.Apply.Together).WrittenValue);
        Assert.Empty(plan.Undo);
        await Switch(two);
        Assert.Equal(5, _fx.Engine.Detect(Catalog.Get(Updates)!, Facts).CurrentValue);
        await Switch(Make("Three", Extensions));
        Assert.Null(_fx.Engine.Detect(Catalog.Get(Updates)!, Facts).CurrentValue); // the first original
    }

    /// <summary>Two setups with another power plan each: they share a target, so the undo has to come first.</summary>
    [Fact]
    public async Task SetupsWithChangesThatExcludeEachOtherCanBeSwitched()
    {
        var before = _fx.Power.ActiveScheme();
        await Switch(Make("Fast", "power.gamingPlan"));
        Assert.NotEqual(before, _fx.Power.ActiveScheme());
        await Switch(Make("Slow", "quiet.boostOff"));
        Assert.Equal((false, true), (IsOn("power.gamingPlan"), IsOn("quiet.boostOff")));
        await Switch(Make("Fast", "power.gamingPlan"));
        Assert.Equal((true, false), (IsOn("power.gamingPlan"), _fx.Store.Exists("quiet.boostOff")));
    }

    [Fact]
    public async Task WhatThisPcCannotHaveIsNamedAndTheRestRuns()
    {
        var setup = new Setup("Foreign", [new(Extensions), new("not.known"), new(Updates, 99), new(Dark, 3), new("power.gamingPlan")]);
        var laptop = new Facts().Set("os.build", 26300).Set("elevated", true).Set("os.edition", "Professional").Set("system.laptop", true).Set("system.formFactor", "laptop");
        var plan = SetupPlan.Read(setup, _fx.Engine, Catalog, laptop);
        Assert.Equal([Extensions], plan.Apply.Together.Select(t => t.Id));
        Assert.Equal([("not.known", SkipReason.Unknown), (Dark, SkipReason.ValueNotAllowed), ("power.gamingPlan", SkipReason.NotForThisPc), (Updates, SkipReason.ValueNotAllowed)],
            plan.Apply.Skipped.OrderBy(s => s.Name, StringComparer.Ordinal).Select(s => (s.Name, s.Reason)));
        var outcome = await _session.SwitchSetupAsync(plan, laptop, Options, () => RestorePointChoice.Continue);
        Assert.Equal((1, 0), (outcome.Applied.Applied, outcome.Failed));
    }

    [Fact]
    public async Task ACancelAtTheRestorePointUndoesNothingEither()
    {
        _fx.RestorePoints.Enabled = false;
        await Switch(Make("One", Extensions));
        // Another start of Tunero: its first change asks for a restore point again.
        var next = new ChangeSession(new TweakEngine(_fx.Context, _fx.Store, _fx.RestorePoints, "test", 26300), _fx.RestorePoints, _fx.ChangeLock);
        var plan = SetupPlan.Read(Make("Two", EndTask), _fx.Engine, Catalog, Facts);
        Assert.True((await next.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Cancel)).Cancelled);
        Assert.Equal((true, false, "One"), (IsOn(Extensions), IsOn(EndTask), _setups.Current));

        _fx.RestorePoints.CreateFails = true;
        Assert.Equal(ChangeSession.NoRestorePointBlock, (await next.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Enable)).Refused!.ReasonKey);
        Assert.Equal((true, false), (IsOn(Extensions), IsOn(EndTask)));
        Assert.All(new[] { "en", "de" }, lang => Assert.NotEqual(ChangeSession.NoRestorePointBlock, Labels.Current.Get(lang, ChangeSession.NoRestorePointBlock)));
    }

    [Fact]
    public async Task OneSwitchMakesOneRestorePoint()
    {
        await Switch(Make("One", Extensions, EndTask));
        await Switch(Make("Two", ThisPc));
        Assert.Equal(1, _fx.RestorePoints.Created);
        // The restore point limit that the engine lifts is no part of a setup, so no switch puts it back.
        Assert.Null(_fx.Store.Get(TweakEngine.RestorePointFrequencyTweak)!.Setup);
    }

    [Fact]
    public async Task WhileASearchForACauseRunsNothingIsSwitched()
    {
        await Switch(Make("One", Extensions, EndTask));
        var plan = SetupPlan.Read(Make("Two", ThisPc), _fx.Engine, Catalog, Facts);
        await _session.SearchAsync(s => s.Start(null));
        Assert.True(_fx.Engine.SearchRuns);
        var outcome = await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Continue);
        Assert.Equal(TweakEngine.SearchBlock, outcome.Refused!.ReasonKey);
        Assert.True(_fx.Store.Exists(Extensions) && _fx.Store.Exists(EndTask) && !_fx.Store.Exists(ThisPc));
    }

    [Fact]
    public async Task UndoAllForgetsTheSetupInUse()
    {
        await Switch(Make("One", Extensions));
        await _session.UndoAllAsync();
        Assert.Null(_setups.Current);
        Assert.False(IsOn(Extensions));
    }

    /// <summary>Also while it takes back the setup before: the note of that part said only "undo", and finishing it ended there.</summary>
    [Fact]
    public async Task ASwitchCutOffWhileItUndoesKnowsItsSetup()
    {
        await Switch(Make("One", Extensions));
        var note = "";
        var plan = SetupPlan.Read(Make("Two", EndTask), _fx.Engine, Catalog, Facts);
        await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Continue, new Now(step =>
        {
            if (step.Tweak?.Id == Extensions) note = File.ReadAllText(Path.Combine(_fx.Store.Root, RunJournal.FileName));
        }));
        Assert.NotEmpty(note);
        using var run = System.Text.Json.JsonDocument.Parse(note);
        Assert.Equal(("undo", "Two"), (run.RootElement.GetProperty("Kind").GetString(), run.RootElement.GetProperty("Setup").GetString()));
    }

    private string Note => Path.Combine(_fx.Store.Root, RunJournal.FileName);

    /// <summary>What the next start would name as not done if the PC were cut off now; the note stays as it is.</summary>
    private IEnumerable<string> LeftIfCutOffNow()
    {
        var text = File.ReadAllText(Note);
        var run = RunJournal.Interrupted(_fx.Store);
        RunJournal.Dismiss(_fx.Store);
        File.WriteAllText(Note, text);
        return run?.NotDone.Select(c => c.TweakId) ?? [];
    }

    /// <summary>Everything is taken back and nothing of the new setup is on: the note of the undo was done with that, and nobody heard of the rest.</summary>
    [Fact]
    public async Task ASwitchCutOffBetweenItsHalvesSaysWhatIsLeft()
    {
        await Switch(Make("One", Extensions));
        Assert.Equal("One", _setups.Current);
        var (note, inUse) = ("", "");
        var plan = SetupPlan.Read(Make("Two", EndTask, ThisPc), _fx.Engine, Catalog, Facts);
        await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Continue, new Now(step =>
        {
            if (step.Tweak?.Id == Extensions) (note, inUse) = (File.ReadAllText(Note), _setups.Current);
        }));
        // From the first undo on: finishing a run that was cut off names the new setup only when none is in use.
        Assert.Null(inUse);
        Assert.All(plan.Apply.Together, t => Assert.True(_fx.Engine.Revert(t).Success));
        File.WriteAllText(Note, note);

        var run = _session.InterruptedRun();
        Assert.NotNull(run);
        Assert.Equal((RunKind.Apply, "Two", 0), (run.Kind, run.Setup, run.Done.Count));
        Assert.Equal(plan.Apply.Together.Select(t => t.Id), run.NotDone.Select(c => c.TweakId));

        // Turned on in another way since: there is nothing left to say.
        await _session.ApplyBatchAsync(plan.Apply.Together, Facts, Options, () => RestorePointChoice.Continue);
        Assert.Null(_session.InterruptedRun());
    }

    /// <summary>From the first undo to the last change with a confirmation of its own, in whatever order the caller applies those.</summary>
    [Fact]
    public async Task ASwitchHasOneNoteForAllOfIt()
    {
        await Switch(Make("One", Extensions));
        var read = SetupPlan.Read(Make("Two", EndTask), _fx.Engine, Catalog, Facts);
        var plan = read with { Apply = read.Apply with { OneByOne = [Catalog.Get(ThisPc)!, Catalog.Get(Dark)!] } };
        Assert.True(await _session.ExclusiveAsync(async () =>
        {
            await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Continue);
            Assert.Equal([ThisPc, Dark], LeftIfCutOffNow());
            await ByHand(Dark);
            Assert.Equal([ThisPc], LeftIfCutOffNow());
            await ByHand(ThisPc);
            Assert.True(File.Exists(Note));
            _session.NoteSwitched("Two");
            Assert.False(File.Exists(Note));
        }));
        Assert.Null(_session.InterruptedRun());
    }

    /// <summary>The caller gave up the changes with a confirmation of their own: the note ends with the hold, or with the next run in it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASwitchThatIsGivenUpLeavesNoNote(bool anotherRunFollows)
    {
        var read = SetupPlan.Read(Make("One", EndTask), _fx.Engine, Catalog, Facts);
        var plan = read with { Apply = read.Apply with { OneByOne = [Catalog.Get(ThisPc)!] } };
        Assert.True(await _session.ExclusiveAsync(async () =>
        {
            await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Continue);
            Assert.Equal([ThisPc], LeftIfCutOffNow());
            if (anotherRunFollows) await ByHand(Dark);
            Assert.NotEqual(anotherRunFollows, File.Exists(Note));
        }));
        Assert.False(File.Exists(Note));
        Assert.Null(_session.InterruptedRun());
    }

    /// <summary>A second switch in the same hold has a note of its own, and the one given up before it is not reported as cut off.</summary>
    [Fact]
    public async Task AnotherSwitchReplacesTheNoteOfOneThatWasGivenUp()
    {
        SetupPlan WithOwn(string name, string together, string own)
        {
            var read = SetupPlan.Read(Make(name, together), _fx.Engine, Catalog, Facts);
            return read with { Apply = read.Apply with { OneByOne = [Catalog.Get(own)!] } };
        }
        Assert.True(await _session.ExclusiveAsync(async () =>
        {
            await _session.SwitchSetupAsync(WithOwn("One", EndTask, ThisPc), Facts, Options, () => RestorePointChoice.Continue);
            await _session.SwitchSetupAsync(WithOwn("Two", Extensions, Dark), Facts, Options, () => RestorePointChoice.Continue);
            Assert.False(File.Exists(Path.Combine(_fx.Store.Root, RunJournal.InterruptedFileName)));
            Assert.Equal([Dark], LeftIfCutOffNow());
        }));
        Assert.Null(_session.InterruptedRun());
    }

    /// <summary>Stop ends a switch after the change that is running, also while it still takes back the setup before.</summary>
    [Fact]
    public async Task StopEndsASwitchWhileItStillUndoes()
    {
        await Switch(Make("One", Extensions, EndTask, ThisPc));
        using var stop = new CancellationTokenSource();
        var plan = SetupPlan.Read(Make("Two", Dark), _fx.Engine, Catalog, Facts);
        Assert.Equal(3, plan.Undo.Count);
        var outcome = await _session.SwitchSetupAsync(plan, Facts, Options, () => RestorePointChoice.Continue, new Now(_ => stop.Cancel()), stop.Token);

        Assert.True(outcome.Applied.Stopped);
        Assert.Single(outcome.Undone.Results);
        Assert.Null(_session.InterruptedRun());
        Assert.Equal(2, new[] { Extensions, EndTask, ThisPc }.Count(IsOn));
        Assert.False(IsOn(Dark));
        // Neither setup is complete, so none is the one in use; the next switch does the rest.
        Assert.Null(_setups.Current);
        await Switch(Make("Two", Dark));
        Assert.Equal((0, true, "Two"), (new[] { Extensions, EndTask, ThisPc }.Count(IsOn), IsOn(Dark), _setups.Current));
    }

    private sealed class Now(Action<BatchStep> see) : IProgress<BatchStep>
    {
        public void Report(BatchStep value) => see(value);
    }

    [Fact]
    public void ACutOffSwitchKnowsItsSetup()
    {
        using var note = RunJournal.Begin(_fx.Store, RunKind.Apply, [Catalog.Get(Extensions)!], _ => true, setup: "One");
        Assert.Equal("One", RunJournal.Interrupted(_fx.Store)!.Setup);
    }

    // ---------------- making and keeping ----------------

    [Fact]
    public async Task MakingChangingAndDeletingASetupChangesNothingOnThePc()
    {
        await Switch(Make("One", Extensions));
        var backups = _fx.Store.All().Select(b => (b.TweakId, b.LastApplied)).ToList();
        _setups.Save(Make("Two", ThisPc, EndTask));
        _setups.Save(Make("two", ThisPc));
        Assert.False(_setups.Rename("One", "First")); // it was never saved
        Assert.True(_setups.Rename("TWO", "Evening"));
        _setups.Delete("evening");
        Assert.Empty(_setups.All());
        Assert.Equal(backups, _fx.Store.All().Select(b => (b.TweakId, b.LastApplied)));
        Assert.False(IsOn(ThisPc));
        Assert.True(IsOn(Extensions));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData(@"..\..\evil")]
    [InlineData("Abends: 20/22 Uhr?")]
    [InlineData("Größe ß")]
    public void ANameCanHoldWhatAFileNameCannot(string name)
    {
        _setups.Save(Make(name, Extensions));
        Assert.Equal(name, Assert.Single(_setups.All()).Name);
        Assert.Equal(name, _setups.Get(name.ToUpperInvariant())!.Name);
        var file = Assert.Single(Directory.GetFiles(_fx.BackupRoot, "*.json", SearchOption.AllDirectories));
        Assert.Equal(Path.Combine(_fx.BackupRoot, SetupStore.FolderName), Path.GetDirectoryName(file));
    }

    [Fact]
    public void ANameIsShownAsItIs()
    {
        Assert.Null(Setup.CleanName(" \u200B\u202E\r\n "));
        Assert.Null(Setup.CleanName(null));
        Assert.Equal("ab", Setup.CleanName(" a\u202Eb "));
        Assert.Equal(Setup.MaxNameLength, Setup.CleanName(new string('x', 200))!.Length);
        Assert.Throws<ArgumentException>(() => _setups.Save(Make("\u200B", Extensions)));
        Assert.Equal("Play", _setups.FreeName("Play"));
        _setups.Save(Make("Play", ThisPc));
        _setups.Save(Make("Play 2", ThisPc));
        Assert.Equal("play 3", _setups.FreeName("play"));
        _setups.Save(Make(new string('x', 60), ThisPc));
        Assert.Equal(new string('x', 58) + " 2", _setups.FreeName(new string('x', 60)));
    }

    [Fact]
    public void ARenameDoesNotReplaceAnotherSetupAndKeepsTheOneInUse()
    {
        _setups.Save(Make("One", Extensions));
        _setups.Save(Make("Two", EndTask));
        SetupStore.NoteCurrent(_fx.Store, "One");
        Assert.False(_setups.Rename("One", "two"));
        Assert.True(_setups.Rename("One", "one")); // only written another way
        Assert.True(_setups.Rename("one", "Three"));
        Assert.Equal(["Three", "Two"], _setups.All().Select(s => s.Name));
        Assert.Equal("Three", _setups.Current);
        _setups.Delete("three");
        Assert.Null(_setups.Current);
    }

    [Fact]
    public void AFileThatIsNoSetupIsLeftOutAndStays()
    {
        _setups.Save(Make("One", Extensions));
        var folder = Path.Combine(_fx.BackupRoot, SetupStore.FolderName);
        File.WriteAllText(Path.Combine(folder, "broken.json"), "{");
        File.WriteAllText(Path.Combine(folder, "export.json"), """{"kind":"pcoptimizer-changes","format":1,"appVersion":"","windowsBuild":"","created":"2026-12-26T00:00:00+01:00","tweaks":[],"priorities":[]}""");
        Assert.Equal(["One"], _setups.All().Select(s => s.Name));
        Assert.Equal(3, Directory.GetFiles(folder).Length);
    }

    [Fact]
    public async Task ASetupOfWhatIsOnNowHasTheNumbersAndOnlyChangesOfTunero()
    {
        await _session.ApplyAsync(Catalog.Get(Updates)!, Facts, Options with { Values = new Dictionary<string, long> { [Updates] = 14 } }, () => RestorePointChoice.Continue);
        await ByHand(Dark);
        foreach (var a in Catalog.Get(EndTask)!.Actions) a.Apply(_fx.Context); // set by another tool
        var states = _fx.Engine.DetectAll([Catalog.Get(Updates)!, Catalog.Get(Dark)!, Catalog.Get(EndTask)!, Catalog.Get(Extensions)!], Facts);
        var saved = _setups.Save(Setup.Of("Now", Setup.MadeByTunero(states)));
        Assert.Equal([new SetupChange(Updates, 14), new SetupChange(Dark)], saved.Changes);
        Assert.Equal(saved.Changes.OrderBy(c => c.TweakId), _setups.Get("now")!.Changes.OrderBy(c => c.TweakId));
        // From ticked rows: one that is off goes in with the number switching it on would write.
        await _session.UndoAllAsync();
        Assert.Equal([new SetupChange(Updates, 7)], Setup.Of("Ticked", _fx.Engine.DetectAll([Catalog.Get(Updates)!], Facts)).Changes);
    }

    // ---------------- as a file ----------------

    [Fact]
    public void ASetupIsAChangesFileThatOlderVersionsRead()
    {
        var setup = new Setup("Abend", [new(Updates, 14), new(Extensions), new("updates.featureUpdatesDeferred", 365)]);
        var text = ChangeTransfer.Serialize(setup.ToFile(Catalog, "2.0.0", "26300.1"));
        var file = ChangeTransfer.Parse(text)!;
        Assert.Equal((ChangeTransfer.FileKind, 1), (file.Kind, file.Format));
        // A version without numbers takes only what it would write the same.
        Assert.DoesNotContain(Updates, file.Tweaks);
        Assert.Contains(Extensions, file.Tweaks);
        var back = Setup.FromFile(file, "other");
        Assert.Equal("Abend", back.Name);
        Assert.Equal(setup.Changes.OrderBy(c => c.TweakId), back.Changes.OrderBy(c => c.TweakId));
    }

    [Fact]
    public void AnExportWithoutANameBecomesASetupWithTheNameOfTheFile()
    {
        var file = ChangeTransfer.Create([Extensions], new HashSet<string> { Extensions }, Catalog, [], "1.8.5", "26200.1", new ExportSections { Existing = [Dark] }).File;
        var setup = Setup.FromFile(file, "from-my-laptop");
        Assert.Equal("from-my-laptop", setup.Name);
        Assert.Equal([Extensions, Dark], setup.Changes.Select(c => c.TweakId));
    }

    // ---------------- the two to start from ----------------

    [Fact]
    public void TheStartingPointsAreOfferedAndNotCreated()
    {
        Assert.Equal(["play", "everyday"], StarterSetup.All.Select(s => s.Id));
        Assert.Empty(_setups.All());
        Assert.Same(StarterSetup.All[0], StarterSetup.Find("spielen"));
        Assert.Same(StarterSetup.All[1], StarterSetup.Find("Everyday"));
        Assert.Null(StarterSetup.Find("Office"));
        Assert.All(StarterSetup.All, s => Assert.Equal(["de", "en"], s.Name.Keys.Order()));
    }

    public static TheoryData<string, string> StarterTweaks()
    {
        var data = new TheoryData<string, string>();
        foreach (var s in StarterSetup.All) foreach (var id in s.Tweaks) data.Add(s.Id, id);
        return data;
    }

    /// <summary>Safe, tested, reversible, on at once, and rated above 0 for what the setup is for, with a source.</summary>
    [Theory]
    [MemberData(nameof(StarterTweaks))]
    public void AStartingPointHasOnlySafeChangesThatTheCatalogRatesForIt(string setup, string id)
    {
        var t = Catalog.Get(id)!;
        Assert.Equal(Risk.Safe, t.EffectiveRisk);
        Assert.True(t is { IsBatchSafe: true, Preview: false, Restart: false, SignOut: false, BootCritical: false, AntiCheatSensitive: false, Hidden: false });
        Assert.DoesNotContain(t.Actions, a => a.TakesEffectAfterRestart || a.IsBootCritical);
        Assert.NotEmpty(t.Sources);
        var rating = setup == "play" ? t.ImpactOverrides.Select(o => o.Gaming).Append(t.Impact.Gaming).Max()
            : CatalogData.Load().Profiles.Profiles.Single(p => p.Id == "office").Tweaks.Single(e => e.Id == id).Impact;
        Assert.True(rating > 0, $"{id} is rated {rating} for {setup}");
    }

    [Fact]
    public async Task TheStartingPointsSwitchThereAndBack()
    {
        foreach (var starter in StarterSetup.All) _setups.Save(starter.ToSetup("de"));
        // Game Mode is on in Windows from the start: nobody's change, so it stays on.
        var before = StarterSetup.All.SelectMany(s => s.Tweaks).Where(IsOn).ToList();
        Assert.Equal(["gpu.gameMode"], before);
        Assert.Equal(["Alltag", "Spielen"], _setups.All().Select(s => s.Name));
        foreach (var name in new[] { "Spielen", "Alltag", "Spielen" })
        {
            var setup = _setups.Get(name)!;
            var outcome = await Switch(setup);
            Assert.Equal(0, outcome.Failed);
            Assert.Equal(setup.Changes.Count(c => !before.Contains(c.TweakId)), outcome.Applied.Applied);
            Assert.All(StarterSetup.All, s => Assert.All(s.Tweaks.Except(before), id => Assert.Equal(setup.Contains(id), IsOn(id))));
        }
    }
}
