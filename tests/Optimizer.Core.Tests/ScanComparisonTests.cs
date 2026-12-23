using Optimizer.Core.Findings;
using Optimizer.Core.History;

namespace Optimizer.Core.Tests;

/// <summary>
/// "Since your last visit": two scans in, typed lines out. What fluctuates, what could not be read and what a new Tunero
/// version judges for the first time must not read as a change of the PC.
/// </summary>
public class ScanComparisonTests
{
    private const long Gb = 1L << 30;

    private static ResultEntry R(string key, FindingStatus status, int? severity = null, string? subject = null, bool critical = false) =>
        new(key, status) { Severity = severity, Subject = ResultEntry.HashOf(subject), Critical = critical };

    private static ScanRecord Scan(params ResultEntry[] results) => new() { Profile = "gaming", Score = 90, App = "2.0.0", Windows = "26300.9550", Results = results };
    private static ScanRecord Scan(ScanFacts facts, params ResultEntry[] results) => Scan(results) with { Facts = facts };

    private static VisitLine? Single(ScanRecord before, ScanRecord now)
    {
        var lines = ScanComparison.Compare(before, now);
        Assert.InRange(lines.Count, 0, 1);
        return lines.Count == 0 ? null : lines[0];
    }

    [Theory]
    [InlineData(FindingStatus.Ok, FindingStatus.Problem, VisitChange.NewProblem)]
    [InlineData(FindingStatus.Info, FindingStatus.Problem, VisitChange.NewProblem)]
    [InlineData(FindingStatus.Problem, FindingStatus.Ok, VisitChange.Solved)]
    [InlineData(FindingStatus.Problem, FindingStatus.Problem, null)]
    [InlineData(FindingStatus.Ok, FindingStatus.Info, null)]
    // A note is no problem, but not solved either; and what could not be checked says nothing.
    [InlineData(FindingStatus.Problem, FindingStatus.Info, null)]
    [InlineData(FindingStatus.Problem, FindingStatus.Unknown, null)]
    [InlineData(FindingStatus.Unknown, FindingStatus.Problem, null)]
    [InlineData(FindingStatus.Unknown, FindingStatus.Ok, null)]
    public void AResultThatChanged(FindingStatus before, FindingStatus now, VisitChange? expected)
    {
        var line = Single(Scan(R("A.xmp", before)), Scan(R("A.xmp", now)));
        Assert.Equal(expected, line?.Kind);
        if (expected is not null) Assert.Equal("A.xmp", line!.Finding);
    }

    [Fact]
    public void AProblemThatGotWorse()
    {
        const string key = @"F17.lowDiskSpace#C:\";
        ScanRecord Low(int step, bool critical = false) => Scan(R(key, FindingStatus.Problem, step, critical: critical));
        Assert.Equal(VisitChange.Worse, Single(Low(1), Low(3))!.Kind);
        Assert.Null(Single(Low(3), Low(1)));
        Assert.Equal(VisitChange.Worse, Single(Low(1), Low(1, critical: true))!.Kind);
        // The step was not known then.
        Assert.Null(Single(Scan(R(key, FindingStatus.Problem)), Low(2)));
    }

    /// <summary>A drive that is off now is not repaired, and one that was not there is judged for itself.</summary>
    [Fact]
    public void ADeviceThatIsGoneIsNotSolved()
    {
        var healthy = R("F28.diskHealth#disk0", FindingStatus.Ok, subject: "Samsung");
        var worn = R("F28.diskHealth#disk1", FindingStatus.Problem, subject: "Old SSD");
        Assert.Null(Single(Scan(healthy, worn), Scan(healthy)));
        Assert.Equal(VisitChange.NewProblem, Single(Scan(healthy), Scan(healthy, worn))!.Kind);
    }

    /// <summary>Another drive took the number of the old one: the results follow the drive, not the number.</summary>
    [Fact]
    public void AResultFollowsItsDevice()
    {
        var before = Scan(R("F28.diskHealth#disk0", FindingStatus.Problem, subject: "Old SSD"), R("F28.diskHealth#disk1", FindingStatus.Ok, subject: "Samsung"));
        var swapped = Scan(R("F28.diskHealth#disk1", FindingStatus.Problem, subject: "Old SSD"), R("F28.diskHealth#disk0", FindingStatus.Ok, subject: "Samsung"));
        Assert.Null(Single(before, swapped));
        // The old drive left and a new one has its number: nothing was solved.
        Assert.Null(Single(before, Scan(R("F28.diskHealth#disk0", FindingStatus.Ok, subject: "New SSD"))));
    }

    /// <summary>The check could not run last time (one result without a drive): its problem now is not called new.</summary>
    [Fact]
    public void ACheckThatCouldNotRunBeforeReportsNothingNew() =>
        Assert.Null(Single(Scan(R("F28.diskHealth", FindingStatus.Unknown)), Scan(R("F28.diskHealth#disk0", FindingStatus.Problem, subject: "Old SSD"))));

