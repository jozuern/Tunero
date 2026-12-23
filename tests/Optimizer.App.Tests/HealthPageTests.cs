using System.IO;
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
public sealed class HealthPageTests : IDisposable
{
    public void Dispose()
    {
        if (Directory.Exists(_benchFolder)) Directory.Delete(_benchFolder, true);
    }

    private readonly FakePageHost _host = new();

    /// <summary>Saved runs of this test only; a page of the same test reads them again like the app after a restart.</summary>
    private readonly string _benchFolder = Path.Combine(Path.GetTempPath(), "tunero-bench-" + Guid.NewGuid().ToString("N"));

    private HealthViewModel Page(double fps = 100, double low = 70)
    {
        var page = new HealthViewModel(_host, new FakeDialogs(), null, new FakeToolRunner()) { BenchFolder = _benchFolder };
        page.CaptureRun = (_, _, _) => Task.FromResult<FrameStats?>(new FrameStats(6000, 60, fps, low, 1000 / low, "Hardware: Independent Flip"));
        return page;
    }

    /// <summary>
    /// The sensor library lists the limits of an NVMe drive as temperatures: the tile shows what the drive measures, not the
    /// limit it never reaches, and the full list leaves the limits out.
    /// </summary>
    [Fact]
    public void ADriveTileShowsItsTemperatureNotItsLimit()
    {
        static SensorReading Temperature(string sensor, float value) => new("/nvme/0", "Samsung SSD 990 PRO 2TB", "Storage", sensor, "Temperature", value, value);
        var page = Page();
        page.ShowSensorReadings([Temperature("Composite Temperature", 45), Temperature("Warning Temperature", 82), Temperature("Critical Temperature", 85)]);
        var drive = Assert.Single(page.SensorGroups);
        Assert.Equal("45", Assert.Single(drive.Tiles).Value);
        Assert.Single(Assert.Single(drive.Sections).Rows);
    }

    /// <summary>
    /// The runs are saved per game: a page opened after a restart shows the A runs of the game measured last, picks up
    /// with B, and Clear removes them from the disk too. Another game's runs stay saved when the pick changes.
    /// </summary>
    [Fact]
    public async Task RunsSurviveARestartPerGame()
    {
        try
        {
            var first = Page();
            first.SelectedProcess = "game.exe";
            for (var i = 0; i < 3; i++) await first.CaptureBeforeCommand.ExecuteAsync(null);
            Assert.Equal(Loc.Instance["Bench_Done"], first.BenchmarkStatus);
            first.SelectedProcess = "other.exe";
            await first.CaptureBeforeCommand.ExecuteAsync(null);
            Assert.Equal("A1", Assert.Single(first.Runs).Label);

            // "Restart": other.exe was measured last, so it shows first; picking game.exe brings its three A runs.
            var second = Page(fps: 110, low: 90);
            await second.EnsureLoadedAsync();
            Assert.Single(second.Runs);
            second.SelectedProcess = "game.exe";
            Assert.Equal(["A1", "A2", "A3"], second.Runs.Select(r => r.Label));
            Assert.Equal(3, second.BenchmarkStepNumber);
            Assert.True(second.CanCaptureAfter);
            for (var i = 0; i < 3; i++) await second.CaptureAfterCommand.ExecuteAsync(null);
            Assert.Equal(Loc.Instance.Format("Bench_Better", $"{10.0:0.0}", $"{100.0:0.0}", $"{110.0:0.0}"), second.ComparisonText);
            Assert.Equal(Loc.Instance.Format("Bench_LowBetter", $"{28.6:0.0}", $"{70.0:0.0}", $"{90.0:0.0}"), second.LowComparisonText);

            second.ClearRunsCommand.Execute(null);
            Assert.Null(BenchmarkStore.Load(_benchFolder, "game.exe"));
            Assert.NotNull(BenchmarkStore.Load(_benchFolder, "OTHER.EXE"));
        }
        finally
        {
            Dispose();
        }
    }

    /// <summary>Each run shows its 99th percentile frame time; the present mode is in the row for Technical details.</summary>
    [Fact]
    public async Task ARunShowsItsFrameTimeAndPresentMode()
    {
        try
        {
            var page = Page();
            page.SelectedProcess = "a.exe";
            await page.CaptureBeforeCommand.ExecuteAsync(null);
            var row = Assert.Single(page.Runs);
            Assert.Equal(Loc.Instance.Format("Bench_P99", $"{1000 / 70.0:0.0}"), row.P99);
            Assert.Equal("Hardware: Independent Flip", row.PresentMode);
        }
        finally
        {
            Dispose();
        }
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
