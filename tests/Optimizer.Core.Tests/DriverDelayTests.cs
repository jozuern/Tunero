using Optimizer.Core.Activity;
using Optimizer.Core.Docs;
using Optimizer.Core.Measure;

namespace Optimizer.Core.Tests;

/// <summary>How long drivers hold up the processors: the kernel's events in, one row per driver out, and what is said about it.</summary>
public class DriverDelayTests
{
    /// <summary>One tick is a tenth of a microsecond, as the performance counter of today's PCs counts.</summary>
    private const long Frequency = 10_000_000;
    private const ulong Nvidia = 0xFFFFF80012340000, Network = 0xFFFFF80055550000;

    private static DriverDelayCollector Collector()
    {
        var c = new DriverDelayCollector(Frequency);
        c.Add(new KernelImage(Nvidia, 0x10000, @"\SystemRoot\System32\DriverStore\FileRepository\nv\nvlddmkm.sys"));
        c.Add(new KernelImage(Network, 0x8000, @"\SystemRoot\System32\drivers\ndis.sys"));
        return c;
    }

    private static DriverCall Dpc(double startUs, double lengthUs, ulong routine, int processor = 0) => Call(DriverCallKind.Dpc, startUs, lengthUs, routine, processor);

    private static DriverCall Isr(double startUs, double lengthUs, ulong routine, int processor = 0) => Call(DriverCallKind.Isr, startUs, lengthUs, routine, processor);

    private static DriverCall Call(DriverCallKind kind, double startUs, double lengthUs, ulong routine, int processor) =>
        new(kind, processor, (long)(startUs * 10), (long)((startUs + lengthUs) * 10), routine);

    private static DriverDelayResult Build(DriverDelayCollector c, TraceLoss loss = default, bool interrupted = false) =>
        c.Build(new DriverDelayRun(TimeSpan.FromSeconds(10), Processors: 4, loss, interrupted, ReadTime: TimeSpan.FromMilliseconds(40)),
            path => new DriverFile(path[(path.LastIndexOf('\\') + 1)..], path, path.Contains("nvlddmkm") ? "NVIDIA Kernel Mode Driver" : null, path.Contains("nvlddmkm") ? "NVIDIA Corporation" : null));

    [Fact]
    public void EachDriverHasItsCallsItsTimeAndItsLongestCall()
    {
        var c = Collector();
        c.Add(Dpc(1000, 50, Nvidia + 0x100));
        c.Add(Dpc(2000, 250, Nvidia + 0x200));
        c.Add(Isr(3000, 30, Nvidia + 0x300));
        c.Add(Dpc(4000, 20, Network + 0x7FFF, processor: 3));
        var r = Build(c);
        Assert.Equal(["nvlddmkm.sys", "ndis.sys"], r.Drivers.Select(d => d.File.Name));
        var nvidia = r.Drivers[0];
        Assert.Equal(("NVIDIA Kernel Mode Driver", "NVIDIA Corporation"), (nvidia.File.Description, nvidia.File.Vendor));
        Assert.Equal(new CallStats(2, 300, 250, 1), nvidia.Dpc);
        Assert.Equal(new CallStats(1, 30, 30, 1), nvidia.Isr);
        // 330 microseconds of the 40 processor seconds that passed.
        Assert.Equal(330 / 40e6, nvidia.ShareOfProcessorTime, 12);
        Assert.Equal((4, 2), (r.Calls, r.LongCalls));
        Assert.Equal(DriverDelayVerdict.SomeLonger, r.Verdict);
        Assert.Equal((nvidia, DriverCallKind.Dpc), r.Longest);
    }

