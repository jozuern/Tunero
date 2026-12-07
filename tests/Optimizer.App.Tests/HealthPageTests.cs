using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>
/// The Health page's drive cards, game list and benchmark runs, with a fake capture: nothing starts PresentMon and no
/// process is read.
/// </summary>
// With the tests that switch the app's language: one test here does too.
[Collection(nameof(ChangeGateCollection))]
public sealed class HealthPageTests
{
    private readonly FakePageHost _host = new();

    private HealthViewModel Page()
    {
        var page = new HealthViewModel(_host, new FakeDialogs(), null, new FakeToolRunner());
        page.CaptureRun = (_, _, _) => Task.FromResult<FrameStats?>(new FrameStats(6000, 60, 100, 70, 14, "Hardware: Independent Flip"));
        return page;
    }

    private static DiskHealth Disk(int? temperature = null) =>
        new("Samsung SSD 990 PRO 2TB", DiskMedia.Ssd, DiskBus.Nvme, DiskHealthStatus.Healthy, temperature, null, null, null, null, null);

    private static ElevationInfo Elevation(bool elevated) => new(elevated, "PC\\Anna", null, "PC\\Anna", null, false);

    /// <summary>
    /// A drive that reports no reliability counters (a USB stick, a virtual disk) in an elevated scan says so; only a scan
    /// without administrator rights points to them. A drive with counters lists them.
    /// </summary>
    [Fact]
    public void ADriveWithoutCountersBlamesRightsOnlyWithoutThem()
    {
        var page = Page();
        _host.Profile = _host.Profile! with { Elevation = Elevation(true), Extras = new HardwareExtras { DiskHealth = [Disk(), Disk(41)] } };
        page.BuildDisks();
        Assert.Equal(Loc.Instance["Health_NoCounters"], page.Disks[0].Details);
        Assert.Contains("41 °C", page.Disks[1].Details);

        _host.Profile = _host.Profile with { Elevation = Elevation(false) };
        page.BuildDisks();
        Assert.Equal(Loc.Instance["Health_CountersNeedAdmin"], page.Disks[0].Details);
    }

    /// <summary>
    /// Runs belong to one game: picking another one starts over at "capture A", so A and B never mix two games. The
    /// moment the list is filled again (no game picked) clears nothing, and the same game picked again keeps its runs.
    /// </summary>
    [Fact]
    public async Task PickingAnotherGameStartsTheRunsOver()
    {
        var page = Page();
        page.SelectedProcess = "a.exe";
        for (var i = 0; i < 3; i++) await page.CaptureBeforeCommand.ExecuteAsync(null);
        await page.CaptureAfterCommand.ExecuteAsync(null);
        Assert.Equal(4, page.Runs.Count);
        Assert.Equal(4, page.BenchmarkStepNumber);

        page.SelectedProcess = null;
        page.SelectedProcess = "A.EXE";
        Assert.Equal(4, page.Runs.Count);

        page.SelectedProcess = "b.exe";
        Assert.Empty(page.Runs);
        Assert.Equal("", page.ComparisonText);
        Assert.Equal("", page.BenchmarkStatus);
        Assert.Equal(2, page.BenchmarkStepNumber);
        Assert.False(page.CanCaptureAfter);
        await page.CaptureBeforeCommand.ExecuteAsync(null);
        Assert.Equal("A1", Assert.Single(page.Runs).Label);
    }

    /// <summary>After a language switch the run rows, the comparison and the status line are in the new language too.</summary>
    [Fact]
    public async Task RunsFollowALanguageSwitch()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("en");
        try
        {
            var page = Page();
            page.SelectedProcess = "a.exe";
            await page.CaptureBeforeCommand.ExecuteAsync(null);
            Loc.Instance.SetLanguage("de");
            page.ShowRuns();
            var row = Assert.Single(page.Runs);
            Assert.Equal(Loc.Instance.Format("Bench_Fps", $"{100.0:0.0}"), row.AvgFps);
            Assert.Equal(Loc.Instance.Format("Bench_Frames", 6000), row.Frames);
            Assert.Equal(Loc.Instance["Bench_Done"], page.BenchmarkStatus);
            Assert.Equal(Loc.Instance.Format("Bench_NeedRuns", PresentMon.MinRuns), page.ComparisonText);
            Assert.Equal(Loc.Instance.Format("Bench_Step2", 1), page.BenchmarkStep);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>
    /// The scan's games first under their own names, then the other programs with a window, each part by name; one row
    /// per exe, a running game under the scan's name.
    /// </summary>
    [Fact]
    public void GameListPutsTheScannedGamesFirst()
    {
        var games = new[]
        {
            new InstalledGame("Fortnite", "Epic", @"D:\Games\Fortnite", @"D:\Games\Fortnite\FortniteClient-Win64-Shipping.exe"),
            new InstalledGame("Counter-Strike 2", "Steam", @"D:\Steam\cs2", @"D:\Steam\cs2\game\bin\win64\cs2.exe"),
            new InstalledGame("No exe found", "Steam", @"D:\Steam\x", null),
        };
        var windows = new[]
        {
            new GameProcess("explorer.exe", "Windows Explorer"),
            new GameProcess("cs2.exe", "Counter-Strike 2 window"),
            new GameProcess("chrome.exe", "Google Chrome"),
        };
        var list = HealthViewModel.GameList(games, windows);
        Assert.Equal(["Counter-Strike 2", "Fortnite", "Google Chrome", "Windows Explorer"], list.Select(g => g.Title));
        Assert.Equal("Fortnite (FortniteClient-Win64-Shipping.exe)", list[1].ToString());
    }

    /// <summary>A program's name: its description, else its window title (a description that repeats the exe says nothing), else the exe.</summary>
    [Theory]
    [InlineData("chrome.exe", "Google Chrome", "Inbox", "Google Chrome")]
    [InlineData("FortniteClient-Win64-Shipping.exe", "FortniteClient-Win64-Shipping", "Fortnite  ", "Fortnite")]
    [InlineData("game.exe", null, "", "game.exe")]
    [InlineData("game.exe", " ", null, "game.exe")]
    public void WindowNameIsTheNamePeopleKnow(string exe, string? description, string? title, string expected) =>
        Assert.Equal(expected, HealthViewModel.WindowName(exe, description, title));
}
