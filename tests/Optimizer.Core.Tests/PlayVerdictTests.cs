using Optimizer.Core.Activity;
using Optimizer.Core.Interop;
using Optimizer.Core.Measure;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Tests;

/// <summary>What a play check says about built recordings: every sentence it has, and recordings of pure chance, about which it must say nothing.</summary>
public sealed class PlayVerdictTests
{
    private const double Gb = 1024.0 * 1024 * 1024;

    /// <summary>The recording begins here on the PC's counter, and the clock says this.</summary>
    private const double Begin = 5_000_000;
    private static readonly DateTime Started = new(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc);

    private static readonly DeviceKey Processor = new(DeviceKind.Processor, 0);

    /// <summary>A healthy PC under a game: nothing in it is worth a sentence.</summary>
    private static PlayReading Calm(int second) => new(Begin + second * 1000)
    {
        Programs = Use(("explorer.exe", 1)),
        Processor = 40,
        OtherPrograms = 3,
        Load = new SystemLoad(32 * Gb, 16 * Gb, 20 * Gb, 60 * Gb, [new DriveLoad(0, "C:", 4), new DriveLoad(1, "D:", 0)]),
        Limits = Limits(),
        GraphicsMemory = 6 * Gb,
        GraphicsMemoryTotal = 12 * Gb,
        InFront = true,
    };

    private static ActivityResult Use(params (string Program, double Percent)[] programs) => new(new Dictionary<DeviceKey, DeviceActivity>
    {
        [Processor] = new(Processor, [.. programs.Select(p => new ProgramActivity(new ProgramIdentity(new ProgramKey(p.Program), p.Program, null, p.Program, []), [new ProcessRef(10, 1)],
            p.Percent, 0, 0, p.Percent, 0, null, false))], 0, 0),
    }, true, null);

    private static ThrottleSample Limits(double limit = 100, double use = 40, ulong reasons = 0, uint temperature = 70) =>
        new(Started, limit, 100, use, [new Nvml.Sample("Card", temperature, 2000, 60, 200, 4, 16, 4, reasons)]);

    private static PlayStretch Stretch(int index, string? limit = FrameLimit.GraphicsCard, double fps = 100, double? at = null, bool generated = false) =>
        new(Begin + index * 3000, Begin + (index + 1) * 3000, (int)(fps * 3), fps, limit, at) { Generated = generated };

    private static PlaySpike Spike(double second, double ms = 50) => new(Begin + second * 1000 + ms / 2, ms, 10);

    /// <summary>A recording of so many seconds; the readings begin with it and come every second.</summary>
    private static PlaySession Session(int seconds, Func<int, PlayStretch>? stretch = null, IEnumerable<PlaySpike>? spikes = null, Func<int, PlayReading, PlayReading>? reading = null, bool lost = false)
    {
        var all = (spikes ?? []).OrderBy(s => s.Time).ToList();
        return new PlaySession("game.exe", Started, Begin,
            new PlayFrames([.. Enumerable.Range(0, seconds / 3).Select(stretch ?? (i => Stretch(i)))], all, all.Select(s => s.Ms).DefaultIfEmpty(12).Max(), lost),
            [.. Enumerable.Range(0, seconds + 1).Select(i => reading is null ? Calm(i) : reading(i, Calm(i)))]);
    }

    private static PlayVerdict Of(PlaySession session) => PlayVerdict.Of(session);

    // ---------------- What set the pace ----------------

    [Fact]
    public void AQuietRecordingHasAPaceAndNothingElse()
    {
        var verdict = Of(Session(300));
        Assert.Equal((PlayFinding.GraphicsCard, 1), (verdict.Pace.Kind, verdict.Pace.Share));
        Assert.Equal((300, 100, 0), (verdict.Seconds, verdict.AverageFps, verdict.SpikeCount));
        Assert.Equal(PlayFinding.NoSpikes, Assert.Single(verdict.Spikes).Kind);
        Assert.Empty(verdict.Strain);
        Assert.Empty(verdict.Drops);
        Assert.Empty(verdict.Notes);
    }

