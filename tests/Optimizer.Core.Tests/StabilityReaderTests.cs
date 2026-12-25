using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Stability;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>Saved events (Fixtures/events) in place of this PC's logs. Files with ".constructed" follow Windows' manifests and public reports, the others are real events without names.</summary>
internal sealed class FakeEventLog : IEventLog
{
    /// <summary>What a filter returns; a filter without an entry finds nothing.</summary>
    public Dictionary<string, List<LoggedEvent>> Results { get; } = [];
    public HashSet<string> Fails { get; } = [];
    public DateTime? Start { get; init; } = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    public IReadOnlyList<LoggedEvent> Read(string log, string filter, int max) =>
        Fails.Contains(filter) ? throw new System.ComponentModel.Win32Exception(5) : Results.TryGetValue(filter, out var events) ? events.Take(max).ToList() : [];

    /// <summary>The Application log begins at another time.</summary>
    public DateTime? ProgramsStart { get; init; }

    public DateTime? Oldest(string log) => log == "Application" && ProgramsStart is not null ? ProgramsStart : Start;

    public static LoggedEvent Load(string name) =>
        LoggedEvent.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "Optimizer.Core.Tests", "Fixtures", "events", name + ".xml"))) ?? throw new InvalidDataException(name);
}

public class StabilityReaderTests(ITestOutputHelper output)
{
    private static LoggedEvent E(string name) => FakeEventLog.Load(name);

    private static readonly DateTime At = new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    private static readonly StabilityDevices NoDevices = new(_ => null, () => [], null);

