using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Findings.Checks;

/// <summary>
/// F32: a driver profile forces a DLSS 4.5 model (preset L, M or "the latest") on a GeForce RTX 20 or 30. These cards lack the
/// number format it is made for (FP8), and NVIDIA itself says they may prefer model K. Information, never a problem: the
/// newer model looks better in many scenes, so this is a choice. On RTX 40 and 50 the cost is small and the result is
/// always fine. Nothing is said about a card without DLSS.
/// </summary>
public sealed partial class DlssModelCheck : IFindingCheck
{
    public const string Id = "F32.dlssModel";
    public IReadOnlyList<string> DocIds => [Id];

    [GeneratedRegex(@"\bRTX\s*[23]0[5-9]0", RegexOptions.IgnoreCase)]
    private static partial Regex WithoutFp8();

    [GeneratedRegex(@"\bRTX\s*[45]0[5-9]0", RegexOptions.IgnoreCase)]
    private static partial Regex WithFp8();

    /// <summary>The DLSS 4.5 models. "The latest" is one of them until NVIDIA ships a newer one.</summary>
    public static bool IsHeavy(uint preset) => preset is Nvapi.DlssPresetL or Nvapi.DlssPresetM or Nvapi.DlssPresetLatest;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        var cards = p.Gpus?.Where(g => g.Vendor == Vendor.Nvidia && g.Kind == GpuKind.Discrete).ToList() ?? [];
        // With two cards the driver's setting serves both: the one that loses more decides.
        var older = cards.FirstOrDefault(g => WithoutFp8().IsMatch(g.Name));
        if ((older ?? cards.FirstOrDefault(g => WithFp8().IsMatch(g.Name))) is not { } card) yield break;
        if (p.Extras?.Nvidia?.DlssOverrides is not { } overrides)
        {
            yield return new Finding { Id = Id, Kind = FindingKind.Finding, Status = FindingStatus.Unknown, Impact = 3, Effects = [Effect.Fps] };
            yield break;
        }
        var heavy = overrides.Where(o => IsHeavy(o.Preset)).ToList();
        var costly = older is not null && heavy.Count > 0;
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = costly ? FindingStatus.Info : FindingStatus.Ok,
            Impact = 3,
            Effects = [Effect.Fps],
            Facts =
            [
                new("fact.gpu", card.ShortName),
                .. overrides.Count == 0 ? [new Fact("fact.dlssModel", "@none")]
                    : overrides.Take(12).Select(o => new Fact("fact.dlssModel",
                        Docs.Labels.Compose("dlssIn", o.Game ?? "@allGames", NvidiaValues.DlssPreset(o.Preset)))),
            ],
            Fix = costly ? RuntimeFixes.DlssModel(heavy) : null,
            Params = new Dictionary<string, string>
            {
                ["gpu"] = card.ShortName,
                ["forced"] = heavy.Count > 0 ? "yes" : "",
                ["everywhere"] = heavy.Any(o => o.Game is null) ? "yes" : "",
            },
        };
    }
}