    [Theory]
    [InlineData(FrameLimit.VSync, PlayFinding.VSync)]
    [InlineData(FrameLimit.FrameCap, PlayFinding.FrameCap)]
    [InlineData(FrameLimit.Steady, PlayFinding.Steady)]
    public void AFrameRateThatIsHeldIsNamedWithItsValue(string limit, PlayFinding finding)
    {
        // A tenth of the time another kind of cap is seen, and once the graphics card is at its end.
        var pace = Of(Session(300, i => i == 0 ? Stretch(i) : i % 10 == 0 ? Stretch(i, FrameLimit.IsCap(limit) && limit != FrameLimit.Steady ? FrameLimit.Steady : FrameLimit.VSync, 60, 60) : Stretch(i, limit, 60, 60))).Pace;
        Assert.Equal((finding, 60), (pace.Kind, pace.Value));
        Assert.InRange(pace.Share, 0.95, 0.995);
    }

    [Fact]
    public void ACardWithTimeToSpareSaysOnlyThatItWasNotTheCard()
    {
        var pace = Of(Session(300, i => Stretch(i, i % 4 == 0 ? FrameLimit.GraphicsCard : FrameLimit.NotGraphicsCard))).Pace;
        Assert.Equal((PlayFinding.NotGraphicsCard, 0.75), (pace.Kind, pace.Share));
    }

    /// <summary>No limit held for most of the time: all of them are listed with their part, and none is named as the one.</summary>
    [Fact]
    public void WithoutAMajorityItChanges()
    {
        var pace = Of(Session(300, i => Stretch(i, (i % 10) switch { < 5 => FrameLimit.GraphicsCard, < 8 => FrameLimit.NotGraphicsCard, 8 => FrameLimit.VSync, _ => FrameLimit.Unclear }))).Pace;
        Assert.Equal(PlayFinding.Changing, pace.Kind);
        Assert.Equal([(PlayFinding.GraphicsCard, 0.5), (PlayFinding.NotGraphicsCard, 0.3), (PlayFinding.FrameCap, 0.1), (PlayFinding.Unclear, 0.1)], pace.With.Select(l => (l.Kind, Math.Round(l.Share, 3))));
    }

    /// <summary>A menu at 60 FPS and a cap at 141 FPS are two limits: the share belongs to the frame rate that is named.</summary>
    [Fact]
    public void TwoFrameLimitsAreNotOne()
    {
        static PlaySession Held(int capped, int menu) => Session(300, i => i % 20 < capped ? Stretch(i, FrameLimit.FrameCap, 141, 141) : i % 20 < capped + menu ? Stretch(i, FrameLimit.Steady, 60, 60) : Stretch(i));
        var pace = Of(Held(8, 5)).Pace;
        Assert.Equal(PlayFinding.Changing, pace.Kind);
        Assert.Equal([(PlayFinding.FrameCap, 0.4, 141.0), (PlayFinding.GraphicsCard, 0.35, 0.0), (PlayFinding.FrameCap, 0.25, 60.0)], pace.With.Select(l => (l.Kind, Math.Round(l.Share, 3), l.Value)));
        pace = Of(Held(14, 4)).Pace;
        Assert.Equal((PlayFinding.FrameCap, 0.7, 141.0), (pace.Kind, Math.Round(pace.Share, 3), pace.Value));
    }

    [Fact]
    public void WhatCannotBeToldIsSaidWithItsReason()
    {
        Assert.Equal((PlayFinding.TooShort, 27), Of(Session(27)).Pace is var shortOne ? (shortOne.Kind, shortOne.Seconds) : default);
        Assert.Equal(PlayFinding.TooShort, Of(Session(0)).Pace.Kind);
        Assert.Equal(PlayFinding.NoGraphicsTimes, Of(Session(300, i => Stretch(i, null))).Pace.Kind);
        Assert.Equal(PlayFinding.GeneratedFrames, Of(Session(300, i => Stretch(i, null, generated: true))).Pace.Kind);
    }

