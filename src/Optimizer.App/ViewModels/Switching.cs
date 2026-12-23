using Optimizer.App.Services;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>Turns a switch into apply or undo: undo when this app made the opposite change, else apply the new state.</summary>
internal static class Switching
{
    public static async Task<bool> SetAsync(AppServices services, ChangeRunner runner, Func<bool, TweakDefinition?> build, bool on)
    {
        if (build(!on) is { } opposite && services.Store.Exists(opposite.Id)) return await runner.UndoAsync(opposite);
        return build(on) is { } t && await runner.ApplyAsync(t);
    }
}
