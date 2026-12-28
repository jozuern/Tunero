using System.Text.Json;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Profiles;
using Optimizer.Core.Setups;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// One sheet for every change, without its window: the ticks before, the marks while it runs, the result with its own undo,
/// and what it says when something did not work.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ChangeSheetTests : IDisposable
{
    private const string Extensions = "explorer.fileExtensions", EndTask = "explorer.endTask", ThisPc = "office.launchToThisPc", TestKey = @"SOFTWARE\TuneroTest\Sheet";

    private readonly AppFixture _app = new();
    private readonly List<ResultMessage> _bar = [];
    private Exception? _failed;

    public ChangeSheetTests()
    {
        // Existing ones, so that no change of these tests asks about the restore point.
        Pc.RestorePoints.Enabled = true;
        _app.Runner.Status += (_, m) => _bar.Add(m);
    }

    private EngineFixture Pc => _app.Pc;
    private FakeDialogs Dialogs => _app.Dialogs;

    public void Dispose()
    {
        _app.Dispose();
        // The runner turns an error into a result line, a failed check in a confirmation too.
        if (_failed is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(_failed);
    }

    private static string T(string key, params object[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);
    private static TweakDefinition Known(string id) => TweakCatalog.Current.Get(id)!;

    private static TweakDefinition Test(string name, bool restart = false, bool signOut = false, bool preview = false, params TweakAction[] more) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe, Restart = restart, SignOut = signOut, Preview = preview,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = TestKey, Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }, .. more],
    };

    /// <summary>"Improved" is what Tunero says of its own suggestions; what somebody ticked in the list is changed.</summary>
    [Fact]
    public async Task OnlyWhatTuneroRecommendsIsImproved()
    {
        await _app.Runner.ApplyBatchAsync([Test("a"), Test("b")], "Title", "Text");
        Assert.Equal(T("Sheet_DoneChanged", 2), Sheet.Headline);
        await _app.Runner.ApplyBatchAsync([Test("c"), Test("d")], "Title", "Text", new ApplyOptions(), improves: true);
        Assert.Equal(T("Sheet_DoneImproved", 2), Sheet.Headline);
    }

    /// <summary>A change that Windows refuses half-way.</summary>
    private TweakDefinition Refused(string name)
    {
        Pc.Services.Start["Refuses"] = ServiceStart.Automatic;
        Pc.Services.FailOnWrite.Add("Refuses");
        return Test(name, more: new ServiceAction { Name = "Refuses", StartType = ServiceStart.Disabled });
    }

    private bool IsOn(string name) => RegistryValue.Read(Pc.Registry, Hive.Machine, TestKey, name) is { Existed: true, Data: "1" };

    private ChangeSheet Sheet => Dialogs.ConfirmApplyRequests[^1].Sheet!;

    /// <summary>Goes on after <paramref name="before"/> saw the sheet of the question.</summary>
    private void Answer(Action<ChangeSheet> before) => Dialogs.Confirming = request =>
    {
        try
        {
            before(request.Sheet!);
        }
        catch (Exception ex)
        {
            _failed ??= ex;
        }
        return new ConfirmResult(false);
    };

    private static void Untick(ChangeSheet sheet, string name) => sheet.Rows.Single(r => r.Tweak.Id == "test." + name).IsTicked = false;

    /// <summary>The change Tunero makes for the restore point of a session has its place in the lists; not in these tests.</summary>
    private async Task Started()
    {
        Assert.True(await _app.Runner.ApplyAsync(Test("first")));
        Assert.All(_app.Services.Engine.RevertAll(), r => Assert.True(r.Result.Success));
        Dialogs.ConfirmApplyRequests.Clear();
        _bar.Clear();
    }

    private Task<IReadOnlyList<BatchItemResult>> Apply(params TweakDefinition[] tweaks) => _app.Runner.ApplyBatchAsync(tweaks, "Title", "Summary");

    // ---------------- the question ----------------

    [Fact]
    public void ATickTakenAwayLeavesThatChangeOut() => SingleThread.Run(async () =>
    {
        await Started();
        Answer(sheet =>
        {
            Assert.Equal((SheetState.Question, T("Sheet_Go", 3), T("Sheet_Ticked", 3, 3)), (sheet.State, sheet.Primary, sheet.TickedText));
            Untick(sheet, "b");
            Assert.Equal((T("Sheet_Go", 2), T("Sheet_Ticked", 2, 3), true), (sheet.Primary, sheet.TickedText, sheet.CanGo));
        });
        var results = await Apply(Test("a"), Test("b"), Test("c"));
        Assert.Equal(["test.a", "test.c"], results.Select(r => r.Tweak.Id));
        Assert.Equal((true, false, true), (IsOn("a"), IsOn("b"), IsOn("c")));
        Assert.Equal((T("Sheet_DoneChanged", 2), "test.a, test.c"), (Sheet.Headline, string.Join(", ", Sheet.Shown.Select(r => r.Title))));
    });

    [Fact]
    public void WithoutATickThereIsNothingToGoOnWith()
    {
        var sheet = new ChangeSheet([new SheetRow(Test("a"), "A")], isBatch: true);
        Assert.Equal((T("Sheet_GoOne"), true, false), (sheet.Primary, sheet.CanGo, sheet.OffersAll));
        sheet.Rows[0].IsTicked = false;
        Assert.Equal((T("Sheet_GoNone"), false), (sheet.Primary, sheet.CanGo));
        Assert.Equal(T("Sheet_GoUndoOne"), new ChangeSheet([new SheetRow(Test("a"), "A")], isBatch: true, undoes: true).Primary);
    }

    /// <summary>From four rows on; five to eight are the usual number of a set of the simple view.</summary>
    [Fact]
    public void OneTickIsForAllOfThem()
    {
        var sheet = new ChangeSheet([.. Enumerable.Range(0, 6).Select(i => new SheetRow(Test($"{i}"), $"{i}"))], isBatch: true);
        Assert.Equal((true, true), (sheet.OffersAll, sheet.AllTicked));
        sheet.Rows[2].IsTicked = false;
        Assert.Null(sheet.AllTicked);
        sheet.AllTicked = false;
        Assert.Equal((0, false), (sheet.Ticked.Count, sheet.AllTicked));
        sheet.AllTicked = true;
        Assert.Equal(6, sheet.Ticked.Count);
    }

    /// <summary>What asks on its own keeps its sentence, stands apart and gets its tick from the user alone, never from "All".</summary>
    [Fact]
    public void AChangeWithAQuestionOfItsOwnIsNeverTickedSilently() => SingleThread.Run(async () =>
    {
        await Started();
        Answer(sheet =>
        {
            var own = sheet.Rows[^1];
            Assert.Equal(("test.own", T("Sheet_OnlyTicked"), false), (own.Tweak.Id, own.Group, own.IsTicked));
            Assert.Contains(Labels.Current.Get(Loc.Instance.Language, "preview.warning"), own.Asks, StringComparison.Ordinal);
            Assert.Equal([T("Sheet_Together")], sheet.Rows.SkipLast(1).Select(r => r.Group).Distinct());
            sheet.AllTicked = true;
            Assert.False(own.IsTicked);
        });
        TweakDefinition[] tweaks = [Test("own", preview: true), Test("a"), Test("b"), Test("c"), Test("d")];
        await Apply(tweaks);
        Assert.Equal((false, true), (IsOn("own"), IsOn("a")));
        Answer(sheet => sheet.Rows[^1].IsTicked = true);
        var results = await Apply(tweaks);
        Assert.Equal((true, ApplyOutcome.Applied), (IsOn("own"), results.Single(r => r.Tweak.Id == "test.own").Result.Outcome));
    });

    [Fact]
    public void ExactValuesAreOpenInTheFullViewAndFoldedInTheSimpleOneAlsoForUndo() => SingleThread.Run(async () =>
    {
        await Started();
        foreach (var full in new[] { true, false })
        {
            var runner = Runner(full);
            await runner.ApplyBatchAsync([Test("a"), Test("b")], "Title", "Summary");
            Assert.Equal((full, false), (Sheet.ShowsValues, Sheet.Rows.Any(r => r.Values.Count == 0)));
            await runner.UndoAsync(Test("a"));
            Assert.Equal((full, false), (Sheet.ShowsValues, Sheet.Rows.Any(r => r.Values.Count == 0)));
            await runner.UndoAllAsync();
            Assert.Equal((full, false), (Sheet.ShowsValues, Sheet.Rows.Any(r => r.Values.Count == 0)));
        }
    });

    private ChangeRunner Runner(bool full, Action? restart = null, Action? signOut = null, params string[] gone) =>
        new(_app.Services, Dialogs, () => _app.Host.Facts, () => false, _app.Services.Session) { FullView = () => full, RestartWindows = restart, SignOut = signOut, AppsGone = () => gone };

    /// <summary>The simple view: what people notice, in the words of the plain texts, and at most one caution per row.</summary>
    [Fact]
    public void TheSimpleViewSaysItInEverydayWords() => SingleThread.Run(async () =>
    {
        await Started();
        await Runner(full: false).ApplyBatchAsync([Known(Extensions), Known(EndTask)], "Title", "Summary");
        var lang = Loc.Instance.Language;
        foreach (var row in Sheet.Rows)
        {
            Assert.Equal((PlainTexts.Of(row.Tweak.Id, lang)!.Title, PlainTexts.Of(row.Tweak.Id, lang)!.Notice), (row.Title, row.Notice));
            Assert.InRange(row.Tags.Count(t => t.Caution), 0, 1);
        }
        // One change alone has the same few tags; "Safe" and "Reversible" are for the full view.
        var one = Known("explorer.driveLettersFirst");
        Assert.Single((await Runner(full: false).RequestAsync(one, new ApplyOptions(), _app.Host.Facts)).Badges);
        Assert.InRange((await Runner(full: true).RequestAsync(one, new ApplyOptions(), _app.Host.Facts)).Badges.Count, 3, 9);
        await Runner(full: true).UndoAllAsync();
        Assert.Contains(Sheet.Rows, r => r.Title == ChangeRunner.TitleOf(Known(Extensions), lang));
    });

    [Theory]
    [InlineData(Extensions, "Explorer")]
    [InlineData(EndTask, null)]
    public void ALineSaysWhenWindowsLooksDifferentAfterwards(string id, string? area) => SingleThread.Run(async () =>
    {
        await Apply(Known(id));
        Assert.Equal(area is null ? null : T("Sheet_Looks", T("Sheet_Look" + area)), Sheet.Looks);
        await _app.Runner.UndoAsync(Known(id));
        Assert.Equal(area is null, Sheet.Looks is null);
    });

    [Fact]
    public void EveryPartThatCanLookDifferentHasAName()
    {
        foreach (var area in Enum.GetValues<LookArea>()) Assert.NotEqual($"Sheet_Look{area}", T($"Sheet_Look{area}"));
        foreach (var mark in Enum.GetValues<RowMark>().Where(m => m != RowMark.None)) Assert.NotEqual($"Sheet_Mark{mark}", T($"Sheet_Mark{mark}"));
    }

    // ---------------- from the question to the result ----------------

    [Fact]
    public void TheSameSheetGoesFromTheQuestionToProgressToTheResult() => SingleThread.Run(async () =>
    {
        await Started();
        List<string> seen = [];
        Answer(sheet =>
        {
            sheet.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(sheet.State)) seen.Add($"{sheet.State}");
            };
            foreach (var row in sheet.Rows)
                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(row.Mark)) seen.Add($"{row.Title} {row.Mark}");
                };
        });
        await Apply(Test("a"), Test("b"));
        Assert.Equal(["test.a Waiting", "test.b Waiting", "Running", "test.a Running", "test.a Done", "test.b Running", "test.b Done", "Done"], seen);
        Assert.Single(Dialogs.ConfirmApplyRequests);
        Assert.True(Sheet.IsGood);
        Assert.False(Sheet.HasTrouble);
    });

    [Fact]
    public void AStopLeavesTheRestAsItIsAndSaysSo() => SingleThread.Run(async () =>
    {
        await Started();
        Answer(sheet => sheet.Rows[0].PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SheetRow.Mark) && sheet.Rows[0].Mark == RowMark.Running) sheet.StopCommand!.Execute(null);
        });
        await Apply(Test("a"), Test("b"), Test("c"));
        Assert.Equal((SheetState.Done, RowMark.Skipped, T("Sheet_RowNotStarted")), (Sheet.State, Sheet.Rows[2].Mark, Sheet.Rows[2].Result));
        Assert.False(IsOn("c"));
        Assert.Null(Sheet.StopCommand);
        // Not a green check for a run that somebody ended early.
        Assert.Equal((true, false), (Sheet.HasTrouble, Sheet.IsGood));
        Assert.Equal(RowMark.Skipped, Sheet.Results[0].Mark);
    });

    /// <summary>The window stays with the result, the bar says nothing twice, and the next change can start meanwhile.</summary>
    [Fact]
    public void TheResultStaysInTheOpenSheetAndTheCallerWaitsForItsEnd() => SingleThread.Run(async () =>
    {
        await Started();
        Dialogs.SheetsStayOpen = true;
        var apply = Apply(Test("a"));
        await Until(() => Dialogs.ConfirmApplyCalls == 1 && Sheet.IsDone);
        Assert.False(apply.IsCompleted);
        Assert.True(Assert.Single(_bar).InSheet);
        Assert.False(ChangeGate.Instance.Busy);
        Sheet.NoteClosed();
        Assert.Single(await apply);

        // Closed while it still runs: the changes go on, and then the bar has the result.
        _bar.Clear();
        Answer(sheet => sheet.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(sheet.State) && sheet.IsRunning) sheet.NoteClosed();
        });
        Assert.Single(await Apply(Test("b")));
        Assert.False(Assert.Single(_bar).InSheet);
        Assert.True(IsOn("b"));
    });

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; !condition(); i++)
        {
            Assert.True(i < 500, "it did not happen within 10 seconds");
            await Task.Delay(20);
        }
    }

    // ---------------- the result ----------------

    [Fact]
    public void EachRowAndAllOfThemCanBeTakenBackFromTheResult() => SingleThread.Run(async () =>
    {
        await Started();
        await Apply(Test("a"), Test("b"), Test("c"));
        var sheet = Sheet;
        Assert.Equal((true, T("Sheet_UndoAll", 3)), (sheet.ShowsUndo, sheet.UndoAllText));

        await sheet.UndoRowCommand.ExecuteAsync(sheet.Rows[1]);
        Assert.Equal((false, RowMark.Undone, false), (IsOn("b"), sheet.Rows[1].Mark, sheet.Rows[1].CanUndo));
        Assert.Equal((true, T("Sheet_UndoAll", 2)), (IsOn("a"), sheet.UndoAllText));

        await sheet.UndoAllCommand.ExecuteAsync(null);
        Assert.Equal((false, false, false), (IsOn("a"), IsOn("c"), sheet.ShowsUndo));
        Assert.Equal(T("Sheet_DoneUndone", 3), sheet.Headline);
        Assert.Empty(_app.Services.Store.Active());
        // Asked once, before the change: its undo asks nothing.
        Assert.Single(Dialogs.ConfirmApplyRequests);
    });

    /// <summary>A switch that was taken back in its own result shows the old state again.</summary>
    [Fact]
    public void AChangeTakenBackInItsResultCountsAsNotMade() => SingleThread.Run(async () =>
    {
        await Started();
        Dialogs.SheetsStayOpen = true;
        var apply = _app.Runner.ApplyAsync(Test("a"));
        await Until(() => Dialogs.ConfirmApplyCalls == 1 && Sheet.IsDone);
        await Sheet.UndoRowCommand.ExecuteAsync(Sheet.Rows[0]);
        Sheet.NoteClosed();
        Assert.False(await apply);
        Assert.False(IsOn("a"));
    });

    [Fact]
    public void ARestartIsOfferedOnlyWhenAChangeNeedsItAndSaysWhich() => SingleThread.Run(async () =>
    {
        await Started();
        var (restarted, signedOut) = (0, 0);
        var runner = Runner(full: true, () => restarted++, () => signedOut++);
        await runner.ApplyBatchAsync([Test("a"), Test("b")], "Title", "");
        Assert.Equal((null, false, false), (Sheet.WaitText, Sheet.OffersRestart, Sheet.OffersSignOut));

        await runner.ApplyBatchAsync([Test("c"), Test("later", signOut: true)], "Title", "");
        Assert.Equal((T("Sheet_WaitSignOut", "test.later"), false, true), (Sheet.WaitText, Sheet.OffersRestart, Sheet.OffersSignOut));

        // A restart ends the session too.
        await runner.ApplyBatchAsync([Test("d"), Test("boot", restart: true), Test("again", signOut: true)], "Title", "");
        Assert.Equal((T("Sheet_WaitRestart", "test.boot; test.again"), true, false), (Sheet.WaitText, Sheet.OffersRestart, Sheet.OffersSignOut));
        Assert.Equal((0, 0), (restarted, signedOut));
    });

    /// <summary>The one change of the window stands in it by name: the line about the restart does not repeat it, and what somebody will notice is not promised for now.</summary>
    [Fact]
    public void OneChangeThatWaitsForARestartIsNotNamedTwice() => SingleThread.Run(async () =>
    {
        await Started();
        var runner = Runner(full: false, () => { }, () => { });
        Assert.True(await runner.ApplyAsync(Test("boot", restart: true)));
        Assert.Equal((T("Sheet_WaitRestartOne"), true, null), (Sheet.WaitText, Sheet.OffersRestart, Sheet.DoneText));
        Assert.True(await runner.ApplyAsync(Test("later", signOut: true)));
        Assert.Equal((T("Sheet_WaitSignOutOne"), true), (Sheet.WaitText, Sheet.OffersSignOut));
    });

    /// <summary>
    /// "A restore point is created first" was not true where System Protection is off: there Tunero asks. After the first change
    /// of a session nothing is said.
    /// </summary>
    [Fact]
    public void TheNoteAboutTheRestorePointFitsThisPc() => SingleThread.Run(async () =>
    {
        foreach (var (on, key) in new (bool?, string)[] { (true, "Confirm_RestorePointOn"), (false, "Confirm_RestorePointOff"), (null, "Confirm_RestorePointMaybe") })
        {
            var runner = new ChangeRunner(_app.Services, Dialogs, () => _app.Host.Facts, () => false, _app.Services.Session) { SystemProtection = () => on };
            Assert.StartsWith(T(key), runner.RestorePointNote(), StringComparison.Ordinal);
        }
        await Started();
        Assert.Null(Runner(full: false).RestorePointNote());
    });

    [Fact]
    public void AFailedChangeSaysWhatThatNothingBrokeAndWhatToDo() => SingleThread.Run(async () =>
    {
        await Started();
        await Apply(Test("a"), Refused("bad"));
        var row = Sheet.Rows[1];
        Assert.Equal((RowMark.Failed, T("Sheet_RowFailed"), false), (row.Mark, row.Result, row.CanUndo));
        Assert.Equal((T("Sheet_DoneSome", 1, 2), true, false), (Sheet.Headline, Sheet.HasTrouble, Sheet.IsGood));
        Assert.False(IsOn("bad"));
        // The words of Windows are there and folded: not in what is read first.
        Assert.False(string.IsNullOrWhiteSpace(row.Details));
        Assert.DoesNotContain(row.Details!, row.Result!, StringComparison.Ordinal);

        await _app.Runner.ApplyAsync(Refused("bad"));
        Assert.Equal((T("Sheet_DoneFailed"), RowMark.Failed), (Sheet.Headline, Sheet.Rows[0].Mark));
    });

    /// <summary>"185 of 186 settings changed" named no fault and there was none: that one was set already.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WhatWasSetAlreadyIsNamedAndNotMissing(int already)
    {
        var rows = Enumerable.Range(0, 4).Select(i => new SheetRow(Test($"{i}"), $"Row {i}")).ToList();
        var sheet = new ChangeSheet(rows, isBatch: true);
        sheet.Begin("Title");
        foreach (var row in rows) row.Ended(new ApplyResult(rows.IndexOf(row) < 4 - already ? ApplyOutcome.Applied : ApplyOutcome.NothingToDo, []));
        sheet.Finish();
        Assert.Equal((T("Sheet_DoneChanged", 4 - already), true), (sheet.Headline, sheet.IsGood));
        Assert.Equal(already == 1 ? T("Sheet_AlreadyOne", "Row 3") : T("Sheet_AlreadyMany", 2), sheet.DoneText);
        Assert.Equal(RowMark.Skipped, sheet.Results[0].Mark);
    }

    /// <summary>The value was the original again before the undo: nothing stays as somebody else set it.</summary>
    [Fact]
    public void AnUndoOfWhatWasBackAlreadyIsAnUndo()
    {
        var row = new SheetRow(Test("a"), "A");
        row.Ended(new RevertResult(true, ["a value"], []));
        Assert.Equal((RowMark.Undone, T("Sheet_RowUndone")), (row.Mark, row.Result));
        row.Ended(new RevertResult(true, ["a value"], []) { Stays = 1 });
        Assert.Equal((RowMark.Undone, T("Sheet_RowUndoKept")), (row.Mark, row.Result));
    }

    /// <summary>"Everything is as it was before" only where the engine put it back.</summary>
    [Fact]
    public void AFailureThatLeftSomethingChangedDoesNotSayThatNothingBroke()
    {
        var row = new SheetRow(Test("a"), "A");
        row.Ended(new ApplyResult(ApplyOutcome.Failed, [], "refused") { LeftChanged = true });
        Assert.Equal(T("Sheet_RowFailedPartly"), row.Result);
        row.Ended(new ApplyResult(ApplyOutcome.Failed, [], "refused"));
        Assert.Equal(T("Sheet_RowFailed"), row.Result);
    }

    // ---------------- undo ----------------

    [Fact]
    public void UndoAllNamesTheAppsThatDoNotComeBackAndLeavesOutWhatHasNoTick() => SingleThread.Run(async () =>
    {
        await Started();
        await Apply(Test("a"), Test("b"));
        Answer(sheet => Untick(sheet, "a"));
        var runner = Runner(full: false, null, null, "Clipchamp", "Solitaire");
        await runner.UndoAllAsync();
        Assert.Equal((true, false), (IsOn("a"), IsOn("b")));
        Assert.Equal(T("Sheet_AppsGone", "Clipchamp, Solitaire"), Sheet.Gone);
        Assert.Equal(T("Sheet_DoneUndoneOne"), Sheet.Headline);

        Dialogs.Confirming = null;
        await Runner(full: false).UndoAllAsync();
        Assert.Null(Sheet.Gone);
        Assert.False(IsOn("a"));
    });

    /// <summary>Another value was set since, and it stays: that is no undo, so no tick, no "undone", and the history says the same.</summary>
    [Fact]
    public void AnUndoThatPutNothingBackDoesNotSayItDid() => SingleThread.Run(async () =>
    {
        await Started();
        await Apply(Test("a"), Test("b"));
        RegistryValue.Write(Pc.Registry, Hive.Machine, TestKey, "a", "dword", "5");
        _bar.Clear();
        await Runner(full: true).UndoAllAsync();
        Assert.Equal((RowMark.Skipped, T("Sheet_RowUndoLeft")), (Sheet.RowOf(Test("a"))!.Mark, Sheet.RowOf(Test("a"))!.Result));
        Assert.Equal((T("Sheet_DoneUndoneSome", 1, 2), true, false), (Sheet.Headline, Sheet.HasTrouble, Sheet.IsGood));

        await Apply(Test("c"));
        RegistryValue.Write(Pc.Registry, Hive.Machine, TestKey, "c", "dword", "5");
        await Runner(full: true).UndoAsync(Test("c"));
        Assert.Equal((T("Sheet_DoneNothing"), true, false), (Sheet.Headline, Sheet.HasTrouble, Sheet.IsGood));
        var last = _app.Services.History.Read().OfType<UndoRecord>().Last();
        Assert.Equal($"{T("Past_NotUndone", "test.c")} ({T("Past_ChangedSince")})", HistoryText.Of(last, "en"));

        RevertResult kept = new(true, ["x"], []) { Kept = true }, back = new(true, [], []);
        var outcome = new UndoAllOutcome([(Test("a"), kept), (Test("b"), back)]);
        Assert.Equal((1, 0), (outcome.Undone, outcome.Failed));
        Assert.Equal($"{T("Result_UndoAll", 1)} {T("Result_UndoAllLeft", "test.a")}", ChangeRunner.UndoneText(outcome));
        Assert.Equal(T("Result_UndoLeft", "A"), ChangeRunner.UndoneText("A", kept));
    });

    /// <summary>One sentence and when the change was made: the values it writes back stay folded.</summary>
    [Fact]
    public void AnUndoInTheSimpleViewIsOneSentence() => SingleThread.Run(async () =>
    {
        await Started();
        await Apply(Known(Extensions));
        await Runner(full: false).UndoAsync(Known(Extensions));
        var request = Dialogs.ConfirmApplyRequests[^1];
        Assert.Equal((T("Sheet_UndoTitle", PlainTexts.Of(Extensions, Loc.Instance.Language)!.Title), T("Sheet_UndoOne"), false), (request.Title, request.Summary, Sheet.ShowsValues));
        Assert.Equal(T("Sheet_DoneUndoneOne"), Sheet.Headline);
    });

    // ---------------- numbers and setups ----------------

    [Fact]
    public void ANumberOfTheUserIsShownAndWritten() => SingleThread.Run(async () =>
    {
        await Started();
        const string select = "explorer.multiSelectMenu";
        var options = new ApplyOptions { Values = new Dictionary<string, long> { [select] = 64 } };
        await _app.Runner.ApplyBatchAsync([Known(select), Known(EndTask)], "Title", "", options);
        Assert.Contains(Sheet.Rows[0].Tags, t => t.Text == Known(select).Value!.Text(Loc.Instance.Language, 64));
        Assert.Contains(Sheet.Rows[0].Values, v => v.After.Contains("64", StringComparison.Ordinal));
        Assert.Equal(64, _app.Services.Engine.Detect(Known(select), _app.Host.Facts).NextValue);

        options = new ApplyOptions { Values = new Dictionary<string, long> { [select] = 32 } };
        await _app.Runner.ApplyAsync(Known(select), options);
        Assert.Equal(32, _app.Services.Engine.Detect(Known(select), _app.Host.Facts).NextValue);

        // An import and a setup bring the number inside the change; the recommended one needs no tag.
        async Task<string[]> Tags(TweakDefinition t) => [.. (await _app.Runner.BatchRequestAsync([t], "Title", "")).Sheet!.Rows[0].Tags.Select(b => b.Text)];
        Assert.Contains(Known(select).Value!.Text(Loc.Instance.Language, 64), await Tags(Known(select).WithValue(64)));
        Assert.DoesNotContain(Known(select).Value!.Text(Loc.Instance.Language, Known(select).RecommendedValue!.Value), await Tags(Known(select)));
    });

    [Fact]
    public void ASetupIsSwitchedInOneSheetWithTwoGroups() => SingleThread.Run(async () =>
    {
        await Started();
        SetupPlan Plan(string name, params string[] ids) =>
            SetupPlan.Read(new Setup(name, ids.Select(id => new SetupChange(id)).ToList()), _app.Services.Engine, _app.Services.Catalog, _app.Host.Facts);
        bool On(string id) => _app.Services.Store.Get(id) is not null;

        Assert.NotNull(await _app.Runner.SwitchSetupAsync(Plan("One", Extensions, EndTask)));
        Assert.Equal((true, true), (On(Extensions), On(EndTask)));

        var outcome = await _app.Runner.SwitchSetupAsync(Plan("Two", ThisPc));
        Assert.Equal((1, 2), (outcome!.Applied.Applied, outcome.Undone.Undone));
        Assert.Equal([T("Sheet_TurnsOn"), T("Sheet_TakesBack"), T("Sheet_TakesBack")], Sheet.Rows.Select(r => r.Group));
        Assert.Equal([false, true, true], Sheet.Rows.Select(r => r.TakesBack));
        Assert.Equal((T("Sheet_DoneSetup", "Two"), T("Sheet_Switch")), (Sheet.Headline, Dialogs.ConfirmApplyRequests[^1].Primary));
        Assert.Equal((false, false, true), (On(Extensions), On(EndTask), On(ThisPc)));

        // Nothing to switch: said without a question.
        var asked = Dialogs.ConfirmApplyCalls;
        Assert.Null(await _app.Runner.SwitchSetupAsync(Plan("Two", ThisPc)));
        Assert.Equal((asked, T("Sheet_SetupIsOn", "Two")), (Dialogs.ConfirmApplyCalls, _bar[^1].Text));
    });

    /// <summary>A switch that was stopped, also before the changes with a question of their own, leaves the setup unfinished: the result and the list say so.</summary>
    [Fact]
    public void AStoppedSwitchDoesNotSayThatTheSetupIsOn() => SingleThread.Run(async () =>
    {
        await Started();
        const string own = "office.clipboardHistoryOn";
        var setups = new SetupStore(_app.Services.Store, _app.Services.Catalog);
        SetupPlan Plan(string name, params string[] ids) =>
            SetupPlan.Read(new Setup(name, ids.Select(id => new SetupChange(id)).ToList()), _app.Services.Engine, _app.Services.Catalog, _app.Host.Facts);
        await _app.Runner.SwitchSetupAsync(Plan("One", ThisPc));
        Assert.Equal("One", setups.Current);

        Answer(sheet =>
        {
            sheet.Rows.Single(r => r.Tweak.Id == own).IsTicked = true;
            var last = sheet.Rows.Single(r => r.Tweak.Id == EndTask);
            last.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SheetRow.Mark) && last.Mark == RowMark.Running) sheet.StopCommand!.Execute(null);
            };
        });
        var outcome = await _app.Runner.SwitchSetupAsync(Plan("Two", Extensions, EndTask, own));
        Assert.True(outcome!.Applied.Stopped);
        Assert.Null(_app.Services.Store.Get(own));
        Assert.Equal((RowMark.Skipped, T("Sheet_RowNotStarted")), (Sheet.RowOf(Known(own))!.Mark, Sheet.RowOf(Known(own))!.Result));
        Assert.Equal((true, false), (Sheet.HasTrouble, Sheet.IsGood));
        Assert.DoesNotContain("Two", Sheet.Headline, StringComparison.Ordinal);
        // What the first one turned on is gone, and the second is not complete: neither is in use.
        Assert.Null(setups.Current);

        Dialogs.Confirming = null;
        Answer(sheet => sheet.Rows.Single(r => r.Tweak.Id == own).IsTicked = true);
        await _app.Runner.SwitchSetupAsync(Plan("Two", Extensions, EndTask, own));
        Assert.Equal((T("Sheet_DoneSetup", "Two"), true, "Two"), (Sheet.Headline, Sheet.IsGood, setups.Current));

        // Taken back in the same window: the setup is no longer complete.
        await Sheet.UndoRowCommand.ExecuteAsync(Sheet.RowOf(Known(own)));
        Assert.DoesNotContain("Two", Sheet.Headline, StringComparison.Ordinal);
    });

    public static TheoryData<string> NotAsWanted() => ["blocked", "no effect", "note not updated"];

    /// <summary>A change that Windows does not use, that something blocked or whose way back was not noted needs a look: no green check, and its row comes first.</summary>
    [Theory]
    [MemberData(nameof(NotAsWanted))]
    public void WhatNeedsALookIsNotGreen(string what)
    {
        var rows = new[] { new SheetRow(Test("a"), "A"), new SheetRow(Test("b"), "B") };
        var sheet = new ChangeSheet(rows, isBatch: true) { Setup = "One" };
        sheet.Begin("");
        rows[0].Ended(new ApplyResult(ApplyOutcome.Applied, []));
        rows[1].Ended(what switch
        {
            "blocked" => new ApplyResult(ApplyOutcome.Blocked, [], Blocks: [new Block(TweakEngine.SearchBlock)]),
            "no effect" => new ApplyResult(ApplyOutcome.AppliedIneffective, []),
            _ => new ApplyResult(ApplyOutcome.Applied, []) { BackupNotUpdated = true },
        });
        sheet.Finish();
        Assert.Equal((true, false), (sheet.HasTrouble, sheet.IsGood));
        Assert.Same(rows[1], sheet.Results[0]);
        Assert.Equal(what != "blocked", sheet.Headline == T("Sheet_DoneSetup", "One"));
        Assert.Equal(T("Sheet_LookFirst"), sheet.DoneText);
    }

    /// <summary>What was set already is nothing to look at.</summary>
    [Fact]
    public void WhatWasSetAlreadyKeepsTheGreenCheck()
    {
        var rows = new[] { new SheetRow(Test("a"), "A"), new SheetRow(Test("b"), "B") };
        var sheet = new ChangeSheet(rows, isBatch: true) { Setup = "One" };
        sheet.Begin("");
        rows[0].Ended(new ApplyResult(ApplyOutcome.Applied, []));
        rows[1].Ended(new ApplyResult(ApplyOutcome.NothingToDo, []));
        sheet.Finish();
        Assert.Equal((false, true, T("Sheet_DoneSetup", "One")), (sheet.HasTrouble, sheet.IsGood, sheet.Headline));
    }

    /// <summary>An error in the middle of a run: part of it is changed, so the pages read the PC again.</summary>
    [Fact]
    public void AfterAnErrorThePagesReadThePcAgain() => SingleThread.Run(async () =>
    {
        await Started();
        var changed = 0;
        _app.Runner.Changed += (_, _) => changed++;
        void Broken(object? sender, AppliedChanges e) => throw new InvalidOperationException("broken");
        _app.Runner.Applied += Broken;
        try
        {
            await Apply(Test("a"), Test("b"));
        }
        finally
        {
            _app.Runner.Applied -= Broken;
        }
        Assert.True(IsOn("a"));
        Assert.Equal((T("Sheet_DoneFailed"), true), (Sheet.Headline, Sheet.HasTrouble));
        Assert.Equal(1, changed);
    });

    /// <summary>Its tick is the answer to its own question; without one the setup does without it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChangeOfASetupThatAsksOnItsOwnNeedsItsTick(bool ticked) => SingleThread.Run(async () =>
    {
        await Started();
        const string own = "office.clipboardHistoryOn";
        Assert.False(Known(own).IsBatchSafe);
        Answer(sheet =>
        {
            var row = sheet.Rows.Single(r => r.Tweak.Id == own);
            Assert.False(row.IsTicked);
            row.IsTicked = ticked;
        });
        var plan = SetupPlan.Read(new Setup("One", [new SetupChange(Extensions), new SetupChange(own)]), _app.Services.Engine, _app.Services.Catalog, _app.Host.Facts);
        await _app.Runner.SwitchSetupAsync(plan);
        Assert.NotNull(_app.Services.Store.Get(Extensions));
        Assert.Equal(ticked ? "One" : null, _app.Services.Store.Get(own)?.Setup);
    });

    // ---------------- the restore point question ----------------

    [Fact]
    public void ACancelAtTheRestorePointQuestionEndsTheSheetWithoutAResult() => SingleThread.Run(async () =>
    {
        Pc.RestorePoints.CreateFails = true;
        Dialogs.SheetsStayOpen = true;
        Assert.Empty(await Apply(Test("a")));
        Assert.Single(Dialogs.RestorePointQuestions);
        Assert.False(Sheet.IsShown);
        Assert.False(await _app.Runner.ApplyAsync(Test("a")));
        Assert.False(Sheet.IsShown);
        Assert.False(IsOn("a"));
        Assert.Empty(_bar);
    });
}
