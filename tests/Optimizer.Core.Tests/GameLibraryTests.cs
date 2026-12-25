using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware.Probes;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>The games of each launcher from made-up lists in a temp folder and the registry sandbox.</summary>
public sealed class GameLibraryTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _root = TestFolders.Create("games");
    private readonly SandboxRegistry _registry = new();

    public void Dispose()
    {
        _registry.Dispose();
        TestFolders.Delete(_root);
    }

    private GamePlaces Places(string[]? steam = null, string[]? xbox = null) =>
        new(_registry, Path.Combine(_root, "ProgramData"), Path.Combine(_root, "ProgramFilesX86"), steam ?? [], xbox ?? []);

    private IReadOnlyList<Hardware.InstalledGame> Games(string[]? steam = null, string[]? xbox = null) => GameLibrary.Read(Places(steam, xbox), CatalogData.Current.Games).Games;

    /// <summary>A file below the temp folder; returns the full path.</summary>
    private string File(string relative, string text = "x")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    private void Values(string key, params (string Name, string Value)[] values)
    {
        using var k = _registry.Open(Hive.Machine, key, writable: true, create: true)!;
        foreach (var (name, value) in values) k.SetValue(name, value);
    }

    private void Epic(string file, object item) => File($@"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\{file}.item", JsonSerializer.Serialize(item));

    [Fact]
    public void SteamGamesCarryTheirCatalogEntryAndTheSharedInstallersAreNoGame()
    {
        var exe = File(@"lib\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe");
        File(@"lib\steamapps\common\Steamworks Shared\_CommonRedist\x.exe");
        File(@"lib\steamapps\appmanifest_730.acf", "\"AppState\"\n{\n\t\"appid\"\t\t\"730\"\n\t\"name\"\t\t\"Counter-Strike 2\"\n\t\"installdir\"\t\t\"Counter-Strike Global Offensive\"\n}\n");
        File(@"lib\steamapps\appmanifest_228980.acf", "\"AppState\"\n{\n\"appid\" \"228980\"\n\"name\" \"Steamworks Common Redistributables\"\n\"installdir\" \"Steamworks Shared\"\n}\n");
        var game = Assert.Single(Games(steam: [Path.Combine(_root, "lib")]));
        Assert.Equal(("Counter-Strike 2", "Steam", "cs2", exe), (game.Name, game.Launcher, game.CatalogId, game.Executable));
    }

    /// <summary>One broken manifest costs one game; add-ons, engines and unfinished installs only protect their folder.</summary>
    [Fact]
    public void EpicManifestsAreReadOneByOne()
    {
        var fortnite = File(@"Epic\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe");
        File(@"Epic\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping_EAC_EOS.exe");
        File(@"Epic\UE\Engine\Binaries\Win64\UnrealEditor.exe");
        File(@"Epic\Half\Half.exe");
        var folder = Path.Combine(_root, "Epic");
        Epic("a", new { DisplayName = "Fortnite", InstallLocation = $@"{folder}\Fortnite", LaunchExecutable = "FortniteGame/Binaries/Win64/FortniteClient-Win64-Shipping_EAC_EOS.exe", AppName = "Fortnite", MainGameAppName = "Fortnite", AppCategories = new[] { "public", "games", "applications" } });
        Epic("b", new { DisplayName = "Costumes", InstallLocation = $@"{folder}\Fortnite", LaunchExecutable = "", AppName = "Dlc", MainGameAppName = "Fortnite", AppCategories = new[] { "public", "addons" } });
        Epic("c", new { DisplayName = "Unreal Engine", InstallLocation = $@"{folder}\UE", AppName = "UE_5.7", AppCategories = new[] { "public", "engines" } });
        Epic("d", new { DisplayName = "Half", InstallLocation = $@"{folder}\Half", AppName = "Half", bIsIncompleteInstall = true });
        Epic("gone", new { DisplayName = "Gone", InstallLocation = $@"{folder}\Gone", AppName = "Gone" });
        Epic("odd", new { DisplayName = 5, InstallLocation = new[] { 1 }, AppName = true });
        File(@"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\empty.item", "");
        File(@"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\broken.item", "{ \"DisplayName\": ");

        var (games, folders) = GameLibrary.Read(Places(), CatalogData.Current.Games);
        var game = Assert.Single(games);
        Assert.Equal(("Fortnite", "Epic Games", "fortnite", fortnite), (game.Name, game.Launcher, game.CatalogId, game.Executable));
        Assert.Equal([$@"{folder}\Fortnite", $@"{folder}\Half", $@"{folder}\UE"], folders.Order());
    }

    [Fact]
    public void GogGamesNameTheirProgram()
    {
        var exe = File(@"GOG\Example\start\Example.exe");
        File(@"GOG\Example\bigger.exe", new string('x', 100));
        Values($@"{GogGames.Key}\1", ("gameName", "Example\u2122 Game"), ("path", $@"{_root}\GOG\Example"), ("exe", exe), ("dependsOn", ""));
        Values($@"{GogGames.Key}\2", ("gameName", "Example Add-on"), ("path", $@"{_root}\GOG\Example"), ("dependsOn", "1"));
        var game = Assert.Single(Games());
        Assert.Equal(("Example\u2122 Game", "GOG", exe), (game.Name, game.Launcher, game.Executable));
        Assert.Null(game.CatalogId);
    }

    [Fact]
    public void UbisoftNamesComeFromTheUninstallListOrTheFolder()
    {
        File(@"Ubi\Anno\Anno.exe");
        File(@"Ubi\Unnamed\Game.exe");
        const string installs = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs";
        Values($@"{installs}\10", ("InstallDir", $"{_root}/Ubi/Anno/".Replace('\\', '/')));
        Values($@"{installs}\11", ("InstallDir", $"{_root}/Ubi/Unnamed/".Replace('\\', '/')));
        Values(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install 10", ("DisplayName", "Anno 1800"));
        Assert.Equal([("Anno 1800", $@"{_root}\Ubi\Anno"), ("Unnamed", $@"{_root}\Ubi\Unnamed")], Games().Select(g => (g.Name, g.InstallDir)));
    }

    /// <summary>EA, Battle.net and Rockstar games are recognized by the uninstall command; other programs of the list are not games.</summary>
    [Fact]
    public void UninstallEntriesOfLaunchersAreGames()
    {
        const string list = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var sea = File(@"EA\Sea\SeaOfSolitude.exe");
        File(@"EA\Sea\Tool.exe", new string('x', 100));
        File(@"EA\Sea\__Installer\installerdata.xml", """
            <DiPManifest version="4.0"><runtime>
              <launcher><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\X\Install Dir]Trial.exe</filePath><trial>1</trial></launcher>
              <launcher><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\X\Install Dir]SeaOfSolitude.exe</filePath><trial>0</trial></launcher>
            </runtime></DiPManifest>
            """);
        Values($@"{list}\{{EA}}", ("DisplayName", "Sea of Solitude"), ("InstallLocation", $@"{_root}\EA\Sea\"), ("UninstallString", "\"C:\\Program Files\\Common Files\\EAInstaller\\Sea\\Cleanup.exe\" uninstall_game -autologging"));
        var wow = File(@"Blizzard\World of Warcraft\_retail_\Wow.exe");
        Values($@"{list}\World of Warcraft", ("DisplayName", "World of Warcraft"), ("InstallLocation", $@"{_root}\Blizzard\World of Warcraft"),
            ("UninstallString", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --lang=enUS --uid=wow_enus --displayname=\"World of Warcraft\""));
        File(@"Blizzard\Overwatch Test\Overwatch.exe");
        Values($@"{list}\Overwatch Test", ("DisplayName", "Overwatch Test"), ("InstallLocation", $@"{_root}\Blizzard\Overwatch Test"), ("UninstallString", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --uid=prometheus_test --x"));
        var gta = File(@"Rockstar\GTAV\GTA5.exe");
        File(@"Rockstar\GTAV\PlayGTAV.exe", new string('x', 100));
        Values($@"{list}\{{GTA}}", ("DisplayName", "Grand Theft Auto V"), ("InstallLocation", $@"{_root}\Rockstar\GTAV"), ("UninstallString", "\"C:\\Program Files\\Rockstar Games\\Launcher\\Launcher.exe\" -enableFullMode -uninstall=gta5"));
        // The launcher itself stands in the list with the same command.
        File(@"Rockstar\Launcher\Launcher.exe");
        Values($@"{list}\Rockstar Games Launcher", ("DisplayName", "Rockstar Games Launcher"), ("InstallLocation", $@"{_root}\Rockstar\Launcher"), ("UninstallString", "\"C:\\Program Files\\Rockstar Games\\Launcher\\uninstall.exe\" -enableFullMode -uninstall=launcher"));
        File(@"Tool\Tool.exe");
        Values($@"{list}\Tool", ("DisplayName", "Some tool"), ("InstallLocation", $@"{_root}\Tool"), ("UninstallString", $@"{_root}\Tool\uninstall.exe"));

        Assert.Equal([("EA app", "Sea of Solitude", null, sea), ("Battle.net", "World of Warcraft", "wow", wow), ("Rockstar Games", "Grand Theft Auto V", "gtav", gta)],
            Games().Select(g => (g.Launcher, g.Name, g.CatalogId, g.Executable!)));
    }

    [Fact]
    public void RiotProductsAreReadWithoutTheClient()
    {
        var exe = File(@"Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe");
        File(@"Riot Games\VALORANT\live\VALORANT.exe");
        File(@"Riot Games\Riot Client\RiotClientServices.exe");
        string Settings(string folder, string name) => $"locale_data:\n    default_locale: \"en_US\"\nproduct_install_full_path: \"{_root.Replace('\\', '/')}/{folder}\"\nshortcut_name: \"{name}.lnk\"\n";
        File(@"ProgramData\Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml", Settings("Riot Games/VALORANT/live", "VALORANT"));
        File(@"ProgramData\Riot Games\Metadata\Riot Client.\Riot Client.product_settings.yaml", Settings("Riot Games/Riot Client", "Riot Client"));
        var game = Assert.Single(Games());
        Assert.Equal(("VALORANT", "Riot", "valorant", exe), (game.Name, game.Launcher, game.CatalogId, game.Executable));
    }

    /// <summary>The program from MicrosoftGame.config, and the Minecraft Launcher from the Store as Minecraft without a program.</summary>
    [Fact]
    public void XboxGamesComeFromTheirConfigFile()
    {
        var exe = File(@"XboxGames\Example\Content\bin\Example.exe");
        File(@"XboxGames\Example\Content\Bigger.exe", new string('x', 100));
        string Config(string name, string exes) => $"<?xml version=\"1.0\" encoding=\"utf-8\"?><Game configVersion=\"1\"><ExecutableList>{exes}</ExecutableList><ShellVisuals DefaultDisplayName=\"{name}\" /></Game>";
        File(@"XboxGames\Example\Content\MicrosoftGame.config", Config("ms-resource:Title", "<Executable Name=\"Dev.exe\" IsDevOnly=\"true\" /><Executable Name=\"bin\\Example.exe\" TargetDeviceFamily=\"PC\" />"));
        File(@"XboxGames\Minecraft Launcher\Content\Minecraft.exe");
        File(@"XboxGames\Minecraft Launcher\Content\MicrosoftGame.config", Config("Minecraft Launcher", "<Executable Name=\"Minecraft.exe\" />"));
        // An entity that would load a file from another computer is refused, and only that game is missing.
        File(@"XboxGames\Evil\Content\Evil.exe");
        File(@"XboxGames\Evil\Content\MicrosoftGame.config", "<!DOCTYPE g [<!ENTITY x SYSTEM \"\\\\unreachable.invalid\\share\\x\">]><Game><ShellVisuals DefaultDisplayName=\"&x;\" /></Game>");
        var games = Games(xbox: [Path.Combine(_root, "XboxGames")]);
        Assert.Equal([("Example", exe), ("Minecraft", null)], games.Select(g => (g.Name, g.Executable)));
        Assert.Equal((GameLaunchers.Minecraft, "minecraft", true, null), (games[1].Launcher, games[1].CatalogId, games[1].FilesElsewhere, games[1].DriveRoot));
    }

    /// <summary>A game two launchers know is listed once, under the first of them.</summary>
    [Fact]
    public void AGameOfTwoLaunchersIsListedOnce()
    {
        File(@"lib\steamapps\common\Siege\Game.exe");
        File(@"lib\steamapps\appmanifest_5.acf", "\"appid\" \"5\"\n\"name\" \"Siege\"\n\"installdir\" \"Siege\"\n");
        Values(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\5", ("InstallDir", $@"{_root}\LIB\steamapps\common\siege\"));
        Assert.Equal("Steam", Assert.Single(Games(steam: [Path.Combine(_root, "lib")])).Launcher);
    }

    /// <summary>Standard users can write most lists: no network path, drive root, Windows folder or way out of a folder is taken.</summary>
    [Theory]
    [InlineData(@"\\unreachable.invalid\share\Game")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData(@"C:\")]
    [InlineData(@"C:")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:/Windows/System32/")]
    [InlineData(@"C:\Users\..\Windows")]
    [InlineData(@"C:\Users:stream")]
    [InlineData(@"Users\Public")]
    [InlineData("")]
    [InlineData(null)]
    public void FoldersThatAreNoGameFolderAreRefused(string? folder) => Assert.Null(GameRules.Folder(folder));

    [Fact]
    public void ProgramsStayInsideTheGame()
    {
        var exe = File(@"Game\bin\Game.exe");
        File("Outside.exe");
        var game = Path.Combine(_root, "Game");
        Assert.Equal(exe, GameRules.ProgramIn(game, "bin/Game.exe"));
        Assert.Null(GameRules.ProgramIn(game, @"..\Outside.exe"));
        Assert.Null(GameRules.ProgramIn(game, Path.Combine(_root, "Outside.exe")));
        Assert.Null(GameRules.ProgramIn(game, "bin"));
        Assert.Null(GameRules.ProgramIn(game, @"bin\Game.exe:stream.exe"));
        Assert.Null(GameRules.ProgramIn(game, "bin/Missing.exe"));
        TestFolders.Junction(Path.Combine(game, "link"), _root);
        Assert.Null(GameRules.ProgramIn(game, @"link\Outside.exe"));
    }

    /// <summary>A game moved to another place with a link keeps its folder, and the drive its files are really on is known.</summary>
    [Fact]
    public void AMovedGameIsFollowedToItsRealFolder()
    {
        File(@"Moved\Game.exe");
        var link = Path.Combine(_root, "Game");
        TestFolders.Junction(link, Path.Combine(_root, "Moved"));
        Assert.Equal((link, Path.Combine(_root, "Moved")), GameRules.Folder(link));
        Assert.Equal((Path.Combine(_root, "Moved"), null), GameRules.Folder(Path.Combine(_root, "Moved")));
        // The storage page protects both.
        Values($@"{GogGames.Key}\1", ("gameName", "Game"), ("path", link));
        var (games, folders) = GameLibrary.Read(Places(), CatalogData.Current.Games);
        Assert.Equal(Path.Combine(_root, "Moved"), Assert.Single(games).RealFolder);
        Assert.Equal([link, Path.Combine(_root, "Moved")], folders);
    }

    [Theory]
    [InlineData("  Half-Life\u2122 2\r\n", "Half-Life\u2122 2")]
    [InlineData("[REDACTED]", "[REDACTED]")]
    [InlineData("[Win](https://example.com)", "[Win] (https: //example.com)")]
    [InlineData("<https://example.com>", "https: //example.com")]
    [InlineData("Update: HTTP://evil.example", "Update: HTTP: //evil.example")]
    [InlineData("See WWW.evil.example", "See WWW .evil.example")]
    [InlineData("ftp://x mailto:a@b.c tel:123", "ftp: //x mailto: a@b.c tel: 123")]
    [InlineData("Tom Clancy's Rainbow Six: Siege", "Tom Clancy's Rainbow Six: Siege")]
    [InlineData("\u202Eemag", "emag")]
    [InlineData("@yes", "yes")]
    [InlineData("\t", "Folder")]
    [InlineData(null, "Folder")]
    public void NamesAreOnlyText(string? raw, string shown) => Assert.Equal(shown, GameRules.Name(raw, @"D:\Games\Folder"));

    /// <summary>The folder's name stands in for a missing one, and a folder can be called like an address too.</summary>
    [Fact]
    public void TheFoldersNameIsOnlyTextToo() => Assert.Equal("www .evil.example", GameRules.Name(null, @"D:\Games\www.evil.example"));

    /// <summary>The real libraries of this PC (read-only): what was found, and how long it took.</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public void ListTheGamesOfThisPc()
    {
        SoftwareProbe.Read(CatalogData.Current);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var software = SoftwareProbe.Read(CatalogData.Current, System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value);
        output.WriteLine($"{watch.ElapsedMilliseconds} ms, launchers: {string.Join(", ", software.Launchers)}");
        output.WriteLine($"recordings: {(software.RecordingFolders is { } r ? string.Join(", ", r) : "unknown")}");
        foreach (var g in software.Games)
        {
            output.WriteLine($"{g.Name} ({g.Launcher}, {g.CatalogId ?? "not in the catalog"}) {g.InstallDir}");
            foreach (var exe in g.Executables) output.WriteLine($"    {Path.GetRelativePath(g.InstallDir, exe)}");
            Assert.All(g.Executables, e => Assert.True(System.IO.File.Exists(e)));
            // An Unreal game is found by the program that renders, not by its starter.
            if (g.Executable is { } main && Directory.EnumerateDirectories(g.InstallDir).Any(d => Directory.Exists(Path.Combine(d, "Binaries", "Win64"))
                    && Directory.EnumerateFiles(Path.Combine(d, "Binaries", "Win64"), "*-Win64-Shipping.exe").Any()))
                Assert.EndsWith("-Shipping.exe", main, StringComparison.OrdinalIgnoreCase);
        }
    }
}
