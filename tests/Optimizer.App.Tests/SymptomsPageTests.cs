using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>"What do you notice?": the tiles, and what a symptom's list shows on a PC with canned results. Nothing on this PC is read or changed.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SymptomsPageTests : IDisposable
{
    /// <summary>Two settings of "Too many prompts" with a box, and one of "The picture flickers" that asks for a look first.</summary>
    private const string Suggestions = "privacy.suggestionsOff", FinishSetup = "focus.finishSetupOff", Overlays = "gpu.mpoOff";

    private readonly WindowFixture _window = new(Suggestions, FinishSetup, Overlays);
    private readonly string _language = Loc.Instance.Language;

    private MainViewModel Vm => _window.Vm;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private static Finding Result(string id, FindingStatus status) => new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Impact = 2 };

    private async Task Scan(params Finding[] results)
    {
        _window.Scan.Findings = _ => results;
        await Vm.ScanCommand.ExecuteAsync(null);
    }

    private SymptomGuide Guide => Vm.Symptoms.Guide!;

    /// <summary>As a click on its tile.</summary>
    private void Choose(string id)
    {
        Vm.CurrentPage = Page.Symptoms;
        Vm.Symptoms.OpenCommand.Execute(id);
    }

    private IEnumerable<string> TileIds => Vm.Symptoms.Groups.SelectMany(g => g.Tiles).Select(t => t.Id);

    /// <summary>Everything the open list has to do, in its order.</summary>
    private static IEnumerable<SymptomStepRow> StepsOf(SymptomGuide guide) => Parts(guide).SelectMany(p => p.Steps);
    private static IEnumerable<SymptomPartView> Parts(SymptomGuide guide) => new[] { guide.First, guide.Change, guide.Measure, guide.Later }.OfType<SymptomPartView>();

    private SymptomChangeRow Row(string tweak) => Guide.Change!.Changes.Single(c => c.Tweak.Id == tweak);

    [Fact]
    public void ASymptomShowsThisPcsResultsFirst() => SingleThread.Run(async () =>
    {
        await Scan(Result("F14.overlays", FindingStatus.Info), Result("F13.lowRam", FindingStatus.Problem), Result("F23.throttling", FindingStatus.Ok),
            Result("F20.vrr", FindingStatus.Unknown), Result("F25.wifiBand", FindingStatus.Problem));
        Assert.True(Vm.Symptoms.ShowsTiles);

        Choose("gamesStutter");
        // Problems before notes; the Wi-Fi has nothing to do with it.
        Assert.Equal(["F13.lowRam", "F14.overlays"], Guide.Results.Select(r => r.Row.Finding.Id));
        Assert.Null(Guide.ResultsText);
        Assert.Equal(Loc.Instance["Symptom_HonestFound"], Guide.CauseText);
        Assert.Equal(Loc.Instance.Format("Symptom_Passed", 1), Guide.PassedText);
        Assert.NotNull(Guide.UnreadText);
        // The same rows as in the lists of the Overview, so opening one marks it in both places.
        Assert.All(Guide.Results, r => Assert.Contains(r.Row, Vm.Findings));
        Assert.Contains(Guide.Measure!.Steps, s => s.Title == Loc.Instance["Bench_Title"]);

        // A new scan brings new results and keeps the list open.
        await Scan(Result("F13.lowRam", FindingStatus.Ok));
        Assert.Equal("gamesStutter", Guide.Id);
        Assert.Empty(Guide.Results);
        Assert.Equal((Loc.Instance["Symptom_NoResults"], Loc.Instance["Symptom_Honest"]), (Guide.ResultsText, Guide.CauseText));

        Vm.Symptoms.BackCommand.Execute(null);
        Assert.True(Vm.Symptoms.ShowsTiles);
    });

    /// <summary>
    /// "More tweaks: Performance" led a player to an empty group: in a gaming profile those stand under "Can help in games". The
    /// row opens the set for games, and Game Mode, which keeps driver installs away from a running game, is offered by itself.
    /// </summary>
    [Fact]
    public void GamesThatStutterLeadToTheSettingsForGames() => SingleThread.Run(async () =>
    {
        _window.Scan.Detect = _ => [new TweakStatus(TweakCatalog.Current.Get("gpu.gameMode")!, TweakState.NotApplied, 1, [], null, false, [], false)];
        await Scan(Result("F13.lowRam", FindingStatus.Ok));
        foreach (var symptom in new[] { "gamesStutter", "lowFrameRate", "inputDelay" })
        {
            Choose(symptom);
            var row = Guide.Change!.Steps.Single(s => s.Id == TweakSet.Games);
            Assert.Equal(Loc.Instance.Format("Symptom_FitSet", TweakSet.Find(TweakSet.Games)!.TitleIn(Loc.Instance.Language)), row.Title);
        }
        Choose("gamesStutter");
        Assert.Contains(Guide.Change!.Changes, c => c.Tweak.Id == "gpu.gameMode");
        Guide.Change.Steps.Single(s => s.Id == TweakSet.Games).Open!.Execute(null);
        Assert.Equal(Page.Tweaks, Vm.CurrentPage);
    });

    /// <summary>The tile of a symptom says that the last scan found something for it, so the list is worth opening.</summary>
    [Fact]
    public void ATileSaysWhatTheScanFoundForIt() => SingleThread.Run(async () =>
    {
        await Scan(Result("F25.wifiBand", FindingStatus.Problem), Result("F13.lowRam", FindingStatus.Ok));
        SymptomTile Tile(string id) => Vm.Symptoms.Groups.SelectMany(g => g.Tiles).Single(t => t.Id == id);
        Assert.Equal(Loc.Instance["Symptom_TileFound"], Tile("highPing").Fact);
        Assert.Null(Tile("slowPc").Fact);

        // A note is in the list, but it does not call for opening it: with those, half of the tiles had something.
        await Scan(Result("F14.overlays", FindingStatus.Info));
        Assert.Null(Tile("gamesStutter").Fact);
        Choose("gamesStutter");
        Assert.Single(Guide.Results);
    });

    /// <summary>
    /// One check lists every device that does not work. A sound card without a driver explains the silence, not the printer or
    /// the internet, and a chip on the mainboard that nobody misses explains neither.
    /// </summary>
    [Fact]
    public void ADeviceThatDoesNotWorkIsFoundOnlyWhereItCounts() => SingleThread.Run(async () =>
    {
        async Task<List<string>> With(DeviceUse use)
        {
            _window.Scan.Hardware = p => p with { Extras = (p.Extras ?? new HardwareExtras()) with { ProblemDevices = [new ProblemDevice(@"PCI\VEN_1", "Device", use, 28, null)] } };
            await Scan(Result("A.problemDevices", FindingStatus.Problem));
            return Vm.Symptoms.Groups.SelectMany(g => g.Tiles).Where(t => t.Fact is not null).Select(t => t.Id).Order().ToList();
        }
        Assert.Equal(["noSound", "sinceChange"], await With(DeviceUse.Sound));
        Assert.Equal(["noInternet", "sinceChange"], await With(DeviceUse.Network));
        Assert.Equal(["bluetooth", "sinceChange"], await With(DeviceUse.Bluetooth));
        Assert.Equal(["sinceChange"], await With(DeviceUse.Other));
        // Its check was read and found nothing for this symptom.
        Choose("noInternet");
        Assert.Empty(Guide.Results);
        Assert.Equal(Loc.Instance["Symptom_NoResults"], Guide.ResultsText);
    });

    /// <summary>
    /// Every symptom, in both views, languages and kinds of PC: something to do first, no empty part, no gap in the numbers,
    /// texts for every row, and a name for every button that says what it opens.
    /// </summary>
    [Theory]
    [InlineData("en", false, false)]
    [InlineData("de", true, true)]
    [InlineData("en", true, true)]
    [InlineData("de", false, false)]
    public void EverySymptomHasItsList(string language, bool full, bool laptop) => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage(language);
        Vm.FullView = full;
        if (laptop) _window.Scan.Hardware = p => p with { System = new SystemInfo("LENOVO", "82L5", [10], true, true, false) };
        await Scan();
        Assert.Equal(CatalogData.Current.Symptoms.For(laptop).Select(s => s.Id).Order(), TileIds.Order());
        foreach (var id in TileIds.ToList())
        {
            Choose(id);
            Assert.NotNull(Guide.First);
            Assert.Equal(Enumerable.Range(1, Parts(Guide).Count()), Parts(Guide).Select(p => p.Number));
            Assert.All(Parts(Guide), p => Assert.True(p.Steps.Count + p.Changes.Count > 0, $"{id}: {p.Title}"));
            Assert.All(StepsOf(Guide), s =>
            {
                Assert.False(string.IsNullOrWhiteSpace(s.Title), $"{id}: {s.Id}");
                // A key that is missing in the texts is shown as it is.
                Assert.DoesNotContain("_", s.Title + s.Detail + s.ButtonText, StringComparison.Ordinal);
                Assert.Equal(s.Open is null, s.ButtonText is null);
            });
            var named = StepsOf(Guide).Where(s => s.Open is not null).Select(s => s.ButtonName).ToList();
            Assert.Equal(named.Distinct(), named);
        }
    });

    /// <summary>What does not apply to this PC is not listed, and a part that has nothing left is left out with its number.</summary>
    [Fact]
    public void AStepThatDoesNotApplyIsNotListed() => SingleThread.Run(async () =>
    {
        // None of the settings of "Too many messages" exists here except one that is on already.
        _window.Scan.Detect = _ => [new TweakStatus(TweakCatalog.Current.Get(Suggestions)!, TweakState.Applied, 0, [], null, false, [], false)];
        await Scan();
        Choose("slowStart");
        Assert.Null(Guide.Change);
        Assert.Equal([1], Parts(Guide).Select(p => p.Number));
        Choose("tooManyPrompts");
        // The link to more settings stays: it leads to a list that says what is on.
        Assert.Empty(Guide.Change!.Changes);
        Assert.Single(Guide.Change.Steps);
    });

    /// <summary>The simple view names a result and a setting in everyday words, the full one as its page does.</summary>
    [Fact]
    public void TheWordsFollowTheView() => SingleThread.Run(async () =>
    {
        Vm.FullView = false;
        await Scan(Result("F13.lowRam", FindingStatus.Problem));
        Choose("slowPc");
        var lang = Loc.Instance.Language;
        Assert.Equal((PlainTexts.Of("F13.lowRam", lang)!.Title, PlainTexts.Of("F13.lowRam", lang)!.Notice), (Guide.Results[0].Title, Guide.Results[0].Text));
        Vm.FullView = true;
        Assert.Equal((Guide.Results[0].Row.Title, Guide.Results[0].Row.Summary), (Guide.Results[0].Title, Guide.Results[0].Text));
        Choose("tooManyPrompts");
        Assert.Equal(Vm.Runner.Title(TweakCatalog.Current.Get(Suggestions)!), Row(Suggestions).Title);
        Vm.FullView = false;
        Assert.Equal(PlainTexts.Of(Suggestions, lang)!.Title, Row(Suggestions).Title);
    });

    /// <summary>
    /// The ticked settings go through one confirmation. The rows then say what became of them where they stand, and lead back:
    /// one alone, or all that were changed for this problem.
    /// </summary>
    [Fact]
    public void WhatWasChangedShowsInItsPlace() => SingleThread.Run(async () =>
    {
        await Scan();
        Choose("tooManyPrompts");
        var before = Guide.Change!.Changes.Select(c => c.Tweak.Id).ToList();
        foreach (var row in Guide.Change.Changes) row.IsTicked = row.Tweak.Id is Suggestions or FinishSetup;
        Assert.Equal(Loc.Instance.Format("Symptom_ApplyMany", 2), Vm.Symptoms.ApplyText);
        await Vm.Symptoms.ApplyCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Single(_window.App.Dialogs.ConfirmApplyRequests);
        // In the same places, with what became of them.
        Assert.Equal(before, Guide.Change!.Changes.Select(c => c.Tweak.Id));
        Assert.All([Row(Suggestions), Row(FinishSetup)], r => Assert.True(r is { IsMade: true, CanTick: false, IsTicked: false } && !string.IsNullOrEmpty(r.Outcome)));
        Assert.Equal(Loc.Instance.Format("Symptom_MadeMany", 2), Vm.Symptoms.MadeText);

        await Vm.Symptoms.UndoCommand.ExecuteAsync(Row(Suggestions));
        await _window.Settled();
        // Undone, it waits as before, without a tick of its own.
        Assert.True(Row(Suggestions) is { IsMade: false, CanTick: true, IsTicked: false });
        Assert.Equal(Loc.Instance["Symptom_MadeOne"], Vm.Symptoms.MadeText);
        await Vm.Symptoms.UndoAllCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Null(Vm.Symptoms.MadeText);
        Assert.False(Row(FinishSetup).IsMade);
    });

    /// <summary>A setting with a question of its own is not in the common confirmation: its row leads to the details, where it is changed.</summary>
    [Fact]
    public void ASettingThatAsksFirstOpensItsDetails() => SingleThread.Run(async () =>
    {
        await Scan();
        Choose("pictureFlickers");
        Assert.True(Row(Overlays) is { NeedsALook: true, CanTick: false, IsTicked: false });
        Assert.False(Vm.Symptoms.OffersApply);
        // Nothing there has a box to tick.
        Assert.Equal(Loc.Instance["Symptom_ChangeHintNoBox"], Vm.Symptoms.Guide!.Change!.Hint);
        Vm.Symptoms.ShowDetailsCommand.Execute(Row(Overlays));
        Assert.Equal(Overlays, Assert.IsType<TweakItemViewModel>(Vm.SelectedItem).Tweak.Id);
        // Its details stay open after a scan, and what is changed there shows in the list.
        await Scan();
        Assert.Equal(Overlays, Assert.IsType<TweakItemViewModel>(Vm.SelectedItem).Tweak.Id);
        await Vm.Runner.ApplyAsync(TweakCatalog.Current.Get(Overlays)!);
        await _window.Settled();
        Assert.True(Row(Overlays).IsMade);
        Assert.Equal(Loc.Instance["Symptom_OnRestart"], Row(Overlays).Outcome);
    });

    /// <summary>What the user ticked is still ticked after a scan that ran by itself, and nothing ticked leaves nothing to press.</summary>
    [Fact]
    public void TheTicksStayAfterAScan() => SingleThread.Run(async () =>
    {
        await Scan();
        Choose("tooManyPrompts");
        var chosen = !Row(FinishSetup).IsTicked;
        Row(FinishSetup).IsTicked = chosen;
        await Scan();
        Assert.Equal(chosen, Row(FinishSetup).IsTicked);
        foreach (var row in Guide.Change!.Changes) row.IsTicked = false;
        Assert.False(Vm.Symptoms.ApplyCommand.CanExecute(null));
        Assert.True(Vm.Symptoms.NeedsATick);
        // Another symptom starts with its own ticks.
        Choose("slowPc");
        Choose("tooManyPrompts");
        Assert.Equal(!chosen, Row(FinishSetup).IsTicked);
    });

    /// <summary>A repair that only starts something again runs from the list; the row says that it ran, until another symptom is opened.</summary>
    [Fact]
    public void ARepairRunsFromTheList() => SingleThread.Run(async () =>
    {
        await Scan();
        Choose("printer");
        SymptomStepRow Repair() => Guide.First!.Steps.Single(s => s.Id == "Quick_PrintRestart");
        Assert.False(Repair().IsDone);
        Assert.Equal(Loc.Instance["Quick_PrintRestartEffect"], Repair().Detail);
        // Answered with no: nothing ran, and the row says nothing else.
        _window.App.Dialogs.Answer = false;
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Repair().Open!).ExecuteAsync(null);
        var asks = _window.App.Dialogs.Asked.Count > 0;
        Assert.Equal(!asks, Repair().IsDone);
        _window.App.Dialogs.Answer = true;
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Repair().Open!).ExecuteAsync(null);
        Assert.True(Repair().IsDone);
        Assert.Equal(Page.Symptoms, Vm.CurrentPage);
        Assert.Equal(Loc.Instance["Symptom_RepairDone"], Repair().Detail);
    });

    /// <summary>From a tile the way back is the tiles; from anywhere else it is where the link was.</summary>
    [Fact]
    public void TheWayBackLeadsToWhereTheListWasOpened() => SingleThread.Run(async () =>
    {
        await Scan();
        Vm.CurrentPage = Page.Symptoms;
        Choose("slowPc");
        Vm.GoBackCommand.Execute(null);
        Assert.Equal((Page.Symptoms, true), (Vm.CurrentPage, Vm.Symptoms.ShowsTiles));
        Vm.CurrentPage = Page.Tools;
        Vm.OpenSymptomsCommand.Execute("slowPc");
        Assert.Equal((Page.Symptoms, "slowPc"), (Vm.CurrentPage, Guide.Id));
        Vm.GoBackCommand.Execute(null);
        Assert.Equal(Page.Tools, Vm.CurrentPage);
        // The button of the page leads to all problems in both cases.
        Vm.OpenSymptomsCommand.Execute("slowPc");
        Vm.Symptoms.BackCommand.Execute(null);
        Assert.Equal((Page.Symptoms, true), (Vm.CurrentPage, Vm.Symptoms.ShowsTiles));
    });

    /// <summary>A link names a group of problems, one of them, or neither.</summary>
    [Fact]
    public void ALinkOpensAGroup() => SingleThread.Run(async () =>
    {
        await Scan();
        var groups = new List<string>();
        Vm.Symptoms.GroupWanted += (_, id) => groups.Add(id);
        Vm.OpenSymptomsCommand.Execute("internet");
        Assert.Equal((Page.Symptoms, true), (Vm.CurrentPage, Vm.Symptoms.ShowsTiles));
        Vm.OpenSymptomsCommand.Execute("crashes");
        // A group and a problem have the same id: the group is what a link to "crashes" names only when no problem does.
        Assert.Equal("crashes", Guide.Id);
        Vm.OpenSymptomsCommand.Execute(null);
        Assert.True(Vm.Symptoms.ShowsTiles);
        Assert.Equal(["internet"], groups);
    });

    /// <summary>
    /// "What limits my game" leads to a check only while that check has something to do: one that passed would answer
    /// "Backup worked much more than usual" with "no program kept the processor busy".
    /// </summary>
    [Fact]
    public void ThePlayCheckLeadsOnlyToOpenChecks() => SingleThread.Run(async () =>
    {
        Vm.Performance.PlayCheck.ShowDemo();
        string[] Offered() => [.. Vm.Performance.PlayCheck.Rows.Select(r => r.Check).OfType<string>()];
        Assert.Empty(Offered());
        await Scan(Result("A.videoMemory", FindingStatus.Info) with { Variant = "memory" }, Result("F11.backgroundCpu", FindingStatus.Ok));
        Assert.Equal(["A.videoMemory"], Offered());
        await Scan(Result("A.videoMemory", FindingStatus.Unknown), Result("F11.backgroundCpu", FindingStatus.Problem));
        Assert.Equal(["F11.backgroundCpu"], Offered());
        await Vm.IgnoreCommand.ExecuteAsync(Vm.Findings.Single(f => f.Finding.Id == "F11.backgroundCpu"));
        Assert.Empty(Offered());
    });

    /// <summary>
    /// A check can find more than one kind of thing. "Games stutter" led with the folder OBS records to, which costs the
    /// recording frames and no game, and a driver fault that crashes games is no reason for a stutter.
    /// </summary>
    [Fact]
    public void ASymptomShowsOnlyResultsThatFitIt() => SingleThread.Run(async () =>
    {
        await Scan(Result("F12.gamesOnHdd", FindingStatus.Info) with { Variant = "recordings", Effects = [Effect.None] },
            Result("A.knownFaults", FindingStatus.Problem) with { Effects = [Effect.Stability] });
        Choose("gamesStutter");
        Assert.Empty(Guide.Results);
        Choose("crashes");
        Assert.Equal("A.knownFaults", Assert.Single(Guide.Results).Row.Finding.Id);

        await Scan(Result("F12.gamesOnHdd", FindingStatus.Problem) with { Effects = [Effect.Stutter] }, Result("A.knownFaults", FindingStatus.Problem) with { Effects = [Effect.Fps, Effect.Lows] });
        Choose("gamesStutter");
        Assert.Equal(["F12.gamesOnHdd", "A.knownFaults"], Guide.Results.Select(r => r.Row.Finding.Id));
        Choose("crashes");
        Assert.Empty(Guide.Results);
    });

    /// <summary>
    /// The card also shows results the profile leaves out, and no plan has marked their fix as ignored: a change the user
    /// leaves turned back is not offered there either.
    /// </summary>
    [Theory]
    [InlineData("gaming")]
    [InlineData("quiet")]
    public void AChangeThatIsLeftIsNotOfferedAgain(string profile) => SingleThread.Run(async () =>
    {
        const string Trim = "storage.trimOn";
        _window.Settings.Profile = profile;
        var left = false;
        _window.Scan.Detect = _ => [new TweakStatus(TweakCatalog.Current.Get(Trim)!, left ? TweakState.RevertedByWindows : TweakState.NotApplied, 2, [], null, true, [], HasBackup: left) { LeftAsIs = left }];
        await Scan(Result("F18.trim", FindingStatus.Problem));
        Assert.Equal(profile, _window.Settings.Profile);
        Choose("slowPc");
        Assert.Equal(Trim, Assert.Single(Guide.Results).Row.Fix?.Id);
        left = true;
        await Scan(Result("F18.trim", FindingStatus.Problem));
        Assert.Null(Assert.Single(Guide.Results).Row.Fix);
    });

    /// <summary>A check that could not be read found nothing because it saw nothing: the sentence says so, and so does the one that is read aloud.</summary>
    [Fact]
    public void UnreadChecksFoundNotNothing() => SingleThread.Run(async () =>
    {
        await Scan(Result("F20.vrr", FindingStatus.Unknown), Result("F23.throttling", FindingStatus.Ok));
        Choose("gamesStutter");
        Assert.Equal(Loc.Instance["Symptom_NoResultsRead"], Guide.ResultsText);
        Assert.Equal($"{Guide.Title}. {Guide.ResultsText} {Guide.UnreadText}", _window.Said[^1]);
        await Scan(Result("F20.vrr", FindingStatus.Unknown));
        Assert.Equal(Loc.Instance["Symptom_NoneRead"], Guide.ResultsText);
        // Everything was read: as before.
        await Scan(Result("F23.throttling", FindingStatus.Ok));
        Assert.Equal((Loc.Instance["Symptom_NoResults"], null), (Guide.ResultsText, Guide.UnreadText));
    });

    /// <summary>What has not answered yet has found nothing so far: it is named apart from what could not be read.</summary>
    [Fact]
    public void ChecksStillBeingReadAreNamedApart() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        var reading = Result("F20.vrr", FindingStatus.Unknown) with { StillReading = true };
        await Scan(reading, Result("F13.lowRam", FindingStatus.Unknown), Result("F23.throttling", FindingStatus.Ok));
        Choose("gamesStutter");
        Assert.Equal(Loc.Instance["Symptom_NoResultsYet"], Guide.ResultsText);
        var lines = Guide.UnreadText!.Split('\n');
        Assert.Equal(["Still being read: ", "Could not be checked: "], lines.Select(l => l[..(l.IndexOf(':', StringComparison.Ordinal) + 2)]));
        await Scan(reading);
        Assert.Equal(Loc.Instance["Symptom_NoneYet"], Guide.ResultsText);
    });

    /// <summary>
    /// The card counts as the Overview does: a note with nothing to do is a passed check (a laptop's graphics card with fewer
    /// lanes by design was "one result that has to do with it", with the mark of a passed one), and a check that is not for
    /// this hardware checked nothing.
    /// </summary>
    [Fact]
    public void ASymptomCountsAsTheOverviewDoes() => SingleThread.Run(async () =>
    {
        await Scan(Result("A.pcieLink", FindingStatus.Info) with { Variant = "designLimited" });
        Choose("lowFrameRate");
        Assert.Empty(Guide.Results);
        Assert.Equal((Loc.Instance["Symptom_NoResults"], Loc.Instance.Format("Symptom_Passed", 1)), (Guide.ResultsText, Guide.PassedText));
        Assert.Single(Vm.Numbers.Passed);

        await Scan(Result("A.pcieLink", FindingStatus.Unsupported));
        Assert.Equal((null, null), (Guide.ResultsText, Guide.PassedText));
    });

    [Fact]
    public void ADesktopIsNotAskedAboutItsBattery() => SingleThread.Run(async () =>
    {
        await Scan();
        Assert.DoesNotContain("batteryEmptiesFast", TileIds);
        _window.Scan.Hardware = p => p with { System = new SystemInfo("LENOVO", "82L5", [10], true, true, false) };
        await Scan();
        Assert.Contains("batteryEmptiesFast", TileIds);
    });

    /// <summary>"The drive is full" named hibernation off as a way out on a laptop, where the switch is greyed out.</summary>
    [Fact]
    public void AStepIsNoSettingThatIsBlockedHere() => SingleThread.Run(async () =>
    {
        var t = TweakCatalog.Current.Get("power.hibernateOff")!;
        async Task<bool> Offers(params Block[] blocks)
        {
            _window.Scan.Detect = _ => [new TweakStatus(t, TweakState.NotApplied, 0, [], null, false, blocks, false)];
            await Scan();
            Choose("driveFull");
            return Guide.Change?.Changes.Any(c => c.Tweak == t) == true;
        }
        Assert.True(await Offers());
        // Missing administrator rights are no reason to hide it: the page offers to get them.
        Assert.True(await Offers(new Block("block.notElevated")));
        Assert.False(await Offers(new Block("block.laptopHibernate"), new Block("block.notElevated")));
    });

    /// <summary>Every step opens its page, on the tab that has it, and a card comes into view: the page alone left the reader at its top.</summary>
    [Fact]
    public void EveryStepOpensItsPlace() => SingleThread.Run(async () =>
    {
        _window.Scan.Hardware = p => p with { System = new SystemInfo("LENOVO", "82L5", [10], true, true, false) };
        await Scan();
        var opened = 0;
        var wanted = new List<SearchResult?>();
        Vm.PlaceWanted += (_, place) => wanted.Add(place);
        foreach (var symptom in CatalogData.Current.Symptoms.For(laptop: true))
        {
            Choose(symptom.Id);
            // A repair that comes first runs from the list and opens nothing.
            var steps = symptom.Steps.Where(s => s.Kind is SymptomStepKind.Test or SymptomStepKind.Tool or SymptomStepKind.Page
                && !(s.In == SymptomPart.First && ToolsViewModel.IsRepair(s.Id))).ToList();
            foreach (var step in steps)
            {
                var (page, title) = step.Kind == SymptomStepKind.Page
                    ? (PageRegistry.Named(step.Id)!, PlaceRegistry.NameOf(PlaceRegistry.At(PageRegistry.Named(step.Id)!.Id)))
                    : (PageRegistry.Named(SearchIndex.PageEntries.Single(e => e.TitleKey == step.Id).Page)!, Loc.Instance[step.Id]);
                Vm.CurrentPage = Page.Overview;
                wanted.Clear();
                var row = StepsOf(Guide).Single(s => s.Id == step.Id);
                Assert.Equal(ToolsViewModel.IsRepair(step.Id) ? RepairText.Title(step.Id, Vm.FullView) : title, row.Title);
                row.Open!.Execute(null);
                Assert.Equal(page.Id, Vm.CurrentPage);
                if (step.Kind != SymptomStepKind.Page && page.Tabs is { } tabs && tabs.TabOf(step.Id) is { } tab) Assert.Equal(tab, tabs.Get(Vm));
                Assert.Equal(step.Kind == SymptomStepKind.Page ? [] : [(step.Id, title)], wanted.Select(w => (w!.ItemId!, w.Title)));
                opened++;
            }
        }
        Assert.True(opened > 10);
    });

    [Fact]
    public void TheSearchOpensASymptom() => SingleThread.Run(async () =>
    {
        await Scan(Result("F25.wifiBand", FindingStatus.Problem));
        Vm.CurrentPage = Page.Tools;
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Symptom, "Symptoms", "highPing", "", "", 1, null), ""));
        Assert.Equal((Page.Symptoms, "highPing"), (Vm.CurrentPage, Guide.Id));
        Assert.Equal("F25.wifiBand", Guide.Results.Single().Row.Finding.Id);
        // A symptom of a laptop's battery on a desktop says so instead of opening nothing.
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Symptom, "Symptoms", "batteryEmptiesFast", "", "", 1, null), ""));
        Assert.Equal(Loc.Instance["Symptom_LaptopOnly"], Vm.ResultText);
    });

    /// <summary>What people type leads to the symptom, in both languages.</summary>
    [Theory]
    [InlineData("en", "stutter", "gamesStutter")]
    [InlineData("en", "high ping", "highPing")]
    [InlineData("en", "blue screen", "crashes")]
    [InlineData("de", "ruckeln", "gamesStutter")]
    [InlineData("de", "pc laut", "loudOrHot")]
    [InlineData("de", "bluescreen", "crashes")]
    [InlineData("de", "akku schnell leer", "batteryEmptiesFast")]
    public void TheSearchFindsASymptomByItsWords(string language, string query, string id)
    {
        Loc.Instance.SetLanguage(language);
        var results = new SearchIndex(Optimizer.Core.Tweaks.TweakCatalog.Load(), CatalogData.Current).Search(query, 10);
        Assert.Contains(results, r => r.Kind == SearchKind.Symptom && r.ItemId == id && r.Snippet.Length > 0);
    }
}
