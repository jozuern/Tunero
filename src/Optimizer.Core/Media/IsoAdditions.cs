namespace Optimizer.Core.Media;

/// <summary>
/// One file an ISO adds to the Windows installed from it. <paramref name="Path"/> is its place on the media
/// ("sources\$OEM$\$$\Setup\Scripts\SetupComplete.cmd"); <paramref name="IsScript"/>: a script, or a file at a place whose
/// content Windows starts by itself.
/// </summary>
public sealed record IsoAddition(string Path, bool IsScript)
{
    /// <summary>
    /// Where the file ends up on the new PC, for people: Setup copies $OEM$\$$ to the Windows folder, $OEM$\$1 to the root of
    /// its drive and a folder named after a drive letter to that drive. Any other place is shown as it is on the media.
    /// </summary>
    public string Target
    {
        get
        {
            var inside = Path[IsoAdditions.Folder.Length..].TrimStart('\\');
            if (inside.StartsWith(@"$$\", StringComparison.Ordinal)) return @"C:\Windows\" + inside[3..];
            if (inside.StartsWith(@"$1\", StringComparison.Ordinal)) return @"C:\" + inside[3..];
            return inside.Length > 2 && char.IsAsciiLetter(inside[0]) && inside[1] == '\\' ? $"{char.ToUpperInvariant(inside[0])}:{inside[1..]}" : Path;
        }
    }
}

/// <summary>
/// What an own ISO adds through sources\$OEM$, which Setup copies onto the new PC. A "debloated" ISO from somewhere can
/// carry a SetupComplete.cmd there, which Setup runs as SYSTEM on every PC installed from it: the page lists these files
/// before a build, and the build leaves the scripts out unless the user keeps them
/// (<see cref="MediaRequest.KeepIsoScripts"/>). It does not say that the rest of the ISO is Microsoft's: the Windows image
/// itself can be changed as well.
/// </summary>
public static class IsoAdditions
{
    public const string Folder = @"sources\$OEM$";

    // What cmd.exe, Windows PowerShell, Windows Script Host, mshta and a double-click run without being asked for more.
    private static readonly string[] ScriptExtensions = [".cmd", ".bat", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".reg", ".lnk"];

    // Places Windows starts things from by itself: Setup's scripts with the files they use, Startup folders, scheduled
    // tasks and Group Policy scripts.
    private static readonly string[] StartingPlaces =
        [@"\Setup\Scripts\", @"\Start Menu\Programs\Startup\", @"\System32\Tasks\", @"\Windows\Tasks\", @"\$$\Tasks\", @"\System32\GroupPolicy\"];

    /// <summary>
    /// The files below $OEM$ of the media at <paramref name="root"/>, scripts first, without the ones every build removes
    /// (answer files and an earlier Tunero copy). Links are left out, as the copy of the ISO leaves them out.
    /// </summary>
    public static IReadOnlyList<IsoAddition> Read(string root)
    {
        var folder = Path.Combine(root, Folder);
        if (!Directory.Exists(folder)) return [];
        var removed = MediaBuild.OldAnswerFiles(root).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tunero = Path.Combine(root, MediaBuild.TuneroOnMedia) + @"\";
        return Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false })
            .Where(f => !removed.Contains(f) && !f.StartsWith(tunero, StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(root, f))
            .Select(f => new IsoAddition(f, IsScript(f)))
            .OrderByDescending(a => a.IsScript).ThenBy(a => a.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static bool IsScript(string path) =>
        // "SetupComplete.cmd." and "x.cmd " name the same file for Windows once it is copied.
        ScriptExtensions.Contains(Path.GetExtension(path.TrimEnd('.', ' ')), StringComparer.OrdinalIgnoreCase)
        || StartingPlaces.Any(place => path.Contains(place, StringComparison.OrdinalIgnoreCase));
}
