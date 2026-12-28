using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Stability;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>What the event logs and the device manager say, judged: when it is a note, when a problem, and what the page says to it.</summary>
public class StabilityCheckTests
{
    /// <summary>Noon of a day some days ago, local time: the rules count per day of the user's calendar.</summary>
    private static DateTime Day(int daysAgo, double minutes = 0) => DateTime.Today.AddDays(-daysAgo).AddHours(12).AddMinutes(minutes).ToUniversalTime();

    private static readonly StabilityData Quiet = new()
    {
        Since = DateTime.UtcNow.AddDays(-30), HardwareErrors = [], GraphicsEvents = [], DriveEvents = [], ProgramFaults = [], RefusedDrivers = [], Changes = [],
    };

    private static HardwareProfile Pc(StabilityData? data, IReadOnlyList<UnexpectedShutdown>? shutdowns = null, IReadOnlyList<OwnChange>? changes = null, IReadOnlyList<ProblemDevice>? devices = null) => new()
    {
        Os = TestData.Os(),
        Extras = new HardwareExtras { Stability = data, UnexpectedShutdowns = shutdowns ?? [], OwnChanges = changes, ProblemDevices = devices },
        Storage = new StorageInfo(
            [new PhysicalDisk(0, "Samsung SSD 990 PRO", DiskMedia.Ssd, DiskBus.Nvme, 1_000_000_000_000, DiskHealthStatus.Healthy, false), new PhysicalDisk(1, "USB stick", DiskMedia.Ssd, DiskBus.Usb, 64_000_000_000, DiskHealthStatus.Healthy, false)],
            [new Volume(@"C:\", "", 900_000_000_000, 500_000_000_000, 0, true), new Volume(@"E:\", "", 60_000_000_000, 1, 1, false)]),
    };

    private static Finding Check(IFindingCheck check, HardwareProfile pc)
    {
        var f = One(check, pc);
        AssertRenders(f);
        Assert.Equal([Effect.Stability], f.Effects.Count == 0 ? [Effect.Stability] : f.Effects); // never part of the gaming score
        return f;
    }

    private static string Page(Finding f, string lang = "en") => DocStore.RenderFinding(DocStore.Get(f.Id, lang)!, f, Labels.Current);

    public static TheoryData<IFindingCheck> LogChecks() => [new HardwareErrorCheck(), new GraphicsResetCheck(), new StorageErrorCheck(), new DriverPolicyCheck()];

    [Theory]
    [MemberData(nameof(LogChecks))]
    public void AnUnreadLogIsUnknownAndAQuietOnePasses(IFindingCheck check)
    {
        Assert.Equal(FindingStatus.Unknown, Check(check, Pc(null)).Status);
        Assert.Equal(FindingStatus.Unknown, Check(check, Pc(new StabilityData())).Status);
        Assert.Equal(FindingStatus.Unknown, Check(check, new HardwareProfile { Os = TestData.Os() }).Status);
        var quiet = Check(check, Pc(Quiet));
        Assert.Equal((FindingStatus.Ok, null), (quiet.Status, quiet.Variant));
    }

    /// <summary>
    /// These checks look back over a month: what was repaired today still reads like yesterday. The newest sign tells a fault
    /// that is over from one that came back.
    /// </summary>
    [Fact]
    public void AResultThatLooksBackKnowsItsNewestSign()
    {
        DateTime? Newest(IFindingCheck check, StabilityData data, IReadOnlyList<UnexpectedShutdown>? shutdowns = null) => Check(check, Pc(data, shutdowns)).LastSign;
        Assert.Equal(Day(3), Newest(new HardwareErrorCheck(), Quiet with { HardwareErrors = [Error(HardwarePart.Processor, 9), Error(HardwarePart.Processor, 3)] }));
        Assert.Equal(Day(2), Newest(new GraphicsResetCheck(), Quiet with { GraphicsEvents = [Reset(2), Reset(5), Reset(8)] }));
        Assert.Equal(Day(4), Newest(new StorageErrorCheck(), Quiet with { DriveEvents = [new(Day(4), DriveEventKind.BadBlock, 0), new(Day(6), DriveEventKind.BadBlock, 0)] }));
        Assert.Equal(Day(1), Newest(new DriverPolicyCheck(), Quiet with { RefusedDrivers = [new(Day(7), "Old.sys", null, DriverRefusal.Blocked), new(Day(1), "Old.sys", null, DriverRefusal.Blocked)] }));
        Assert.Equal(Day(2), Newest(new UnexpectedRestartCheck(), Quiet, [Stop(0x124, 2), Stop(0x124, 6)]));
        Assert.All(new IFindingCheck[] { new HardwareErrorCheck(), new GraphicsResetCheck(), new StorageErrorCheck(), new DriverPolicyCheck(), new UnexpectedRestartCheck() }, c => Assert.Null(Newest(c, Quiet)));
        // A device that does not work is seen as it is now.
        Assert.Null(Check(new ProblemDeviceCheck(), Pc(Quiet, devices: [Device("PCI\\VEN_8086&DEV_15F3", null, DeviceUse.Network, 28)])).LastSign);
    }

    // ---------------- hardware errors ----------------

    private static HardwareError Error(HardwarePart part, int daysAgo, bool fatal = false, PciErrorDevice? device = null, double minutes = 0) => new(Day(daysAgo, minutes), part, fatal, device);

    [Fact]
    public void CorrectedErrorsCountFatalOnesDoNotHaveTo()
    {
        Finding Of(IReadOnlyList<UnexpectedShutdown>? shutdowns, params HardwareError[] errors) => Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = errors }, shutdowns));
        Assert.Equal((FindingStatus.Problem, "processor", "yes"), (Of(null, Error(HardwarePart.Processor, 3, fatal: true)) is var f ? (f.Status, f.Variant, f.Params["fatal"]) : default));
        var one = Of(null, Error(HardwarePart.Memory, 3));
        Assert.Equal((FindingStatus.Info, "memory", 1), (one.Status, one.Variant, one.Impact));
        Assert.Contains("reported an error", Page(one), StringComparison.Ordinal);
        Assert.Equal(FindingStatus.Info, Of(null, Error(HardwarePart.Processor, 3), Error(HardwarePart.Processor, 9)).Status);
        Assert.Equal(FindingStatus.Problem, Of(null, Error(HardwarePart.Processor, 3), Error(HardwarePart.Processor, 9), Error(HardwarePart.Processor, 12)).Status);
        // One on the day the PC went off says more.
        Assert.Equal(FindingStatus.Problem, Of([new UnexpectedShutdown(Day(3, 200), 0, false)], Error(HardwarePart.Processor, 3)).Status);
        Assert.Equal(FindingStatus.Info, Of([new UnexpectedShutdown(Day(5), 0, false)], Error(HardwarePart.Processor, 3)).Status);
    }

