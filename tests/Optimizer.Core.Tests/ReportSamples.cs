using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Optimizer.Core.Reports;

namespace Optimizer.Core.Tests;

/// <summary>A PC with results, changes, a history and a benchmark, for the report tests.</summary>
internal static class ReportSamples
{
    public static readonly DateTime Now = new(2026, 10, 1, 18, 30, 0, DateTimeKind.Local);

    /// <summary>The results the checks give for a sample PC (<see cref="SamplePcs"/>).</summary>
    public static IReadOnlyList<Finding> Results(HardwareProfile pc)
    {
        using var fx = new EngineFixture();
        SamplePcs.Arrange(fx, pc);
        return new ScanService(CatalogData.Current, fx.Registry, fx.Bcd.CurrentValues, today: () => SamplePcs.Today).Evaluate(pc);
    }

    public static ReportInput Input(string pc = "nvidiaDesktop")
    {
        var profile = SamplePcs.All[pc];
        // As a scan reads it: the maker's own name besides the one Windows shows.
        profile = profile with { Elevation = new ElevationInfo(true, @"PC\Player", "S-1-5-21-1-1001", @"PC\Player", "S-1-5-21-1-1001", false), Storage = profile.Storage! with { Disks = [.. profile.Storage.Disks.Select(d => d with { Model = d.FriendlyName })] } };
        return new ReportInput
        {
            Profile = profile,
            Findings = [.. Results(profile).OrderBy(f => f.IsProblem ? 0 : 1).ThenByDescending(f => f.Impact ?? 0)],
            Changes =
            [
                Change("gpu.gameMode", 1), Change("power.fastStartupOff", 1), Change("default.gpu.gameMode", 12),
                Change(HelperTool.Id, 12, System.Text.Json.JsonSerializer.Serialize(HelperTool, Tweaks.TweakCatalog.JsonOptions)),
            ],
            History =
            [
                new ChangeRecord { Time = At(1), App = "2.0.0", Tweak = "gpu.gameMode", Page = "gpu.gameMode" },
                new UndoRecord { Time = At(2), App = "2.0.0", Tweak = "gpu.gameMode", Page = "gpu.gameMode" },
                new CleanupRecord { Time = At(3), App = "2.0.0", Bytes = 3L << 30, Areas = ["cleanup.windowsTemp", "cleanup.shaderCaches"] },
                new AppRemovedRecord { Time = At(3), App = "2.0.0", Name = "Microsoft.BingNews" },
                new ProgramUninstalledRecord { Time = At(4), App = "2.0.0", Name = "Some Program" },
                new QuickFixRecord { Time = At(4), App = "2.0.0", Fix = "Explorer" },
                new ChangeRecord { Time = At(5), App = "2.0.0", Tweak = "power.fastStartupOff", Page = "power.fastStartupOff", Result = HistoryResult.Failed, Error = "Access is denied." },
                new ChangeRecord
                {
                    Time = At(6), App = "2.0.0", Tweak = HelperTool.Id, Page = HelperTool.DocId, Subject = HelperTool.Subject, Result = HistoryResult.FailedPartly,
                    Error = $"The key is locked. (rollback failed for {HelperTool.Actions[0].TargetKey}; the backup is kept, use Undo)",
                    Failures = [new("The key is locked.", HelperTool.Actions[0].TargetKey), new("could not be put back", HelperTool.Actions[0].TargetKey)],
                },
                new QuickFixRecord { Time = At(200), App = "1.9.0", Fix = "Explorer" },
            ],
            Ignored = [new Finding { Id = "F15.gpuDriverAge", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2 }],
            Unreadable = [new UnreadableBackup(@"D:\Data\backups\power.fastStartupOff.json.damaged", "damaged")],
            Benchmark = Benchmark(100, 110),
            Now = Now,
            Scanned = Now.AddMinutes(-5),
            AppVersion = "2.0.0",
            ProfileName = lang => lang == "de" ? "Gaming" : "Gaming",
            RepairTitle = (fix, _) => fix == "Explorer" ? "Restart Explorer" : null,
        };
    }

    /// <summary>A startup entry turned off, as the Startup page builds that change: its id, its subject and its target hold the entry's name.</summary>
    public static readonly Tweaks.TweakDefinition HelperTool = Startup.StartupTweaks.Set(
        new Startup.StartupEntry(Startup.StartupKind.RunKey, "Helper Tool", "helper.exe", null, @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", Hive.User, true, "run:helper tool") { Target = "Run" }, enabled: false)!;

    public static DateTimeOffset At(int daysAgo) => new(Now.AddDays(-daysAgo));

    public static TweakBackup Change(string id, int daysAgo, string? definition = null) => new()
    {
        TweakId = id, Created = At(daysAgo), LastApplied = At(daysAgo), AppVersion = "2.0.0", WindowsBuild = 26300, Definition = definition,
        Entries =
        [
            new BackupEntry { TargetKey = TweakCatalog(id) ?? "reg:hkcu:software\\x\\y", Description = "HKCU\\Software\\X\\Y", Original = new StoredValue(true, "dword", "1"), Applied = new StoredValue(true, "dword", "0") },
        ],
    };

    private static string? TweakCatalog(string id) => Tweaks.TweakCatalog.Current.Get(id)?.Actions.FirstOrDefault()?.TargetKey;

    public static SavedBenchmark Benchmark(double before, double after, int runs = 5) =>
        new("game.exe", At(1).UtcDateTime, [Set(1, before, "610.47"), Set(2, after, "612.10")]) { Title = "Example Game", Before = 1, After = 2 };

    private static RunSet Set(int id, double fps, string driver) => new(id, [.. Enumerable.Range(0, 5).Select(i => new SavedRun(At(1).UtcDateTime.AddMinutes(i),
        new FrameStats(6000, 60, fps + i * 0.3, fps * 0.7 + i * 0.2, 14, "Hardware: Independent Flip"),
        new MeasureContext { GraphicsCard = "GeForce RTX 4070", GraphicsDriver = driver, Windows = "26300.7000", Width = 2560, Height = 1440, RefreshHz = 165 }))]) { Name = "My own name" };

    public static ProblemInput Problem() => new()
    {
        ExpertMode = true,
        Log = [new LogEntry(At(0), LogLevel.Info, "app", "started", """{"version":"2.0.0"}""") { Inserted = [] }],
        Older = [new OlderLogs.Session(At(1), [new LogEntry(At(1), LogLevel.Error, "scan", "Storage failed", """{"type":"System.IO.IOException","Message":"The device is not ready.","StackTrace":"   at Optimizer.Core.Hardware.StorageProbe.Read(StorageCatalog catalog)"}""") { Inserted = [0, 7, LogText.Name] }])],
    };
}
