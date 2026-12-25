using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;
using Optimizer.Core.Stability;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

/// <summary>
/// One part of a scan that hangs never holds the others back, and nothing that was not read counts as passed: the scan
/// shows the rest, says which part is still being read, then that it could not be read, and adds it when it answers.
/// </summary>
public class ScanPartsTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(80), Long = TimeSpan.FromSeconds(60);

    /// <summary>For a state that comes on its own: far more than it takes, so a busy PC does not fail the test.</summary>
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(20);

    private sealed class Stuck : IDisposable
    {
        private readonly ManualResetEventSlim _gate = new();
        public int Reads;

        public string Read()
        {
            Interlocked.Increment(ref Reads);
            _gate.Wait();
            return "late";
        }

        public void Answer() => _gate.Set();
        public void Dispose() => _gate.Set();
    }

    [Fact]
    public async Task AHangingPartIsShownAsBeingReadThenAsNotReadThenWithItsValue()
    {
        using var stuck = new Stuck();
        var parts = new ScanParts(new PartHistory());
        var good = parts.Read(ScanPart.Cpu, Long, () => "cpu");
        var hangs = parts.Read(ScanPart.Storage, TimeSpan.FromMilliseconds(600), stuck.Read);
        await parts.ReadyAsync(Patience, withLater: true).WaitAsync(Soon);

        var first = parts.Now(first: true);
        Assert.Equal("cpu", good.Value);
        Assert.Null(hangs.Value);
        Assert.Equal([ScanPart.Storage], first.StillReading);
        Assert.Equal([ScanPart.Storage], first.Errors.Keys);

        await parts.NextAsync(first, Patience).WaitAsync(Soon);
        var second = parts.Now(first: false);
        Assert.Empty(second.StillReading);
        Assert.Contains("no answer", second.Errors[ScanPart.Storage], StringComparison.Ordinal);
        Assert.Equal([ScanPart.Storage], second.Open);

        var next = parts.NextAsync(second, Patience);
        Assert.False(next.IsCompleted);
        stuck.Answer();
        await next.WaitAsync(Soon);
        var last = parts.Now(first: false);
        Assert.Equal("late", hangs.Value);
        Assert.Empty(last.Errors);
        Assert.Empty(last.Open);
    }

    /// <summary>A slow PC is no hanging one: as long as parts keep coming in, the scan waits for all of them.</summary>
    [Fact]
    public async Task PartsThatComeOneAfterAnotherMakeOneResult()
    {
        var parts = new ScanParts(new PartHistory());
        PartRead<string>? before = null;
        for (var i = 0; i < 5; i++)
        {
            var needed = before;
            before = parts.Read($"part {i}", Long, () =>
            {
                Thread.Sleep(40);
                return "x";
            }, after: needed is null ? [] : [needed]);
        }
        await parts.ReadyAsync(TimeSpan.FromSeconds(10), withLater: true).WaitAsync(Soon);
        Assert.Empty(parts.Now(first: true).Open);
    }

    /// <summary>The startup programs follow the first result: nothing says that they are missing, and nothing that they passed.</summary>
    [Fact]
    public async Task TheFirstResultDoesNotWaitForTheStartupPrograms()
    {
        using var slow = new Stuck();
        var parts = new ScanParts(new PartHistory());
        parts.Read(ScanPart.Cpu, Long, () => "cpu");
        var startup = parts.Read(ScanPart.Startup, Long, slow.Read, later: true);
        await parts.ReadyAsync(Long, withLater: false).WaitAsync(Soon);
        var first = parts.Now(first: true);
        Assert.Equal([ScanPart.Startup], first.Following);
        Assert.Empty(first.Errors);

        slow.Answer();
        await parts.NextAsync(first, Long).WaitAsync(Soon);
        Assert.Equal("late", startup.Value);
        Assert.Empty(parts.Now(first: false).Following);
    }

    /// <summary>When they hang too, they are named like every other part.</summary>
    [Fact]
    public async Task StartupProgramsThatHangAreNamedAfterTheFirstResult()
    {
        using var stuck = new Stuck();
        var parts = new ScanParts(new PartHistory());
        parts.Read(ScanPart.Startup, Long, stuck.Read, later: true);
        await parts.ReadyAsync(Patience, withLater: false).WaitAsync(Soon);
        await parts.NextAsync(parts.Now(first: true), Patience).WaitAsync(Soon);
        Assert.Equal([ScanPart.Startup], parts.Now(first: false).StillReading);
    }

    [Fact]
    public async Task APartThatNeedsAHangingOneIsNotReadEither()
    {
        using var stuck = new Stuck();
        var parts = new ScanParts(new PartHistory());
        var firmware = parts.Read(ScanPart.Firmware, TimeSpan.FromMilliseconds(50), stuck.Read);
        var tpm = parts.Read(ScanPart.Tpm, Long, () => firmware.Value + " tpm", after: firmware);
        await parts.AllAsync().WaitAsync(Soon);
        var state = parts.Now(first: false);
        Assert.Equal([ScanPart.Firmware, ScanPart.Tpm], state.Errors.Keys.Order(StringComparer.Ordinal));
        // It follows when the other one answers.
        stuck.Answer();
        await tpm.Work.WaitAsync(Soon);
        Assert.Equal("late tpm", tpm.Value);
        Assert.Empty(parts.Now(first: false).Errors);
    }

    /// <summary>Every scan would add a thread while Windows' management service hangs.</summary>
    [Fact]
    public async Task ANewScanStartsNoSecondReadBesideAHangingOne()
    {
        using var stuck = new Stuck();
        var history = new PartHistory();
        await Scan().AllAsync().WaitAsync(Soon);

        var again = Scan();
        await again.AllAsync().WaitAsync(Soon);
        Assert.Equal(1, stuck.Reads);
        Assert.Contains("previous read", again.Now(first: false).Errors[ScanPart.Storage], StringComparison.Ordinal);

        // It answers after all: the new scan reads for itself then, since something may have changed in between.
        stuck.Answer();
        await again.NextAsync(again.Now(first: false), Patience).WaitAsync(Soon);
        Assert.Equal(2, stuck.Reads);
        Assert.Empty(again.Now(first: false).Errors);

        ScanParts Scan()
        {
            var parts = new ScanParts(history);
            parts.Read(ScanPart.Storage, TimeSpan.FromMilliseconds(50), stuck.Read);
            return parts;
        }
    }

    [Fact]
    public async Task AFailedPartLeavesTheOthersTheirValues()
    {
        var parts = new ScanParts(new PartHistory());
        var bad = parts.Read<string>(ScanPart.Gpu, Long, () => throw new InvalidOperationException("driver gone"));
        var good = parts.Read(ScanPart.Cpu, Long, () => "cpu");
        await parts.ReadyAsync(Long, withLater: true).WaitAsync(Soon);
        Assert.Equal("driver gone", parts.Now(first: true).Errors[ScanPart.Gpu]);
        Assert.Null(bad.Value);
        Assert.Equal("cpu", good.Value);
    }

    // ---------------- what the checks say without a part ----------------

    /// <summary>Every part, so a new one is judged here too.</summary>
    private static readonly List<string> All = [.. typeof(ScanPart).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];

    public static TheoryData<string> Parts => [.. All];

    /// <summary>
    /// The sample PCs with one part missing: no check passes that did not pass with it, none finds a problem that is not
    /// there, the results that do not need it stay as they are, and what is unknown now says that it is still being read.
    /// </summary>
    [Theory]
    [MemberData(nameof(Parts))]
    public void WithoutAPartNothingIsInvented(string part)
    {
        foreach (var (name, sample) in SamplePcs.All)
        {
            var pc = Complete(sample);
            var with = Results(pc);
            var without = Results(Without(pc, part, reading: true));
            foreach (var f in without.Values)
            {
                var before = with.GetValueOrDefault(f.Key);
                if (f.Status is FindingStatus.Ok or FindingStatus.Problem or FindingStatus.Unsupported)
                    Assert.True(before?.Status == f.Status, $"{name} without {part}: {f.Key} says {f.Status}, with it {before?.Status.ToString() ?? "nothing"}");
                if (f.Status == FindingStatus.Unknown && before?.Status != FindingStatus.Unknown)
                    Assert.True(f.StillReading, $"{name} without {part}: {f.Key} is unknown and does not say that it is still being read");
            }
            Assert.All(Results(Without(pc, part, reading: false)).Values, f => Assert.False(f.StillReading));
            // Whatever hangs, most of the result is there.
            Assert.True(without.Values.Count(f => f.Status != FindingStatus.Unknown) > with.Values.Count(f => f.Status != FindingStatus.Unknown) / 2, $"{name} without {part}");
        }
    }

    /// <summary>Checks that need no part of the scan, or say nothing about any PC whose part is missing.</summary>
    private static readonly string[] NeedNothing = [BackgroundCpuCheck.Id, RestartPendingCheck.Id, "A.raptorlake"];

    /// <summary>
    /// A check that is missing in CheckNeeds would pass, or be silent, while its part hangs. Name there what it cannot do
    /// without; one that reads nothing of the scan goes into the list above.
    /// </summary>
    [Fact]
    public void EveryCheckSaysWhatItNeeds()
    {
        var hanging = new HardwareProfile
        {
            Os = SamplePcs.All["olderPc"].Os, Extras = new HardwareExtras(),
            ProbeErrors = All.ToDictionary(p => p, _ => "no answer"),
        };
        foreach (var id in FindingEngine.CreateChecks(null).Select(c => c.DocIds[0]).Except(NeedNothing))
        {
            var passed = new Finding { Id = id, Kind = FindingKind.Finding, Status = FindingStatus.Ok };
            Assert.True(CheckNeeds.Judge(id, [passed], hanging).All(f => f.Status == FindingStatus.Unknown), id);
        }
    }

    /// <summary>The two notes on startup programs have no result while their part follows: neither passed nor unknown.</summary>
    [Fact]
    public void ChecksOfAFollowingPartSayNothingYet()
    {
        var pc = Complete(SamplePcs.All["nvidiaDesktop"]);
        pc = pc with
        {
            Following = ScanPart.OnlyNotes,
            Extras = pc.Extras! with { StartupPrograms = null, Protection = pc.Extras!.Protection! with { UnusualAutostarts = null } },
        };
        var results = Results(pc);
        Assert.DoesNotContain(StartupCountCheck.Id, results.Keys);
        Assert.DoesNotContain(UnusualAutostartCheck.Id, results.Keys);
        Assert.Contains(OverlaysCheck.Id, results.Keys);
    }

    private static Dictionary<string, Finding> Results(HardwareProfile pc)
    {
        using var fx = new EngineFixture();
        return new ScanService(CatalogData.Current, fx.Registry, fx.Bcd.CurrentValues, today: () => SamplePcs.Today).Evaluate(pc).ToDictionary(f => f.Key, StringComparer.Ordinal);
    }

    /// <summary>The sample PC with everything a scan reads on every PC, all of it well.</summary>
    private static HardwareProfile Complete(HardwareProfile pc) => pc with
    {
        Extras = pc.Extras! with
        {
            Nics = [new NicDetail("{1}", "Ethernet", "Realtek", "Ethernet", true, 1_000_000_000, 1000, "k", new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>())],
            NvmeLinks = [new NvmeLink("Samsung SSD 990 PRO 2TB", @"PCI\1", new PcieLink(4, 4, 4, 4), null)],
            PowerOverlay = Guid.Empty,
            Virtualization = new VirtualizationInfo(true, true, true),
            UnexpectedShutdowns = [],
            Stability = new StabilityData(),
            ProblemDevices = [],
            UsbDevices = [],
            Protection = new ProtectionInfo
            {
                Health = new SecurityHealth(ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good),
                Defender = new DefenderInfo(true, true, [], [], []), Updates = new UpdateHistoryInfo(SamplePcs.Today.AddDays(-10), null, null, null),
                Rescue = new RescueInfo(true, true, []), RemoteTools = [], UnusualAutostarts = [],
            },
        },
    };

    private static HardwareProfile Without(HardwareProfile p, string part, bool reading)
    {
        p = p with
        {
            ProbeErrors = new Dictionary<string, string> { [part] = reading ? "still being read" : "no answer" },
            StillReading = reading ? new HashSet<string> { part } : new HashSet<string>(),
        };
        var x = p.Extras!;
        HardwareProfile Extras(HardwareExtras extras) => p with { Extras = extras };
        HardwareProfile Protection(Func<ProtectionInfo, ProtectionInfo> change) => Extras(x with { Protection = change(x.Protection!) });
        return part switch
        {
            ScanPart.Elevation => p with { Elevation = null },
            ScanPart.Managed => p with { Managed = null },
            ScanPart.Cpu => p with { Cpu = null },
            ScanPart.Gpu => p with { Gpus = null },
            ScanPart.Memory => p with { Memory = null },
            ScanPart.Displays => p with { Displays = null },
            ScanPart.Firmware => p with { Firmware = null },
            ScanPart.Power => p with { Power = null },
            ScanPart.Storage => p with { Storage = null },
            ScanPart.Network => p with { Network = null },
            ScanPart.Software => p with { Software = null },
            ScanPart.System => p with { System = null },
            ScanPart.Battery => p with { Battery = null },
            ScanPart.AcpiTables => p with { Firmware = p.Firmware! with { Iommu = TriState.Unknown } },
            ScanPart.Nics => Extras(x with { Nics = [], MsiDevices = [] }),
            ScanPart.Agesa => Extras(x with { Agesa = null, AgesaSource = null }),
            ScanPart.Tpm => Extras(x with { TpmManufacturer = null }),
            ScanPart.Trim => Extras(x with { Trim = null }),
            ScanPart.SecureBoot => Extras(x with { SecureBootCerts = null }),
            ScanPart.PowerMode => Extras(x with { PowerOverlay = null }),
            ScanPart.Wifi => Extras(x with { Wifi = [] }),
            ScanPart.NvmeLinks => Extras(x with { NvmeLinks = [] }),
            ScanPart.Overlays => Extras(x with { RunningOverlays = [], OverlaysUnread = true }),
            ScanPart.Services => Extras(x with { ServicesPresent = new HashSet<string>() }),
            ScanPart.Nvidia => Extras(x with { Nvidia = null }),
            ScanPart.NvidiaDisplays => Extras(x with { Nvidia = x.Nvidia is { } n ? n with { Vrr = new Dictionary<string, NvidiaVrr>() } : null }),
            ScanPart.NvidiaDlss => Extras(x with { Nvidia = x.Nvidia is { } n ? n with { DlssOverrides = null } : null }),
            ScanPart.Programs => Extras(x with { Programs = [] }),
            ScanPart.Startup => Extras(x with { StartupPrograms = null }),
            ScanPart.Edge => Extras(x with { EdgeMicrosoftProfile = null }),
            ScanPart.DiskHealth => Extras(x with { DiskHealth = [], DiskHealthUnread = true }),
            ScanPart.Virtualization => Extras(x with { Virtualization = null }),
            ScanPart.EventLogs => Extras(x with { Stability = null, UnexpectedShutdowns = null }),
            ScanPart.Devices => Extras(x with { ProblemDevices = null }),
            ScanPart.Usb => Extras(x with { UsbDevices = null }),
            ScanPart.PowerHistory => Extras(x with { PowerHistory = null }),
            ScanPart.Throttle => Extras(x with { LastThrottle = null, PreviousThrottle = null, LastGameThrottle = null }),
            ScanPart.Msi => Extras(x with { MsiDevices = [] }),
            ScanPart.SecurityCenter => Protection(i => i with { Health = null }),
            ScanPart.Defender => Protection(i => i with { Defender = null }),
            ScanPart.Updates => Protection(i => i with { Updates = null }),
            ScanPart.Recovery => Protection(i => i with { Rescue = null }),
            ScanPart.DriveCopies => Protection(i => i with { Rescue = i.Rescue! with { Snapshots = null } }),
            ScanPart.RemoteTools => Protection(i => i with { RemoteTools = null }),
            ScanPart.UnusualAutostart => Protection(i => i with { UnusualAutostarts = null }),
            _ => throw new ArgumentOutOfRangeException(nameof(part), part, "say here what a scan without this part looks like"),
        };
    }
}
