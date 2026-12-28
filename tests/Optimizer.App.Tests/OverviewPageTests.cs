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
/// What the Overview shows besides its numbers (<see cref="OverviewNumbersTests"/>): the one primary action, the list
/// "To do", the filters of the checks, what the last changes came to, what is new, and where the search leads. The window's real view model on a fake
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
        Assert.Equal("Improve 3 settings", Vm.PrimaryText);
        Vm.Recommendations[0].IsSelected = false;
        Assert.Equal("Improve 2 settings", Vm.PrimaryText);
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

    /// <summary>
    /// Nothing left that Tunero can do: no big button. "Show the first step" looked like something Tunero does, and the list
    /// right under it has the same step with a button of its own.
    /// </summary>
    [Fact]
    public void WithoutSettingsThereIsNoBigButton() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [LowSpace, Memory];
        await Vm.ScanAsync();
        Assert.Null(Vm.PrimaryText);
        Assert.Equal([Memory.Id, LowSpace.Id], Vm.Steps().Select(r => r.Finding.Id));
        await Vm.TakeTodoCommand.ExecuteAsync(Vm.Todos[0]);
        Assert.Equal(Memory.Id, Assert.IsType<FindingItemViewModel>(Vm.SelectedItem).Finding.Id);
    });

    /// <summary>A PC with nothing wrong gets a short page: no button, no list, no badge.</summary>
    [Fact]
    public void WithNothingWrongThePageIsShort() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [TrimOn];
        await Vm.ScanAsync();
        Assert.Equal(("Your PC is fine. Nothing to do.", null, null), (Vm.VerdictShown, Vm.PrimaryText, Vm.OverviewBadge));
        Assert.Empty(Vm.Todos);
        Assert.Null(Vm.TodosMoreText);
        Assert.Null(Vm.ResultCard);
        Assert.Null(Vm.Since);
        Assert.Equal("1 of 1 checks are fine.", Vm.ChecksText);
    });

    /// <summary>A failed first scan offers another one; after a good scan the old results stay, and the page says so.</summary>
    [Fact]
    public void AFailedScanOffersAnother() => SingleThread.Run(async () =>
    {
        Scan.Fails = run => run is 1 or 3;
        Scan.Findings = _ => [Memory];
        // The complaints need no result: they stand there from the start.
        Assert.Equal(6, Vm.SymptomTiles.Count);
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await Vm.ScanAsync();
        Assert.Equal(("The scan could not finish.", "Scan again", null), (Vm.VerdictShown, Vm.PrimaryText, Vm.ScanFailedNote));
        // "Scanning" under the title goes with the scan.
        Assert.Equal("", Vm.HeadlineShown);
        Assert.True(changed.LastIndexOf(nameof(Vm.HeadlineShown)) > changed.LastIndexOf(nameof(Vm.Headline)));
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        Assert.Equal((2, null), (Scan.Runs, Vm.ScanFailedNote));
        var verdict = Vm.VerdictShown;
        await Vm.ScanAsync();
        Assert.Equal((verdict, Loc.Instance["Dash_VerdictFailedOld"]), (Vm.VerdictShown, Vm.ScanFailedNote));
        Assert.Single(Vm.Steps());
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
        // Only the question what the PC is for stands in front of it.
        Assert.Equal(["{Binding PrimaryText, Converter={StaticResource NullToVisibility}}", "{Binding GoalOpen, Converter={StaticResource InverseBoolToVisibility}}"],
            button.AncestorsAndSelf().Select(e => (string?)e.Attribute("Visibility")).OfType<string>());

        Scan.Fails = _ => true;
        await Vm.ScanAsync();
        Assert.Equal((false, "Scan again"), (Vm.HasResult, Vm.PrimaryText));
    });

    /// <summary>
    /// The number out of 100 is gone from the page in both views: "100 / 100" next to two things to do said the opposite of the
    /// sentence. The command line keeps it.
    /// </summary>
    [Fact]
    public void ThePageHasNoScore()
    {
        var texts = View("OverviewPage").Descendants().Attributes().Select(a => a.Value).ToList();
        Assert.DoesNotContain(texts, t => t.Contains("Readiness", StringComparison.Ordinal) || t.Contains("ScoreHint", StringComparison.Ordinal) || t.Contains("Binding Score", StringComparison.Ordinal));
        Assert.DoesNotContain(View("OverviewPage").Descendants().Attributes("FontWeight"), a => a.Value == "Light");
        foreach (var lang in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(lang);
            Assert.DoesNotContain("100", MainViewModel.VerdictText(OverviewNumbers.None), StringComparison.Ordinal);
        }
    }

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
        Assert.Equal((1, 0), (Vm.Recommendations.Count, Vm.Steps().Count));
        Assert.NotNull(Vm.Findings.Single().Fix);

        Vm.IgnoreTweakCommand.Execute(Trim);
        await _window.Settled();
        Assert.Equal(("One thing needs you. The rest is fine.", 0), (Vm.VerdictShown, Vm.Recommendations.Count));
        var row = Vm.Todos.Single();
        Assert.Equal((TodoKind.OwnStep, "What can I do?"), (row.Kind, row.ButtonText));
        Assert.Equal((null, true), (row.Result!.Fix, row.Result.NextStep is not null));
        await Vm.TakeTodoCommand.ExecuteAsync(row);
        Assert.Empty(_window.App.Dialogs.ConfirmApplyRequests);
        Assert.Same(row.Result, Vm.SelectedItem);

        await Vm.StopIgnoringCommand.ExecuteAsync(Vm.Tweaks.Single(t => t.Tweak.Id == Trim));
        Assert.NotNull(Vm.Findings.Single().Fix);
    });

    // "To do"

    /// <summary>"A drive answered too late" did not say which one, with three of them in the PC.</summary>
    [Theory]
    [InlineData(false, "WDC WD20EZAZ (E:). ")]
    [InlineData(true, "Drive errors: WDC WD20EZAZ (E:). ")]
    public void TheRowSaysWhichDriveItIsAbout(bool full, string starts) => SingleThread.Run(async () =>
    {
        Vm.FullView = full;
        Scan.Findings = _ => [Result("A.storageErrors") with { Variant = "timeouts", Subject = "WDC WD20EZAZ (E:)", Identity = "" }];
        await Vm.ScanAsync();
        TodoRow Drive() => Vm.Todos.Single(r => r.Result?.Finding.Id == "A.storageErrors");
        var row = Drive();
        Assert.Equal("A drive answered too late several times", row.Title);
        Assert.StartsWith(starts, row.Text, StringComparison.Ordinal);

        // Damage in a file system names the letter alone.
        Scan.Findings = _ => [Result("A.storageErrors") with { Variant = "fileSystem", Subject = "D:", Identity = "" }];
        await Vm.ScanAsync();
        Assert.StartsWith(full ? "Drive errors: D:" : "D: ", Drive().Text, StringComparison.Ordinal);
    });

    /// <summary>What the user does and what Tunero can improve stand in one list, the most important first; the settings are one row.</summary>
    [Fact]
    public void EverythingToDoIsOneList() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [LowSpace with { Impact = 1 }, Memory, TrimOff];
        Vm.ShowFullViewForSession(false);
        await Vm.ScanAsync();
        Assert.Equal(["A.xmp", "settings", "F17.lowDiskSpace"], Vm.Todos.Select(r => r.Result?.Finding.Id ?? "settings"));
        Assert.Equal(["What can I do?", "Look at them", "What can I do?"], Vm.Todos.Select(r => r.ButtonText));
        // In plain words, what it is and what is behind it: how long it takes and what it costs stands with the steps.
        var plain = PlainTexts.Of("A.xmp", "en")!;
        Assert.Equal((plain.Title, plain.Notice), (Vm.Todos[0].Title, Vm.Todos[0].Text));
        Assert.Equal("3 settings Tunero can improve", Vm.Todos[1].Title);
        // It names the first ones and counts the rest: together they are the lines of the list it opens.
        Assert.Equal(MainViewModel.Named([.. Vm.Recommendations.Select(l => l.Title)]), Vm.Todos[1].Text);
        Assert.All(Vm.Todos, r => Assert.Equal($"{r.ButtonText}: {r.Title}", r.ButtonLabel));
    });

    /// <summary>The full view names the check beside the plain words: the same problem has one more name there, not another one.</summary>
    [Fact]
    public void TheFullViewAddsTheNameOfTheCheck() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [Memory];
        Vm.ShowFullViewForSession(false);
        await Vm.ScanAsync();
        var plain = Vm.Todos.Single();
        Vm.ShowFullViewForSession(true);
        await _window.Settled();
        var full = Vm.Todos.Single();
        Assert.Equal(plain.Title, full.Title);
        Assert.DoesNotContain(Title(Memory), plain.Text, StringComparison.Ordinal);
        Assert.Equal($"{Title(Memory)}. {full.Result!.EffortText}", full.Text);
    });

    [Fact]
    public void ALongListStartsWithFiveRows() => SingleThread.Run(async () =>
    {
        OnlyOpen();
        Scan.Findings = _ => [.. Enumerable.Range(0, 7).Select(i => LowSpace with { InstanceKey = $"{i}", Impact = 5 - i / 2 })];
        await Vm.ScanAsync();
        Assert.Equal((5, "Show all 7", "7"), (Vm.Todos.Count, Vm.TodosMoreText, Vm.OverviewBadge));
        Assert.Equal(["0", "1", "2", "3", "4"], Vm.Todos.Select(r => r.Result!.Finding.InstanceKey));
        Vm.ToggleTodosCommand.Execute(null);
        Assert.Equal((7, "Show fewer"), (Vm.Todos.Count, Vm.TodosMoreText));
        // It stays open over a scan, and closes when there is no more to show.
        await Vm.ScanAsync();
        Assert.Equal(7, Vm.Todos.Count);
        Scan.Findings = _ => [.. Enumerable.Range(0, 5).Select(i => LowSpace with { InstanceKey = $"{i}" })];
        await Vm.ScanAsync();
        Assert.Equal((5, null), (Vm.Todos.Count, Vm.TodosMoreText));
    });

    /// <summary>The names stay on one line of the row: long ones of the simple view are fewer.</summary>
    [Fact]
    public void TheRowNamesWhatFitsOnItsLine() => SingleThread.Run(() =>
    {
        var wide = new string('x', 60);
        Assert.Equal("a", MainViewModel.Named(["a"]));
        Assert.Equal("a; b; c", MainViewModel.Named(["a", "b", "c"]));
        Assert.Equal("a; b; c and 2 more", MainViewModel.Named(["a", "b", "c", "d", "e"]));
        Assert.Equal($"{wide} and 2 more", MainViewModel.Named([wide, wide, "c"]));
        return Task.CompletedTask;
    });

    /// <summary>However much there is to do, the row that the big button is about shows without "Show all".</summary>
    [Fact]
    public void TheRowOfTheSettingsIsAlwaysAmongTheFirst() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [.. Enumerable.Range(0, 7).Select(i => LowSpace with { InstanceKey = $"{i}", Impact = 4 })];
        await Vm.ScanAsync();
        Assert.Equal(["0", "1", "2", "3", "settings"], Vm.Todos.Select(r => r.Result?.Finding.InstanceKey ?? "settings"));
        Assert.Equal("Show all 8", Vm.TodosMoreText);
        Vm.ToggleTodosCommand.Execute(null);
        Assert.Equal(TodoKind.Settings, Vm.Todos[7].Kind);
    });

    /// <summary>The row opens in its place to the check boxes, which the button at the top applies; the details mark the row they are about.</summary>
    [Fact]
    public void TheRowOfTheSettingsOpens() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Memory];
        await Vm.ScanAsync();
        var (step, settings) = (Vm.Todos.Single(r => !r.IsSettings), Vm.SettingsRow()!);
        Vm.OpenTodoCommand.Execute(settings);
        Assert.Equal((true, true, "Close the list"), (settings.IsOpen, settings.IsExpanded, settings.ButtonText));
        Assert.Null(Vm.SelectedItem);
        Vm.OpenTodoCommand.Execute(step);
        Assert.Equal((true, false, true), (step.IsOpen, step.IsExpanded, settings.IsOpen));
        Assert.Same(step.Result, Vm.SelectedItem);
        Vm.SelectedItem = null;
        Assert.False(step.IsOpen);

        // Open over a scan, with the tick that was taken away.
        Vm.Recommendations[0].IsSelected = false;
        await Vm.ScanAsync();
        Assert.Equal((true, false), (Vm.SettingsRow()!.IsOpen, Vm.Recommendations[0].IsSelected));
        Assert.Equal("Improve one setting", Vm.PrimaryText);
        await Vm.TakeTodoCommand.ExecuteAsync(Vm.SettingsRow());
        Assert.False(Vm.SettingsRow()!.IsOpen);
    });

    /// <summary>A fix that needs a decision of its own is something for the user, and says why; what solves no problem stands with the settings.</summary>
    [Fact]
    public void ARiskyFixIsAskedAboutOnItsOwn()
    {
        var tweak = TweakCatalog.Current.Visible.First(t => t is { EffectiveRisk: Risk.Expert, Fixes.Count: 0 });
        Assert.Equal(Loc.Instance["Todo_WhyRisky"], MainViewModel.WhyAlone(new RecommendedItem(tweak, null, null, 2)));
        // Every change left out of the ones applied together has a reason of its own.
        Assert.All(TweakCatalog.Current.Visible.Where(t => !t.IsBatchSafe && !t.Preview), t => Assert.NotEqual(Loc.Instance["Todo_WhyOther"], MainViewModel.WhyAlone(new RecommendedItem(t, null, null, 2))));
    }

    // The checks

    [Fact]
    public void AFilterShowsOnlyItsResults() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [LowSpace, Memory, Startup, TrimOn];
        await Vm.ScanAsync();
        Assert.Equal(["All, 4", "Problems, 2", "Worth a look, 1", "Fine, 1"], Vm.CheckFilter.All.Where(c => c.IsShown).Select(c => c.ToString()));
        Assert.Equal("1 of 4 checks are fine, 1 worth a look.", Vm.ChecksText);
        // "To do" has the problems already: what is worth a look comes first here.
        Assert.Equal((nameof(CheckResult.Note), Startup.Id), (Vm.CheckFilter.Key, Vm.Checks.Single().Finding.Id));
        Vm.CheckFilter.Key = nameof(CheckResult.Problem);
        Assert.Equal([Memory.Id, LowSpace.Id], Vm.Checks.Select(r => r.Finding.Id));
        Vm.CheckFilter.Key = nameof(CheckResult.Passed);
        Assert.Equal([TrimOn.Id], Vm.Checks.Select(r => r.Finding.Id));

        // The last problem is solved while only problems show: all of them again instead of an empty list.
        Vm.CheckFilter.Key = nameof(CheckResult.Problem);
        Scan.Findings = _ => [TrimOn];
        await Vm.ScanAsync();
        Assert.Equal(("all", TrimOn.Id), (Vm.CheckFilter.Key, Vm.Checks.Single().Finding.Id));
    });

    [Fact]
    public void OnlyTheFirstChecksShowAtFirst() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [.. Enumerable.Range(0, 7).Select(i => Startup with { InstanceKey = $"{i}", Impact = i })];
        await Vm.ScanAsync();
        Assert.Equal(["6", "5", "4", "3", "2"], Vm.Checks.Select(r => r.Finding.InstanceKey));
        Assert.Equal("Show all 7", Vm.ChecksMoreText);
        Vm.ToggleAllChecksCommand.Execute(null);
        Assert.Equal((7, "Show fewer"), (Vm.Checks.Count, Vm.ChecksMoreText));
        // Another filter starts short again.
        Vm.CheckFilter.Key = "all";
        Assert.Equal(5, Vm.Checks.Count);
    });

    /// <summary>The simple view has one line for them; its link opens the same list as in the full view and leads there.</summary>
    [Fact]
    public void TheSimpleViewOpensTheChecks() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Startup, TrimOn];
        Vm.ShowFullViewForSession(false);
        await Vm.ScanAsync();
        Assert.Equal((false, "See all checks"), (Vm.ShowsChecks, Vm.ChecksLinkText));
        Vm.ToggleChecksCommand.Execute(null);
        Assert.Equal((true, "Hide the checks"), (Vm.ShowsChecks, Vm.ChecksLinkText));
        Assert.Equal([OverviewPlace.Checks], _wanted);
        Vm.ToggleChecksCommand.Execute(null);
        Assert.False(Vm.ShowsChecks);
        Assert.Single(_wanted);
        Vm.ShowFullViewForSession(true);
        Assert.True(Vm.ShowsChecks);
    });

    // "Does something bother you?"

    /// <summary>Six complaints; the one about games is the first where the PC is for games, and is left out where it is not.</summary>
    [Theory]
    [InlineData("gaming", false, "gamesStutter", "slowPc", "slowStart", "driveFull", "loudOrHot", "crashes")]
    [InlineData("office", false, "slowPc", "slowStart", "driveFull", "loudOrHot", "crashes", "tooManyPrompts")]
    [InlineData("office", true, "slowPc", "slowStart", "driveFull", "loudOrHot", "crashes", "batteryEmptiesFast")]
    public void SixTilesForWhatBothers(string goal, bool laptop, params string[] expected)
    {
        Assert.Equal(expected, MainViewModel.SymptomsFor(goal, laptop));
        // Each is a symptom of the catalog and has words in both languages.
        Assert.All(expected, id => Assert.Contains(CatalogData.Current.Symptoms.Symptoms, s => s.Id == id));
        foreach (var lang in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(lang);
            Assert.All(expected, id => Assert.NotEqual($"SymptomTile_{id}", Loc.Instance[$"SymptomTile_{id}"]));
        }
    }

    [Fact]
    public void TheTilesFollowTheGoalAndLeadToTheirPlace() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        foreach (var (profile, first) in new[] { ("gaming", "gamesStutter"), ("office", "slowPc") })
        {
            Vm.SelectedProfile = Vm.ProfileOptions.Single(p => p.Id == profile);
            await _window.Settled();
            Assert.Equal((6, first), (Vm.SymptomTiles.Count, Vm.SymptomTiles[0].Id));
        }
        Assert.All(Vm.SymptomTiles, t => Assert.NotEqual(default, t.Symbol));
        Vm.CurrentPage = Page.Overview;
        Vm.OpenSymptomsCommand.Execute(Vm.SymptomTiles[0].Id);
        Assert.Equal(Place.Fix, PlaceRegistry.At(Vm.CurrentPage).Place.Id);
    });

    // What the last changes came to

    [Fact]
    public void ABatchLeavesACardWithWhatCameOfIt() => SingleThread.Run(async () =>
    {
        Scan.Findings = run => run == 1 ? [TrimOff, LowSpace] : [TrimOn, LowSpace];
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Overview;
        _window.Said.Clear();
        await Vm.TakePrimaryCommand.ExecuteAsync(null);
        await _window.Settled();

        var card = Vm.ResultCard!;
        Assert.Equal("Done: 3 changes applied", card.Title);
        Assert.Equal($"Solved: {Title(TrimOff)}", card.Lines[0].Text);
        // What is left stands in the sentence above, and nowhere twice.
        Assert.Equal("One thing needs you. The rest is fine.", Vm.Verdict);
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
    /// its line, what failed stands last, and the restart is offered here instead of in a notice above.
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
        // In words: the bare code of Windows stands in the confirmation, under "Technical details".
        var failed = Assert.Single(card.Lines, l => l.BrushKey == StatusIcons.BrushKey("Problem")).Text;
        Assert.StartsWith("This did not work: ", failed, StringComparison.Ordinal);
        Assert.DoesNotContain("0x", failed, StringComparison.Ordinal);
        Assert.NotEqual(restart, card.Lines[^1]);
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
        // Called what the rows of the view call them.
        Assert.Equal([.. Vm.ResultCard.Lines.Select(l => l.Text).Order()], new[] { GameMode, Mouse }.Select(id => ChangeRunner.TitleOf(TweakCatalog.Current.Get(id)!, "en")).Order());
        Vm.ShowFullViewForSession(false);
        Assert.Equal([.. Vm.ResultCard.Lines.Select(l => l.Text).Order()], new[] { GameMode, Mouse }.Select(id => PlainTexts.Of(id, "en")!.Title).Order());
        Vm.ShowFullViewForSession(true);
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

        await Vm.ScanAsync();
        Assert.Equal($"Solved: {Title(TrimOff)}", Vm.ResultCard!.Lines[0].Text);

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
        Assert.DoesNotContain(Vm.Todos, r => r.Result?.Finding.Id == hidden.Id);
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
        // One line, which opens the others.
        Assert.Equal((news.Summary["en"], false), (Vm.News.Text, Vm.NewsOpen));
        Vm.ToggleNewsCommand.Execute(null);
        Assert.True(Vm.NewsOpen);
        // Not two notes about the same update.
        Assert.DoesNotContain(Vm.Banners, b => b.Text == Loc.Instance["Moved_Text"]);

        Vm.DismissNewsCommand.Execute(null);
        Assert.Null(Vm.News);
        Assert.Equal((news.Version, true), (_window.Settings.NewsSeenFor, _window.Settings.MovedPagesSeen));
        await Vm.ScanAsync();
        Assert.Null(Vm.News);

        // Settings, About brings them back, open.
        Assert.Equal((true, false), (Vm.HasNews, Vm.NewsOpen));
        Vm.CurrentPage = Page.Settings;
        Vm.ShowNewsCommand.Execute(null);
        Assert.True(Vm is { News: not null, NewsOpen: true });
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
            _wanted.Clear();
            Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tool, "Overview", "Advisor_Title", "", "", 1, null), ""));
            Assert.Equal(Page.Overview, Vm.CurrentPage);
            Assert.Equal([OverviewPlace.Todo], _wanted);
        }
    });

    [Fact]
    public void ABarOpensItsCheck() => SingleThread.Run(async () =>
    {
        Scan.Findings = _ => [Memory, TrimOn];
        await Vm.ScanAsync();
        Vm.OpenCheckCommand.Execute(Vm.CheckBars[0]);
        // The row of the list, so the open details mark it.
        Assert.Same(Vm.Steps().Single(), Vm.SelectedItem);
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
        var row = Vm.Steps().Single();
        Assert.Contains(row.Summary.TrimEnd('.'), row.SpokenText, StringComparison.Ordinal);
        Assert.Contains(row.EffortText!.TrimEnd('.'), row.SpokenText, StringComparison.Ordinal);
        // The button on a BIOS setting shows its steps; it was read out as the restart, which only the details have.
        Assert.Equal((Loc.Instance["Todo_ShowHow"], $"{Loc.Instance["Todo_ShowHow"]}: {row.Title}"), (row.RowActionText, row.RowActionLabel));
        Assert.All(Vm.Recommendations, l => Assert.Contains(l.Reason.TrimEnd('.'), l.SpokenText, StringComparison.Ordinal));
        // The full view names the problem the change fixes; the simple one says it in plain words.
        Assert.Contains($"Fixes: {Title(TrimOff)}.", Vm.Recommendations.Single(l => l.Tweak!.Id == Trim).SpokenText, StringComparison.Ordinal);
        var tweak = Vm.Tweaks.First(t => t.Tweak.Id == GameMode);
        Assert.Contains(tweak.Summary.TrimEnd('.'), tweak.SpokenText, StringComparison.Ordinal);
        // A rebuilt line is found again by its key, so the focus stays on it.
        Assert.Equal($"plan:{Trim}", RowFocus.KeyOf(Vm.Recommendations.Single(l => l.Tweak!.Id == Trim)));
        Assert.Equal("todo:settings", RowFocus.KeyOf(Vm.SettingsRow()!));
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
    [InlineData("OverviewPage", 3)]
    [InlineData("SymptomsPage", 6)]
    public void EveryListOfRowsKeepsTheFocus(string view, int count)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var lists = View(view).Descendants().Where(e => e.Name.LocalName == nameof(ItemList) && RowOf((string?)e.Attribute("ItemsSource")) is { } row
            && (row.IsSubclassOf(typeof(InspectorItem)) || row == typeof(RecommendationLine) || row == typeof(TodoRow) || row == typeof(SymptomStepRow) || row == typeof(SymptomResultRow) || row == typeof(SymptomChangeRow))).ToList();
        Assert.Equal(count, lists.Count);
        var kept = string.Concat(File.ReadLines(Path.Combine(RepoPaths.App, "Views", view + ".xaml.cs")).Where(l => l.Contains("RowFocus.Keep(", StringComparison.Ordinal)));
        Assert.All(lists, l => Assert.Matches($@"\b{(string?)l.Attribute(x + "Name") ?? "a name"}\b", kept));
        Assert.Equal("symptom:closeApps", RowFocus.KeyOf(new SymptomStepRow("closeApps", Wpf.Ui.Controls.SymbolRegular.Apps24, "Close programs", null)));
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
        var row = Vm.Steps().Single();
        var steps = new List<string>();
        Vm.Rebuilding += (_, _) => steps.Add(ReferenceEquals(row, Vm.Steps().Single()) ? "before" : "too late");
        Vm.Rebuilt += (_, _) => steps.Add(ReferenceEquals(row, Vm.Steps().Single()) ? "too early" : "after");
        sample.SetResult([]);
        await SingleThread.Until(() => !ReferenceEquals(row, Vm.Steps().SingleOrDefault()), "the sample");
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
        // No "in the last 30 days" under a number that nobody knows.
        Assert.All(unread.Take(3), t => Assert.Equal((null, null), (t.Share, t.Note)));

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
        Assert.StartsWith("Free on C: ", read[0].ToString(), StringComparison.Ordinal);
        Assert.Equal("Free on C: not readable", unread[0].ToString());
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
