using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// A problem and the change that fixes it are one thing to the user, so they show one number: the Overview rates the
/// result, the Tweaks page and the plan rate the change.
/// </summary>
public sealed class FixRatingTests
{
    private static NvidiaInfo Driver(uint? limit = null, uint? vsync = null, uint? power = null) =>
        new("621.47", limit, vsync, power, null, Nvapi.VrrModeFullScreen, new Dictionary<string, NvidiaVrr> { [@"\\.\DISPLAY1"] = new(false, true, true, true) }) { GsyncSetByUser = true, DlssOverrides = [] };

    /// <summary>PCs that together have every result with a fix that carries a rating.</summary>
    private static IEnumerable<HardwareProfile> Pcs()
    {
        foreach (var pc in SamplePcs.All.Values.Concat(SamplePcs.Troubled.Values)) yield return pc;
        foreach (var name in new[] { "nvidiaDesktop", "gamingLaptop" })
        {
            var pc = SamplePcs.All[name];
            yield return pc with { Extras = pc.Extras! with { PowerOverlay = FirmwareExtras.OverlayBetterBattery } };
        }
        var desktop = SamplePcs.All["nvidiaDesktop"];
        HardwareProfile With(NvidiaInfo driver) => desktop with
        {
            Displays = [desktop.Displays![0] with { CurrentRefresh = new RefreshRate(165_000, 1000), Edid = new EdidInfo("AOC", 1, "Q27G2G4", 48, 165, 2560, 1440, 165) { ContinuousFrequency = true } }],
            Extras = desktop.Extras! with { Nvidia = driver },
        };
        yield return With(Driver(limit: 60));
        yield return With(Driver());
        yield return With(Driver(vsync: Nvapi.VSyncForceOn));
        yield return With(Driver() with { DlssOverrides = [new DlssOverride("global", null, Nvapi.DlssPresetM)] }) with { Gpus = [TestData.Gpu("NVIDIA GeForce RTX 3090", Vendor.Nvidia, null)] };
        yield return desktop with
        {
            Extras = desktop.Extras! with
            {
                Nics = [new NicDetail("{1E2F708A-35FE-4B75-AA24-30EDD75652D3}", "Ethernet", "Intel(R) Ethernet Connection (7) I219-V", "Ethernet", true, 100_000_000, 1000, "k",
                    new Dictionary<string, string> { ["*SpeedDuplex"] = "4" }, new Dictionary<string, IReadOnlyList<string>>()) { DeviceInstanceId = @"PCI\VEN_8086&DEV_15BC\3", Characteristics = 0x4 }],
            },
        };
        const string exe = @"D:\Games\Cyberpunk\bin\x64\Cyberpunk2077.exe";
        yield return desktop with { Software = new SoftwareInfo([], ["Steam"], []) { Games = [new InstalledGame("Cyberpunk 2077", "Steam", @"D:\Games\Cyberpunk", exe)] } };
    }

    [Fact]
    public void AProblemAndItsFixShowTheSameNumber()
    {
        var differ = new List<string>();
        var compared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pc in Pcs())
        {
            using var fx = new EngineFixture();
            SamplePcs.Arrange(fx, pc);
            var findings = new ScanService(CatalogData.Current, fx.Registry, fx.Bcd.CurrentValues, today: () => SamplePcs.Today).Evaluate(pc);
            var facts = FactsBuilder.Build(pc, findings, CatalogData.Current, fx.Registry);
            foreach (var profile in CatalogData.Current.Profiles.Profiles)
            {
                foreach (var f in ProfileView.Findings(profile, findings).Where(f => f.Status is FindingStatus.Problem or FindingStatus.Info && f.Impact is not null))
                {
                    IEnumerable<TweakDefinition> fixes = f.Fix is { } built ? profile.UsesCatalog ? [built] : [] : f.IsProblem ? TweakCatalog.Current.Visible.Where(t => t.Fixes.Contains(f.Id)) : [];
                    foreach (var fix in fixes)
                    {
                        // A profile that does not list the change shows no rating for it, and one it works against says so instead.
                        var seen = ProfileView.For(profile, fx.Engine.Detect(fix, facts), facts);
                        if (f.Fix is null && (!seen.Relevant || seen.WorksAgainst)) continue;
                        compared.Add(f.Fix is null ? fix.Id : fix.DocId + "/" + fix.Id.Split('.')[1]);
                        var rating = f.Fix is null ? seen.Impact : TweakEngine.ImpactFor(fix, facts).Impact;
                        if (rating != f.Impact) differ.Add($"{profile.Id}: {f.Id} {f.Impact}, {fix.Id} {rating}");
                    }
                }
            }
        }
        Assert.Empty(differ.Distinct());

        // Every change of the catalog that fixes a rated result was among them, and every kind of fix built for a PC.
        var rated = TweakCatalog.Current.Visible.Where(t => t.Fixes.Count > 0 && !t.Fixes.Contains(MemoryIntegrityCheck.Id)).Select(t => t.Id);
        Assert.Empty(rated.Except(compared));
        Assert.Superset(new HashSet<string> { "refreshRate", "nvidiaGlobal", "nvidiaFrameCap", "nvidiaGsyncSetup", "dlssModel", "powerMode", "ethernetAuto", "gpuPreference" },
            compared.Where(c => c.Contains('/')).Select(c => c.Split('/')[1]).ToHashSet());
    }
}
