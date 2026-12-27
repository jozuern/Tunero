using System.Reflection;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;

namespace Optimizer.App.Tests;

/// <summary>
/// The first minute on the Overview, through the window's real view model on a fake PC: what the first scan reads, the offer
/// to install and its two answers, and a part of the PC that does not answer. No window opens, nothing is installed.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class FirstStartTests : IDisposable
{
    private const string Downloads = @"C:\Users\Test\Downloads", Exe = Downloads + @"\Tunero.exe", Installed = @"C:\Program Files\Tunero\Tunero.exe";

    private readonly string _language = Loc.Instance.Language;
    private readonly List<string> _startMenu = [];
    private int _installs, _publisherReads, _signatureReads;
    private bool _trusted = true, _portable;
    private WindowFixture _window;

    public FirstStartTests()
    {
        Loc.Instance.SetLanguage("en");
        _window = Window();
    }

    /// <summary>The published exe, started elevated from Downloads for the first time.</summary>
    private WindowFixture Window()
    {
        var window = new WindowFixture(system => system with
        {
            Install = new InstallFacts(Exe, isPublishedExe: true, elevated: true, () => null, null),
            Setup = new SetupChecks(Installed, _ => false, () => null, _ =>
            {
                Interlocked.Increment(ref _signatureReads);
                return _trusted;
            }, _ => { })
            {
                Portable = _ => _portable,
                Publisher = _ =>
                {
                    Interlocked.Increment(ref _publisherReads);
                    return _trusted ? "Test Publisher" : null;
                },
            },
            InstallSteps = _ => new InstallService.Steps(() =>
            {
                _installs++;
                return new InstallResult(null, InstallStep.Copy, "disk full");
            }, _ => { }, exe => _startMenu.Add(exe)),
        });
        (window.Settings.IntroSeen, window.Settings.StartMenuAsked, window.Vm.CheckForUpdates) = (false, true, true);
        return window;
    }

    private MainViewModel Vm => _window.Vm;

    private static string T(string key) => Loc.Instance[key];

    public void Dispose()
    {
        ChangeGate.Instance.Busy = false;
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    [Fact]
    public void TheResultComesFirstAndTheOfferIsACardWithIt() => SingleThread.Run(async () =>
    {
        _window.Scan.Findings = _ => [SamplePc.Turbo];
        await Vm.ScanAsync();
        // The note for a first start would show for a moment and give way to the card.
        Assert.DoesNotContain(Vm.Banners, b => b.Text.Contains(T("Intro_Text"), StringComparison.Ordinal));
        await Vm.OfferSetupAsync(plainStart: true);
        Assert.Equal((true, false, true), (Vm.InstallOffered, Vm.SetupShown, Vm.CanInstall));
        Assert.Equal(T("Dash_NeedYouOne"), Vm.VerdictShown);
        // How the app works stands over the verdict, the check for updates on the card below it.
        Assert.Equal((T("Intro_Text"), T("Setup_UpdateCheck")), (Vm.IntroLine, Vm.UpdateCheckNote));
        Assert.DoesNotContain(Vm.Banners, b => b.Text.Contains(T("Intro_Text"), StringComparison.Ordinal));
        Vm.CheckForUpdates = false;
        Assert.Equal((T("Intro_Text"), null), (Vm.IntroLine, Vm.UpdateCheckNote));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UseWithoutInstallingDoesWhatTheBoxSays(bool startMenu) => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        await Vm.OfferSetupAsync(plainStart: true);
        Vm.SetupStartMenu = startMenu;
        await Vm.SetupRunHereCommand.ExecuteAsync(null);
        Assert.Equal(startMenu ? [Exe] : [], _startMenu);
        Assert.Equal((0, false, true), (_installs, Vm.InstallOffered, _window.Settings.SetupDeclined));
        // The card said it: no note after it.
        Assert.Equal((null, null, null), (Vm.IntroNote, Vm.IntroLine, Vm.UpdateCheckNote));
        Assert.Empty(Vm.Banners);
        await Vm.OfferSetupAsync(plainStart: true);
        Assert.False(Vm.InstallOffered);
    });

    /// <summary>The scan of the start still runs, or a change: the card stays and says why nothing happened.</summary>
    [Fact]
    public void InstallDuringAChangeLeavesTheCard() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        await Vm.OfferSetupAsync(plainStart: true);
        ChangeGate.Instance.Busy = true;
        await Vm.SetupInstallCommand.ExecuteAsync(null);
        Assert.Equal((0, true, T("Setup_Busy")), (_installs, Vm.InstallOffered, Vm.SetupNote));

        // It is over: the card no longer asks to wait.
        ChangeGate.Instance.Busy = false;
        Assert.Null(Vm.SetupNote);
        await Vm.SetupInstallCommand.ExecuteAsync(null);
        Assert.Equal((1, true, null), (_installs, Vm.InstallOffered, Vm.SetupNote));
        Assert.Contains("disk full", Vm.ResultText, StringComparison.Ordinal);
    });

    /// <summary>An entry for the copy on the stick would lead nowhere on the next day.</summary>
    [Fact]
    public void ACopyOnAStickStaysThereAndGetsNoEntry() => SingleThread.Run(async () =>
    {
        _portable = true;
        await Vm.ScanAsync();
        await Vm.OfferSetupAsync(plainStart: true);
        Assert.Equal(Loc.Instance.Format("Setup_CardTextStick", Downloads), Vm.InstallCardText);
        Assert.Equal(Loc.Instance.Format("Setup_ProgramFilesHintStick", Downloads), Vm.SetupProgramFilesHint);
        Assert.Equal(T("Setup_StartMenuStick"), Vm.SetupStartMenuText);
        await Vm.SetupRunHereCommand.ExecuteAsync(null);
        Assert.Empty(_startMenu);
    });

    /// <summary>No card for an unsigned copy: the note tells how the app works, and names the check at start only while it is on.</summary>
    [Fact]
    public void WithoutAnOfferTheNoteTellsHowTheAppWorks() => SingleThread.Run(async () =>
    {
        _trusted = false;
        await Vm.ScanAsync();
        await Vm.OfferSetupAsync(plainStart: true);
        Assert.False(Vm.InstallOffered);
        Assert.Contains(Vm.Banners, b => b.Text == T("Intro_Text") + " " + T("Setup_UpdateCheck"));
        Vm.CheckForUpdates = false;
        var note = Assert.Single(Vm.Banners, b => b.Text == T("Intro_Text"));
        note.Action!.Execute(null);
        Assert.Empty(Vm.Banners);
    });

    /// <summary>
    /// The signature covers the whole exe, about 75 MB. The card is part of the Overview at every start, and its line had the
    /// exe read each time: only a start that offers the install needs it, and Settings when it is opened.
    /// </summary>
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void AStartWithoutTheOfferDoesNotReadTheExe(bool declined, bool scan, bool plain) => SingleThread.Run(async () =>
    {
        // The second row is the first start: the offer comes, and both are read once.
        _window.Settings.SetupDeclined = declined;
        if (scan) await Vm.ScanAsync();
        _ = Vm.FreeText;
        await Vm.OfferSetupAsync(plainStart: plain);
        Vm.CurrentPage = Page.Overview;
        Vm.CurrentPage = Page.Tweaks;
        _ = Vm.FreeText;
        await Task.Delay(50);
        Assert.Equal(plain, Vm.InstallOffered);
        Assert.Equal(plain ? (1, 1) : (0, 0), (_publisherReads, _signatureReads));

        // Settings names the publisher and offers the install: what is not known yet is read now, once.
        Vm.CurrentPage = Page.Settings;
        await SingleThread.Until(() => Vm.CanInstall && Vm.FreeText != T("Setup_Free"), "what Settings shows");
        Vm.CurrentPage = Page.Overview;
        Vm.CurrentPage = Page.Settings;
        await Task.Delay(50);
        Assert.Equal((1, 1), (_publisherReads, _signatureReads));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyASignedCopyNamesItsPublisher(bool signed) => SingleThread.Run(async () =>
    {
        _trusted = signed;
        var asked = 0;
        Vm.PropertyChanged += (_, e) => asked += e.PropertyName == nameof(MainViewModel.FreeText) ? 1 : 0;
        Assert.StartsWith(T("Setup_Free"), Vm.FreeText, StringComparison.Ordinal);
        Vm.CurrentPage = Page.Settings;
        if (signed)
        {
            await SingleThread.Until(() => asked > 0, "the publisher");
            Assert.Equal(T("Setup_Free") + " Publisher according to the signature: Test Publisher.", Vm.FreeText);
        }
        else
        {
            await Task.Delay(50);
            Assert.Equal(T("Setup_Free"), Vm.FreeText);
        }
    });

    [Fact]
    public void TheFirstScanSaysWhatItReads() => SingleThread.Run(async () =>
    {
        var gate = _window.Scan.Hold(1);
        Assert.False(Vm.ShowsScanProgress);
        var scan = Vm.ScanAsync();
        Assert.True(Vm.ShowsScanProgress);
        await SingleThread.Until(() => Vm.ScanStatus == "Reading: processor and memory", "what the scan reads");
        gate.SetResult();
        await scan;
        Assert.False(Vm.ShowsScanProgress);
    });

    /// <summary>"Scan again" and F5 are off while a scan runs: a second one would only read the same again.</summary>
    [Fact]
    public void NothingStartsASecondScanWhileOneRuns() => SingleThread.Run(async () =>
    {
        var gate = _window.Scan.Hold(1);
        var scan = Vm.ScanAsync();
        await _window.Scan.Started(1);
        Assert.False(Vm.ScanCommand.CanExecute(null));
        Vm.RefreshCommand.Execute(null);
        gate.SetResult();
        await scan;
        Assert.Equal(1, _window.Scan.Runs);

        Assert.True(Vm.ScanCommand.CanExecute(null));
        Vm.RefreshCommand.Execute(null);
        await Vm.ScanInProgress;
        Assert.Equal(2, _window.Scan.Runs);
    });

    /// <summary>After a first scan that failed the verdict card's button is the scan, so the page's header has none.</summary>
    [Fact]
    public void ScanAgainStandsOnce() => SingleThread.Run(async () =>
    {
        _window.Scan.Fails = run => run == 1;
        await Vm.ScanAsync();
        Assert.Equal((true, T("Scan_Again")), (Vm.PrimaryScans, Vm.PrimaryText));
        await Vm.ScanAsync();
        Assert.False(Vm.PrimaryScans);
    });

    /// <summary>One stuck drive: the other results are there, its own says that it is being read, and joins with a word when it is.</summary>
    [Fact]
    public void APartThatHangsIsNamedAndItsResultJoins() => SingleThread.Run(async () =>
    {
        var answer = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        var parts = new HashSet<string> { ScanPart.Storage };
        _window.Scan.Hardware = p => p with { StillReading = parts, ProbeErrors = new Dictionary<string, string> { [ScanPart.Storage] = "still being read" } };
        _window.Scan.Evaluate = p => [SamplePc.Turbo, p.StillReading.Count > 0 ? Finding.NotRead("F18.trim") with { StillReading = true } : SamplePc.Turbo with { Id = "F18.trim" }];
        _window.Scan.Late = _ => answer.Task;
        await Vm.ScanAsync();
        Assert.Equal(Loc.Instance.Format("Scan_StillReadingParts", "drives"), Vm.StillReadingText);
        Assert.Equal(T("Dash_NeedYouSoFarOne"), Vm.VerdictShown);
        var row = Vm.Findings.Single(f => f.Finding.Id == "F18.trim");
        Assert.Equal((T("Scan_StillReading"), T("Scan_StillReadingDetails")), (row.StatusText, row.Summary));
        // The clock, as at the top of the page: a question mark means that nothing comes any more.
        Assert.Equal(Wpf.Ui.Controls.SymbolRegular.Clock20, row.StatusSymbol);
        Assert.Contains(T("Scan_StillReadingDetails"), await row.MarkdownAsync(), StringComparison.Ordinal);

        _window.Said.Clear();
        answer.SetResult(new LateHardware(_window.Vm.Profile! with { StillReading = new HashSet<string>(), ProbeErrors = new Dictionary<string, string>() }, parts, null));
        await SingleThread.Until(() => Vm.StillReadingText is null, "the drives");
        Assert.Equal([Loc.Instance.Format("Scan_LateAnnounce", "drives", Vm.Verdict)], _window.Said);
        Assert.NotEqual(T("Scan_StillReading"), Vm.Findings.Single(f => f.Finding.Id == "F18.trim").StatusText);
    });

    /// <summary>The drives answer behind an open confirmation that is then cancelled: no scan follows, and they are shown all the same.</summary>
    [Fact]
    public void APartThatAnswersDuringAChangeIsShownWhenItEnds() => SingleThread.Run(async () =>
    {
        var answer = new TaskCompletionSource<LateHardware>(TaskCreationOptions.RunContinuationsAsynchronously);
        var parts = new HashSet<string> { ScanPart.Storage };
        _window.Scan.Hardware = p => p with { StillReading = parts, ProbeErrors = new Dictionary<string, string> { [ScanPart.Storage] = "still being read" } };
        _window.Scan.Evaluate = p => [p.StillReading.Count > 0 ? Finding.NotRead("F18.trim") with { StillReading = true } : SamplePc.Turbo with { Id = "F18.trim" }];
        _window.Scan.Late = _ => answer.Task;
        await Vm.ScanAsync();
        ChangeGate.Instance.Busy = true;
        answer.SetResult(new LateHardware(Vm.Profile! with { StillReading = new HashSet<string>(), ProbeErrors = new Dictionary<string, string>() }, parts, null));
        await SingleThread.Until(() => Vm.Profile!.StillReading.Count == 0, "the drives");
        ChangeGate.Instance.Busy = false;
        await SingleThread.Until(() => Vm.Findings.Single(f => f.Finding.Id == "F18.trim").Finding.IsProblem, "the row");
        Assert.Null(Vm.StillReadingText);
        Assert.Equal(T("Dash_NeedYouOne"), Vm.Verdict);
    });

    /// <summary>Every group has its words in both languages (a missing one would show its key), and every part a group.</summary>
    [Fact]
    public void EveryPartOfTheScanHasItsWords()
    {
        foreach (var language in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(language);
            Assert.All(Enum.GetNames<ScanGroup>(), g => Assert.NotEqual($"Part_{g}", Loc.Instance[$"Part_{g}"]));
        }
        string[] windows = [ScanPart.Elevation, ScanPart.Managed, ScanPart.System, ScanPart.Virtualization, ScanPart.EventLogs, ScanPart.Devices, ScanPart.Usb];
        var parts = typeof(ScanPart).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);
        Assert.Equal(windows.Order(StringComparer.Ordinal), parts.Where(p => ScanPart.GroupOf(p) == ScanGroup.Windows).Order(StringComparer.Ordinal));
    }
}