    /// <summary>The driver the verdict names is the first row: too long before long, not the one that adds up to the most time.</summary>
    [Fact]
    public void TheDriverWithTheLongestCallTooLongComesFirst()
    {
        var c = Collector();
        const ulong kernel = 0xFFFFF80000100000, storage = 0xFFFFF80077770000;
        c.Add(new KernelImage(kernel, 0x10000, @"\SystemRoot\System32\ntoskrnl.exe"));
        c.Add(new KernelImage(storage, 0x8000, @"\SystemRoot\System32\drivers\storport.sys"));
        for (var i = 0; i < 50; i++) c.Add(Dpc(1000 + i * 200, 95, kernel + 1));
        c.Add(Dpc(20_000, 40, storage + 1));
        c.Add(Isr(21_000, 30, Nvidia + 1));
        c.Add(Dpc(22_000, 130, Network + 1));
        var r = Build(c);
        Assert.Equal(["ndis.sys", "nvlddmkm.sys", "ntoskrnl.exe", "storport.sys"], r.Drivers.Select(d => d.File.Name));
        Assert.Equal(r.Drivers[0], r.Longest!.Value.Driver);
    }

    /// <summary>A call that an interrupt broke into is not blamed for the interrupt, and only on its own processor.</summary>
    [Fact]
    public void AnInterruptInsideACallCountsForItsOwnDriver()
    {
        var c = Collector();
        // Windows logs a call when it ends, so the inner ones come first. Two of them follow each other inside the outer.
        c.Add(Isr(100, 10, Network + 1));
        c.Add(Isr(1010, 20, Network + 1));
        c.Add(Isr(1035, 5, Network + 1, processor: 1));
        c.Add(Isr(1050, 10, Network + 1));
        c.Add(Dpc(1000, 120, Nvidia + 1));
        var r = Build(c);
        Assert.Equal(new CallStats(1, 90, 90, 0), r.Drivers.Single(d => d.File.Name == "nvlddmkm.sys").Dpc);
        Assert.Equal(new CallStats(4, 45, 20, 0), r.Drivers.Single(d => d.File.Name == "ndis.sys").Isr);
        Assert.Equal(DriverDelayVerdict.WithinGuidance, r.Verdict);
    }

    [Fact]
    public void NestedInterruptsAreTakenOutOnce()
    {
        var c = Collector();
        c.Add(Isr(1020, 5, Network + 1));
        c.Add(Isr(1010, 20, Network + 2));
        c.Add(Dpc(1000, 60, Nvidia + 1));
        var r = Build(c);
        Assert.Equal(40, r.Drivers.Single(d => d.File.Name == "nvlddmkm.sys").Dpc.TotalUs, 6);
        Assert.Equal(20, r.Drivers.Single(d => d.File.Name == "ndis.sys").Isr.TotalUs, 6);
    }

    /// <summary>A long call with thousands of interrupts in it: what is remembered stays bounded and the time stays right.</summary>
    [Fact]
    public void ManyCallsDoNotPileUp()
    {
        var c = Collector();
        for (var i = 0; i < 50_000; i++) c.Add(Isr(10 + i * 10, 1, Network + 1));
        for (var i = 0; i < 1000; i++) c.Add(Isr(1_000_000 + i * 10, 1, Network + 1));
        c.Add(Dpc(999_990, 10_100, Nvidia + 1));
        var r = Build(c);
        Assert.Equal(9100, r.Drivers.Single(d => d.File.Name == "nvlddmkm.sys").Dpc.LongestUs, 3);
        Assert.Equal(51_000, r.Drivers.Single(d => d.File.Name == "ndis.sys").Isr.Count);
    }

    /// <summary>The limits are Microsoft's: 100 microseconds for a deferred call, 25 for an interrupt. Exactly that long is not longer.</summary>
    [Theory]
    [InlineData(DriverCallKind.Dpc, 100, 0)]
    [InlineData(DriverCallKind.Dpc, 100.1, 1)]
    [InlineData(DriverCallKind.Isr, 25, 0)]
    [InlineData(DriverCallKind.Isr, 25.1, 1)]
    public void LongIsWhatMicrosoftCallsLong(DriverCallKind kind, double length, int over)
    {
        var c = Collector();
        c.Add(Call(kind, 1000, length, Nvidia, 0));
        Assert.Equal(over, Build(c).LongCalls);
    }

