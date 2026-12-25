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
    private int _installs;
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
            Setup = new SetupChecks(Installed, _ => false, () => null, _ => _trusted, _ => { }) { Portable = _ => _portable, Publisher = _ => _trusted ? "Test Publisher" : null },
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
        Assert.Equal(T("Dash_VerdictOneSelf"), Vm.VerdictShown);
        Assert.Equal(T("Intro_Text") + " " + T("Setup_UpdateCheck"), Vm.IntroNote);
        Assert.DoesNotContain(Vm.Banners, b => b.Text.Contains(T("Intro_Text"), StringComparison.Ordinal));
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
        Assert.Null(Vm.IntroNote);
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

        ChangeGate.Instance.Busy = false;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyASignedCopyNamesItsPublisher(bool signed) => SingleThread.Run(async () =>
    {
        _trusted = signed;
        var asked = 0;
        Vm.PropertyChanged += (_, e) => asked += e.PropertyName == nameof(MainViewModel.FreeText) ? 1 : 0;
        Assert.StartsWith(T("Setup_Free"), Vm.FreeText, StringComparison.Ordinal);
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
        Assert.Equal(T("Dash_VerdictOneSelf"), Vm.VerdictShown);
        var row = Vm.Findings.Single(f => f.Finding.Id == "F18.trim");
        Assert.Equal((T("Scan_StillReading"), T("Scan_StillReadingDetails")), (row.StatusText, row.Summary));
        Assert.Contains(T("Scan_StillReadingDetails"), await row.MarkdownAsync(), StringComparison.Ordinal);

        _window.Said.Clear();
        answer.SetResult(new LateHardware(_window.Vm.Profile! with { StillReading = new HashSet<string>(), ProbeErrors = new Dictionary<string, string>() }, parts, null));
        await SingleThread.Until(() => Vm.StillReadingText is null, "the drives");
        Assert.Equal([Loc.Instance.Format("Scan_LateAnnounce", "drives", Vm.Verdict)], _window.Said);
        Assert.NotEqual(T("Scan_StillReading"), Vm.Findings.Single(f => f.Finding.Id == "F18.trim").StatusText);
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
