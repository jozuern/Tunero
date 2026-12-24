using Optimizer.Core.Catalog;

namespace Optimizer.Core.Hardware;

/// <summary>
/// Whether a processor is on Microsoft's lists for Windows 11
/// (learn.microsoft.com/windows-hardware/design/minimum/supported/windows-11-supported-intel-processors and -amd-processors).
/// The lists name series, so whole generations are answered and the edges stay unknown: a wrong "no" would tell somebody
/// to replace a PC that is fine.
/// </summary>
public static class ProcessorSupport
{
    public static TriState OfWindows11(CpuInfo? cpu) => cpu?.Vendor switch
    {
        Vendor.Intel => Intel(cpu.Name),
        Vendor.Amd => Amd(cpu),
        _ => TriState.Unknown,
    };

    private static TriState Intel(string name)
    {
        // Core Ultra and "Core 7 150U" came after the lists' lowest generation.
        if (RegexCache.Get(@"\bCore(?:\(TM\))? (?:Ultra|[3579]) ").IsMatch(name)) return TriState.Yes;
        // Before the generations had numbers: Core 2, Core Duo.
        if (RegexCache.Get(@"\bCore(?:\(TM\))?\s?2\b").IsMatch(name)) return TriState.No;
        var m = RegexCache.Get(@"\bi[3579]-(\d{3,5})([A-Z]*)").Match(name);
        // Pentium, Celeron, Atom, Core m and Xeon count their models differently.
        if (!m.Success) return TriState.Unknown;
        var number = m.Groups[1].Value;
        // Three digits: 1st generation. Four digits starting with 1: mobile chips of the 10th to 14th (i5-1135G7).
        var generation = number.Length == 3 ? 1 : number.Length == 5 || number[0] == '1' ? int.Parse(number[..2], System.Globalization.CultureInfo.InvariantCulture)
            : number[0] - '0';
        // 7th generation: the X series and the i7-7820HQ (in some PCs) are on the list, the others are not.
        return generation >= 8 ? TriState.Yes : generation == 7 && (m.Groups[2].Value.StartsWith('X') || number == "7820") ? TriState.Unknown : TriState.No;
    }

    /// <summary>
    /// The list begins with Zen+ (Ryzen 2600, 2700). Zen (Ryzen 1000, and the 2200G and 2400G of the same design) is not on it,
    /// and neither is anything before it.
    /// </summary>
    private static TriState Amd(CpuInfo cpu) => cpu.Family switch
    {
        > 0 and < 0x17 => TriState.No,
        0x17 when cpu.Model is 0x01 or 0x11 => TriState.No,
        // 08h Pinnacle Ridge (Zen+), 18h Picasso, 31h and up Zen 2. 20h (Dali: Athlon 3000 series) is on the list in part.
        0x17 when cpu.Model is 0x08 or 0x18 or >= 0x30 => TriState.Yes,
        > 0x17 => TriState.Yes,
        _ => TriState.Unknown,
    };
}
