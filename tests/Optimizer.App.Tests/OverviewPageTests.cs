using System.IO;
using System.Windows;
using System.Xml.Linq;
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
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;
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

    /// <summary>
    /// A new version is said once: on the Overview by its info bar, which has the same button, and on every other page by the
    /// result bar at the bottom. Both together covered the results with a repetition.
    /// </summary>
    [Theory]
    [InlineData(Page.Overview, false)]
    [InlineData(Page.Tweaks, true)]
    public void ANewVersionIsSaidOnce(Page open, bool inResultBar) => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = open;
        Vm.PreviewUpdateFound(new Version(99, 0, 0));
        Assert.Equal((inResultBar, inResultBar), (Vm.ResultOpen, Vm.ResultShowsUpdate));
        Assert.Single(Vm.Banners, b => b.Text == Loc.Instance.Format("Update_Available", "99.0.0"));
        Assert.Equal("1", Vm.SettingsBadge);
    });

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

    /// <summary>
    /// "Measure in a game" came after the changes, when there was no "before" any more. The checklist says it first, but only
    /// to who plays, and only where a line can change the frame rate: the mouse acceleration cannot.
    /// </summary>
    [Theory]
    [InlineData(GameMode, "gaming", true)]
    [InlineData(Mouse, "gaming", false)]
    [InlineData(GameMode, "office", false)]
    public void MeasuringComesBeforeTheChanges(string tweak, string profile, bool said) => SingleThread.Run(async () =>
    {
        OnlyOpen(tweak);
        Scan.Findings = _ => [Memory];
        await Vm.ScanAsync();
        Vm.SelectedProfile = Vm.ProfileOptions.Single(p => p.Id == profile);
        await _window.Settled();
        Assert.Equal(said, Vm.OffersMeasureFirst);
    });

    /// <summary>Both ways to the benchmark bring its card into view, not only the page it is on.</summary>
    [Fact]
    public void MeasuringOpensTheBenchmark() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var wanted = new List<string?>();
        Vm.PlaceWanted += (_, place) => wanted.Add(place?.ItemId);
        Vm.CurrentPage = Page.Overview;
        Vm.MeasureCommand.Execute(null);
        Assert.Equal(Page.Performance, Vm.CurrentPage);
        Assert.Equal(["Bench_Title"], wanted);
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

    /// <summary>
    /// Whoever updates without ever having closed the introduction sees the news as well: they waited for a click on "Got it",
    /// which nobody has to make. The note that pages moved stays away, since the news say the same.
    /// </summary>
    [Fact]
    public void TheNewsDoNotWaitForTheIntroduction() => SingleThread.Run(async () =>
    {
        Vm.RunningVersion = Newest;
        (_window.Settings.IntroSeen, _window.Settings.MovedPagesSeen) = (false, false);
        await Vm.ScanAsync();
        Assert.NotNull(Vm.News);
        Vm.DismissIntroCommand.Execute(null);
        Assert.NotNull(Vm.News);
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);
        Vm.DismissNewsCommand.Execute(null);
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);
    });

    /// <summary>"Scan again" on the card stood in a part that only a result shows, so after a failed first scan nobody saw it.</summary>
    [Fact]
    public void TheButtonShowsWithoutAResult() => SingleThread.Run(async () =>
    {
        var button = View("OverviewPage").Descendants().Single(e => (string?)e.Attribute("Command") == "{Binding TakePrimaryCommand}");
        var conditions = button.Ancestors().Select(e => (string?)e.Attribute("Visibility")).OfType<string>().ToList();
        Assert.Contains(conditions, c => c.Contains(nameof(Vm.HasActions), StringComparison.Ordinal));
        Assert.DoesNotContain(conditions, c => c.Contains(nameof(Vm.HasScore), StringComparison.Ordinal));

        Scan.Fails = run => run == 1;
        OnlyOpen();
        Scan.Findings = _ => [TrimOn];
        Assert.False(Vm.HasActions);
        await Vm.ScanAsync();
        Assert.Equal((true, false), (Vm.HasActions, Vm.HasScore));
        // Nothing to do, but a result to share.
        await Vm.ScanAsync();
        Assert.Equal((true, null), (Vm.HasActions, Vm.PrimaryText));
    });

    /// <summary>
    /// With its fix ignored a problem stood under "You change this yourself" with a button that let Tunero change it. The row
    /// shows how to do it by hand until the fix is no longer ignored.
    /// </summary>
    [Fact]
    public void AnIgnoredFixIsNotOfferedOnTheRow() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [TrimOff];
        await Vm.ScanAsync();
        Assert.Equal((1, 0), (Vm.Recommendations.Count, Vm.OwnSteps.Count));
        Assert.NotNull(Vm.Findings.Single().Fix);

        Vm.IgnoreTweakCommand.Execute(Trim);
        await _window.Settled();
        Assert.Equal((Loc.Instance["Dash_VerdictOneSelf"], 0), (Vm.VerdictShown, Vm.Recommendations.Count));
        var row = Vm.OwnSteps.Single();
        Assert.Null(row.Fix);
        Assert.Equal((Loc.Instance["Step_ShowSteps"], true), (row.RowActionText, row.NextStep is not null));
        await Vm.RunRowActionCommand.ExecuteAsync(row);
        Assert.Empty(_window.App.Dialogs.ConfirmApplyRequests);
        Assert.Same(row, Vm.SelectedItem);

        await Vm.StopIgnoringCommand.ExecuteAsync(Vm.Tweaks.Single(t => t.Tweak.Id == Trim));
        Assert.NotNull(Vm.Findings.Single().Fix);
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
        var (problems, passed) = (Vm.Chips.Single(c => c.Result == CheckResult.Problem), Vm.Chips.Single(c => c.Result == CheckResult.Passed));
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
        Assert.Equal(("Done: 3 changes applied", 1, true), (card.Title, card.Restart.Count, card.OffersRestart));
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

    private const string LongPaths = "system.longPaths", NumLock = "personalize.numLockAtSignIn";

    /// <summary>A PC with two tweaks that need a restart, scanned, with the Overview open.</summary>
    private static async Task<WindowFixture> WithRestartTweaksAsync()
    {
        var window = new WindowFixture(Mouse, LongPaths, NumLock);
        await window.Vm.ScanAsync();
        window.Vm.CurrentPage = Page.Overview;
        return window;
    }

    private static async Task ApplyAsync(WindowFixture window, params TweakDefinition[] tweaks)
    {
        await window.Vm.Runner.ApplyBatchAsync(tweaks, "title", "summary");
        await window.Settled();
    }

    private static TweakDefinition Known(string id) => TweakCatalog.Current.Get(id)!;

    private static bool AsksForRestart(MainViewModel vm) => vm.Banners.Any(b => b.ActionText == Loc.Instance["Restart_Now"]);

    /// <summary>The card said "Done: 2 changes applied" and offered the restart for them after both had been undone.</summary>
    [Fact]
    public void AnUndoneChangeLeavesTheCard() => SingleThread.Run(async () =>
    {
        using var window = await WithRestartTweaksAsync();
        var vm = window.Vm;
        await ApplyAsync(window, Known(LongPaths), Known(Mouse));
        Assert.Equal(("Done: 2 changes applied", true), (vm.ResultCard!.Title, vm.ResultCard.OffersRestart));
        Assert.False(AsksForRestart(vm));

        await vm.Runner.UndoAsync(Known(LongPaths));
        await window.Settled();
        Assert.Equal(("Done: 1 change applied", false), (vm.ResultCard!.Title, vm.ResultCard.OffersRestart));
        Assert.DoesNotContain(vm.ResultCard.Lines, l => l.Text.Contains(FindingTitle(LongPaths), StringComparison.Ordinal));

        await vm.Runner.UndoAllAsync();
        await window.Settled();
        Assert.Null(vm.ResultCard);
        // Turned on again on another page it is no result of the Overview.
        vm.CurrentPage = Page.Tweaks;
        await vm.Runner.ApplyAsync(Known(Mouse));
        await window.Settled();
        Assert.Null(vm.ResultCard);

        string FindingTitle(string id) => vm.Runner.Title(Known(id));
    });

    /// <summary>The notice went by the number of changes that wait, so one that the card does not name was hidden by another.</summary>
    [Fact]
    public void TheCardHidesOnlyTheRestartItNames() => SingleThread.Run(async () =>
    {
        using var window = await WithRestartTweaksAsync();
        var (vm, store) = (window.Vm, window.App.Services.Store);
        await ApplyAsync(window, Known(NumLock));
        // Windows restarted since: undoing it waits for the next restart.
        var backup = store.Get(NumLock)!;
        backup.PendingRestartSince = null;
        store.Save(backup);
        // A change that no list of tweaks shows, like a service.
        var service = OnValue("service", restart: true, 1);
        await ApplyAsync(window, service);
        Assert.Equal([service.Id], vm.ResultCard!.Restart);
        Assert.False(AsksForRestart(vm));

        await vm.Runner.UndoAsync(Known(NumLock));
        await window.Settled();
        Assert.Equal(TweakState.UndoPendingRestart, window.App.Services.Engine.DetectState(Known(NumLock), window.Scan.BaseFacts));
        Assert.True(vm.ResultCard is { OffersRestart: true });
        Assert.True(AsksForRestart(vm));
    });

    /// <summary>"Your 2 changes are now in effect" went on naming one that was undone a minute later.</summary>
    [Fact]
    public void AnUndoneChangeIsNoLongerInEffect() => SingleThread.Run(async () =>
    {
        var detect = Scan.Detect!;
        var on = new HashSet<string> { GameMode, Mouse };
        Scan.Detect = facts => detect(facts).Select(s => on.Contains(s.Tweak.Id) ? s with { State = TweakState.Applied, HasBackup = true } : s).ToList();
        _window.Settings.AwaitingRestart = [GameMode, Mouse];
        await Vm.ScanAsync();
        Assert.Equal("Your 2 changes are now in effect.", Vm.ResultCard!.Title);
        on.Remove(Mouse);
        await Vm.ScanAsync();
        Assert.Equal(("Your change is now in effect.", 1), (Vm.ResultCard!.Title, Vm.ResultCard.Lines.Count));
        on.Clear();
        await Vm.ScanAsync();
        Assert.Null(Vm.ResultCard);
    });

    /// <summary>One value written twice: after the change Windows holds another one than the first action wrote.</summary>
    private static TweakDefinition Ineffective(string name) => OnValue(name, restart: false, 1, 2);

    private static TweakDefinition OnValue(string name, bool restart, params int[] values) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe, Restart = restart,
        Impact = new ImpactInfo { Gaming = 3, Basis = "measured", Effect = [Effect.Fps] },
        Actions = [.. values.Select(value => new RegistryAction
            { Hive = Hive.Machine, Path = @"SOFTWARE\TuneroTest\Overview", Name = name, Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(value) })],
    };

    /// <summary>A change that Windows does not use was counted as done, and nothing on the card said so.</summary>
    [Fact]
    public void AChangeWithoutEffectIsNotCountedAsDone() => SingleThread.Run(async () =>
    {
        using var window = await WithRestartTweaksAsync();
        var vm = window.Vm;
        await ApplyAsync(window, Known(Mouse), Ineffective("ignored"));
        var card = vm.ResultCard!;
        Assert.Equal("Done: 1 change applied", card.Title);
        Assert.Equal(Loc.Instance.Format("Result_Ineffective", "test.ignored"), Assert.Single(card.Lines, l => l.BrushKey == StatusIcons.BrushKey("Problem")).Text);
        Assert.DoesNotContain(card.Lines, l => l.Text.StartsWith("You can notice it in", StringComparison.Ordinal));

        await ApplyAsync(window, Ineffective("alone"));
        Assert.Equal((Loc.Instance["Done_TitleNoEffect"], true, false), (vm.ResultCard!.Title, vm.ResultCard.HasChanges, vm.ResultCard.OffersMeasure));
    });

    /// <summary>What the user solves by hand an hour later is not what the changes came to.</summary>
    [Fact]
    public void OnlyTheFirstScanAfterAChangeCounts() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run switch { 1 => [TrimOff, LowSpace, Memory], 2 => [TrimOn, LowSpace, Memory], 3 => [TrimOn, LowSpace], _ => [TrimOff, LowSpace] };
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Overview;
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal(2, Scan.Runs);
        Assert.Equal($"Solved: {Title(TrimOff)}", Vm.ResultCard!.Lines[0].Text);
        Assert.StartsWith($"Readiness: {Vm.Score}, before ", Vm.ResultCard.Lines[1].Text, StringComparison.Ordinal);

        await Vm.ScanAsync();
        Assert.Equal($"Solved: {Title(TrimOff)}", Vm.ResultCard!.Lines[0].Text);
        // The number above has moved on for another reason: the card does not name an older one beside it.
        Assert.DoesNotContain(Vm.ResultCard.Lines, l => l.Text.StartsWith("Readiness: ", StringComparison.Ordinal));

        // The problem is back: it is not solved.
        await Vm.ScanAsync();
        Assert.DoesNotContain(Vm.ResultCard!.Lines, l => l.Text.StartsWith("Solved: ", StringComparison.Ordinal));
    });

    /// <summary>
    /// The scan after the change lacks a part: its check is silent, and the card called the problem solved. The part decides when
    /// it answers, or the next scan that has it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatTheScanCouldNotLookAtIsNotSolvedOnTheCard(bool answers) => SingleThread.Run(async () =>
    {
        var limits = Result("A.raptorlake");
        var part = new HashSet<string> { ScanPart.Cpu };
        var answer = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        Scan.Evaluate = p => Scan.Runs == 1 ? [TrimOff, limits] : p.ProbeFailed(ScanPart.Cpu) ? [TrimOn] : [TrimOn, limits with { Status = FindingStatus.Ok }];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Overview;
        Scan.Hardware = p => p with { StillReading = part, ProbeErrors = new Dictionary<string, string> { [ScanPart.Cpu] = "still being read" } };
        Scan.Late = _ => answer.Task;
        await ApplyAsync(_window, Known(Trim), Known(Mouse));
        Assert.Equal(2, Scan.Runs);
        Assert.Equal($"Solved: {Title(TrimOff)}", Vm.ResultCard!.Lines[0].Text);
        // Without the check its points are missing too: the number says nothing about the change yet.
        Assert.DoesNotContain(Vm.ResultCard.Lines, l => l.Text.StartsWith("Readiness: ", StringComparison.Ordinal));

        if (answers) answer.SetResult(new LateHardware(Vm.Profile! with { StillReading = new HashSet<string>(), ProbeErrors = new Dictionary<string, string>() }, part, null));
        else
        {
            Scan.Hardware = p => p;
            Scan.Late = _ => null;
            await Vm.ScanAsync();
        }
        await SingleThread.Until(() => Vm.ResultCard!.Lines[0].Text.Contains(Title(limits), StringComparison.Ordinal), "the processor's result");
        Assert.StartsWith("Solved: ", Vm.ResultCard!.Lines[0].Text, StringComparison.Ordinal);
        Assert.Contains(Title(TrimOff), Vm.ResultCard.Lines[0].Text, StringComparison.Ordinal);
        Assert.StartsWith($"Readiness: {Vm.Score}, before ", Vm.ResultCard.Lines[1].Text, StringComparison.Ordinal);

        // A later scan without the part takes the line back instead of claiming it, and brings nothing new.
        Scan.Hardware = p => p with { ProbeErrors = new Dictionary<string, string> { [ScanPart.Cpu] = "no answer" } };
        Scan.Late = _ => null;
        await Vm.ScanAsync();
        Assert.Equal($"Solved: {Title(TrimOff)}", Vm.ResultCard!.Lines[0].Text);
    });

    /// <summary>The card named a problem that the page of this profile never showed.</summary>
    [Fact]
    public void WhatTheProfileHidesIsNotSolvedOnTheCard() => SingleThread.Run(async () =>
    {
        _window.Settings.Profile = "office";
        var hidden = Result("F10.x3d");
        Scan.Findings = run => run == 1 ? [hidden, TrimOff] : [TrimOn];
        await Vm.ScanAsync();
        Assert.DoesNotContain(Vm.OwnSteps, r => r.Finding.Id == hidden.Id);
        Vm.CurrentPage = Page.Overview;
        await ApplyAsync(_window, Known(Trim), Known(Mouse));
        Assert.Equal($"Solved: {Title(TrimOff)}", Vm.ResultCard!.Lines[0].Text);
    });

    private static string? Notice(string id, int rating) => MainViewModel.NoticeText([(Known(id), rating)], "en");

    /// <summary>
    /// Only an effect that the evidence carries is promised: rated at least 2 here and not disputed. "You can notice it in: FPS"
    /// stood there for three tweaks whose own pages call the effect disputed.
    /// </summary>
    [Fact]
    public void WhatCanBeNoticedComesFromTheCatalog()
    {
        var known = TweakCatalog.Current.Visible;
        foreach (var id in new[] { "memory.sysmainOff", "network.nagleOff", "background.backgroundAppsOff" })
        {
            Assert.Equal("disputed", Known(id).Impact.Basis);
            Assert.Null(Notice(id, 5));
        }
        Assert.All(known.Where(t => t.Impact.Effect.All(e => e is Effect.None or Effect.Prerequisite)), t => Assert.Null(Notice(t.Id, 5)));
        Assert.Null(Notice(Trim, 1));
        Assert.Equal(Labels.Current.Get("en", $"effect.{Effect.Stutter}"), Notice(Trim, 2));
        // One that is rated for it does not lend its rating to another.
        Assert.Equal(Notice(Trim, 2), MainViewModel.NoticeText([(Known(Trim), 2), (Known(Mouse), 1), (Known("network.nagleOff"), 0)], "en"));
    }

    /// <summary>Game Mode and the mouse are rated 1 here: nothing to promise. A solved problem counts with its own rating, as in the checklist.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void TheCardPromisesOnlyWhatCounts(int impact, bool says) => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 ? [TrimOff with { Impact = impact }] : [TrimOn];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Overview;
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal("Done: 3 changes applied", Vm.ResultCard!.Title);
        Assert.Equal(says ? [$"You can notice it in: {Notice(Trim, 2)}"] : Array.Empty<string>(),
            Vm.ResultCard.Lines.Select(l => l.Text).Where(l => l.StartsWith("You can notice it in", StringComparison.Ordinal)));
    });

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
        (_window.Settings.IntroSeen, _window.Settings.NewsSeenFor) = (false, CatalogData.Current.News.Versions[0].Version);
        Vm.RunningVersion = Newest;
        await Vm.ScanAsync();
        Assert.Null(Vm.News);
        // Somebody who came from an older version and never closed the introduction is no newcomer.
        _window.Settings.NewsSeenFor = null;
        await Vm.ScanAsync();
        Assert.NotNull(Vm.News);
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

    // The keyboard focus

    private static XDocument View(string name) => XDocument.Load(Path.Combine(RepoPaths.App, "Views", name + ".xaml"));

    /// <summary>What a list bound to <paramref name="binding"/> shows ("{Binding Symptom.Results}").</summary>
    private static Type? RowOf(string? binding)
    {
        var type = typeof(MainViewModel);
        foreach (var part in (binding ?? "").Replace("{Binding ", "", StringComparison.Ordinal).TrimEnd('}').Split('.')) type = type?.GetProperty(part)?.PropertyType;
        return type?.GetGenericArguments().FirstOrDefault();
    }

    /// <summary>
    /// Every rebuild makes new rows, and four lists of the page lost the focus with the old ones: the next Tab started at the
    /// top of the window.
    /// </summary>
    [Theory]
    [InlineData("OverviewPage", 8)]
    [InlineData("SymptomsView", 2)]
    public void EveryListOfRowsKeepsTheFocus(string view, int count)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var lists = View(view).Descendants().Where(e => e.Name.LocalName == nameof(ItemList) && RowOf((string?)e.Attribute("ItemsSource")) is { } row
            && (row.IsSubclassOf(typeof(InspectorItem)) || row == typeof(RecommendationLine) || row == typeof(AgainstLine) || row == typeof(SymptomStepRow))).ToList();
        Assert.Equal(count, lists.Count);
        var kept = string.Concat(File.ReadLines(Path.Combine(RepoPaths.App, "Views", view + ".xaml.cs")).Where(l => l.Contains("RowFocus.Keep(", StringComparison.Ordinal)));
        Assert.All(lists, l => Assert.Matches($@"\b{(string?)l.Attribute(x + "Name") ?? "a name"}\b", kept));
        Assert.Equal("symptom:Services", RowFocus.KeyOf(new SymptomStepRow(Wpf.Ui.Controls.SymbolRegular.Apps24, "Services", null, null!)));
    }

    /// <summary>
    /// The card takes the focus once for the change that made it. After a change that failed it was asked for twice, and again
    /// after every later change.
    /// </summary>
    [Fact]
    public void TheCardIsShownOncePerChange() => SingleThread.Run(async () =>
    {
        using var window = await WithRestartTweaksAsync();
        var (vm, services, shown) = (window.Vm, window.App.Pc.Services, 0);
        vm.OverviewWanted += (_, place) => shown += place == OverviewPlace.Result ? 1 : 0;
        services.Start["Example"] = ServiceStart.Manual;
        services.FailOnWrite.Add("Example");
        await ApplyAsync(window, new TweakDefinition
        {
            Id = "test.fails", Docs = "test.fails", Category = "Test", Hidden = true, Risk = Risk.Safe,
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] }, Actions = [new ServiceAction { Name = "Example", StartType = ServiceStart.Disabled }],
        });
        Assert.Equal((Loc.Instance["Done_TitleNone"], 1), (vm.ResultCard!.Title, shown));

        await ApplyAsync(window, Known(Mouse));
        Assert.Equal(("Done: 1 change applied", 2), (vm.ResultCard!.Title, shown));

        // The card is still open after a change made on another page, and its bar was closed at once.
        var closed = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(vm.ResultOpen) || !vm.ResultOpen || closed) return;
            closed = true;
            vm.ResultOpen = false;
        };
        await vm.Runner.ApplyAsync(Known(LongPaths));
        await window.Settled();
        Assert.Equal((true, true, 2), (closed, vm.ResultCard is not null, shown));
    });

    /// <summary>The background CPU sample comes a few seconds after a scan and builds the result rows again: the window has to know it, to put the focus back.</summary>
    [Fact]
    public void TheWindowKnowsWhenTheSampleBuildsTheRows() => SingleThread.Run(async () =>
    {
        var sample = new TaskCompletionSource<IReadOnlyList<ProcessCpu>>();
        Scan.Sample = run => run == 1 ? sample.Task : null;
        Scan.Findings = _ => [Memory];
        await Vm.ScanAsync();
        var row = Vm.OwnSteps.Single();
        var steps = new List<string>();
        Vm.Rebuilding += (_, _) => steps.Add(ReferenceEquals(row, Vm.OwnSteps.Single()) ? "before" : "too late");
        Vm.Rebuilt += (_, _) => steps.Add(ReferenceEquals(row, Vm.OwnSteps.Single()) ? "too early" : "after");
        sample.SetResult([]);
        await SingleThread.Until(() => !ReferenceEquals(row, Vm.OwnSteps.SingleOrDefault()), "the sample");
        await Task.Delay(1);
        Assert.Equal(["before", "after"], steps);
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

    /// <summary>Shown while the startup programs follow the first result, and while a part hangs: nobody knows yet that it cannot be read.</summary>
    [Theory]
    [InlineData("en", "still being read", "not readable")]
    [InlineData("de", "wird noch gelesen", "nicht lesbar")]
    public void ATileSaysWhatIsStillBeingRead(string language, string reading, string unread)
    {
        Loc.Instance.SetLanguage(language);
        var os = new BuildInfo(26300, 1000, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null);
        IEnumerable<string> Values(HardwareProfile pc) => MainViewModel.FactTiles(pc, 0).Take(3).Select(t => t.Value);
        Assert.Equal([unread, reading, unread], Values(new HardwareProfile { Os = os, Following = ScanPart.OnlyNotes }));
        Assert.Equal([reading, unread, reading], Values(new HardwareProfile { Os = os, StillReading = new HashSet<string> { ScanPart.Storage, ScanPart.EventLogs } }));
    }

    /// <summary>
    /// The tile says what the check beside it says: a PC turned off once with the power button held down is the user's own
    /// doing and passes there. From the second time on the check calls it a problem, and the tile counts it.
    /// </summary>
    [Fact]
    public void TheCrashTileAgreesWithItsCheck()
    {
        var now = DateTime.UtcNow;
        UnexpectedShutdown held = new(now.AddDays(-1), 0, true), cut = new(now.AddDays(-2), 0, false), stop = new(now.AddDays(-3), 0x133, false);
        foreach (var (events, value) in new (UnexpectedShutdown[], string)[] { ([], "0"), ([held], "0"), ([cut], "1"), ([stop], "1"), ([held, held with { Time = now.AddDays(-5) }], "2"), ([held, stop], "2") })
        {
            var profile = new HardwareProfile
            {
                Os = new BuildInfo(26300, 1000, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null), Extras = new HardwareExtras { UnexpectedShutdowns = events },
            };
            Assert.Equal(value, MainViewModel.FactTiles(profile, 0)[2].Value);
            var check = new Core.Findings.Checks.UnexpectedRestartCheck().Evaluate(profile, CatalogData.Current).Single();
            Assert.Equal(value == "0", check.Status == FindingStatus.Ok);
        }
    }

    // The bars

    /// <summary>
    /// The width is the strip's at the smallest window, where 60 of the widest bars fit. A bar is thin: its whole column
    /// counts for the pointer, and the last row ends where the bars do.
    /// </summary>
    [Theory]
    [InlineData(1, 5, 1)]
    [InlineData(60, 5, 1)]
    [InlineData(61, 5, 1)]
    [InlineData(70, 4, 1)]
    [InlineData(120, 5, 2)]
    public void TheBarsTakeAsFewRowsAsTheyCanAndThePointerFindsEach(int count, double barWidth, int rows)
    {
        const double width = 480;
        var grid = CheckStrip.BarGrid.For(count, width);
        Assert.Equal((barWidth, rows * 36 - 8), (grid.PlaceOf(0, CheckResult.Passed).Width, grid.Size.Height));
        Rect? before = null;
        for (var i = 0; i < count; i++)
        {
            var place = grid.PlaceOf(i, CheckResult.Problem);
            Assert.True(new Rect(grid.Size).Contains(place) && grid.Size.Width <= width);
            Assert.True(before is not { } b || !b.IntersectsWith(place));
            Assert.Equal((i, i, i), (grid.IndexAt(place.TopLeft), grid.IndexAt(new Point(place.Right, place.Bottom - 1)), grid.IndexAt(new Point(place.X + 1, place.Y + 1))));
            before = place;
        }
        Assert.Equal(-1, grid.IndexAt(new Point(width + 5, 5)));
        Assert.Equal(-1, grid.IndexAt(new Point(-1, 5)));
        Assert.Equal(-1, grid.IndexAt(new Point(1, rows * 36 + 1)));
        // The problems stand out by their height, with their feet on one line.
        Assert.Equal(grid.PlaceOf(0, CheckResult.Problem).Bottom, grid.PlaceOf(0, CheckResult.Unread).Bottom);
        Assert.True(grid.PlaceOf(0, CheckResult.Problem).Height > grid.PlaceOf(0, CheckResult.Note).Height);
    }
}