    [Fact]
    public void AnAddressBelongsToTheImageAroundIt()
    {
        var c = Collector();
        c.Add(Dpc(1, 1, Nvidia));
        c.Add(Dpc(3, 1, Nvidia + 0xFFFF));
        c.Add(Dpc(5, 1, Nvidia + 0x10000));
        c.Add(Dpc(7, 1, Nvidia - 1));
        c.Add(Dpc(9, 1, 0));
        // A driver that Windows loads while the measurement runs is known too, also when its calls came first.
        c.Add(Dpc(11, 1, 0xFFFFF80099990010));
        c.Add(new KernelImage(0xFFFFF80099990000, 0x1000, @"\Device\HarddiskVolume3\Windows\System32\drivers\late.sys"));
        // A program's own files are in the list of images as well.
        c.Add(new KernelImage(0x7FF600000000, 0x1000, @"\Device\HarddiskVolume3\Windows\explorer.exe"));
        var r = Build(c);
        Assert.Equal(2, r.Drivers.Single(d => d.File.Name == "nvlddmkm.sys").Dpc.Count);
        Assert.Equal(1, r.Drivers.Single(d => d.File.Name == "late.sys").Dpc.Count);
        // What belongs to no image is said, not left out.
        Assert.Equal(3, r.Unassigned!.Dpc.Count);
        Assert.DoesNotContain(r.Drivers, d => d == r.Unassigned);
        Assert.Equal(6, r.Calls);
    }

    /// <summary>With events missing every sum is too low and the longest call may be the missing one: no numbers then, and the reason.</summary>
    [Fact]
    public void LostEventsGiveNoNumbers()
    {
        foreach (var (loss, interrupted, verdict) in new[]
                 {
                     (new TraceLoss(Events: 12, Buffers: 0), false, DriverDelayVerdict.EventsLost),
                     (new TraceLoss(Events: 0, Buffers: 1), false, DriverDelayVerdict.EventsLost),
                     (default, true, DriverDelayVerdict.Interrupted),
                 })
        {
            var c = Collector();
            c.Add(Dpc(1000, 500, Nvidia));
            var r = Build(c, loss, interrupted);
            Assert.Equal(verdict, r.Verdict);
            Assert.Empty(r.Drivers);
            Assert.Null(r.Longest);
            Assert.Null(r.Unassigned);
            foreach (var lang in DocStore.Languages)
            {
                var text = DriverDelayText.Verdict(r, lang);
                Assert.DoesNotContain("500", text);
                Assert.DoesNotContain("{", text);
            }
        }
        Assert.Contains("12", DriverDelayText.Verdict(Build(Collector(), new TraceLoss(12, 0)), "en"));
    }

    [Fact]
    public void TimesThatCannotBeRightGiveNoNumbers()
    {
        var c = Collector();
        c.Add(Dpc(1000, 50, Nvidia));
        c.Add(new DriverCall(DriverCallKind.Dpc, 0, Start: 5000, End: 4000, Nvidia));
        Assert.Equal((DriverDelayVerdict.Unreadable, 0), (Build(c).Verdict, Build(c).Drivers.Count));
        // An entry time in another clock than the event's.
        c = Collector();
        c.Add(new DriverCall(DriverCallKind.Dpc, 0, Start: 5, End: 900 * Frequency, Nvidia));
        Assert.Equal(DriverDelayVerdict.Unreadable, Build(c).Verdict);
        Assert.Equal(DriverDelayVerdict.NothingRecorded, Build(Collector()).Verdict);
    }

    [Fact]
    public void EveryResultHasItsWords()
    {
        var c = Collector();
        c.Add(Dpc(2000, 1250, Network + 5));
        c.Add(Dpc(9000, 20, Nvidia + 5));
        var longer = Build(c);
        Assert.Contains("1,250", DriverDelayText.Verdict(longer, "en"));
        Assert.Contains("1.250", DriverDelayText.Verdict(longer, "de"));
        Assert.Contains("ndis.sys", DriverDelayText.Verdict(longer, "en"));
        foreach (var lang in DocStore.Languages)
        {
            foreach (var verdict in Enum.GetValues<DriverDelayVerdict>()) Assert.True(Labels.Current.Has(lang, $"driverDelay.verdict.{verdict}"), $"{lang} {verdict}");
            foreach (var failure in Enum.GetValues<DriverDelayFailure>()) Assert.True(Labels.Current.Has(lang, $"driverDelay.failure.{failure}"), $"{lang} {failure}");
            // ndis.sys runs the drivers of network adapters: the file named is not always the one to look at.
            Assert.NotNull(DriverDelayText.Hosts(longer.Drivers[0], lang));
            Assert.Null(DriverDelayText.Hosts(longer.Drivers[1], lang));
            Assert.DoesNotContain("{", DriverDelayText.Cost(longer, lang));
            Assert.DoesNotContain("{", DriverDelayText.Report(longer, lang));
        }
        // 40 ms of 40 processor seconds.
        Assert.Contains("0.1 %", DriverDelayText.Cost(longer, "en"));
    }

