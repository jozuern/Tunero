using System.Text.RegularExpressions;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;

namespace Optimizer.Core.History;

/// <summary>What is different since an earlier scan, in the order the lines are worth reading.</summary>
public enum VisitChange
{
    /// <summary>The BIOS changed and the memory runs slower than before: From and To are the versions, FromValue and ToValue the speeds.</summary>
    BiosAndMemory,

    /// <summary>The same memory runs slower (MT/s in FromValue and ToValue).</summary>
    MemorySlower,

    /// <summary>A result is a problem now and was none.</summary>
    NewProblem,

    /// <summary>A problem reached a worse step (<see cref="Finding.Severity"/>) or became critical.</summary>
    Worse,

    /// <summary>A monitor runs at a lower refresh rate at the same resolution (Hz in FromValue and ToValue).</summary>
    DisplaySlower,

    /// <summary>The modules hold less memory than before (GB in FromValue and ToValue).</summary>
    LessMemory,

    /// <summary>A problem is none any more.</summary>
    Solved,

    /// <summary>A drive has much less free space (bytes in FromValue and ToValue).</summary>
    LessFreeSpace,

    /// <summary>Programs that start at sign-in and did not before (<see cref="VisitLine.Names"/>).</summary>
    NewStartup,

    /// <summary>A monitor that was not there: its rate in FromValue, the highest it offers in ToValue (null when it runs at it).</summary>
    NewDisplay,

    /// <summary>The same graphics card has another driver (versions in From and To).</summary>
    GraphicsDriver,

    /// <summary>The BIOS version changed (From and To).</summary>
    Bios,

    /// <summary>
    /// A problem that was none in a scan of another Tunero version: the check may be new or judge differently, so it is not
    /// said to be new on this PC.
    /// </summary>
    NewCheck,

    /// <summary>The Windows version changed (From and To).</summary>
    Windows,
}

/// <summary>One line of a comparison, without words: the window puts it into the user's language.</summary>
public sealed record VisitLine(VisitChange Kind)
{
    /// <summary>The result it is about (<see cref="ResultEntry.Key"/>), when there is one: the line opens it.</summary>
    public string? Finding { get; init; }

    /// <summary>The device it is about: a graphics card, a monitor, a drive.</summary>
    public string? Name { get; init; }
    public string? From { get; init; }
    public string? To { get; init; }
    public long? FromValue { get; init; }
    public long? ToValue { get; init; }
    public IReadOnlyList<string> Names { get; init; } = [];
}

/// <summary>
/// Compares two scans. Small fluctuations have thresholds, a part that could not be read in one of them is not compared,
/// and a device that is gone is no news (an unplugged monitor, a drive that is off). Nothing here says what caused what.
/// </summary>
public static partial class ScanComparison
{
    /// <summary>From this difference on, free space counts as different at all (<see cref="ScanRecord.SameAs"/>).</summary>
    public const long NotedSpace = 5L << 30;

    /// <summary>
    /// Less free space is a line from 10 GB on, when that is also a twentieth of the drive or a quarter of what was free: a
    /// few GB of updates are normal, and 10 GB on a drive of 4 TB are nothing.
    /// </summary>
    private const long MuchSpace = 10L << 30;

    public static IReadOnlyList<VisitLine> Compare(ScanRecord previous, ScanRecord current)
    {
        var lines = new List<VisitLine>();
        CompareResults(previous, current, lines);
        CompareFacts(previous.Facts, current, lines);
        if (previous.Windows.Length > 0 && previous.Windows != current.Windows)
            lines.Add(new VisitLine(VisitChange.Windows) { From = previous.Windows, To = current.Windows });
        // Stable: the results keep the scan's own order (critical first, then by impact).
        return lines.OrderBy(l => l.Kind).ToList();
    }

