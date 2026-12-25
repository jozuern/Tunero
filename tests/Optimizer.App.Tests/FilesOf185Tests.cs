using System.IO;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What a user of 1.8.5 brings along: Fixtures/v1.8.5 holds one file of each kind, written by the code of that version with
/// made-up values, and everything in them still counts. The files stay as they are; a file made by today's code would only
/// show that writer and reader agree. Its backups: Optimizer.Core.Tests' BackupFormatTests, DnsFamiliesTests and
/// GamesPageTests here.
/// </summary>
public sealed class FilesOf185Tests : IDisposable
{
    private readonly string _folder = TestFolders.Create("of185");

    public void Dispose() => TestFolders.Delete(_folder);

    private static AppSettings Settings => AppSettings.Load(RepoPaths.Of185("settings.json"));

    /// <summary>Every setting of 1.8.5 is in the file, none of them with its default; what is new since then has the value for somebody who updates.</summary>
    [Fact]
    public void TheSettingsStay()
    {
        var s = Settings;
        Assert.Equal(("de", "Dark", 125, true, true), (s.Language, s.Theme, s.TextSize, s.ExpertMode, s.CheckForUpdates));
        Assert.Equal(("1.8.5", true, true, "bm90IGEgcmVhbCBrZXk="), (s.UpdateNoticeShownFor, s.StartMenuAsked, s.SetupDeclined, s.VirusTotalKey));
        Assert.Equal(("26200.7000", false, true, "laptopGaming"), (s.LastSeenWindowsVersion, s.TechnicalDetails, s.IntroSeen, s.Profile));
        Assert.Equal((true, true, true), (s.ExportApps, s.ExportServices, s.ExportStartup));
        Assert.Equal(["gpu.gameMode"], s.IgnoredTweaks);
        Assert.Equal(2, s.IgnoredFindings.Count);
        Assert.Equal((false, null), (s.MovedPagesSeen, s.NewsSeenFor));
    }

    private static HardwareProfile Pc => new()
    {
        Os = new BuildInfo(26200, 7000, "25H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null),
        Software = new SoftwareInfo([], ["Steam"], [@"D:\SteamLibrary"]) { Games = [new InstalledGame("Sample Game", GameLaunchers.Steam, @"D:\SteamLibrary\Sample", @"D:\SteamLibrary\Sample\a.exe")] },
        Storage = new StorageInfo([new PhysicalDisk(1, "Sample HDD", DiskMedia.Hdd, DiskBus.Sata, 2_000_000_000_000, DiskHealthStatus.Healthy, false)],
            [new Volume(@"D:\", "Games", 2_000_000_000_000, 1_000_000_000_000, 1, false)]),
    };

    /// <summary>
    /// The results ignored in 1.8.5 stay ignored. The slow timer has another key since the check lists more than that one
    /// value; as soon as a second boot value is there, the result is about something else and shows.
    /// </summary>
    [Fact]
    public void IgnoredResultsStayIgnored()
    {
        Assert.True(IgnoredResults.IsIgnored(Assert.Single(new GamesOnHddCheck().Evaluate(Pc, CatalogData.Current)), Settings.IgnoredFindings));

        var boot = new Dictionary<string, string> { ["useplatformclock"] = "Yes" };
        Finding Leftover() => Assert.Single(new LeftoverCheck(bcd: () => boot).Evaluate(Pc, CatalogData.Current));
        Assert.True(IgnoredResults.IsIgnored(Leftover(), Settings.IgnoredFindings));
        boot["disabledynamictick"] = "Yes";
        Assert.False(IgnoredResults.IsIgnored(Leftover(), Settings.IgnoredFindings));

        // Shown again by the user, it stays that way: the old key is gone from the next save on.
        var settings = Settings;
        settings.IgnoredFindings.Remove(IgnoredResults.Key(Leftover() with { Contents = "boot.usePlatformClock" }));
        settings.Save(Path.Combine(_folder, "settings.json"));
        Assert.Equal([@"F12.gamesOnHdd#D:\SteamLibrary|D:\SteamLibrary@Problem"], AppSettings.Load(Path.Combine(_folder, "settings.json")).IgnoredFindings);
    }

    [Fact]
    public void TheLastThrottleCheckIsRead()
    {
        File.Copy(RepoPaths.Of185("throttle.json"), Path.Combine(_folder, "throttle.json"));
        var check = Assert.Single(HealthStore.LoadThrottles(_folder));
        Assert.Equal((new DateTimeOffset(2026, 11, 20, 18, 30, 0, TimeSpan.FromHours(1)), 120, 0.25, 72.0, 0.8, 76), (check.Measured, check.Samples, check.CpuLimitedShare, check.CpuLowestLimit!.Value, check.CpuBusyShare, check.GpuMaxTempC!.Value));
        Assert.Equal((0.5, 0.05), (check.GpuReasonShare[ThrottleReason.PowerLimit], check.GpuReasonShare[ThrottleReason.Thermal]));
        Assert.True(check.CpuThrottled);
        Assert.True(check.CpuKnown);
    }

    [Fact]
    public void TheBenchmarkRunsAreSetsAAndB()
    {
        File.Copy(RepoPaths.Of185("bench-game.exe.json"), Path.Combine(_folder, "bench-game.exe.json"));
        var game = BenchmarkStore.Latest(_folder)!;
        Assert.Equal(("Game.exe", 2), (game.Game, game.Sets.Count));
        Assert.Equal([100, 101, 102], game.Set(game.Before)!.Stats.Select(s => s.AverageFps));
        Assert.Equal([110, 111, 112], game.Set(game.After)!.Stats.Select(s => s.AverageFps));
        Assert.All(game.Sets.SelectMany(s => s.Runs), r => Assert.Equal((true, "Hardware: Independent Flip"), (r.IsOld, r.Stats.PresentMode)));
    }

    [Fact]
    public void AnExportHasAllItsSections()
    {
        var file = ChangeTransfer.Parse(File.ReadAllText(RepoPaths.Of185("changes.tunero.json")))!;
        Assert.Equal(["input.mouseAccelOff", "network.dns.quad9", "power.gamingPlan"], file.Tweaks);
        Assert.All(file.Tweaks, id => Assert.NotNull(ChangeTransfer.Resolve(TweakCatalog.Current, id)));
        Assert.Equal([("game.exe", CpuPriority.High, false, false), ("backup.exe", CpuPriority.BelowNormal, true, true)], file.Priorities.Select(p => (p.Exe, p.Cpu, p.LowIo, p.LowMemory)));
        Assert.Equal(["Microsoft.BingNews", "Microsoft.WindowsMaps"], file.Apps);
        Assert.Equal([new TransferService("MapsBroker", ServiceStart.Manual)], file.Services);
        Assert.Equal([new TransferStartup(StartupKind.RunKey, "Sample Updater")], file.Startup);
    }
}
