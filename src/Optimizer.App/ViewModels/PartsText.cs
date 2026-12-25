using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.App.ViewModels;

/// <summary>A row of "Do the parts run as they should?": the part, how it runs, what is possible, and why when the two differ.</summary>
/// <param name="FindingKey">The result behind the row, for its details; null where all is well.</param>
public sealed record PartItem(string Part, string? Name, string Now, string Possible, string Status, string? Why, string? FindingKey)
{
    /// <summary>The part has not answered yet: it does not count among those that could not be read.</summary>
    public bool StillReading { get; init; }

    public string DetailsName => Loc.Instance.Format("Parts_DetailsOf", Name is null ? Part : $"{Part}, {Name}");

    // What screen readers announce for this item in a list.
    public override string ToString() => $"{(Name is null ? Part : $"{Part}, {Name}")}. {Loc.Instance["Parts_Now"]}: {Now}. {Loc.Instance["Parts_Possible"]}: {Possible}";
}

/// <summary>A part in "Is an upgrade enough?".</summary>
public sealed record UpgradeLine(string Title, string Text, string Status, string? Effort)
{
    public override string ToString() => $"{Title}. {Text}";
}

/// <summary>The answer to "Is an upgrade enough?" in words.</summary>
/// <param name="MemoryKind">"DDR4 SO-DIMM 3200 MT/s", to copy; null when more memory is no step.</param>
/// <param name="AskForProcessor">The processor is one the app cannot place: the link to Microsoft's lists shows.</param>
/// <param name="LookAtStartup">No part is the reason: the link to Startup shows.</param>
public sealed record UpgradeCard(string Answer, IReadOnlyList<UpgradeLine> Lines, string? MemoryKind, bool AskForProcessor, bool LookAtStartup);

/// <summary>The words for <see cref="PartsTable"/> and <see cref="UpgradeAnswer"/> on System info.</summary>
public static class PartsText
{
    /// <summary>Microsoft's lists of the processors Windows 11 supports (opened 2026-12-25).</summary>
    public const string ProcessorLists = "https://learn.microsoft.com/windows-hardware/design/minimum/windows-processor-requirements";

    /// <summary>What there is to look at first, then what was not read, then what runs as it should.</summary>
    public static IReadOnlyList<PartItem> Rows(IReadOnlyList<PartRow> rows, string goal)
    {
        var l = Loc.Instance;
        string Value(PartRow r, string value) => r.Finding.StillReading && value == PartsTable.Unknown ? l["Scan_StillReading"] : Labels.Current.Value(l.Language, value);
        return rows.OrderBy(r => r.State switch { PartState.Look => 0, PartState.Note => 1, PartState.Unknown => 2, _ => 3 }).Select(r => new PartItem(
            l[$"Parts_{r.Kind}"], r.Name, Value(r, r.Now), Value(r, r.Possible),
            r.State switch { PartState.Good => "Ok", PartState.Look => "Problem", PartState.Note => "Info", _ => r.Finding.StillReading ? StatusIcons.Reading : "Unknown" },
            r.OtherEnd ? l["Parts_OtherEnd"]
                : r.Finding.StillReading ? l["Scan_StillReadingDetails"]
                : r.State != PartState.Good && DocStore.GetOrEnglish(r.Finding.Id, l.Language) is { } page ? DateText.Regional(DocStore.Summary(page, r.Finding, goal)) : null,
            r.State == PartState.Good ? null : FindingItemViewModel.KeyOf(r.Finding)) { StillReading = r.Finding.StillReading }).ToList();
    }

    /// <summary>"All 7 run as they should.", "2 of 7 could do more. 1 could not be read."; null without a row.</summary>
    public static string? Summary(IReadOnlyList<PartItem> rows)
    {
        if (rows.Count == 0) return null;
        var l = Loc.Instance;
        var more = rows.Count(r => r.Status is "Problem" or "Info");
        var reading = rows.Count(r => r.StillReading);
        var unread = rows.Count(r => r.Status == "Unknown");
        var parts = new List<string>();
        if (more > 0) parts.Add(l.Format(more == 1 ? "Parts_MoreOne" : "Parts_More", more, rows.Count));
        else if (reading + unread < rows.Count) parts.Add(reading + unread > 0 ? l["Parts_RestGood"] : rows.Count == 1 ? l["Parts_AllGoodOne"] : l.Format("Parts_AllGood", rows.Count));
        if (reading > 0) parts.Add(l.Format(reading == 1 ? "Parts_ReadingOne" : "Parts_Reading", reading));
        if (unread > 0) parts.Add(l.Format(unread == 1 ? "Parts_UnreadOne" : "Parts_Unread", unread));
        return string.Join(" ", parts);
    }

    /// <summary>The table for the copied text.</summary>
    public static HwSection? Section(IReadOnlyList<PartItem> rows) => rows.Count == 0 ? null
        : new HwSection(Loc.Instance["Parts_Title"], rows.Select(r => new SummaryItem(r.Name is null ? r.Part : $"{r.Part} ({r.Name})",
            Loc.Instance.Format("Parts_CopyRow", r.Now, r.Possible))).ToList());

