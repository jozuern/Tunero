using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>The page whose service rows have the box with the start types.</summary>
public interface IServiceStartPage
{
    /// <summary>True when the start type may differ from the row now; the row shows the old one again after false.</summary>
    Task<bool> ChangeStartAsync(ServiceRowVm row, ServiceStart start);
}

/// <summary>Sets a service's start type: confirmed, backed up, and with one change per service.</summary>
internal sealed class ServiceStartChanges(IPageHost owner, AppServices services, ChangeRunner runner)
{
    /// <summary>
    /// What this app changed about the service before. <c>Undo</c>: the start type wanted now is the original one of its
    /// change, so that is undone instead. <c>First</c>: before 2.0 the Startup page had a switch for a service, which made
    /// its change under another id, and the engine would refuse this one for as a conflict; it is undone first.
    /// </summary>
    /// <exception cref="BackupUnreadableException">Locked by another process right now: deciding without it could record a changed value as the original.</exception>
    public static (TweakDefinition? Undo, TweakDefinition? First) EarlierChange(IPageHost owner, AppServices services, ServiceRow row, ServiceStart start)
    {
        var service = ServiceManager.StartTypeOwner(row.Name);
        var id = ServiceManager.ChangeId(service);
        var switched = services.Store.Get(StartupTweaks.ServiceChangeId(service, enabled: false)) ?? services.Store.Get(StartupTweaks.ServiceChangeId(service, enabled: true));
        if (services.Store.Get(id) is { } previous && previous.Entries.FirstOrDefault()?.Original.Data == start.ToString() && owner.ResolveTweak(id) is { } change) return (change, null);
        return (null, switched is null ? null : services.Engine.Resolve(switched));
    }

    /// <summary>True when the start type may differ from the row now, also when only the first of two steps was confirmed.</summary>
    public async Task<bool> ChangeAsync(ServiceRow row, ServiceStart start)
    {
        TweakDefinition? undo, first;
        try
        {
            (undo, first) = EarlierChange(owner, services, row, start);
        }
        catch (BackupUnreadableException ex)
        {
            owner.ShowResult(Loc.Instance.Format("Result_Error", ex.Message), Wpf.Ui.Controls.InfoBarSeverity.Error);
            return false;
        }
        if (undo is not null) return await runner.UndoAsync(undo);
        var current = row;
        if (first is not null)
        {
            // Undone first; that may already be the start type chosen here.
            if (!await runner.UndoAsync(first)) return false;
            current = current with { Start = await Task.Run(() => services.Context.Services.GetStartType(ServiceManager.StartTypeOwner(row.Name))) };
            if (current.Start == start) return true;
        }
        var written = ServiceManager.Change(current, start) is { } tweak && await runner.ApplyAsync(tweak);
        // Also after the undo alone (the second confirmation was cancelled): the row shows the start type in effect.
        return written || first is not null;
    }
}
