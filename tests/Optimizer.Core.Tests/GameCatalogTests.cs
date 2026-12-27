using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Tests;

/// <summary>games.json: every entry can be found and used, and its tips have both languages and a source.</summary>
public class GameCatalogTests
{
    private static readonly GameCatalog Games = CatalogData.Current.Games;

    [Fact]
    public void EveryGameIsComplete()
    {
        // Known without being in anticheat.json: they ask nothing of the PC that the app could check.
        var antiCheats = CatalogData.Current.AntiCheat.AntiCheats.Select(a => a.Id).Concat(["vac", "ricochet", "none", "unknown"]).ToHashSet();
        var problems = new List<string>();
        foreach (var g in Games.Games)
        {
            void Need(bool ok, string what)
            {
                if (!ok) problems.Add($"{g.Id}: {what}");
            }
            Need(System.Text.RegularExpressions.Regex.IsMatch(g.Id, "^[a-z0-9]+$"), "id");
            Need(g.Name.Length > 0 && g.ExeEvidence.Length > 0, "name or exeEvidence missing");
            Need(antiCheats.Contains(g.AntiCheat), $"unknown antiCheat {g.AntiCheat}");
            Need(g.Needs.All(Findings.Checks.GameAccessCheck.Parts.Contains), "needs an unknown part");
            Need(g.AntiCheat is "none" or "unknown" || g.AntiCheatName is not null, "antiCheatName missing");
            Need(g.Processes.Count > 0, "no processes");
            Need(!g.ExeVerified || g.Exe.Count > 0, "exeVerified without a path");
            foreach (var exe in g.Exe)
            {
                Need(!exe.Contains('\\') && !exe.StartsWith('/') && !exe.Contains("..", StringComparison.Ordinal) && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), $"path {exe}");
                Need(g.Processes.Contains(Path.GetFileName(exe)), $"{exe} is not in processes");
            }
            Need(g.Processes.All(p => Measure.PresentMon.IsSafeProcessName(p)), "a process the benchmark refuses");
            foreach (var t in g.Tips) Need(t.En.Length > 0 && t.De.Length > 0 && t.Source.StartsWith("https://", StringComparison.Ordinal), $"tip {t.En}");
            Need(g.Sources.Count > 0 && g.Sources.All(s => s.StartsWith("https://", StringComparison.Ordinal)), "sources");
        }
        Assert.Empty(problems);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", Games.Checked);
        Assert.Distinct(Games.Games.Select(g => g.Id));
        Assert.Distinct(Games.Games.SelectMany(g => g.SteamAppIdAlso.Prepend(g.SteamAppId ?? -g.Name.GetHashCode())));
        Assert.Distinct(Games.Games.Select(g => g.Name));
    }

    /// <summary>The tips are user text: the typography rules of the explanation pages count for them too.</summary>
    [Fact]
    public void TipsFollowTheTypographyRules()
    {
        foreach (var t in Games.Games.SelectMany(g => g.Tips))
        {
            foreach (var text in new[] { t.En, t.De }) Assert.DoesNotMatch("[\u2013\u2014\u2022\u00B7\u2026]|\\(s\\)|\\(e\\)", text);
            Assert.DoesNotMatch(@"\b(Ihnen|Ihre?[nmrs]?)\b", t.De);
        }
    }

    [Theory]
    [InlineData(GameLaunchers.Steam, "730", "Renamed", "cs2")]
    [InlineData(GameLaunchers.Steam, "271590", "Grand Theft Auto V Legacy", "gtav")]
    [InlineData(GameLaunchers.Epic, "fortnite", "x", "fortnite")]
    [InlineData(GameLaunchers.Riot, "league_of_legends", "x", "lol")]
    [InlineData(GameLaunchers.BattleNet, null, "World of Warcraft\u00AE", "wow")]
    [InlineData(GameLaunchers.Gog, "730", "Some other game", null)]
    [InlineData(GameLaunchers.Steam, "238960", "Path of Exile", null)]
    public void GamesAreFoundByIdOrName(string launcher, string? id, string name, string? expected) => Assert.Equal(expected, Games.Find(launcher, id, name)?.Id);

    [Theory]
    [InlineData("robloxplayerbeta.exe", "roblox")]
    [InlineData("javaw.exe", null)]
    [InlineData("explorer.exe", null)]
    public void ARunningProgramIsNamedOnlyWhenItsFileSaysSo(string exe, string? expected) => Assert.Equal(expected, Games.OfProcess(exe)?.Id);
}
