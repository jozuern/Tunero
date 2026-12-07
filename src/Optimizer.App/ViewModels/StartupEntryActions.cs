using System.IO;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Startup;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The More options menu of a startup entry's row, the same on Startup and on Services &amp; tasks: show the file in File
/// Explorer, copy where the entry is registered, delete it (backed up first, put back on the Changes page). The page
/// reads its list again after a delete.
/// </summary>
public sealed partial class StartupEntryActions(IPageHost owner, AppServices services, ChangeRunner runner, Func<Task> reload)
{
    /// <summary>Selects the entry's file in File Explorer (started as the signed-in user, never elevated).</summary>
    [RelayCommand]
    private void ShowFile(StartupRow? row)
    {
        if (row?.Entry.ImagePath is not { } path || !File.Exists(path))
        {
            owner.ShowResult(Loc.Instance["Startup_FileMissing"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            return;
        }
        owner.ShowInExplorer(path, services.Elevation, missingText: Loc.Instance["Startup_FileMissing"]);
    }

    /// <summary>Deletes the entry through the engine: it is backed up first, and the Changes page puts it back.</summary>
    [RelayCommand]
    private async Task DeleteEntryAsync(StartupRow? row)
    {
        if (row is null || StartupTweaks.Delete(row.Entry) is not { } t) return;
        if (await runner.ApplyAsync(t)) await reload();
    }

    /// <summary>Copies where the entry is registered: the registry key, the folder or the task's path.</summary>
    [RelayCommand]
    private void CopyLocation(StartupRow? row)
    {
        if (row is null) return;
        try
        {
            System.Windows.Clipboard.SetText(row.Entry.Location);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // The clipboard is held by another program; nothing to do.
        }
    }
}