    // ---------------- The kernel's bytes ----------------

    private static byte[] CallBytes(long start, ulong routine, int extra = 0) => [.. BitConverter.GetBytes(start), .. BitConverter.GetBytes(routine), .. new byte[extra]];

    [Theory]
    [InlineData(66, DriverCallKind.Dpc)]
    [InlineData(68, DriverCallKind.Dpc)]
    [InlineData(69, DriverCallKind.Dpc)]
    [InlineData(67, DriverCallKind.Isr)]
    [InlineData(50, DriverCallKind.Isr)]
    public void ACallIsReadFromItsEvent(int opcode, DriverCallKind kind)
    {
        var data = CallBytes(1234, Nvidia, extra: kind == DriverCallKind.Isr ? 8 : 0);
        Assert.Equal(new DriverCall(kind, 5, 1234, 2000, Nvidia), DriverCallPayload.Parse(data, opcode, pointer64: true, time: 2000, processor: 5));
        Assert.Null(DriverCallPayload.Parse(data.AsSpan(0, 15), opcode, true, 2000, 5));
        Assert.Null(DriverCallPayload.Parse(data, opcode, pointer64: false, 2000, 5));
    }

    [Theory]
    [InlineData(46)]
    [InlineData(51)]
    [InlineData(95)]
    public void OtherEventsOfTheClassAreNoCalls(int opcode) => Assert.Null(DriverCallPayload.Parse(CallBytes(1, Nvidia, 8), opcode, true, 2, 0));

    [Theory]
    [InlineData(10, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(2, false)]
    public void AnImageIsReadFromItsEvent(int opcode, bool read)
    {
        byte[] data = [.. BitConverter.GetBytes(Nvidia), .. BitConverter.GetBytes(0x10000UL), .. new byte[40], .. System.Text.Encoding.Unicode.GetBytes(@"\SystemRoot\a.sys" + "\0")];
        Assert.Equal(read ? new KernelImage(Nvidia, 0x10000, @"\SystemRoot\a.sys") : null, KernelImagePayload.Parse(data, opcode, pointer64: true));
        Assert.Null(KernelImagePayload.Parse(data.AsSpan(0, 56), opcode, true));
        // Without the closing zero: the name ends with the data.
        Assert.Equal(read ? @"\SystemRoot\a.sys" : null, KernelImagePayload.Parse(data.AsSpan(0, data.Length - 2), opcode, true)?.Path);
    }

    [Theory]
    [InlineData(@"\SystemRoot\System32\drivers\ndis.sys", @"C:\Windows\System32\drivers\ndis.sys")]
    [InlineData(@"\??\C:\Program Files\Vendor\driver.sys", @"C:\Program Files\Vendor\driver.sys")]
    [InlineData(@"\Device\HarddiskVolume3\Windows\System32\drivers\ndis.sys", @"C:\Windows\System32\drivers\ndis.sys")]
    [InlineData(@"\Windows\System32\ntoskrnl.exe", @"C:\Windows\System32\ntoskrnl.exe")]
    [InlineData(@"\Device\HarddiskVolume5\Vendor\driver.sys", @"\\?\GLOBALROOT\Device\HarddiskVolume5\Vendor\driver.sys")]
    [InlineData("ntoskrnl.exe", null)]
    [InlineData("", null)]
    public void TheKernelsPathIsAFileOnTheDrive(string kernel, string? file) => Assert.Equal(file, DriverFile.PathOf(kernel, @"C:\Windows"));

    /// <summary>A session a crash left behind is found by its process, for each kind of trace on its own; the one of a running copy stays.</summary>
    [Theory]
    [InlineData("Tunero driver delays 300", true)]
    [InlineData("Tunero driver delays 200", false)]
    [InlineData("Tunero driver delays 100", false)]
    [InlineData("Tunero disk activity 300", false)]
    [InlineData("Tunero driver delays", false)]
    public void ALeftOverSessionIsFoundByItsProcess(string session, bool stopped) =>
        Assert.Equal(stopped, KernelTraceSession.IsLeftover(session, DriverDelayMeasurement.SessionName, "Tunero driver delays 100", pid => pid is 100 or 200));

    [Theory]
    [InlineData(9)]
    [InlineData(61)]
    public async Task OnlyTenToSixtySeconds(int seconds) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => DriverDelayMeasurement.RunAsync(TimeSpan.FromSeconds(seconds)));
}

