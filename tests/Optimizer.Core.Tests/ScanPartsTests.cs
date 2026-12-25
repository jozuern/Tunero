using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;
using Optimizer.Core.Stability;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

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

    /// <summary>--scan-hangs takes the name CONTRIBUTING gives, and says when there is no such part.</summary>
    [Fact]
    public void APartIsFoundByItsNameHereOrInTheLog()
    {
        Assert.Equal([ScanPart.EventLogs, ScanPart.EventLogs, ScanPart.Storage], new[] { "EventLogs", "event logs", "storage" }.Select(ScanPart.Named));
        Assert.Contains("EventLogs", Assert.Throws<ArgumentException>(() => ScanPart.Named("Event log")).Message, StringComparison.Ordinal);
    }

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
        var shown = again.Now(first: false);
        Assert.Contains("previous read", shown.Errors[ScanPart.Storage], StringComparison.Ordinal);

        // It answers after all: the new scan reads for itself then, since something may have changed in between.
        stuck.Answer();
        await again.NextAsync(shown, Patience).WaitAsync(Soon);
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

    /// <summary>Every sample PC as a whole scan reads it, and what the checks say about it.</summary>
    private static readonly Lazy<List<(string Name, HardwareProfile Pc, Dictionary<string, Finding> Results)>> Whole = new(() =>
        [.. SamplePcs.All.Concat(SamplePcs.Troubled).Select(x => (x.Key, Complete(x.Value))).Select(x => (x.Key, x.Item2, Results(x.Item2)))]);

    /// <summary>
    /// The sample PCs with one part missing. What a check still says is what it says with the part: the same status, variant,
    /// rating, fix and values. What it no longer says is not solved but not read, and what is unknown now says that it is
    /// still being read. A failure here names the part its check needs in CheckNeeds.
    /// </summary>
    [Theory]
    [MemberData(nameof(Parts))]
    public void WithoutAPartNothingIsInvented(string part)
    {
        foreach (var (name, pc, with) in Whole.Value)
        {
            var partial = Without(pc, part, reading: true);
            var without = Results(partial);
            foreach (var f in without.Values)
            {
                var before = with.GetValueOrDefault(f.Key);
                if (f.Status != FindingStatus.Unknown)
                    Assert.True(before is not null && Told(before, f) is null, $"{name} without {part}: {f.Key} says {f.Status} {f.Variant}, with it {before?.Status.ToString() ?? "nothing"} {before?.Variant} ({(before is null ? "" : Told(before, f))})");
                else if (before?.Status != FindingStatus.Unknown)
                    Assert.True(f.StillReading, $"{name} without {part}: {f.Key} is unknown and does not say that it is still being read");
            }
            foreach (var f in with.Values.Where(f => !without.ContainsKey(f.Key)))
                Assert.True(CheckNeeds.IsMissing(f.Id, partial), $"{name} without {part}: {f.Key} is gone, and it would count as solved");
            Assert.All(Results(Without(pc, part, reading: false)).Values, f => Assert.False(f.StillReading));
            // Whatever hangs, most of the result is there. Only what decides whether this is a laptop or a virtual machine holds more of it back.
            var (known, all) = (without.Values.Count(f => f.Status != FindingStatus.Unknown), with.Values.Count(f => f.Status != FindingStatus.Unknown));
            Assert.True(known > (part == ScanPart.System ? all / 3 : all / 2), $"{name} without {part}: {known} of {all}");
        }
    }

    /// <summary>
    /// Names and places a page uses where it has them (the board, its key for the BIOS): without their part it says less.
    /// Whether the PC is a laptop is none of them, it decides which steps a page shows.
    /// </summary>
    private static readonly string[] OnlyNames = [.. CommonParams.Names.Except([CommonParams.Laptop])];

    /// <summary>The first thing <paramref name="now"/> says differently, null when there is none.</summary>
    private static string? Told(Finding before, Finding now)
    {
        if (before.Status != now.Status) return "status";
        if (before.Variant != now.Variant) return "variant";
        if (before.Impact != now.Impact || before.Critical != now.Critical || before.Severity != now.Severity) return "rating";
        if (before.Fix?.Id != now.Fix?.Id) return "fix";
        return before.Params.Keys.Union(now.Params.Keys).FirstOrDefault(name =>
        {
            var (old, value) = (before.Params.GetValueOrDefault(name, ""), now.Params.GetValueOrDefault(name, ""));
            return old != value && !(OnlyNames.Contains(name) && value.Length == 0) && name != CommonParams.EncryptionUnknown
                && !(name == CommonParams.Laptop && !PageAsksForLaptop(now));
        });
    }

    private static bool PageAsksForLaptop(Finding f)
    {
        string Page(string laptop) => DocStore.RenderFinding(DocStore.Get(f.Id, "en")!, f with { Params = new Dictionary<string, string>(f.Params) { [CommonParams.Laptop] = laptop } }, Labels.Current);
        return Page("yes") != Page("");
    }

    /// <summary>The checks above are only worth what the sample PCs show: each check speaks about one of them at least.</summary>
    [Fact]
    public void TheSamplePcsReachEveryCheck()
    {
        var reached = Whole.Value.SelectMany(x => x.Results.Values).Where(f => f.Status != FindingStatus.Unknown).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(FindingEngine.CreateChecks(null).SelectMany(c => c.DocIds).Except(reached));
    }

    /// <summary>Checks that need no part of the scan.</summary>
    private static readonly string[] NeedNothing = [RestartPendingCheck.Id];

    /// <summary>
    /// A check that is missing in CheckNeeds would pass, or be silent, while its part hangs. Name there what it cannot do
    /// without; one that reads nothing of the scan goes into the list above.
    /// </summary>
    [Fact]
    public void EveryCheckSaysWhatItNeeds()
    {
        HardwareProfile Hanging(params IEnumerable<string> parts) => new()
        {
            Os = SamplePcs.All["olderPc"].Os, Extras = new HardwareExtras(),
            ProbeErrors = parts.ToDictionary(p => p, _ => "no answer"),
        };
        foreach (var check in FindingEngine.CreateChecks(null))
            foreach (var id in check.DocIds.Except(NeedNothing))
            {
                var passed = new Finding { Id = id, Kind = FindingKind.Finding, Status = FindingStatus.Ok };
                Assert.True(CheckNeeds.Judge(id, [passed], Hanging(All)).All(f => f.Status == FindingStatus.Unknown), id);
                // A virtual machine shows hardware that is not its own, so without this part nobody knows what they judge.
                if (check is IPhysicalHardwareCheck) Assert.True(CheckNeeds.IsMissing(id, Hanging(ScanPart.System)), id);
            }
    }

    /// <summary>
    /// The first start saves the profile that fits the PC best, for good. A part that can change the choice decides it, or a
    /// family PC whose programs did not come in time stays a gaming PC.
    /// </summary>
    [Theory]
    [MemberData(nameof(Parts))]
    public void APartThatChangesTheProfileDecidesIt(string part)
    {
        string? Fits(HardwareProfile pc, IEnumerable<Finding> findings) => CatalogData.Current.Profiles.Suggest(FactsBuilder.Build(pc, [.. findings], CatalogData.Current, null))?.Id;
        // Slow only because of its drive: with little memory the memory alone would decide.
        var hardDisk = Complete(SamplePcs.All["olderPc"] with { Memory = SamplePcs.All["olderPc"].Memory! with { TotalBytes = 16L << 30 } });
        foreach (var (name, pc, with) in Whole.Value.Append(("olderPc with 16 GB", hardDisk, Results(hardDisk))))
        {
            var partial = Without(pc, part, reading: true);
            var (fits, without) = (Fits(pc, with.Values), Fits(partial, Results(partial).Values));
            Assert.True(fits == without || ScanPart.DecideProfile.Contains(part), $"{name} without {part}: {without}, with it {fits}");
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
        // What another tool left behind counts only where no other program does the job.
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", "dword", "1");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Policies\Microsoft\WindowsFirewall\PublicProfile", "EnableFirewall", "dword", "0");
        var leftovers = LeftoverReads.From(fx.Engine) with { HostsFile = () => "" };
        return new ScanService(CatalogData.Current, fx.Registry, fx.Bcd.CurrentValues, today: () => SamplePcs.Today, leftovers: leftovers)
            .Evaluate(pc).ToDictionary(f => f.Key, StringComparer.Ordinal);
    }

    /// <summary>The sample PC with everything a scan reads on every PC; what the PC does not say itself is well.</summary>
    private static HardwareProfile Complete(HardwareProfile pc)
    {
        var x = pc.Extras!;
        return pc with
        {
            Elevation = pc.Elevation ?? SamplePcs.Elevated,
            Managed = pc.Managed ?? SamplePcs.Unmanaged,
            Extras = x with
            {
                Nics = x.Nics.Count > 0 || x.Wifi.Count > 0 ? x.Nics
                    : [new NicDetail("{1}", "Ethernet", "Realtek", "Ethernet", true, 1_000_000_000, 1000, "k", new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>())],
                NvmeLinks = x.NvmeLinks.Count > 0 ? x.NvmeLinks : [new NvmeLink("Samsung SSD 990 PRO 2TB", @"PCI\1", new PcieLink(4, 4, 4, 4), null)],
                PowerOverlay = x.PowerOverlay ?? Guid.Empty,
                Virtualization = x.Virtualization ?? new VirtualizationInfo(true, true, true),
                UnexpectedShutdowns = x.UnexpectedShutdowns ?? [],
                Stability = x.Stability ?? new StabilityData(),
                ProblemDevices = x.ProblemDevices ?? [],
                UsbDevices = x.UsbDevices ?? [],
                Protection = x.Protection ?? new ProtectionInfo
                {
                    Health = new SecurityHealth(ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good),
                    Defender = new DefenderInfo(true, true, [], [], []), Updates = new UpdateHistoryInfo(SamplePcs.Today.AddDays(-10), null, null, null),
                    Rescue = new RescueInfo(true, true, []), RemoteTools = [], UnusualAutostarts = [],
                },
            },
        };
    }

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
