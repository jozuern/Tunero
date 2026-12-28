using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// Ratings follow measurements, down as well as up: a high one stands on a published test that its page cites.
/// </summary>
public class RatingEvidenceTests
{
    private static CatalogData C => CatalogData.Current;

    private static MemoryModule Module(string locator) => new(16L << 30, 6000, 6000, "CMK32GX5M2B6000C36", "Corsair", locator, "BANK 1", 34, 8);

    private static int? OneModule(string cpu, params GpuKind[] gpus) => new DualChannelCheck().Evaluate(new HardwareProfile
    {
        Os = TestData.Os(),
        Cpu = TestData.Cpu9700K() with { Name = cpu, Vendor = cpu.Contains("AMD", StringComparison.Ordinal) ? Vendor.Amd : Vendor.Intel },
        Memory = new MemoryInfo(16L << 30, [Module("ChannelA-DIMM2")]),
        Gpus = [.. gpus.Select(k => TestData.Gpu("GPU " + k, Vendor.Amd, null) with { Kind = k })],
    }, C).Single().Impact;

    /// <summary>Tom's Hardware, 13 games: 8 to 11 % slower with one module, 2.8 % with a Ryzen 7 9800X3D. Integrated graphics lose almost half.</summary>
    [Theory]
    [InlineData("AMD Ryzen 5 7600X 6-Core Processor", 3, GpuKind.Discrete)]
    [InlineData("AMD Ryzen 5 7600X 6-Core Processor", 3, GpuKind.Discrete, GpuKind.Integrated)]
    [InlineData("AMD Ryzen 7 9800X3D 8-Core Processor", 1, GpuKind.Discrete)]
    [InlineData("AMD Ryzen 7 8700G w/ Radeon 780M Graphics", 4, GpuKind.Integrated)]
    [InlineData("AMD Ryzen 7 8700G w/ Radeon 780M Graphics", 3)]
    public void OneMemoryModuleCostsWhatWasMeasured(string cpu, int impact, params GpuKind[] gpus) => Assert.Equal(impact, OneModule(cpu, gpus));

    /// <summary>All of Intel's fixes together changed games by about 3 % in either direction (Tom's Hardware): a note, no problem.</summary>
    [Fact]
    public void IntelsFixesForCoreUltraAreANote()
    {
        var cpu = TestData.Cpu9700K() with { Name = "Intel(R) Core(TM) Ultra 9 285K", Model = 198, MicrocodeBios = 0x112, MicrocodeCurrent = 0x112 };
        var f = new MicrocodeCheck().Evaluate(new HardwareProfile { Os = TestData.Os(), Cpu = cpu }, C).Single();
        Assert.Equal((FindingStatus.Info, 1), (f.Status, f.Impact));
        Assert.All(C.Profiles.Profiles, p => Assert.True(p.Findings.GetValueOrDefault("A.arrowlake", 1) is 1 or < 0, p.Id));
    }

    /// <summary>Gaming laptops lost 40 to 71 % on battery in published tests; no other result costs as much.</summary>
    [Fact]
    public void PlayingOnBatteryHasTheHighestRating()
    {
        var p = new HardwareProfile
        {
            Os = TestData.Os(), System = new SystemInfo("ASUS", "ROG", [10], true, true, false),
            Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 100, 5, 2, 0, false, false, false, 55),
        };
        Assert.Equal(5, new OnBatteryCheck().Evaluate(p, C).Single().Impact);
    }

    /// <summary>
    /// Without a published figure the rating is an estimate, and an estimate stays at 3 or below. The page says so.
    /// </summary>
    [Fact]
    public void AnEstimateIsNoHighRating()
    {
        var turbo = new TurboDisabledCheck().Evaluate(new HardwareProfile
        {
            Os = TestData.Os(), Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, 99, 5, 2, 0, false, false, true, null),
        }, C).Single();
        Assert.Equal(3, turbo.Impact);
        var restore = TweakCatalog.Current.Get("power.turboRestore")!;
        Assert.Equal(3, restore.ImpactOverrides!.Single().Gaming);
        foreach (var t in TweakCatalog.Current.Tweaks.Where(t => t.Impact.Gaming >= 4 || t.ImpactOverrides?.Any(o => o.Gaming >= 4) == true))
            Assert.DoesNotContain("no measured figure", DocStore.Get(t.DocId, "en")!.Raw, StringComparison.Ordinal);
        foreach (var id in new[] { "F1.refresh", "F2.edidRefresh", "F3.monitorOnIgpu", "F13.lowRam", "F29.onBattery", "A.dualChannel", "F10.x3d" })
            Assert.DoesNotContain("no measured figure", DocStore.Get(id, "en")!.Raw, StringComparison.Ordinal);
        foreach (var id in new[] { "F6.turbo", "F23.throttling" })
        {
            Assert.Contains("our own estimate", DocStore.Get(id, "en")!.Raw, StringComparison.Ordinal);
            Assert.Contains("unsere eigene Schätzung", DocStore.Get(id, "de")!.Raw, StringComparison.Ordinal);
        }
    }

    /// <summary>A higher refresh rate shows more pictures; the game does not draw more, and a test of the frame rate shows no difference.</summary>
    [Fact]
    public void TheRefreshRateMakesThePictureSmootherAndDrawsNoMoreFrames()
    {
        var display = TestData.Display("AOC 27G1G4", 60, 144);
        var f = new RefreshRateCheck().Evaluate(new HardwareProfile { Os = TestData.Os(), Displays = [display] }, C).Single();
        Assert.Equal([Effect.Smooth, Effect.Latency], f.Effects);
        Assert.Equal([Effect.Smooth, Effect.Latency], RuntimeFixes.RefreshRate(display).Impact.Effect);
        foreach (var lang in DocStore.Languages) Assert.True(Labels.Current.Has(lang, "effect.smooth"));
    }

    /// <summary>"Free" stood over a drive that is breaking: looking costs nothing, a new part does.</summary>
    [Theory]
    [InlineData("A.storageErrors", "defect")]
    [InlineData("A.storageErrors", "timeouts")]
    [InlineData("A.unexpectedRestarts", "power")]
    [InlineData("A.hardwareErrors", "processor")]
    [InlineData("A.hardwareErrors", "memory")]
    [InlineData("A.hardwareErrors", "pcie")]
    public void AFaultOfAPartIsNotCalledFree(string id, string variant)
    {
        var entry = CatalogData.Current.Guide.Lookup(id, variant, _ => false)!;
        Assert.Equal(FixCost.PartMaybe, entry.Cost);
        Assert.EndsWith(", free unless a part is broken.", FindingGuide.Line(entry, Labels.Current, "en"), StringComparison.Ordinal);
        Assert.EndsWith(", kostenlos, wenn kein Teil defekt ist.", FindingGuide.Line(entry, Labels.Current, "de"), StringComparison.Ordinal);
    }
}