/// <summary>The kept measurements: the last ten, and nothing that has no numbers.</summary>
public sealed class DriverDelayHistoryTests : IDisposable
{
    private static readonly DateTimeOffset Day = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly string _folder = TestFolders.Create("driver-delays");

    public void Dispose() => TestFolders.Delete(_folder);

    private string File => Path.Combine(_folder, "driver-delays.json");

    private static DriverDelayEntry Entry(int calls) => new(Day.AddMinutes(calls), 10, calls, 1, 250.5, "ndis.sys");

    [Fact]
    public void TheLastTenAreKeptNewestFirst()
    {
        Assert.Empty(DriverDelayHistory.Load(_folder));
        for (var i = 1; i <= 12; i++) DriverDelayHistory.Add(_folder, Entry(i));
        Assert.Equal(Enumerable.Range(3, 10).Reverse(), DriverDelayHistory.Load(_folder).Select(e => e.Calls));
        Assert.Equal(Entry(12), DriverDelayHistory.Load(_folder)[0]);
    }

    /// <summary>
    /// Somebody has the file open while a new result is added: whether it can be kept or not, the earlier ones stay. They
    /// were gone when the file could not be read for a moment and could be written right after.
    /// </summary>
    [Fact]
    public async Task AFileInUseLosesNoEarlierMeasurement()
    {
        for (var i = 1; i <= 3; i++) DriverDelayHistory.Add(_folder, Entry(i));
        var other = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None);
        var adding = Task.Run(() => DriverDelayHistory.Add(_folder, Entry(4)));
        await Task.Delay(100);
        other.Dispose();
        var failed = await Record.ExceptionAsync(() => adding);
        Assert.True(failed is null or IOException, failed?.ToString());
        Assert.Equal(failed is null ? [4, 3, 2, 1] : [3, 2, 1], DriverDelayHistory.Load(_folder).Select(e => e.Calls));
    }

    [Fact]
    public void ADamagedEntryOnlyCostsItself()
    {
        System.IO.File.WriteAllText(File, """{ "Format": 1, "Results": [ { "Calls": "many" }, 5, null, { "Measured": "2026-12-27T12:00:00+00:00", "Seconds": 10, "Calls": 7, "LongCalls": 0, "LongestUs": 12, "Driver": "a.sys" } ] }""");
        Assert.Equal([7], DriverDelayHistory.Load(_folder).Select(e => e.Calls));
        System.IO.File.WriteAllText(File, "{");
        Assert.Empty(DriverDelayHistory.Load(_folder));
    }

    [Fact]
    public void OnlyAResultWithNumbersIsKept()
    {
        var run = new DriverDelayRun(TimeSpan.FromSeconds(10.02), 4, default, false, TimeSpan.Zero);
        Assert.Null(DriverDelayEntry.Of(new DriverDelayResult(run, DriverDelayVerdict.EventsLost, [], null, null, 5, 0), Day));
        var driver = new DriverDelay(new DriverFile("ndis.sys", "", null, null), new CallStats(9, 400, 250, 2), new CallStats(1, 5, 5, 0), 0.001);
        Assert.Equal(new DriverDelayEntry(Day, 10, 10, 2, 250, "ndis.sys"),
            DriverDelayEntry.Of(new DriverDelayResult(run, DriverDelayVerdict.SomeLonger, [driver], null, (driver, DriverCallKind.Dpc), 10, 2), Day));
    }
}
