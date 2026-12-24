using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Rules for everything a launcher's list says. Standard users can write most of these files and keys, and this scan runs
/// elevated: a value there may only name a folder or a program on a local drive, never lead it to a foreign host, and a
/// name is only text to show.
/// </summary>
internal static partial class GameRules
{
    /// <summary>Manifests are a few KB; a larger file is not one.</summary>
    private const int MaxFileBytes = 1024 * 1024;

    /// <summary>More entries than any library has: a folder filled on purpose does not keep the scan busy.</summary>
    public const int MaxEntries = 5000;

    /// <summary>
    /// An install folder from a launcher's list, normalized: an existing folder on a local drive, not a drive root and not
    /// inside Windows. Null for anything else (stale entries are normal). When the folder is a link (people move games to
    /// another drive that way), <c>Real</c> is where it leads, under the same rules.
    /// </summary>
    public static (string Path, string? Real)? Folder(string? raw)
    {
        if (Normalize(raw) is not { } path || !IsGameFolder(path)) return null;
        var target = path;
        // The attributes of a link are its own: nothing is contacted before its target passed the same check.
        for (var links = 0; links < 5; links++)
        {
            var info = new DirectoryInfo(target);
            if (!info.Exists) return null;
            if ((info.Attributes & FileAttributes.ReparsePoint) == 0 || info.LinkTarget is not { } link)
                return (path, string.Equals(target, path, StringComparison.OrdinalIgnoreCase) ? null : target);
            if (Normalize(Path.IsPathFullyQualified(link) ? link : Path.Combine(Path.GetDirectoryName(target)!, link)) is not { } next || !IsGameFolder(next)) return null;
            target = next;
        }
        return null;
    }

    private static bool IsGameFolder(string path)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return SoftwareProbe.IsLocalFolder(path)
            && path.Length > 3
            && !string.Equals(path, windows, StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(windows + @"\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Backslashes only, without quotes and a trailing backslash; null when a part is ".." or not a file name.</summary>
    private static string? Normalize(string? raw)
    {
        var path = raw?.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\', ' ');
        if (path is null || path.Length < 3 || !SoftwareProbe.IsLocalPath(path)) return null;
        return path[3..].Split('\\').All(IsPlainName) ? path : null;
    }

    private static bool IsPlainName(string part) =>
        part.Length > 0 && part.Trim() is not ("." or "..") && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>
    /// The full path of a program a launcher or the catalog names relative to a game's folder, when it is there: an .exe
    /// below the folder, not reached through a link.
    /// </summary>
    public static string? ProgramIn(string folder, string? relative)
    {
        var parts = relative?.Trim().Trim('"').Replace('/', '\\').TrimStart('\\').Split('\\') ?? [];
        if (parts.Length == 0 || !parts.All(IsPlainName) || !parts[^1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var path = folder;
        try
        {
            for (var i = 0; i < parts.Length; i++)
            {
                path = Path.Combine(path, parts[i]);
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0 || (attributes & FileAttributes.Directory) != 0 != (i < parts.Length - 1)) return null;
            }
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// A program given as a full path below <paramref name="folder"/>, as the part after it; null when it lies elsewhere.
    /// </summary>
    public static string? RelativeTo(string folder, string? fullPath) =>
        Normalize(fullPath) is { } path && path.StartsWith(folder + @"\", StringComparison.OrdinalIgnoreCase) ? path[(folder.Length + 1)..] : null;

    /// <summary>
    /// A game's name for display: one line without invisible characters, at most 100 characters, and nothing the
    /// explanation pages (Markdown) would turn into a link. The folder's name when nothing is left.
    /// </summary>
    public static string Name(string? raw, string folder) => OnlyText(raw) is { Length: > 0 } name ? name : OnlyText(Path.GetFileName(folder));

    private static string OnlyText(string? raw)
    {
        var text = new string((raw ?? "").Where(c => c is not ('<' or '>' or '\u001E' or '\u001F')
            && char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)).ToArray())
            .Replace("](", "] (", StringComparison.Ordinal).TrimStart('@').Trim();
        text = LinkStart().Replace(text, "$0 ");
        return text.Length > 100 ? text[..100].TrimEnd() : text;
    }

    /// <summary>
    /// Where the pages' renderer starts a link by itself (Markdig's auto links: these schemes and "www."). A space behind it
    /// leaves the name readable, and nothing to click.
    /// </summary>
    [GeneratedRegex(@"\b(?:(?:https?|ftp|mailto|tel):(?=\S)|www(?=\.))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkStart();

    /// <summary>The text of a small file, or null when it is missing, too large, a link or not readable.</summary>
    public static string? Text(string file)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length > MaxFileBytes || (info.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logging.Log.Debug("probe", $"{file} not readable: {ex.Message}");
            return null;
        }
    }

    /// <summary>An XML file a launcher or a game wrote: no document types, nothing is loaded from elsewhere.</summary>
    public static XElement? Xml(string file)
    {
        if (Text(file) is not { } text) return null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XElement.Load(reader);
        }
        catch (XmlException ex)
        {
            Logging.Log.Debug("probe", $"{file} is not XML: {ex.Message}");
            return null;
        }
    }

    /// <summary>The files or folders directly in <paramref name="folder"/>; none when it is missing or cannot be listed.</summary>
    public static IReadOnlyList<string> Entries(string folder, string pattern, bool directories = false)
    {
        try
        {
            // Links stay out: a library's entries are the launcher's own files and folders.
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            if (!Directory.Exists(folder)) return [];
            return (directories ? Directory.EnumerateDirectories(folder, pattern, options) : Directory.EnumerateFiles(folder, pattern, options)).Take(MaxEntries).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A failing or just disconnected disk costs this library's games, not the anti-cheats read before.
            Logging.Log.Warn("probe", $"game library {folder} not readable: {ex.Message}");
            return [];
        }
    }

    /// <summary>Reads one entry of a launcher's list: whatever is wrong with it leaves out that game and no other.</summary>
    public static void Each<T>(IEnumerable<T> entries, Action<T> read)
    {
        foreach (var entry in entries)
        {
            try
            {
                read(entry);
            }
            catch (Exception ex)
            {
                Logging.Log.Debug("probe", $"game entry {entry} skipped: {ex.Message}");
            }
        }
    }
}
