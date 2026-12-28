using Optimizer.App.Services;
using Optimizer.Core.Backup;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;
using Optimizer.Core.Updates;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    private bool? _reapplyOn;

    /// <summary>
    /// The re-apply task (<see cref="ReapplyTask"/>) can be set up: the published exe, run as administrator by the
    /// signed-in account itself, in a folder only administrators can change (the task starts it elevated without asking).
    /// </summary>
    public bool ReapplyAvailable => Install.IsPublishedExe && Install.Elevated && !_services.Elevation.UserMismatch &&
        _services.Elevation.SessionUserSid is not null && ReapplyTask.CanRegister(Install.ExePath, TrustedPath.IsAdminOnlyBelowSharedFolders);

    /// <summary>The simple view leaves out what cannot be switched here; the full one says why.</summary>
    public bool ShowsReapply => FullView || ReapplyAvailable;

    /// <summary>What the switch does, or why it is off here (an unknown signed-in account counts as another one: the task needs it).</summary>
    public string ReapplyHint => Loc.Instance[
        ReapplyAvailable ? "Reapply_Hint"
        : !Install.IsPublishedExe || !Install.Elevated ? "Reapply_NotHere"
        : _services.Elevation.UserMismatch || _services.Elevation.SessionUserSid is null ? "Reapply_OtherAccount"
        : CanInstall ? "Reapply_UserFolder" : "Reapply_UserFolderManual"];

    /// <summary>
    /// The task is set up (its backup is on the Changes page), and not one that somebody removed and the user left that way.
    /// Switching runs the change through the runner, with its confirmation.
    /// </summary>
    public bool ReapplyOn
    {
        get => _reapplyOn ??= HasBackup(ReapplyTask.TweakId, b => b.LeftAt is null);
        set
        {
            if (value == ReapplyOn) return;
            SetReapplyAsync(value).Forget("re-apply task");
        }
    }

    private bool HasBackup(string id, Func<TweakBackup, bool>? which = null)
    {
        try
        {
            return _services.Store.Get(id) is { } backup && which?.Invoke(backup) != false;
        }
        catch (BackupUnreadableException)
        {
            return true;
        }
    }

    private async Task SetReapplyAsync(bool on)
    {
        // Out of the binding's setter first: the confirmation is a modal dialog, and a setter that waits on it blocks
        // whoever set the value (UI Automation's Toggle waits until the dialog closes).
        await Task.Yield();
        if (on && Install.ExePath is { } exe && _services.Elevation.SessionUserSid is { } sid) await Runner.ApplyAsync(ReapplyTask.Definition(exe, sid));
        else if (!on && _services.Engine.Resolve(ReapplyTask.TweakId) is { } t) await Runner.UndoAsync(t);
        RefreshReapply();
    }

    /// <summary>
    /// A task an earlier version registered gets today's form, which runs without the user's environment
    /// (<see cref="ReapplyTask"/>). Nothing when the task is off or cannot be set up from here.
    /// </summary>
    public Task RenewReapplyTaskAsync() => ReapplyOn && ReapplyAvailable ? CommandLineApply.RenewTaskAsync(_services, Install.ExePath) : Task.CompletedTask;

    private readonly TaskCompletionSource _firstResult = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The first scan that gives a result, whichever it is, shows that this version works here. Only then does the version
    /// before the update go (<paramref name="fallback"/>, null without one), and only after it does the re-apply task get
    /// today's form: with that one, the version before would only find the changes to the whole PC, not the user's.
    /// </summary>
    public async Task FinishUpdateAsync(UpdateFallback? fallback)
    {
        await _firstResult.Task;
        if (fallback is not null) await Task.Run(fallback.Finish);
        await RenewReapplyTaskAsync();
    }

    /// <summary>After any change (an undo on the Changes page, Undo all) and any decision about it: the switch shows the task as it is.</summary>
    private void RefreshReapply()
    {
        _reapplyOn = null;
        OnPropertyChanged(nameof(ReapplyOn));
    }
}