    [Fact]
    public void EverySavedEventIsReadable()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests", "Optimizer.Core.Tests", "Fixtures", "events")))
        {
            var e = LoggedEvent.Parse(File.ReadAllText(file));
            Assert.True(e is { Id: > 0, Provider.Length: > 0 } && e.Time.Kind == DateTimeKind.Utc, file);
        }
    }

    [Fact]
    public void FieldsAreFoundByNameAndByPlace()
    {
        var named = E("wer-1001-livekernelevent-141.constructed");
        var unnamed = E("wer-1001-livekernelevent-141-unnamed.constructed");
        Assert.Equal(("141", "141"), (named.Text("P1", 5), unnamed.Text("P1", 5)));
        Assert.Equal("nvlddmkm", E("userpnp-20003-nvidia").Text("ServiceName"));
        Assert.Equal(0x6b0, E("whea-17-pcie.constructed").Number("DeviceID"));
        Assert.Null(named.Text("Bucket", 0)); // there and empty
        Assert.Null(named.Text("NoSuchField", 3)); // an event with names is never read by place
    }

    /// <summary>A driver's text can hold characters XML forbids, and a program can write any name it likes into the log.</summary>
    [Fact]
    public void StrangeTextNeitherLosesAnEventNorReachesTheApp()
    {
        const string head = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='x'/><EventID>1</EventID><TimeCreated SystemTime='2026-12-20T18:00:00Z'/></System>";
        var e = LoggedEvent.Parse(head + "<EventData><Data>a&#x1;b&#x1F;c</Data></EventData></Event>")!;
        Assert.Equal("abc", LoggedEvent.Clean(e.Values[0]));
        Assert.Equal(100, LoggedEvent.Clean(new string('x', 5000))!.Length);
        Assert.Null(LoggedEvent.Clean(" \t"));
        Assert.Null(LoggedEvent.Parse("<Event"));
        Assert.Null(LoggedEvent.Parse("<!DOCTYPE x [<!ENTITY a 'b'>]>" + head + "</Event>"));
    }

    // ---------------- shutdowns ----------------

    private static LoggedEvent Shutdown(DateTime time, uint code) => E("kernel-power-41") with
    {
        Time = time, Named = new Dictionary<string, string> { ["BugcheckCode"] = code.ToString(System.Globalization.CultureInfo.InvariantCulture), ["PowerButtonTimestamp"] = "0" },
    };

    /// <summary>One blue screen writes event 41 and a crash report: it counts once, and the report has the code when 41 has none.</summary>
    [Fact]
    public void ABlueScreenCountsOnce()
    {
        var report = E("bugcheck-1001.constructed");
        foreach (var code in new uint[] { 0, 0x133 })
            Assert.Equal(new UnexpectedShutdown(report.Time.AddSeconds(-20), 0x133, false), Assert.Single(StabilityReader.Shutdowns([report, Shutdown(report.Time.AddSeconds(-20), code)])));
        // Another start than the report's keeps its own.
        Assert.Equal(new uint[] { 0, 0x133 }, StabilityReader.Shutdowns([report, Shutdown(report.Time.AddHours(5), 0)]).Select(s => s.BugcheckCode));
        // The power button stored as a Stop code is no crash.
        var held = Assert.Single(StabilityReader.Shutdowns([Shutdown(At, 0x1C8)]));
        Assert.Equal((true, false), (held.PowerButton, held.IsStopError));
    }

    // ---------------- hardware errors ----------------

    [Fact]
    public void HardwareErrorsKnowTheirPartAndDevice()
    {
        PciLocation? asked = null;
        var errors = StabilityReader.HardwareErrors(
            [E("whea-17-pcie.constructed"), E("whea-18-cpu-fatal.constructed"), E("whea-19-cpu-corrected.constructed"), E("whea-47-memory-corrected.constructed")],
            at => { asked = at; return new PciErrorDevice(at.Id, "PCI Express Root Port", ["GeForce RTX 5080"], PciUse.Graphics); });
        Assert.Equal([(HardwarePart.Processor, false), (HardwarePart.Processor, true), (HardwarePart.Memory, false), (HardwarePart.PciExpress, false)],
            errors.Select(e => (e.Part, e.Fatal)).Order());
        Assert.Equal(new PciLocation(0x8086, 0x06B0, 0, 0x1d, 0), asked);
        // The port is named by what is connected to it.
        Assert.Equal("GeForce RTX 5080", errors.Single(e => e.Part == HardwarePart.PciExpress).Device!.DisplayName);
        // A device that is gone keeps its ids.
        Assert.Equal("PCI 8086:06B0", Assert.Single(StabilityReader.HardwareErrors([E("whea-17-pcie.constructed")], _ => null)).Device!.DisplayName);
    }

    /// <summary>Every error Windows' manifest of the WHEA-Logger knows, also those a PC of today hardly writes: one that is not read is reported as "no errors".</summary>
    [Theory]
    [InlineData(HardwarePart.PciExpress, new[] { 16, 40 }, new[] { 17, 41 })]
    [InlineData(HardwarePart.Processor, new[] { 18, 20, 29 }, new[] { 19, 21, 28 })]
    [InlineData(HardwarePart.Memory, new[] { 22, 46, 48 }, new[] { 23, 47, 49 })]
    [InlineData(HardwarePart.Other, new[] { 1, 24, 26, 42, 44 }, new[] { 2, 25, 27, 43, 45 })]
    public void EveryHardwareErrorIsReadAndKnowsItsPart(HardwarePart part, int[] fatal, int[] corrected)
    {
        foreach (var id in fatal.Concat(corrected))
        {
            var error = Assert.Single(StabilityReader.HardwareErrors([E("whea-17-pcie.constructed") with { Id = id }], _ => null));
            Assert.Equal((part, fatal.Contains(id), part == HardwarePart.PciExpress), (error.Part, error.Fatal, error.Device is not null));
            string[] filters = [StabilityReader.FatalHardwareFilter, StabilityReader.CorrectedHardwareFilter, StabilityReader.CorrectedPcieFilter];
            var expected = fatal.Contains(id) ? 0 : part == HardwarePart.PciExpress ? 2 : 1;
            Assert.Equal([expected], Enumerable.Range(0, 3).Where(i => System.Text.RegularExpressions.Regex.IsMatch(filters[i], $@"EventID={id}\b")));
        }
    }

    // ---------------- graphics ----------------

    [Fact]
    public void GraphicsResetsComeFromWindowsAndFromLiveDumps()
    {
        var events = StabilityReader.GraphicsEvents([E("display-4101-amd.constructed")],
            [E("wer-1001-livekernelevent-117.constructed"), E("wer-1001-livekernelevent-1a8-hotkey.constructed"), E("wer-1001-livekernelevent-193.constructed"), E("wer-1001-appcrash")], [], []);
        // 193 is an internal report. The files of the samples share one name, so the second report of it does not count again.
        Assert.Equal([GraphicsEventKind.Reset, GraphicsEventKind.Reset], events.Select(e => e.Kind));
        Assert.Contains(events, e => e.Driver == "amdwddmg");
        Assert.Equal(GraphicsEventKind.ReportedByUser, Assert.Single(StabilityReader.GraphicsEvents([], [E("wer-1001-livekernelevent-1a8-hotkey.constructed")], [], [])).Kind);
    }

    /// <summary>Windows reports one dump again days later: once, at the time in the file's name.</summary>
    [Fact]
    public void ADumpReportedTwiceCountsOnceAtItsOwnTime()
    {
        var first = E("wer-1001-livekernelevent-141.constructed");
        var again = E("wer-1001-livekernelevent-141-unnamed.constructed") with { Time = first.Time.AddDays(3) };
        var dump = Assert.Single(StabilityReader.GraphicsEvents([], [first with { Time = first.Time.AddDays(2) }, again], [], []));
        Assert.Equal((GraphicsEventKind.EngineTimeout, "141"), (dump.Kind, dump.Code));
        Assert.Equal(new DateTime(2026, 12, 20, 19, 0, 0), dump.Time.ToLocalTime());
        // A dump older than the window that is only reported now.
        Assert.Empty(StabilityReader.GraphicsEvents([], [first with { Time = first.Time.AddDays(40) }], [], []));
    }

    [Fact]
    public void DriverErrorsOfAShutdownOrAnInstallAreLeftOut()
    {
        var error = E("nvlddmkm-153");
        var shutdown = E("user32-1074");
        IReadOnlyList<GraphicsEvent> Read(TimeSpan afterShutdown, params SystemChange[] changes) =>
            StabilityReader.GraphicsEvents([error with { Time = shutdown.Time + afterShutdown }], [], [shutdown], changes);
        Assert.Empty(Read(TimeSpan.FromSeconds(1)));
        Assert.Single(Read(TimeSpan.FromMinutes(20)));
        Assert.Single(Read(TimeSpan.FromMinutes(-1)));
        Assert.Empty(Read(TimeSpan.FromMinutes(20), new SystemChange(shutdown.Time.AddMinutes(15), SystemChangeKind.DriverInstall, "NVIDIA", null, true)));
        Assert.Single(Read(TimeSpan.FromMinutes(20), new SystemChange(shutdown.Time.AddMinutes(15), SystemChangeKind.DriverInstall, "Realtek")));
    }

    // ---------------- drives ----------------

    [Fact]
    public void DriveEventsKnowTheDiskOrTheVolume()
    {
        var events = StabilityReader.DriveEvents([E("disk-7.constructed"), E("disk-51.constructed"), E("disk-153"), E("disk-154.constructed"), E("storahci-129"), E("stornvme-11.constructed"),
            E("ntfs-55.constructed"), E("ntfs-98-full-chkdsk-needed.constructed"), E("ntfs-98-healthy")]);
        Assert.Equal([DriveEventKind.BadBlock, DriveEventKind.HardwareFailure, DriveEventKind.Retry, DriveEventKind.PagingError, DriveEventKind.ControllerReset, DriveEventKind.ControllerError,
            DriveEventKind.FileSystemDamage, DriveEventKind.FileSystemDamage], events.Select(e => e.Kind).Order());
        Assert.Equal(0, events.Single(e => e.Kind == DriveEventKind.Retry).Disk);
        Assert.Null(events.Single(e => e.Kind == DriveEventKind.ControllerReset).Disk);
        Assert.All(events.Where(e => e.Kind == DriveEventKind.FileSystemDamage), e => Assert.Equal("D:", e.Volume));
    }

    /// <summary>Windows could not repair the file system: this event calls the volume "VolumeId", the others "DriveName".</summary>
    [Theory]
    [InlineData("D:", "D:")]
    [InlineData(@"d:\\", "D:")]
    [InlineData(@"\\?\Volume{0a1b2c3d-0000-0000-0000-100000000000}", null)]
    public void AVolumeThatCannotBeRepairedIsDamaged(string volume, string? letter)
    {
        var e = E("ntfs-131.constructed");
        Assert.Equal("D:", e.Text("VolumeId"));
        var events = StabilityReader.DriveEvents([e with { Named = new Dictionary<string, string>(e.Named) { ["VolumeId"] = volume } }]);
        Assert.Equal(letter is null ? [] : [(DriveEventKind.FileSystemDamage, letter)], events.Select(d => (d.Kind, d.Volume)));
    }

    /// <summary>Request status 08 (no such device) and 0A (selection timeout): the drive was pulled out, nothing failed.</summary>
    [Theory]
    [InlineData(0x04, 1)]
    [InlineData(0x09, 1)]
    [InlineData(0x08, 0)]
    [InlineData(0x0A, 0)]
    public void ADriveThatWasRemovedHasNoError(byte status, int expected)
    {
        var e = E("disk-153");
        var binary = e.Binary.ToArray();
        Assert.Equal(0x04, binary[0x2A]);
        binary[0x2A] = status;
        Assert.Equal(expected, StabilityReader.DriveEvents([e with { Binary = binary }]).Count);
    }

    [Theory]
    [InlineData(@"\\?\Volume{0a1b2c3d-0000-0000-0000-100000000000}")]
    [InlineData("??")]
    public void VolumesWithoutALetterAreLeftOut(string name) =>
        Assert.Empty(StabilityReader.DriveEvents([E("ntfs-55.constructed") with { Named = new Dictionary<string, string> { ["DriveName"] = name } }]));

    // ---------------- programs, drivers, changes ----------------

    [Fact]
    public void ProgramFaultsAreNamedAndBackgroundOnesLeftOut()
    {
        var fault = Assert.Single(StabilityReader.ProgramFaults([E("application-error-1000"), E("application-hang-1002-quiesce")]));
        Assert.Equal(("ExampleGame.exe", false, "c0000005"), (fault.Program, fault.Hang, fault.Code));
    }

    /// <summary>By the policy's id, never by its name: "Microsoft Windows Driver Policy" is the blocklist in the log.</summary>
    [Fact]
    public void RefusedDriversGoByThePolicysId()
    {
        var refused = StabilityReader.RefusedDrivers([E("codeintegrity-3076-driver-policy.constructed"), E("codeintegrity-3077-driver-policy.constructed"), E("codeintegrity-3077-vulnerable-driver-blocklist.constructed")]);
        Assert.Equal([DriverRefusal.WouldBlock, DriverRefusal.Blocked, DriverRefusal.Vulnerable], refused.Select(d => d.Refusal).Order());
        Assert.Contains(refused, d => d.DisplayName == "Example product (ExampleOld.sys)");
        var foreign = E("codeintegrity-3077-driver-policy.constructed");
        Assert.Empty(StabilityReader.RefusedDrivers([foreign with { Named = new Dictionary<string, string>(foreign.Named) { ["PolicyGUID"] = "{0283ac0f-fff1-49ae-ada1-8a933130cad6}" } }]));

        var audit = E("codeintegrity-3099-driver-policy-audit");
        var enforced = audit with { Named = new Dictionary<string, string>(audit.Named) { ["PolicyGUID"] = "{8F9CB695-5D48-48D6-A329-7202B44607E3}" } };
        Assert.Null(StabilityReader.Stage([]));
        Assert.Equal(DriverPolicyStage.Evaluation, StabilityReader.Stage([audit]));
        Assert.Equal(DriverPolicyStage.Enforced, StabilityReader.Stage([audit with { Time = audit.Time.AddDays(-3) }, enforced]));
        Assert.Equal(DriverPolicyStage.Evaluation, StabilityReader.Stage([audit, enforced with { Time = audit.Time.AddDays(-3) }]));
    }

    [Fact]
    public void ChangesAreUpdatesAndDriversWithoutTheRoutine()
    {
        var changes = StabilityReader.Changes([E("windowsupdate-19-windows"), E("windowsupdate-19-driver"), E("windowsupdate-19-defender")], [], [E("kernel-pnp-400-net"), E("kernel-pnp-400-display-inbox")], [], null);
        Assert.Equal([(SystemChangeKind.WindowsUpdate, "KB5143899"), (SystemChangeKind.DriverInstall, "1126.31.50.603"), (SystemChangeKind.DriverInstall, null)],
            changes.OrderBy(c => c.Kind).ThenByDescending(c => c.Time).Select(c => (c.Kind, c.Code)));
        // What setup installed with a new Windows is no change anybody made; the update after it is one.
        Assert.Equal(SystemChangeKind.WindowsUpdate, Assert.Single(StabilityReader.Changes([E("windowsupdate-19-windows"), E("windowsupdate-19-driver")], [], [], [], E("windowsupdate-19-driver").Time.AddHours(-1))).Kind);
    }

    /// <summary>Windows Update's titles of drivers are for the update list: some hold the driver's date with a time of day.</summary>
    [Theory]
    [InlineData("Dell Inc. - Monitor - 1/27/2016 12:00:00 AM - 1.0.0.0", "Dell Inc., Monitor", "1.0.0.0")]
    [InlineData("NVIDIA - Display - 32.0.15.7652", "NVIDIA, Display", "32.0.15.7652")]
    [InlineData("Intel - net - 23.40.0.4", "Intel, net", "23.40.0.4")]
    [InlineData("Advanced Micro Devices, Inc. - System - 10/12/2022 12:00:00 AM - 5.12.0.44", "Advanced Micro Devices, Inc., System", "5.12.0.44")]
    [InlineData("Logitech Driver Update (2024.7.60.8851)", "Logitech Driver Update (2024.7.60.8851)", null)]
    public void ADriverOfWindowsUpdateHasAReadableName(string title, string subject, string? version)
    {
        var update = E("windowsupdate-19-driver");
        update = update with { Named = new Dictionary<string, string>(update.Named) { ["updateTitle"] = title } };
        var change = Assert.Single(StabilityReader.Changes([update], [], [], [], null));
        Assert.Equal((SystemChangeKind.DriverInstall, subject, version), (change.Kind, change.Subject, change.Code));
    }

    /// <summary>NVIDIA's driver is missing in the device log: its service entry and the install date of the driver in use are one install.</summary>
    [Fact]
    public void AGraphicsDriverInstallCountsOnce()
    {
        var service = E("userpnp-20003-nvidia") with { Time = DateTime.UtcNow.AddDays(-2) };
        var inUse = new SystemChange(service.Time.AddSeconds(2), SystemChangeKind.DriverInstall, "NVIDIA GeForce RTX 5080", "616.02", true);
        Assert.Equal(inUse, Assert.Single(StabilityReader.Changes([], [service], [], [inUse], null)));
        Assert.Equal(("NVIDIA", true), (Assert.Single(StabilityReader.Changes([], [service], [], [], null)) is var alone ? (alone.Subject, alone.Graphics) : default));
        // AMD's chipset services start with "amd" too and are no graphics driver.
        Assert.Empty(StabilityReader.Changes([], [service with { Named = new Dictionary<string, string> { ["ServiceName"] = "amdgpio2" } }], [], [], null));
    }

    // ---------------- the whole read ----------------

    /// <summary>A log that cannot be read leaves only its own part unknown, and unknown is never an empty list.</summary>
    [Fact]
    public void AFailedQueryLeavesOnlyItsPartUnknown()
    {
        var log = new FakeEventLog { Fails = { StabilityReader.DriveRetryFilter, StabilityReader.PolicyAuditFilter } };
        log.Results[StabilityReader.FatalHardwareFilter] = [E("whea-18-cpu-fatal.constructed")];
        var (shutdowns, data) = StabilityReader.Read(log, NoDevices);
        Assert.Empty(shutdowns!);
        Assert.Null(data!.DriveEvents);
        Assert.Null(data.RefusedDrivers);
        Assert.Single(data.HardwareErrors!);
        Assert.Empty(data.GraphicsEvents!);
        Assert.Empty(data.ProgramFaults!);
    }

    /// <summary>
    /// A PCI Express link, a graphics driver and a drive that write hundreds of errors a day, for eight days: the rare events
    /// from before are still there, and the lists say from when on they are whole.
    /// </summary>
    [Fact]
    public void AFloodHidesNothingAndMovesTheStartOfItsList()
    {
        var now = DateTime.UtcNow;
        List<LoggedEvent> Flood(string name) => [.. Enumerable.Range(0, 1200).Select(i => E(name) with { Time = now.AddMinutes(-i * 10) })];
        var serious = now.AddDays(-20);
        var log = new FakeEventLog();
        log.Results[StabilityReader.CorrectedPcieFilter] = Flood("whea-17-pcie.constructed");
        log.Results[StabilityReader.FatalHardwareFilter] = [E("whea-18-cpu-fatal.constructed") with { Time = serious }];
        log.Results[StabilityReader.GraphicsDriverFilter] = Flood("nvlddmkm-153");
        log.Results[StabilityReader.GraphicsResetFilter] = [E("display-4101-nvidia.constructed") with { Time = serious }];
        log.Results[StabilityReader.DriveRetryFilter] = Flood("disk-153");
        log.Results[StabilityReader.DriveDefectFilter] = [E("disk-7.constructed") with { Time = serious }];
        log.Results[StabilityReader.PolicyAuditFilter] = Flood("codeintegrity-3076-driver-policy.constructed");
        log.Results[StabilityReader.PolicyBlockFilter] = [E("codeintegrity-3077-driver-policy.constructed") with { Time = serious }];
        var data = StabilityReader.Read(log, NoDevices).Data!;

        Assert.Equal((serious, true), (data.HardwareErrors![^1].Time, data.HardwareErrors[^1].Fatal));
        Assert.Equal((serious, GraphicsEventKind.Reset), (data.GraphicsEvents![^1].Time, data.GraphicsEvents[^1].Kind));
        Assert.Equal((serious, DriveEventKind.BadBlock), (data.DriveEvents![^1].Time, data.DriveEvents[^1].Kind));
        Assert.Equal((serious, DriverRefusal.Blocked), (data.RefusedDrivers![^1].Time, data.RefusedDrivers[^1].Refusal));

        var from = now.AddMinutes(-(StabilityReader.MostEvents - 1) * 10);
        Assert.Equal((from, from), (data.HardwareErrorsFrom, data.GraphicsEventsFrom));
        Assert.Equal((null, null), (data.ShutdownsFrom, data.ProgramFaultsFrom));
        Assert.Equal(from, data.StartOf(data.ShutdownsFrom, data.HardwareErrorsFrom));
        Assert.Equal(data.Since, data.StartOf(data.ShutdownsFrom));
        Assert.Null((data with { Since = null }).StartOf(from));
    }

    [Fact]
    public void AQueryThatHangsIsUnknownAndHoldsNothingUp()
    {
        var limit = StabilityReader.TimeLimit;
        using var release = new ManualResetEventSlim();
        try
        {
            // The others answer at once, but on a busy PC they wait for a thread first: 300 ms were too short for that.
            StabilityReader.TimeLimit = TimeSpan.FromSeconds(3);
            var (shutdowns, data) = StabilityReader.Read(new FakeEventLog(), NoDevices with { GraphicsDrivers = () => { release.Wait(TimeSpan.FromSeconds(20)); return []; } });
            Assert.NotNull(shutdowns);
            Assert.NotNull(data!.Changes); // the driver in use is one of three sources
        }
        finally
        {
            release.Set();
            StabilityReader.TimeLimit = limit;
        }
    }

    /// <summary>Event 98 says "healthy" at every start, so all of them are read only when one does not, and the newest per drive counts.</summary>
    [Fact]
    public void ARepairedVolumeIsHealthyAgain()
    {
        var damaged = E("ntfs-98-full-chkdsk-needed.constructed");
        var healthy = E("ntfs-98-healthy") with { Named = new Dictionary<string, string> { ["DriveName"] = "D:", ["CorruptionActionState"] = "0" }, Time = damaged.Time.AddDays(1) };
        var log = new FakeEventLog();
        log.Results[StabilityReader.VolumeDamageFilter] = [damaged];
        log.Results[StabilityReader.VolumeStateFilter] = [damaged];
        Assert.Single(StabilityReader.Read(log, NoDevices).Data!.DriveEvents!);
        log.Results[StabilityReader.VolumeStateFilter] = [healthy, damaged];
        Assert.Empty(StabilityReader.Read(log, NoDevices).Data!.DriveEvents!);
    }

    [Fact]
    public void TheLogStartIsAtMostTheWindow()
    {
        var recent = DateTime.UtcNow.AddDays(-4);
        Assert.Equal(recent, StabilityReader.Read(new FakeEventLog { Start = recent }, NoDevices).Data!.Since);
        Assert.Equal(30, (DateTime.UtcNow - StabilityReader.Read(new FakeEventLog(), NoDevices).Data!.Since!.Value).TotalDays, 1);
        Assert.Null(StabilityReader.Read(new FakeEventLog { Start = null }, NoDevices).Data!.Since);
        // The clock was set back after the log began (Windows' setup does it): an event from before "the start" is in the log too.
        var log = new FakeEventLog { Start = recent };
        log.Results[StabilityReader.ShutdownFilter] = [Shutdown(recent.AddHours(-9), 0)];
        Assert.Equal(recent.AddHours(-9), StabilityReader.Read(log, NoDevices).Data!.Since);
    }

    /// <summary>The Application log ran full after five days: what comes from it says nothing about the time before, however far the System log goes back.</summary>
    [Fact]
    public void TheProgramsLogHasItsOwnStart()
    {
        var recent = DateTime.UtcNow.AddDays(-5);
        var data = StabilityReader.Read(new FakeEventLog { ProgramsStart = recent }, NoDevices).Data!;
        Assert.Equal(30, (DateTime.UtcNow - data.Since!.Value).TotalDays, 1);
        Assert.Equal((recent, null, null), (data.ProgramLogFrom, data.ProgramFaultsFrom, data.GraphicsEventsFrom));
        // A log that begins a moment later than the other, as on a new Windows, is no gap; an event of its own from before counts.
        Assert.Null(StabilityReader.Read(new FakeEventLog { Start = recent, ProgramsStart = recent.AddHours(2) }, NoDevices).Data!.ProgramLogFrom);
        Assert.Null(StabilityReader.Read(new FakeEventLog(), NoDevices).Data!.ProgramLogFrom);
        var log = new FakeEventLog { ProgramsStart = recent };
        log.Results[StabilityReader.ProgramFilter] = [E("wer-1001-appcrash") with { Time = recent.AddDays(-3) }];
        Assert.Equal(recent.AddDays(-3), StabilityReader.Read(log, NoDevices).Data!.ProgramLogFrom);
    }

    /// <summary>The filters are valid and the logs open for this account on a real Windows (read only); prints what it found and how long it took.</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public void ReadsThisPcsLogs()
    {
        var log = new WindowsEventLog();
        foreach (var (name, channel, filter) in new[]
        {
            ("System", "System", StabilityReader.ShutdownFilter), ("hardware, fatal", "System", StabilityReader.FatalHardwareFilter),
            ("hardware, corrected", "System", StabilityReader.CorrectedHardwareFilter), ("PCI Express, corrected", "System", StabilityReader.CorrectedPcieFilter),
            ("graphics resets", "System", StabilityReader.GraphicsResetFilter), ("graphics driver", "System", StabilityReader.GraphicsDriverFilter),
            ("drive defects", "System", StabilityReader.DriveDefectFilter), ("drive controllers", "System", StabilityReader.DriveControllerFilter),
            ("drive retries", "System", StabilityReader.DriveRetryFilter), ("drive paging", "System", StabilityReader.DrivePagingFilter), ("file system", "System", StabilityReader.FileSystemFilter), ("volume damage", "System", StabilityReader.VolumeDamageFilter),
            ("volume state", "System", StabilityReader.VolumeStateFilter), ("updates", "System", StabilityReader.UpdateFilter), ("installs", "System", StabilityReader.ServiceInstallFilter),
            ("live dumps", "Application", StabilityReader.LiveDumpFilter), ("programs", "Application", StabilityReader.ProgramFilter),
            ("drivers", "Microsoft-Windows-Kernel-PnP/Configuration", StabilityReader.DeviceInstallFilter),
            ("policy", "Microsoft-Windows-CodeIntegrity/Operational", StabilityReader.PolicyBlockFilter), ("policy audit", "Microsoft-Windows-CodeIntegrity/Operational", StabilityReader.PolicyAuditFilter), ("policy stage", "Microsoft-Windows-CodeIntegrity/Operational", StabilityReader.PolicyStageFilter),
        })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var events = log.Read(channel, filter, 1000);
            output.WriteLine($"{name}: {events.Count} events, {watch.Elapsed.TotalMilliseconds:0.0} ms");
        }
        for (var i = 0; i < 3; i++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (shutdowns, data) = StabilityReader.Read(log, SystemDevices.Create());
            output.WriteLine($"all: {watch.Elapsed.TotalMilliseconds:0.0} ms, since {data!.Since:u}, {shutdowns!.Count} shutdowns, {data.GraphicsEvents!.Count} graphics, {data.DriveEvents!.Count} drives, "
                             + $"{data.ProgramFaults!.Count} programs, stage {data.PolicyStage}, {data.HardwareErrors!.Count} hardware, {data.RefusedDrivers!.Count} drivers");
            if (i == 0) foreach (var c in data.Changes!) output.WriteLine($"  {c.Time:u} {c.Kind} {c.Subject} {c.Code} {c.Graphics}");
        }
        var devices = System.Diagnostics.Stopwatch.StartNew();
        var problems = ProblemDevices.Read();
        output.WriteLine($"problem devices: {problems.Count} in {devices.Elapsed.TotalMilliseconds:0.0} ms");
        foreach (var d in problems) output.WriteLine($"  {d.Code} {d.Use} {d.DisplayName}");
        Assert.Throws<System.ComponentModel.Win32Exception>(() => log.Read("No such log", "*", 1));
    }
}
