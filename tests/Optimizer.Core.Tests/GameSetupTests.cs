using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>What the Games page builds on: games added by hand, the graphics card per game, the driver profile's own values, precompiled shaders.</summary>
public sealed class GameSetupTests : IDisposable
{
    private readonly string _folder = TestFolders.Create("added-games");
    private static GameCatalog Catalog => CatalogData.Current.Games;

    public void Dispose() => TestFolders.Delete(_folder);

    private string Program(string relative)
    {
        var path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not a program");
        return path;
    }

    [Fact]
    public void AnAddedGameIsAGameLikeTheOthers()
    {
        var exe = Program(@"My Game\MyGame.exe");
        var game = AddedGames.Resolve(new AddedGame(exe), Catalog)!;
        Assert.Equal(("MyGame", "", exe, true), (game.Name, game.Launcher, game.Executable, game.IsAdded));
        Assert.Equal([exe], game.Executables);
        Assert.Equal("MyGame", game.NameWithLauncher);
        // Its folder may be Downloads: only the program itself is the game.
        Assert.True(game.OwnsProgram(exe));
        Assert.False(game.OwnsProgram(Path.Combine(_folder, "My Game", "other.exe")));
        // A game the catalog knows by its program gets its name and facts.
        var known = AddedGames.Resolve(new AddedGame(Program(@"cs\cs2.exe")), Catalog)!;
        Assert.Equal(Catalog.OfProcess("cs2.exe")!.Id, known.CatalogId);
        Assert.Equal(Catalog.OfProcess("cs2.exe")!.Name, known.Name);
    }

