using System.IO;
using System.Text.Json;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The Changes page through the window's view model on a fake PC: the list with its groups and filters, the search for a
/// cause from the first question to every end, a run that was cut off, what is said about restarts, and the history.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ChangesPageTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Trim = "storage.trimOn";
    private const string TestKey = @"SOFTWARE\TuneroTest\Changes";

    private readonly WindowFixture _window = new(Mouse, GameMode, Trim);
    private readonly string _language = Loc.Instance.Language;

    private MainViewModel Vm => _window.Vm;
    private ChangesViewModel Page => Vm.Changes;
    private FakeDialogs Dialogs => _window.App.Dialogs;
    private EngineFixture Pc => _window.App.Pc;
    private BackupStore Store => _window.App.Services.Store;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private static string T(string key, params object[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);

    private static TweakDefinition Test(string name, bool restart = false, bool signOut = false, bool preview = false, params Symptom[] canAffect) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe, Restart = restart, SignOut = signOut, Preview = preview, CanAffect = [.. canAffect],
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = TestKey, Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    private bool IsOn(string name) => RegistryValue.Read(Pc.Registry, Hive.Machine, TestKey, name) is { Existed: true, Data: "1" };

    /// <summary>Applies them one by one, as the switches do, and shows the page.</summary>
    private async Task Changes(params TweakDefinition[] tweaks)
    {
        await ReadyToChange();
        foreach (var t in tweaks) Assert.True(await Vm.Runner.ApplyAsync(t));
        await Shown();
    }

    private bool _ready;

    /// <summary>With the restore point of this session made, and without the change Tunero makes for it, which would be a row more.</summary>
    private async Task ReadyToChange()
    {
        if (_ready) return;
        _ready = true;
        Assert.True(await Vm.Runner.ApplyAsync(Test("first")));
        Assert.All(_window.App.Services.Engine.RevertAll(), r => Assert.True(r.Result.Success));
    }

    /// <summary>Windows restarted since the change: undoing it now needs a restart of its own.</summary>
    private void Restarted(string id)
    {
        var backup = Store.Get(id)!;
        backup.PendingRestartSince = null;
        Store.Save(backup);
    }

    private async Task Shown()
    {
        await _window.Settled();
        await Vm.RefreshChangesStateAsync();
    }

    private IEnumerable<ChangeRecordItem> Records => Page.Rows.OfType<ChangeRecordItem>();
    private IEnumerable<ChangeGroupRow> Headings => Page.Rows.OfType<ChangeGroupRow>();

    private void Pick(Symptom? symptom) => Page.Problem = Page.Symptoms.Single(s => s.Value.Picked && s.Value.Symptom == symptom);

    private static ChangeRecordItem Record(string id, DateTime time, string? run = null, bool canUndo = true) =>
        new(id, id, "", "", "", "Ok", canUndo) { Time = time, RunId = run };

    // The list.

    [Fact]
    public void ChangesAreGroupedByRunAndByDay()
    {
        var now = new DateTime(2026, 12, 23, 18, 0, 0);
        var groups = ChangesViewModel.Groups(
        [
            Record("single", now.AddHours(-3), "one"), Record("runA", now.AddHours(-2), "many"), Record("runB", now.AddHours(-1), "many"),
            Record("old", now.AddHours(-4)), Record("yesterday", now.AddDays(-1), "other"),
        ], now);
        Assert.Equal([["runB", "runA"], ["single", "old"], ["yesterday"]], groups.Select(g => g.Items.Select(i => i.TweakId).ToArray()));
        Assert.Equal(groups.Count, groups.Select(g => g.Key).Distinct().Count());
        // A heading over a single change has no undo of its own: the row has it.
        Assert.Equal([true, true, false], groups.Select(g => g.CanUndo));
        Assert.All(groups, g => Assert.True(char.IsUpper(g.Title[0])));
    }

    [Fact]
    public void AGroupIsUndoneAfterOneQuestion() => SingleThread.Run(async () =>
    {
        await ReadyToChange();
        await Vm.Runner.ApplyBatchAsync([Test("a", restart: true), Test("b")], "title", "summary");
        Restarted("test.a");
        await Changes(Test("c"));
        var group = Headings.Single(g => g.Key.StartsWith("run:", StringComparison.Ordinal));
        Dialogs.ConfirmApplyRequests.Clear();
        await Page.UndoGroupCommand.ExecuteAsync(group);
        await _window.Settled();

        var asked = Assert.Single(Dialogs.ConfirmApplyRequests);
        Assert.Equal(T("Changes_UndoGroupTitle"), asked.Title);
        Assert.Equal(2, asked.Items!.Count);
        Assert.Contains(asked.Badges, b => b.Text == Labels.Current.Get(Loc.Instance.Language, "badge.restart"));
        Assert.EndsWith(T("Result_FinishRestart"), Vm.ResultText);
        Assert.Equal((false, false, true), (IsOn("a"), IsOn("b"), IsOn("c")));
        Assert.Equal(["test.c"], Records.Select(r => r.TweakId));
    });

    [Fact]
    public void WhatWasDoneLastIsTheNewestRunOrTheOneChangeAfterIt()
    {
        var now = new DateTime(2026, 12, 23, 18, 0, 0);
        ChangeRecordItem older = Record("older", now.AddDays(-1), "old"), a = Record("a", now.AddHours(-2), "many"), b = Record("b", now.AddHours(-1), "many"), single = Record("single", now, "one");
        Assert.Equal([a, b], ChangesViewModel.Last([older, a, b]));
        Assert.Equal([single], ChangesViewModel.Last([older, a, b, single]));
        // Backups of 1.x know no run: only the newest, and never one that cannot be undone now.
        Assert.Equal(["y"], ChangesViewModel.Last([Record("x", now.AddMinutes(-1)), Record("y", now)]).Select(r => r.TweakId));
        Assert.Equal(["y"], ChangesViewModel.Last([Record("x", now.AddMinutes(-1)), Record("y", now), Record("off", now.AddMinutes(1), canUndo: false)]).Select(r => r.TweakId));
        // The same as Undo all: no second button for it.
        Assert.Empty(ChangesViewModel.Last([a, b]));
        Assert.Empty(ChangesViewModel.Last([single]));
        Assert.Empty(ChangesViewModel.Last([]));
    }

    [Fact]
    public void TheLastRunIsUndoneWithOneClick() => SingleThread.Run(async () =>
    {
        await Changes(Test("before"));
        Assert.Null(Page.UndoLastText);
        await Vm.Runner.ApplyBatchAsync([Test("a"), Test("b")], "title", "summary");
        await Shown();
        Assert.Equal(T("Changes_UndoLast", 2), Page.UndoLastText);
        Dialogs.ConfirmApplyRequests.Clear();
        await Page.UndoLastCommand.ExecuteAsync(null);
        await Shown();
        Assert.Equal(T("Changes_UndoLastTitle"), Assert.Single(Dialogs.ConfirmApplyRequests).Title);
        Assert.Equal((true, false, false), (IsOn("before"), IsOn("a"), IsOn("b")));
        Assert.Null(Page.UndoLastText);

        await Vm.Runner.ApplyAsync(Test("c"));
        await Shown();
        Assert.Equal(T("Changes_UndoLastOne"), Page.UndoLastText);
        // During a search for a cause the last ones may be off for the test: nothing offers to undo the ones before them as "the last".
        await StartSearch();
        Assert.Equal((true, null), (Page.Card is not null, Page.UndoLastText));
        await Step(Page.CancelSearchCommand);
        Assert.Equal(T("Changes_UndoLastOne"), Page.UndoLastText);
        await Page.UndoLastCommand.ExecuteAsync(null);
        Assert.Equal((true, false), (IsOn("before"), IsOn("c")));
    });

    /// <summary>The simple view names a change as its row on the Tweaks page does, and adds a line only when there is more to know.</summary>
    [Fact]
    public void ARowHasItsPlainWords() => SingleThread.Run(async () =>
    {
        await ReadyToChange();
        var mouse = TweakCatalog.Current.Get(Mouse)!;
        Assert.True(await Vm.Runner.ApplyAsync(mouse));
        await Shown();
        var row = Assert.Single(Records);
        var plain = PlainTexts.Of(Mouse, Loc.Instance.Language)!.Title;
        Assert.Equal((plain, null), (row.PlainTitle, row.PlainNote));
        Assert.Contains(plain, row.PlainUndoLabel, StringComparison.Ordinal);
        Assert.NotEqual(row.Title, row.PlainTitle);
        Page.Filter = plain;
        Assert.Single(Records);
    });

    [Fact]
    public void TheSearchBoxShowsInALongList() => SingleThread.Run(async () =>
    {
        var now = _window.Now;
        await Shown();
        Page.Show(Enumerable.Range(0, ChangesViewModel.FilterFrom).Select(i => Record($"row{i}", now.AddMinutes(-i))).ToList(), []);
        Assert.False(Page.ShowsFilter);
        Page.Show(Enumerable.Range(0, ChangesViewModel.FilterFrom + 1).Select(i => Record($"row{i}", now.AddMinutes(-i))).ToList(), []);
        Assert.True(Page.ShowsFilter);
        Page.Filter = "ROW15";
        Assert.Equal(["row15"], Records.Select(r => r.TweakId));
        Page.Filter = "nothing has this";
        Assert.True(Page is { NoMatch: true, IsEmpty: false, ShowsFilter: true });
        Assert.Equal(T("List_NoMatch"), _window.Said[^1]);
    });

    [Fact]
    public void ABackupThatCannotBeReadIsARowWithTheReason() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"));
        var file = Path.Combine(Store.BackupFolder, GameMode + ".json");
        File.WriteAllText(file, "{ not json");
        await Shown();
        var row = Assert.Single(Page.Rows.OfType<UnreadableRow>());
        Assert.Equal(T("Changes_UnreadableDamaged"), row.Reason);
        Assert.Contains(GameMode, row.File, StringComparison.Ordinal);
        Assert.Equal(TweakItemTitle(GameMode), row.Title);
        Assert.Contains(Headings, g => g.Key == "unreadable" && !g.CanUndo);
        // The readable one is still there, and picking a symptom leaves the files out.
        Assert.Single(Records);
        Pick(Symptom.Sound);
        Assert.Empty(Page.Rows.OfType<UnreadableRow>());
    });

    private static string TweakItemTitle(string id) => ChangeRunner.TitleOf(TweakCatalog.Current.Get(id)!, Loc.Instance.Language);

    [Fact]
    public void DetailsOpenTheExplanationInPlace() => SingleThread.Run(async () =>
    {
        foreach (var name in new[] { "AutoGameModeEnabled", "AllowAutoGameMode" })
            RegistryValue.Write(Pc.Registry, Hive.User, @"Software\Microsoft\GameBar", name, "dword", "0");
        await Vm.ScanAsync();
        // One the scan lists, and one of another page, which it does not.
        await Changes(TweakCatalog.Current.Get(GameMode)!, Test("a"));
        Vm.OpenChangesCommand.Execute(null);
        foreach (var record in Records.ToList())
        {
            Assert.True(record.HasDetails);
            await Page.ShowDetailsCommand.ExecuteAsync(record);
            Assert.Equal(record.TweakId, Assert.IsType<TweakItemViewModel>(Vm.SelectedItem).Tweak.Id);
            Assert.Equal(ViewModels.Page.Changes, Vm.CurrentPage);
        }
    });

    // Something is not working.

    /// <summary>
    /// Nothing can be noticed of a change that waits for its restart or that something turned off again. The symptom still
    /// finds it: it may have been the cause before.
    /// </summary>
    [Fact]
    public void OnlyAChangeInEffectCanBeNoticed() => SingleThread.Run(async () =>
    {
        await Changes(Test("on", canAffect: Symptom.Sound), Test("waits", restart: true, canAffect: Symptom.Sound), Test("gone", canAffect: Symptom.Sound));
        RegistryValue.Write(Pc.Registry, Hive.Machine, TestKey, "gone", "dword", "0");
        await Shown();
        Assert.Equal(T("Changes_Notice", Labels.Current.Get(Loc.Instance.Language, $"symptom.{Symptom.Sound}")), Notice("on"));
        foreach (var name in new[] { "waits", "gone" }) Assert.Null(Notice(name));
        Pick(Symptom.Sound);
        Assert.Equal(3, Records.Count());

        Restarted("test.waits");
        await Shown();
        Assert.NotNull(Notice("waits"));

        string? Notice(string name) => Records.Single(r => r.TweakId == "test." + name).NoticeText;
    });

    [Fact]
    public void ThePickedSymptomShowsItsChangesNewestFirst() => SingleThread.Run(async () =>
    {
        await Changes(Test("old", canAffect: Symptom.Sound), Test("other", canAffect: Symptom.Input), Test("new", canAffect: [Symptom.Input, Symptom.Sound]));
        Assert.True(Page.ShowsPicker);
        Assert.Null(Page.MatchText);
        Assert.All(Records, r => Assert.NotNull(r.NoticeText));
        Pick(Symptom.Sound);
        Assert.Equal(["test.new", "test.old"], Records.Select(r => r.TweakId));
        Assert.Equal(T("Culprit_Match", 2), Page.MatchText);
        Pick(Symptom.Printing);
        Assert.Empty(Records);
        Assert.Equal((T("Culprit_NoMatch"), false), (Page.MatchText, Page.NoMatch));
        // What no change names: all of them, and the way on.
        Pick(null);
        Assert.Equal((3, T("Culprit_OtherText")), (Records.Count(), Page.MatchText));
    });

    [Fact]
    public void EverySymptomIsOfferedOnceInBothLanguages() => SingleThread.Run(async () =>
    {
        await Shown();
        // As the combo box does when its list is replaced.
        Page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Page.Symptoms)) Page.Problem = null!;
        };
        Pick(Symptom.Network);
        foreach (var lang in new[] { "de", "en" })
        {
            Loc.Instance.SetLanguage(lang);
            await _window.Settled();
            Assert.Equal(Enum.GetValues<Symptom>().Length + 2, Page.Symptoms.Count);
            Assert.Equal(Page.Symptoms.Count, Page.Symptoms.Select(s => s.Text).Distinct().Count());
            Assert.Equal((Symptom?)Symptom.Network, Page.Problem.Value.Symptom);
            Assert.Contains(Page.Problem, Page.Symptoms);
        }
    });

    private async Task StartSearch()
    {
        await Page.StartSearchCommand.ExecuteAsync(null);
        await Shown();
    }

    private async Task Step(CommunityToolkit.Mvvm.Input.IAsyncRelayCommand command)
    {
        await command.ExecuteAsync(null);
        await Shown();
    }

    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    [InlineData("c")]
    public void TheSearchFindsTheChange(string culprit) => SingleThread.Run(async () =>
    {
        await Changes(Test("a"), Test("b"), Test("c"));
        Dialogs.ConfirmApplyRequests.Clear();
        await StartSearch();
        var asked = Assert.Single(Dialogs.ConfirmApplyRequests);
        Assert.Equal((T("Culprit_StartTitle"), 3), (asked.Title, asked.Items!.Count));
        Assert.Equal((false, false, false), (IsOn("a"), IsOn("b"), IsOn("c")));
        Assert.True(Page is { Card: { Asks: true, CanCancel: true, Found: false }, ShowsPicker: false });
        Assert.Equal(T("Culprit_AllOff", 3), Page.Card.Text);
        Assert.All(Records, r => Assert.Equal((false, "Neutral"), (r.CanUndo, r.Status)));
        Assert.Contains(Vm.Banners, b => b.Text == T("Banner_Search", 3));

        for (var i = 0; !Page.Card!.Found; i++)
        {
            Assert.True(i < 4);
            await Step(IsOn(culprit) ? Page.AnswerStillThereCommand : Page.AnswerGoneCommand);
        }
        Assert.Contains(Records.Single(r => r.TweakId == "test." + culprit).Title, Page.Card.Text, StringComparison.Ordinal);
        await Step(Page.KeepOffCommand);
        Assert.Null(Page.Card);
        Assert.DoesNotContain(Records, r => r.TweakId == "test." + culprit);
        Assert.All(new[] { "a", "b", "c" }, n => Assert.Equal(n != culprit, IsOn(n)));
        Assert.DoesNotContain(Vm.Banners, b => b.ActionText == T("Banner_SearchGo"));
    });

    [Fact]
    public void StillThereWithEverythingOffIsNotTunero() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"), Test("b"));
        await StartSearch();
        await Step(Page.AnswerStillThereCommand);
        Assert.Equal(T("Culprit_EndNotTunero"), Vm.ResultText);
        Assert.Null(Page.Card);
        Assert.True(Page.ShowsPicker);
        Assert.Equal((true, true), (IsOn("a"), IsOn("b")));
    });

    [Fact]
    public void TheFoundChangeCanComeBack() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"));
        await StartSearch();
        await Step(Page.AnswerGoneCommand);
        Assert.True(Page.Card!.Found);
        await Step(Page.TurnOnCommand);
        Assert.Null(Page.Card);
        Assert.True(IsOn("a"));
        Assert.True(Store.Exists("test.a"));
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void CancellingTurnsEverythingOnAgain(int answers) => SingleThread.Run(async () =>
    {
        await Changes(Test("a"), Test("b"), Test("c"), Test("d"));
        await StartSearch();
        for (var i = 0; i < answers; i++) await Step(Page.AnswerGoneCommand);
        await Step(Page.CancelSearchCommand);
        Assert.Equal(T("Culprit_EndCancelled"), Vm.ResultText);
        Assert.Null(Page.Card);
        Assert.All(new[] { "a", "b", "c", "d" }, n => Assert.True(IsOn(n)));
    });

    [Fact]
    public void ACancelledConfirmationStartsNothing() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"));
        Dialogs.ConfirmApplyResult = null;
        await StartSearch();
        Assert.Null(Page.Card);
        Assert.True(IsOn("a"));
    });

    /// <summary>The state is on the disk: a window that opens later shows the same question.</summary>
    [Fact]
    public void ASearchGoesOnInTheNextWindow() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"), Test("b"));
        await StartSearch();
        var text = Page.Card!.Text;
        Page.ShowRunning(null, null);
        Assert.Null(Page.Card);
        await Vm.RefreshChangesStateAsync();
        Assert.Equal(text, Page.Card?.Text);
    });

    [Fact]
    public void AStepThatWasCutOffIsOfferedAgain() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"), Test("b"));
        await StartSearch();
        var file = Path.Combine(Store.Root, "culprit-search.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json[json.Single(p => p.Key.Equals("switching", StringComparison.OrdinalIgnoreCase)).Key] = true;
        File.WriteAllText(file, json.ToJsonString());
        await Shown();
        Assert.Equal((T("Culprit_CutOff"), false, true), (Page.Card!.Text, Page.Card.Asks, Page.Card.CanCancel));
        // How many are off by now is not known.
        Assert.Contains(Vm.Banners, b => b.Text == T("Banner_SearchCutOff"));
        await Step(Page.RetrySearchCommand);
        Assert.True(Page.Card!.Asks);
    });

    [Fact]
    public void AnAnswerBeforeTheRestartIsAskedAbout() => SingleThread.Run(async () =>
    {
        await Changes(Test("a", restart: true), Test("b"));
        Restarted("test.a");
        await StartSearch();
        Assert.Equal((T("Culprit_RestartFirst"), true), (Page.Card!.First, Page.Card.OffersRestart));
        Dialogs.Answer = false;
        Dialogs.Asked.Clear();
        await Step(Page.AnswerGoneCommand);
        Assert.Equal([T("Culprit_AnswerEarlyTitle")], Dialogs.Asked);
        Assert.Equal((false, false), (IsOn("a"), IsOn("b")));
        Dialogs.Answer = true;
        await Step(Page.AnswerGoneCommand);
        Assert.NotEqual(IsOn("a"), IsOn("b"));
    });

    [Fact]
    public void NothingIsAppliedWhileASearchRuns() => SingleThread.Run(async () =>
    {
        await Changes(Test("a"), Test("b"));
        await StartSearch();
        Dialogs.ConfirmApplyRequests.Clear();
        Assert.False(await Vm.Runner.ApplyAsync(Test("new")));
        Assert.Empty(await Vm.Runner.ApplyBatchAsync([Test("new")], "title", "summary"));
        Assert.Empty(Dialogs.ConfirmApplyRequests);
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, TweakEngine.SearchBlock), Vm.ResultText);
        Assert.False(IsOn("new"));
    });

    // A run that was cut off.

    /// <summary>The note of a run of a, b and c that ended after the first, as the next start finds it.</summary>
    private async Task CutOff(RunKind kind = RunKind.Apply)
    {
        await Changes(Test("a"));
        CutOffRun([Test("a"), Test("b"), Test("c")], done: 1, kind: kind);
    }

    private void CutOffRun(TweakDefinition[] tweaks, int done, string? setup = null, Dictionary<string, long>? numbers = null, RunKind kind = RunKind.Apply, TweakDefinition[]? next = null)
    {
        List<PlannedChange> Planned(TweakDefinition[] of) => of.Select(t => new PlannedChange(t.Id)
            { Definition = JsonSerializer.Serialize(t, TweakCatalog.JsonOptions), Value = numbers?.TryGetValue(t.Id, out var n) == true ? n : null }).ToList();
        File.WriteAllText(Path.Combine(Store.Root, RunJournal.FileName), JsonSerializer.Serialize(
            new RunState { Kind = kind, Started = DateTimeOffset.Now.AddMinutes(-5), Changes = Planned(tweaks), Next = next is null ? null : Planned(next), Done = done, Setup = setup },
            new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } }));
        var run = _window.App.Services.Session.InterruptedRun();
        Assert.NotNull(run);
        // As after a start: the window keeps it, so a refresh in the background shows the card again instead of taking it away.
        Vm.Interrupted = run;
        Page.ShowRunning(null, run);
    }

    /// <summary>The card about it names the changes as the rows do: in everyday words in the simple view, by their page in the full one.</summary>
    [Fact]
    public void ACutOffRunIsNamedInTheWordsOfTheView() => SingleThread.Run(() =>
    {
        var known = _window.App.Services.Catalog.Get("explorer.fileExtensions")!;
        CutOffRun([known, Test("b")], done: 0);
        var lang = Loc.Instance.Language;
        foreach (var full in new[] { false, true, false })
        {
            _window.Vm.ShowFullViewForSession(full);
            Assert.Contains(full ? ChangeRunner.TitleOf(known, lang) : ChangeRunner.PlainTitle(known, lang), Page.InterruptedCard!.NotDone, StringComparison.Ordinal);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public void ACutOffRunIsFinished() => SingleThread.Run(async () =>
    {
        await CutOff();
        Assert.True(Page.InterruptedCard is { OffersUndo: true, Done: not null });
        Assert.Contains(T("Banner_Interrupted", 1, 3), Page.Banners().Select(b => b.Text));
        await Page.FinishRunCommand.ExecuteAsync(null);
        Assert.Equal((true, true, true), (IsOn("a"), IsOn("b"), IsOn("c")));
        Assert.Null(Page.InterruptedCard);
        Assert.Null(_window.App.Services.Session.InterruptedRun());
    });

    /// <summary>A number of the user's own and a change with a question of its own: one sheet for all of it, and the setup stays the one that asked.</summary>
    [Fact]
    public void ACutOffRunIsFinishedWithItsNumbersAndItsSetup() => SingleThread.Run(async () =>
    {
        await ReadyToChange();
        const string select = "explorer.multiSelectMenu";
        var number = TweakCatalog.Current.Get(select)!;
        var own = Test("own", preview: true);
        Assert.False(own.IsBatchSafe);
        CutOffRun([number, own, Test("left")], done: 0, setup: "work", new() { [select] = 64 });
        Dialogs.ConfirmApplyRequests.Clear();
        Dialogs.Confirming = request =>
        {
            request.Sheet!.Rows.Single(r => r.Tweak.Id == "test.own").IsTicked = true;
            request.Sheet.Rows.Single(r => r.Tweak.Id == "test.left").IsTicked = false;
            return Dialogs.ConfirmApplyResult;
        };
        await Page.FinishRunCommand.ExecuteAsync(null);
        Assert.Single(Dialogs.ConfirmApplyRequests);
        Assert.Equal((true, false), (IsOn("own"), IsOn("left")));
        Assert.Equal(64, _window.App.Services.Engine.Detect(number, _window.Scan.BaseFacts).CurrentValue);
        Assert.Equal("work", Store.Get(select)!.Setup);
        // What the user left out is decided: the run is not named again.
        Assert.Null(Page.InterruptedCard);
        Assert.Null(_window.App.Services.Session.InterruptedRun());
    });

    /// <summary>
    /// A switch of setups that was cut off while it took back the first one: finishing it is the rest of the switch. It undid
    /// the rest and never turned on the second.
    /// </summary>
    [Fact]
    public void ACutOffSwitchIsFinishedAsASwitch() => SingleThread.Run(async () =>
    {
        const string extensions = "explorer.fileExtensions";
        await ReadyToChange();
        await Vm.Runner.ApplyBatchAsync([Test("a"), Test("b")], "", "", new ApplyOptions { Setup = "Home" });
        new Optimizer.Core.Setups.SetupStore(Store, TweakCatalog.Current).Save(new Optimizer.Core.Setups.Setup("Work", [new(extensions)]));
        Assert.True((await _window.App.Services.Session.UndoAsync(Test("a"))).Success);
        CutOffRun([Test("a"), Test("b")], done: 1, setup: "Work", kind: RunKind.Undo);
        Assert.Contains("Work", Page.InterruptedCard!.Text, StringComparison.Ordinal);
        Assert.False(Page.InterruptedCard.OffersUndo);

        // Cancelled: nothing is decided.
        Dialogs.ConfirmApplyResult = null;
        await Page.FinishRunCommand.ExecuteAsync(null);
        Assert.NotNull(Page.InterruptedCard);

        Dialogs.ConfirmApplyResult = new ConfirmResult(false);
        await Page.FinishRunCommand.ExecuteAsync(null);
        Assert.Equal((false, false, "Work"), (IsOn("a"), IsOn("b"), Store.Get(extensions)?.Setup));
        Assert.Null(Page.InterruptedCard);
        Assert.Null(_window.App.Services.Session.InterruptedRun());
        Assert.Equal("Work", Setups.Current);
    });

    private Optimizer.Core.Setups.SetupStore Setups => new(Store, TweakCatalog.Current);

    /// <summary>Cut off in its second half: with the rest of it applied the setup is the one in use.</summary>
    [Fact]
    public void ASwitchCutOffWhileItAppliesIsInUseAfterwards() => SingleThread.Run(async () =>
    {
        await ReadyToChange();
        Setups.Save(new Optimizer.Core.Setups.Setup("Work", [new(Mouse)]));
        CutOffRun([TweakCatalog.Current.Get(Mouse)!], done: 0, setup: "Work");
        Assert.Null(Setups.Current);
        await Page.FinishRunCommand.ExecuteAsync(null);
        Assert.Equal(("Work", "Work"), (Store.Get(Mouse)?.Setup, Setups.Current));
    });

    /// <summary>Cut off when the first setup was taken back and nothing of the second was on: it is named, and finishing it turns the second one on.</summary>
    [Fact]
    public void ASwitchCutOffBetweenItsHalvesIsFinished() => SingleThread.Run(async () =>
    {
        await ReadyToChange();
        Setups.Save(new Optimizer.Core.Setups.Setup("Work", [new(Mouse)]));
        var mouse = TweakCatalog.Current.Get(Mouse)!;
        CutOffRun([Test("a")], done: 0, setup: "Work", kind: RunKind.Undo, next: [mouse]);
        Assert.False(Page.InterruptedCard!.OffersUndo);
        Assert.Contains(ChangeRunner.TitleOf(mouse, Loc.Instance.Language), Page.InterruptedCard.NotDone, StringComparison.Ordinal);
        await Page.FinishRunCommand.ExecuteAsync(null);
        Assert.Equal(("Work", "Work"), (Store.Get(Mouse)?.Setup, Setups.Current));
        Assert.Null(Page.InterruptedCard);
        Assert.Null(_window.App.Services.Session.InterruptedRun());
    });

    [Fact]
    public void ACutOffRunIsUndone() => SingleThread.Run(async () =>
    {
        await CutOff();
        await Page.UndoRunCommand.ExecuteAsync(null);
        Assert.False(IsOn("a"));
        Assert.Null(Page.InterruptedCard);
    });

    [Fact]
    public void ACutOffRunStaysNamedUntilItIsDecided() => SingleThread.Run(async () =>
    {
        await CutOff();
        Dialogs.ConfirmApplyResult = null;
        await Page.FinishRunCommand.ExecuteAsync(null);
        await Page.UndoRunCommand.ExecuteAsync(null);
        Assert.NotNull(Page.InterruptedCard);
        await Page.LeaveRunCommand.ExecuteAsync(null);
        Assert.Null(Page.InterruptedCard);
        Assert.Empty(Page.Banners());
        Assert.True(IsOn("a"));
    });

    // Restart and sign-out.

    [Theory]
    [InlineData(true, false, "badge.restart", "Result_FinishRestart")]
    [InlineData(false, true, "badge.signOut", "Result_FinishSignOut")]
    public void UndoSaysWhatItStillNeeds(bool restart, bool signOut, string badge, string sentence) => SingleThread.Run(async () =>
    {
        await Changes(Test("a", restart, signOut), Test("b"));
        Restarted("test.a");
        Dialogs.ConfirmApplyRequests.Clear();
        await Vm.UndoRecordCommand.ExecuteAsync("test.a");
        Assert.Equal([Labels.Current.Get(Loc.Instance.Language, badge)], Assert.Single(Dialogs.ConfirmApplyRequests).Badges.Select(b => b.Text));
        Assert.Contains(T(sentence), Vm.ResultText, StringComparison.Ordinal);
        Assert.EndsWith(T("Changes_Left", 1), Vm.ResultText);
        await Vm.UndoRecordCommand.ExecuteAsync("test.b");
        Assert.Empty(Dialogs.ConfirmApplyRequests[^1].Badges);
        Assert.DoesNotContain(T(sentence), Vm.ResultText, StringComparison.Ordinal);
    });

    [Fact]
    public void AChangeAndItsUndoNeedNoSignOut() => SingleThread.Run(async () =>
    {
        await Changes(Test("a", signOut: true));
        Assert.Equal(1, Vm.Runner.WaitForSignIn);
        await Vm.UndoRecordCommand.ExecuteAsync("test.a");
        Assert.Equal(0, Vm.Runner.WaitForSignIn);
    });

    [Fact]
    public void RestartNowAsksFirst()
    {
        Dialogs.Answer = false;
        Vm.RestartWindowsCommand.Execute(null);
        Assert.Equal(0, _window.Restarts);
        Dialogs.Answer = true;
        Vm.RestartWindowsCommand.Execute(null);
        Assert.Equal(1, _window.Restarts);
        Assert.Equal([T("Restart_Title"), T("Restart_Title")], Dialogs.Asked);
    }

    // The history.

    private HistoryViewModel History => Page.History;

    private void Past(params HistoryRecord[] records) => History.Preview(records);

    private DateTimeOffset Ago(int days) => new DateTimeOffset(_window.Now).AddDays(-days);

    [Fact]
    public void TheHistoryIsFilteredByKindDateAndText() => SingleThread.Run(async () =>
    {
        await Shown();
        Past(new ChangeRecord { Tweak = GameMode, Run = "1", Time = Ago(0) }, new UndoRecord { Tweak = Mouse, Run = "2", Time = Ago(3) },
            new ChangeRecord { Tweak = Mouse, Run = "3", Time = Ago(20), Result = HistoryResult.Failed, Error = "Access is denied." }, new ScanRecord { Profile = "gaming", Score = 90, Time = Ago(1) });
        Assert.Equal(3, History.Rows.Count);
        Assert.True(History.Rows[^1].Lines.Single().Failed);
        History.Period = History.Periods.Single(p => p.Value == 7);
        Assert.Equal(2, History.Rows.Count);
        History.Kind = History.Kinds.Single(k => k.Value == HistoryKind.Undo);
        Assert.Contains(TweakItemTitle(Mouse), Assert.Single(History.Rows).Lines.Single().Text, StringComparison.Ordinal);
        History.Kind = History.Kinds.Single(k => k.Value == HistoryKind.Scan);
        Assert.Single(History.Rows);
        History.Kind = History.Kinds[0];
        History.Period = History.Periods[0];
        History.Search = TweakItemTitle(GameMode).ToUpperInvariant();
        Assert.Single(History.Rows);
        History.Search = "nothing has this";
        Assert.True(History is { NoMatch: true, IsEmpty: false, CanExport: false });
        Assert.Equal(T("List_NoMatch"), _window.Said[^1]);
    });

    /// <summary>Only a scan so far, as after Delete history: nobody chose a filter, so the tab says that nothing is here yet.</summary>
    [Fact]
    public void AHistoryWithOnlyAScanSaysThatNothingIsHereYet()
    {
        Past(new ScanRecord { Profile = "gaming", Score = 90, Time = Ago(0) });
        Assert.True(History is { IsEmpty: true, NoMatch: false, CanExport: false });
        History.Period = History.Periods.Single(p => p.Value == 7);
        Assert.True(History is { IsEmpty: false, NoMatch: true });
        History.Period = History.Periods[0];
        History.Kind = History.Kinds.Single(k => k.Value == HistoryKind.Scan);
        Assert.True(History is { IsEmpty: false, NoMatch: false, CanExport: true });
    }

    [Fact]
    public void ALongHistoryShowsInSteps()
    {
        Past([.. Enumerable.Range(0, HistoryViewModel.Step + 5).Select(i => new UndoRecord { Tweak = Mouse, Run = $"{i}", Time = Ago(i) })]);
        Assert.Equal((HistoryViewModel.Step, true), (History.Rows.Count, History.HasMore));
        History.ShowMoreCommand.Execute(null);
        Assert.Equal((HistoryViewModel.Step + 5, false), (History.Rows.Count, History.HasMore));
    }

    [Fact]
    public void ALongRunIsFolded()
    {
        Past([.. Enumerable.Range(0, 9).Select(_ => new ChangeRecord { Tweak = Mouse, Run = "1", Time = Ago(1) })]);
        var row = Assert.Single(History.Rows);
        Assert.Equal((true, HistoryRunRow.Folded), (row.IsLong, row.Lines.Count));
        row.ToggleCommand.Execute(null);
        Assert.Equal((9, T("Past_Less")), (row.Lines.Count, row.ToggleText));
    }

    [Fact]
    public void TheExportHoldsWhatTheFiltersLeave() => SingleThread.Run(async () =>
    {
        await Shown();
        Past(new ChangeRecord { Tweak = GameMode, Run = "1", Time = Ago(0) }, new UndoRecord { Tweak = Mouse, Run = "2", Time = Ago(3) });
        History.Kind = History.Kinds.Single(k => k.Value == HistoryKind.Undo);
        var folder = TestFolders.Create("history-export");
        try
        {
            Dialogs.SaveFile = Path.Combine(folder, "history.csv");
            await History.ExportCommand.ExecuteAsync(null);
            var lines = File.ReadAllLines(Dialogs.SaveFile);
            Assert.Equal(2, lines.Length);
            Assert.Contains(TweakItemTitle(Mouse), lines[1], StringComparison.Ordinal);
            Assert.Equal(T("Startup_Exported", 1, "history.csv"), Vm.ResultText);
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    });

    [Fact]
    public void TheHistoryFollowsTheLanguage() => SingleThread.Run(async () =>
    {
        await Shown();
        Past(new UndoRecord { Tweak = Mouse, Run = "1", Time = Ago(3) });
        History.Kind = History.Kinds.Single(k => k.Value == HistoryKind.Undo);
        var before = History.Rows.Single().Lines.Single().Text;
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.Periods)) History.Period = null!;
            if (e.PropertyName == nameof(History.Kinds)) History.Kind = null!;
        };
        Loc.Instance.SetLanguage("de");
        await _window.Settled();
        Assert.Equal((HistoryKind?)HistoryKind.Undo, History.Kind.Value);
        Assert.Contains(History.Kind, History.Kinds);
        Assert.Contains(History.Period, History.Periods);
        Assert.NotEqual(before, History.Rows.Single().Lines.Single().Text);
    });

    /// <summary>Every record has a text of its own in both languages, never a key.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryRecordHasAText(string lang)
    {
        Loc.Instance.SetLanguage(lang);
        HistoryRecord[] records =
        [
            new ChangeRecord { Tweak = Mouse }, new UndoRecord { Tweak = "gone.tweak" }, new ReapplyRecord { Tweak = Mouse }, new CleanupRecord { Areas = ["cleanup.windowsTemp"], Bytes = 1 << 30 },
            new QuickFixRecord { Fix = "Dns" }, new UpdatedRecord { From = "1.0.0", To = "2.0.0" }, new ScanRecord { Profile = "gaming", Score = 90 },
        ];
        Assert.All(records, r =>
        {
            var text = HistoryText.Of(r, lang);
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.DoesNotContain("Past_", text, StringComparison.Ordinal);
            Assert.DoesNotContain("cleanup.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("{", text, StringComparison.Ordinal);
        });
        Assert.All(History.Kinds.Select(k => k.Text).Concat(History.Periods.Select(p => p.Text)), t => Assert.DoesNotContain("Past_", t, StringComparison.Ordinal));
    }

    /// <summary>A removed app has the name the Remove apps page gives it; one the catalog does not know keeps its package name.</summary>
    [Fact]
    public void ARemovedAppHasItsName()
    {
        var known = Optimizer.Core.Catalog.CatalogData.Current.Appx.Apps.First(a => a.Matches("Microsoft.BingNews"));
        Assert.NotEqual("Microsoft.BingNews", known.Label("en"));
        Assert.Equal(T("Past_AppRemoved", known.Label("en")), HistoryText.Of(new AppRemovedRecord { Name = "Microsoft.BingNews" }, "en"));
        Assert.Equal(T("Past_AppRemoved", "Contoso.App"), HistoryText.Of(new AppRemovedRecord { Name = "Contoso.App" }, "en"));
    }

    // The copy of the setup, and the keyboard.

    [Fact]
    public void TheExportSaysWhereToKeepTheFile()
    {
        var windows = Path.GetPathRoot(Environment.SystemDirectory)!;
        Assert.Equal(T("Transfer_KeepWindowsDrive"), MainViewModel.WhereToKeep(Path.Combine(windows, "Users", "setup.json")));
        var other = windows.StartsWith('Q') ? @"R:\" : @"Q:\";
        Assert.Equal(T("Transfer_KeepOther", other.TrimEnd('\\')), MainViewModel.WhereToKeep(other + "setup.json"));
    }

    [Fact]
    public void ARowKeepsItsPlaceForTheKeyboard()
    {
        Assert.Equal(RowFocus.KeyOf(Record("a", _window.Now)), RowFocus.KeyOf(Record("a", _window.Now.AddDays(-1))));
        Assert.NotEqual(RowFocus.KeyOf(Record("a", _window.Now)), RowFocus.KeyOf(Record("b", _window.Now)));
        Assert.NotNull(RowFocus.KeyOf(new ChangeGroupRow("day:1", "Today", [], true)));
        Assert.NotNull(RowFocus.KeyOf(new UnreadableRow("a", "b", @"C:\x.json")));
    }
}
