using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Startup;

/// <summary>How much a program holds up the start, in the three steps Task Manager has for it (Low, Medium, High).</summary>
public enum StartImpact { Small, Noticeable, Large }

/// <summary>What Windows measured of one process while it started after the sign-in.</summary>
/// <param name="File">The full path of the program.</param>
public sealed record StartMeasure(string File, string? Command, long CpuMicroseconds, long DiskBytes);

/// <summary>
/// Windows' own measurement of the programs that start at sign-in: Task Manager takes its Startup impact from the same file.
/// It is written at each sign-in, one file per account and start, and only administrators can read it: without them, and on
/// a PC where Windows measured nothing, there is no impact to show, and none is guessed.
/// </summary>
public sealed class StartMeasures(IReadOnlyList<StartMeasure> measured)
{
    public static readonly StartMeasures None = new([]);

    // Microsoft's steps: more than 1 second of processor time or 3 MB read and written is High, from 300 ms or 300 KB on it is
    // Medium, less of both is Low.
    // https://learn.microsoft.com/en-us/archive/blogs/tip_of_the_day/tip-of-the-day-startup-itemsagain
    private const long LargeCpu = 1_000_000, NoticeableCpu = 300_000, LargeDisk = 3 * 1024 * 1024, NoticeableDisk = 300 * 1024;

    /// <summary>A file of a few hundred processes has about 200 KB.</summary>
    private const long MaxSize = 16 * 1024 * 1024;

    public bool HasAny => measured.Count > 0;

    public static StartImpact Of(long cpuMicroseconds, long diskBytes) =>
        cpuMicroseconds > LargeCpu || diskBytes > LargeDisk ? StartImpact.Large
        : cpuMicroseconds >= NoticeableCpu || diskBytes >= NoticeableDisk ? StartImpact.Noticeable
        : StartImpact.Small;

    /// <summary>
    /// The impact of an entry that starts <paramref name="file"/>; null when Windows measured nothing of it. A program with
    /// several processes counts as a whole.
    /// </summary>
    /// <param name="shared">Another entry starts the same file with other arguments (an updater that starts several apps): only a process with this entry's arguments is its own.</param>
    public StartImpact? Of(string? file, string? command, bool shared)
    {
        if (file is null) return null;
        var own = measured.Where(m => m.File.Equals(file, StringComparison.OrdinalIgnoreCase)
            && (!shared || Arguments(m.Command, file).Equals(Arguments(command, file), StringComparison.OrdinalIgnoreCase))).ToList();
        return own.Count == 0 ? null : Of(own.Sum(m => m.CpuMicroseconds), own.Sum(m => m.DiskBytes));
    }

    /// <summary>What stands behind the program's name: how the name itself is written (quotes, variables) differs between the registry and the process.</summary>
    private static string Arguments(string? command, string file)
    {
        var name = Path.GetFileName(file);
        var at = command?.IndexOf(name, StringComparison.OrdinalIgnoreCase) ?? -1;
        return at < 0 ? "" : string.Join(' ', command![(at + name.Length)..].TrimStart('"').Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The newest measurement of this account.</summary>
    /// <param name="folder">Where Windows keeps them; tests give their own.</param>
    public static StartMeasures Read(string? userSid, string? folder = null)
    {
        if (userSid is null) return None;
        folder ??= Path.Combine(Environment.SystemDirectory, "WDI", "LogFiles", "StartupInfo");
        try
        {
            var newest = new DirectoryInfo(folder).EnumerateFiles($"{userSid}_StartupInfo*.xml").MaxBy(f => f.LastWriteTimeUtc);
            return newest is null || newest.Length > MaxSize ? None : new StartMeasures(Parse(File.ReadAllBytes(newest.FullName)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or System.Security.SecurityException)
        {
            Log.Debug("startup", $"start measurement not read: {ex.Message}");
            return None;
        }
    }

    /// <summary>The processes in the file; one that lacks its path or a number is left out.</summary>
    internal static IReadOnlyList<StartMeasure> Parse(byte[] content)
    {
        // Windows writes it in UTF-16, with or without the mark at its start.
        var text = (content is [0xFF, 0xFE, ..] or [_, 0, ..] ? Encoding.Unicode : Encoding.UTF8).GetString(content).TrimStart('\uFEFF');
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return [.. XDocument.Load(reader).Descendants("Process").Select(p => (File: p.Attribute("Name")?.Value, Command: p.Element("CommandLine")?.Value.Trim(),
                Cpu: Number(p.Element("CpuUsage"), "us"), Disk: Number(p.Element("DiskUsage"), "bytes")))
            .Where(p => p is { File.Length: > 0, Cpu: not null, Disk: not null }).Select(p => new StartMeasure(p.File!, p.Command, p.Cpu!.Value, p.Disk!.Value))];
    }

    /// <summary>Null too for another unit than the one known: a number in it would be read as something else.</summary>
    private static long? Number(XElement? e, string unit) =>
        e?.Attribute("Units")?.Value is { } units && units != unit ? null
        : long.TryParse(e?.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
}
