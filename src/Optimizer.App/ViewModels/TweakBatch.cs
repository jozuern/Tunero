using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>What one button turns on together.</summary>
internal static class TweakBatch
{
    /// <summary>
    /// The tweaks that are off, of Safe risk and safe to apply together, with nothing blocking them (missing administrator
    /// rights block every row alike: the button is then off with the rest of the page). Alternatives that exclude each other
    /// (the power plans) are left out: which one to use is a choice, not something to turn on all at once. So is what the user
    /// left turned back.
    /// </summary>
    public static List<TweakItemViewModel> Of(IEnumerable<TweakItemViewModel> items)
    {
        var candidates = items.Where(i => !i.IsOn && !i.Status_.LeftAsIs && !i.IsLocked && i.Tweak.IsBatchSafe && i.Tweak.EffectiveRisk == Risk.Safe
                                          && i.Status_.Blocks.All(b => b.ReasonKey == "block.notElevated")).ToList();
        // Declared or by a shared target: of two tweaks on one setting the engine would block the second.
        return candidates.Where(i => !candidates.Any(o => o != i && TargetOverlap.Conflict(i.Tweak, o.Tweak))).ToList();
    }
}
