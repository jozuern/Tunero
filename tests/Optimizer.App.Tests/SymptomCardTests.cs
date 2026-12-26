using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>"Is something bothering you?": what the Overview shows for a symptom on a PC with canned results. Nothing on this PC is read.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SymptomCardTests : IDisposable
{
    private readonly WindowFixture _window = new();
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

    private void Choose(string id) => Vm.SelectedSymptom = Vm.SymptomChoices.Single(c => c.Id == id);

    [Fact]
    public void ASymptomShowsThisPcsResultsFirst() => SingleThread.Run(async () =>
    {
        await Scan(Result("F14.overlays", FindingStatus.Info), Result("F13.lowRam", FindingStatus.Problem), Result("F23.throttling", FindingStatus.Ok),
            Result("F20.vrr", FindingStatus.Unknown), Result("F25.wifiBand", FindingStatus.Problem));
        Assert.Equal("", Vm.SelectedSymptom!.Id);
        Assert.Null(Vm.Symptom);

        Choose("gamesStutter");
        var card = Vm.Symptom!;
        // Problems before notes; the Wi-Fi has nothing to do with it.
        Assert.Equal(["F13.lowRam", "F14.overlays"], card.Results.Select(r => r.Finding.Id));
        Assert.Equal(Loc.Instance.Format("Symptom_Results", 2), card.ResultsText);
        Assert.Equal(Loc.Instance.Format("Symptom_Passed", 1), card.PassedText);
        Assert.NotNull(card.UnreadText);
        // The same rows as in the lists of the page, so opening one marks it in both places.
        Assert.All(card.Results, r => Assert.Contains(r, Vm.Findings));
        Assert.Contains(card.Steps, s => s.Title == Loc.Instance["Bench_Title"]);

        // A new scan brings new results and keeps the choice.
        await Scan(Result("F13.lowRam", FindingStatus.Ok));
        Assert.Equal("gamesStutter", Vm.SelectedSymptom!.Id);
        Assert.Empty(Vm.Symptom!.Results);
        Assert.Equal(Loc.Instance["Symptom_NoResults"], Vm.Symptom.ResultsText);

        Choose("");
        Assert.Null(Vm.Symptom);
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
        Assert.Empty(Vm.Symptom!.Results);
        Choose("crashes");
        Assert.Equal("A.knownFaults", Assert.Single(Vm.Symptom!.Results).Finding.Id);

        await Scan(Result("F12.gamesOnHdd", FindingStatus.Problem) with { Effects = [Effect.Stutter] }, Result("A.knownFaults", FindingStatus.Problem) with { Effects = [Effect.Fps, Effect.Lows] });
        Choose("gamesStutter");
        Assert.Equal(["F12.gamesOnHdd", "A.knownFaults"], Vm.Symptom!.Results.Select(r => r.Finding.Id));
        Choose("crashes");
        Assert.Empty(Vm.Symptom!.Results);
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
        Assert.Equal(Trim, Assert.Single(Vm.Symptom!.Results).Fix?.Id);
        left = true;
        await Scan(Result("F18.trim", FindingStatus.Problem));
        Assert.Null(Assert.Single(Vm.Symptom!.Results).Fix);
    });

    /// <summary>A check that could not be read found nothing because it saw nothing: the sentence says so, and so does the one that is read aloud.</summary>
    [Fact]
    public void UnreadChecksFoundNotNothing() => SingleThread.Run(async () =>
    {
        await Scan(Result("F20.vrr", FindingStatus.Unknown), Result("F23.throttling", FindingStatus.Ok));
        Choose("gamesStutter");
        Assert.Equal(Loc.Instance["Symptom_NoResultsRead"], Vm.Symptom!.ResultsText);
        Assert.Equal($"{Vm.Symptom.ResultsText}. {Vm.Symptom.UnreadText}", _window.Said[^1]);
        await Scan(Result("F20.vrr", FindingStatus.Unknown));
        Assert.Equal(Loc.Instance["Symptom_NoneRead"], Vm.Symptom!.ResultsText);
        // Everything was read: as before.
        await Scan(Result("F23.throttling", FindingStatus.Ok));
        Assert.Equal((Loc.Instance["Symptom_NoResults"], null), (Vm.Symptom!.ResultsText, Vm.Symptom.UnreadText));
    });

    /// <summary>What has not answered yet has found nothing so far: it is named apart from what could not be read.</summary>
    [Fact]
    public void ChecksStillBeingReadAreNamedApart() => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage("en");
        var reading = Result("F20.vrr", FindingStatus.Unknown) with { StillReading = true };
        await Scan(reading, Result("F13.lowRam", FindingStatus.Unknown), Result("F23.throttling", FindingStatus.Ok));
        Choose("gamesStutter");
        Assert.Equal(Loc.Instance["Symptom_NoResultsYet"], Vm.Symptom!.ResultsText);
        var lines = Vm.Symptom.UnreadText!.Split('\n');
        Assert.Equal(["Still being read: ", "Could not be checked: "], lines.Select(l => l[..(l.IndexOf(':', StringComparison.Ordinal) + 2)]));
        await Scan(reading);
        Assert.Equal(Loc.Instance["Symptom_NoneYet"], Vm.Symptom!.ResultsText);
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
        Assert.Empty(Vm.Symptom!.Results);
        Assert.Equal((Loc.Instance["Symptom_NoResults"], Loc.Instance.Format("Symptom_Passed", 1)), (Vm.Symptom.ResultsText, Vm.Symptom.PassedText));
        Assert.Single(Vm.Numbers.Passed);

        await Scan(Result("A.pcieLink", FindingStatus.Unsupported));
        Assert.Equal((null, null), (Vm.Symptom!.ResultsText, Vm.Symptom.PassedText));
    });

    [Fact]
    public void ADesktopIsNotAskedAboutItsBattery() => SingleThread.Run(async () =>
    {
        await Scan();
        Assert.DoesNotContain(Vm.SymptomChoices, c => c.Id == "batteryEmptiesFast");
        _window.Scan.Hardware = p => p with { System = new SystemInfo("LENOVO", "82L5", [10], true, true, false) };
        await Scan();
        Assert.Contains(Vm.SymptomChoices, c => c.Id == "batteryEmptiesFast");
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
            return Vm.Symptom!.Steps.Any(s => s.Title == Vm.Runner.Title(t));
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
            var steps = symptom.Steps.Where(s => s.Kind is SymptomStepKind.Test or SymptomStepKind.Tool or SymptomStepKind.Page).ToList();
            foreach (var step in steps)
            {
                var (page, title) = step.Kind == SymptomStepKind.Page
                    ? (PageRegistry.Named(step.Id)!, PlaceRegistry.NameOf(PlaceRegistry.At(PageRegistry.Named(step.Id)!.Id)))
                    : (PageRegistry.Named(SearchIndex.PageEntries.Single(e => e.TitleKey == step.Id).Page)!, Loc.Instance[step.Id]);
                Vm.CurrentPage = Page.Overview;
                wanted.Clear();
                Vm.Symptom!.Steps.First(s => s.Title == title).Open.Execute(null);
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
        var asked = 0;
        Vm.SymptomWanted += (_, _) => asked++;
        Vm.CurrentPage = Page.Tools;
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Symptom, "Overview", "highPing", "", "", 1, null), ""));
        Assert.Equal((Page.Overview, "highPing", 1), (Vm.CurrentPage, Vm.SelectedSymptom!.Id, asked));
        Assert.Equal("F25.wifiBand", Vm.Symptom!.Results.Single().Finding.Id);
        // A symptom of a laptop's battery on a desktop says so instead of opening nothing.
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Symptom, "Overview", "batteryEmptiesFast", "", "", 1, null), ""));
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
