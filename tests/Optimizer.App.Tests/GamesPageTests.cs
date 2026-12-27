using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;
using Optimizer.Core.Measure;
using Optimizer.Core.Search;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// Games on fakes: which games are listed and with what warning, what an open row says and changes (driver profile, graphics
/// card), games added by hand, and which part of the tab Graphics driver shows. No game is started and no window opens.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class GamesPageTests : IDisposable
{
    private readonly AppFixture _fx = new();
    private readonly string _folder = TestFolders.Create("games-page");
    private readonly AppSettings _settings = new();
    private int _saved;

    public void Dispose()
    {
        _fx.Dispose();
        TestFolders.Delete(_folder);
    }

    private static GpuInfo Gpu(string name, Vendor vendor, GpuKind kind = GpuKind.Discrete) =>
        new(name, vendor, @"PCI\VEN_0000&DEV_0000\1", null, null, null, null, null, kind, null, null, null, 0, TriState.Unknown);

    private static readonly GpuInfo Rtx = Gpu("NVIDIA GeForce RTX 4070", Vendor.Nvidia), Virtual = Gpu("Virtual Display", Vendor.Unknown, GpuKind.Virtual), Integrated = Gpu("AMD Radeon(TM) Graphics", Vendor.Amd, GpuKind.Integrated);

    private static InstalledGame Game(string name, string? exe = "game.exe", string drive = "D", string launcher = GameLaunchers.Steam) =>
        new(name, launcher, $@"{drive}:\Games\{name}", exe is null ? null : $@"{drive}:\Games\{name}\{exe}");

    private static readonly FirmwareInfo Firmware = new(true, TriState.No, TriState.Yes, "2.0", TriState.Yes, 0, false, false, false, false, "", "", null, "", "", PartitionStyle.Gpt);

    private async Task<GamesViewModel> PageAsync(IReadOnlyList<GpuInfo> gpus, params InstalledGame[] games)
    {
        _fx.Host.Profile = _fx.Host.Profile! with
        {
            Gpus = gpus,
            Firmware = Firmware,
            Software = new SoftwareInfo([], [], []) { Games = games },
            Storage = new StorageInfo(
                [new PhysicalDisk(0, "Samsung 990", DiskMedia.Ssd, DiskBus.Nvme, 1000, DiskHealthStatus.Healthy, false), new PhysicalDisk(1, "ST1000", DiskMedia.Hdd, DiskBus.Sata, 1000, DiskHealthStatus.Healthy, false)],
                [new Volume(@"D:\", "", 1000, 500, 0, false), new Volume(@"E:\", "", 1000, 500, 1, false)]),
        };
        _fx.Host.Facts.Set("gpu.hasNvidia", gpus.Any(g => g.Vendor == Vendor.Nvidia));
        var page = new GamesViewModel(_fx.Host, _fx.Services, _fx.Dialogs) { Settings = _settings, SaveSettings = () => _saved++, BenchFolder = _folder };
        await page.EnsureLoadedAsync();
        return page;
    }

    /// <summary>The changes in place, without the engine's own for the session's restore point.</summary>
    private List<string> Changes(string prefix = "nvidia.") => [.. _fx.Services.Store.All().Select(b => b.TweakId).Where(id => id.StartsWith(prefix, StringComparison.Ordinal))];

    /// <summary>The search finds a game by its name, its short name and its program, and opens its row.</summary>
    [Fact]
    public async Task TheSearchFindsAGameAndOpensItsRow()
    {
        var page = await PageAsync([Rtx], Game("Counter-Strike 2", "cs2.exe") with { CatalogId = "cs2" }, Game("Hades II", "Hades2.exe"));
        foreach (var words in new[] { "counter-strike", "cs2", "counter strike 2" })
        {
            var hit = _fx.Services.Search.Search(words)[0];
            Assert.Equal((SearchKind.Game, "Games", "Counter-Strike 2"), (hit.Kind, hit.Page, hit.Title));
            page.GameSearch = "hades";
            await page.RevealAsync(hit.ItemId);
            Assert.Equal(("", "Counter-Strike 2"), (page.GameSearch, page.Games.Single(g => g.IsExpanded).Name));
            page.Games.Single(g => g.IsExpanded).IsExpanded = false;
        }
        // One that is gone by now opens nothing.
        await page.RevealAsync("game:steam:gone");
        Assert.DoesNotContain(page.Games, g => g.IsExpanded);
    }

    private static async Task<GameDetails> OpenAsync(GamesViewModel page, int row = 0)
    {
        page.Games[row].IsExpanded = true;
        var details = page.Games[row].Details!;
        await SingleThread.Until(() => details.IsRead, "the game's settings");
        return details;
    }

    [Fact]
    public void OnlyAReadListWithoutNvidiaSaysNoNvidia()
    {
        Assert.Equal((true, false), GamesViewModel.NvidiaCards([Gpu("Intel(R) UHD Graphics 770", Vendor.Intel), Rtx]));
        Assert.Equal((false, true), GamesViewModel.NvidiaCards([Gpu("AMD Radeon RX 7800 XT", Vendor.Amd)]));
        // The card read failed or timed out (the scan keeps no list), or found nothing: neither card.
        Assert.Equal((false, false), GamesViewModel.NvidiaCards(null));
        Assert.Equal((false, false), GamesViewModel.NvidiaCards([]));
    }

    /// <summary>By name with the ones that need a look first; an entry without a program is named, not listed; Minecraft's files are elsewhere.</summary>
    [Fact]
    public void TheListPutsWarningsFirstAndLeavesOutBrokenEntries() => SingleThread.Run(async () =>
    {
        var page = await PageAsync([Rtx], Game("Zeta", drive: "E"), Game("Beta"), Game("Gone", exe: null), Game("Alpha"),
            new("Minecraft", GameLaunchers.Minecraft, @"C:\XboxGames\Minecraft Launcher", null) { FilesElsewhere = true });
        Assert.Equal(["Zeta", "Alpha", "Beta", "Minecraft"], page.Games.Select(g => g.Name));
        Assert.Equal(Loc.Instance["Games_WarnHdd"], page.Games[0].Warning);
        Assert.All(page.Games.Skip(1), g => Assert.Null(g.Warning));
        Assert.Equal("Steam, hard disk, drive E:", page.Games[0].Meta);
        Assert.Equal("Steam, SSD, drive D:", page.Games[1].Meta);
        Assert.Equal("Minecraft Launcher", page.Games[3].Meta);
        Assert.Equal("4 games. One of them shows a warning.", page.Summary);
        Assert.Contains("Gone", page.LeftOut);
        // Between the parts that stand above the games and what is new in Windows for games.
        Assert.IsType<GamesTopRow>(page.Rows[0]);
        Assert.IsType<GameFeaturesRow>(page.Rows[^1]);
        Assert.Equal(6, page.Rows.Count);
        // A closed row has built nothing of its details.
        Assert.All(page.Games, g => Assert.Null(g.Details));
    });

    /// <summary>What keeps a game from starting comes before the slow graphics card, and that before the hard disk.</summary>
    [Fact]
    public void ARowShowsItsMostSeriousWarning() => SingleThread.Run(async () =>
    {
        var valorant = new InstalledGame("VALORANT", GameLaunchers.Riot, @"E:\Riot", @"E:\Riot\VALORANT-Win64-Shipping.exe") { CatalogId = "valorant" };
        var slow = Game("Slow", drive: "E");
        foreach (var exe in new[] { valorant.Executable!, slow.Executable! })
            RegistryValue.Write(_fx.Pc.Registry, Hive.User, GpuPreferences.Key, exe, "string", "GpuPreference=1;");
        var page = await PageAsync([Integrated, Rtx], valorant, slow);
        Assert.Equal(Loc.Instance["Games_WarnPowerSaving"], page.Games[0].Warning);
        Assert.Contains("Secure Boot", page.Games[1].Warning);
        Assert.Contains("Vanguard", page.Games[1].Warning);
        // All that is missing is named, not only one thing.
        _fx.Host.Profile = _fx.Host.Profile! with { Firmware = Firmware with { TpmPresent = TriState.No } };
        page.Rebuild();
        Assert.Contains("Secure Boot, TPM 2.0", page.Games.Single(g => g.Name == "VALORANT").Warning);
    });

    /// <summary>An empty list says why: the scan still runs, the programs are still being read or could not be, or there is no game.</summary>
    [Fact]
    public async Task AnEmptyListSaysWhy()
    {
        var page = new GamesViewModel(_fx.Host, _fx.Services, _fx.Dialogs);
        _fx.Host.Profile = null;
        await page.EnsureLoadedAsync();
        Assert.Equal(Loc.Instance["Games_Scanning"], page.GamesNote);
        _fx.Host.Profile = new FakePageHost().Profile! with { Software = null };
        page.Rebuild();
        Assert.Equal(Loc.Instance["Games_NotRead"], page.GamesNote);
        _fx.Host.Profile = _fx.Host.Profile with { StillReading = new HashSet<string> { Optimizer.Core.Hardware.ScanPart.Software } };
        page.Rebuild();
        Assert.Equal(Loc.Instance["Scan_StillReadingDetails"], page.GamesNote);
        Assert.Equal("Games_None", GamesViewModel.NoteKey(_fx.Host.Profile with { Software = new SoftwareInfo([], [], []) }, 0));
        Assert.Null(GamesViewModel.NoteKey(_fx.Host.Profile, 1));
    }

    /// <summary>A rescan changes the rows in place: an open row stays the same object, so it stays open and keeps the focus.</summary>
    [Fact]
    public void ARescanKeepsTheRows() => SingleThread.Run(async () =>
    {
        var page = await PageAsync([Rtx], [.. Enumerable.Range(1, 200).Select(i => Game($"Game {i:000}"))]);
        await OpenAsync(page, 5);
        var before = page.Rows.ToList();
        page.Rebuild();
        Assert.Equal(before, page.Rows);
        Assert.True(page.Games[5].IsExpanded);
        Assert.Equal(1, page.Games.Count(g => g.Details is not null));
        page.GameSearch = "game 00";
        Assert.Equal(9, page.Rows.OfType<GameRow>().Count());
        page.GameSearch = "nothing";
        Assert.True(page.GamesNoMatch);
    });

    /// <summary>One change for the game: a second choice replaces the first, the power mode joins it, and one undo restores all.</summary>
    [Fact]
    public void TheDriverProfileIsOneChangeWithOneUndo() => SingleThread.Run(async () =>
    {
        var game = Game("Beta");
        var values = _fx.Pc.Nvidia.Values;
        values[(game.Executable!, Nvapi.SettingFrameRateLimiter)] = 90;
        var before = values.ToDictionary(v => v.Key, v => v.Value);
        uint? Value(uint id) => values.TryGetValue((game.Executable!, id), out var v) ? v : null;
        var page = await PageAsync([Rtx], game);
        var details = await OpenAsync(page);
        Assert.True(details.ShowProfile);
        Assert.False(details.ProfileChanged);
        Assert.Equal(4, details.Driver.Count);

        await details.ChooseCommand.ExecuteAsync(GameProfileChoice.LowestDelay);
        Assert.Equal((Nvapi.VSyncForceOff, Nvapi.FrameRateLimitOff), (Value(Nvapi.SettingVSyncMode)!.Value, Value(Nvapi.SettingFrameRateLimiter)!.Value));
        Assert.Contains(Loc.Instance["Games_LowestDelay"], details.ProfileNow);
        details.PowerMax = true;
        await SingleThread.Until(() => Value(Nvapi.SettingPreferredPState) == Nvapi.PStatePreferMax && !ChangeGate.Instance.Busy, "the power mode");
        await details.ReadAsync();
        Assert.Equal(Nvapi.VSyncForceOff, Value(Nvapi.SettingVSyncMode));
        Assert.True(details.PowerMax);

        await details.ChooseCommand.ExecuteAsync(GameProfileChoice.NoTearing);
        Assert.Equal((Nvapi.VSyncForceOn, 90u, Nvapi.PStatePreferMax), (Value(Nvapi.SettingVSyncMode)!.Value, Value(Nvapi.SettingFrameRateLimiter)!.Value, Value(Nvapi.SettingPreferredPState)!.Value));
        Assert.Single(Changes());

        // The same choice again asks nothing and says so.
        var asked = _fx.Dialogs.ConfirmApplyCalls;
        await details.ChooseCommand.ExecuteAsync(GameProfileChoice.NoTearing);
        Assert.Equal(asked, _fx.Dialogs.ConfirmApplyCalls);
        Assert.Equal(Loc.Instance["Result_NothingToDo"], _fx.Host.Results[^1].Text);

        await details.UndoProfileCommand.ExecuteAsync(null);
        Assert.Equal(before, values);
        Assert.False(details.ProfileChanged);
        Assert.Empty(Changes());
    });

    /// <summary>Cancel: the switch shows again what is set. A change 1.x made for the power mode alone is undone as itself.</summary>
    [Fact]
    public void ThePowerSwitchFollowsWhatIsSet() => SingleThread.Run(async () =>
    {
        var game = Game("Beta");
        var page = await PageAsync([Rtx], game);
        var details = await OpenAsync(page);
        _fx.Dialogs.ConfirmApplyResult = null;
        details.PowerMax = true;
        await SingleThread.Until(() => !details.PowerMax, "the switch to go back");
        Assert.Empty(_fx.Pc.Nvidia.Values);

        _fx.Dialogs.ConfirmApplyResult = new ConfirmResult(false);
        Assert.True(await _fx.Runner.ApplyAsync(DeviceTweaks.NvidiaGameMaxPerformance(game)));
        await details.ReadAsync();
        Assert.True(details.PowerMax);
        Assert.False(details.ProfileChanged);
        details.PowerMax = false;
        await SingleThread.Until(() => _fx.Pc.Nvidia.Values.Count == 0 && !ChangeGate.Instance.Busy, "the undo of the old change");
        Assert.Empty(Changes());
    });

    [Fact]
    public void TheGraphicsCardHasAFixWithAnUndo() => SingleThread.Run(async () =>
    {
        var game = Game("Beta");
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, GpuPreferences.Key, game.Executable!, "string", "SwapEffectUpgradeEnable=1;GpuPreference=1;");
        var page = await PageAsync([Integrated, Rtx], game);
        var details = await OpenAsync(page);
        Assert.Contains("AMD Radeon", details.GpuText);
        Assert.Equal(Loc.Instance["Games_GpuFix"], details.GpuButton);
        await details.ChangeGpuCommand.ExecuteAsync(null);
        Assert.Equal(GpuChoice.HighPerformance, GpuPreferences.Of(_fx.Pc.Registry, game));
        Assert.Contains("RTX 4070", details.GpuText);
        Assert.Equal(Loc.Instance["Tweak_Undo"], details.GpuButton);
        page.Rebuild();
        Assert.Null(page.Games[0].Warning);
        await details.ChangeGpuCommand.ExecuteAsync(null);
        Assert.Equal("SwapEffectUpgradeEnable=1;GpuPreference=1;", RegistryValue.Read(_fx.Pc.Registry, Hive.User, GpuPreferences.Key, game.Executable!).Data);

        // One card, and a packaged game: nothing to fix.
        page = await PageAsync([Virtual, Rtx], game);
        details = await OpenAsync(page);
        Assert.Null(details.GpuButton);
        Assert.Equal("NVIDIA GeForce RTX 4070, the only one in this PC", details.GpuText);
        page = await PageAsync([Integrated, Rtx], Game("Forza", launcher: GameLaunchers.Xbox));
        details = await OpenAsync(page);
        Assert.Null(details.GpuButton);
        Assert.Equal(Loc.Instance["Games_GpuXbox"], details.GpuText);
    });

    /// <summary>
    /// 1.8.5 (and the fix on the Overview) made one change for all games, with one program per game. A second program of the
    /// game joins that change instead of being refused as a conflict with it, and one undo takes back everything. What the
    /// user has set differently since then for another game stays as it is.
    /// </summary>
    [Fact]
    public void AGameOfTheChangeForAllGamesIsFixedAndUndoneThere() => SingleThread.Run(async () =>
    {
        const string first = @"D:\SteamLibrary\Sample\a.exe", second = @"D:\SteamLibrary\Sample\b.exe", other = @"D:\Games\Other\game.exe", own = @"D:\Games\Own\game.exe";
        string? Set(string exe) => RegistryValue.Read(_fx.Pc.Registry, Hive.User, GpuPreferences.Key, exe).Data;
        void Write(string exe, string value) => RegistryValue.Write(_fx.Pc.Registry, Hive.User, GpuPreferences.Key, exe, "string", $"GpuPreference={value};");
        File.Copy(RepoPaths.Of185("fix.gpuPreference.json"), Path.Combine(_fx.Pc.Store.BackupFolder, "fix.gpuPreference.json"));
        Write(first, "2");
        var sample = new InstalledGame("Sample Game", GameLaunchers.Steam, @"D:\SteamLibrary\Sample", first) { Executables = [first, second] };
        var page = await PageAsync([Integrated, Rtx], sample, Game("Own"));

        var details = await OpenAsync(page, page.Games.ToList().FindIndex(g => g.Name == "Sample Game"));
        Assert.Equal(Loc.Instance["Games_GpuFix"], details.GpuButton);
        await details.ChangeGpuCommand.ExecuteAsync(null);
        Assert.Equal(("GpuPreference=2;", "GpuPreference=2;"), (Set(first), Set(second)));
        Assert.Equal(Loc.Instance["Tweak_Undo"], details.GpuButton);
        Assert.Equal(["fix.gpuPreference"], Changes("fix."));

        // The Overview's fix added another game, which the user then changed in Windows; and one program was reset.
        Assert.True(await _fx.Runner.ApplyAsync(RuntimeFixes.GpuPreference([sample, new InstalledGame("Other", GameLaunchers.Steam, @"D:\Games\Other", other)])));
        Write(other, "1");
        Write(second, "0");
        await details.ReadAsync();
        Assert.Equal(Loc.Instance["Games_GpuFix"], details.GpuButton);
        await details.ChangeGpuCommand.ExecuteAsync(null);
        Assert.Equal(("GpuPreference=2;", "GpuPreference=1;"), (Set(second), Set(other)));

        // A game the change does not hold keeps a change of its own.
        var alone = await OpenAsync(page, page.Games.ToList().FindIndex(g => g.Name == "Own"));
        await alone.ChangeGpuCommand.ExecuteAsync(null);
        Assert.Equal(2, Changes("fix.").Count);

        await details.ChangeGpuCommand.ExecuteAsync(null);
        Assert.Equal((null, null, "GpuPreference=2;"), (Set(first), Set(second), Set(own)));
        Assert.Equal(Loc.Instance["Games_GpuFix"], details.GpuButton);
    });

    /// <summary>What an open row says about the game: anti-cheat, last measurement, the maker's tips with their page.</summary>
    [Fact]
    public void AnOpenRowNamesAntiCheatMeasurementAndTips() => SingleThread.Run(async () =>
    {
        var day = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        SavedRun Run(int hour, double fps) => new(day.AddHours(hour), new FrameStats(1000, 30, fps, fps / 2, 10, ""));
        BenchmarkStore.Save(_folder, new SavedBenchmark("valorant-win64-shipping.exe", day, [new RunSet(1, [Run(2, 240)]), new RunSet(2, [Run(1, 100)])]));
        var valorant = new InstalledGame("VALORANT", GameLaunchers.Riot, @"D:\Riot", @"D:\Riot\VALORANT-Win64-Shipping.exe") { CatalogId = "valorant" };
        var page = await PageAsync([Gpu("AMD Radeon RX 7800 XT", Vendor.Amd)], valorant, Game("Unlisted"));
        var details = await OpenAsync(page);
        Assert.StartsWith("Riot Vanguard: ", details.AntiCheatText);
        Assert.Contains("240 FPS", details.LastText);
        Assert.False(details.ShowProfile);
        Assert.Equal(Loc.Instance["Games_ProfileOther"], details.ProfileNote);
        Assert.All(details.Tips, t => Assert.StartsWith("https://", t.Url));
        var unlisted = await OpenAsync(page, 1);
        Assert.Equal(Loc.Instance["Games_AntiCheatUnknown"], unlisted.AntiCheatText);
        Assert.Equal(Loc.Instance["Games_LastNone"], unlisted.LastText);
        Assert.False(unlisted.HasTips);
    });

    [Fact]
    public void TheButtonsHandTheGameOver() => SingleThread.Run(async () =>
    {
        var got = new List<string>();
        _fx.Host.Profile = _fx.Host.Profile! with { Software = new SoftwareInfo([], [], []) { Games = [Game("Beta")] } };
        var page = new GamesViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            BenchFolder = _folder, Measure = (exe, title) => got.Add($"measure {exe} {title}"), FindLimit = (exe, title) => got.Add($"limit {exe} {title}"), OpenPriority = exe => got.Add($"priority {exe}"),
        };
        await page.EnsureLoadedAsync();
        var details = await OpenAsync(page);
        details.MeasureCommand.Execute(null);
        details.FindLimitCommand.Execute(null);
        details.ChangePriorityCommand.Execute(null);
        Assert.Equal(["measure game.exe Beta", "limit game.exe Beta", "priority game.exe"], got);
    });

    [Fact]
    public void AGameIsAddedAndTakenOffAgain() => SingleThread.Run(async () =>
    {
        var exe = Path.Combine(_folder, "mygame.exe");
        File.WriteAllText(exe, "not a program");
        var page = await PageAsync([Rtx], Game("Beta"));
        // Cancelled, then a file that is no program of this PC.
        page.AddGameCommand.Execute(null);
        _fx.Dialogs.OpenFile = Path.Combine(_folder, "gone.exe");
        page.AddGameCommand.Execute(null);
        Assert.Equal(Loc.Instance["Games_AddNotUsable"], Assert.Single(_fx.Host.Results).Text);
        Assert.Equal(0, _saved);

        _fx.Dialogs.OpenFile = exe;
        page.AddGameCommand.Execute(null);
        Assert.Equal([exe], _settings.AddedGames);
        Assert.Equal(1, _saved);
        Assert.Contains(StaleParts.Current, _fx.Host.Stale);
        var row = page.Games.Single(g => g.Name == "mygame");
        Assert.Same(row, page.ShownRow);
        Assert.StartsWith(Loc.Instance["Games_AddedByYou"], row.Meta);
        Assert.True(row.IsExpanded && row.Details!.IsAdded);

        // The next scan brings it itself: the same row. Picking it again only shows it.
        _fx.Host.Profile = _fx.Host.Profile! with { Software = AddedGames.Merge(_fx.Host.Profile.Software!, AddedGames.ResolveAll(_settings.AddedGames, Core.Catalog.CatalogData.Current.Games)) };
        page.Rebuild();
        page.AddGameCommand.Execute(null);
        Assert.Same(row, page.Games.Single(g => g.Name == "mygame"));
        Assert.Equal(1, _saved);

        row.Details.RemoveCommand.Execute(null);
        Assert.Empty(_settings.AddedGames);
        Assert.Equal(["Beta"], page.Games.Select(g => g.Name));
        Assert.Equal("Beta", page.ShownRow!.Name);

        // A starter is asked about first.
        _fx.Dialogs.OpenFile = Path.Combine(_folder, "UnityCrashHandler64.exe");
        File.WriteAllText(_fx.Dialogs.OpenFile, "");
        _fx.Dialogs.Answer = false;
        page.AddGameCommand.Execute(null);
        Assert.Equal([Loc.Instance["Games_AddHelperTitle"]], _fx.Dialogs.Asked);
        Assert.Empty(_settings.AddedGames);
    });

    /// <summary>
    /// Its folder is renamed before a scan has seen it: the next scan does not find it, and it is off the list until the
    /// folder has its name back. It is still in the settings, so nobody adds it twice.
    /// </summary>
    [Fact]
    public void AnAddedGameWhoseFolderIsGoneIsNotListed() => SingleThread.Run(async () =>
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder, "My Game")).FullName;
        File.WriteAllText(Path.Combine(folder, "mygame.exe"), "not a program");
        var page = await PageAsync([Rtx], Game("Beta"));
        _fx.Dialogs.OpenFile = Path.Combine(folder, "mygame.exe");
        page.AddGameCommand.Execute(null);
        Assert.Equal(["Beta", "mygame"], page.Games.Select(g => g.Name));

        Directory.Move(folder, folder + " away");
        Scan();
        Assert.Equal(["Beta"], page.Games.Select(g => g.Name));
        Directory.Move(folder + " away", folder);
        Scan();
        Assert.Equal(["Beta", "mygame"], page.Games.Select(g => g.Name));

        void Scan()
        {
            _fx.Host.Profile = _fx.Host.Profile! with { Software = AddedGames.Merge(_fx.Host.Profile.Software!, AddedGames.ResolveAll(_settings.AddedGames, Core.Catalog.CatalogData.Current.Games)) };
            page.Rebuild();
        }
    });

    /// <summary>From a row to Performance: the game is picked, also one the scan does not know yet.</summary>
    [Fact]
    public void PerformanceOpensWithTheGamePicked() => SingleThread.Run(async () =>
    {
        var card = new BenchmarkViewModel(_fx.Host, _fx.Dialogs) { BenchFolder = _folder, ListWindows = () => [] };
        await card.ChooseGameAsync("new.exe", "New Game");
        Assert.Equal(("new.exe", 1), (card.SelectedProcess, card.GamesChosen));
        Assert.Equal("New Game", card.Processes.Single().Title);
        await card.ChooseGameAsync("NEW.exe", "New Game");
        Assert.Single(card.Processes);
    });
}
