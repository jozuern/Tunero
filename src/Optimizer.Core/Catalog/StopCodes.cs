using System.Globalization;
using System.Text;

namespace Optimizer.Core.Catalog;

/// <summary>
/// What a Stop code (blue screen) or the code of a live dump means (Catalog/Data/stopcodes.json): Windows stores only the
/// number, and Microsoft's page for it is written for driver developers.
/// </summary>
public sealed class StopCodeCatalog
{
    public List<StopCodeStep> Steps { get; init; } = [];
    public List<StopCode> Codes { get; init; } = [];

    /// <summary>The steps for a PC whose codes point to different parts: the memory first, which several of Microsoft's pages name.</summary>
    public List<string> MixedSteps { get; init; } = [];

    /// <summary>MANUALLY_INITIATED_POWER_BUTTON_HOLD: somebody held the power button down. A forced power off, no crash.</summary>
    public const uint PowerButtonHeld = 0x1C8;

    /// <summary>A code as Microsoft writes it: event 41 stores 159, the documentation lists 0x0000009F.</summary>
    public static string Format(uint code) => $"0x{code:X8}";

    public StopCode? Find(uint code) => Codes.FirstOrDefault(c => c.Number == code);

    /// <summary>
    /// The steps for what <paramref name="codes"/> (newest first) point to: those of the newest known code when all known
    /// ones name the same area, else <see cref="MixedSteps"/>. Empty when no code is known.
    /// </summary>
    public IReadOnlyList<StopCodeStep> StepsFor(IEnumerable<uint> codes)
    {
        var known = codes.Select(Find).OfType<StopCode>().ToList();
        var ids = known.Count == 0 ? [] : IsMixed(known) ? MixedSteps : known[0].Steps;
        return ids.Select(id => Steps.First(s => s.Id == id)).ToList();
    }

    /// <summary>The codes point to more than one area.</summary>
    public static bool IsMixed(IEnumerable<StopCode> codes) => codes.Select(c => c.Area).Distinct().Skip(1).Any();

    /// <summary>The steps as a numbered list, for the explanation page.</summary>
    public static string List(IEnumerable<StopCodeStep> steps, string lang)
    {
        var sb = new StringBuilder();
        foreach (var step in steps) sb.Append("1. ").AppendLine(step.TextIn(lang));
        return sb.ToString().TrimEnd();
    }
}

/// <summary>The part of the PC a code points to. System: Windows itself, or Microsoft names no part.</summary>
public enum StopArea { Hardware, Memory, Graphics, Storage, Driver, Power, System }

public sealed class StopCode
{
    /// <summary>"0x00000124".</summary>
    public string Code { get; init; } = "";

    /// <summary>Microsoft's name for it ("WHEA_UNCORRECTABLE_ERROR").</summary>
    public string Name { get; init; } = "";
    public StopArea Area { get; init; }

    /// <summary>Windows only writes a report under this code; it never stops with it.</summary>
    public bool LiveDump { get; init; }
    public Dictionary<string, string> Text { get; init; } = [];
    public List<string> Steps { get; init; } = [];
    public string Source { get; init; } = "";

    public uint Number => uint.Parse(Code.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    public string TextIn(string lang) => Text.GetValueOrDefault(lang) ?? Text.GetValueOrDefault("en") ?? "";
}

public sealed class StopCodeStep
{
    public string Id { get; init; } = "";

    /// <summary>The step changes something in the BIOS: the page puts the step about the recovery key right before the first of them.</summary>
    public bool Bios { get; init; }

    /// <summary>The step is about a part a laptop does not have (a power supply with a wattage of its own): it is left out there.</summary>
    public bool Desktop { get; init; }
    public Dictionary<string, string> Text { get; init; } = [];

    public string TextIn(string lang) => Text.GetValueOrDefault(lang) ?? Text.GetValueOrDefault("en") ?? "";
}