    /// <summary>Nothing is said about spikes and strain either when the recording was too short.</summary>
    [Fact]
    public void AShortRecordingSaysNothingMore()
    {
        var verdict = Of(Session(24, spikes: [Spike(3), Spike(9), Spike(15)], reading: (_, r) => r with { Processor = 99 }));
        Assert.Empty(verdict.Strain);
        Assert.Empty(verdict.Spikes);
    }

    // ---------------- What stood out ----------------

    [Fact]
    public void FullGraphicsMemoryNeedsACardAndAThirdOfTheTime()
    {
        static PlayReading Full(PlayReading r, double total = 8) => r with { GraphicsMemory = 0.97 * total * Gb, GraphicsMemoryTotal = total * Gb };
        var line = Assert.Single(Of(Session(300, reading: (i, r) => i % 2 == 0 ? Full(r) : r)).Strain);
        Assert.Equal((PlayFinding.GraphicsMemoryFull, 0.5, 7.76, 8), (line.Kind, Math.Round(line.Share, 2), Math.Round(line.Value / Gb, 2), line.Total / Gb));
        Assert.Empty(Of(Session(300, reading: (i, r) => i % 5 == 0 ? Full(r) : r)).Strain);
        // A processor's graphics unit has a small part of its own that is always full.
        Assert.Empty(Of(Session(300, reading: (_, r) => Full(r, 0.5))).Strain);
    }

    [Fact]
    public void HeatAndHeldClocksFollowTheThrottleCheck()
    {
        var verdict = Of(Session(300, reading: (i, r) => r with { Limits = Limits(limit: i % 2 == 0 ? 60 : 100, use: 80, reasons: i % 5 == 0 ? Nvml.ReasonHwThermal : 0, temperature: 88) }));
        Assert.Equal([PlayFinding.GraphicsHeat, PlayFinding.ProcessorHeld], verdict.Strain.Select(l => l.Kind));
        Assert.Equal((0.2, 88), (verdict.Strain[0].Share, verdict.Strain[0].Value));
        Assert.Equal((0.5, 60), (Math.Round(verdict.Strain[1].Share, 2), verdict.Strain[1].Value));
        Assert.Equal(PlayFinding.GraphicsHeld, Assert.Single(Of(Session(300, reading: (i, r) => r with { Limits = Limits(reasons: i % 5 == 0 ? Nvml.ReasonHwPowerBrake : 0) })).Strain).Kind);
        // The power limit is where a graphics card works by design.
        Assert.Empty(Of(Session(300, reading: (_, r) => r with { Limits = Limits(reasons: Nvml.ReasonSwPowerCap) })).Strain);
    }

    [Fact]
    public void AFullProcessorAndBusyOtherProgramsAreNamed()
    {
        var verdict = Of(Session(300, reading: (_, r) => r with { Processor = 93, OtherPrograms = 21, Programs = Use(("backup.exe", 14), ("browser.exe", 5)) }));
        Assert.Equal([PlayFinding.ProcessorFull, PlayFinding.OtherPrograms], verdict.Strain.Select(l => l.Kind));
        Assert.Equal(93, verdict.Strain[0].Value, 1.0);
        Assert.Equal((21, "backup.exe", 14), (Math.Round(verdict.Strain[1].Value), verdict.Strain[1].Name, Math.Round(verdict.Strain[1].Total)));
    }

    [Fact]
    public void FullMemoryIsSaidOnce()
    {
        static SystemLoad Load(double free, double commit) => new(16 * Gb, free * Gb, commit * Gb, 20 * Gb, []);
        var line = Assert.Single(Of(Session(300, reading: (_, r) => r with { Load = Load(0.5, 19) })).Strain);
        Assert.Equal((PlayFinding.MemoryFull, 15.5 * Gb, 16 * Gb), (line.Kind, line.Value, line.Total));
        Assert.Equal(PlayFinding.CommitFull, Assert.Single(Of(Session(300, reading: (_, r) => r with { Load = Load(6, 19) })).Strain).Kind);
    }

