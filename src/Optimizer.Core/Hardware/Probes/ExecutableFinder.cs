using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Finds the program of a game that draws the picture. Settings per program (a driver profile, the graphics card Windows
/// prefers, the benchmark) do nothing on the small starter most launchers name, so the folder's layout decides before the
/// launcher does. Reads names and sizes only, never follows a link and never starts anything.
/// </summary>
internal static partial class ExecutableFinder
{
    /// <summary>How deep the folder is read everywhere; below it only folders engines keep their programs in are opened.</summary>
    private const int Depth = 2, PlatformDepth = 6, LastResortDepth = 4;

    /// <summary>A folder tree larger than this is not searched to its end (a game folder has a few hundred folders at this depth).</summary>
    private const int MaxFolders = 3000;

    private static readonly HashSet<string> PlatformFolders = new(StringComparer.OrdinalIgnoreCase) { "Binaries", "Win64", "WinGDK", "bin", "x64" };

    /// <summary>Installers of shared parts, never the game.</summary>
    private static readonly HashSet<string> NeverOpened = new(StringComparer.OrdinalIgnoreCase) { "_CommonRedist", "CommonRedist", "Redist", "_Redist", "__Installer" };

    /// <param name="Folder">Relative to the game's folder, "" for the folder itself.</param>
    private sealed record Exe(string Folder, string Name, long Size, int Depth, bool Unity)
    {
        public string Relative => Folder.Length == 0 ? Name : $@"{Folder}\{Name}";
        public bool IsHelper => ExecutableFinder.IsHelper(Name);
    }

    /// <summary>A crash reporter, installer, starter or anti-cheat by its file name.</summary>
    public static bool IsHelper(string exe) => HelperName().IsMatch(exe);

    /// <summary>
    /// The programs of the game in <paramref name="folder"/>, the one that most likely draws the picture first; none when
    /// nothing fits. More than one when a game really has several (two copies, one per part).
    /// </summary>
    /// <param name="known">The game's entry in games.json, whose confirmed paths go before every rule.</param>
    /// <param name="entry">The program the launcher names, relative to the folder: used when no engine's layout is recognized.</param>
    /// <param name="outOfTime">True once the search has to end: only what is named exactly is still looked at.</param>
    public static IReadOnlyList<string> Find(string folder, KnownGame? known = null, string? entry = null, Func<bool>? outOfTime = null)
    {
        var named = (known?.Exe ?? []).Select(e => GameRules.ProgramIn(folder, e)).OfType<string>().ToList();
        if (known?.ExeVerified == true && named.Count > 0) return named;

        var exes = outOfTime?.Invoke() == true ? [] : Scan(folder, Depth, outOfTime);
        string Full(Exe e) => Path.Combine(folder, e.Relative);

        // Only the names are known: where they are is not, or the paths have changed.
        foreach (var process in known?.Processes ?? [])
            if (!GameCatalog.HostPrograms.Contains(process) && Largest(exes.Where(e => string.Equals(e.Name, process, StringComparison.OrdinalIgnoreCase))) is { } hit)
                named.Add(Full(hit));
        if (named.Count > 0) return named.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var unreal = exes.Where(IsUnrealProgram).ToList();
        // The name has to end there: "X-Win64-Shipping_BE.exe" and "..._EAC_EOS.exe" start the anti-cheat.
        var shipping = unreal.Where(e => ShippingName().IsMatch(e.Name)).OrderByDescending(e => e.Size).ToList();
        if (shipping.Count > 0) return shipping.Select(Full).ToList();
        if (Largest(unreal.Where(e => !e.IsHelper)) is { } unrealOther) return [Full(unrealOther)];

        if (Largest(exes.Where(e => !e.IsHelper && EndsWithFolder(e.Folder, @"game\bin\win64"))) is { } source2) return [Full(source2)];

        var unity = exes.Where(e => e.Unity && !e.IsHelper).OrderBy(e => e.Depth).ThenByDescending(e => e.Size).ToList();
        if (unity.Count > 0) return unity.Select(Full).ToList();

        if (entry is not null && GameRules.ProgramIn(folder, entry) is { } launched && !IsHelper(Path.GetFileName(launched))) return [launched];

        if (Largest(exes.Where(e => !e.IsHelper && e.Depth <= Depth)) is { } largest) return [Full(largest)];
        return outOfTime?.Invoke() != true && Largest(Scan(folder, LastResortDepth, outOfTime).Where(e => !e.IsHelper && e.Depth <= LastResortDepth)) is { } deep ? [Full(deep)] : [];
    }

    private static Exe? Largest(IEnumerable<Exe> exes) => exes.OrderByDescending(e => e.Size).ThenBy(e => e.Relative, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

    /// <summary>Directly in "Binaries\Win64" or "Binaries\WinGDK" of the project, not of the engine or a plugin.</summary>
    private static bool IsUnrealProgram(Exe e) =>
        (EndsWithFolder(e.Folder, @"Binaries\Win64") || EndsWithFolder(e.Folder, @"Binaries\WinGDK"))
        && !e.Folder.StartsWith(@"Engine\", StringComparison.OrdinalIgnoreCase)
        && !$@"\{e.Folder}\".Contains(@"\Plugins\", StringComparison.OrdinalIgnoreCase);

    private static bool EndsWithFolder(string folder, string end) => $@"\{folder}".EndsWith($@"\{end}", StringComparison.OrdinalIgnoreCase);

    /// <summary>The .exe files of the folder down to <paramref name="depth"/>, and deeper along <see cref="PlatformFolders"/>.</summary>
    private static List<Exe> Scan(string root, int depth, Func<bool>? outOfTime)
    {
        var exes = new List<Exe>();
        var open = new Queue<(string Relative, int Depth)>();
        open.Enqueue(("", 0));
        for (var read = 0; open.Count > 0 && read < MaxFolders && outOfTime?.Invoke() != true; read++)
        {
            var (relative, level) = open.Dequeue();
            var files = new List<(string Name, long Size)>();
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unityPlayer = false;
            try
            {
                foreach (var (name, size, isFolder) in new FileSystemEnumerable<(string Name, long Size, bool IsFolder)>(Path.Combine(root, relative),
                             (ref FileSystemEntry e) => (e.FileName.ToString(), e.IsDirectory ? 0 : e.Length, e.IsDirectory),
                             new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                         {
                             ShouldIncludePredicate = (ref FileSystemEntry e) => e.IsDirectory || e.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                 || e.FileName.Equals("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase),
                         })
                {
                    if (isFolder) folders.Add(name);
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) files.Add((name, size));
                    else unityPlayer = true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // This folder only; what the others hold still counts.
                Logging.Log.Debug("probe", $"{relative} of a game not readable: {ex.Message}");
            }
            exes.AddRange(files.Select(f => new Exe(relative, f.Name, f.Size, level, unityPlayer && folders.Contains(Path.GetFileNameWithoutExtension(f.Name) + "_Data"))));
            foreach (var name in folders)
            {
                // A Unity game's data folder holds no program, only thousands of files.
                if (NeverOpened.Contains(name) || (unityPlayer && name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase))) continue;
                if (level < depth || (level < PlatformDepth && PlatformFolders.Contains(name))) open.Enqueue((relative.Length == 0 ? name : $@"{relative}\{name}", level + 1));
            }
        }
        return exes;
    }

    [GeneratedRegex(@"-(Win64|WinGDK)-Shipping\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex ShippingName();

    /// <summary>
    /// Crash reporters, installers, starters and anti-cheats by their file name. Not the bare word "crash": there are games
    /// with it in their name.
    /// </summary>
    [GeneratedRegex(@"crash(pad|report|handler|sender|dump)|unitycrashhandler|^unins|install|setup|prereq|redist|vcredist|dotnet|directx|launcher|bootstrap|helper|updat|patch(er)?\.exe$"
        + @"|report|cleaner|touchup|^play(gtav|rdr2)\.exe$|^redprelauncher|easyanticheat|eaanticheat|battleye|^beservice|^beac_|^start_protected_game|_(be|eac|eac_eos)\.exe$|cefprocess"
        + @"|webhelper|^vconsole2|cfg\.exe$|_dedicated", RegexOptions.IgnoreCase)]
    private static partial Regex HelperName();
}