    [Fact]
    public void PciExpressErrorsNeedManyOrACompanion()
    {
        var card = new PciErrorDevice("1022:1483", "PCI Express Root Port", ["GeForce RTX 5080"], PciUse.Graphics);
        HardwareError[] Errors(int perDay) => Enumerable.Range(0, perDay).Select(i => Error(HardwarePart.PciExpress, 2, device: card, minutes: i)).ToArray();
        var few = Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = Errors(9) }));
        Assert.Equal((FindingStatus.Ok, "yes"), (few.Status, few.Params["few"]));
        var many = Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = Errors(10) }));
        Assert.Equal((FindingStatus.Info, "pcie", "GeForce RTX 5080"), (many.Status, many.Variant, many.Params["device"]));
        var both = Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = Errors(10), GraphicsEvents = [new GraphicsEvent(Day(8), GraphicsEventKind.Reset, "nvlddmkm", "4101")] }));
        Assert.Equal(FindingStatus.Problem, both.Status);
    }

    /// <summary>One fatal error is a problem whatever part reports it, and the page is the one of that part.</summary>
    [Fact]
    public void AFatalErrorOfAnyPartIsAProblem()
    {
        var card = new PciErrorDevice("1022:1483", "PCI Express Root Port", ["GeForce RTX 5080"], PciUse.Graphics);
        Finding Of(params HardwareError[] errors) => Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = errors }));
        string? Value(Finding f, string label) => f.Facts.FirstOrDefault(x => x.LabelKey == label) is { } fact ? Labels.Current.Value("en", fact.Value) : null;

        var link = Of(Error(HardwarePart.PciExpress, 3, fatal: true, card), Error(HardwarePart.PciExpress, 4, device: card),
            Error(HardwarePart.Processor, 1), Error(HardwarePart.Processor, 2), Error(HardwarePart.Processor, 3));
        Assert.Equal((FindingStatus.Problem, "pcie", "yes", "GeForce RTX 5080"), (link.Status, link.Variant, link.Params["fatal"], link.Params["device"]));
        Assert.StartsWith("GeForce RTX 5080, once, on ", Value(link, "fact.fatalPcieErrors"), StringComparison.Ordinal);
        Assert.StartsWith("GeForce RTX 5080, once, on ", Value(link, "fact.pcieErrors"), StringComparison.Ordinal);

        var unnamed = Of(Error(HardwarePart.Other, 3, fatal: true));
        Assert.Equal((FindingStatus.Problem, "other"), (unnamed.Status, unnamed.Variant));
        Assert.StartsWith("Another or an unnamed part, once, on ", Value(unnamed, "fact.fatalErrors"), StringComparison.Ordinal);
        Assert.Contains("mdsched.exe", Page(unnamed), StringComparison.Ordinal);
        // Corrected ones of a part nobody names say too little for more than a note.
        Assert.Equal((FindingStatus.Info, "other"), (Of([.. Enumerable.Range(1, 9).Select(d => Error(HardwarePart.Other, d))]) is var many ? (many.Status, many.Variant) : default));
    }

    /// <summary>
    /// Of a flood only the newest events were read: what lies before is not "0 in the days before your changes", and their
    /// number is a least one.
    /// </summary>
    [Fact]
    public void AListThatWasCutOffSaysNothingAboutTheTimeBefore()
    {
        var card = new PciErrorDevice("1022:1483", "PCI Express Root Port", ["GeForce RTX 5080"], PciUse.Graphics);
        HardwareError[] flood = [.. Enumerable.Range(0, StabilityReader.MostEvents).Select(i => Error(HardwarePart.PciExpress, 1 + i % 10, device: card, minutes: i % 600))];
        OwnChange[] changes = [new(Day(10), "x", false)];
        var data = Quiet with { HardwareErrors = flood, HardwareErrorsFrom = Day(10), GraphicsEvents = [Reset(2)], GraphicsEventsFrom = Day(12), Changes = [new SystemChange(Day(9), SystemChangeKind.DriverInstall, "NVIDIA", "616.02", true)] };
        var errors = Check(new HardwareErrorCheck(), Pc(data, changes: changes));
        Assert.DoesNotContain(errors.Facts, f => f.LabelKey == "fact.sinceOwnChanges");
        Assert.Equal("1000+", errors.Params["count"]);
        Assert.Contains("1000+ times", Labels.Current.Value("en", errors.Facts.Single(f => f.LabelKey == "fact.pcieErrors").Value), StringComparison.Ordinal);
        Assert.Contains(Check(new HardwareErrorCheck(), Pc(data with { HardwareErrors = flood[..900], HardwareErrorsFrom = null }, changes: changes)).Facts, f => f.LabelKey == "fact.sinceOwnChanges");

        var resets = Check(new GraphicsResetCheck(), Pc(data, changes: changes));
        Assert.Equal("", resets.Params["sinceDriver"]);
        Assert.DoesNotContain(resets.Facts, f => f.LabelKey == "fact.sinceOwnChanges");
        Assert.NotEqual("", Check(new GraphicsResetCheck(), Pc(data with { GraphicsEventsFrom = null }, changes: changes)).Params["sinceDriver"]);

        // The live dumps come from the Application log, which can begin later than the other one.
        resets = Check(new GraphicsResetCheck(), Pc(data with { GraphicsEventsFrom = null, ProgramLogFrom = Day(12) }, changes: changes));
        Assert.Equal("", resets.Params["sinceDriver"]);
        Assert.DoesNotContain(resets.Facts, f => f.LabelKey == "fact.sinceOwnChanges");

        var update = Quiet with { Changes = [new SystemChange(Day(8), SystemChangeKind.WindowsUpdate, "Update", "KB1")] };
        bool Installed(StabilityData d) => Check(new UnexpectedRestartCheck(), Pc(d, [Stop(0x116, 2), Stop(0x116, 6)])).Params["installed"] == "yes";
        Assert.True(Installed(update));
        Assert.False(Installed(update with { ShutdownsFrom = Day(6) }));
    }

    /// <summary>The page says which card to seat again: the one that made the result, not another with more errors that alone pass.</summary>
    [Fact]
    public void ThePciExpressDeviceNamedIsTheOneThatDecided()
    {
        var card = new PciErrorDevice("1022:1483", "PCI Express Root Port", ["GeForce RTX 5080"], PciUse.Graphics);
        var network = new PciErrorDevice("8086:15F3", "Ethernet Controller", [], PciUse.Other);
        HardwareError[] burst = [.. Enumerable.Range(0, 12).Select(i => Error(HardwarePart.PciExpress, 2, device: card, minutes: i))];
        HardwareError[] spread = [.. Enumerable.Range(0, 40).Select(i => Error(HardwarePart.PciExpress, 5 + i % 10, device: network, minutes: i))];
        var f = Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = [.. burst, .. spread], GraphicsEvents = [Reset(8)] }));
        Assert.Equal((FindingStatus.Problem, "pcie", "GeForce RTX 5080"), (f.Status, f.Variant, f.Params["device"]));
        // Of two that are equally bad, the one with more errors.
        HardwareError[] more = [.. Enumerable.Range(0, 20).Select(i => Error(HardwarePart.PciExpress, 3, device: network, minutes: i))];
        Assert.Equal("Ethernet Controller", Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = [.. burst, .. more] })).Params["device"]);
    }

    // ---------------- graphics ----------------

    private static GraphicsEvent Reset(int daysAgo, double minutes = 0, GraphicsEventKind kind = GraphicsEventKind.Reset) => new(Day(daysAgo, minutes), kind, "nvlddmkm", "4101");

    [Fact]
    public void OneResetIsANoteRepeatedOnesAProblem()
    {
        Finding Of(params GraphicsEvent[] events) => Check(new GraphicsResetCheck(), Pc(Quiet with { GraphicsEvents = events }));
        var one = Of(Reset(3), Reset(3, 0.5, GraphicsEventKind.DriverError), Reset(3, 1.5, GraphicsEventKind.EngineTimeout));
        Assert.Equal((FindingStatus.Info, "resets", "1"), (one.Status, one.Variant, one.Params["count"]));
        Assert.Equal(FindingStatus.Info, Of(Reset(3), Reset(9)).Status);
        Assert.Equal(FindingStatus.Problem, Of(Reset(3), Reset(3, 60)).Status);
        Assert.Equal(FindingStatus.Problem, Of(Reset(3), Reset(9), Reset(20)).Status);
        // What the user asked for says that the screen was black, not that Windows had to act.
        Assert.Equal(FindingStatus.Ok, Of(Reset(3, 0, GraphicsEventKind.ReportedByUser)).Status);
    }

    /// <summary>NVIDIA does not say what its events mean: a single one passes, many stay a note, and together with a crash they count.</summary>
    [Fact]
    public void TheDriversOwnErrorsAloneAreNeverAProblem()
    {
        GraphicsEvent[] errors = [.. Enumerable.Range(1, 9).Select(d => Reset(d, 0, GraphicsEventKind.DriverError))];
        Finding Of(StabilityData data, IReadOnlyList<UnexpectedShutdown>? shutdowns = null) => Check(new GraphicsResetCheck(), Pc(data, shutdowns));
        Assert.Equal(FindingStatus.Ok, Of(Quiet with { GraphicsEvents = errors[..1] }).Status);
        var many = Of(Quiet with { GraphicsEvents = errors });
        Assert.Equal((FindingStatus.Info, "driverErrors"), (many.Status, many.Variant));
        var crash = Of(Quiet with { GraphicsEvents = errors[..1], ProgramFaults = [new ProgramFault(Day(1, 1), "Game.exe", false)] });
        Assert.Equal((FindingStatus.Info, "resets"), (crash.Status, crash.Variant));
        Assert.Equal(FindingStatus.Problem, Of(Quiet with { GraphicsEvents = errors[..1] }, [new UnexpectedShutdown(Day(1, 3), 0, false)]).Status);
    }

    [Fact]
    public void TheDriverIsASuspectOnlyWhenItWasQuietBefore()
    {
        SystemChange driver = new(Day(10), SystemChangeKind.DriverInstall, "GeForce RTX 5080", "616.02", true);
        Finding Of(DateTime? since, params GraphicsEvent[] events) => Check(new GraphicsResetCheck(), Pc(Quiet with { Since = since, GraphicsEvents = events, Changes = [driver] }));
        var after = Of(Quiet.Since, Reset(2), Reset(5), Reset(8));
        Assert.Contains("It began after the graphics driver of", Page(after), StringComparison.Ordinal);
        Assert.Contains("Das ist ein Hinweis, kein Beweis", Page(after, "de"), StringComparison.Ordinal);
        Assert.Contains(after.Facts, f => f.LabelKey == "fact.gpuDriverInstalled" && f.Value.StartsWith("GeForce RTX 5080 616.02, ", StringComparison.Ordinal));
        Assert.Empty(Of(Quiet.Since, Reset(2), Reset(15)).Params["sinceDriver"]);
        Assert.Empty(Of(Day(12), Reset(2)).Params["sinceDriver"]); // the log began two days before the driver
    }

    // ---------------- drives ----------------

    [Fact]
    public void ABadSectorCountsOnceOnADriveInsideThePc()
    {
        Finding Of(params DriveEvent[] events) => Check(new StorageErrorCheck(), Pc(Quiet with { DriveEvents = events }));
        var inside = Of(new DriveEvent(Day(3), DriveEventKind.BadBlock, 0));
        Assert.Equal((FindingStatus.Problem, "defect", 4, "Samsung SSD 990 PRO (C:)"), (inside.Status, inside.Variant, inside.Impact, inside.Params["disk"]));
        Assert.Equal((FindingStatus.Info, "defect"), (Of(new DriveEvent(Day(3), DriveEventKind.BadBlock, 1)) is var usb ? (usb.Status, usb.Variant) : default));
        Assert.Equal((FindingStatus.Info, "7"), (Of(new DriveEvent(Day(3), DriveEventKind.HardwareFailure, 7)) is var gone ? (gone.Status, gone.Params["disk"]) : default));
        var damage = Of(new DriveEvent(Day(3), DriveEventKind.FileSystemDamage, null, "C:"));
        Assert.Equal((FindingStatus.Problem, "fileSystem"), (damage.Status, damage.Variant));
        Assert.Contains("chkdsk C: /scan", Page(damage), StringComparison.Ordinal);
        Assert.Equal(FindingStatus.Info, Of(new DriveEvent(Day(3), DriveEventKind.FileSystemDamage, null, "E:")).Status);
        // The commands are for the drive that made it a problem, not for the USB stick with the newer entry.
        var both = Of(new DriveEvent(Day(1), DriveEventKind.FileSystemDamage, null, "E:"), new DriveEvent(Day(3), DriveEventKind.FileSystemDamage, null, "C:"));
        Assert.Equal((FindingStatus.Problem, "C:", "C:, E:"), (both.Status, both.Params["volume"], both.Params["disk"]));
        // A volume that is gone cannot be checked, and a paging error is also written without any harm.
        Assert.Equal(FindingStatus.Ok, Of(new DriveEvent(Day(3), DriveEventKind.FileSystemDamage, null, "X:"), new DriveEvent(Day(3), DriveEventKind.PagingError, 0), new DriveEvent(Day(3), DriveEventKind.FileSystemScan, null, "C:")).Status);
    }

    [Fact]
    public void LateAnswersCountWhenTheyRepeat()
    {
        Finding Of(IReadOnlyList<UnexpectedShutdown>? shutdowns, params DriveEvent[] events) => Check(new StorageErrorCheck(), Pc(Quiet with { DriveEvents = events }, shutdowns));
        DriveEvent Late(DriveEventKind kind, int daysAgo, double minutes = 0, int? disk = 0) => new(Day(daysAgo, minutes), kind, kind == DriveEventKind.Retry ? disk : null);
        // One hiccup writes a reset and a retry in the same second (seen on a real PC): it passes, and the page says so.
        var once = Of(null, Late(DriveEventKind.ControllerReset, 3), Late(DriveEventKind.Retry, 3));
        Assert.Equal((FindingStatus.Ok, "yes"), (once.Status, once.Params["few"]));
        Assert.Equal((FindingStatus.Info, "timeouts"), (Of(null, Late(DriveEventKind.ControllerReset, 3), Late(DriveEventKind.ControllerReset, 9)) is var two ? (two.Status, two.Variant) : default));
        Assert.Equal(FindingStatus.Problem, Of(null, Late(DriveEventKind.ControllerReset, 3), Late(DriveEventKind.ControllerReset, 3, 30)).Status);
        Assert.Equal(FindingStatus.Problem, Of(null, [.. Enumerable.Range(1, 5).Select(d => Late(DriveEventKind.Retry, d))]).Status);
        Assert.Equal(FindingStatus.Info, Of(null, [.. Enumerable.Range(1, 5).Select(m => Late(DriveEventKind.Retry, 2, m * 5))]).Status);
        Assert.Equal(FindingStatus.Ok, Of(null, [.. Enumerable.Range(1, 9).Select(d => Late(DriveEventKind.Retry, d, disk: 1))]).Status); // a USB stick
        Assert.Equal((FindingStatus.Problem, "yes"), (Of([new UnexpectedShutdown(Day(3, 2), 0, false)], Late(DriveEventKind.Retry, 3)) is var off ? (off.Status, off.Params["beforeShutdown"]) : default));
    }

    /// <summary>
    /// Seen on a real PC: six resets, three of them with a retry in the same second. The summary said 9, the list below it 6
    /// and 3. A moment counts once, everywhere, and each one is listed with all that Windows wrote about it.
    /// </summary>
    [Fact]
    public void ALateAnswerCountsOnceAndIsListed()
    {
        DriveEvent Reset(int daysAgo, double minutes = 0) => new(Day(daysAgo, minutes), DriveEventKind.ControllerReset);
        DriveEvent Retry(int daysAgo, int disk = 0) => new(Day(daysAgo), DriveEventKind.Retry, disk);
        Finding Of(params DriveEvent[] events) => Check(new StorageErrorCheck(), Pc(Quiet with { DriveEvents = events }));
        string[] Values(Finding f, string label) => [.. f.Facts.Where(x => x.LabelKey == label).Select(x => Labels.Current.Value("en", x.Value))];
        var late = Of(Reset(6), Retry(6), Reset(3), Reset(3, 700), Retry(3), Reset(2), Reset(2, 130), Reset(1), Retry(1));
        Assert.Equal(("timeouts", "6"), (late.Variant, late.Params["count"]));
        Assert.Equal(["6"], Values(late, "fact.driveResets"));
        var log = Values(late, "fact.driveLog");
        Assert.Equal(6, log.Length);
        Assert.Equal($"{StabilityFacts.Time(Day(1))}: connection to the drive reset, read or write tried again", log[0]);
        Assert.EndsWith(": connection to the drive reset", log[1], StringComparison.Ordinal);
        Assert.Equal(2, Page(late).Split("**Logged by Windows:**").Length);
        // No second number beside it, unless another drive is behind it.
        Assert.Empty(Values(late, "fact.driveRetries"));
        Assert.Equal(2, Values(Of(Reset(1), Reset(2), Reset(3), Retry(2), Retry(4, disk: 1)), "fact.driveRetries").Length);
        // A drive that fails all day fills no page.
        var many = Of([.. Enumerable.Range(0, 50).Select(i => Reset(2, i * 10))]);
        Assert.Equal((StorageErrorCheck.Listed, "20"), (Values(many, "fact.driveLog").Length, Values(many, "fact.moreEntries").Single()));
        Assert.Equal("50", many.Params["count"]);
        Assert.Contains("zurückgesetzt", Page(late, "de"), StringComparison.Ordinal);
    }

    /// <summary>Windows names the drive that answered late in its retries: the row, the title and the page say which one it is.</summary>
    [Fact]
    public void ALateDriveIsNamed()
    {
        Finding Of(params DriveEvent[] events) => Check(new StorageErrorCheck(), Pc(Quiet with { DriveEvents = events }));
        DriveEvent Reset(int daysAgo) => new(Day(daysAgo), DriveEventKind.ControllerReset);
        var late = Of(Reset(1), Reset(2), Reset(3), new DriveEvent(Day(2), DriveEventKind.Retry, 0), new DriveEvent(Day(4), DriveEventKind.Retry, 1));
        Assert.Equal((FindingStatus.Problem, "timeouts", "Samsung SSD 990 PRO (C:)"), (late.Status, late.Variant, late.Subject));
        Assert.Contains("Samsung SSD 990 PRO (C:)", Page(late), StringComparison.Ordinal);
        // Resets name only the controller: no drive is guessed.
        var unnamed = Of(Reset(1), Reset(2), Reset(3));
        Assert.Equal((FindingStatus.Problem, "timeouts", null), (unnamed.Status, unnamed.Variant, unnamed.Subject));
        Assert.DoesNotContain("Samsung", Page(unnamed), StringComparison.Ordinal);
        Assert.Null(Of().Subject);
        // Ignored with 1.8.5, which did not name it: it stays ignored.
        Assert.Equal(["A.storageErrors|@Problem"], new[] { late, unnamed }.Select(IgnoredResults.Key).Distinct());
    }

    // ---------------- drivers and devices ----------------

    [Fact]
    public void ABlockedDriverIsAProblemOneThatWillBeANote()
    {
        Finding Of(params RefusedDriver[] drivers) => Check(new DriverPolicyCheck(), Pc(Quiet with { RefusedDrivers = drivers, PolicyStage = DriverPolicyStage.Evaluation }));
        RefusedDriver D(DriverRefusal r, string file = "Old.sys", int daysAgo = 2) => new(Day(daysAgo), file, "Old wheel", r);
        Assert.Equal((FindingStatus.Info, "later"), (Of(D(DriverRefusal.WouldBlock), D(DriverRefusal.WouldBlock, daysAgo: 5)) is var later ? (later.Status, later.Variant) : default));
        // First noted, then blocked: the newest entry of the driver counts.
        var blocked = Of(D(DriverRefusal.Blocked), D(DriverRefusal.WouldBlock, daysAgo: 20), D(DriverRefusal.Vulnerable, "Ring0.sys"));
        Assert.Equal((FindingStatus.Problem, "blocked", "Old.sys", "1"), (blocked.Status, blocked.Variant, blocked.Params["names"], blocked.Params["drivers"]));
        Assert.Equal(3, blocked.Facts.Count); // two drivers and the stage
        Assert.Equal((FindingStatus.Info, "vulnerable"), (Of(D(DriverRefusal.Vulnerable)) is var hole ? (hole.Status, hole.Variant) : default));
    }

    private static ProblemDevice Device(string id, string? name, DeviceUse use, int code) => new(id, name, use, code, ProblemDevices.IdsOf(id));

    [Fact]
    public void DevicesEverybodyNeedsAreAProblemTheRestANote()
    {
        Finding Of(params ProblemDevice[] devices) => Check(new ProblemDeviceCheck(), Pc(Quiet, devices: devices));
        Assert.Equal(FindingStatus.Unknown, Check(new ProblemDeviceCheck(), Pc(Quiet)).Status);
        Assert.Equal(FindingStatus.Ok, Of().Status);
        var network = Of(Device(@"PCI\VEN_8086&DEV_15F3&SUBSYS_1\3&1", "Ethernet Controller", DeviceUse.Network, 28), Device(@"ACPI\AMDI0052\0", null, DeviceUse.Other, 28));
        Assert.Equal((FindingStatus.Problem, "noDriver", "Ethernet Controller (PCI 8086:15F3), +1", "2"), (network.Status, network.Variant, network.Params["names"], network.Params["count"]));
        Assert.Contains("Ethernet Controller (PCI 8086:15F3): kein Treiber installiert (Code 28)", Page(network, "de"), StringComparison.Ordinal);
        Assert.Contains("ACPI AMDI0052: no driver installed (code 28)", Page(network), StringComparison.Ordinal);
        Assert.Equal((FindingStatus.Info, "failed"), (Of(Device(@"ACPI\X\0", "Board device", DeviceUse.Other, 10)) is var other ? (other.Status, other.Variant) : default));
        var virtualSound = Of(Device(@"ROOT\MEDIA\0000", "Virtual sound card", DeviceUse.Sound, 39));
        Assert.Equal((FindingStatus.Info, "yes"), (virtualSound.Status, virtualSound.Params["virtual"]));
        Assert.Contains("code 43", Page(Of(Device(@"USB\VID_0BDA&PID_8771\1", "Bluetooth stick", DeviceUse.Bluetooth, 43))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(22, false)] // turned off on purpose
    [InlineData(45, false)] // not connected
    [InlineData(14, false)] // waits for a restart
    [InlineData(0, false)]
    [InlineData(28, true)]
    [InlineData(43, true)]
    [InlineData(52, true)]
    public void OnlyFaultsAreListed(int code, bool fault) => Assert.Equal(fault, ProblemDevices.IsFault(code));

    [Theory]
    [InlineData(null, @"PCI\VEN_8086&DEV_15F3&CC_0200", DeviceUse.Network)]
    [InlineData(null, @"PCI\CC_0403", DeviceUse.Sound)]
    [InlineData(null, @"PCI\VEN_1022&CC_1080", DeviceUse.Other)]
    [InlineData(null, @"USB\Class_e0&SubClass_01&Prot_01", DeviceUse.Bluetooth)]
    [InlineData(null, @"ACPI\AMDI0052", DeviceUse.Other)]
    [InlineData("4d36e96c-e325-11ce-bfc1-08002be10318", @"USB\VID_1234&PID_5678", DeviceUse.Sound)]
    public void ADeviceWithoutADriverIsKnownByItsBusClass(string? setupClass, string id, DeviceUse use) =>
        Assert.Equal(use, ProblemDevices.UseOf(setupClass is null ? null : new Guid(setupClass), [id]));

    [Theory]
    [InlineData(@"PCI\VEN_8086&DEV_15F3&SUBSYS_87D21043&REV_03\3&11583659&0&FE", "PCI 8086:15F3")]
    [InlineData(@"USB\VID_0bda&PID_8771\00E04C239987", "USB 0BDA:8771")]
    [InlineData(@"HDAUDIO\FUNC_01&VEN_10EC&DEV_0897&SUBSYS_1\5&1", "HDAUDIO 10EC:0897")]
    [InlineData(@"ROOT\MEDIA\0000", null)]
    public void DevicesAreIdentifiedByMakerAndNumber(string id, string? ids) => Assert.Equal(ids, ProblemDevices.IdsOf(id));

    // ---------------- Stop codes ----------------

    private static UnexpectedShutdown Stop(uint code, int daysAgo) => new(Day(daysAgo), code, false);

    [Fact]
    public void EveryStopCodeIsNamedAndTheStepsFitTheArea()
    {
        var graphics = Check(new UnexpectedRestartCheck(), Pc(Quiet, [Stop(0x116, 1), Stop(0x116, 4), Stop(0x119, 9)]));
        Assert.Equal(["0x00000116 VIDEO_TDR_FAILURE", "0x00000119 VIDEO_SCHEDULER_INTERNAL_ERROR"],
            graphics.Facts.Where(f => f.LabelKey == "fact.stopCode").Select(f => Labels.Current.Value("en", f.Value).Split(',')[0]));
        var page = Page(graphics);
        Assert.Contains("VIDEO_TDR_FAILURE, 2 times, last on", page, StringComparison.Ordinal);
        Assert.Contains("1. Install the latest graphics driver", page, StringComparison.Ordinal);
        Assert.DoesNotContain("point to different parts", page, StringComparison.Ordinal);
        Assert.Contains("1. Installiere den neuesten Grafiktreiber", Page(graphics, "de"), StringComparison.Ordinal);

        // Codes of different parts: the memory first.
        var mixed = Page(Check(new UnexpectedRestartCheck(), Pc(Quiet, [Stop(0x116, 1), Stop(0x7A, 4)])));
        Assert.Contains("point to different parts", mixed, StringComparison.Ordinal);
        Assert.True(mixed.IndexOf("memory profile", StringComparison.Ordinal) < mixed.IndexOf("mdsched.exe", StringComparison.Ordinal));

        // A code the table does not know keeps the general steps.
        var unknown = Page(Check(new UnexpectedRestartCheck(), Pc(Quiet, [Stop(0xDEAD, 1)])));
        Assert.Contains("Look up the Stop error code 0x0000DEAD", unknown, StringComparison.Ordinal);
        Assert.DoesNotContain("What the Stop codes say", unknown, StringComparison.Ordinal);
    }

    private static readonly SystemInfo Laptop = new("LENOVO", "82L5", [10], HasBattery: true, LidPresent: true, HypervisorPresent: false);

    /// <summary>The page as the window shows it: with the values every result gets from the PC (<see cref="CommonParams"/>).</summary>
    private static string PageOn(HardwareProfile pc, Finding f, string lang = "en") =>
        Page(f with { Params = CommonParams.Under(CommonParams.For(pc, CatalogData.Current), f.Params) }, lang);

    /// <summary>
    /// The recovery key stood first although the first BIOS step was the fourth: a driver update asks for no key. It belongs
    /// right before the first step that changes something in the BIOS, also for a code the table does not know.
    /// </summary>
    [Theory]
    [InlineData(0x9F, "Open Device Manager", "newer BIOS")]
    [InlineData(0x124, null, "Turn off all overclocking")]
    [InlineData(0xDEAD, "Look up the Stop error code", "Turn off overclocking")]
    public void TheRecoveryKeyStandsRightBeforeTheFirstBiosStep(int code, string? before, string bios)
    {
        var pc = Pc(Quiet, [Stop((uint)code, 1)]);
        var steps = PageOn(pc, Check(new UnexpectedRestartCheck(), pc)).Split('\n').Where(l => l.StartsWith("1. ", StringComparison.Ordinal)).ToList();
        var key = steps.FindIndex(l => l.Contains("ecovery key", StringComparison.Ordinal));
        Assert.True(key >= 0, "no step about the recovery key");
        Assert.Contains(bios, steps[key + 1], StringComparison.Ordinal);
        Assert.DoesNotContain(steps.Take(key), l => l.Contains("BIOS", StringComparison.Ordinal) || l.Contains("overclocking", StringComparison.Ordinal));
        if (before is null) Assert.Equal(0, key);
        else Assert.Contains(before, steps[0], StringComparison.Ordinal);
    }

    /// <summary>A code without a step in the BIOS says nothing about the key.</summary>
    [Fact]
    public void WithoutABiosStepNobodyLooksForTheRecoveryKey()
    {
        var pc = Pc(Quiet, [Stop(0xD1, 1)]);
        Assert.DoesNotContain("ecovery key", PageOn(pc, Check(new UnexpectedRestartCheck(), pc)), StringComparison.Ordinal);
    }

    /// <summary>"Check the wattage of the power supply" and "turn off XMP" are for desktops; a laptop has a charger, a battery and a fan full of dust.</summary>
    [Theory]
    [InlineData("en", "power supply has", "XMP", "repair shop")]
    [InlineData("de", "ob das Netzteil genug", "XMP", "Werkstatt")]
    public void ALaptopThatSwitchesOffGetsStepsForALaptop(string lang, string supply, string profile, string shop)
    {
        var events = new[] { new UnexpectedShutdown(Day(2), 0, false), new UnexpectedShutdown(Day(5), 0, false) };
        var desktop = Pc(Quiet, events);
        var laptop = desktop with { System = Laptop };
        string Steps(HardwareProfile pc) => PageOn(pc, Check(new UnexpectedRestartCheck(), pc), lang);
        Assert.Contains(supply, Steps(desktop), StringComparison.Ordinal);
        // The shop is the last step there, after what anybody can try.
        Assert.True(Steps(desktop) is var tower && tower.LastIndexOf(shop, StringComparison.Ordinal) > tower.IndexOf(supply, StringComparison.Ordinal));
        var page = Steps(laptop);
        Assert.Contains(shop, page, StringComparison.Ordinal);
        Assert.All([supply, profile, lang == "en" ? "ecovery key" : "iederherstellungsschlüssel"], s => Assert.DoesNotContain(s, page, StringComparison.Ordinal));
        // The files come before anything is tried.
        Assert.All([page, tower], p => Assert.True(p.IndexOf(lang == "en" ? "Back up" : "Sichere", StringComparison.Ordinal) is > 0 and var backup && backup < p.IndexOf(shop, StringComparison.Ordinal)));

        // The same for the steps of a Stop code: no wattage to check, the rest stays.
        var crash = Pc(Quiet, [Stop(0x124, 1)]);
        Assert.Contains(supply, Steps(crash), StringComparison.Ordinal);
        Assert.DoesNotContain(supply, Steps(crash with { System = Laptop }), StringComparison.Ordinal);
    }

    /// <summary>A long press of the power button that Windows stored as a Stop code is the user's own action.</summary>
    [Fact]
    public void TheHeldPowerButtonIsNoCrash() =>
        Assert.Equal((FindingStatus.Ok, "once"), (Check(new UnexpectedRestartCheck(), Pc(Quiet, [new UnexpectedShutdown(Day(2), 0x1C8, true)])) is var f ? (f.Status, f.Variant) : default));

    [Fact]
    public void ShutdownsAreCountedBeforeAndSinceTheLastChanges()
    {
        OwnChange Changed(int daysAgo) => new(Day(daysAgo), "x", false);
        Finding Of(IReadOnlyList<OwnChange>? changes, params UnexpectedShutdown[] events) => Check(new UnexpectedRestartCheck(), Pc(Quiet, events, changes));
        string? Compared(Finding f) => f.Facts.FirstOrDefault(x => x.LabelKey == "fact.sinceOwnChanges") is { } fact ? Labels.Current.Value("en", fact.Value) : null;

        var since = Of([Changed(12)], Stop(0x116, 2), Stop(0x116, 5));
        Assert.Matches(@"^0 in the 1[78] days before \d{4}-\d\d-\d\d, 2 in the 1[12] days since$", Compared(since)!);
        Assert.Contains("Undo them on the **Changes** page as a test", Page(since), StringComparison.Ordinal);
        // It happened before too: the numbers, no advice to undo.
        var before = Of([Changed(12)], Stop(0x116, 2), Stop(0x116, 20));
        Assert.StartsWith("1 in the", Compared(before), StringComparison.Ordinal);
        Assert.DoesNotContain("Undo them", Page(before), StringComparison.Ordinal);
        // The last thing done was an undo: the numbers stay, but there is nothing to undo any more.
        var undone = Of([Changed(12) with { Undone = true }, Changed(14)], Stop(0x116, 2), Stop(0x116, 5));
        Assert.StartsWith("0 in the", Compared(undone), StringComparison.Ordinal);
        Assert.DoesNotContain("Undo them", Page(undone), StringComparison.Ordinal);
        // Too short to say anything: changed three days ago, or no change, or a log that began last week.
        Assert.Null(Compared(Of([Changed(3), Changed(12)], Stop(0x116, 2))));
        Assert.Null(Compared(Of([], Stop(0x116, 2))));
        Assert.Null(BeforeAndAfter.Compare([Day(2)], [Changed(12)], Day(14), DateTime.UtcNow));
        Assert.Null(BeforeAndAfter.Compare([Day(2)], [Changed(12)], null, DateTime.UtcNow));
    }

    [Fact]
    public void AnUpdateIsNamedOnlyWhenItWasQuietBefore()
    {
        var data = Quiet with { Changes = [new SystemChange(Day(8), SystemChangeKind.WindowsUpdate, "2026-12 Update (KB5143899)", "KB5143899"), new SystemChange(Day(25), SystemChangeKind.WindowsUpdate, "Old update", "KB1")] };
        var began = Check(new UnexpectedRestartCheck(), Pc(data, [Stop(0x116, 2), Stop(0x116, 6)]));
        Assert.Contains(began.Facts, f => f.LabelKey == "fact.installedBefore" && f.Value.Contains("KB5143899", StringComparison.Ordinal));
        Assert.DoesNotContain(began.Facts, f => f.Value.Contains("Old update", StringComparison.Ordinal));
        Assert.Contains("Uninstall updates", Page(began), StringComparison.Ordinal);
        // Three newer driver installs do not push the update out: its step depends on it.
        SystemChange Driver(string name, double minutes) => new(Day(7, minutes), SystemChangeKind.DriverInstall, name, "1.0");
        var many = Check(new UnexpectedRestartCheck(), Pc(data with { Changes = [Driver("Graphics", 3), Driver("Sound", 2), Driver("Headset", 1), .. data.Changes!] }, [Stop(0x116, 2), Stop(0x116, 6)]));
        Assert.Equal(["Graphics 1.0", "Sound 1.0", "2026-12 Update (KB5143899)"], many.Facts.Where(f => f.LabelKey == "fact.installedBefore").Select(f => f.Value.Split(", ")[0]));
        Assert.Contains("Uninstall updates", Page(many), StringComparison.Ordinal);
        // The log begins right before the first shutdown: nobody knows whether it was quiet.
        Assert.DoesNotContain(Check(new UnexpectedRestartCheck(), Pc(data with { Since = Day(10) }, [Stop(0x116, 2), Stop(0x116, 6)])).Facts, f => f.LabelKey == "fact.installedBefore");
    }

    /// <summary>An ignored result shows again when it reaches a worse step: a worse kind of fault, or one more driver or device.</summary>
    [Fact]
    public void AWorseFaultIsAWorseStep()
    {
        int? Drive(params DriveEvent[] events) => Check(new StorageErrorCheck(), Pc(Quiet with { DriveEvents = events })).Severity;
        var late = Enumerable.Range(1, 5).Select(d => new DriveEvent(Day(d), DriveEventKind.Retry, 0)).ToArray();
        Assert.True(Drive(late) < Drive(new DriveEvent(Day(1), DriveEventKind.FileSystemDamage, null, "C:")));
        Assert.True(Drive(new DriveEvent(Day(1), DriveEventKind.FileSystemDamage, null, "C:")) < Drive(new DriveEvent(Day(1), DriveEventKind.BadBlock, 0)));
        Assert.Null(Drive());

        int? Devices(params ProblemDevice[] devices) => Check(new ProblemDeviceCheck(), Pc(Quiet, devices: devices)).Severity;
        var wifi = Device(@"PCI\VEN_8086&DEV_2725\1", "Wi-Fi", DeviceUse.Network, 10);
        Assert.True(Devices(wifi) < Devices(wifi, Device(@"PCI\VEN_8086&DEV_15F3\2", "Ethernet", DeviceUse.Network, 28)));

        int? Hardware(bool fatal) => Check(new HardwareErrorCheck(), Pc(Quiet with { HardwareErrors = [.. Enumerable.Range(1, 4).Select(d => Error(HardwarePart.Processor, d)), Error(HardwarePart.Processor, 9, fatal)] })).Severity;
        Assert.True(Hardware(fatal: false) < Hardware(fatal: true));
        Assert.True(Check(new UnexpectedRestartCheck(), Pc(Quiet, [new UnexpectedShutdown(Day(1), 0, false), new UnexpectedShutdown(Day(2), 0, false)])).Severity
                    < Check(new UnexpectedRestartCheck(), Pc(Quiet, [Stop(0x116, 1)])).Severity);
    }

    // ---------------- the table of Stop codes ----------------

    [Fact]
    public void TheStopCodeTableIsComplete()
    {
        var table = CatalogData.Current.StopCodes;
        Assert.Equal(table.Codes.Count, table.Codes.Select(c => c.Number).Distinct().Count());
        Assert.Equal(table.Steps.Count, table.Steps.Select(s => s.Id).Distinct().Count());
        foreach (var c in table.Codes)
        {
            Assert.Equal(c.Code, StopCodeCatalog.Format(c.Number));
            Assert.Matches("^[A-Z0-9_]+$", c.Name);
            Assert.All(DocStore.Languages, lang => Assert.True(c.Text.GetValueOrDefault(lang) is { Length: > 20 }, $"{c.Code} {lang}"));
            Assert.NotEmpty(c.Steps);
            Assert.StartsWith("https://learn.microsoft.com/", c.Source, StringComparison.Ordinal);
        }
        // Every step that is used exists, and every step is used.
        Assert.Equal(table.Steps.Select(s => s.Id).Order(), table.Codes.SelectMany(c => c.Steps).Concat(table.MixedSteps).Distinct().Order());
        Assert.All(table.Steps, s => Assert.All(DocStore.Languages, lang => Assert.True(s.Text.GetValueOrDefault(lang) is { Length: > 20 }, $"{s.Id} {lang}")));
        Assert.All(table.Steps, s => Assert.Equal(s.Text["en"].Contains("BIOS", StringComparison.Ordinal) || s.Id == "overclockOff", s.Bios));
        Assert.Contains(table.Codes, c => c.Number == StopCodeCatalog.PowerButtonHeld);
    }

    /// <summary>Typography and the German "du", as the pages have them: these texts are shown on a page.</summary>
    [Fact]
    public void TheStopCodeTextsFollowThePagesRules()
    {
        var table = CatalogData.Current.StopCodes;
        var texts = table.Codes.SelectMany(c => c.Text).Concat(table.Steps.SelectMany(s => s.Text)).ToList();
        Assert.All(texts, t => Assert.DoesNotMatch("[\u2013\u2014\u2022\u00B7\u2026]", t.Value));
        Assert.All(texts.Where(t => t.Key == "de"), t => Assert.DoesNotMatch(@"\bIhr(e|en|em|er|es)?\b|\bIhnen\b", t.Value));
    }

    // ---------------- own changes and the timeline ----------------

    [Fact]
    public void OwnChangesComeFromTheBackupsWithTheUndoneOnes()
    {
        var folder = Directory.CreateTempSubdirectory("tunero-test").FullName;
        try
        {
            var store = new BackupStore(folder, secure: false);
            TweakBackup B(string id, int daysAgo, bool applied = true) => new()
            {
                TweakId = id, Created = Day(daysAgo), LastApplied = Day(daysAgo),
                Entries = [new BackupEntry { TargetKey = "k", Description = "d", Original = Optimizer.Core.Actions.StoredValue.Missing, Applied = applied ? new Optimizer.Core.Actions.StoredValue(true, "dword", "1") : null }],
            };
            foreach (var b in new[] { B("active", 3), B("undone", 5), B("failed", 4, applied: false), B("old", 60), B(Tweaks.ReapplyTask.TweakId, 2) }) store.Save(b);
            store.Archive("undone");
            store.Archive("failed");
            var changes = OwnChanges.Read(store);
            Assert.Equal([("undone", true), ("active", false), ("undone", false)], changes.Select(c => (c.TweakId, c.Undone)));
            Assert.Equal(Day(3), changes[1].Time);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A change built for this PC is in no catalog: once undone, only its archived backup still knows what it was.</summary>
    [Fact]
    public void AnUndoneChangeKeepsThePageAndTheSubjectOfItsBackup()
    {
        var folder = Directory.CreateTempSubdirectory("tunero-test").FullName;
        try
        {
            var store = new BackupStore(folder, secure: false);
            store.Save(new TweakBackup
            {
                TweakId = "startup.example", Created = Day(3), LastApplied = Day(3),
                Entries = [new BackupEntry { TargetKey = "k", Description = "d", Original = Optimizer.Core.Actions.StoredValue.Missing, Applied = new Optimizer.Core.Actions.StoredValue(true, "dword", "1") }],
            });
            store.Archive("startup.example");
            var definition = new Tweaks.TweakDefinition { Id = "startup.example", Category = "startup", Impact = new Tweaks.ImpactInfo(), Actions = [], Docs = "startup.service", Subject = "Example Updater" };
            var changes = OwnChanges.Read(store, b => b.TweakId == definition.Id ? definition : null);
            Assert.Equal(2, changes.Count);
            Assert.All(changes, c => Assert.Equal(("startup.service", "Example Updater"), (c.Page, c.Subject)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheTimelineCollapsesADayAndMarksWhatWasClose()
    {
        var data = Quiet with
        {
            ProgramFaults = [new ProgramFault(Day(2, 30), "Game.exe", false), new ProgramFault(Day(2, 10), "Game.exe", false), new ProgramFault(Day(2), "Other.exe", true), new ProgramFault(Day(4), "Game.exe", false)],
            GraphicsEvents = [Reset(2, 29), Reset(2, 29.5, GraphicsEventKind.DriverError)],
            DriveEvents = [new DriveEvent(Day(4), DriveEventKind.PagingError, 0), new DriveEvent(Day(4), DriveEventKind.Retry, 0)],
            Changes = [new SystemChange(Day(3), SystemChangeKind.WindowsUpdate, "Update", "KB1")],
            RefusedDrivers = null,
        };
        var timeline = StabilityTimeline.Build(Pc(data, [new UnexpectedShutdown(Day(2, 34.2), 0x116, false)], [new OwnChange(Day(3, 5), "gaming.mode", false)]).Extras)!;
        Assert.Equal([2, 3, 4], timeline.Days.Select(d => (DateTime.Today - d.Date).Days));
        var newest = timeline.Days[0].Entries;
        Assert.Equal([(StabilityKind.StopError, null, 1), (StabilityKind.ProgramCrash, "Game.exe", 2), (StabilityKind.GraphicsReset, "nvlddmkm", 1), (StabilityKind.ProgramHang, "Other.exe", 1)],
            newest.Select(e => (e.Kind, e.Subject, e.Count)));
        Assert.Equal([false, true, true, false], newest.Select(e => e.CloseToShutdown));
        Assert.Equal("0x00000116", newest[0].Code);
        Assert.Equal([StabilityKind.TuneroChange, StabilityKind.WindowsUpdate], timeline.Days[1].Entries.Select(e => e.Kind));
        Assert.All(timeline.Days[1].Entries, e => Assert.True(e.IsChange && !e.CloseToShutdown));
        Assert.Equal((4, 1), (timeline.Count(StabilityKind.ProgramCrash, StabilityKind.ProgramHang), timeline.Count(StabilityKind.DriveError)));
        // "Not read" is said, so that a missing line does not read as "nothing happened".
        Assert.Equal([StabilityKind.DriverBlocked], timeline.Unread);
        Assert.Null(StabilityTimeline.Build(new HardwareExtras()));
    }

    /// <summary>
    /// The list called a drive error 9 minutes before a shutdown "shortly before", while the check above it counted only
    /// 5 minutes and passed. Both have one limit; the line itself stays in the list, without the words.
    /// </summary>
    [Theory]
    [InlineData(4, true)]
    [InlineData(9, false)]
    public void TheListAndTheChecksMeanTheSameByShortlyBefore(int minutes, bool close)
    {
        var data = Quiet with { DriveEvents = [new DriveEvent(Day(3), DriveEventKind.Retry, 0)], GraphicsEvents = [Reset(6, 0), Reset(6, 1.5, GraphicsEventKind.DriverError)] };
        var pc = Pc(data, [new UnexpectedShutdown(Day(3, minutes), 0, false), new UnexpectedShutdown(Day(6, 1.5 + minutes), 0, false)]);
        Assert.Equal(close ? "yes" : "", Check(new StorageErrorCheck(), pc).Params["beforeShutdown"]);
        Assert.Equal(close ? "yes" : "", Check(new GraphicsResetCheck(), pc).Params["beforeShutdown"]);
        var entries = StabilityTimeline.Build(pc.Extras)!.Days.SelectMany(d => d.Entries).ToList();
        Assert.Equal(close, Assert.Single(entries, e => e.Kind == StabilityKind.DriveError).CloseToShutdown);
        Assert.Equal(close, Assert.Single(entries, e => e.Kind == StabilityKind.GraphicsReset).CloseToShutdown);
    }

    [Fact]
    public void EveryKindOfTheTimelineHasWords()
    {
        foreach (var kind in Enum.GetValues<StabilityKind>())
            Assert.All(DocStore.Languages, lang => Assert.True(Labels.Current.Has(lang, new StabilityEntry(DateTime.UtcNow, kind, null, null, 1).LabelKey), $"{lang} {kind}"));
    }
}