    private static void CompareResults(ScanRecord previous, ScanRecord current, List<VisitLine> lines)
    {
        var sameVersion = previous.App == current.App;
        foreach (var now in current.Results)
        {
            if (now.Status == FindingStatus.Unknown || ScanRecord.Passing.Contains(now.Id)) continue;
            var before = Counterpart(previous.Results, now);
            if (before?.Status == FindingStatus.Unknown) continue;
            // A drive or monitor whose check could not run last time (one Unknown without an instance) was not judged.
            if (before is null && previous.Results.Any(r => r.Id == now.Id && r.Status == FindingStatus.Unknown)) continue;
            var line = (before?.Status == FindingStatus.Problem, now.Status == FindingStatus.Problem) switch
            {
                (false, true) => new VisitLine(sameVersion ? VisitChange.NewProblem : VisitChange.NewCheck),
                (true, true) when now.Critical && !before!.Critical || now.Severity > before!.Severity => new VisitLine(VisitChange.Worse),
                // A problem that became a note is not solved.
                (true, false) when now.Status == FindingStatus.Ok => new VisitLine(VisitChange.Solved),
                _ => null,
            };
            if (line is not null) lines.Add(line with { Finding = now.Key });
        }
    }

    /// <summary>
    /// The same result in the other scan: the same check on the same device. The number of a drive or display can move to
    /// another device, so when the key names another one, the device is looked for under its other key.
    /// </summary>
    private static ResultEntry? Counterpart(IReadOnlyList<ResultEntry> results, ResultEntry of)
    {
        var sameKey = results.FirstOrDefault(r => r.Key == of.Key && r.Subject == of.Subject);
        if (sameKey is not null || of.Subject is null) return sameKey;
        var sameDevice = results.Where(r => r.Id == of.Id && r.Subject == of.Subject).Take(2).ToList();
        return sameDevice is [var only] ? only : null;
    }

    private static void CompareFacts(ScanFacts before, ScanRecord current, List<VisitLine> lines)
    {
        var now = current.Facts;
        // Another processor or board is another PC (the data folder came along on the drive): its BIOS and memory are not compared.
        if (Same(before.Cpu, now.Cpu) && Same(before.Board, now.Board)) CompareBoard(before, current, lines);
        if (before.Graphics is not null && now.Graphics is not null)
            foreach (var card in now.Graphics)
                if (before.Graphics.FirstOrDefault(g => g.Name == card.Name) is { } old && old.Driver != card.Driver
                    && !lines.Exists(l => l.Kind == VisitChange.GraphicsDriver && l.Name == card.Name))
                    lines.Add(new VisitLine(VisitChange.GraphicsDriver) { Name = card.Name, From = old.Driver, To = card.Driver });
        if (before.Displays is not null && now.Displays is not null) CompareDisplays(before.Displays, current, lines);
        if (before.Volumes is not null && now.Volumes is not null) CompareVolumes(before.Volumes, current, lines);
        if (before.Startup is not null && now.Startup is not null)
        {
            var known = before.Startup.Select(WithoutVersion).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = now.Startup.Where(n => !known.Contains(WithoutVersion(n))).ToList();
            if (added.Count > 0) lines.Add(new VisitLine(VisitChange.NewStartup) { Names = added });
        }

        // Unknown on either side is not "another one".
        static bool Same(string? a, string? b) => a is null || b is null || a == b;
    }

