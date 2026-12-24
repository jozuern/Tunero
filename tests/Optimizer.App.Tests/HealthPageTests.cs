using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>
/// The Health page's drive cards and live readings, on fakes: nothing starts PresentMon and no process is read.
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

    /// <summary>Empty: the benchmark's card never reads this PC's saved runs.</summary>
    private readonly string _benchFolder = Path.Combine(Path.GetTempPath(), "tunero-bench-" + Guid.NewGuid().ToString("N"));

    /// <summary>The benchmark's card with an empty folder and no program of this PC (its own tests: BenchmarkCardTests).</summary>
    private BenchmarkViewModel Benchmark(FakePageHost host) => new(host, new FakeDialogs(), new FakeToolRunner())
    {
        BenchFolder = _benchFolder,
        ListWindows = () => [new GameProcess("window.exe", "A window")],
    };

    private HealthViewModel Page() => new(_host, new FakeDialogs(), null, new FakeToolRunner()) { Benchmark = Benchmark(_host), PawnIoInstalled = () => false };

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

    private HealthViewModel SensorPage(FakePageHost host, Func<bool> pawnIo, FakeSensors[] opened, FakeToolRunner? runner = null)
    {
        var next = 0;
        host.CurrentPage = Optimizer.App.ViewModels.Page.Health;
        var page = new HealthViewModel(host, new FakeDialogs(), null, runner ?? new FakeToolRunner())
        {
            PawnIoInstalled = pawnIo,
            FindWinget = () => @"C:\Nowhere\winget.exe",
            Benchmark = Benchmark(host),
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

    /// <summary>The check before stands under the newest one, and a charger that is too weak counts as found on a laptop only.</summary>
    [Fact]
    public void ThrottleResultShowsTheCheckBefore()
    {
        var before = new ThrottleResult(new DateTimeOffset(2026, 11, 2, 18, 0, 0, TimeSpan.Zero), 120, 0.37, 80, 0.8, new Dictionary<string, double>(), 83);
        var now = before with { Measured = before.Measured.AddDays(1), CpuLimitedShare = 0, GpuMaxTempC = 71, WeakSupplyShare = 0.9 };
        var text = HealthViewModel.Describe(now, before, laptop: false);
        Assert.StartsWith(Loc.Instance["Throttle_Verdict_Ok"], text);
        Assert.Contains("37", text.Split('\n')[1]);
        Assert.Contains("83 °C", text.Split('\n')[1]);
        Assert.DoesNotContain("\n", HealthViewModel.Describe(now, null, laptop: false));
        Assert.StartsWith(Loc.Instance["Throttle_Verdict_Bad"], HealthViewModel.Describe(now, null, laptop: true));
    }
}