    // ---------------- Spikes ----------------

    private static readonly int[] EveryHalfMinute = [20, 50, 80, 110, 140, 170, 200, 230, 260, 290];

    /// <summary>The program works in the seconds of the spikes and at one other time: they came together, and the sentence has the numbers for it.</summary>
    [Fact]
    public void AProgramThatIsBusyAtTheSpikesIsNamed()
    {
        var verdict = Of(Session(300, spikes: EveryHalfMinute.Select(s => Spike(s + 0.5)),
            reading: (i, r) => EveryHalfMinute.Contains(i - 1) || i == 5 ? r with { Programs = Use(("sync.exe", 12), ("explorer.exe", 1)) } : r));
        Assert.Equal(10, verdict.SpikeCount);
        Assert.Equal([PlayFinding.Spikes, PlayFinding.BusyProgram], verdict.Spikes.Select(l => l.Kind));
        Assert.Equal((10, 50, 20), (verdict.Spikes[0].Count, verdict.Spikes[0].Value, Math.Round(verdict.Spikes[0].Share)));
        var program = verdict.Spikes[1];
        Assert.Equal(("sync.exe", 10, 10), (program.Name, program.Count, program.Of));
        Assert.Equal(1 / 290.0, program.Share, 0.0001);
    }

    /// <summary>Some of the spikes have a companion, the rest is said to have none. Many spikes in a row are one moment.</summary>
    [Fact]
    public void TheRestStaysUnexplained()
    {
        var verdict = Of(Session(300, spikes: EveryHalfMinute.SelectMany(s => new[] { Spike(s + 0.2), Spike(s + 0.6), Spike(s + 0.9) }),
            reading: (i, r) => EveryHalfMinute.Take(6).Contains(i - 1) ? r with { Load = r.Load! with { Drives = [new DriveLoad(0, "C:", 4), new DriveLoad(1, "D:", 99)] } } : r));
        Assert.Equal([PlayFinding.Spikes, PlayFinding.BusyDrive, PlayFinding.Unexplained], verdict.Spikes.Select(l => l.Kind));
        Assert.Equal((30, 10), (verdict.Spikes[0].Count, verdict.Spikes[0].Of));
        Assert.Equal(("D:", 6, 10), (verdict.Spikes[1].Name, verdict.Spikes[1].Count, verdict.Spikes[1].Of));
        Assert.Equal((4, 10), (verdict.Spikes[2].Count, verdict.Spikes[2].Of));
    }

    /// <summary>"Together with nothing" is only said of moments at which nothing stood out; what stood out too rarely to be named is said as that.</summary>
    [Fact]
    public void WhatStoodOutTooRarelyIsNotNothing()
    {
        int[] at = [.. Enumerable.Range(0, 12).Select(i => 10 + i * 24)];
        PlayVerdict With(int full, int drive) => Of(Session(300, spikes: at.Select(s => Spike(s + 0.5)), reading: (i, r) => Array.IndexOf(at, i - 1) switch
        {
            < 0 => r,
            var n when n < full => r with { Processor = 97 },
            var n when n < full + drive => r with { Load = r.Load! with { Drives = [new DriveLoad(0, "C:", 100)] } },
            _ => r,
        }));
        Assert.Equal([(PlayFinding.Spikes, 12, 12), (PlayFinding.ProcessorFull, 9, 12), (PlayFinding.PerhapsChance, 3, 12)], With(9, 3).Spikes.Select(l => (l.Kind, l.Count, l.Of)));
        Assert.Equal([(PlayFinding.Spikes, 12, 12), (PlayFinding.ProcessorFull, 9, 12), (PlayFinding.PerhapsChance, 2, 12), (PlayFinding.Unexplained, 1, 12)], With(9, 2).Spikes.Select(l => (l.Kind, l.Count, l.Of)));
        // Nothing is named: one sentence says so for all of them.
        Assert.Equal([(PlayFinding.Spikes, 12, 12), (PlayFinding.Unexplained, 12, 12)], With(1, 1).Spikes.Select(l => (l.Kind, l.Count, l.Of)));
    }

