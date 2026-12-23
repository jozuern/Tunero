using Optimizer.Core.Actions;
using Optimizer.Core.Apps;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>GOG games from the machine's registry: name, folder and program of each, also for offline installers.</summary>
internal static class GogGames
{
    public const string Key = @"SOFTWARE\WOW6432Node\GOG.com\Games";

    public static List<FoundGame> Read(GamePlaces places)
    {
        var games = new List<FoundGame>();
        ProgramOrphans.ReadEach(places.Registry, Hive.Machine, Key, (key, id) =>
        {
            using var game = key.OpenSubKey(id);
            if (GameRules.Folder(game?.GetValue("path") as string) is not var (folder, real)) return;
            games.Add(new FoundGame(GameRules.Name(game!.GetValue("gameName") as string, folder), GameLaunchers.Gog, folder)
            {
                RealFolder = real,
                Id = id,
                Entry = GameRules.RelativeTo(folder, game.GetValue("exe") as string) ?? game.GetValue("exeFile") as string,
                // An add-on names the game it belongs to.
                FolderOnly = game.GetValue("dependsOn") is string { Length: > 0 },
            });
        });
        return games;
    }
}
