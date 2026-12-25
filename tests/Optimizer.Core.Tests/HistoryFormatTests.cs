using System.Text.Json;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.History;

namespace Optimizer.Core.Tests;

/// <summary>
/// history.jsonl is read by every later version: Fixtures/history/format1.jsonl holds one line of each kind as format 1
/// writes it, and is only ever added to. A renamed kind, property or value fails here, and so does a check whose id
/// changed: the next scan would report its result as new and lose the old one.
/// </summary>
public class HistoryFormatTests
{
    private static string[] Fixture => File.ReadAllLines(Path.Combine(RepoPaths.Root, "tests", "Optimizer.Core.Tests", "Fixtures", "history", "format1.jsonl"));

    private static List<HistoryRecord> Records => Fixture.Select(l => HistoryStore.Parse(l) ?? throw new InvalidOperationException("not readable: " + l)).ToList();

    [Fact]
    public void EveryKindIsReadAndWrittenAsItWas()
    {
        var records = Records;
        Assert.Equal(Enum.GetValues<HistoryKind>().Order(), records.Select(HistoryRuns.KindOf).Distinct().Order());
        foreach (var (record, line) in records.Zip(Fixture))
        {
            var written = JsonSerializer.Serialize(record, HistoryStore.Json);
            // The kind stands first: pruning tells scans from the rest by it.
            Assert.StartsWith("{\"kind\":\"", written, StringComparison.Ordinal);
            Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(line).RootElement, JsonDocument.Parse(written).RootElement), $"{line}\n{written}");
        }
    }

    [Fact]
    public void TheValuesOfTheFixtureArrive()
    {
        var records = Records;
        var partly = Assert.IsType<ChangeRecord>(records[1]);
        Assert.Equal(("service.Spooler", "services.change", "Print Spooler"), (partly.Tweak, partly.Page, partly.Subject));
        Assert.Equal((HistorySource.CommandLine, HistoryResult.FailedPartly, "Access is denied."), (partly.Source, partly.Result, partly.Error));
        Assert.Null(partly.Failures);
        Assert.Equal([new FailedTarget("Access is denied.", "startup:HKCU:Run:helper tool"), new FailedTarget("The backup file could not be updated.")], records.OfType<UndoRecord>().Last().Failures);
        Assert.Equal(1L << 30, records.OfType<CleanupRecord>().Single().Bytes);
        var scan = records.OfType<ScanRecord>().Single();
        Assert.Equal((79, "gaming", 7), (scan.Score, scan.Profile, scan.Results.Count));
        Assert.Equal(("F28.diskHealth", 3, true), (scan.Results[2].Id, scan.Results[2].Severity, scan.Results[2].Critical));
        Assert.Equal(new MemoryFact(32, "2x 16 GB CMK32GX5M2B6000Z30", 6000), scan.Facts.Memory);
        Assert.True(scan.Facts.Displays![1].Internal);
        Assert.Null(scan.Facts.Drives![1].Wear);
        Assert.Equal("1f2e3d4c", scan.Account);
    }

    /// <summary>
    /// The ids of the checks of 2.0 are part of the format. A new check is added to this list; one that is renamed or removed
    /// needs a line in the comparison first.
    /// </summary>
    [Fact]
    public void NoCheckLostItsId()
    {
        string[] stored =
        [
            "F1.refresh", "F2.edidRefresh", "F3.monitorOnIgpu", "F4.gpuPreference", "F5.basicDisplay", "F6.turbo", "F7.nvidiaGlobal", "F8.powerMode",
            "F9.powerSaver", "F10.x3d", "F11.backgroundCpu", "F12.gamesOnHdd", "F13.lowRam", "F14.overlays", "F15.amdChipset", "F15.gpuDriverAge",
            "F16.startupPrograms", "F17.lowDiskSpace", "F18.trim", "F19.energySaver", "F20.vrr", "F21.leftovers", "F22.secureBootCerts", "F23.throttling",
            "F24.ethernetSpeed", "F25.wifiBand", "F26.nvmeLink", "F27.laptopPanel", "F28.diskHealth", "F29.onBattery", "F30.batteryWear", "F31.memoryIntegrity",
            "A.amdAdrenalin", "A.amdFtpm", "A.apo", "A.biosAge", "A.dualChannel", "A.igpuUnused", "A.knownFaults", "A.ssdFirmware", "A.usableMemory", "A.videoMemory", "A.driverPolicy", "A.gpuResets", "A.hardwareErrors", "A.problemDevices", "A.storageErrors", "A.usbSpeed", "A.mixedRam", "A.pcieLink", "A.rebar", "A.restartPending",
            "A.ryzenMemory", "A.systemHdd", "A.unexpectedRestarts", "A.virtualization", "A.xmp", "G.access",
            "P.autostart", "P.exclusions", "P.protection", "P.remoteTools", "P.rescue", "P.updates",
        ];
        var now = FindingEngine.CreateChecks(null).SelectMany(c => c.DocIds).ToHashSet(StringComparer.Ordinal);
        Assert.Equal([], stored.Except(now));
        Assert.Subset(now, ScanRecord.Passing.ToHashSet());
    }

    /// <summary>A result about a folder keeps its drive only: the path can hold the user's name.</summary>
    [Fact]
    public void TheKeyOfAFolderDoesNotNameIt()
    {
        static Finding F(string id, string? instance) => new() { Id = id, InstanceKey = instance, Kind = FindingKind.Finding, Status = FindingStatus.Problem };
        var games = ResultEntry.KeyOf(F(GamesOnHddCheck.Id, @"C:\Users\Anna\Games"));
        Assert.StartsWith(@"F12.gamesOnHdd#C:\", games, StringComparison.Ordinal);
        Assert.DoesNotContain("Anna", games, StringComparison.Ordinal);
        Assert.NotEqual(games, ResultEntry.KeyOf(F(GamesOnHddCheck.Id, @"C:\Users\Anna\Other")));
        Assert.Equal(@"F17.lowDiskSpace#C:\", ResultEntry.KeyOf(F(LowDiskSpaceCheck.Id, @"C:\")));
        Assert.Equal(@"F1.refresh#\\.\DISPLAY1", ResultEntry.KeyOf(F(RefreshRateCheck.Id, @"\\.\DISPLAY1")));
        Assert.Equal("A.xmp", ResultEntry.KeyOf(F(XmpCheck.Id, null)));
    }
}