    /// <summary>A fourth thing that came together with the moments is named when it is the only one at some of them.</summary>
    [Fact]
    public void AFourthCompanionIsNamedWhereItIsTheOnlyOne()
    {
        int[] at = [.. Enumerable.Range(0, 24).Select(i => 10 + i * 12)];
        PlayVerdict With(int others) => Of(Session(300, spikes: at.Select(s => Spike(s + 0.5)), reading: (i, r) => Array.IndexOf(at, i - 1) switch
        {
            < 0 => r,
            < 12 => r with { Processor = 97, Limits = Limits(limit: 55, use: 80, reasons: Nvml.ReasonSwThermal) },
            var n => r with { GraphicsMemory = n < 12 + others ? 11.9 * Gb : r.GraphicsMemory },
        }));
        Assert.Equal([PlayFinding.Spikes, PlayFinding.ProcessorFull, PlayFinding.ProcessorHeld, PlayFinding.GraphicsHeat, PlayFinding.GraphicsMemoryFull, PlayFinding.Unexplained], With(10).Spikes.Select(l => l.Kind));
        Assert.Equal(2, With(10).Spikes[^1].Count);
    }

    /// <summary>The readings end after 200 of 300 seconds, or after 60: nothing is said about the moments they do not cover, and a note says how far they go.</summary>
    [Fact]
    public void MomentsWithoutReadingsStayOpen()
    {
        PlayVerdict Until(int second)
        {
            var session = Session(300, spikes: EveryHalfMinute.Select(s => Spike(s + 0.5)), reading: (i, r) => EveryHalfMinute.Contains(i - 1) ? r with { Programs = Use(("sync.exe", 12)) } : r);
            return Of(session with { Readings = [.. session.Readings.Take(second + 1)] });
        }
        var verdict = Until(200);
        Assert.Equal([(PlayFinding.Spikes, 10, 10), (PlayFinding.BusyProgram, 6, 10), (PlayFinding.UnreadMoments, 4, 10)], verdict.Spikes.Select(l => (l.Kind, l.Count, l.Of)));
        var note = Assert.Single(verdict.Notes);
        Assert.Equal((PlayFinding.PartlyRead, 0.667), (note.Kind, Math.Round(note.Share, 3)));
        verdict = Until(60);
        Assert.Equal([(PlayFinding.Spikes, 10, 10), (PlayFinding.UnreadMoments, 8, 10)], verdict.Spikes.Select(l => (l.Kind, l.Count, l.Of)));
        Assert.Equal(0.2, Assert.Single(verdict.Notes).Share, 0.001);
        // The last reading always comes a moment before the end.
        Assert.Empty(Until(295).Notes);
    }

    [Theory]
    [InlineData(PlayFinding.ProcessorFull)]
    [InlineData(PlayFinding.ProcessorHeld)]
    [InlineData(PlayFinding.GraphicsHeat)]
    [InlineData(PlayFinding.GraphicsHeld)]
    [InlineData(PlayFinding.GraphicsMemoryFull)]
    [InlineData(PlayFinding.MemoryFull)]
    public void EverythingElseThatIsReadCanComeTogetherWithSpikes(PlayFinding finding)
    {
        PlayReading Hit(PlayReading r) => finding switch
        {
            PlayFinding.ProcessorFull => r with { Processor = 97 },
            PlayFinding.ProcessorHeld => r with { Limits = Limits(limit: 55, use: 80) },
            PlayFinding.GraphicsHeat => r with { Limits = Limits(reasons: Nvml.ReasonSwThermal) },
            PlayFinding.GraphicsHeld => r with { Limits = Limits(reasons: Nvml.ReasonHwPowerBrake) },
            PlayFinding.GraphicsMemoryFull => r with { GraphicsMemory = 11.9 * Gb },
            _ => r with { Load = r.Load! with { MemoryAvailable = 0.6 * Gb } },
        };
        var verdict = Of(Session(300, spikes: EveryHalfMinute.Select(s => Spike(s + 0.5)), reading: (i, r) => EveryHalfMinute.Contains(i - 1) ? Hit(r) : r));
        Assert.Equal([PlayFinding.Spikes, finding], verdict.Spikes.Select(l => l.Kind));
        // It was so for a thirtieth of the time: no strain over the whole recording.
        Assert.Empty(verdict.Strain);
    }

