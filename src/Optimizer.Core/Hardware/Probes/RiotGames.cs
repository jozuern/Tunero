using System.Text.RegularExpressions;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Riot's games from ProgramData\Riot Games\Metadata: one folder per product ("valorant.live") with a settings file, of
/// which two plain lines are needed, the install folder and the name of the shortcut.
/// </summary>
internal static partial class RiotGames
{
    public static List<FoundGame> Read(GamePlaces places)
    {
        var games = new List<FoundGame>();
        GameRules.Each(GameRules.Entries(Path.Combine(places.ProgramData, @"Riot Games\Metadata"), "*", directories: true), product =>
        {
            // "valorant.live", "league_of_legends.live"; the client itself is in the list too and is not a game.
            var id = Path.GetFileName(product).Split('.')[0];
            if (id.StartsWith("riot_client", StringComparison.OrdinalIgnoreCase) || id.StartsWith("Riot Client", StringComparison.OrdinalIgnoreCase)) return;
            var settings = GameRules.Entries(product, "*.product_settings.yaml") is [var file, ..] ? GameRules.Text(file) : null;
            if (settings is null || GameRules.Folder(Value(settings, "product_install_full_path")) is not var (folder, real)) return;
            var name = Value(settings, "shortcut_name");
            if (name?.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) == true) name = name[..^4];
            games.Add(new FoundGame(GameRules.Name(name ?? id, folder), GameLaunchers.Riot, folder) { RealFolder = real, Id = id });
        });
        return games;
    }

    private static string? Value(string yaml, string key) =>
        Line().Matches(yaml).FirstOrDefault(m => m.Groups[1].Value == key)?.Groups[2].Value.Trim('"', '\'', ' ') is { Length: > 0 } v ? v : null;

    [GeneratedRegex(@"^(\w+):[ \t]*([^\r\n]+)", RegexOptions.Multiline)]
    private static partial Regex Line();
}
