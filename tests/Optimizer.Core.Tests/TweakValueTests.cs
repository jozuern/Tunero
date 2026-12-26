using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// The number of a tweak that the user chooses: only inside the documented range, on with any number in it, back to the first
/// original however often it was changed, and the same number again from a backup, a file or a run that was cut off.
/// </summary>
public sealed class TweakValueTests : IDisposable
{
    private const string Menu = "personalize.menuDelayShort", Updates = "updates.qualityUpdatesWeekLater", ActiveHours = "updates.activeHoursEvening";
    private const string Policy = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";

    private static readonly TweakCatalog Catalog = TweakCatalog.Current;
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("os.edition", "Professional");
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };

    private readonly EngineFixture _fx = new();
    private readonly ChangeSession _session;

    public TweakValueTests()
    {
        _fx.RestorePoints.Enabled = false;
        _fx.SystemParameters.Values[SystemParameter.MenuShowDelay] = 400;
        _fx.SystemParameters.Values[SystemParameter.MouseHoverTime] = 400;
        _session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock);
    }

    public void Dispose() => _fx.Dispose();

    private static TweakDefinition Get(string id) => Catalog.Get(id)!;

    private Task<ApplyResult> Apply(string id, long? value = null) =>
        _fx.Engine.ApplyAsync(Get(id), Facts, value is { } v ? Options with { Values = new Dictionary<string, long> { [id] = v } } : Options);

    private uint MenuDelay { get => _fx.SystemParameters.Values[SystemParameter.MenuShowDelay]; set => _fx.SystemParameters.Values[SystemParameter.MenuShowDelay] = value; }

    private string? PolicyValue(string name) => RegistryValue.Read(_fx.Registry, Hive.Machine, Policy, name) is { Existed: true, Data: { } d } ? d : null;

    private void SetPolicy(string name, int value) => RegistryValue.Write(_fx.Registry, Hive.Machine, Policy, name, "dword", value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    // ---------------- the catalog ----------------

    public static TheoryData<string> WithValue() => [.. Catalog.Tweaks.Where(t => t.Value is not null).Select(t => t.Id)];

    /// <summary>Every tweak of the catalog that takes a number: both ends of the range go on, read as on and come back.</summary>
    [Theory]
    [MemberData(nameof(WithValue))]
    public async Task BothEndsOfTheRangeApplyAndComeBack(string id)
    {
        var t = Get(id);
        var facts = CatalogRoundTripTests.FactsFor(t);
        var options = Options with { ExpertMode = true };
        var before = t.Actions.Select(a => a.Read(_fx.Context)).ToList();
        foreach (var number in new[] { t.Value!.Min, t.Value.Max })
        {
            var result = await _fx.Engine.ApplyAsync(t, facts, options with { Values = new Dictionary<string, long> { [id] = number } });
            Assert.Equal(ApplyOutcome.Applied, result.Outcome);
            Assert.Equal(number, result.Value);
            var status = _fx.Engine.Detect(t, facts);
            Assert.True(status.State is TweakState.Applied or TweakState.PendingRestart, $"{number}: {status.State}");
            Assert.Equal(number, status.CurrentValue);
        }
        Assert.True(_fx.Engine.Revert(t).Success);
        foreach (var (a, original) in t.Actions.Zip(before)) Assert.True(a.Read(_fx.Context)!.SameAs(original!), a.TargetKey);
    }

    [Theory]
    [MemberData(nameof(WithValue))]
    public void EveryUnitHasItsWordsInBothLanguages(string id)
    {
        var value = Get(id).Value!;
        foreach (var lang in new[] { "en", "de" })
        {
            foreach (var key in new[] { $"value.{value.Unit}", $"value.{value.Unit}.range", $"value.{value.Unit}.name" }) Assert.True(Labels.Current.Has(lang, key), $"{lang} {key}");
            foreach (var number in new[] { value.Min, value.Max }) Assert.DoesNotContain("{", value.Text(lang, number));
            Assert.Contains(value.Max.ToString(System.Globalization.CultureInfo.InvariantCulture), value.RangeText(lang));
        }
    }

    /// <summary>The page names the range: whoever reads it knows what can be chosen before opening the switch.</summary>
    [Theory]
    [MemberData(nameof(WithValue))]
    public void ThePagesNameTheRange(string id)
    {
        var value = Get(id).Value!;
        foreach (var (lang, to) in new[] { ("en", "to"), ("de", "bis") })
        {
            var text = DocStore.Get(id, lang)!.Section(DocHeadings.TweakRequired[lang][1])!.Body;
            Assert.Matches($@"\b{value.Min}(:00)? {to} {value.Max}\b", text);
        }
    }

    [Fact]
    public void AMistakeInARangeIsFoundWhenTheCatalogLoads()
    {
        const string source = "https://example.org/range";
        static TweakDefinition Test(TweakValue value) => new()
        {
            Id = "test.value", Category = "Test", Impact = new ImpactInfo(), Sources = [source], Value = value,
            Actions = [new RegistryAction { Path = "X", Name = "Number", Value = JsonSerializer.SerializeToElement(5) }],
        };
        static TweakValue Range(long min = 1, long max = 10, string page = source, long? windows = 0, string name = "Number", long add = 0) =>
            new() { Min = min, Max = max, Unit = "days", Source = page, Windows = windows, Targets = [new ValueTarget { Name = name, Add = add }] };
        Assert.Empty(TweakCatalog.TraitProblems(Test(Range())));
        foreach (var wrong in new[] { Range(min: 6), Range(max: 4), Range(min: 7, max: 3), Range(windows: 3), Range(page: "https://example.org/other"), Range(name: "Other"), Range(add: 1) })
            Assert.NotEmpty(TweakCatalog.TraitProblems(Test(wrong)));
    }

    [Fact]
    public void TheEndOfTheActiveHoursFollowsTheStart()
    {
        var value = Get(ActiveHours).Value!;
        Assert.Equal([8, 2], value.Numbers(8));
        Assert.Equal([0, 18], value.Numbers(0));
        Assert.Equal([23, 17], value.Numbers(23));
        Assert.Equal("8:00 to 2:00", value.Text("en", 8));
        Assert.Equal("1 day", Get(Updates).Value!.Text("en", 1));
        Assert.Equal("14 Tage", Get(Updates).Value!.Text("de", 14));
    }

    // ---------------- applying ----------------

    [Fact]
    public async Task WithoutANumberTheRecommendedOneIsWritten()
    {
        var off = _fx.Engine.Detect(Get(Menu), Facts);
        Assert.Equal((400L, 100L), (off.CurrentValue, off.NextValue));
        Assert.Equal(TweakState.NotApplied, off.State);
        Assert.Equal(100, (await Apply(Menu)).Value);
        Assert.Equal(100u, MenuDelay);
        Assert.Equal(100, _fx.Store.Get(Menu)!.Value);
    }

    [Theory]
    [InlineData(Updates, 0)]
    [InlineData(Updates, 31)]
    [InlineData(Updates, -1)]
    [InlineData("personalize.darkMode", 1)]
    public async Task ANumberOutsideTheRangeIsRefusedAndNothingChanges(string id, long value)
    {
        var result = await Apply(id, value);
        Assert.Equal(ApplyOutcome.Blocked, result.Outcome);
        Assert.Contains(result.Blocks!, b => b.ReasonKey == (id == Updates ? TweakEngine.ValueBlock : TweakEngine.NoValueBlock));
        Assert.Null(_fx.Store.Get(id));
        Assert.Null(PolicyValue("DeferQualityUpdatesPeriodInDays"));
    }

    [Fact]
    public void ADefinitionTakesOnlyANumberOfItsRange()
    {
        var t = Get(Updates);
        Assert.Throws<ArgumentOutOfRangeException>(() => t.WithValue(31));
        Assert.Throws<ArgumentOutOfRangeException>(() => Get("personalize.darkMode").WithValue(1));
        var other = t.WithValue(14);
        Assert.Equal((14L, 7L), (other.WrittenValue, other.RecommendedValue));
        Assert.Equal(7, t.WrittenValue); // the catalog's own entry stays as it is
        Assert.Equal((21L, 7L), (other.WithValue(21).WrittenValue, other.WithValue(21).RecommendedValue));
    }

    [Fact]
    public async Task AnyNumberOfTheRangeIsOnWhoeverSetIt()
    {
        MenuDelay = 250; // set by another tool: faster than Windows, as the tweak says
        var status = _fx.Engine.Detect(Get(Menu), Facts);
        Assert.Equal(TweakState.Applied, status.State);
        Assert.Equal((250L, 250L), (status.CurrentValue, status.NextValue));
        Assert.False(status.HasBackup);

        // Switching on what is on changes nothing, naming a number does.
        Assert.Equal(ApplyOutcome.NothingToDo, (await Apply(Menu)).Outcome);
        Assert.Equal(250u, MenuDelay);
        Assert.Equal(ApplyOutcome.Applied, (await Apply(Menu, 50)).Outcome);
        Assert.True(_fx.Engine.Revert(Get(Menu)).Success);
        Assert.Equal(250u, MenuDelay);
    }

    [Fact]
    public async Task UndoBringsBackTheFirstOriginalAfterTwoOwnNumbers()
    {
        await Apply(Menu);
        await Apply(Menu, 200);
        Assert.Equal(ApplyOutcome.Applied, (await Apply(Menu, 0)).Outcome);
        Assert.Equal(0u, MenuDelay);
        var backup = _fx.Store.Get(Menu)!;
        Assert.Equal("400", Assert.Single(backup.Entries).Original.Data);
        Assert.Equal(0, backup.Value);
        Assert.True(_fx.Engine.Revert(Get(Menu)).Success);
        Assert.Equal(400u, MenuDelay);
        Assert.Null(_fx.Store.Get(Menu));
    }

    /// <summary>The user moved the number outside Tunero, still inside the range: the change is on, no reset, and undo is complete.</summary>
    [Fact]
    public async Task ANumberChangedElsewhereIsNoResetAndUndoStillWorks()
    {
        await Apply(Updates, 14);
        SetPolicy("DeferQualityUpdatesPeriodInDays", 21);
        Assert.Equal(TweakState.Applied, _fx.Engine.Detect(Get(Updates), Facts).State);
        Assert.Empty(_fx.Engine.CheckDrift(Facts));
        var undone = _fx.Engine.Revert(Get(Updates));
        Assert.True(undone.Success);
        Assert.Empty(undone.AlreadyRevertedByWindows);
        Assert.Null(PolicyValue("DeferQualityUpdatesPeriodInDays"));
        Assert.Null(PolicyValue("DeferQualityUpdates"));
    }

    [Fact]
    public async Task AResetComesBackWithTheNumberTheUserHadChosen()
    {
        await Apply(Menu, 200);
        MenuDelay = 400; // Windows put its own value back
        var status = _fx.Engine.Detect(Get(Menu), Facts);
        Assert.Equal(TweakState.RevertedByWindows, status.State);
        Assert.Equal((400L, 200L), (status.CurrentValue, status.NextValue));
        Assert.Equal("200 ms", Assert.Single(_fx.Engine.Preview(Get(Menu))).After);
        Assert.Single(_fx.Engine.CheckDrift(Facts));
        Assert.Equal(200, (await Apply(Menu)).Value);
        Assert.Equal(200u, MenuDelay);
    }

    [Fact]
    public async Task ActiveHoursThatDoNotFitTogetherAreOnlyPartlyOn()
    {
        await Apply(ActiveHours, 10);
        Assert.Equal(("10", "4"), (PolicyValue("ActiveHoursStart"), PolicyValue("ActiveHoursEnd")));
        SetPolicy("ActiveHoursEnd", 5);
        Assert.NotEqual(TweakState.Applied, _fx.Engine.Detect(Get(ActiveHours), Facts).State);
        // Applied again it is 18 hours from the start the user has.
        await Apply(ActiveHours);
        Assert.Equal(("10", "4"), (PolicyValue("ActiveHoursStart"), PolicyValue("ActiveHoursEnd")));
    }

    [Fact]
    public async Task ThePreviewShowsTheNumberThatIsAskedFor()
    {
        Assert.Equal("300 ms", Assert.Single(_fx.Engine.Preview(Get(Menu).WithValue(300))).After);
        await Apply(Menu, 200);
        var line = Assert.Single(_fx.Engine.Preview(Get(Menu).WithValue(50)));
        Assert.Equal(("200 ms", "50 ms"), (line.Before, line.After));
    }

    /// <summary>On a managed PC a number the organization set stays, although another one is asked for.</summary>
    [Fact]
    public async Task TheOrganizationsNumberIsNotReplaced()
    {
        SetPolicy("DeferQualityUpdates", 1);
        SetPolicy("DeferQualityUpdatesPeriodInDays", 5);
        var managed = new Facts().Set("os.build", 26300).Set("elevated", true).Set("os.edition", "Professional").Set("device.managed", true);
        var result = await _fx.Engine.ApplyAsync(Get(Updates), managed, Options with { Values = new Dictionary<string, long> { [Updates] = 14 } });
        Assert.Contains(result.Blocks!, b => b.ReasonKey == TweakEngine.PolicyBlock);
        Assert.Equal("5", PolicyValue("DeferQualityUpdatesPeriodInDays"));
    }

    public static TheoryData<string> PoliciesWithValue() =>
        [.. Catalog.Tweaks.Where(t => t.Value is { } v && t.Actions.OfType<RegistryAction>().Any(a => v.TargetOf(a) is not null && a.Path.Contains(@"\Policies\"))).Select(t => t.Id)];

    /// <summary>
    /// The organization changes the number after Tunero wrote one: it is the organization's from then on, as every other policy
    /// is, and the undo leaves it. On a PC of its own the same undo is complete.
    /// </summary>
    [Theory]
    [MemberData(nameof(PoliciesWithValue))]
    public async Task UndoLeavesTheNumberTheOrganizationSetSince(string id)
    {
        var t = Get(id);
        var facts = CatalogRoundTripTests.FactsFor(t);
        foreach (var managed in new[] { true, false })
        {
            _fx.Managed = managed;
            Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(t, facts, Options with { ExpertMode = true })).Outcome);
            var numbers = t.WithValue(t.RecommendedValue == t.Value!.Max ? t.Value.Min : t.Value.Max).Actions.Where(a => t.Value.TargetOf(a) is not null).ToList();
            foreach (var a in numbers) a.Apply(_fx.Context);

            var undone = _fx.Engine.Revert(t);
            Assert.True(undone.Success);
            Assert.Equal(managed ? numbers.Count : 0, undone.AlreadyRevertedByWindows.Count);
            Assert.All(numbers, a => Assert.Equal(managed ? ActionState.Applied : ActionState.NotApplied, a.State(_fx.Context)));
            Assert.Null(_fx.Store.Get(id));
            foreach (var a in numbers) a.Restore(_fx.Context, new StoredValue(false, null, null));
        }
    }

    [Fact]
    public async Task OnAManagedPcTunerosOwnNumberIsUndone()
    {
        _fx.Managed = true;
        await Apply(Updates, 14);
        await Apply(Updates, 21);
        var undone = _fx.Engine.Revert(Get(Updates));
        Assert.True(undone.Success);
        Assert.Empty(undone.AlreadyRevertedByWindows);
        Assert.Null(PolicyValue("DeferQualityUpdatesPeriodInDays"));
    }

    /// <summary>A number that is no policy is nobody's rule, also on a managed PC.</summary>
    [Fact]
    public async Task OnAManagedPcANumberOutsideThePoliciesIsUndoneAsAlways()
    {
        _fx.Managed = true;
        await Apply(Menu, 200);
        MenuDelay = 150;
        Assert.Empty(_fx.Engine.Revert(Get(Menu)).AlreadyRevertedByWindows);
        Assert.Equal(400u, MenuDelay);
    }

    /// <summary>Whether the PC is managed could not be read: the number may be the organization's, so it stays.</summary>
    [Fact]
    public async Task WithoutAnAnswerWhetherThePcIsManagedTheNumberStays()
    {
        await Apply(Updates, 14);
        SetPolicy("DeferQualityUpdatesPeriodInDays", 21);
        var unread = new TweakEngine(_fx.ContextWith(managed: () => throw new UnauthorizedAccessException()), _fx.Store, _fx.RestorePoints, "test", 26300);
        Assert.Single(unread.Revert(Get(Updates)).AlreadyRevertedByWindows);
        Assert.Equal("21", PolicyValue("DeferQualityUpdatesPeriodInDays"));
    }

    [Fact]
    public async Task TheSearchForACauseLeavesTheNumberTheOrganizationSetSince()
    {
        _fx.Managed = true;
        await Apply(Updates, 14);
        SetPolicy("DeferQualityUpdatesPeriodInDays", 21);
        var paused = _fx.Engine.Snapshot(_fx.Store.Get(Updates)!, Get(Updates), out _)!;
        Assert.DoesNotContain(paused.Entries, e => e.TargetKey.Contains("PeriodInDays", StringComparison.OrdinalIgnoreCase));
        Assert.Null(_fx.Engine.Switch(paused, on: false));
        Assert.Equal("21", PolicyValue("DeferQualityUpdatesPeriodInDays"));
    }

    [Fact]
    public async Task TheSearchForACauseTurnsTheNumberOffAndOnAgain()
    {
        await Apply(Menu, 200);
        MenuDelay = 150;
        var paused = _fx.Engine.Snapshot(_fx.Store.Get(Menu)!, Get(Menu), out var complete)!;
        Assert.True(complete);
        Assert.Null(_fx.Engine.Switch(paused, on: false));
        Assert.Equal(400u, MenuDelay);
        Assert.Null(_fx.Engine.Switch(paused, on: true));
        Assert.Equal(150u, MenuDelay);
    }

    // ---------------- what is written about it ----------------

    [Fact]
    public async Task TheHistoryAndACutOffRunKnowTheNumber()
    {
        var history = new HistoryRecorder(new HistoryStore(_fx.BackupRoot, secure: false), "2.0.0", "26300.1");
        var session = new ChangeSession(_fx.Engine, _fx.RestorePoints, _fx.ChangeLock, history);
        await session.ApplyAsync(Get(Menu), Facts, Options with { Values = new Dictionary<string, long> { [Menu] = 200 } }, () => RestorePointChoice.Continue);
        Assert.Equal(200, history.Read().OfType<ChangeRecord>().Single().Value);

        using (RunJournal.Begin(_fx.Store, RunKind.Apply, [Get(Updates), Get(ActiveHours).WithValue(9), Get("personalize.darkMode")], _ => true, new Dictionary<string, long> { [Updates] = 14 }))
        {
            var cut = RunJournal.Interrupted(_fx.Store)!;
            Assert.Equal([(Updates, 14L), (ActiveHours, 9L)], cut.Values.Select(v => (v.Key, v.Value)));
        }
    }

    [Fact]
    public async Task ABackupOfAnOlderVersionHasNoNumberAndUndoesAsBefore()
    {
        await Apply(Menu);
        var backup = _fx.Store.Get(Menu)!;
        backup.Value = null;
        _fx.Store.Save(backup);
        Assert.Equal(TweakState.Applied, _fx.Engine.Detect(Get(Menu), Facts).State);
        Assert.True(_fx.Engine.Revert(Get(Menu)).Success);
        Assert.Equal(400u, MenuDelay);
    }

    // ---------------- the changes file ----------------

    private TransferFile Export(params string[] ids)
    {
        var states = _fx.Engine.DetectAll(ids.Select(Get), Facts);
        return ChangeTransfer.Create(_fx.Store.All().Select(b => b.TweakId), ChangeTransfer.Exportable(states), Catalog, [], "2.0.0", "26300.1",
            new ExportSections { Existing = ChangeTransfer.SetOutside(states, _fx.Engine.CompareWithDefault).Ids, Values = ChangeTransfer.ValuesOf(states) }).File;
    }

    /// <summary>
    /// A version without numbers reads "tweaks" and "existing" and skips the rest: a change with a number of its own must not
    /// stand there, or that version would set the recommended one.
    /// </summary>
    [Fact]
    public async Task AFileCarriesTheNumbersWhereAnOlderVersionDoesNotMisreadThem()
    {
        await Apply(Menu);
        await Apply(Updates, 14);
        _fx.SystemParameters.Values[SystemParameter.MouseHoverTime] = 300; // on without Tunero
        var file = ChangeTransfer.Parse(ChangeTransfer.Serialize(Export(Menu, Updates, "personalize.hoverTimeShort")))!;
        Assert.Equal([Menu], file.Tweaks);
        Assert.Equal([(Menu, 100L), (Updates, 14L)], file.Values!.Select(v => (v.Key, v.Value)));
        Assert.Empty(file.Existing!);
        Assert.Equal(300, file.ExistingValues!["personalize.hoverTimeShort"]);
        Assert.Equal(3, file.Count);

        using var other = new EngineFixture();
        other.SystemParameters.Values[SystemParameter.MenuShowDelay] = 400;
        other.SystemParameters.Values[SystemParameter.MouseHoverTime] = 400;
        var plan = ChangeTransfer.Plan(file, Catalog, Facts, new HashSet<string>());
        Assert.Contains("personalize.hoverTimeShort", plan.Existing);
        foreach (var r in await other.Engine.ApplyBatchAsync(plan.Together, Facts, Options)) Assert.Equal(ApplyOutcome.Applied, r.Result.Outcome);
        Assert.Equal((100u, 300u), (other.SystemParameters.Values[SystemParameter.MenuShowDelay], other.SystemParameters.Values[SystemParameter.MouseHoverTime]));
        Assert.Equal("14", RegistryValue.Read(other.Registry, Hive.Machine, Policy, "DeferQualityUpdatesPeriodInDays")!.Data);
    }

    [Fact]
    public void AFileWithoutNumbersStillMeansTheRecommendedOne()
    {
        var file = ChangeTransfer.Parse($$"""{ "kind": "pcoptimizer-changes", "format": 1, "appVersion": "1.8.5", "windowsBuild": "26300.1", "created": "2026-10-01T10:00:00+02:00", "tweaks": [ "{{Menu}}" ], "priorities": [] }""")!;
        Assert.Equal(100, Assert.Single(ChangeTransfer.Plan(file, Catalog, Facts, new HashSet<string>()).Together).WrittenValue);
        // Here it is on with a number of the user: that is on, and stays.
        Assert.Equal(SkipReason.AlreadySet, Assert.Single(ChangeTransfer.Plan(file, Catalog, Facts, new HashSet<string> { Menu }).Skipped).Reason);
    }

    [Theory]
    [InlineData(45, SkipReason.ValueNotAllowed)]
    [InlineData(14, SkipReason.AlreadySet)]
    [InlineData(7, null)]
    public void AnImportComparesTheNumber(long number, SkipReason? skipped)
    {
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "2.0.0", "26300.1", DateTimeOffset.Now, [], []) { Values = new Dictionary<string, long> { [Updates] = number } };
        var plan = ChangeTransfer.Plan(file, Catalog, Facts, new HashSet<string> { Updates }, new TransferTargets(null, null, null) { Values = new Dictionary<string, long> { [Updates] = 14 } });
        Assert.Equal(skipped, plan.Skipped.SingleOrDefault()?.Reason);
        if (skipped is null) Assert.Equal(number, Assert.Single(plan.Together).WrittenValue);
    }

    [Fact]
    public void ANumberForAChangeWithoutOneIsLeftOutByName()
    {
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "2.0.0", "26300.1", DateTimeOffset.Now, [], []) { Values = new Dictionary<string, long> { ["personalize.darkMode"] = 3, ["not.known"] = 3 } };
        Assert.Equal([("personalize.darkMode", SkipReason.ValueNotAllowed), ("not.known", SkipReason.Unknown)],
            ChangeTransfer.Plan(file, Catalog, Facts, new HashSet<string>()).Skipped.Select(s => (s.Name, s.Reason)));
        Assert.Null(ChangeTransfer.Parse(ChangeTransfer.Serialize(file with { Values = new Dictionary<string, long> { [@"..\x"] = 1 } })));
    }
}