    /// <summary>A program that is busy half of the time meets half of the spikes: that is what chance does.</summary>
    [Fact]
    public void WhatIsThereHalfOfTheTimeExplainsNothing()
    {
        var verdict = Of(Session(300, spikes: EveryHalfMinute.Select(s => Spike(s + 0.5)), reading: (i, r) => i % 7 < 3 ? r with { Programs = Use(("indexer.exe", 12)) } : r));
        Assert.Equal([PlayFinding.Spikes, PlayFinding.Unexplained], verdict.Spikes.Select(l => l.Kind));
        Assert.Equal((10, 10), (verdict.Spikes[1].Count, verdict.Spikes[1].Of));
    }

    [Fact]
    public void TwoMomentsAreTooFew()
    {
        var verdict = Of(Session(300, spikes: [Spike(100.5), Spike(101.5), Spike(200.5)], reading: (i, r) => i is 101 or 102 or 201 ? r with { Programs = Use(("sync.exe", 20)) } : r));
        Assert.Equal([PlayFinding.Spikes, PlayFinding.TooFewMoments], verdict.Spikes.Select(l => l.Kind));
        Assert.Equal((2, 3), (verdict.Spikes[1].Count, verdict.Spikes[1].Of));
    }

    [Fact]
    public void SpikesThatFadeAreSaidToComeEarly()
    {
        var verdict = Of(Session(600, spikes: Enumerable.Range(0, 12).Select(i => Spike(5 + i * 15.0)).Append(Spike(350))));
        Assert.Equal([PlayFinding.Spikes, PlayFinding.MostlyAtStart, PlayFinding.Unexplained], verdict.Spikes.Select(l => l.Kind));
        Assert.Equal((12, 13), (verdict.Spikes[1].Count, verdict.Spikes[1].Of));
        // Evenly spread, or as many again at the end: nothing about the start.
        Assert.DoesNotContain(Of(Session(600, spikes: Enumerable.Range(0, 13).Select(i => Spike(20 + i * 45.0)))).Spikes, l => l.Kind == PlayFinding.MostlyAtStart);
    }

    /// <summary>
    /// Recordings in which nothing has to do with anything: spikes, busy programs and busy drives fall as they like. Over many
    /// of them a coincidence may be named about as often as the verdict accepts, one time in a hundred, and no more.
    /// </summary>
    [Fact]
    public void ChanceIsNotTakenForACause()
    {
        const int recordings = 400;
        var named = 0;
        for (var seed = 0; seed < recordings; seed++)
        {
            var random = new Random(seed);
            var programs = Enumerable.Range(0, 12).Select(i => (Name: $"program{i}.exe", Often: random.NextDouble() * 0.3)).ToList();
            var session = Session(300, i => Stretch(i, FrameLimit.NotGraphicsCard), Enumerable.Range(0, random.Next(3, 40)).Select(_ => Spike(random.NextDouble() * 295 + 2)), (_, r) => r with
            {
                Programs = Use([.. programs.Where(p => random.NextDouble() < p.Often).Select(p => (p.Name, 3 + random.NextDouble() * 20))]),
                Load = r.Load! with { Drives = [new DriveLoad(0, "C:", random.NextDouble() < 0.1 ? 100 : 5)] },
                Processor = random.NextDouble() < 0.05 ? 95 : 40,
            });
            var verdict = Of(session);
            if (verdict.Spikes.Any(l => l.Kind is PlayFinding.BusyProgram or PlayFinding.BusyDrive or PlayFinding.ProcessorFull)) named++;
            else Assert.Contains(verdict.Spikes, l => l.Kind is PlayFinding.Unexplained or PlayFinding.TooFewMoments);
        }
        Assert.InRange(named, 0, recordings / 50);
    }

