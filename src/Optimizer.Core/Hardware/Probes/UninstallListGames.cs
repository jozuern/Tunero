using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// The launchers whose games are entries of Windows' own list of installed programs, recognized by the uninstall command:
/// the EA app, Battle.net and Rockstar. Ubisoft Connect has a list of its own and only the names there.
/// </summary>
internal static partial class UninstallListGames
{
    private const string UbisoftInstalls = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs";

    private static readonly string[] UninstallKeys =
        [@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"];

    public static List<FoundGame> Ubisoft(GamePlaces places)
    {
        var games = new List<FoundGame>();
        ProgramOrphans.ReadEach(places.Registry, Hive.Machine, UbisoftInstalls, (key, id) =>
        {
            using var install = key.OpenSubKey(id);
            if (GameRules.Folder(install?.GetValue("InstallDir") as string) is not var (folder, real)) return;
            string? name = null;
            foreach (var list in UninstallKeys)
            {
                using var entry = places.Registry.Open(Hive.Machine, $@"{list}\Uplay Install {id}", writable: false);
                name ??= entry?.GetValue("DisplayName") as string;
            }
            games.Add(new FoundGame(GameRules.Name(name, folder), GameLaunchers.Ubisoft, folder) { RealFolder = real, Id = id });
        });
        return games;
    }

    public static List<FoundGame> Ea(GamePlaces places) => FromList(places, EaUninstall(), (name, folder) => new FoundGame(name, GameLaunchers.Ea, folder) { Entry = EaProgram(folder) });

    /// <summary>Test versions ("Overwatch Test") are left out: they are second installs of a game that is listed.</summary>
    public static List<FoundGame> BattleNet(GamePlaces places) => FromList(places, BattleNetUninstall(), (name, folder) =>
        new FoundGame(name, GameLaunchers.BattleNet, folder) { FolderOnly = name.EndsWith(" Test", StringComparison.OrdinalIgnoreCase) || name.EndsWith(" Beta", StringComparison.OrdinalIgnoreCase) });

    public static List<FoundGame> Rockstar(GamePlaces places) => FromList(places, RockstarUninstall(), (name, folder) => new FoundGame(name, GameLaunchers.Rockstar, folder));

    private static List<FoundGame> FromList(GamePlaces places, Regex uninstall, Func<string, string, FoundGame> game)
    {
        var games = new List<FoundGame>();
        foreach (var list in UninstallKeys)
            ProgramOrphans.ReadEach(places.Registry, Hive.Machine, list, (key, sub) =>
            {
                using var entry = key.OpenSubKey(sub);
                if (entry?.GetValue("UninstallString") is not string command || !uninstall.IsMatch(command)) return;
                if (GameRules.Folder(entry.GetValue("InstallLocation") as string) is not var (folder, real)) return;
                games.Add(game(GameRules.Name(entry.GetValue("DisplayName") as string, folder), folder) with { RealFolder = real });
            });
        return games;
    }

    /// <summary>
    /// The program from an EA game's own installer data. Its path starts with a registry reference in brackets that stands
    /// for the install folder: it is cut off, never followed.
    /// </summary>
    private static string? EaProgram(string folder)
    {
        var data = GameRules.Xml(Path.Combine(folder, "__Installer", "installerdata.xml"));
        return data?.Descendants("launcher").Where(l => l.Element("trial")?.Value.Trim() != "1")
            .Select(l => l.Element("filePath")?.Value).OfType<string>().Select(p => p[(p.IndexOf(']') + 1)..]).FirstOrDefault();
    }

    [GeneratedRegex(@"\\Common Files\\EAInstaller\\", RegexOptions.IgnoreCase)]
    private static partial Regex EaUninstall();

    [GeneratedRegex(@"Battle\.net.*--uid=\S", RegexOptions.IgnoreCase)]
    private static partial Regex BattleNetUninstall();

    // "-uninstall=gta5"; the launcher's own entry says "-uninstall=launcher".
    [GeneratedRegex(@"(Launcher|uninstall)\.exe.+uninstall=(?!launcher\b)\S", RegexOptions.IgnoreCase)]
    private static partial Regex RockstarUninstall();
}
