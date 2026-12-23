using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>The launcher names a found game carries (<see cref="InstalledGame.Launcher"/>), as System info shows them.</summary>
public static class GameLaunchers
{
    public const string Steam = "Steam";
    public const string Epic = "Epic Games";
    public const string Gog = "GOG";
    public const string Ubisoft = "Ubisoft Connect";
    public const string Ea = "EA app";
    public const string BattleNet = "Battle.net";
    public const string Riot = "Riot";
    public const string Xbox = "Xbox / Game Pass";
    public const string Rockstar = "Rockstar Games";
    public const string Minecraft = "Minecraft Launcher";
}

/// <summary>Where the launchers keep their lists. Only machine-wide places: under elevation the user's own may be another account's.</summary>
internal sealed record GamePlaces(IRegistryRoots Registry, string ProgramData, string ProgramFilesX86, IReadOnlyList<string> SteamLibraries, IReadOnlyList<string> XboxLibraries);

/// <summary>A game as its launcher describes it, before its executables are looked for.</summary>
/// <param name="InstallDir">Checked by <see cref="GameRules.Folder"/>: it exists on a local drive.</param>
internal sealed record FoundGame(string Name, string Launcher, string InstallDir)
{
    /// <summary>Where the files really are when the install folder is a link.</summary>
    public string? RealFolder { get; init; }

    /// <summary>The launcher's own id (Steam app id, Epic app name, Riot product), to find the game in games.json.</summary>
    public string? Id { get; init; }

    /// <summary>The program the launcher starts, relative to <see cref="ProgramFolder"/>; often only a starter.</summary>
    public string? Entry { get; init; }

    /// <summary>The folder the paths of the programs start from (an Xbox game keeps its files in "Content").</summary>
    public string ProgramFolder { get; init; } = InstallDir;

    /// <summary>An add-on, an engine or a half finished install: its folder is protected, but it is not a game to list.</summary>
    public bool FolderOnly { get; init; }

    /// <inheritdoc cref="InstalledGame.FilesElsewhere"/>
    public bool FilesElsewhere { get; init; }
}

/// <summary>
/// The installed games of every launcher with a stable machine-wide list. One reader per launcher; a launcher that
/// changed its format, or one broken entry, costs only its own games. Read-only, and nothing found here is ever started.
/// </summary>
internal static class GameLibrary
{
    /// <summary>
    /// Longest time spent looking through game folders. A large library on a slow hard disk must not use up the time limit
    /// of the software probe, which also reads the anti-cheats: the games after it keep what their launcher names.
    /// </summary>
    private static readonly TimeSpan SearchLimit = TimeSpan.FromSeconds(10);

    /// <summary>In this order, so a game two launchers know (Ubisoft and EA games bought on Steam) belongs to the first.</summary>
    private static readonly (string Launcher, Func<GamePlaces, List<FoundGame>> Read)[] Readers =
    [
        (GameLaunchers.Steam, p => SteamGames.Read(p.SteamLibraries)),
        (GameLaunchers.Xbox, p => XboxGames.Read(p.XboxLibraries)),
        (GameLaunchers.Epic, EpicGames.Read),
        (GameLaunchers.Gog, GogGames.Read),
        (GameLaunchers.Ubisoft, UninstallListGames.Ubisoft),
        (GameLaunchers.Ea, UninstallListGames.Ea),
        (GameLaunchers.Riot, RiotGames.Read),
        (GameLaunchers.BattleNet, UninstallListGames.BattleNet),
        (GameLaunchers.Rockstar, UninstallListGames.Rockstar),
        (GameLaunchers.Minecraft, MinecraftGame.Read),
    ];

    /// <returns>The games, by launcher and name, and every folder a launcher names (also of add-ons, and where a link leads), for the storage page.</returns>
    public static (IReadOnlyList<InstalledGame> Games, IReadOnlyList<string> Folders) Read(GamePlaces places, GameCatalog catalog)
    {
        var found = Readers.SelectMany(r =>
        {
            try
            {
                return r.Read(places);
            }
            catch (Exception ex)
            {
                Logging.Log.Warn("probe", $"{r.Launcher} games not readable: {ex.Message}");
                return [];
            }
        }).ToList();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        // A few folders at once: most of the time is waiting for the disk, but a hard disk only gets slower with many.
        var games = found.Where(g => !g.FolderOnly)
            .DistinctBy(g => g.InstallDir, StringComparer.OrdinalIgnoreCase)
            .AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .Select(g => Complete(g, catalog, () => watch.Elapsed > SearchLimit))
            .ToList();
        if (watch.Elapsed > SearchLimit) Logging.Log.Warn("probe", "looking for the programs of the games took too long, the rest was skipped");
        return (games, found.SelectMany(g => new[] { g.InstallDir, g.RealFolder }).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    private static InstalledGame Complete(FoundGame g, GameCatalog catalog, Func<bool> outOfTime)
    {
        var known = catalog.Find(g.Launcher, g.Id, g.Name);
        // A game that keeps its files elsewhere (Minecraft) runs in no program of this folder: the launcher is not the game.
        var exes = g.FilesElsewhere ? [] : ExecutableFinder.Find(g.ProgramFolder, known, g.Entry, outOfTime);
        return new InstalledGame(g.Name, g.Launcher, g.InstallDir, exes.Count > 0 ? exes[0] : null)
        {
            Executables = exes,
            CatalogId = known?.Id,
            RealFolder = g.RealFolder,
            FilesElsewhere = g.FilesElsewhere,
        };
    }
}
