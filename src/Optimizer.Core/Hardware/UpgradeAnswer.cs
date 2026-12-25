using System.Globalization;
using Optimizer.Core.Findings.Checks;

namespace Optimizer.Core.Hardware;

public enum UpgradeVerdict
{
    /// <summary>A part slows the PC down, it can be changed, and Microsoft supports the processor.</summary>
    Enough,

    /// <summary>The same, but whether the processor is on Microsoft's list is not known.</summary>
    EnoughIfSupported,

    /// <summary>A new part helps now, and the processor is not on Microsoft's list for Windows 11.</summary>
    ForNow,

    /// <summary>What slows the PC down cannot be changed, or it is only the processor.</summary>
    NotEnough,

    /// <summary>The drive is an SSD and the memory is enough: new ones would change little.</summary>
    NotTheParts,
}

public enum UpgradePart { Drive, Memory, Processor }

/// <summary>How one part does; <see cref="Slows"/> is what the answer is about.</summary>
public enum UpgradeState { Fine, Slows, Unknown }

/// <summary>What the memory is, for buying the same kind.</summary>
/// <param name="Free">Empty slots; null when the firmware does not say.</param>
/// <param name="Soldered">Low power memory: part of the board in nearly every laptop, and nothing to add to.</param>
public sealed record MemoryKit(string Type, string? Form, int? Mts, int Modules, int ModuleGb, int? Slots, int? Free, bool Soldered)
{
    /// <summary>"DDR4 SO-DIMM 3200 MT/s": what a shop asks for.</summary>
    public string Name => string.Join(' ', new[] { Type, Form, Mts is { } mts ? string.Create(CultureInfo.InvariantCulture, $"{mts} MT/s") : null }.Where(s => s is not null));
}

/// <summary>
/// "Is an upgrade enough?" for a PC that feels slow, from what the scan knows: the Windows drive, the memory, and whether
/// Microsoft supports the processor. It names no product and no price, and says "unknown" where the scan does not know.
/// </summary>
/// <param name="DriveFails">The Windows drive reports that it is failing: it has to be replaced whatever the rest says.</param>
public sealed record UpgradeAnswer(UpgradeVerdict Verdict, UpgradeState Drive, bool DriveFails, UpgradeState Memory, MemoryKit? Kit, TriState Processor)
{
    /// <summary>The steps worth taking, the one with the largest effect first.</summary>
    public IReadOnlyList<UpgradePart> Steps { get; init; } = [];

    /// <summary>Up to this much memory counts as little, as in F13.</summary>
    private const double LittleGb = 8.5;

    /// <param name="asked">The user chose the profile for older PCs: the answer is there even when nothing slows the PC down.</param>
    /// <returns>Null when nothing suggests the question.</returns>
    public static UpgradeAnswer? For(HardwareProfile p, bool asked)
    {
        // The parts of a virtual machine are the host's.
        if (p.System?.IsVirtualMachine == true) return null;
        // Half of the parts would give an answer that is another one in a moment.
        if (new[] { ScanPart.System, ScanPart.Storage, ScanPart.DiskHealth, ScanPart.Memory, ScanPart.Cpu }.Any(p.IsBeingRead)) return null;
        var system = p.Storage?.Volumes.FirstOrDefault(v => v.IsSystem);
        var disk = system is null ? null : p.Storage!.DiskOf(system);
        var drive = disk?.MediaType switch { DiskMedia.Hdd => UpgradeState.Slows, DiskMedia.Ssd or DiskMedia.Scm => UpgradeState.Fine, _ => UpgradeState.Unknown };
        var fails = disk is not null && p.Extras?.DiskHealth.Any(d => d.IsProblem && d.DeviceId == disk.Number.ToString(CultureInfo.InvariantCulture)) == true;
        var memory = p.Memory is not { TotalBytes: > 0 } m ? UpgradeState.Unknown : m.TotalBytes / (double)(1L << 30) <= LittleGb ? UpgradeState.Slows : UpgradeState.Fine;
        var kit = KitOf(p.Memory);
        var processor = ProcessorSupport.OfWindows11(p.Cpu);

        var slow = drive == UpgradeState.Slows || memory == UpgradeState.Slows;
        // A processor that is not on the list is no reason to bring it up to somebody who is happy with the PC.
        if (!asked && !slow && !fails) return null;

        var steps = new List<UpgradePart>();
        if (drive == UpgradeState.Slows || fails) steps.Add(UpgradePart.Drive);
        if (memory == UpgradeState.Slows && kit?.Soldered != true) steps.Add(UpgradePart.Memory);
        var stuck = memory == UpgradeState.Slows && kit?.Soldered == true;
        var verdict = steps.Count == 0
            ? stuck || processor == TriState.No ? UpgradeVerdict.NotEnough : UpgradeVerdict.NotTheParts
            : processor switch
            {
                TriState.No => UpgradeVerdict.ForNow,
                // Little memory nobody can add to stays the next limit after the drive.
                _ when stuck => UpgradeVerdict.ForNow,
                TriState.Yes => UpgradeVerdict.Enough,
                _ => UpgradeVerdict.EnoughIfSupported,
            };
        // "The parts are fine" needs parts that were read, also where the processor is the only thing against the PC.
        if (steps.Count == 0 && !stuck && (drive == UpgradeState.Unknown || memory == UpgradeState.Unknown)) return null;
        return new UpgradeAnswer(verdict, drive, fails, memory, kit, processor) { Steps = steps };
    }

    /// <summary>Null when the modules are not known or differ in kind: then only a look at them tells.</summary>
    internal static MemoryKit? KitOf(MemoryInfo? memory)
    {
        if (memory?.Modules is not { Count: > 0 } modules) return null;
        var first = modules[0];
        if (first.Type == "Unknown" || modules.Any(m => m.Type != first.Type || m.FormFactor != first.FormFactor)) return null;
        var soldered = first.Type.StartsWith("LPDDR", StringComparison.Ordinal);
        var form = first.FormFactor switch { 8 => "DIMM", 12 => "SO-DIMM", _ => null };
        // Free slots only where the modules sit in some: firmware counts soldered chips as slots too.
        var slots = form is null || soldered ? null : memory.Slots;
        return new MemoryKit(first.Type, soldered ? null : form, modules.Min(m => m.SpeedMts) is > 0 and var mts ? mts : null, modules.Count, (int)(modules.Max(m => m.CapacityBytes) >> 30),
            slots, slots is { } n ? Math.Max(0, n - modules.Count) : null, soldered);
    }
}