    /// <summary>After an update of Tunero a check can be new or stricter: said as such, never as a new problem of the PC.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherTuneroVersionFindsNoNewProblem(bool knownCheck)
    {
        var before = (knownCheck ? Scan(R("A.hardwareErrors", FindingStatus.Ok)) : Scan()) with { App = "1.9.0" };
        Assert.Equal(VisitChange.NewCheck, Single(before, Scan(R("A.hardwareErrors", FindingStatus.Problem)))!.Kind);
        Assert.Equal(VisitChange.Solved, Single(Scan(R("A.xmp", FindingStatus.Problem)) with { App = "1.9.0" }, Scan(R("A.xmp", FindingStatus.Ok)))!.Kind);
    }

    [Fact]
    public void ChecksThatComeAndGoAreLeftOut()
    {
        foreach (var id in ScanRecord.Passing)
        {
            Assert.Null(Single(Scan(R(id, FindingStatus.Ok)), Scan(R(id, FindingStatus.Problem))));
            Assert.Null(Single(Scan(R(id, FindingStatus.Problem)), Scan(R(id, FindingStatus.Ok))));
        }
    }

    private static ScanFacts Board(string bios = "3024", int? mts = 6000, int gb = 32, string modules = "2x 16 GB CMK", string board = "ASUS B650E-F", string cpu = "Ryzen 7") =>
        new() { Cpu = cpu, Board = board, Bios = bios, Memory = new MemoryFact(gb, modules, mts) };

    /// <summary>The BIOS update that turned EXPO off: one line with both facts, in place of the result it explains.</summary>
    [Fact]
    public void ABiosUpdateThatSlowedTheMemoryIsOneLine()
    {
        var line = Single(Scan(Board(), R("A.xmp", FindingStatus.Ok)), Scan(Board(bios: "3205", mts: 4800), R("A.xmp", FindingStatus.Problem)))!;
        Assert.Equal(VisitChange.BiosAndMemory, line.Kind);
        Assert.Equal(("3024", "3205", 6000L, 4800L, "A.xmp"), (line.From, line.To, line.FromValue, line.ToValue, line.Finding));
    }

    [Fact]
    public void MemoryAndBiosAloneHaveTheirOwnLines()
    {
        Assert.Equal(VisitChange.MemorySlower, Single(Scan(Board()), Scan(Board(mts: 4800)))!.Kind);
        Assert.Equal(VisitChange.Bios, Single(Scan(Board()), Scan(Board(bios: "3205")))!.Kind);
        var less = Single(Scan(Board(gb: 32)), Scan(Board(gb: 16, modules: "1x 16 GB CMK")))!;
        Assert.Equal((VisitChange.LessMemory, 32L, 16L), (less.Kind, less.FromValue, less.ToValue));
    }

    /// <summary>A reading that varies, faster memory, other modules, another board and unknown values are no regression.</summary>
    [Fact]
    public void WhatIsNoRegressionOfTheMemory()
    {
        Assert.Null(Single(Scan(Board()), Scan(Board(mts: 5988))));
        Assert.Null(Single(Scan(Board(mts: 4800)), Scan(Board())));
        Assert.Null(Single(Scan(Board()), Scan(Board(mts: 5600, modules: "2x 16 GB Other"))));
        Assert.Null(Single(Scan(Board()), Scan(Board(mts: null))));
        Assert.Null(Single(Scan(Board()), Scan(Board(bios: "F5", mts: 4800, gb: 16, board: "MSI X870"))));
        Assert.Null(Single(Scan(Board()), Scan(new ScanFacts())));
    }

    private static DisplayFact Monitor(int hz, int? max = 165, string model = "GSM5B7F", int width = 2560, bool isInternal = false) =>
        new(model, "LG ULTRAGEAR", width, 1440, hz, max) { Internal = isInternal };

    private static ScanFacts Displays(params DisplayFact[] displays) => new() { Displays = displays };

    [Fact]
    public void AMonitorThatLostItsRefreshRate()
    {
        const string key = @"F1.refresh#\\.\DISPLAY1";
        var line = Single(Scan(Displays(Monitor(165)), R(key, FindingStatus.Ok, subject: "LG ULTRAGEAR")), Scan(Displays(Monitor(60)), R(key, FindingStatus.Problem, subject: "LG ULTRAGEAR")))!;
        Assert.Equal((VisitChange.DisplaySlower, 165L, 60L, key), (line.Kind, line.FromValue, line.ToValue, line.Finding));
        // Faster, a rounded value, another resolution, a laptop panel on battery: nothing to report.
        Assert.Null(Single(Scan(Displays(Monitor(60))), Scan(Displays(Monitor(165)))));
        Assert.Null(Single(Scan(Displays(Monitor(144))), Scan(Displays(Monitor(143)))));
        Assert.Null(Single(Scan(Displays(Monitor(165))), Scan(Displays(Monitor(60, width: 3840)))));
        Assert.Null(Single(Scan(Displays(Monitor(120, isInternal: true))), Scan(Displays(Monitor(60, isInternal: true)))));
    }