    [Fact]
    public void TheChanceOfSeveralThingsIsTheBinomialOne()
    {
        Assert.Equal(1, PlayVerdict.AtLeast([0.2, 0.3], 0), 1e-12);
        Assert.Equal(0.44, PlayVerdict.AtLeast([0.2, 0.3], 1), 1e-12);
        Assert.Equal(0.06, PlayVerdict.AtLeast([0.2, 0.3], 2), 1e-12);
        Assert.Equal(11 / 1024.0, PlayVerdict.AtLeast([.. Enumerable.Repeat(0.5, 10)], 9), 1e-12);
    }

    // ---------------- Drops ----------------

    /// <summary>Half a minute at a third of the usual frame rate, while the processor was held: the time, the length and what was so then.</summary>
    [Fact]
    public void ALongDropIsTimed()
    {
        var verdict = Of(Session(300, i => i is >= 40 and < 50 ? Stretch(i, FrameLimit.NotGraphicsCard, 30) : Stretch(i), reading: (i, r) => i is > 121 and < 150 ? r with { Limits = Limits(limit: 40, use: 80) } : r));
        var drop = Assert.Single(verdict.Drops);
        Assert.Equal((PlayFinding.Drop, Started.AddSeconds(120), 30, 30, 100), (drop.Kind, drop.At, drop.Seconds, Math.Round(drop.Value), drop.Total));
        Assert.Equal(PlayFinding.ProcessorHeld, Assert.Single(drop.With).Kind);
        // Short ones are not worth a sentence, and neither is a game that runs at two speeds.
        Assert.Empty(Of(Session(300, i => i is 40 or 41 ? Stretch(i, fps: 30) : Stretch(i))).Drops);
        Assert.Empty(Of(Session(300, i => i < 40 ? Stretch(i, fps: 30) : Stretch(i))).Drops);
    }

    /// <summary>A menu that is held at 30 FPS says so itself.</summary>
    [Fact]
    public void ADropThatIsACapSaysSo()
    {
        var drop = Assert.Single(Of(Session(300, i => i is >= 40 and < 50 ? Stretch(i, FrameLimit.Steady, 30, 30) : Stretch(i))).Drops);
        Assert.Equal((PlayFinding.Steady, 30), (Assert.Single(drop.With).Kind, drop.With[0].Value));
    }

    [Fact]
    public void OnlyTheLongestDropsAreListedInTheirOrder()
    {
        int[] starts = [10, 40, 70, 100];
        var drops = Of(Session(600, i => starts.Any(s => i >= s && i < s + 4 + s / 40) ? Stretch(i, fps: 40) : Stretch(i))).Drops;
        Assert.Equal([PlayFinding.Drop, PlayFinding.Drop, PlayFinding.Drop, PlayFinding.MoreDrops], drops.Select(d => d.Kind));
        Assert.Equal([40, 70, 100], drops.Take(3).Select(d => (int)((d.At!.Value - Started).TotalSeconds / 3)));
        Assert.Equal(1, drops[3].Count);
    }

    // ---------------- What limits the result ----------------

    /// <summary>Time with another program in front does not count: a game in the background runs as it likes.</summary>
    [Fact]
    public void TimeBehindAnotherProgramIsLeftOut()
    {
        var verdict = Of(Session(300, i => i >= 80 ? Stretch(i, FrameLimit.Steady, 20, 20) : Stretch(i), [Spike(270.5)], (i, r) => r with { InFront = i <= 240 }, lost: true));
        Assert.Equal((PlayFinding.GraphicsCard, 1, 240, 0), (verdict.Pace.Kind, verdict.Pace.Share, verdict.Seconds, verdict.SpikeCount));
        Assert.Equal([PlayFinding.Behind, PlayFinding.Lost], verdict.Notes.Select(l => l.Kind));
        Assert.Equal(0.2, verdict.Notes[0].Share, 0.001);
        Assert.Empty(verdict.Drops);
    }

