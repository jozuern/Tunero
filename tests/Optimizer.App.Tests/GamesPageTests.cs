using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.App.Tests;

/// <summary>
/// Games, tab Graphics driver: the NVIDIA settings for an NVIDIA card, "No NVIDIA graphics card found" only
/// when the scan read the cards and none is NVIDIA. A failed card read (no list) says nothing untrue on a GeForce PC.
/// </summary>
public sealed class GamesPageTests
{
    private static GpuInfo Gpu(string name, Vendor vendor) =>
        new(name, vendor, @"PCI\VEN_0000&DEV_0000\1", null, null, null, null, null, GpuKind.Discrete, null, null, null, 0, TriState.Unknown);

    [Fact]
    public void OnlyAReadListWithoutNvidiaSaysNoNvidia()
    {
        Assert.Equal((true, false), GamesViewModel.NvidiaCards([Gpu("Intel(R) UHD Graphics 770", Vendor.Intel), Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia)]));
        Assert.Equal((false, true), GamesViewModel.NvidiaCards([Gpu("AMD Radeon RX 7800 XT", Vendor.Amd)]));
        // The card read failed or timed out (the scan keeps no list), or found nothing: neither card.
        Assert.Equal((false, false), GamesViewModel.NvidiaCards(null));
        Assert.Equal((false, false), GamesViewModel.NvidiaCards([]));
    }

    /// <summary>Every game the scan knows, by name, with its launcher and the drive its files are on; a folder that is a link counts where it leads.</summary>
    [Fact]
    public void TheListNamesLauncherAndDrive()
    {
        var rows = GamesViewModel.RowsOf(
        [
            new("Subnautica 2", GameLaunchers.Steam, @"D:\Steam\Subnautica 2", null),
            new("Alan Wake 2", GameLaunchers.Epic, @"C:\Games\AlanWake2", "AlanWake2.exe") { RealFolder = @"E:\Games\AlanWake2" },
            new("Minecraft", GameLaunchers.Minecraft, @"C:\XboxGames\Minecraft Launcher", null) { FilesElsewhere = true },
        ]);
        Assert.Equal([("Alan Wake 2", "Epic Games", "E:"), ("Minecraft", "Minecraft Launcher", ""), ("Subnautica 2", "Steam", "D:")], rows.Select(r => (r.Name, r.Launcher, r.Drive)));
        Assert.Equal("Minecraft Launcher", rows[1].Meta);
        Assert.Contains("Steam", rows[2].Meta);
        Assert.Contains("D:", rows[2].Meta);
    }

    /// <summary>An empty list says why: the scan still runs, the programs could not be read, or there is no game.</summary>
    [Fact]
    public async Task AnEmptyListSaysWhy()
    {
        using var fx = new AppFixture();
        var page = new GamesViewModel(fx.Host, fx.Services);
        fx.Host.Profile = null;
        await page.EnsureLoadedAsync();
        Assert.Equal(Loc.Instance["Games_Scanning"], page.GamesNote);
        fx.Host.Profile = new FakePageHost().Profile! with { Software = null };
        page.Rebuild();
        Assert.Equal(Loc.Instance["Games_NotRead"], page.GamesNote);
        Assert.Equal("Games_None", GamesViewModel.NoteKey(fx.Host.Profile with { Software = new SoftwareInfo([], [], []) }, 0));
        Assert.Null(GamesViewModel.NoteKey(fx.Host.Profile, 1));
    }
}
