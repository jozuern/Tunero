using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Search;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What the window does from a click to what it says, through its real view model on a fake PC (<see cref="WindowFixture"/>):
/// the verdict after a scan and after a fix, Apply recommended, an import, the way from the search to a row, and when the
/// results are read again. No window opens and nothing on this PC is read or changed.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class WindowFlowTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Trim = "storage.trimOn";

    private readonly WindowFixture _window = new(Mouse, GameMode, Trim);
    private readonly string _language = Loc.Instance.Language;

    /// <summary>A PC with Game Mode and TRIM turned off; Windows' own values count as on.</summary>
    public WindowFlowTests()
    {
        var registry = _window.App.Pc.Registry;
        foreach (var name in new[] { "AutoGameModeEnabled", "AllowAutoGameMode" })
            RegistryValue.Write(registry, Hive.User, @"Software\Microsoft\GameBar", name, "dword", "0");
        RegistryValue.Write(registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification", "dword", "1");
    }

    private MainViewModel Vm => _window.Vm;
    private FakeScanSource Scan => _window.Scan;
    private FakeDialogs Dialogs => _window.App.Dialogs;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private static Finding Problem(string id, FindingKind kind = FindingKind.Finding) => new() { Id = id, Kind = kind, Status = FindingStatus.Problem, Impact = 2 };

    private static Finding Passed(string id) => Problem(id) with { Status = FindingStatus.Ok };

    private static readonly Finding TrimOff = Problem("F18.trim"), LowSpace = Problem("F17.lowDiskSpace"), Memory = Problem("A.xmp", FindingKind.Advisor);

    private static string Title(Finding finding) => new FindingItemViewModel(finding, Loc.Instance.Language).Title;

    private TweakItemViewModel Row(string id) => Vm.Tweaks.Single(t => t.Tweak.Id == id);

    private bool HasBackup(string id) => _window.App.Services.Store.Exists(id);

    private static string Solved(params Finding[] findings) => Loc.Instance.Format("Scan_Solved", string.Join("; ", findings.Select(Title)));

    // From the scan to what the Overview says.

    [Fact]
    public void AScanEndsWithTheVerdictOfItsProblems() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [TrimOff, Memory, Passed("F9.powerSaver")];
        Assert.Equal(Loc.Instance["Dash_VerdictPending"], Vm.VerdictShown);
        await Vm.ScanAsync();
        // Two problems and two recommended changes; Tunero does all of it but the memory.
        Assert.Equal((Loc.Instance["Dash_NeedYouOne"], Loc.Instance.Format("Dash_AlsoImprove", 3)), (Vm.VerdictShown, Vm.VerdictLine));
        Assert.Equal(["A.xmp", "F18.trim"], Vm.Findings.Select(f => f.Finding.Id));
        Assert.Equal(["A.xmp"], Vm.Steps().Select(f => f.Finding.Id));
        Assert.Equal("1", Vm.OverviewBadge);
        Assert.Equal(Trim, Vm.Findings[1].Fix?.Id);
        Assert.Equal([Loc.Instance.Format("Scan_Announce", Vm.Verdict)], _window.Said);
        Assert.Equal((false, false), (ChangeGate.Instance.Scanning, ChangeGate.Instance.Refreshing));
    });

    [Fact]
    public void AFailedScanSaysSoAndLeavesNoVerdict() => SingleThread.Run(async () =>
    {
        Scan.Fails = _ => true;
        await Vm.ScanAsync();
        Assert.Equal(Loc.Instance["Scan_Failed"], Vm.ResultText);
        Assert.Equal("", Vm.Headline);
        Assert.Empty(_window.Said);
        Assert.True(Vm.CanChange);
    });

    // Changes and what is said after them.

    [Fact]
    public void AFixedProblemLeavesTheVerdictAndIsNamedOnce() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 ? [TrimOff, LowSpace] : [Passed("F18.trim"), LowSpace];
        await Vm.ScanAsync();
        _window.Said.Clear();
        await Vm.RunActionCommand.ExecuteAsync(Vm.Findings.First(f => f.Finding.Id == "F18.trim"));
        await _window.Settled();

        Assert.True(HasBackup(Trim));
        // The quick rescan: the slow parts of the last result are reused.
        Assert.Equal(2, Scan.Runs);
        Assert.NotNull(Scan.RunArgs[1].Previous);
        Assert.Equal((Loc.Instance["Dash_NeedYouOne"], Loc.Instance.Format("Dash_AlsoImprove", 2)), (Vm.VerdictShown, Vm.VerdictLine));
        Assert.Equal("1", Vm.OverviewBadge);
        // "Applied: ..." has no full stop of its own.
        Assert.EndsWith(". " + Solved(TrimOff), Vm.ResultText);
        Assert.True(Vm.ResultShowsChanges);
        // One message, with the change's result first: "Scan finished" on its own cut that off.
        Assert.Equal([Loc.Instance.Format("Scan_Now", Vm.ResultText, Vm.Verdict)], _window.Said);
    });

    /// <summary>The bar behind the open sheet closed before anybody saw it, and its message cut off the sheet's own.</summary>
    [Fact]
    public void WhatAChangeSolvedIsSaidWhenItsSheetIsClosed() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 ? [TrimOff, LowSpace] : [Passed("F18.trim"), LowSpace];
        await Vm.ScanAsync();
        // On the Overview the result card names what is solved.
        Vm.CurrentPage = Page.Tweaks;
        _window.Said.Clear();
        Dialogs.SheetsStayOpen = true;
        var fix = Vm.RunActionCommand.ExecuteAsync(Vm.Findings.First(f => f.Finding.Id == "F18.trim"));
        while (Scan.Runs < 2 || Vm.IsScanning) await Task.Delay(10);
        await Task.Delay(50);
        Assert.False(Vm.ResultOpen);
        Assert.Empty(_window.Said);

        Dialogs.ConfirmApplyRequests[^1].Sheet!.NoteClosed();
        await fix;
        while (_window.Said.Count == 0) await Task.Delay(10);
        Assert.Equal((true, Solved(TrimOff)), (Vm.ResultOpen, Vm.ResultText));
        Assert.Equal([Loc.Instance.Format("Scan_Now", Solved(TrimOff), Vm.Verdict)], _window.Said);
    });

    [Fact]
    public void AChangeThatSolvesNothingIsNotTalkedOver() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [LowSpace];
        await Vm.ScanAsync();
        // A recommended change: the verdict counts one less, on a page that does not show it.
        Vm.CurrentPage = Page.Tweaks;
        _window.Said.Clear();
        await Vm.ToggleAsync(Row(GameMode), true);
        await _window.Settled();
        Assert.True(HasBackup(GameMode));
        Assert.Equal(2, Scan.Runs);
        Assert.Empty(_window.Said);
        Assert.True(Vm is { ResultOpen: true, ResultShowsChanges: true });
    });

    [Fact]
    public void ANewVerdictIsASentenceOfItsOwn() => SingleThread.Run(async () =>
    {
        // Nothing else needs the user: the sentence counts the settings, and one of them is done.
        Scan.Findings = _ => [];
        await Vm.ScanAsync();
        _window.Said.Clear();
        await Vm.ToggleAsync(Row(GameMode), true);
        await _window.Settled();
        var applied = Loc.Instance.Format("Result_Applied", Runner.Title(TweakCatalog.Current.Get(GameMode)!));
        Assert.Equal(applied, Vm.ResultText);
        Assert.Equal([Loc.Instance.Format("Scan_Now", applied + ".", Vm.Verdict)], _window.Said);
    });

    [Fact]
    public void ApplyRecommendedAppliesTheTickedOnes() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.Equal([Mouse, GameMode], Vm.Recommendations.Select(r => r.Tweak!.Id).OrderDescending());
        Vm.Recommendations.Single(r => r.Tweak!.Id == GameMode).IsSelected = false;
        await Vm.ApplyRecommendedCommand.ExecuteAsync(null);
        await _window.Settled();

        Assert.Equal([Runner.Title(TweakCatalog.Current.Get(Mouse)!)], Assert.Single(Dialogs.ConfirmApplyRequests).Items.Select(i => i.Title));
        Assert.Equal((true, false), (HasBackup(Mouse), HasBackup(GameMode)));
        var left = Assert.Single(Vm.Recommendations);
        Assert.Equal((GameMode, false), (left.Tweak!.Id, left.IsSelected));
        Assert.Equal(Loc.Instance["Dash_CanImproveOne"], Vm.VerdictShown);
        Assert.Equal(TweakState.Applied, Row(Mouse).Status_.State);
    });

    private ChangeRunner Runner => Vm.Runner;

    /// <summary>Windows creates no restore point and the user cancels: nothing of the file is applied, and nothing is read again.</summary>
    [Fact]
    public void AnImportWithARefusedRestorePointChangesNothing() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        _window.App.Pc.RestorePoints.CreateFails = true;
        var folder = TestFolders.Create("app-import");
        try
        {
            Dialogs.OpenFile = Path.Combine(folder, "changes.tunero.json");
            var (file, _) = ChangeTransfer.Create([Mouse, GameMode], new HashSet<string> { Mouse, GameMode }, TweakCatalog.Current, [], "2.0.0", "26300.1000");
            await File.WriteAllTextAsync(Dialogs.OpenFile, ChangeTransfer.Serialize(file));
            await Vm.ImportChangesCommand.ExecuteAsync(null);
            await _window.Settled();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
        // System Protection is on: the question in the words for that.
        Assert.Equal([true], Dialogs.RestorePointQuestions);
        Assert.Equal((false, false), (HasBackup(Mouse), HasBackup(GameMode)));
        Assert.Equal(1, Scan.Runs);
        Assert.False(ChangeGate.Instance.Busy);
    });

    // Clicks while the quick rescan runs.

    /// <summary>Two more switches turned on while the first change's rescan runs: both stay possible and both are applied after it.</summary>
    [Fact]
    public void ClicksDuringTheRescanAreAppliedAfterIt() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var gate = Scan.Hold(2);
        await Vm.ToggleAsync(Row(Mouse), true);
        await Scan.Started(2);
        Assert.Equal((true, true, false), (Vm.IsScanning, Vm.CanChange, ChangeGate.Instance.Scanning));
        // The last result stays on the page meanwhile.
        Assert.NotEqual(Loc.Instance["Dash_VerdictPending"], Vm.VerdictShown);

        var second = Vm.ToggleAsync(Row(GameMode), true);
        var third = Vm.ToggleAsync(Row(Trim), true);
        await Task.Delay(30);
        Assert.Equal((false, false), (HasBackup(GameMode), HasBackup(Trim)));
        gate.SetResult();
        await second;
        await third;
        await _window.Settled();
        Assert.Equal((true, true), (HasBackup(GameMode), HasBackup(Trim)));
        Assert.All(new[] { Mouse, GameMode, Trim }, id => Assert.True(Row(id) is { IsOn: true, SwitchState: true }, id));
        Assert.DoesNotContain(Loc.Instance["Change_Busy"], _window.Said);
    });

    /// <summary>The same switch clicked again on the old row while its change is read back: the new row decides, so nothing is applied twice.</summary>
    [Fact]
    public void AClickOnARowThatIsOutOfDateGoesByTheNewOne() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var old = Row(Mouse);
        var gate = Scan.Hold(2);
        await Vm.ToggleAsync(old, true);
        await Scan.Started(2);
        var asked = Dialogs.ConfirmApplyCalls;
        var again = Vm.ToggleAsync(old, true);
        var button = Vm.RunActionCommand.ExecuteAsync(old);
        gate.SetResult();
        await again;
        await button;
        Assert.Equal(asked, Dialogs.ConfirmApplyCalls);
        Assert.Equal(Loc.Instance["Result_NothingToDo"], Vm.ResultText);
        // And back: the old row knew of no change to undo.
        await Vm.ToggleAsync(old, false);
        await _window.Settled();
        Assert.False(HasBackup(Mouse));
    });

    /// <summary>Apply recommended clicked during the rescan takes the list that rescan leaves, not the one on screen at the click.</summary>
    [Fact]
    public void ApplyRecommendedDuringTheRescanTakesTheNewList() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var gate = Scan.Hold(2);
        await Vm.ToggleAsync(Row(Mouse), true);
        await Scan.Started(2);
        var all = Vm.ApplyRecommendedCommand.ExecuteAsync(null);
        gate.SetResult();
        await all;
        Assert.Equal([Runner.Title(TweakCatalog.Current.Get(GameMode)!)], Dialogs.ConfirmApplyRequests[^1].Items.Select(i => i.Title));
    });

    [Fact]
    public void AFullScanStillLocksTheSwitches() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var gate = Scan.Hold(2);
        var scan = Vm.ScanAsync();
        await Scan.Started(2);
        Assert.Equal((false, true, Loc.Instance["Dash_VerdictPending"]), (Vm.CanChange, ChangeGate.Instance.Scanning, Vm.VerdictShown));
        gate.SetResult();
        await scan;
        Assert.True(Vm.CanChange);
    });

    // When the results are read again.

    /// <summary>A page's own work (here the component store cleanup) shows on the Overview when that opens, and only once.</summary>
    [Fact]
    public void AProblemSolvedOnAnotherPageIsGoneWhenTheOverviewOpens() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 ? [LowSpace] : [];
        await Vm.ScanAsync();
        _window.Said.Clear();
        Vm.CurrentPage = Page.Settings;
        await Vm.Cleanup.ComponentCleanupCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal(1, Scan.Runs);
        var cleaned = Vm.ResultText;

        Vm.CurrentPage = Page.Overview;
        await _window.Settled();
        Assert.Equal((2, StaleParts.Current), (Scan.Runs, Scan.Stale[1]));
        Assert.NotNull(Scan.RunArgs[1].Previous);
        // The two recommended changes are left, and nothing that needs the user.
        Assert.Equal((Loc.Instance.Format("Dash_CanImprove", 2), null), (Vm.Verdict, Vm.OverviewBadge));
        Assert.Equal($"{cleaned} {Solved(LowSpace)}", Vm.ResultText);
        Assert.Equal([Loc.Instance.Format("Scan_Now", Vm.ResultText, Vm.Verdict)], _window.Said);

        Vm.CurrentPage = Page.Settings;
        Vm.CurrentPage = Page.Overview;
        await _window.Settled();
        Assert.Equal(2, Scan.Runs);
    });

    [Fact]
    public void AnOpenOverviewReadsAgainAtOnce() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Overview;
        Vm.MarkStale(StaleParts.Current | StaleParts.Programs);
        await _window.Settled();
        Assert.Equal((2, StaleParts.Current | StaleParts.Programs), (Scan.Runs, Scan.Stale[1]));
        // Nothing changed: nothing is shown or said for it.
        Assert.Equal((false, 1), (Vm.ResultOpen, _window.Said.Count));
    });

    /// <summary>
    /// The Games page lists the installed games: one that was uninstalled must not stay there. A setting changed elsewhere
    /// moves none of its rows, so opening the page then costs no scan; the Overview still gets its own.
    /// </summary>
    [Fact]
    public void TheGamesPageReadsAgainAfterAnUninstallOnly() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Debloat;
        Vm.MarkStale(StaleParts.Current);
        Vm.CurrentPage = Page.Games;
        await _window.Settled();
        Assert.Equal(1, Scan.Runs);

        Vm.CurrentPage = Page.Debloat;
        Vm.MarkStale(StaleParts.Current | StaleParts.Programs);
        await _window.Settled();
        Assert.Equal(1, Scan.Runs);
        Vm.CurrentPage = Page.Games;
        await _window.Settled();
        Assert.Equal((2, StaleParts.Current | StaleParts.Programs), (Scan.Runs, Scan.Stale[1]));

        Vm.CurrentPage = Page.Overview;
        await _window.Settled();
        Assert.Equal(2, Scan.Runs);
    });

    /// <summary>A startup entry, a service, a feature or a priority refreshes its own page; the Overview follows when it is shown.</summary>
    [Fact]
    public void AChangeOfAnotherPagesListMarksTheResults() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Settings;
        Runner.NotifyChanged(new TweakDefinition { Id = "startup.off.test", Category = "Startup", Impact = TweakCatalog.Current.Get(Mouse)!.Impact, Actions = [] });
        await _window.Settled();
        Assert.Equal(1, Scan.Runs);
        Vm.CurrentPage = Page.Overview;
        await _window.Settled();
        Assert.Equal(2, Scan.Runs);
    });

    [Fact]
    public void ResultsGoneStaleDuringAChangeWaitForItsEnd() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var change = Runner.RunExclusiveAsync("a long one", () => hold.Task);
        Vm.MarkStale(StaleParts.Current);
        await Task.Delay(20);
        Assert.Equal(1, Scan.Runs);
        hold.SetResult();
        await change;
        await _window.Settled();
        Assert.Equal(2, Scan.Runs);
    });

    /// <summary>Back from Windows Settings, where a listed problem was solved; not after a glance elsewhere, and not without a problem.</summary>
    [Theory]
    [InlineData(11, true, 2)]
    [InlineData(10, true, 1)]
    [InlineData(11, false, 1)]
    public void ComingBackLooksWhetherAProblemIsSolved(int seconds, bool problem, int scans) => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 && problem ? [LowSpace] : [];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Settings;
        Vm.WindowReturned();   // the first activation, at the start
        Vm.WindowLeft();
        _window.Now += TimeSpan.FromSeconds(seconds);
        var reads = Scan.Reads.Count;
        Vm.WindowReturned();
        await _window.Settled();
        Assert.Equal(scans, Scan.Runs);
        // Without a problem the settings are read again: another program can have changed one.
        if (!problem) await SingleThread.Until(() => Scan.Reads.Count > reads, "the settings");
        Assert.Equal(scans == 2 ? Solved(LowSpace) : null, Vm.ResultText);
        // What another program can have changed is not taken from memory: the NVIDIA settings, the programs.
        if (scans == 2) Assert.Equal(StaleParts.Outside | StaleParts.Programs, Scan.Stale[^1] & (StaleParts.Outside | StaleParts.Programs));
    });

    // The way around the window.

    [Fact]
    public void ASearchResultOpensItsRow() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [LowSpace, Memory];
        await Vm.ScanAsync();
        // Filters that would hide the tweak give way.
        Vm.TweakViewMode = TweakView.Changed;
        Vm.GlobalSearch = Runner.Title(TweakCatalog.Current.Get(GameMode)!);
        await Vm.SearchDone;
        Vm.OpenSearchResultCommand.Execute(Vm.SearchResults.First(r => r.Result is { Kind: SearchKind.Tweak, ItemId: GameMode }));
        Assert.Equal((Page.Tweaks, false), (Vm.CurrentPage, Vm.SearchResultsOpen));
        Assert.Same(Row(GameMode), Vm.SelectedItem);

        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Finding, "Overview", Memory.Id, "", "", 1, null), ""));
        Assert.Equal(Page.Overview, Vm.CurrentPage);
        Assert.Same(Vm.Steps().Single(f => f.Finding.Id == Memory.Id), Vm.SelectedItem);
    });

    /// <summary>A check takes room only while it needs somebody: passed ones wait behind their count.</summary>
    [Fact]
    public void PassedChecksStayHidden() => SingleThread.Run(async () =>
    {
        static Finding Advice(string id, FindingStatus status) => Problem(id, FindingKind.Advisor) with { Status = status };
        Scan.Findings = _ => [Memory, Advice("A.rebar", FindingStatus.Ok), Advice("A.pcieLink", FindingStatus.Unknown), Advice("A.mixedRam", FindingStatus.Info)];
        await Vm.ScanAsync();
        Assert.Equal(["A.xmp", "A.mixedRam", "A.pcieLink"], Vm.Findings.Select(f => f.Finding.Id));
        Vm.CheckFilter.Key = nameof(CheckResult.Passed);
        Assert.Equal(["A.rebar"], Vm.Checks.Select(f => f.Finding.Id));

        // Ignored: out of the list, the badge and the verdict.
        Assert.Equal("1", Vm.OverviewBadge);
        await Vm.IgnoreCommand.ExecuteAsync(Vm.Findings[0]);
        Assert.Equal(2, Vm.Findings.Count);
        Assert.Null(Vm.OverviewBadge);
        Assert.Equal(["A.xmp"], Vm.IgnoredItems.Select(f => f.Finding.Id));
    });

    /// <summary>The DNS choice and the game settings have a tab of their own: a search result opens it.</summary>
    [Fact]
    public void ASearchResultOpensItsTab() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tweak, "Tools", "network.dns.quad9", "", "", 1, null), ""));
        Assert.Equal((Page.Tools, ToolsViewModel.TabNetwork), (Vm.CurrentPage, Vm.ToolsTab));
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tweak, "Games", "nvidia.lowLatencyOn", "", "", 1, null), ""));
        Assert.Equal((Page.Games, GamesViewModel.TabDriver), (Vm.CurrentPage, Vm.GamesTab));
    });

    /// <summary>After an update from 1.x one bar says which pages moved; closed, it never comes back.</summary>
    [Fact]
    public void TheBarAboutMovedPagesShowsUntilItIsClosed() => SingleThread.Run(async () =>
    {
        (_window.Settings.MovedPagesSeen, _window.Settings.NewsSeenFor) = (false, null);
        // A version with news of its own says it in their card.
        Vm.RunningVersion = new Version(2, 0, 0);
        await Vm.ScanAsync();
        Assert.NotNull(Vm.News);
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);
        Vm.RunningVersion = new Version(1, 9, 0);
        await Vm.ScanAsync();
        Assert.Null(Vm.News);
        var bar = Assert.Single(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);
        Assert.False(bar.IsWarning);
        bar.Action!.Execute(null);
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);
        Assert.True(_window.Settings.MovedPagesSeen);
        await Vm.ScanAsync();
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);
    });

    [Fact]
    public void ALanguageSwitchKeepsTheSelection() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        Scan.Findings = _ => [LowSpace];
        await Vm.ScanAsync();
        Vm.SelectedItem = Vm.Findings.Single();
        var (key, verdict) = (Vm.SelectedItem.Key, Vm.Verdict);
        Loc.Instance.SetLanguage("de");
        await SingleThread.Until(() => Scan.WithSampleCalls > 0, "the checks in German");
        await Task.Delay(20);
        Assert.Equal(key, Vm.SelectedItem?.Key);
        Assert.Same(Vm.Findings.Single(), Vm.SelectedItem);
        Assert.Equal((Loc.Instance["Dash_NeedYouOne"], false), (Vm.Verdict, Vm.Verdict == verdict));
    });

    /// <summary>A link goes out through the window's launcher (recorded here); anything that is no web or Store address does not.</summary>
    [Fact]
    public void OnlyLinksAreOpened()
    {
        Vm.OpenLinkCommand.Execute("https://tunero.dev/");
        Vm.OpenLinkCommand.Execute(@"C:\Windows\System32\cmd.exe");
        Assert.Equal(["https://tunero.dev/"], _window.Links);
    }
}
