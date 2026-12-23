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
        var page = new HealthViewModel(_host, new FakeDialogs(), null, new FakeToolRunner())
        {
            BenchFolder = _benchFolder,
            ListWindows = () => [new GameProcess("window.exe", "A window")],
            PawnIoInstalled = () => false,
        };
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
            Assert.Equal(["window.exe"], second.Processes.Select(p => p.Exe)); // the test's list, not this PC's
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

    private HealthViewModel SensorPage(FakePageHost host, Func<bool> pawnIo, FakeSensors[] opened, FakeToolRunner? runner = null)
    {
        var next = 0;
        host.CurrentPage = Optimizer.App.ViewModels.Page.Health;
        var page = new HealthViewModel(host, new FakeDialogs(), null, runner ?? new FakeToolRunner())
        {
            PawnIoInstalled = pawnIo,
            FindWinget = () => @"C:\Nowhere\winget.exe",
            BenchFolder = _benchFolder,
            OpenSensors = () =>
            {
                // The library's static parts are closed with any copy: two at once would break the newer one.
                Assert.All(opened.Take(next), s => Assert.True(s.Closed));
                return opened[next++];
            },
        };
        page.UseActivityDemo();
        return page;
    }

    private sealed class FakeSensors(string sensor) : ISensorSource
    {
        public volatile bool Closed;
        public volatile bool Reading;
        public TaskCompletionSource? Hold;

        public IReadOnlyList<SensorReading> Read()
        {
            Reading = true;
            Hold?.Task.Wait(TimeSpan.FromSeconds(10));
            return [new SensorReading("/cpu/0", "Ryzen", "Cpu", sensor, "Load", 50, 60)];
        }

        public void Dispose() => Closed = true;
    }

    private static bool Shows(HealthViewModel page, string sensor) => page.SensorGroups.Any(g => g.Sections.Any(s => s.Rows.Any(r => r.Name == sensor)));

    /// <summary>
    /// The library asks for the PawnIO driver only while it opens: after the install on the card it is opened again, once a
    /// read that still runs has ended, so the processor's sensors appear without turning the switch off and on.
    /// </summary>
    [Fact]
    public void InstallingPawnIoOpensTheSensorsAgain() => SingleThread.Run(async () =>
    {
        var installed = false;
        var runner = new FakeToolRunner { Respond = (_, _) => { installed = true; return (0, []); } };
        FakeSensors[] sensors = [new("Without") { Hold = new TaskCompletionSource() }, new("With")];
        var page = SensorPage(_host, () => installed, sensors, runner);
        await page.EnsureLoadedAsync();
        Assert.True(page.CanInstallPawnIo);
        page.SensorsOn = true;
        await SingleThread.Until(() => sensors[0].Reading, "the first read");

        var install = page.InstallPawnIoCommand.ExecuteAsync(null);
        await SingleThread.Until(() => installed, "winget");
        sensors[0].Hold!.SetResult();
        await install;
        await SingleThread.Until(() => Shows(page, "With"), "the new readings");
        Assert.True(sensors[0].Closed);
        Assert.False(sensors[1].Closed);
        Assert.Equal((Loc.Instance["Sensors_PawnIoOn"], false), (page.PawnIoText, page.CanInstallPawnIo));
        page.CloseSensors();
        await SingleThread.Until(() => sensors[1].Closed, "the sensors to close");
    });

    /// <summary>PawnIO installed on Install &amp; update: back on Health the card knows it, and the sensors open again.</summary>
    [Fact]
    public void ThePageSeesPawnIoInstalledElsewhere() => SingleThread.Run(async () =>
    {
        var installed = false;
        FakeSensors[] sensors = [new("Without"), new("With")];
        var page = SensorPage(_host, () => installed, sensors);
        await page.EnsureLoadedAsync();
        page.SensorsOn = true;
        await SingleThread.Until(() => Shows(page, "Without"), "the first readings");

        page.PageShown(false);
        installed = true;
        page.PageShown(true);
        Assert.Equal((Loc.Instance["Sensors_PawnIoOn"], false), (page.PawnIoText, page.CanInstallPawnIo));
        await SingleThread.Until(() => Shows(page, "With"), "the new readings");

        // Removed again: the card offers it, and nothing is opened a third time.
        installed = false;
        page.PageShown(true);
        Assert.Equal((Loc.Instance["Sensors_PawnIoOff"], true), (page.PawnIoText, page.CanInstallPawnIo));
        page.CloseSensors();
        await SingleThread.Until(() => sensors[1].Closed, "the sensors to close");
    });

    /// <summary>The library's common sensor names in the app's language, the same on the tile and in the full list; others stay as they are.</summary>
    [Fact]
    public void CommonSensorNamesAreTranslated()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("de");
        try
        {
            var page = Page();
            page.ShowSensorReadings([new("/cpu/0", "Ryzen", "Cpu", "CPU Core #1", "Load", 10, 20), new("/cpu/0", "Ryzen", "Cpu", "CPU Total", "Load", 40, 60)]);
            var cpu = Assert.Single(page.SensorGroups);
            var tile = Assert.Single(cpu.Tiles);
            Assert.Equal(("CPU gesamt", "40"), (tile.Source, tile.Value));
            Assert.Equal(["CPU Core #1", "CPU gesamt"], Assert.Single(cpu.Sections).Rows.Select(r => r.Name));
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    [Fact]
    public void PowerOnHoursHaveAThousandsSeparator()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("de");
        try
        {
            var page = Page();
            _host.Profile = _host.Profile! with { Extras = new HardwareExtras { DiskHealth = [Disk() with { PowerOnHours = 23456 }] } };
            page.BuildDisks();
            Assert.EndsWith(": 23.456", page.Disks[0].Details, StringComparison.Ordinal);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }
}
