using System.Windows;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What the Overview shows besides its numbers (<see cref="OverviewNumbersTests"/>): the one primary action, the counts that
/// filter, what the last changes came to, what is new, and where the search leads. The window's real view model on a fake
/// PC; no window opens and nothing on this PC is read or changed.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class OverviewPageTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Trim = "storage.trimOn";

    private readonly WindowFixture _window = new(Mouse, GameMode, Trim);
    private readonly string _language = Loc.Instance.Language;
    private readonly List<OverviewPlace> _wanted = [];

    /// <summary>A PC with Game Mode and TRIM turned off.</summary>
    public OverviewPageTests()
    {
        Loc.Instance.SetLanguage("en");
        var registry = _window.App.Pc.Registry;
        foreach (var name in new[] { "AutoGameModeEnabled", "AllowAutoGameMode" })
            RegistryValue.Write(registry, Hive.User, @"Software\Microsoft\GameBar", name, "dword", "0");
        RegistryValue.Write(registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification", "dword", "1");
        Vm.OverviewWanted += (_, place) => _wanted.Add(place);
    }

    private MainViewModel Vm => _window.Vm;
    private FakeScanSource Scan => _window.Scan;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private static Finding Result(string id, FindingStatus status = FindingStatus.Problem, int impact = 2) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Impact = impact };

    private static readonly Finding TrimOff = Result("F18.trim"), TrimOn = Result("F18.trim", FindingStatus.Ok), LowSpace = Result("F17.lowDiskSpace"),
        Memory = Result("A.xmp", impact: 4), Startup = Result("F16.startupPrograms", FindingStatus.Info);

    private static string Title(Finding finding) => FindingItemViewModel.TitleOf(finding, Loc.Instance.Language);

    /// <summary>Only the tweaks named read as open; without one there is nothing to recommend.</summary>
    private void OnlyOpen(params string[] ids)
    {
        var detect = Scan.Detect!;
        Scan.Detect = facts => detect(facts).Select(s => ids.Contains(s.Tweak.Id) ? s : s with { Recommended = false }).ToList();
    }

    // The primary action

    [Fact]
    public void TheButtonAppliesWhatIsTicked() => SingleThread.Run(async () =>
    {
        Assert.Null(Vm.PrimaryText);
        Scan.Findings = _ => [TrimOff, Memory];
        await Vm.ScanAsync();
        Assert.Equal("Review and apply 3", Vm.PrimaryText);
        Vm.Recommendations[0].IsSelected = false;
        Assert.Equal("Review and apply 2", Vm.PrimaryText);
        Vm.CurrentPage = Page.Overview;
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal(2, _window.App.Dialogs.ConfirmApplyRequests.Single().Items.Count);
    });

    /// <summary>Nothing left that Tunero can do: the button opens the first of the user's own steps.</summary>
    [Fact]
    public void WithoutAChecklistTheButtonShowsTheFirstStep() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [LowSpace, Memory];
        await Vm.ScanAsync();
        Assert.False(Vm.HasChecklist);
        Assert.Equal("Show the first step", Vm.PrimaryText);
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        Assert.Equal(Memory.Id, Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
    });

    /// <summary>A PC with nothing wrong gets a short page: no button, no list, no badge.</summary>
    [Fact]
    public void WithNothingWrongThePageIsShort() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [TrimOn];
        await Vm.ScanAsync();
        Assert.Equal(("Nothing to improve right now.", null, null, 100), (Vm.VerdictShown, Vm.PrimaryText, Vm.OverviewBadge, Vm.Score));
        Assert.Equal((false, false), (Vm.HasChecklist, Vm.HasAgainst));
        Assert.Empty(Vm.OwnSteps);
        Assert.Empty(Vm.Notes);
        Assert.Empty(Vm.Unread);
        Assert.Null(Vm.ResultCard);
        Assert.Null(Vm.Since);
        Assert.Equal([CheckResult.Passed], Vm.Chips.Where(c => c.HasAny).Select(c => c.Result));
    });

    /// <summary>A failed first scan offers another one; after a good scan the old results stay, and the page says so.</summary>
    [Fact]
    public void AFailedScanOffersAnother() => SingleThread.Run(async () =>
    {
        Scan.Fails = run => run is 1 or 3;
        Scan.Findings = _ => [Memory];
        await Vm.ScanAsync();
        Assert.Equal(("The scan could not finish.", "Scan again", null), (Vm.VerdictShown, Vm.PrimaryText, Vm.ScanFailedNote));
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        Assert.Equal((2, null), (Scan.Runs, Vm.ScanFailedNote));
        var verdict = Vm.VerdictShown;
        await Vm.ScanAsync();
        Assert.Equal((verdict, Loc.Instance["Dash_VerdictFailedOld"]), (Vm.VerdictShown, Vm.ScanFailedNote));
        Assert.Single(Vm.OwnSteps);
    });

    // The counts

    [Fact]
    public void ACountShowsOnlyItsResults() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [LowSpace, Memory, Startup, TrimOn];
        await Vm.ScanAsync();
        Assert.Equal(["Problems: 2", "Worth a look: 1", "Passed: 1"], Vm.Chips.Where(c => c.HasAny).Select(c => c.Text));
        Assert.Equal("Problems: 2, Worth a look: 1, Passed: 1", Vm.ChecksText);
        _window.Said.Clear();
        var (problems, passed) = (Vm.Chips[0], Vm.Chips[3]);
        problems.IsOn = true;
        Assert.Equal((CheckResult.Problem, false), (Vm.ShownResult, Vm.ShowsLists));
        Assert.Equal([Memory.Id, LowSpace.Id], Vm.Filtered.Select(r => r.Finding.Id));
        Assert.Equal(["Only shown: Problems: 2"], _window.Said);
        // One count at a time, and the same one again shows everything.
        passed.IsOn = true;
        Assert.Equal((false, CheckResult.Passed), (problems.IsOn, Vm.ShownResult));
        Assert.Equal([TrimOn.Id], Vm.Filtered.Select(r => r.Finding.Id));
        passed.IsOn = false;
        Assert.Null(Vm.ShownResult);
        Assert.True(Vm.ShowsLists);

        // The last problem is solved while only problems show: the whole page is back.
        problems.IsOn = true;
        Scan.Findings = _ => [TrimOn];
        await Vm.ScanAsync();
        Assert.Null(Vm.ShownResult);
        Assert.False(problems.IsOn);
    });

    [Fact]
    public void OnlyTheFirstNotesShowAtFirst() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [.. Enumerable.Range(0, 5).Select(i => Startup with { InstanceKey = $"{i}", Impact = i })];
        await Vm.ScanAsync();
        Assert.Equal(["4", "3", "2"], Vm.Notes.Select(r => r.Finding.InstanceKey));
        Assert.Equal("Show all (5)", Vm.NotesMoreText);
        Vm.ToggleNotesCommand.Execute(null);
        Assert.Equal((5, "Show fewer"), (Vm.Notes.Count, Vm.NotesMoreText));
    });

    // What the last changes came to

    [Fact]
    public void ABatchLeavesACardWithWhatCameOfIt() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 ? [TrimOff, LowSpace] : [TrimOn, LowSpace];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Overview;
        var before = Vm.Score;
        _window.Said.Clear();
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        await _window.Settled();

        var card = Vm.ResultCard!;
        Assert.Equal("Done: 3 changes applied", card.Title);
        Assert.Equal($"Solved: {Title(TrimOff)}", card.Lines[0].Text);
        Assert.Equal($"Readiness: {Vm.Score}, before {before}", card.Lines[1].Text);
        Assert.Equal("Still to improve: 1", card.Lines[^1].Text);
        Assert.True(card is { HasChanges: true, OffersMeasure: true });
        // The card takes the place of the bar at the bottom, and the keyboard goes to it.
        Assert.False(Vm.ResultOpen);
        Assert.Contains(OverviewPlace.Result, _wanted);
        Assert.NotEmpty(_window.Said);

        // It stays over another scan until it is closed.
        await Vm.ScanAsync();
        Assert.Equal(card.Title, Vm.ResultCard?.Title);
        Vm.DismissResultCommand.Execute(null);
        Assert.Null(Vm.ResultCard);
        await Vm.ScanAsync();
        Assert.Null(Vm.ResultCard);
    });

    /// <summary>
    /// Three applied, one of them for the next restart, and one that failed (the made-up batch of --overview-demo): each has
    /// its line, what is left stands last, and the restart is offered here instead of in a notice above.
    /// </summary>
    [Fact]
    public void TheCardNamesTheRestartAndWhatFailed() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Memory];
        await Vm.ScanAsync();
        Vm.PreviewOverview("restart");
        var card = Vm.ResultCard!;
        Assert.Equal(("Done: 3 changes applied", 1, true), (card.Title, card.Restart, card.OffersRestart));
        var restart = Assert.Single(card.Lines, l => l.Text.StartsWith("Take effect after a restart: ", StringComparison.Ordinal));
        Assert.True(card.Lines.ToList().IndexOf(restart) < card.Lines.Count - 1);
        Assert.Contains("0x80070005", Assert.Single(card.Lines, l => l.BrushKey == StatusIcons.BrushKey("Problem")).Text, StringComparison.Ordinal);
        Assert.Equal($"Still to improve: {Vm.OverviewBadge}", card.Lines[^1].Text);
        // Read out as one text when the focus comes to it.
        Assert.StartsWith("Done: 3 changes applied. ", card.Spoken, StringComparison.Ordinal);
        Assert.All(card.Lines, l => Assert.Contains(l.Text.TrimEnd('.'), card.Spoken, StringComparison.Ordinal));
    });

    /// <summary>One switch on another page is no news for the Overview; a fix on the Overview is.</summary>
    [Fact]
    public void ASingleFixHasACardOnlyOnTheOverview() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run < 3 ? [TrimOff] : [TrimOn];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Tweaks;
        await Vm.ToggleAsync(Vm.Tweaks.Single(t => t.Tweak.Id == GameMode), true);
        await _window.Settled();
        Assert.Null(Vm.ResultCard);

        Vm.CurrentPage = Page.Overview;
        await Vm.RunActionCommand.ExecuteAsync(Vm.Findings.First(f => f.Finding.Id == TrimOff.Id));
        await _window.Settled();
        Assert.Equal(("Done: 1 change applied", $"Solved: {Title(TrimOff)}"), (Vm.ResultCard!.Title, Vm.ResultCard.Lines[0].Text));
        // The row keeps the focus and the bar says what happened.
        Assert.DoesNotContain(OverviewPlace.Result, _wanted);
        Assert.True(Vm.ResultOpen);
    });

    /// <summary>After the restart the first scan says which changes work now; once, and only those Tunero still has a backup of.</summary>
    [Fact]
    public void ARestartIsFollowedUp() => SingleThread.Run(async () =>
    {
        var detect = Scan.Detect!;
        var state = TweakState.PendingRestart;
        Scan.Detect = facts => detect(facts).Select(s => s.Tweak.Id is GameMode or Mouse ? s with { State = state, HasBackup = true } : s).ToList();
        await Vm.ScanAsync();
        Assert.Equal([GameMode, Mouse], _window.Settings.AwaitingRestart);
        Assert.Null(Vm.ResultCard);

        state = TweakState.Applied;
        await Vm.ScanAsync();
        Assert.Equal("Your 2 changes are now in effect.", Vm.ResultCard!.Title);
        Assert.Equal(2, Vm.ResultCard.Lines.Count);
        Assert.Empty(_window.Settings.AwaitingRestart);
        Vm.DismissResultCommand.Execute(null);
        await Vm.ScanAsync();
        Assert.Null(Vm.ResultCard);
    });

    /// <summary>Only what a tweak is rated for is named, in the words of the rows.</summary>
    [Fact]
    public void WhatCanBeNoticedComesFromTheCatalog()
    {
        var tweaks = TweakCatalog.Current.Visible;
        Assert.Null(MainViewModel.NoticeText(tweaks.Where(t => t.Impact.Effect.All(e => e is Effect.None or Effect.Prerequisite)), "en"));
        var text = MainViewModel.NoticeText([TweakCatalog.Current.Get(Trim)!], "en")!;
        Assert.Contains(Labels.Current.Get("en", $"effect.{Effect.Stutter}"), text, StringComparison.Ordinal);
    }

    // What is new

    private Version Newest => CatalogData.Current.News.Versions[0].Number;

    [Fact]
    public void TheNewsShowOnceAfterAnUpdate() => SingleThread.Run(async () =>
    {
        _window.Settings.MovedPagesSeen = false;
        Vm.RunningVersion = new Version(Newest.Major, Newest.Minor, 3);
        await Vm.ScanAsync();
        var news = CatalogData.Current.News.Versions[0];
        Assert.Equal(($"New in {news.Version}", news.Lines.Count), (Vm.News!.Title, Vm.News.Rows.Count));
        // One of its lines says where the pages went: not twice.
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);

        Vm.DismissNewsCommand.Execute(null);
        Assert.Null(Vm.News);
        Assert.Equal((news.Version, true), (_window.Settings.NewsSeenFor, _window.Settings.MovedPagesSeen));
        await Vm.ScanAsync();
        Assert.Null(Vm.News);

        // Settings, About brings them back.
        Assert.True(Vm.HasNews);
        Vm.CurrentPage = Page.Settings;
        Vm.ShowNewsCommand.Execute(null);
        Assert.NotNull(Vm.News);
        Assert.Equal((Page.Overview, OverviewPlace.News), (Vm.CurrentPage, _wanted[^1]));
    });

    /// <summary>Everything is new to somebody who starts Tunero for the first time, and a version without an entry has no news.</summary>
    [Fact]
    public void ANewcomerGetsNoNews() => SingleThread.Run(async () =>
    {
        _window.Settings.IntroSeen = false;
        Vm.RunningVersion = Newest;
        await Vm.ScanAsync();
        Assert.Null(Vm.News);
        _window.Settings.IntroSeen = true;
        Vm.RunningVersion = new Version(Newest.Major + 7, 0);
        await Vm.ScanAsync();
        Assert.Equal((null, false), (Vm.News, Vm.HasNews));
    });

    // Where the rest of the app leads

    /// <summary>The page "Manual checks" of 1.x is a section: its name in the search leads there, also with the Overview open already.</summary>
    [Fact]
    public void TheOldPageNameLeadsToItsSection() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Memory];
        await Vm.ScanAsync();
        foreach (var from in new[] { Page.Settings, Page.Overview })
        {
            Vm.CurrentPage = from;
            Vm.ShownResult = CheckResult.Problem;
            _wanted.Clear();
            Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tool, "Overview", "Advisor_Title", "", "", 1, null), ""));
            Assert.Equal((Page.Overview, null), (Vm.CurrentPage, Vm.ShownResult));
            Assert.Equal([OverviewPlace.OwnSteps], _wanted);
        }
    });

    [Fact]
    public void ABarOpensItsCheck() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Memory, TrimOn];
        await Vm.ScanAsync();
        Vm.OpenCheckCommand.Execute(Vm.CheckBars[0]);
        // The row of the list, so the open details mark it.
        Assert.Same(Vm.OwnSteps.Single(), Vm.SelectedItem);
        // A passed check has no row and opens in the pane alone; it stays open over a scan.
        Vm.OpenCheckCommand.Execute(Vm.CheckBars[^1]);
        Assert.Equal(TrimOn.Id, Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
        await Vm.ScanAsync();
        Assert.Equal(TrimOn.Id, Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
    });

    /// <summary>A row says why it is there and what its state is: the summary stood on the card for the eye alone.</summary>
    [Fact]
    public void ARowSpeaksItsReason() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Memory, TrimOff];
        await Vm.ScanAsync();
        var row = Vm.OwnSteps.Single();
        Assert.Contains(row.Summary.TrimEnd('.'), row.SpokenText, StringComparison.Ordinal);
        Assert.Contains(row.EffortText!.TrimEnd('.'), row.SpokenText, StringComparison.Ordinal);
        // The button on a BIOS setting shows its steps; it was read out as the restart, which only the details have.
        Assert.Equal((Loc.Instance["Step_ShowSteps"], $"{Loc.Instance["Step_ShowSteps"]}: {row.Title}"), (row.RowActionText, row.RowActionLabel));
        Assert.All(Vm.Recommendations, l => Assert.Contains(l.Reason.TrimEnd('.'), l.SpokenText, StringComparison.Ordinal));
        Assert.Contains($"Fixes: {Title(TrimOff)}.", Vm.Recommendations.Single(l => l.Tweak!.Id == Trim).SpokenText, StringComparison.Ordinal);
        var tweak = Vm.Tweaks.First(t => t.Tweak.Id == GameMode);
        Assert.Contains(tweak.Summary.TrimEnd('.'), tweak.SpokenText, StringComparison.Ordinal);
        // A rebuilt line is found again by its key, so the focus stays on it.
        Assert.Equal($"plan:{Trim}", RowFocus.KeyOf(Vm.Recommendations.Single(l => l.Tweak!.Id == Trim)));
        Assert.Equal("against:x", RowFocus.KeyOf(new AgainstLine("x", "", "", true)));
    });

    // The four numbers

    [Fact]
    public void ATileThatCouldNotBeReadSaysSo()
    {
        var os = new BuildInfo(26300, 1000, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null);
        var unread = MainViewModel.FactTiles(new HardwareProfile { Os = os }, 0);
        Assert.Equal([Page.Cleanup, Page.Startup, Page.Health, Page.Changes], unread.Select(t => t.Page));
        Assert.Equal(["not readable", "not readable", "not readable", "0"], unread.Select(t => t.Value));
        Assert.Null(unread[0].Share);

        var read = MainViewModel.FactTiles(new HardwareProfile
        {
            Os = os,
            Storage = new StorageInfo([], [new Volume(@"D:\", "", 100, 1, 1, false), new Volume(@"C:\", "", 400L << 30, 100L << 30, 0, true)]),
            Extras = new HardwareExtras
            {
                StartupPrograms = ["Discord", "Steam"],
                UnexpectedShutdowns = [new UnexpectedShutdown(DateTime.UtcNow.AddDays(-1), 0x133, false), new UnexpectedShutdown(DateTime.UtcNow.AddDays(-2), 0, false)],
            },
        }, 7);
        Assert.Equal([ByteSize.Format(100L << 30), "2", "2", "7"], read.Select(t => t.Value));
        Assert.Equal("Free on C:", read[0].Caption);
        Assert.Equal(0.75, read[0].Share);
        Assert.StartsWith("Free on C: ", read[0].Spoken, StringComparison.Ordinal);
        Assert.Equal("Free on C: not readable", unread[0].Spoken);
    }

    // The bars

    /// <summary>A bar is thin: its whole column counts, and the last row ends where the bars do.</summary>
    [Fact]
    public void ThePointerFindsTheBar()
    {
        var perRow = CheckStrip.PerRow(80);
        Assert.Equal(10, perRow);
        for (var i = 0; i < 23; i++)
        {
            var place = CheckStrip.PlaceOf(i, perRow, CheckResult.Passed);
            Assert.True(place.Right <= 80);
            Assert.Equal(i, CheckStrip.IndexAt(new Point(place.X + 1, place.Y + 1), perRow, 23));
        }
        Assert.Equal(-1, CheckStrip.IndexAt(new Point(25, 80), perRow, 23));
        Assert.Equal(-1, CheckStrip.IndexAt(new Point(200, 5), perRow, 23));
        Assert.Equal(-1, CheckStrip.IndexAt(new Point(-1, 5), perRow, 23));
        // The problems stand out by their height, with their feet on one line.
        Assert.Equal(CheckStrip.PlaceOf(0, 9, CheckResult.Problem).Bottom, CheckStrip.PlaceOf(1, 9, CheckResult.Unread).Bottom);
        Assert.True(CheckStrip.PlaceOf(0, 9, CheckResult.Problem).Height > CheckStrip.PlaceOf(1, 9, CheckResult.Note).Height);
    }
}
