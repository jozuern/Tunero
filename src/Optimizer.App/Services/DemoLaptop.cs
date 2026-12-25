using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Stability;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

/// <summary>
/// Developer switch --laptop-demo, for screenshots only: the scan of this PC with a made-up older laptop in it (a battery
/// with four weeks of use, a month with faults, a hard disk, little memory). Reads what every scan reads and nothing else.
/// </summary>
internal sealed class DemoLaptop(IScanSource thisPc) : IScanSource
{
    public string WindowsBuild => thisPc.WindowsBuild;

    public async Task<ScanResult> RunAsync(IProgress<string>? progress, HardwareProfile? previous, IReadOnlyList<ProcessCpu>? lastSample, StaleParts stale)
    {
        var scan = await thisPc.RunAsync(progress, previous, lastSample, stale).ConfigureAwait(false);
        var (profile, findings) = thisPc.WithSample(Of(scan.Profile, DateTime.UtcNow), null);
        return new ScanResult(profile, findings, null) { Late = LateHardware.With(scan.Late, p => Of(p, DateTime.UtcNow)) };
    }

    public (HardwareProfile Profile, IReadOnlyList<Finding> Findings) WithSample(HardwareProfile scanned, IReadOnlyList<ProcessCpu>? sample) => thisPc.WithSample(scanned, sample);

    public Facts BuildFacts(HardwareProfile profile, IReadOnlyList<Finding> findings, IReadOnlySet<string> ignoredResults) => thisPc.BuildFacts(profile, findings, ignoredResults);

    public TweakRead ReadStates(HardwareProfile profile, IReadOnlyList<Finding> findings, IReadOnlySet<string> ignoredResults) => thisPc.ReadStates(profile, findings, ignoredResults);

    internal static HardwareProfile Of(HardwareProfile pc, DateTime now)
    {
        const long designed = 50_000, full = 43_500;
        var changed = now.Date.AddDays(-12);
        const long gb = 1L << 30;
        MemoryModule Module(string slot) => new(4 * gb, 3200, 2400, "M471A5244CB0-CWE", "Samsung", slot, "", 26, 12);
        return pc with
        {
            System = new SystemInfo("Example", "Notebook 15", [10], HasBattery: true, LidPresent: true, HypervisorPresent: false),
            Battery = new BatteryHealth(designed, full),
            Cpu = pc.Cpu is null ? null : pc.Cpu with { Name = "Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz", Vendor = Vendor.Intel, Family = 6, Model = 142 },
            Memory = new MemoryInfo(8 * gb, [Module("DIMM A"), Module("DIMM B")]) { InUseBytes = 7 * gb, Slots = 2 },
            Storage = new StorageInfo([new PhysicalDisk(0, "TOSHIBA MQ04ABF100", DiskMedia.Hdd, DiskBus.Sata, 1_000_204_886_016, DiskHealthStatus.Healthy, false)],
                [new Volume(@"C:\", "Windows", 999_000_000_000, 420_000_000_000, 0, true)]),
            Power = pc.Power is null ? null : pc.Power with { OnAc = false, BatteryPercent = 64, OnBattery = new BatteryTimes(300, 900, 10_800) },
            Extras = (pc.Extras ?? new HardwareExtras()) with
            {
                DiskHealth =
                [
                    new DiskHealth("TOSHIBA MQ04ABF100", DiskMedia.Hdd, DiskBus.Sata, DiskHealthStatus.Healthy, 38, null, null, 0, 0, 11_240) { DeviceId = "0" },
                    new DiskHealth("Example NVMe 500 GB", DiskMedia.Ssd, DiskBus.Nvme, DiskHealthStatus.Healthy, 44, 63, 7, 0, 0, 5_310)
                    {
                        DeviceId = "1", Nvme = new NvmeHealth(0, 44, 100, 10, 7, 38_400_000_000_000, 41, 0, 0, 0),
                    },
                ],
                NvmeLinks = [],
                UsbDevices = [new UsbDevice("Portable SSD T7", "USB 04E8:4001", false)],
                UnexpectedShutdowns = [new(now.Date.AddDays(-1).AddHours(19.2), 0, false), new(now.Date.AddDays(-9).AddHours(17.6), 0x9F, false)],
                OwnChanges = [new OwnChange(changed.AddHours(18), "battery.boostOffDc", false), new OwnChange(changed.AddHours(18).AddMinutes(4), "power.balancedPlan", false)],
                Stability = new StabilityData
                {
                    Since = now.AddDays(-200),
                    HardwareErrors = [],
                    GraphicsEvents = [],
                    DriveEvents = [new(now.Date.AddDays(-1).AddHours(19.1), DriveEventKind.ControllerReset, 0)],
                    ProgramFaults =
                    [
                        new(now.Date.AddDays(-1).AddHours(12), "example.exe", false), new(now.Date.AddDays(-1).AddHours(13.4), "example.exe", false),
                        new(now.Date.AddDays(-4).AddHours(9.5), "Editor.exe", true),
                    ],
                    RefusedDrivers = [],
                    Changes =
                    [
                        new(now.Date.AddDays(-2).AddHours(4), SystemChangeKind.WindowsUpdate, "2026-12 Security Update (KB5049000)", "KB5049000"),
                        new(now.Date.AddDays(-2).AddHours(4.2), SystemChangeKind.DriverInstall, "Example Audio", "10.0.1.2"),
                        new(now.Date.AddDays(-2).AddHours(4.3), SystemChangeKind.DriverInstall, "Example Wi-Fi", "23.40.0"),
                    ],
                },
                PowerHistory = Power(now, changed),
            },
        };

        // Three hours a day on battery, at 9.4 W before the change and 8.1 W after it, and the night in standby.
        static PowerHistory Power(DateTime now, DateTime changed)
        {
            var events = new List<PowerEvent>();
            foreach (var day in Enumerable.Range(1, 29).Reverse().Select(d => now.Date.AddDays(-d)))
            {
                var unplugged = day.AddHours(8);
                var left = full - (long)(3 * (day < changed ? 9_400 : 8_100));
                PowerEvent At(DateTime time, PowerEventKind kind, bool? mains, long remaining) => new(time, kind) { OnMains = mains, RemainingMwh = remaining, FullMwh = full };
                events.Add(At(unplugged, PowerEventKind.Source, false, full));
                events.Add(At(unplugged.AddHours(3), PowerEventKind.StandbyStart, null, left));
                events.Add(At(unplugged.AddHours(11), PowerEventKind.StandbyEnd, false, left - 1_900));
                if (day.Day % 3 == 0) events.Add(new(unplugged.AddHours(11).AddMinutes(-1), PowerEventKind.Wake) { FromState = 5, TargetState = 5 });
                events.Add(At(unplugged.AddHours(11.02), PowerEventKind.Source, true, left - 1_900));
            }
            return new PowerHistory(events, now.AddDays(-30));
        }
    }
}