    private static void CompareBoard(ScanFacts before, ScanRecord current, List<VisitLine> lines)
    {
        var now = current.Facts;
        var bios = before.Bios is not null && now.Bios is not null && before.Bios != now.Bios;
        var slower = false;
        if (before.Memory is { } old && now.Memory is { } memory)
        {
            // 6000 can read as 5988: a step down is larger than 3 %.
            slower = old.Modules == memory.Modules && old.Mts is { } was && memory.Mts is { } @is && @is < was * 0.97;
            if (old.Gb > memory.Gb) lines.Add(new VisitLine(VisitChange.LessMemory) { FromValue = old.Gb, ToValue = memory.Gb });
        }
        if (slower)
        {
            // The line says more than the result it belongs to, so it takes its place.
            var finding = current.Results.FirstOrDefault(r => r is { Id: XmpCheck.Id, Status: FindingStatus.Problem })?.Key;
            RemoveResultLine(lines, finding);
            lines.Add(new VisitLine(bios ? VisitChange.BiosAndMemory : VisitChange.MemorySlower)
            {
                Finding = finding, From = bios ? before.Bios : null, To = bios ? now.Bios : null, FromValue = before.Memory!.Mts, ToValue = now.Memory!.Mts,
            });
        }
        else if (bios)
        {
            lines.Add(new VisitLine(VisitChange.Bios) { From = before.Bios, To = now.Bios });
        }
    }

    private static void CompareDisplays(IReadOnlyList<DisplayFact> before, ScanRecord current, List<VisitLine> lines)
    {
        // Two monitors of one model cannot be told apart: they are compared in the order of their rate.
        foreach (var model in current.Facts.Displays!.Where(d => !d.Internal).GroupBy(d => d.Model, StringComparer.OrdinalIgnoreCase))
        {
            var old = before.Where(d => d.Model.Equals(model.Key, StringComparison.OrdinalIgnoreCase)).OrderByDescending(d => d.Hz).ToList();
            foreach (var (d, i) in model.OrderByDescending(d => d.Hz).Select((d, i) => (d, i)))
            {
                var finding = current.Results.FirstOrDefault(r => r.Id == RefreshRateCheck.Id && r.Subject == ResultEntry.HashOf(d.Name) && r.Status == FindingStatus.Problem)?.Key;
                VisitLine line;
                if (i >= old.Count)
                    line = new VisitLine(VisitChange.NewDisplay) { FromValue = d.Hz, ToValue = d.MaxHz > d.Hz + 1 ? d.MaxHz : null };
                // Another resolution is a choice, and the rates it offers differ.
                else if ((old[i].Width, old[i].Height) == (d.Width, d.Height) && d.Hz <= old[i].Hz - 2)
                    line = new VisitLine(VisitChange.DisplaySlower) { FromValue = old[i].Hz, ToValue = d.Hz };
                else continue;
                if (finding is not null) RemoveResultLine(lines, finding);
                lines.Add(line with { Name = d.Name, Finding = finding });
            }
        }
    }

    private static void CompareVolumes(IReadOnlyList<VolumeFact> before, ScanRecord current, List<VisitLine> lines)
    {
        foreach (var v in current.Facts.Volumes!)
        {
            // Another size under the same letter is another volume.
            if (before.FirstOrDefault(b => b.Root == v.Root && b.Size == v.Size) is not { } old) continue;
            var less = old.Free - v.Free;
            if (less < MuchSpace || (less < v.Size / 20 && less < old.Free / 4)) continue;
            var finding = $"{LowDiskSpaceCheck.Id}#{v.Root}";
            // "Low disk space" as a new or worse problem says it already.
            if (lines.Exists(l => l.Finding == finding)) continue;
            lines.Add(new VisitLine(VisitChange.LessFreeSpace) { Name = v.Root, FromValue = old.Free, ToValue = v.Free });
        }
    }

    private static void RemoveResultLine(List<VisitLine> lines, string? finding)
    {
        if (finding is not null) lines.RemoveAll(l => l.Finding == finding && l.Kind is VisitChange.NewProblem or VisitChange.NewCheck or VisitChange.Worse);
    }

    /// <summary>"Contoso Updater 128.0.2" and "Contoso Updater 129.0.1" are one program: an updater with its version in the name is not new.</summary>
    private static string WithoutVersion(string name) => Version().Replace(name, "").Trim();

    [GeneratedRegex(@"[\d.]+", RegexOptions.CultureInvariant)]
    private static partial Regex Version();
}
