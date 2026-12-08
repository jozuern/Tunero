using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed partial class AppsViewModel
{
    // ---------------- any package from winget ----------------

    public ObservableCollection<WingetResultRow> SearchResults { get; } = [];
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private string? _searchNote;

    /// <summary>What winget printed for an install from the search, under the results (the page's own output box is below the long list).</summary>
    [ObservableProperty] private string _searchOutput = "";

    /// <summary>Searches the winget community repository with the trusted winget (a read: nothing is installed).</summary>
    [RelayCommand]
    private async Task SearchWingetAsync()
    {
        if (IsSearching) return;
        var query = WingetQuery.Trim();
        if (!Winget.IsSafeQuery(query))
        {
            SearchNote = Loc.Instance["Apps_SearchInvalid"];
            return;
        }
        if (_winget is null)
        {
            SearchNote = Loc.Instance["Apps_NoWinget"];
            return;
        }
        IsSearching = true;
        SearchNote = Loc.Instance["Apps_Searching"];
        SearchResults.Clear();
        try
        {
            var found = await Winget.SearchAsync(services.Context.Processes, _winget, query, CancellationToken.None);
            foreach (var p in found) SearchResults.Add(new WingetResultRow(p));
            SearchNote = found.Count == 0 ? Loc.Instance.Format("Apps_SearchNone", query) : Loc.Instance.Format("Apps_SearchCount", found.Count);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or TimeoutException)
        {
            SearchNote = Loc.Instance.Format("Result_Error", ex.Message);
        }
        finally
        {
            IsSearching = false;
        }
    }

    /// <summary>
    /// Installs a package from the search after a confirmation that says Tunero did not review it: for the whole PC where
    /// the package offers that, else (only a per-user installer) for the signed-in user in winget's own window.
    /// </summary>
    [RelayCommand]
    private async Task InstallFoundAsync(WingetResultRow? row)
    {
        if (row is null || row.IsInstalling) return;
        if (_winget is null)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance.Format("Apps_FoundConfirmTitle", row.Name), Loc.Instance.Format("Apps_FoundConfirmText", row.Name, row.Package.Id),
                Loc.Instance["Apps_Install"])) return;
        var app = new AppEntry { Id = row.Package.Id, Name = row.Name, WingetScope = "machine" };
        var installed = false;
        row.IsInstalling = true;
        row.StateText = Loc.Instance["Apps_Installing"];
        var progress = new LiveOutput(text => SearchOutput = text, OutputMax).Progress;
        try
        {
            var winget = _winget;
            if (!await RunWorkAsync($"install {app.Id} (search)", async () =>
                {
                    var code = await Winget.InstallAsync(services.Context.Processes, winget, app, progress, CancellationToken.None);
                    if (code == Winget.NoApplicableInstaller && _wingetForUser is { } forUser)
                    {
                        // Only a per-user installer: it runs as the signed-in user, in winget's own window.
                        var path = Winget.InstallForUser(forUser, new AppEntry { Id = app.Id, Name = app.Name, Scope = AppScope.User, WingetScope = "user" }, services.Elevation);
                        row.StateText = path == DeElevatedLauncher.Path.Failed ? Loc.Instance.Format("Result_Error", "winget") : Loc.Instance["Apps_StartedForUser"];
                    }
                    else
                    {
                        installed = Winget.IsSuccess(code);
                        row.StateText = installed ? Loc.Instance["Apps_Installed"] : Loc.Instance.Format("Apps_Failed", $"0x{code:X8}");
                    }
                }))
                row.StateText = "";
        }
        finally
        {
            row.IsInstalling = false;
        }
        // A package of the reviewed list installed from the search shows as installed there too.
        if (installed) ReadProgramsAfterInstall();
    }
}
