using System.Text.Json;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>Games of the Epic Games Launcher: one JSON file (.item) per install in its ProgramData folder.</summary>
internal static class EpicGames
{
    public static List<FoundGame> Read(GamePlaces places)
    {
        var games = new List<FoundGame>();
        GameRules.Each(GameRules.Entries(Path.Combine(places.ProgramData, @"Epic\EpicGamesLauncher\Data\Manifests"), "*.item"), file =>
        {
            if (GameRules.Text(file) is not { } text) return;
            using var doc = JsonDocument.Parse(text);
            var item = doc.RootElement;
            if (GameRules.Folder(String(item, "InstallLocation")) is not var (folder, real)) return;
            var app = String(item, "AppName");
            games.Add(new FoundGame(GameRules.Name(String(item, "DisplayName"), folder), GameLaunchers.Epic, folder)
            {
                RealFolder = real,
                Id = app,
                Entry = String(item, "LaunchExecutable"),
                FolderOnly = !IsGame(item, app),
            });
        });
        return games;
    }

    /// <summary>Not an add-on of another game, an Unreal Engine or one of its plugins, or an install that has not finished.</summary>
    private static bool IsGame(JsonElement item, string? app)
    {
        if (item.TryGetProperty("bIsIncompleteInstall", out var incomplete) && incomplete.ValueKind == JsonValueKind.True) return false;
        if (String(item, "MainGameAppName") is { } main && app is not null && !string.Equals(main, app, StringComparison.OrdinalIgnoreCase)) return false;
        var categories = Strings(item, "AppCategories");
        if (categories.Contains("plugins") || categories.Contains("plugins/engine") || categories.Contains("engines")) return false;
        if (categories.Contains("addons") && !categories.Contains("addons/launchable")) return false;
        return !Strings(item, "CompatibleApps").Any(a => a.StartsWith("UE_", StringComparison.OrdinalIgnoreCase))
            && app?.StartsWith("UE_", StringComparison.OrdinalIgnoreCase) != true;
    }

    private static string? String(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static HashSet<string> Strings(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];
}
