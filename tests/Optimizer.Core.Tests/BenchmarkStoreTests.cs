using Optimizer.Core.Hardware;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

/// <summary>The benchmark's saved sets: the file they are in, files of Tunero 1.x, damaged ones, and what differs between two sets.</summary>
public sealed class BenchmarkStoreTests(Xunit.Abstractions.ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = TestFolders.Create("bench");
    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    public void Dispose() => TestFolders.Delete(_dir);

    private static readonly FrameStats Stats = new(6000, 60, 100, 70, 14.3, null) { Spikes = 3, Limit = FrameLimit.GraphicsCard, LatencyMs = 21.5, LatencySource = LatencySource.Frame };
    private static readonly MeasureContext Context = new()
    {
        GraphicsCard = "GeForce RTX 5080", GraphicsDriver = "610.47", Windows = "26300.9550", Width = 2560, Height = 1440, RefreshHz = 239.97, PowerPlan = "Balanced", MemoryMts = 6000,
        Changes = ["power.a", "shell.b"], GameFile = Day,
    };

    private static SavedRun Run(MeasureContext? context, double fps = 100) => new(Day, Stats with { AverageFps = fps }, context);
    private string FileOf(string game) => Path.Combine(_dir, $"sets-{game}.json");
    private string OldFileOf(string game) => Path.Combine(_dir, $"bench-{game}.json");

    /// <summary>
    /// Saved sets come back per game, case aside; a file holding another game's runs (copied by hand) or broken JSON counts
    /// as none, and a name PresentMon could not take gets no file at all.
    /// </summary>
    [Fact]
    public void SetsAreSavedPerGame()
    {
        var game = new SavedBenchmark("Game.exe", Day, []) { Title = "The Game" }.With(Run(Context), null, out var a).With(Run(Context), a, out _).With(Run(null, 90), null, out var b);
        BenchmarkStore.Save(_dir, game with { Before = a, After = b });
        BenchmarkStore.Save(_dir, new SavedBenchmark("other.exe", Day.AddDays(1), [new RunSet(4, [Run(Context)]) { Name = "Baseline" }]));

        var read = BenchmarkStore.Load(_dir, "GAME.EXE")!;
        Assert.Equal(("The Game", 1, 2), (read.Title, read.Before, read.After));
        Assert.Equal([2, 1], read.Sets.Select(s => s.Runs.Count));
        Assert.Equal(Stats, read.Sets[0].Runs[0].Stats);
        Assert.Empty(MeasureContext.Differences(Context, read.Sets[0].Context));
        Assert.True(read.Sets[1].Runs[0].IsOld);
        Assert.Equal(("other.exe", "Baseline"), BenchmarkStore.Latest(_dir) is { } latest ? (latest.Game, latest.Sets[0].Name) : default);
        Assert.Equal(2, BenchmarkStore.All(_dir).Count);

        File.Copy(FileOf("other.exe"), FileOf("third.exe"));
        Assert.Null(BenchmarkStore.Load(_dir, "third.exe"));
        BenchmarkStore.Save(_dir, new SavedBenchmark("..\\evil.exe", Day, [new RunSet(1, [Run(Context)])]));
        Assert.Equal(3, Directory.GetFiles(_dir).Length);
        Assert.True(BenchmarkStore.Delete(_dir, "game.exe"));
        Assert.Null(BenchmarkStore.Load(_dir, "game.exe"));
        Assert.Null(BenchmarkStore.Latest(Path.Combine(_dir, "missing")));
        Assert.True(BenchmarkStore.Delete(Path.Combine(_dir, "missing"), "game.exe"));
    }

    /// <summary>A file as Tunero 1.8 wrote it: its A and B runs become two sets, compared as before, and are known as old.</summary>
    [Fact]
    public void AFileOfTheOldFormatLoadsAsSetsAAndB()
    {
        static string Old(string side, double fps) => $$"""
            { "Side": "{{side}}", "Captured": "2026-12-01T10:00:00Z", "Stats": { "Frames": 6000, "Seconds": 60, "AverageFps": {{fps}}, "OnePercentLowFps": 70, "P99FrameTimeMs": 14.3, "PresentMode": "Hardware: Independent Flip" } }
            """;
        File.WriteAllText(OldFileOf("game.exe"), $$"""{ "Game": "game.exe", "Updated": "2026-12-01T10:00:00Z", "Runs": [{{Old("A", 100)}}, {{Old("B", 110)}}, {{Old("A", 101)}}] }""");
        var read = BenchmarkStore.Load(_dir, "game.exe")!;
        Assert.Equal(["A", "B"], read.Sets.Select(s => s.OldSide));
        Assert.Equal([100, 101], read.Set(read.Before)!.Stats.Select(s => s.AverageFps));
        Assert.Equal([110], read.Set(read.After)!.Stats.Select(s => s.AverageFps));
        Assert.All(read.Sets.SelectMany(s => s.Runs), r => Assert.True(r.IsOld));
        Assert.Null(read.Sets[0].Runs[0].Stats.Spikes);

        // Saved again it is a file of the new format beside the old one; nothing was lost, so no copy is kept.
        BenchmarkStore.Save(_dir, read);
        Assert.Equal(["A", "B"], BenchmarkStore.Load(_dir, "game.exe")!.Sets.Select(s => s.OldSide));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);

        // Only B runs: A stays open.
        File.WriteAllText(OldFileOf("other.exe"), $$"""{ "Game": "other.exe", "Runs": [{{Old("B", 110)}}] }""");
        Assert.Equal((null, 1), BenchmarkStore.Load(_dir, "other.exe") is { } onlyB ? (onlyB.Before, onlyB.After!.Value) : default);
    }

    /// <summary>
    /// Going back to 1.8.5 costs no set: it finds its own file as it left it, never touches the sets, and what it records
    /// then is there after the next update. A set the user deleted does not come back out of its file.
    /// </summary>
    [Fact]
    public void Version185NeverOverwritesTheSets()
    {
        var old = OldFileOf("game.exe");
        File.Copy(RepoPaths.Of185("bench-game.exe.json"), old);
        var before = File.ReadAllText(old);
        var game = BenchmarkStore.Load(_dir, "game.exe")!.With(Run(Context, 120), null, out _) with { Updated = Day };
        BenchmarkStore.Save(_dir, game);
        Assert.Equal(before, File.ReadAllText(old));
        Assert.Equal(["A", "B", null], BenchmarkStore.Load(_dir, "game.exe")!.Sets.Select(s => s.OldSide));

        // 1.8.5 adds a run to its A and saves its file.
        var file = System.Text.Json.Nodes.JsonNode.Parse(before)!;
        var run = file["Runs"]![0]!.DeepClone();
        run["Captured"] = Day.AddHours(1);
        file["Updated"] = Day.AddHours(1);
        file["Runs"]!.AsArray().Add(run);
        File.WriteAllText(old, file.ToJsonString());
        var read = BenchmarkStore.Load(_dir, "game.exe")!;
        Assert.Equal([("A", 3), ("B", 3), (null, 1), ("A", 1)], read.Sets.Select(s => (s.OldSide, s.Runs.Count)));
        Assert.Equal((1, 2, 4), (read.Before, read.After, read.Sets[^1].Id));
        Assert.Equal(4, Assert.Single(BenchmarkStore.All(_dir)).Sets.Count);

        BenchmarkStore.Save(_dir, read.Without(1).Without(4));
        Assert.Equal([2, 3], BenchmarkStore.Load(_dir, "game.exe")!.Sets.Select(s => s.Id));
        Assert.True(BenchmarkStore.Delete(_dir, "game.exe"));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    /// <summary>
    /// A run it cannot read costs only itself, an unknown field nothing, and a file that held more than this version reads is
    /// kept as .bad when it is written again.
    /// </summary>
    [Fact]
    public void ADamagedFileKeepsWhatItCan()
    {
        const string good = """{ "Captured": "2026-12-01T10:00:00Z", "Mood": "fine", "Stats": { "Frames": 6000, "Seconds": 60, "AverageFps": 100, "OnePercentLowFps": 70, "P99FrameTimeMs": 14.3, "Weather": 1 } }""";
        File.WriteAllText(FileOf("game.exe"), $$"""
            { "Format": 9, "Game": "game.exe", "Before": 1, "After": 7, "Colour": [], "Sets": [ { "Id": 1, "Runs": [ {{good}}, { "Captured": "yesterday" }, 5, { "Stats": null } ] }, { "Id": 2, "Runs": [] }, "?", { "Id": 1, "Runs": [ {{good}} ] } ] }
            """);
        var read = BenchmarkStore.Load(_dir, "game.exe")!;
        Assert.Single(Assert.Single(read.Sets).Runs);
        Assert.Equal((1, null), (read.Before, read.After));
        BenchmarkStore.Save(_dir, read);
        Assert.Contains("yesterday", File.ReadAllText(FileOf("game.exe") + ".bad"), StringComparison.Ordinal);

        File.WriteAllText(FileOf("game.exe"), "{ broken");
        Assert.Null(BenchmarkStore.Load(_dir, "game.exe"));
        Assert.Null(BenchmarkStore.Latest(_dir));
        BenchmarkStore.Save(_dir, read);
        Assert.Equal("{ broken", File.ReadAllText(FileOf("game.exe") + ".bad"));
        foreach (var other in new[] { "[]", "null", "{}", """{ "Game": 5 }""", """{ "Game": "game.exe", "Runs": 3 }""", """{ "Game": "game.exe", "Runs": [ { "Side": "C" } ] }""" })
        {
            File.WriteAllText(FileOf("game.exe"), other);
            Assert.Null(BenchmarkStore.Load(_dir, "game.exe"));
        }
    }

    [Fact]
    public void RunsAndSetsAreTakenOutOneByOne()
    {
        var game = new SavedBenchmark("game.exe", Day, []).With(Run(Context), null, out var a).With(Run(Context, 101), a, out _).With(Run(Context, 90), 99, out var b) with { Before = 1, After = 2 };
        Assert.Equal((1, 2), (a, b)); // no set 99: a new one
        var one = game.Without(a, 0);
        Assert.Equal(101, Assert.Single(one.Set(a)!.Runs).Stats.AverageFps);
        var none = one.Without(a, 0);
        Assert.Equal((null, 2, 1), (none.Before, none.After, none.Sets.Count));
        Assert.Same(game, game.Without(5, 0));
        none.With(Run(Context), null, out var next);
        Assert.Equal(3, next);
    }

    [Fact]
    public void WhatDiffersIsListedAndWhatIsUnknownIsNot()
    {
        Assert.Empty(MeasureContext.Differences(Context, Context with { Changes = ["power.a", "shell.b"] }));
        Assert.Empty(MeasureContext.Differences(null, Context));
        Assert.Empty(MeasureContext.Differences(Context, Context with { GraphicsDriver = null, Height = null, OnBattery = true }));
        var other = Context with { GraphicsDriver = "621.10", Windows = "26300.9700", RefreshHz = 60, GameFile = Day.AddDays(3), Changes = ["shell.b", "gpu.c"] };
        var found = MeasureContext.Differences(Context, other);
        Assert.Equal([ContextPart.GraphicsDriver, ContextPart.Windows, ContextPart.Game, ContextPart.Display, ContextPart.Changes], found.Select(d => d.Part));
        Assert.Equal(["gpu.c"], found[^1].Added);
        Assert.Equal(["power.a"], found[^1].Removed);

        // A driver that changed in the middle of a set.
        Assert.Equal(ContextPart.GraphicsDriver, Assert.Single(new RunSet(1, [Run(null), Run(Context), Run(Context with { GraphicsDriver = "621.10" })]).DifferencesWithin()).Part);
        Assert.Empty(new RunSet(1, [Run(Context)]).DifferencesWithin());
        // Only the run in the middle was different, in two ways.
        Assert.Equal([ContextPart.PowerPlan, ContextPart.Changes],
            new RunSet(1, [Run(Context), Run(Context with { Changes = ["x"] }), Run(Context with { PowerPlan = "Other", Changes = ["y"] }), Run(Context)]).DifferencesWithin().Select(d => d.Part));
        // What the first run does not know is compared between the others.
        Assert.Equal(ContextPart.GraphicsDriver,
            Assert.Single(new RunSet(1, [Run(Context with { GraphicsDriver = null }), Run(Context), Run(Context with { GraphicsDriver = "621.10" })]).DifferencesWithin()).Part);
    }

    /// <summary>The parts read again before each run, on a real PC (read only).</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public async Task TheConditionsOfThisPcAreRead()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var now = await RunConditions.ReadAsync(Catalog.CatalogData.Current);
        output.WriteLine($"{watch.ElapsedMilliseconds} ms, {MeasureContext.Of(now, [], null)}, {string.Join(" ", MeasureContext.LimitsOf(now).RefreshHz)} Hz, limit {MeasureContext.LimitsOf(now).DriverCap}");
        Assert.True(now.Os.Build > 0);
        Assert.NotNull(now.Power);
    }

    /// <summary>The context comes from the last scan: the fast card's driver, the main display, and nothing invented where the scan read nothing.</summary>
    [Fact]
    public void TheContextIsReadFromTheScan()
    {
        static GpuInfo Gpu(string name, Vendor vendor, GpuKind kind, string driver) => new(name, vendor, "PCI", driver, null, null, null, null, kind, null, null, null, 0, TriState.Unknown);
        static DisplayInfo Display(int width, uint hz, bool primary) =>
            new($@"\\.\DISPLAY{width}", "Monitor", "", false, 0, width, 1440, new RefreshRate(hz, 1), (int)hz, [], "", Vendor.Nvidia, null, false, false, null) { IsPrimary = primary };
        var profile = new HardwareProfile
        {
            Os = TestData.Os(),
            Gpus = [Gpu("AMD Radeon(TM) Graphics", Vendor.Amd, GpuKind.Integrated, "32.0.1.1"), Gpu("NVIDIA GeForce RTX 5080", Vendor.Nvidia, GpuKind.Discrete, "32.0.16.1047")],
            Displays = [Display(1920, 60, false), Display(2560, 240, true)],
        };
        var context = MeasureContext.Of(profile, ["b", "a"], Day);
        Assert.Equal(("NVIDIA GeForce RTX 5080", "610.47", 2560, 240.0), (context.GraphicsCard, context.GraphicsDriver, context.Width!.Value, context.RefreshHz!.Value));
        Assert.Equal(profile.Os.BuildString, context.Windows);
        Assert.Equal(["a", "b"], context.Changes);
        Assert.Equal((null, null, null), (context.PowerPlan, context.OnBattery, context.MemoryMts));
        Assert.Equal([60, 240], MeasureContext.LimitsOf(profile).RefreshHz);
        // In a Remote Desktop session the scan reads no displays.
        Assert.Null(MeasureContext.Of(profile with { Displays = null, Gpus = null }, [], null).Width);
        Assert.Empty(MeasureContext.LimitsOf(null).RefreshHz);
    }
}
