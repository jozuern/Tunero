using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;

namespace Optimizer.App.ViewModels;

/// <summary>A page whose service rows have the box with the start types: Services &amp; tasks and the Services tab of Startup.</summary>
public interface IServiceStartPage
{
    /// <summary>True when the start type may differ from the row now; the row shows the old one again after false.</summary>
    Task<bool> ChangeStartAsync(ServiceRowVm row, ServiceStart start);
}

/// <summary>
/// Sets a service's start type, the same way from both pages (<see cref="IServiceStartPage"/>): confirmed, backed up, and
/// with one change per service, whichever page made the last one.
/// </summary>
internal sealed class ServiceStartChanges(IPageHost owner, AppServices services, ChangeRunner runner)
{
    /// <summary>True when the start type may differ from the row now, also when only the first of two steps was confirmed.</summary>
    public async Task<bool> ChangeAsync(ServiceRow row, ServiceStart start)
    {
        // Back to the original start type of a change this app made: undo that change instead.
        var service = ServiceManager.StartTypeOwner(row.Name);
        var id = ServiceManager.ChangeId(service);
        TweakBackup? previousBackup, switched;
        try
        {
            previousBackup = services.Store.Get(id);
            // Before 2.0 the Startup page had a switch for a service, which made its change under another id.
            switched = services.Store.Get(StartupTweaks.ServiceChangeId(service, enabled: false)) ?? services.Store.Get(StartupTweaks.ServiceChangeId(service, enabled: true));
        }
        catch (BackupUnreadableException ex)
        {
            // Locked by another process right now: deciding without it could record a changed value as the original.
            owner.ShowResult(Loc.Instance.Format("Result_Error", ex.Message), Wpf.Ui.Controls.InfoBarSeverity.Error);
            return false;
        }
        if (previousBackup is { } previous && previous.Entries.FirstOrDefault()?.Original.Data == start.ToString()
            && owner.ResolveTweak(id) is { } t)
            return await runner.UndoAsync(t);
        var current = row;
        // A change of the same start type under the other id, which the engine would refuse this one for as a conflict.
        // Undone first; that may already be the start type chosen here.
        if (switched is not null && services.Engine.Resolve(switched) is { } onStartup)
        {
            if (!await runner.UndoAsync(onStartup)) return false;
            current = current with { Start = await Task.Run(() => services.Context.Services.GetStartType(service)) };
            if (current.Start == start) return true;
        }
        var written = ServiceManager.Change(current, start) is { } tweak && await runner.ApplyAsync(tweak);
        // Also after the undo alone (the second confirmation was cancelled): the row shows the start type in effect.
        return written || switched is not null;
    }
}
