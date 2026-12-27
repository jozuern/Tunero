using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Catalog;

/// <summary>Facts about the most played games (games.json): their ids, programs, anti-cheat, NVIDIA Reflex and their makers' tips.</summary>
public sealed class GameCatalog
{
    /// <summary>When the facts were last checked.</summary>
    public string Checked { get; init; } = "";

    public List<KnownGame> Games { get; init; } = [];

    /// <summary>From which Windows and driver on games can bring precompiled shaders.</summary>
    public ShaderDeliveryFacts ShaderDelivery { get; init; } = new();

    public KnownGame? Get(string? id) => id is null ? null : Games.FirstOrDefault(g => g.Id == id);

    /// <summary>Programs that run other programs: their file name says nothing about the game (Minecraft runs in Java).</summary>
    public static readonly IReadOnlySet<string> HostPrograms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "java.exe", "javaw.exe" };

    /// <summary>The entry of an installed game: by its launcher's id, else by its exact name (without trademark signs).</summary>
    public KnownGame? Find(string launcher, string? launcherId, string name)
    {
        var byId = launcherId is null ? null : launcher switch
        {
            GameLaunchers.Steam when int.TryParse(launcherId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var app) =>
                Games.FirstOrDefault(g => g.SteamAppId == app || g.SteamAppIdAlso.Contains(app)),
            GameLaunchers.Epic => Games.FirstOrDefault(g => string.Equals(g.EpicAppName, launcherId, StringComparison.OrdinalIgnoreCase)),
            GameLaunchers.Riot => Games.FirstOrDefault(g => string.Equals(g.RiotProduct, launcherId, StringComparison.OrdinalIgnoreCase)),
            _ => null,
        };
        return byId ?? Games.FirstOrDefault(g => string.Equals(Plain(g.Name), Plain(name), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The game a running program belongs to when its file name belongs to exactly one game and is no <see cref="HostPrograms"/>.</summary>
    public KnownGame? OfProcess(string exe) =>
        !HostPrograms.Contains(exe) && Games.Where(g => g.Processes.Contains(exe, StringComparer.OrdinalIgnoreCase)).Take(2).ToList() is [var only] ? only : null;

    private static string Plain(string name) => new string(name.Where(c => c is not ('\u2122' or '\u00AE' or '\u00A9')).ToArray()).Trim();
}

public sealed class KnownGame
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public int? SteamAppId { get; init; }

    /// <summary>Further Steam apps of the same game (GTA V Legacy beside Enhanced).</summary>
    public List<int> SteamAppIdAlso { get; init; } = [];
    public string? EpicAppName { get; init; }
    public string? RiotProduct { get; init; }

    /// <summary>The programs that draw the game, relative to its folder with forward slashes, the usual one first.</summary>
    public List<string> Exe { get; init; } = [];

    /// <summary>False: only the names are known, not the folder, so they are searched for.</summary>
    public bool ExeVerified { get; init; }
    public string ExeEvidence { get; init; } = "";

    /// <summary>File names the game runs under.</summary>
    public List<string> Processes { get; init; } = [];

    /// <summary>An id of anticheat.json, "vac", "ricochet", "none", or "unknown" (another product, or no source found).</summary>
    public string AntiCheat { get; init; } = "unknown";
    public string? AntiCheatName { get; init; }

    /// <summary>What this game itself does not start without, where its anti-cheat leaves that to each game: parts as in anticheat.json.</summary>
    public List<string> Needs { get; init; } = [];

    /// <summary>Supports NVIDIA Reflex; null: not in NVIDIA's list and no other source.</summary>
    public bool? Reflex { get; init; }
    public List<GameTip> Tips { get; init; } = [];
    public List<string> Sources { get; init; } = [];
    public string? Notes { get; init; }
}

/// <summary>A tip from the game's or the hardware's maker, with the page it is on.</summary>
public sealed class GameTip
{
    public string En { get; init; } = "";
    public string De { get; init; } = "";
    public string Source { get; init; } = "";
}
