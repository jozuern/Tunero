using System.Text.RegularExpressions;

namespace Optimizer.Core.Catalog;

/// <summary>
/// What Microsoft advises never to exclude from Defender's scans (Catalog/Data/defenderexclusions.json). A name on the list
/// is no sign of malware: it only means that an attacker could use the gap.
/// </summary>
public sealed class DefenderExclusionCatalog
{
    public List<string> Folders { get; init; } = [];
    public List<string> Extensions { get; init; } = [];
    public List<string> Processes { get; init; } = [];
    public List<string> Sources { get; init; } = [];

    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    /// The folder is on the list, or holds a folder that is: excluding C:\ or a whole user folder also excludes the
    /// temporary files in it. Every drive's root counts like C:\.
    /// </summary>
    /// <param name="folder">As Defender stores it: with variables, wildcards or a trailing "\*".</param>
    public bool AvoidsFolder(string folder, Func<string, string> expand)
    {
        var parts = Split(expand(folder.Trim()));
        while (parts.Count > 1 && parts[^1] is "*" or "*.*") parts.RemoveAt(parts.Count - 1);
        if (parts.Count == 0) return false;
        if (parts.Count == 1) return parts[0] is ['*'] or [_, ':'];
        return Folders.Any(f => StartsWith(Split(expand(f)), parts));
    }

    /// <summary>"exe", ".exe" or "*" (every file).</summary>
    public bool AvoidsExtension(string extension) =>
        extension.Trim().TrimStart('*').TrimStart('.') is var e && (e.Length == 0 || Extensions.Contains(e, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// A process on the list, by its name alone or in the Windows folder. The same name in another folder is that program's
    /// own copy (a game that brings its own java.exe), which the exclusion names exactly.
    /// </summary>
    public bool AvoidsProcess(string process, Func<string, string> expand)
    {
        var path = expand(process.Trim());
        var parts = Split(path);
        if (parts.Count == 0 || !Processes.Contains(parts[^1], StringComparer.OrdinalIgnoreCase) && parts[^1] is not "*") return false;
        return parts.Count == 1 || parts.Contains("*") || StartsWith(parts, Split(expand("%SystemRoot%")));
    }

    private static List<string> Split(string path) => [.. path.Split(Separators, StringSplitOptions.RemoveEmptyEntries)];

    private static bool StartsWith(List<string> path, List<string> start) =>
        path.Count >= start.Count && start.Zip(path).All(p => p.First == "*" || p.Second == "*" || p.First.Equals(p.Second, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Programs that let another person see and control this PC (Catalog/Data/remotetools.json). None of them is malware.</summary>
public sealed class RemoteToolCatalog
{
    public List<RemoteTool> Entries { get; init; } = [];
}

public sealed class RemoteTool
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The signer's name on the program's files.</summary>
    public required string Publisher { get; init; }

    /// <summary>The file name of its service or program.</summary>
    public required string File { get; init; }

    /// <summary>Its name in the list of installed programs; null where that also names a version without remote control.</summary>
    public string? Program { get; init; }

    public List<string> Sources { get; init; } = [];

    private Regex? _publisher, _file, _program;

    public bool IsFile(string name) => (_file ??= Pattern(File)).IsMatch(name);
    public bool IsPublisher(string? name) => name is not null && (_publisher ??= Pattern(Publisher)).IsMatch(name);
    public bool IsProgram(string name) => Program is not null && (_program ??= Pattern(Program)).IsMatch(name);

    // Kept: every service of the PC is compared with every entry, more patterns than the static Regex cache holds.
    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}