    [Fact]
    public void APathIsCheckedEachTime()
    {
        var exe = Program(@"g\game.exe");
        Assert.Equal(AddedGameProblem.None, AddedGames.Check(exe, [], Catalog));
        Assert.Equal(AddedGameProblem.Known, AddedGames.Check(exe, [AddedGames.Resolve(new AddedGame(exe), Catalog)!], Catalog));
        Assert.Equal(AddedGameProblem.Helper, AddedGames.Check(Program(@"g\UnityCrashHandler64.exe"), [], Catalog));
        foreach (var bad in new[] { null, "", "game.exe", Path.Combine(_folder, "gone.exe"), Program(@"g\readme.txt"), @"\\server\share\game.exe",
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), Path.Combine(_folder, "g", "..", "g", "game.exe") })
            Assert.Equal(AddedGameProblem.NotUsable, AddedGames.Check(bad, [], Catalog));
        File.Delete(exe);
        Assert.Empty(AddedGames.ResolveAll([exe, null!], Catalog));
        Assert.Empty(AddedGames.ResolveAll(null, Catalog));
    }

    [Fact]
    public void AddedGamesJoinTheScanOnce()
    {
        var added = AddedGames.Resolve(new AddedGame(Program(@"g\game.exe")), Catalog)!;
        var steam = new InstalledGame("Other", GameLaunchers.Steam, @"D:\Other", @"D:\Other\other.exe");
        var software = new SoftwareInfo([], [], []) { Games = [steam] };
        Assert.Same(software, AddedGames.Merge(software, []));
        var once = AddedGames.Merge(software, [added, added]);
        Assert.Equal([steam, added], once.Games);
        // A quick rescan starts from the last result: nothing doubles, and a removed one goes.
        Assert.Equal([steam, added], AddedGames.Merge(once, [added]).Games);
        Assert.Equal([steam], AddedGames.Merge(once, []).Games);
        // The launcher lists it by now: its entry stays, the added one goes.
        var launcher = added with { IsAdded = false, Launcher = GameLaunchers.Steam };
        Assert.Equal([launcher], AddedGames.Merge(software with { Games = [launcher] }, [added]).Games);
    }

    [Fact]
    public void TheGraphicsCardIsReadForEveryProgramOfAGame()
    {
        using var fx = new EngineFixture();
        void Set(string exe, string data) => RegistryValue.Write(fx.Registry, Hive.User, GpuPreferences.Key, exe, "string", data);
        Set("a.exe", "SwapEffectUpgradeEnable=1;GpuPreference=2;");
        Set("b.exe", "GpuPreference=1;");
        Set("c.exe", "GpuPreference=1073741824;SpecificAdapter=1;");
        Assert.Equal([GpuChoice.HighPerformance, GpuChoice.PowerSaving, GpuChoice.Other, GpuChoice.WindowsDecides],
            new[] { "a.exe", "b.exe", "c.exe", "d.exe" }.Select(e => GpuPreferences.Of(fx.Registry, e)));
        GpuChoice Of(params string[] exes) => GpuPreferences.Of(fx.Registry, new InstalledGame("G", "Steam", @"D:\G", exes[0]) { Executables = exes });
        Assert.Equal(GpuChoice.HighPerformance, Of("a.exe"));
        Assert.Equal(GpuChoice.PowerSaving, Of("a.exe", "b.exe"));
        Assert.Equal(GpuChoice.WindowsDecides, Of("a.exe", "d.exe"));
        // Its own change with its own undo, under the explanation of the shared one.
        var fix = RuntimeFixes.GpuPreferenceFor(new InstalledGame("G", "Steam", @"D:\G", @"D:\G\g.exe"));
        Assert.Equal((RuntimeFixes.GpuPreferenceIdOf(new InstalledGame("G", "Steam", @"D:\G", @"D:\G\g.exe")), "fix.gpuPreference", "G"), (fix.Id, fix.DocId, fix.Subject));
        Assert.NotEqual("fix.gpuPreference", fix.Id);
    }

    /// <summary>Two added games can lie in one folder; the driver profile's change keeps them apart.</summary>
    [Fact]
    public void AddedGamesInOneFolderHaveChangesOfTheirOwn()
    {
        InstalledGame Game(string exe) => new(exe, "", @"D:\Games", $@"D:\Games\{exe}") { IsAdded = true };
        Assert.NotEqual(NvidiaGameProfile.IdOf(Game("a.exe")), NvidiaGameProfile.IdOf(Game("b.exe")));
    }

    [Theory]
    [InlineData(22631, "NVIDIA GeForce RTX 4070", Vendor.Nvidia, "32.0.16.2101", ShaderDelivery.WindowsTooOld)]
    [InlineData(26100, "NVIDIA GeForce RTX 4070", Vendor.Nvidia, "32.0.16.2101", ShaderDelivery.Ready)]
    [InlineData(26200, "NVIDIA GeForce RTX 4070", Vendor.Nvidia, "32.0.16.1047", ShaderDelivery.DriverTooOld)]
    [InlineData(26200, "NVIDIA GeForce GTX 1660", Vendor.Nvidia, "32.0.16.2101", ShaderDelivery.CardWithoutIt)]
    [InlineData(26200, "NVIDIA GeForce RTX 4070", Vendor.Nvidia, null, ShaderDelivery.Unknown)]
    [InlineData(26200, "AMD Radeon RX 7800 XT", Vendor.Amd, null, ShaderDelivery.Amd)]
    [InlineData(26200, "Intel(R) Arc(TM) B580", Vendor.Intel, null, ShaderDelivery.Intel)]
    public void PrecompiledShadersNeedWindowsCardAndDriver(int build, string card, Vendor vendor, string? driver, ShaderDelivery expected)
    {
        var pc = new HardwareProfile
        {
            Os = new Platform.BuildInfo(build, 0, "", "Professional", "Windows 11 Pro", Platform.CpuArchitecture.X64, false, null),
            Gpus = [new GpuInfo(card, vendor, @"PCI\VEN_0000&DEV_0000\1", driver, null, null, null, null, GpuKind.Discrete, null, null, null, 0, TriState.Unknown)],
        };
        Assert.Equal(expected, Catalog.ShaderDelivery.For(pc));
        Assert.Equal(ShaderDelivery.Unknown, Catalog.ShaderDelivery.For(new HardwareProfile { Os = new Platform.BuildInfo(26200, 0, "", "Professional", "", Platform.CpuArchitecture.X64, false, null) }));
    }
}
