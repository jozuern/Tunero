using System.Text.Json;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// Changes that are no longer in place, through the window's view model on a fake PC: the info bar with its two answers, the
/// list where each change has its check box, what the user leaves as it is, and where that shows afterwards.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class DriftChoiceTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", TestKey = @"SOFTWARE\TuneroTest\Drift";

    private readonly WindowFixture _window = new(Mouse);

    public DriftChoiceTests()
    {
        Pc.RestorePoints.Enabled = true;
        _window.Scan.BaseFacts.Set(OnThisPc, false);
        _window.Scan.CheckDrift = facts =>
        {
            var drift = _window.App.Services.Engine.CheckDrift(facts);
            _window.App.Services.Session.NoteDrift([], drift);
            return drift;
        };
    }

    private MainViewModel Vm => _window.Vm;
    private FakeDialogs Dialogs => _window.App.Dialogs;
    private EngineFixture Pc => _window.App.Pc;
    private BackupStore Store => _window.App.Services.Store;

    public void Dispose() => _window.Dispose();

    private static string T(string key, params object[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);
    private static string State(string state) => Labels.Current.Get(Loc.Instance.Language, "state." + state);

    private static TweakDefinition Test(string name, bool preview = false, params List<Condition> blockedWhen) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe, Preview = preview, BlockedWhen = blockedWhen,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = TestKey, Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    private bool IsOn(string name) => RegistryValue.Read(Pc.Registry, Hive.Machine, TestKey, name) is { Existed: true, Data: "1" };

    private void TurnBack(string name) => RegistryValue.Delete(Pc.Registry, Hive.Machine, TestKey, name);

    /// <summary>As if the change was made on that Windows version and is found gone only now.</summary>
    private void AppliedOn(string name, string version)
    {
        var backup = Backup(name);
        (backup.AppliedOnVersion, backup.GoneOnVersion, backup.KeptOnVersion) = (version, null, null);
        Store.Save(backup);
    }

    private TweakBackup Backup(string name) => Store.Get("test." + name)!;
    private bool IsLeft(string name) => Backup(name).LeftAt is not null;

    /// <summary>Applies the changes, turns them back behind Tunero's back and scans.</summary>
    private async Task TurnedBack(params TweakDefinition[] tweaks)
    {
        // The restore point of this session and the change Tunero makes for it: no row and no question of these tests.
        Assert.True(await Vm.Runner.ApplyAsync(Test("first")));
        await _window.Settled();
        Assert.All(_window.App.Services.Engine.RevertAll(), r => Assert.True(r.Result.Success));
        foreach (var t in tweaks)
        {
            Assert.True(await Vm.Runner.ApplyAsync(t));
            TurnBack(t.Id["test.".Length..]);
        }
        await _window.Settled();
        Dialogs.ConfirmApplyRequests.Clear();
        await Scan();
    }

    private async Task Scan()
    {
        await Vm.ScanAsync();
        await Vm.RefreshChangesStateAsync();
    }

    /// <summary>A crash or a power cut in the middle of an undo: the change it stopped in is gone because of Tunero, which the notice about the run says.</summary>
    [Fact]
    public void TheChangeAnUndoWasCutOffInIsNotSaidToBeChangedBySomebody() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("cut"), Test("other"));
        PlannedChange cut = new("test.cut"), open = new("test.open");
        Vm.Interrupted = new InterruptedRun(RunKind.Undo, DateTimeOffset.Now, [], [cut, open]) { HalfDone = cut };
        await Vm.RefreshChangesStateAsync();
        Assert.Equal("test.other", Bar.ActionParameter);
        Assert.DoesNotContain("test.cut", Bar.Text);
        await PressSecond();
        Assert.Equal((true, false), (IsLeft("other"), IsLeft("cut")));
        Assert.False(HasBar);
    });

    private Banner Bar => Assert.Single(Vm.Banners, b => b.Second is not null);
    private bool HasBar => Vm.Banners.Any(b => b.Second is not null);

    private async Task Press(System.Windows.Input.ICommand? command, string? parameter)
    {
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)command!).ExecuteAsync(parameter);
        await _window.Settled();
        await Vm.RefreshChangesStateAsync();
    }

    private Task PressFirst() => Press(Bar.Action, Bar.ActionParameter);
    private Task PressSecond() => Press(Bar.Second, Bar.SecondParameter);

    private ChangeRecordItem Row(string name) => Vm.Changes.Rows.OfType<ChangeRecordItem>().Single(r => r.TweakId == "test." + name);

    /// <summary>Goes on in the list with exactly these ticked, and says yes to every other confirmation.</summary>
    private void Tick(params string[] names) => Dialogs.Confirming = request =>
    {
        foreach (var row in request.Choices?.Rows ?? []) row.IsChecked = names.Contains(row.Key["test.".Length..]);
        return new ConfirmResult(false);
    };

    // The info bar.

    [Fact]
    public void ASingleChangeIsAnsweredInTheInfoBar() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"));
        Assert.Equal((T("Drift_BannerOtherOne", "test.a"), T("Drift_ApplyAgain"), T("Drift_LeaveOne")), (Bar.Text, Bar.ActionText, Bar.SecondText));
        Assert.Contains("by you", Bar.Text, StringComparison.Ordinal);

        await PressSecond();
        Assert.False(HasBar);
        Assert.True(IsLeft("a"));
        Assert.False(IsOn("a"));
        Assert.Empty(Dialogs.ConfirmApplyRequests);
        Assert.Equal(T("Drift_LeftOne", "test.a"), Vm.ResultText);
        Assert.True(Vm.ResultShowsChanges);
        // The next scans say nothing about it either.
        await Scan();
        Assert.False(HasBar);
    });

    [Fact]
    public void ASingleChangeIsAppliedAgainAfterItsOwnConfirmation() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a", preview: true));
        await PressFirst();
        Assert.Null(Assert.Single(Dialogs.ConfirmApplyRequests).Choices);
        Assert.True(IsOn("a"));
        Assert.False(HasBar);
    });

    [Fact]
    public void SeveralAreLeftWithOneButton() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"), Test("c"));
        Assert.Equal((T("Drift_Choose"), T("Drift_Leave")), (Bar.ActionText, Bar.SecondText));
        await PressSecond();
        Assert.All(new[] { "a", "b", "c" }, n => Assert.True(IsLeft(n)));
        Assert.Equal(T("Drift_Left", 3), Vm.ResultText);
        Assert.False(HasBar);
    });

    /// <summary>An update is named only for the changes it most likely reset; those made on this version were turned back by somebody.</summary>
    [Fact]
    public void AnUpdateIsBlamedOnlyForWhatItReset() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        var windows = _window.App.Services.Engine.CheckDrift(new Facts())[0].Current;
        AppliedOn("a", "26100.1");
        await Scan();
        Assert.Equal(T("Drift_BannerMixed", windows, "test.a", "test.b"), Bar.Text);
        await PressFirst();
        var list = Dialogs.ConfirmApplyRequests[0].Choices!;
        Assert.Equal(["test.a", "test.b"], list.Rows.Select(r => r.Key));
        Assert.Equal([T("Drift_ResetUpdate", "26100.1", windows), T("Drift_ResetOther")], list.Rows.Select(r => r.Text));
    });

    /// <summary>What went when the user set Windows back has a bar of its own, and leaving that one says nothing about the others.</summary>
    [Fact]
    public void EachBarLeavesItsOwnChanges() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"), Test("c"));
        AppliedOn("a", "99999.1");
        AppliedOn("b", "99999.1");
        await Scan();
        var bars = Vm.Banners.Where(b => b.Second is not null).ToList();
        Assert.Equal([false, true], bars.Select(b => b.IsWarning));
        await Press(bars[0].Second, bars[0].SecondParameter);
        Assert.Equal((true, true, false), (IsLeft("a"), IsLeft("b"), IsLeft("c")));
        Assert.Equal(T("Drift_BannerOtherOne", "test.c"), Bar.Text);
    });

    // The list.

    [Fact]
    public void TheListAppliesTheTickedAndLeavesTheRest() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"), Test("c"));
        IReadOnlyList<bool> before = [];
        string[] buttons = [];
        Dialogs.Confirming = request =>
        {
            var list = request.Choices!;
            before = list.Rows.Select(r => r.IsChecked).ToList();
            buttons = new[] { 0, 1, 2 }.Select(n =>
            {
                for (var i = 0; i < list.Rows.Count; i++) list.Rows[i].IsChecked = i < n;
                return list.Primary;
            }).ToArray();
            foreach (var row in list.Rows) row.IsChecked = row.Key == "test.b";
            return new ConfirmResult(false);
        };
        await PressFirst();

        // One confirmation for all of it, with the values of each change.
        var asked = Assert.Single(Dialogs.ConfirmApplyRequests);
        Assert.All(asked.Choices!.Rows, r => Assert.Contains(r.Values, v => v.After == "1"));
        // Nobody knows who turned them back: nothing is ticked for the user.
        Assert.Equal([false, false, false], before);
        Assert.Equal([T("Drift_ChooseNone"), T("Drift_ChooseApplyOne"), T("Drift_ChooseApply", 2)], buttons);
        Assert.Equal((false, true, false), (IsOn("a"), IsOn("b"), IsOn("c")));
        Assert.Equal((true, false, true), (IsLeft("a"), IsLeft("b"), IsLeft("c")));
        Assert.False(HasBar);
        Assert.EndsWith(T("Drift_Left", 2), Vm.ResultText, StringComparison.Ordinal);
    });

    [Fact]
    public void WhatAnUpdateResetIsTickedFromTheStart() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        var item = _window.App.Services.Engine.CheckDrift(new Facts());
        var list = new ResetChecklist([item[0], item[1] with { AppliedOn = "26100.1" }], expertMode: false);
        Assert.Equal([item[1].Tweak.Id], list.Ticked.Select(r => r.Key));
        Assert.Equal(item[1].Tweak.Id, list.Rows[0].Key);
        Assert.False(list.OffersAll);
        Assert.True(new ResetChecklist(Enumerable.Repeat(item[0], ResetChecklist.SelectAllFrom), expertMode: false).OffersAll);
    });

    /// <summary>As hibernation on a laptop: turned off by an earlier version, back after an update, and no longer offered on such a PC.</summary>
    [Fact]
    public void WhatThisPcNoLongerGetsIsNotTickedAndSaysWhy() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Blocked("b"));
        foreach (var name in new[] { "a", "b" }) AppliedOn(name, "26100.1");
        _window.Scan.BaseFacts.Set(OnThisPc, true);
        await Scan();
        string? note = null;
        Dialogs.Confirming = request =>
        {
            var row = request.Choices!.Rows.Single(r => r.Key == "test.b");
            note = row.Note;
            Assert.Equal((false, false), (row.CanTick, row.IsChecked));
            Assert.Equal(["test.a"], request.Choices.Ticked.Select(r => r.Key));
            // The check box for all of them leaves it out.
            request.Choices.Picks.AllChecked = false;
            Assert.Empty(request.Choices.Ticked);
            request.Choices.Picks.AllChecked = true;
            Assert.False(row.IsChecked);
            Assert.True(request.Choices.Picks.AllChecked);
            return new ConfirmResult(false);
        };
        await PressFirst();
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, Reason), note);
        Assert.Equal((true, false, true), (IsOn("a"), IsOn("b"), IsLeft("b")));
        Assert.False(HasBar);
    });

    [Fact]
    public void ASingleOneThisPcNoLongerGetsCanOnlyBeLeft() => SingleThread.Run(async () =>
    {
        await TurnedBack(Blocked("b"));
        _window.Scan.BaseFacts.Set(OnThisPc, true);
        await Scan();
        Assert.Null(Bar.Action);
        Assert.EndsWith(Labels.Current.Get(Loc.Instance.Language, Reason), Bar.Text, StringComparison.Ordinal);
        await PressSecond();
        Assert.True(IsLeft("b"));
        Assert.False(HasBar);
    });

    private const string OnThisPc = "test.noLonger", Reason = "block.laptopHibernate";

    private static TweakDefinition Blocked(string name) =>
        Test(name, blockedWhen: [new Condition { Fact = OnThisPc, Eq = JsonSerializer.SerializeToElement(true), ReasonKey = Reason }]);

    [Fact]
    public void WithNothingTickedAllStayAsTheyAre() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        Tick();
        await PressFirst();
        Assert.Equal((false, false, true, true), (IsOn("a"), IsOn("b"), IsLeft("a"), IsLeft("b")));
        Assert.False(HasBar);
        Assert.Equal(T("Drift_Left", 2), Vm.ResultText);
    });

    [Fact]
    public void CancelKeepsTheReminder() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        Dialogs.ConfirmApplyResult = null;
        var before = Bar;
        await PressFirst();
        Assert.Equal((false, false, false, false), (IsOn("a"), IsOn("b"), IsLeft("a"), IsLeft("b")));
        Assert.Same(before, Bar);
    });

    /// <summary>A preview can be ticked too: it asks on its own after the others, and cancelling that decides nothing about it.</summary>
    [Fact]
    public void WhatHasItsOwnConfirmationAsksAfterwards() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b", preview: true), Test("c"));
        Dialogs.Confirming = request =>
        {
            if (request.Choices is not { } list) return null;
            foreach (var row in list.Rows) row.IsChecked = row.Key != "test.c";
            Assert.Contains(T("Drift_OwnConfirmation"), list.Rows.Single(r => r.Key == "test.b").Note, StringComparison.Ordinal);
            return new ConfirmResult(false);
        };
        await PressFirst();
        Assert.Equal(2, Dialogs.ConfirmApplyCalls);
        Assert.Equal((true, false, false), (IsOn("a"), IsOn("b"), IsOn("c")));
        Assert.Equal((false, true), (IsLeft("b"), IsLeft("c")));
        Assert.Equal(T("Drift_BannerOtherOne", "test.b"), Bar.Text);

        Tick("b");
        await PressFirst();
        Assert.True(IsOn("b"));
        Assert.False(HasBar);
    });

    /// <summary>Cancelled at the question about the restore point: nothing was applied, so nothing was decided either.</summary>
    [Fact]
    public void CancelAtTheRestorePointQuestionDecidesNothing() => SingleThread.Run(async () =>
    {
        foreach (var t in new[] { Test("a"), Test("b") })
            await _window.App.Services.Engine.ApplyAsync(t, new Facts().Set("elevated", true), new ApplyOptions { WithoutRestorePoint = true });
        TurnBack("a");
        TurnBack("b");
        Pc.RestorePoints.Enabled = false;
        await Scan();
        Tick("a");
        await PressFirst();
        Assert.NotEmpty(Dialogs.RestorePointQuestions);
        Assert.Equal((false, false, false), (IsOn("a"), IsLeft("a"), IsLeft("b")));
        Assert.True(HasBar);
    });

    /// <summary>
    /// Some ticked, some left on the Overview: the line about the left ones came while the PC was read again, and with it the
    /// result card never came into view and nobody heard what the Overview says now.
    /// </summary>
    [Fact]
    public void TheResultCardComesIntoViewBesideTheLineAboutTheLeftOnes() => SingleThread.Run(async () =>
    {
        _window.Scan.Findings = _ => IsOn("a") ? [] : [new Finding { Id = "F7.nvidiaGlobal", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 4 }];
        await TurnedBack(Test("a"), Test("b"));
        Assert.Equal(Page.Overview, Vm.CurrentPage);
        var (shown, problem) = (0, Assert.Single(Vm.Findings).Title);
        Vm.OverviewWanted += (_, place) => shown += place == OverviewPlace.Result ? 1 : 0;
        _window.Said.Clear();
        Tick("a");
        await PressFirst();
        Assert.Equal((T("Drift_LeftOne", "test.b"), true, 1), (Vm.ResultText, Vm.ResultOpen, shown));
        Assert.Contains(T("Drift_LeftOne", "test.b"), _window.Said[^1], StringComparison.Ordinal);
        Assert.EndsWith(Vm.Verdict, _window.Said[^1], StringComparison.Ordinal);
        Assert.Contains(T("Scan_Solved", problem), _window.Said[^1], StringComparison.Ordinal);
    });

    // A decision that could not be saved.

    /// <summary>The backup of a change cannot be written (here: write-protected), so the decision about it is not saved.</summary>
    private async Task Protected(Func<Task> work, params string[] names)
    {
        var files = names.Select(n => System.IO.Path.Combine(Store.BackupFolder, $"test.{n}.json")).ToList();
        foreach (var file in files) System.IO.File.SetAttributes(file, System.IO.FileAttributes.ReadOnly);
        try
        {
            await work();
        }
        finally
        {
            foreach (var file in files) System.IO.File.SetAttributes(file, System.IO.FileAttributes.Normal);
        }
    }

    [Fact]
    public void ADecisionThatCouldNotBeSavedIsSaid() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"), Test("c"));
        await Protected(() => Press(Vm.LeaveRecordCommand, "test.a"), "a");
        Assert.Equal((T("Drift_NotSavedOne", "test.a"), Wpf.Ui.Controls.InfoBarSeverity.Warning, false), (Vm.ResultText, Vm.ResultSeverity, IsLeft("a")));
        Assert.True(HasBar);

        // One of them could be saved: both are said.
        await Protected(PressSecond, "a", "b");
        Assert.Equal(($"{T("Drift_LeftOne", "test.c")} {T("Drift_NotSaved", 2)}", Wpf.Ui.Controls.InfoBarSeverity.Warning), (Vm.ResultText, Vm.ResultSeverity));
        Assert.Equal((false, false, true), (IsLeft("a"), IsLeft("b"), IsLeft("c")));
    });

    [Fact]
    public void ADecisionOfTheListThatCouldNotBeSavedIsSaid() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"), Test("c"));
        Tick("c");
        await Protected(PressFirst, "a");
        Assert.Equal((true, false, true), (IsOn("c"), IsLeft("a"), IsLeft("b")));
        Assert.EndsWith($"{T("Drift_LeftOne", "test.b")} {T("Drift_NotSavedOne", "test.a")}", Vm.ResultText, StringComparison.Ordinal);
        Assert.Equal(Wpf.Ui.Controls.InfoBarSeverity.Warning, Vm.ResultSeverity);
        Assert.Equal(T("Drift_BannerOtherOne", "test.a"), Bar.Text);
    });

    /// <summary>
    /// The sign-in task was removed and the user left that: its switch is off, a start of Tunero does not register it again,
    /// and switching it on does.
    /// </summary>
    [Fact]
    public void ALeftSignInTaskIsOffInTheSettings() => SingleThread.Run(async () =>
    {
        const string exe = @"C:\Program Files\Tunero\Tunero.exe";
        using var window = new WindowFixture(system => system with { Install = new InstallFacts(exe, isPublishedExe: true, elevated: true, () => null, null) });
        var (vm, services, tasks) = (window.Vm, window.App.Services, window.App.Pc.Tasks);
        window.App.Pc.RestorePoints.Enabled = true;
        window.Scan.CheckDrift = facts => services.Engine.CheckDrift(facts);
        var task = ReapplyTask.TaskPath(AppFixture.UserSid);
        Assert.True(await vm.Runner.ApplyAsync(ReapplyTask.Definition(exe, AppFixture.UserSid)));
        await window.Settled();
        Assert.True(vm.ReapplyOn);

        tasks.Xml.Remove(task);
        await vm.ScanAsync();
        await vm.LeaveRecordCommand.ExecuteAsync(ReapplyTask.TweakId);
        await window.Settled();
        Assert.Equal((true, false), (services.Store.Get(ReapplyTask.TweakId)!.LeftAt is not null, vm.ReapplyOn));
        await vm.RenewReapplyTaskAsync();
        Assert.False(tasks.Xml.ContainsKey(task));

        vm.ReapplyOn = true;
        await SingleThread.Until(() => vm.ReapplyOn, "the task");
        await window.Settled();
        Assert.Equal((true, true), (tasks.Xml.ContainsKey(task), services.Store.Get(ReapplyTask.TweakId)!.LeftAt is null));
    });

    /// <summary>"Turn on all" takes what is off, a group's heading says how strong the best of it is, and a tick applies it: none speaks of a change the user left.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void AGroupDoesNotTurnOnWhatWasLeft(bool left, int count)
    {
        var item = new TweakItemViewModel(new TweakStatus(TweakCatalog.Current.Get(Mouse)!, TweakState.RevertedByWindows, 2, [], null, false, [], true) { LeftAsIs = left }, "en", null!, null);
        var group = new TweakGroupRow("g", "g", Wpf.Ui.Controls.SymbolRegular.Apps24, "", [item]);
        Assert.Equal((count, count > 0, count > 0), (TweakBatch.Of(group.Items).Count, group.Best is not null, item.Pick.HasFlag(PickKind.TurnOn)));
        // Its undo stays: the original values are still there.
        Assert.True(item.Pick.HasFlag(PickKind.Undo));
    }

    // Where a left change shows.

    [Fact]
    public void TheChangesPageKeepsALeftChangeWithEveryWayBack() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        var open = Row("a");
        Assert.Equal((State("RevertedByWindows"), "Problem", T("Drift_ResetOther"), true, true), (open.StateText, open.Status, open.ResetText, open.IsReset, open.IsGone));
        Assert.Contains(T("Drift_ResetOther"), open.ToString(), StringComparison.Ordinal);

        await Press(Vm.LeaveRecordCommand, "test.a");
        var left = Row("a");
        Assert.Equal((State("LeftAsIs"), "Neutral", null, false, true, true), (left.StateText, left.Status, left.ResetText, left.IsReset, left.IsGone, left.CanUndo));
        Assert.Contains(State("LeftAsIs"), left.ToString(), StringComparison.Ordinal);
        Assert.True(Row("b").IsReset);
        // The search of the page finds it by what its row says.
        Vm.Changes.Filter = State("LeftAsIs");
        Assert.Equal(["test.a"], Vm.Changes.Rows.OfType<ChangeRecordItem>().Select(r => r.TweakId));
        Vm.Changes.Filter = "";

        // Applied again there, it is a change like any other: turned back once more, it is news.
        await Press(Vm.ReapplyRecordCommand, "test.a");
        Assert.True(IsOn("a"));
        Assert.False(IsLeft("a"));
        TurnBack("a");
        await Scan();
        Assert.True(Row("a").IsReset);
    });

    [Fact]
    public void UndoOfALeftChangeBringsBackTheOriginal() => SingleThread.Run(async () =>
    {
        RegistryValue.Write(Pc.Registry, Hive.Machine, TestKey, "a", "dword", "7");
        await TurnedBack(Test("a"));
        await PressSecond();
        Assert.Equal("7", Assert.Single(Backup("a").Entries).Original.Data);
        await Press(Vm.UndoRecordCommand, "test.a");
        Assert.Null(Store.Get("test.a"));
        Assert.DoesNotContain(Vm.Changes.Rows.OfType<ChangeRecordItem>(), r => r.TweakId == "test.a");
    });

    /// <summary>The Overview's tile and the line after an undo count the changes that are in place.</summary>
    [Fact]
    public void ALeftChangeIsNotCounted() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        string Count() => Vm.Tiles.Single(t => t.Caption == T("Dash_TileChanges")).Value;
        Assert.Equal("2", Count());
        await Press(Vm.LeaveRecordCommand, "test.a");
        Assert.Equal("1", Count());
        await Press(Vm.UndoRecordCommand, "test.b");
        Assert.EndsWith(T("Changes_Left", 0), Vm.ResultText, StringComparison.Ordinal);
    });

    /// <summary>
    /// The fix of a result that the user left turned back (a display's refresh rate): no list, no row and no page offers it
    /// again, also where the problem has no rating and is in no plan. Its problem is one to solve by hand, and the change's own
    /// row still applies it.
    /// </summary>
    [Theory]
    [InlineData(4)]
    [InlineData(0)]
    public void TheLeftFixOfAResultIsOfferedNowhere(int impact) => SingleThread.Run(async () =>
    {
        var fix = Test("a", preview: true);
        _window.Scan.Findings = _ => [new Finding { Id = "F7.nvidiaGlobal", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = impact, Fix = fix }];
        await TurnedBack(fix);
        Vm.SelectedSymptom = Vm.SymptomChoices.Single(c => c.Id == "lowFrameRate");
        FindingItemViewModel[] Rows() => [Assert.Single(Vm.Findings), Assert.Single(Vm.Symptom!.Results)];
        // Not one to apply together with others: the problem has a row of its own with this fix.
        Assert.Equal(TodoKind.Decision, Vm.Todos.Single(r => r.Result?.Finding.Id == "F7.nvidiaGlobal").Kind);
        Assert.All(Rows(), r => Assert.Equal(fix.Id, r.Fix?.Id));

        await PressSecond();
        Assert.Empty(Vm.RecommendationsExcluded);
        Assert.DoesNotContain(Vm.Recommendations, r => r.Tweak?.Id == fix.Id);
        Assert.All(Rows(), r => Assert.Null(r.Fix));
        Assert.Equal(["F7.nvidiaGlobal"], Vm.Steps().Select(r => r.Finding.Id));

        await Press(Vm.ReapplyRecordCommand, fix.Id);
        Assert.Equal((true, false), (IsOn("a"), IsLeft("a")));
    });

    /// <summary>
    /// A result's fix can be part of a change made before (<see cref="Optimizer.Core.Findings.Checks.RuntimeFixes.WithEarlierId"/>). The
    /// change's own row keeps its name and its values: Apply again does what was done, not what the scan proposes now.
    /// </summary>
    [Fact]
    public void AChangeKeepsItsOwnDefinitionBesideAFixWithItsId() => SingleThread.Run(async () =>
    {
        var made = Test("a");
        var joined = new TweakDefinition
        {
            Id = made.Id, Docs = "fix.nvidiaGsyncSetup", Category = "Fixes", Hidden = true, Risk = Risk.Safe, Impact = made.Impact, Actions = [.. Test("b").Actions, .. made.Actions],
        };
        _window.Scan.Findings = _ => [new Finding { Id = "F7.nvidiaGlobal", Kind = FindingKind.Finding, Status = FindingStatus.Info, Impact = 2, Fix = joined }];
        await TurnedBack(made);
        Assert.Equal("test.a", Row("a").Title);
        await Press(Vm.ReapplyRecordCommand, made.Id);
        Assert.Equal((true, false), (IsOn("a"), IsOn("b")));
    });

    /// <summary>
    /// A left change that the profile recommends waits with the ignored recommendations, not under "Tunero can do this", and
    /// Stop ignoring makes it news again.
    /// </summary>
    [Fact]
    public void ALeftRecommendationIsAnIgnoredOne() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.Contains(Vm.Recommendations, r => r.Tweak?.Id == Mouse);
        Assert.True(await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Mouse)!));
        await _window.Settled();
        foreach (var action in TweakCatalog.Current.Get(Mouse)!.Actions) action.Restore(Pc.Context, Store.Get(Mouse)!.Entries.Single(e => e.TargetKey == action.TargetKey).Original);
        await Scan();
        Assert.Contains(Vm.Recommendations, r => r.Tweak?.Id == Mouse);
        Assert.Null(Vm.IgnoredTweaksText);

        await PressSecond();
        Assert.DoesNotContain(Vm.Recommendations, r => r.Tweak?.Id == Mouse);
        Assert.NotNull(Vm.IgnoredTweaksText);
        var row = Vm.Tweaks.Single(t => t.Tweak.Id == Mouse);
        Assert.Equal((State("LeftAsIs"), "Neutral", true, RowAction.ApplyAgain), (row.StatusText, row.Status, row.IsIgnored, row.Action));
        // Not in the settings, where a second list would forget to end with the change.
        Assert.Empty(_window.Settings.IgnoredTweaks);

        // The backup cannot be written: it stays ignored, and the text says so.
        var file = System.IO.Path.Combine(Store.BackupFolder, Mouse + ".json");
        System.IO.File.SetAttributes(file, System.IO.FileAttributes.ReadOnly);
        await Vm.StopIgnoringCommand.ExecuteAsync(row);
        System.IO.File.SetAttributes(file, System.IO.FileAttributes.Normal);
        Assert.Equal((T("Drift_NotSavedStop", row.Title), Wpf.Ui.Controls.InfoBarSeverity.Warning), (Vm.ResultText, Vm.ResultSeverity));
        Assert.NotNull(Store.Get(Mouse)!.LeftAt);

        await Vm.StopIgnoringCommand.ExecuteAsync(row);
        await _window.Settled();
        Assert.Null(Store.Get(Mouse)!.LeftAt);
        Assert.True(HasBar);
        Assert.Contains(Vm.Recommendations, r => r.Tweak?.Id == Mouse);
        Assert.Null(Vm.IgnoredTweaksText);
    });

    [Fact]
    public void TheTweaksPageFindsWhatIsNoLongerInPlace()
    {
        ProfiledTweak P(TweakState state, bool left = false) =>
            new(new TweakStatus(TweakCatalog.Current.Get(Mouse)!, state, 2, [], null, false, [], true) { LeftAsIs = left }, 2, false, false, null);
        Assert.Contains("gone", MainViewModel.StateFilters);
        Assert.True(MainViewModel.HasFilter(P(TweakState.RevertedByWindows), "gone"));
        Assert.True(MainViewModel.HasFilter(P(TweakState.RevertedByWindows, left: true), "gone"));
        Assert.False(MainViewModel.HasFilter(P(TweakState.Applied), "gone"));
    }

    /// <summary>A search for a cause has the changes in its hands: applying is refused as everywhere, leaving writes no value and works.</summary>
    [Fact]
    public void WhileASearchRunsAChangeCanBeLeftButNotApplied() => SingleThread.Run(async () =>
    {
        await TurnedBack(Test("a"), Test("b"));
        Assert.True(await Vm.Runner.ApplyAsync(Test("c")));
        Assert.True(await Vm.Runner.ApplyAsync(Test("d")));
        await _window.Settled();
        await _window.App.Services.Session.SearchAsync(s => s.Start(null));
        await Scan();
        Dialogs.ConfirmApplyRequests.Clear();
        await PressFirst();
        Assert.Empty(Dialogs.ConfirmApplyRequests);
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, TweakEngine.SearchBlock), Vm.ResultText);
        await PressSecond();
        Assert.Equal((true, true), (IsLeft("a"), IsLeft("b")));
    });
}