    [Fact]
    public void WithoutReadingsThePaceStillCounts()
    {
        var session = Session(300, spikes: EveryHalfMinute.Select(s => Spike(s))) with { Readings = [] };
        var verdict = Of(session);
        Assert.Equal(PlayFinding.GraphicsCard, verdict.Pace.Kind);
        Assert.Equal(PlayFinding.NoReadings, Assert.Single(verdict.Notes).Kind);
        Assert.Equal(PlayFinding.Spikes, Assert.Single(verdict.Spikes).Kind);
    }

    /// <summary>What Windows did not say is unknown and not zero.</summary>
    [Fact]
    public void EmptyReadingsSayNothing()
    {
        var verdict = Of(Session(300, spikes: EveryHalfMinute.Select(s => Spike(s)), reading: (_, r) => new PlayReading(r.Time) { InFront = true }));
        Assert.Empty(verdict.Strain);
        Assert.Equal(PlayFinding.Spikes, Assert.Single(verdict.Spikes).Kind);
        Assert.Equal(PlayFinding.NoReadings, Assert.Single(verdict.Notes).Kind);
    }

    /// <summary>A laptop on battery is held back on purpose, so the result says that it was.</summary>
    [Fact]
    public void ARecordingOnBatterySaysSo()
    {
        static PlayVerdict On(Func<int, bool> pluggedIn) => Of(Session(300, reading: (i, r) => r with { Limits = r.Limits! with { Battery = new Optimizer.Core.Platform.BatteryState(pluggedIn(i), !pluggedIn(i), null) } }));
        var note = Assert.Single(On(i => i % 4 == 0).Notes);
        Assert.Equal((PlayFinding.OnBattery, 0.75), (note.Kind, Math.Round(note.Share, 2)));
        Assert.Empty(On(_ => true).Notes);
        Assert.Empty(On(i => i > 60).Notes);
    }

    /// <summary>Time in which the game drew into another swap chain is missing, and the result says how much.</summary>
    [Fact]
    public void TimeThatIsLeftOutIsSaid()
    {
        static PlayVerdict Without(double seconds) => Of(Session(300) is var s ? s with { Frames = s.Frames with { LeftOutMs = seconds * 1000 } } : null!);
        var note = Assert.Single(Without(100).Notes);
        Assert.Equal((PlayFinding.LeftOut, 0.25), (note.Kind, Math.Round(note.Share, 3)));
        Assert.Empty(Without(5).Notes);
    }

    // ---------------- The graph ----------------

    [Fact]
    public void TheGraphHasGapsAndTheSpikesAtTheirPlace()
    {
        var frames = Session(300, i => i >= 50 ? Stretch(i + 10, fps: 50) : Stretch(i), [Spike(150), Spike(33, 400)]).Frames;
        var plot = PlayPlot.Of(frames)!;
        Assert.Equal((110, 330), (plot.Values.Count, plot.Seconds));
        Assert.Equal((10, 20), (plot.Values[0], plot.Values[^1]));
        Assert.All(plot.Values.Skip(50).Take(10), v => Assert.True(double.IsNaN(v)));
        Assert.Equal(2, plot.Marks.Count);
        Assert.Equal((0.1, 400), (Math.Round(plot.Marks[0].Place, 2), plot.Marks[0].Ms));
        Assert.Equal(100, plot.Top); // a hitch of 400 ms ends at the upper edge
        Assert.Null(PlayPlot.Of(new PlayFrames([Stretch(0)], [], 10)));
        // Six hours do not get more points than a screen has.
        Assert.Equal(PlayPlot.MaxPoints, PlayPlot.Of(Session(21600).Frames)!.Values.Count);
    }
}
