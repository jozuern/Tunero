using System.Text.RegularExpressions;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>Installed Steam games from the appmanifest_*.acf files of each library: app id, name and folder, no program.</summary>
internal static class SteamGames
{
    /// <summary>"Steamworks Common Redistributables": installers other games share, listed like a game.</summary>
    private const string Redistributables = "228980";

    public static List<FoundGame> Read(IEnumerable<string> libraries)
    {
        var games = new List<FoundGame>();
        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            GameRules.Each(GameRules.Entries(apps, "appmanifest_*.acf"), manifest =>
            {
                if (GameRules.Text(manifest) is not { } text) return;
                var id = Value(text, "appid");
                if (id == Redistributables || Value(text, "name") is not { } name || Value(text, "installdir") is not { } dir || !SoftwareProbe.IsSingleFolderName(dir)) return;
                if (GameRules.Folder(Path.Combine(apps, "common", dir)) is not var (folder, real)) return;
                games.Add(new FoundGame(GameRules.Name(name, folder), GameLaunchers.Steam, folder) { RealFolder = real, Id = id });
            });
        }
        return games;
    }

    private static string? Value(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
}