    [Fact]
    public void AnotherMonitorIsNewAndAnUnpluggedOneIsNot()
    {
        var one = Scan(Displays(Monitor(165)));
        var added = Single(one, Scan(Displays(Monitor(165), Monitor(60, 144, "DELA1"))))!;
        Assert.Equal((VisitChange.NewDisplay, 60L, (long?)144), (added.Kind, added.FromValue, added.ToValue));
        // It runs at its highest rate: only that is said.
        Assert.Null(Single(one, Scan(Displays(Monitor(165), Monitor(144, 144, "DELA1"))))!.ToValue);
        // A second one of the same model.
        Assert.Equal(VisitChange.NewDisplay, Single(one, Scan(Displays(Monitor(165), Monitor(165))))!.Kind);
        Assert.Null(Single(Scan(Displays(Monitor(165), Monitor(60, 144, "DELA1"))), one));
        // A Remote Desktop session reads no displays.
        Assert.Null(Single(one, Scan(new ScanFacts())));
        Assert.Null(Single(Scan(new ScanFacts()), one));
    }

    [Fact]
    public void AnotherGraphicsDriver()
    {
        static ScanFacts Card(string driver, string name = "RTX 4070") => new() { Graphics = [new GraphicsFact(name, driver)] };
        var line = Single(Scan(Card("610.47")), Scan(Card("617.42")))!;
        Assert.Equal((VisitChange.GraphicsDriver, "RTX 4070", "610.47", "617.42"), (line.Kind, line.Name, line.From, line.To));
        // Another card has another driver.
        Assert.Null(Single(Scan(Card("610.47")), Scan(Card("26.3.1", "RX 9070"))));
    }

    [Fact]
    public void LessFreeSpaceNeedsToBeMuch()
    {
        static ScanFacts Drive(long size, long free) => new() { Volumes = [new VolumeFact(@"C:\", size * Gb, free * Gb)] };
        // 12 GB of 238 are a twentieth.
        var line = Single(Scan(Drive(238, 100)), Scan(Drive(238, 88)))!;
        Assert.Equal((VisitChange.LessFreeSpace, @"C:\", 100 * Gb, 88 * Gb), (line.Kind, line.Name, line.FromValue, line.ToValue));
        Assert.Null(Single(Scan(Drive(119, 60)), Scan(Drive(119, 51))));
        // 30 GB are little of 4 TB, unless they were most of what was left.
        Assert.Null(Single(Scan(Drive(4000, 2000)), Scan(Drive(4000, 1970))));
        Assert.NotNull(Single(Scan(Drive(4000, 60)), Scan(Drive(4000, 30))));
        // More space, and another drive under the same letter.
        Assert.Null(Single(Scan(Drive(238, 50)), Scan(Drive(238, 150))));
        Assert.Null(Single(Scan(Drive(238, 200)), Scan(Drive(500, 20))));
        // The result says it already.
        var low = Scan(Drive(238, 10), R(@"F17.lowDiskSpace#C:\", FindingStatus.Problem, 2));
        Assert.Equal(VisitChange.NewProblem, Single(Scan(Drive(238, 100), R(@"F17.lowDiskSpace#C:\", FindingStatus.Ok)), low)!.Kind);
    }

    [Fact]
    public void NewProgramsAtSignIn()
    {
        static ScanFacts Startup(params string[] names) => new() { Startup = names };
        var line = Single(Scan(Startup("Steam", "Contoso Updater 128.0.2")), Scan(Startup("steam", "Contoso Updater 129.0.1", "Discord", "OBS")))!;
        Assert.Equal(VisitChange.NewStartup, line.Kind);
        Assert.Equal(["Discord", "OBS"], line.Names);
        Assert.Null(Single(Scan(Startup("Steam", "Discord")), Scan(Startup("Steam"))));
        Assert.Null(Single(Scan(new ScanFacts()), Scan(Startup("Steam"))));
    }

    /// <summary>The order the lines are read in: what got worse first, then what is solved, then plain news.</summary>
    [Fact]
    public void TheMostImportantLineComesFirst()
    {
        var before = Scan(Board() with { Graphics = [new GraphicsFact("RTX 4070", "610.47")], Startup = [] }, R("F6.turbo", FindingStatus.Problem), R("F9.powerSaver", FindingStatus.Ok), R("F5.basicDisplay", FindingStatus.Ok));
        var now = Scan(Board(mts: 4800) with { Graphics = [new GraphicsFact("RTX 4070", "617.42")], Startup = ["Discord"] }, R("F5.basicDisplay", FindingStatus.Problem, critical: true), R("F9.powerSaver", FindingStatus.Problem), R("F6.turbo", FindingStatus.Ok)) with { Windows = "26300.9711" };
        var lines = ScanComparison.Compare(before, now);
        Assert.Equal([VisitChange.MemorySlower, VisitChange.NewProblem, VisitChange.NewProblem, VisitChange.Solved, VisitChange.NewStartup, VisitChange.GraphicsDriver, VisitChange.Windows],
            lines.Select(l => l.Kind));
        // The results keep the scan's order: the critical one first.
        Assert.Equal("F5.basicDisplay", lines[1].Finding);
        Assert.Empty(ScanComparison.Compare(now, now));
    }
}