/// <summary>
/// "What is this PC for?": the one question of a first start, while the scan runs. An update keeps the goal it finds and asks
/// nothing; "Change" opens the same question with a way back.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class GoalQuestionTests : IDisposable
{
    private readonly string _language = Loc.Instance.Language;
    private readonly List<OverviewPlace> _wanted = [];
    private WindowFixture? _open;

    public GoalQuestionTests() => Loc.Instance.SetLanguage("en");

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _open?.Dispose();
    }

    private WindowFixture Start(AppSettings settings)
    {
        _open = new WindowFixture(system => system, settings);
        _open.Vm.OverviewWanted += (_, place) => _wanted.Add(place);
        return _open;
    }

    private static (string? Chosen, string? Suggested) Marked(MainViewModel vm) => (vm.ChosenGoal?.Profile.Id, vm.Goals.SingleOrDefault(g => g.Fact is not null)?.Profile.Id);

    /// <summary>The question is there at once, the scan answers what fits meanwhile, and one click goes on.</summary>
    [Fact]
    public void AFirstStartAsksWhatThePcIsFor() => SingleThread.Run(async () =>
    {
        var window = Start(AppSettings.ForNewFile());
        var vm = window.Vm;
        window.Scan.BaseFacts = SamplePc.Laptop();
        var gate = window.Scan.Hold(1);
        Assert.Equal((true, true, false), (vm.GoalOpen, vm.GoalFirst, vm.GoalChanges));
        // Nothing is known yet: no answer is marked, and there is nothing to go on with.
        Assert.Equal((null, null), Marked(vm));
        Assert.False(vm.ConfirmGoalCommand.CanExecute(null));
        var before = vm.Goals.Select(g => g.Profile.Id).ToList();
        Assert.DoesNotContain("laptopGaming", before);

        var scan = vm.ScanAsync();
        await window.Scan.Started(1);
        Assert.Equal("Meanwhile Tunero is looking at this PC.", vm.GoalScanText);
        gate.SetResult();
        await scan;
        Assert.Equal(("laptopGaming", "laptopGaming"), Marked(vm));
        Assert.Equal("Tunero has looked at this PC. The result comes next.", vm.GoalScanText);
        // The answers that were there stay where they were.
        Assert.Equal(before, vm.Goals.Select(g => g.Profile.Id).Take(before.Count));
        Assert.DoesNotContain(vm.Banners, b => b.Text.StartsWith("The profile was set", StringComparison.Ordinal));

        vm.ChosenGoal = vm.Goals.Single(g => g.Profile.Id == "office");
        vm.ConfirmGoalCommand.Execute(null);
        Assert.Equal((false, "office", true, true), (vm.GoalOpen, window.Settings.Profile, window.Settings.GoalAsked, window.Settings.IntroSeen));
        Assert.Equal("Suggestions for: Office", vm.UsedForText);
        Assert.Equal([OverviewPlace.Top], _wanted);
        // How the app works stood under the question: no note after it.
        Assert.Empty(vm.Banners);
    });

    /// <summary>An answer before the scan is through counts, and the scan does not put its own suggestion in its place.</summary>
    [Fact]
    public void AnAnswerDuringTheScanStays() => SingleThread.Run(async () =>
    {
        var window = Start(AppSettings.ForNewFile());
        var gate = window.Scan.Hold(1);
        var scan = window.Vm.ScanAsync();
        await window.Scan.Started(1);
        window.Vm.ChosenGoal = window.Vm.Goals.Single(g => g.Profile.Id == "quiet");
        window.Vm.ConfirmGoalCommand.Execute(null);
        gate.SetResult();
        await scan;
        Assert.Equal(("quiet", "Suggestions for: Quiet and cool", false), (window.Settings.Profile, window.Vm.UsedForText, window.Vm.GoalOpen));
    });

    /// <summary>Marked by the user before the suggestion was known: the suggestion says so on its tile and changes nothing.</summary>
    [Fact]
    public void TheSuggestionDoesNotMoveTheUsersMark() => SingleThread.Run(async () =>
    {
        var window = Start(AppSettings.ForNewFile());
        window.Vm.ChosenGoal = window.Vm.Goals.Single(g => g.Profile.Id == "quiet");
        await window.Vm.ScanAsync();
        Assert.Equal(("quiet", "gaming"), Marked(window.Vm));
        Assert.True(window.Vm.GoalOpen);
    });

    /// <summary>A settings file from before the question, with or without a profile in it.</summary>
    [Theory]
    [InlineData("office")]
    [InlineData(null)]
    public void AnUpdateAsksNothing(string? profile) => SingleThread.Run(async () =>
    {
        var window = Start(new AppSettings { Profile = profile, IntroSeen = true, MovedPagesSeen = true });
        Assert.False(window.Vm.GoalOpen);
        await window.Vm.ScanAsync();
        Assert.False(window.Vm.GoalOpen);
        Assert.Equal(profile ?? "gaming", window.Settings.Profile);
    });

    [Fact]
    public void ChangeAsksAgainAndCanBeCancelled() => SingleThread.Run(async () =>
    {
        var window = Start(new AppSettings { Profile = "gaming", LastSeenWindowsVersion = "26300.1000", IntroSeen = true, MovedPagesSeen = true });
        var vm = window.Vm;
        await vm.ScanAsync();
        vm.ChangeGoalCommand.Execute(null);
        Assert.Equal((true, false, true), (vm.GoalOpen, vm.GoalFirst, vm.GoalChanges));
        Assert.Equal(("gaming", "gaming"), Marked(vm));
        vm.ChosenGoal = vm.Goals.Single(g => g.Profile.Id == "office");
        vm.CancelGoalCommand.Execute(null);
        Assert.Equal((false, "gaming"), (vm.GoalOpen, window.Settings.Profile));

        vm.ChangeGoalCommand.Execute(null);
        Assert.Equal("gaming", vm.ChosenGoal?.Profile.Id);
        vm.ChosenGoal = vm.Goals.Single(g => g.Profile.Id == "office");
        vm.ConfirmGoalCommand.Execute(null);
        Assert.Equal(("office", "office"), (window.Settings.Profile, vm.SelectedProfile?.Id));
        Assert.Equal([OverviewPlace.Profile, OverviewPlace.Top, OverviewPlace.Profile, OverviewPlace.Top], _wanted);
    });

    /// <summary>Two questions at once: the one about the Start menu came over the first one.</summary>
    [Fact]
    public void TheStartMenuIsAskedAboutAfterwards() => SingleThread.Run(async () =>
    {
        var window = Start(AppSettings.ForNewFile());
        await window.Vm.ScanAsync();
        var offer = window.Vm.OfferSetupAsync(plainStart: true);
        await Task.Delay(50);
        Assert.False(offer.IsCompleted);
        window.Vm.ConfirmGoalCommand.Execute(null);
        await offer;
    });

    /// <summary>Every profile has its answer in everyday words, in both languages.</summary>
    [Fact]
    public void EveryProfileIsAnAnswer()
    {
        var strings = new System.Resources.ResourceManager("Optimizer.App.Resources.Strings", typeof(Loc).Assembly);
        foreach (var culture in new[] { System.Globalization.CultureInfo.InvariantCulture, System.Globalization.CultureInfo.GetCultureInfo("de") })
            Assert.All(Optimizer.Core.Catalog.CatalogData.Current.Profiles.Profiles,
                p => Assert.False(string.IsNullOrWhiteSpace(strings.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString($"Goal_{p.Id}")), $"{p.Id} ({culture.Name})"));
    }
}
