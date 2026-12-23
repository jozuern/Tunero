using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Tests;

/// <summary>
/// The steps of the checks whose value moves (<see cref="Finding.Severity"/>). They are stored with ignored results: a step
/// that means something else later would show results again for no reason, or keep a full drive quiet.
/// </summary>
public class FindingSeverityTests
{
    private static HardwareProfile Pc => SamplePcs.All["gamingLaptop"];

    private static int? Severity(IFindingCheck check, HardwareProfile pc) => Assert.Single(check.Evaluate(pc, CatalogData.Current)).Severity;

    [Theory]
    [InlineData(0.11, null)]
    [InlineData(0.09, 1)]
    [InlineData(0.049, 2)]
    [InlineData(0.019, 3)]
    public void FreeSpace(double free, int? step)
    {
        const long size = 1000L << 30;
        var pc = Pc with { Storage = new StorageInfo([], [new Volume(@"C:\", "", size, (long)(size * free), 0, true)]) };
        Assert.Equal(step, Severity(new LowDiskSpaceCheck(), pc));
    }

    /// <summary>A blue screen after an ignored power cut is worse, however many power cuts there were.</summary>
    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 0, 1)]
    [InlineData(2, 0, 1)]
    [InlineData(9, 0, 2)]
    [InlineData(0, 1, 3)]
    [InlineData(9, 1, 3)]
    [InlineData(0, 3, 4)]
    [InlineData(0, 4, 5)]
    public void UnexpectedShutdowns(int power, int stops, int? step)
    {
        var events = Enumerable.Repeat(new UnexpectedShutdown(DateTime.UtcNow, 0, false), power).Concat(Enumerable.Repeat(new UnexpectedShutdown(DateTime.UtcNow, 0x9F, false), stops)).ToList();
        Assert.Equal(step, Severity(new UnexpectedRestartCheck(), Pc with { Extras = new HardwareExtras { UnexpectedShutdowns = events } }));
    }

    [Theory]
    [InlineData(50, false, null)]
    [InlineData(50, true, 0)] // reported by Windows for another reason than wear
    [InlineData(90, false, 1)]
    [InlineData(95, false, 2)]
    [InlineData(100, false, 3)]
    public void DriveWear(int wear, bool warning, int? step)
    {
        var disk = new DiskHealth("SSD", DiskMedia.Ssd, DiskBus.Nvme, warning ? DiskHealthStatus.Warning : DiskHealthStatus.Healthy, 40, 70, wear, 0, 0, 100);
        Assert.Equal(step, Severity(new DiskHealthCheck(), Pc with { Extras = new HardwareExtras { DiskHealth = [disk] } }));
    }

    [Theory]
    [InlineData(85, null)]
    [InlineData(79, 2)]
    [InlineData(69, 3)]
    [InlineData(41, 5)]
    public void BatteryCapacity(int percent, int? step) =>
        Assert.Equal(step, Severity(new BatteryWearCheck(), Pc with { Battery = new BatteryHealth(100_000, percent * 1000) }));

    [Theory]
    [InlineData(0.05, 0, null)]
    [InlineData(0.20, 0, 1)]
    [InlineData(0.20, 0.45, 2)]
    [InlineData(0.80, 0, 3)]
    public void Throttling(double cpu, double thermal, int? step)
    {
        ThrottleResult Measured(DateTimeOffset at) => new(at, 100, cpu, 60, 0.9, new Dictionary<string, double> { [ThrottleReason.Thermal] = thermal }, 80);
        Assert.Equal(step, Severity(new ThrottleCheck(), Pc with { Extras = new HardwareExtras { LastThrottle = Measured(DateTimeOffset.Now) } }));
        // Out of date it is a note without a step, and the history does not take it for solved.
        var old = Assert.Single(new ThrottleCheck().Evaluate(Pc with { Extras = new HardwareExtras { LastThrottle = Measured(DateTimeOffset.Now.AddDays(-60)) } }, CatalogData.Current));
        Assert.Null(old.Severity);
        Assert.Equal(FindingStatus.Unknown, Optimizer.Core.History.ResultEntry.From(old).Status);
    }
}
