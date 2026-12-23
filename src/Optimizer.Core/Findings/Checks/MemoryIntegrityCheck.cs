using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings.Checks;

/// <summary>
/// F31: memory integrity (HVCI) is running. Information, never a problem: it is Microsoft's secure default, and from
/// October 2026 Windows quality updates turn it on for more PCs, so a gamer may see lower frame rates without knowing why.
/// Measured: about 6 % average and 8 % in the 1 % lows in CPU-limited games (ComputerBase 2023, Ryzen 7 5800X), more on
/// processors without MBEC/GMET, which emulate it (variant "noMbec"). A protection with a cost, not a brake: it has no
/// rating and names no effect, the page gives the numbers. The Expert tweak security.vbsOff turns it off, with its warnings.
/// With an anti-cheat that can ask for it (variant "antiCheat") it is simply fine, and the page has no steps to turn it
/// off: those are done in Windows, where Tunero could not undo them.
/// </summary>
public sealed class MemoryIntegrityCheck : IFindingCheck
{
    public const string Id = "F31.memoryIntegrity";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Firmware is not { } fw) yield break;
        var running = fw.VbsRunning && fw.HvciRunning;
        // VbsStatus < 0: Win32_DeviceGuard could not be read, so memory integrity is unknown, not off.
        var unknown = fw.VbsStatus < 0;
        // Those that refuse a PC without virtualization-based security and name memory integrity among what they ask for. Easy
        // Anti-Cheat names it too, but only for Windows Insider builds.
        var antiCheats = (p.Software?.AntiCheats ?? [])
            .Where(a => c.AntiCheat.AntiCheats.FirstOrDefault(s => s.Id == a.Id) is { BlocksVbsOff: true } s && s.Required.Concat(s.Sometimes).Contains("hvci"))
            .Select(a => a.DisplayName).ToList();
        var needed = running && antiCheats.Count > 0;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = unknown ? FindingStatus.Unknown : running && !needed ? FindingStatus.Info : FindingStatus.Ok,
            Variant = needed ? "antiCheat" : running && !fw.MbecAvailable ? "noMbec" : null,
            Impact = null,
            Facts =
            [
                new("fact.hvci", unknown ? "@unknown" : running ? "@on" : "@off"),
                new("fact.mbec", unknown ? "@unknown" : fw.MbecAvailable ? "@yes" : "@no"),
            ],
            Params = new Dictionary<string, string> { ["antiCheats"] = string.Join(", ", antiCheats) },
        };
    }
}
