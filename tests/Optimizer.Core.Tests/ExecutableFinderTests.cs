using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Tests;

/// <summary>The program that draws the game, in the folder layouts of the common engines (sizes in bytes stand for megabytes).</summary>
public sealed class ExecutableFinderTests : IDisposable
{
    private readonly string _root = TestFolders.Create("exe");

    public void Dispose() => TestFolders.Delete(_root);

    private void Tree(params (string Path, int Size)[] files)
    {
        foreach (var (path, size) in files)
        {
            var full = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, new byte[size]);
        }
    }

    private string[] Find(KnownGame? known = null, string? entry = null) => ExecutableFinder.Find(_root, known, entry).Select(e => Path.GetRelativePath(_root, e)).ToArray();

    /// <summary>Bodycam: a small starter with the game's name in the root. The launcher names it; the settings must not.</summary>
    [Fact]
    public void UnrealGamesAreFoundBehindTheirStarter()
    {
        Tree(("Bodycam.exe", 4), (@"Bodycam\Binaries\Win64\Bodycam-Win64-Shipping.exe", 181), (@"Bodycam\Binaries\Win64\Bodycam-Win64-Shipping_BE.exe", 300),
            (@"Engine\Binaries\Win64\CrashReportClient.exe", 20), (@"Engine\Binaries\Win64\Editor-Win64-Shipping.exe", 500),
            (@"Bodycam\Plugins\Tool\Binaries\Win64\Tool-Win64-Shipping.exe", 400));
        Assert.Equal([@"Bodycam\Binaries\Win64\Bodycam-Win64-Shipping.exe"], Find(entry: "Bodycam.exe"));
    }

    /// <summary>Ready or Not: the installer of Epic's online services is the largest program of the folder.</summary>
    [Fact]
    public void AnInstallerIsNotTheGame()
    {
        Tree(("ReadyOrNot.exe", 3), (@"ReadyOrNot\Binaries\Win64\ReadyOrNotSteam-Win64-Shipping.exe", 155), (@"Engine\Extras\EpicOnlineServicesInstaller.exe", 304), ("EpicOnlineServicesInstaller.exe", 304));
        Assert.Equal([@"ReadyOrNot\Binaries\Win64\ReadyOrNotSteam-Win64-Shipping.exe"], Find());
    }

    /// <summary>Unreal games without the usual name (Rocket League, ARC Raiders), the Xbox build and one level deeper (Marvel Rivals).</summary>
    [Fact]
    public void UnrealGamesWithOtherNamesAndFolders()
    {
        Tree(("Pioneer.exe", 1), (@"PioneerGame\Binaries\Win64\PioneerGame.exe", 100), (@"PioneerGame\Binaries\Win64\EasyAntiCheat_launcher.exe", 200));
        Assert.Equal([@"PioneerGame\Binaries\Win64\PioneerGame.exe"], Find());
        Tree((@"A\B\Binaries\WinGDK\Game-WinGDK-Shipping.exe", 50));
        Assert.Equal([@"A\B\Binaries\WinGDK\Game-WinGDK-Shipping.exe"], Find());
    }

    /// <summary>A Source 2 game outside the catalog: its console tool is larger than the game.</summary>
    [Fact]
    public void Source2GamesAreNotTheirConsole()
    {
        Tree((@"game\bin\win64\newgame.exe", 30), (@"game\bin\win64\vconsole2.exe", 51), (@"game\bin\win64\newgamecfg.exe", 60), (@"content\other.exe", 90));
        Assert.Equal([@"game\bin\win64\newgame.exe"], Find());
    }

    [Fact]
    public void UnityGamesAreTheProgramWithADataFolder()
    {
        Tree(("Example.exe", 1), ("UnityPlayer.dll", 30), ("UnityCrashHandler64.exe", 2), (@"Example_Data\resources.assets", 5), (@"Example_Data\Plugins\big.exe", 90), ("Extra tool.exe", 60));
        Assert.Equal(["Example.exe"], Find());
    }

    /// <summary>A game with a launcher of its own, larger than the game, that Steam or Epic starts.</summary>
    [Fact]
    public void ASeparateLauncherIsNotTheGame()
    {
        Tree(("RainLauncher.exe", 200), (@"bin\x64\Rain.exe", 90), (@"bin\x64\crashpad_handler.exe", 100), (@"_CommonRedist\vc.exe", 300), ("unins000.exe", 150));
        Assert.Equal([@"bin\x64\Rain.exe"], Find(entry: "RainLauncher.exe"));
    }

    [Fact]
    public void TheLaunchersProgramGoesBeforeTheLargest()
    {
        Tree(("Editor.exe", 200), ("Game.exe", 90));
        Assert.Equal(["Game.exe"], Find(entry: "Game.exe"));
        Assert.Equal(["Editor.exe"], Find(entry: "Missing.exe"));
    }

    /// <summary>Games with "crash" in their name are games; a deep folder is only searched when nothing else was found.</summary>
    [Fact]
    public void TheLastResortsFindTheRest()
    {
        Tree((@"a\b\c\d\crashbandicoot4.exe", 10), (@"a\b\c\d\e\TooDeep.exe", 90));
        Assert.Equal([@"a\b\c\d\crashbandicoot4.exe"], Find());
        Tree(("Small.exe", 1));
        Assert.Equal(["Small.exe"], Find());
    }

    [Fact]
    public void AFolderWithoutAGameGivesNothing()
    {
        Tree(("setup.exe", 5), (@"Redist\dotNetFx.exe", 50));
        Assert.Empty(Find());
        Assert.Empty(ExecutableFinder.Find(Path.Combine(_root, "missing")));
    }

    /// <summary>Rainbow Six Siege has two copies of its program, and both can be the one that runs.</summary>
    [Fact]
    public void ConfirmedPathsOfTheCatalogGoFirst()
    {
        var siege = CatalogData.Current.Games.Games.Single(g => g.Id == "r6siege");
        Tree(("RainbowSix.exe", 90), (@"multiexe\RainbowSix.exe", 91), ("RainbowSixHelper.exe", 90), ("Bigger.exe", 200));
        Assert.Equal([@"multiexe\RainbowSix.exe", "RainbowSix.exe"], Find(siege));
    }

    /// <summary>Only the names are known: they are searched for, in the order of the catalog, and the rules apply when none is there.</summary>
    [Fact]
    public void KnownNamesAreSearchedFor()
    {
        var cod = CatalogData.Current.Games.Games.Single(g => g.Id == "cod");
        Assert.False(cod.ExeVerified);
        Tree(("bootstrapper.exe", 300), (@"cod26\cod26-cod.exe", 200), ("cod.exe", 50));
        Assert.Equal(["cod.exe", @"cod26\cod26-cod.exe"], Find(cod));
        // Minecraft runs in Java: a java.exe in its folder is not the game.
        Directory.Delete(_root, recursive: true);
        Tree((@"runtime\bin\javaw.exe", 10), ("Minecraft.Windows.exe", 5));
        Assert.Equal(["Minecraft.Windows.exe"], Find(CatalogData.Current.Games.Games.Single(g => g.Id == "minecraft")));
    }

    /// <summary>Out of time: exact names are still looked at, the folders are not.</summary>
    [Fact]
    public void WithoutTimeOnlyExactNamesCount()
    {
        Tree(("Game.exe", 5), ("Other.exe", 9));
        Assert.Empty(ExecutableFinder.Find(_root, outOfTime: () => true));
        Assert.Equal([Path.Combine(_root, "Game.exe")], ExecutableFinder.Find(_root, entry: "Game.exe", outOfTime: () => true));
    }

    /// <summary>A folder linked into the game leads elsewhere, in a circle in the worst case, and is not opened.</summary>
    [Fact]
    public void LinksAreNotFollowed()
    {
        Tree((@"game\Small.exe", 1));
        TestFolders.Junction(Path.Combine(_root, "game", "loop"), _root);
        Tree((@"outside\Big.exe", 90));
        TestFolders.Junction(Path.Combine(_root, "game", "link"), Path.Combine(_root, "outside"));
        Assert.Equal([Path.Combine(_root, "game", "Small.exe")], ExecutableFinder.Find(Path.Combine(_root, "game")));
    }
}