    /// <param name="shutdowns">The result about unexpected shutdowns while it is a problem: a line before the parts, which may not change it.</param>
    public static UpgradeCard Card(UpgradeAnswer a, HardwareProfile pc, Finding? shutdowns)
    {
        var l = Loc.Instance;
        var memory = pc.Memory;
        var gb = memory is null ? 0 : (int)Math.Round(memory.TotalBytes / (double)(1L << 30));
        var stuck = a.Memory == UpgradeState.Slows && a.Kit?.Soldered == true;
        var answer = (a.Verdict, a.Processor) switch
        {
            (UpgradeVerdict.Enough, _) => l["Upgrade_Enough"],
            (UpgradeVerdict.EnoughIfSupported, _) => l["Upgrade_EnoughIfSupported"],
            (UpgradeVerdict.ForNow, TriState.No) => l["Upgrade_ForNow"],
            (UpgradeVerdict.ForNow, _) => l.Format("Upgrade_Partly", gb),
            (UpgradeVerdict.NotEnough, _) when stuck => l.Format("Upgrade_NotMemory", gb),
            (UpgradeVerdict.NotEnough, _) => l["Upgrade_NotProcessor"],
            _ => l["Upgrade_NotTheParts"],
        };
        var drive = a.DriveFails ? "Upgrade_DriveFails" : a.Drive switch { UpgradeState.Slows => "Upgrade_DriveSlow", UpgradeState.Fine => "Upgrade_DriveFine", _ => "Upgrade_DriveUnknown" };
        var buyMemory = a.Steps.Contains(UpgradePart.Memory);
        return new UpgradeCard(answer,
        [
            .. shutdowns is null ? Array.Empty<UpgradeLine>() : [new(FindingItemViewModel.TitleOf(shutdowns, l.Language), Shutdowns(pc.Extras?.UnexpectedShutdowns?.Count ?? 0), "Problem", null)],
            new(l["Upgrade_Drive"], l[drive], a.DriveFails || a.Drive == UpgradeState.Slows ? "Problem" : a.Drive == UpgradeState.Fine ? "Ok" : "Unknown",
                a.Steps.Contains(UpgradePart.Drive) ? Effort(a.DriveFails ? DiskHealthCheck.Id : SystemOnHddCheck.Id) : null),
            new(l["Hw_Memory"], MemoryLine(a, pc, gb, stuck), a.Memory switch { UpgradeState.Slows => "Problem", UpgradeState.Fine => "Ok", _ => "Unknown" }, buyMemory ? Effort(LowRamCheck.Id) : null),
            new(l["Hw_Cpu"], l[a.Processor switch { TriState.Yes => "Upgrade_ProcessorYes", TriState.No => "Upgrade_ProcessorNo", _ => "Upgrade_ProcessorUnknown" }],
                a.Processor switch { TriState.Yes => "Ok", TriState.No => "Problem", _ => "Unknown" }, null),
        ], buyMemory ? a.Kit?.Name : null, a.Processor == TriState.Unknown, a.Verdict == UpgradeVerdict.NotTheParts);
    }

    private static string Shutdowns(int count) => count == 1 ? Loc.Instance["Upgrade_ShutdownsOne"] : Loc.Instance.Format("Upgrade_Shutdowns", count);

    private static string MemoryLine(UpgradeAnswer a, HardwareProfile pc, int gb, bool stuck)
    {
        var l = Loc.Instance;
        if (pc.Memory is not { } memory || a.Memory == UpgradeState.Unknown) return l["Upgrade_MemoryUnknown"];
        var parts = new List<string>
        {
            memory.InUseBytes is { } used ? l.Format("Upgrade_MemoryInUse", gb, used / (double)(1L << 30)) : l.Format("Upgrade_MemoryInstalled", gb),
        };
        if (a.Memory == UpgradeState.Fine) parts.Add(l["Upgrade_MemoryFine"]);
        else if (stuck) parts.Add(l.Format("Upgrade_MemorySoldered", a.Kit!.Type));
        else
        {
            parts.Add(l["Upgrade_MemorySlow"]);
            if (a.Kit is { Free: { } free, Slots: { } slots }) parts.Add(free switch { 0 => l["Upgrade_SlotsNone"], 1 => l.Format("Upgrade_SlotsOne", slots), _ => l.Format("Upgrade_Slots", free, slots) });
            if (a.Kit is { } kit) parts.Add(l.Format(pc.IsLaptop ? "Upgrade_MemoryKindLaptop" : "Upgrade_MemoryKind", kit.Name));
        }
        return string.Join(" ", parts);
    }

    /// <summary>"Needs a new part, about 1 hour.", as the result of the same check says it.</summary>
    private static string? Effort(string checkId) =>
        CatalogData.Current.Guide.For(new Finding { Id = checkId, Kind = FindingKind.Advisor, Status = FindingStatus.Problem }) is { } entry
            ? FindingGuide.Line(entry, Labels.Current, Loc.Instance.Language) : null;
}
