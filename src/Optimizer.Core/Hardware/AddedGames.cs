using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Hardware;

/// <summary>A game the user added on the Games page because no launcher lists it: its program's full path, nothing else.</summary>
public sealed record AddedGame(string Program);

/// <summary>What stands against a program the user picked as a game.</summary>
public enum AddedGameProblem
{
    None,

    /// <summary>Not an .exe on a drive of this PC, reached through a link, or part of Windows.</summary>
    NotUsable,

    /// <summary>The list has it already.</summary>
    Known,

    /// <summary>By its name a starter, installer or anti-cheat: settings for it do nothing for the game.</summary>
    Helper,
}

/// <summary>
/// Games of no launcher the scan knows. The path comes from the user's own choice and later from the settings file: each time
/// it passes the same rules as a launcher's entry, and the program is never started. From then on it is a game like any
/// other: the checks, the benchmark and the graphics preference read the same list.
/// </summary>
public static class AddedGames
{
    /// <param name="known">The games on the list now.</param>
    public static AddedGameProblem Check(string? program, IEnumerable<InstalledGame> known, GameCatalog catalog) =>
        Resolve(new AddedGame(program ?? ""), catalog) is not { Executable: { } exe } ? AddedGameProblem.NotUsable
        : known.Any(g => g.Executables.Contains(exe, StringComparer.OrdinalIgnoreCase)) ? AddedGameProblem.Known
        : ExecutableFinder.IsHelper(Path.GetFileName(exe)) ? AddedGameProblem.Helper
        : AddedGameProblem.None;

    /// <summary>The game behind an entry; null when its program is gone or its path breaks a rule.</summary>
    public static InstalledGame? Resolve(AddedGame added, GameCatalog catalog)
    {
        if (added.Program is not { Length: > 0 } || Path.GetDirectoryName(added.Program.Trim().Trim('"')) is not { Length: > 0 } parent) return null;
        if (GameRules.Folder(parent) is not { } folder || GameRules.ProgramIn(folder.Path, Path.GetFileName(added.Program.Trim().Trim('"'))) is not { } exe) return null;
        var known = catalog.OfProcess(Path.GetFileName(exe));
        return new InstalledGame(known?.Name ?? GameRules.Name(Description(exe) ?? Path.GetFileNameWithoutExtension(exe), folder.Path), "", folder.Path, exe)
        {
            CatalogId = known?.Id,
            RealFolder = folder.Real,
            IsAdded = true,
        };
    }

    /// <summary>The games behind the entries of the settings file; what is gone or breaks a rule is left out.</summary>
    public static IReadOnlyList<InstalledGame> ResolveAll(IEnumerable<string>? programs, GameCatalog catalog) =>
        [.. (programs ?? []).Select(p => Resolve(new AddedGame(p), catalog)).OfType<InstalledGame>()];

    /// <summary>The scan's software with the added games in it, instead of the ones it had. A game a launcher lists by now stays out.</summary>
    public static SoftwareInfo Merge(SoftwareInfo software, IReadOnlyList<InstalledGame> added)
    {
        var found = software.Games.Where(g => !g.IsAdded).ToList();
        var own = added.Where(a => !found.Any(g => g.Executables.Contains(a.Executable!, StringComparer.OrdinalIgnoreCase)))
            .DistinctBy(a => a.Executable, StringComparer.OrdinalIgnoreCase).ToList();
        return own.Count == 0 && found.Count == software.Games.Count ? software : software with { Games = [.. found, .. own] };
    }

    /// <summary>The name the program gives itself; null when it has none or only repeats its file name.</summary>
    private static string? Description(string exe)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            return new[] { info.ProductName, info.FileDescription }.Select(t => t?.Trim()).FirstOrDefault(t => t is { Length: > 1 });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
