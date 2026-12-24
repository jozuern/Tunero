using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Apps;

namespace Optimizer.App.ViewModels;

public sealed partial class AppsViewModel
{
    // ---------------- package managers ----------------

    private IReadOnlyList<PackageManagerInfo> _managers = [];
    private bool _managerDemo;
    private PackageUpdates? _packageRuns = packageRuns;

    private PackageUpdates PackageRuns => _packageRuns ??= new PackageUpdates(new Launch(), services.Context.Processes, services.Elevation);

    public ObservableCollection<ManagerRow> Managers { get; } = [];
    public ObservableCollection<ManagerRow> DeveloperTools { get; } = [];
    public ObservableCollection<ChocolateyUpdateRow> ChocolateyUpdates { get; } = [];

    /// <summary>What Update all and the Chocolatey updates printed, on the Package managers card.</summary>
    [ObservableProperty] private string _managerOutput = "";
    [ObservableProperty] private bool _hasManagers;
    [ObservableProperty] private bool _hasDeveloperTools;
    [ObservableProperty] private bool _hasManagerCard;
    [ObservableProperty] private string _managersSummary = "";

    /// <summary>The folded card's name for screen readers: its title and the summary under it.</summary>
    [ObservableProperty] private string _managersAutomationName = "";

    /// <summary>What Update all does with the listed managers; the Store's page only when the Store is there.</summary>
    [ObservableProperty] private string _managersHint = "";

    /// <summary>The card starts folded; opened or closed, it stays so for the session (the view model lives as long as the window).</summary>
    [ObservableProperty] private bool _managersExpanded;
    [ObservableProperty] private bool _canCheckChocolatey;
    [ObservableProperty] private bool _isCheckingChocolatey;
    [ObservableProperty] private string? _chocolateyNote;

    /// <summary>
    /// Developer aid for screenshots (--pm-demo): fixed package managers (all found, some developer tools) and a sample
    /// Chocolatey update list instead of this PC's. Nothing is read or run; Update all only shows its question. With
    /// <paramref name="expand"/> the cards start open; with <paramref name="pick"/> two apps are ticked, and winget has two updates
    /// and one app left out.
    /// </summary>
    public void UseManagerDemo(bool expand = false, bool pick = false)
    {
        _managerDemo = true;
        (ManagersExpanded, UpgradesExpanded) = (expand, expand);
        if (!pick) return;
        _winget = "winget.exe";
        _upgrades = [new("Mozilla Firefox (x64 de)", "Mozilla.Firefox", "145.0", "146.0"), new("7-Zip 24.08 (x64)", "7zip.7zip", "24.08", "25.01")];
        _leftOut = [new("OBS Studio", "OBSProject.OBSStudio", "31.0.1")];
        Tick(Optimizer.Core.Catalog.CatalogData.Current.Apps.Apps.Where(a => a.Category == Optimizer.Core.Catalog.CatalogData.Current.Apps.Apps[0].Category).Skip(1).Take(2).Select(a => a.Id));
    }

    /// <summary>The detected package managers (tests set them directly instead of reading this PC).</summary>
    internal void SetManagers(IReadOnlyList<PackageManagerInfo> managers)
    {
        _managers = managers;
        ShowManagers();
    }

    private void ShowManagers()
    {
        Managers.Clear();
        DeveloperTools.Clear();
        foreach (var m in _managers) (m.IsDeveloperTool ? DeveloperTools : Managers).Add(new ManagerRow(m));
        HasManagers = Managers.Count > 0;
        HasDeveloperTools = DeveloperTools.Count > 0;
        // Developer tools alone still get the card.
        HasManagerCard = HasManagers || HasDeveloperTools;
        var names = string.Join(", ", Managers.Select(m => m.Name));
        ManagersSummary = !HasDeveloperTools ? names
            : HasManagers ? Loc.Instance.Format("Apps_ManagersSummary", names, DeveloperTools.Count)
            : Loc.Instance.Format("Apps_DevToolsSummary", DeveloperTools.Count);
        ManagersAutomationName = Loc.Instance["Apps_ManagersTitle"] + ", " + ManagersSummary;
        ManagersHint = _managers.Any(m => m.Kind == ManagerKind.Store) ? Loc.Instance["Apps_ManagersHint"] : Loc.Instance["Apps_ManagersHintNoStore"];
        CanCheckChocolatey = TrustedChocolatey is not null;
        if (_managerDemo && ChocolateyUpdates.Count == 0)
        {
            ChocolateyUpdates.Add(new ChocolateyUpdateRow(new ChocolateyOutdated("git", "2.47.0", "2.47.1")));
            ChocolateyUpdates.Add(new ChocolateyUpdateRow(new ChocolateyOutdated("7zip", "24.08.0", "24.09.0")));
        }
        // A language switch relabels the rows in place: an update that runs keeps its row and its state.
        foreach (var row in ChocolateyUpdates) row.Relabel();
        if (_managerDemo && _chocolateyNoteText is null) ShowChocolateyNote(() => Loc.Instance.Format("Apps_ChocoCount", ChocolateyUpdates.Count));
        else if (_chocolateyNoteText is { } note) ChocolateyNote = note();
    }

    /// <summary>The note beside Check Chocolatey updates, built again in the new language after a switch.</summary>
    private Func<string>? _chocolateyNoteText;

    private void ShowChocolateyNote(Func<string> note)
    {
        _chocolateyNoteText = note;
        ChocolateyNote = note();
    }

    private PackageManagerInfo? TrustedChocolatey => _managers.FirstOrDefault(m => m is { Kind: ManagerKind.Chocolatey, Run: ManagerRun.Elevated });

    /// <summary>
    /// choco outdated from the checked folder (a read that asks the package sources; started by the user). It runs like
    /// any page operation (one at a time with changes, scans and updates), never while a package of the list updates,
    /// and ends after <see cref="PackageUpdates.OutdatedTimeout"/>.
    /// </summary>
    [RelayCommand]
    private async Task CheckChocolateyAsync()
    {
        if (IsCheckingChocolatey || TrustedChocolatey is not { } choco || _managerDemo) return;
        if (ChocolateyUpdates.Any(r => r.IsUpdating)) return;
        if (!ChangeGate.Instance.CanChange)
        {
            ShowChocolateyNote(() => Loc.Instance["Change_Busy"]);
            return;
        }
        IsCheckingChocolatey = true;
        try
        {
            await RunWorkAsync("choco outdated", async () =>
            {
                ShowChocolateyNote(() => Loc.Instance["Apps_ChocoChecking"]);
                ChocolateyUpdates.Clear();
                try
                {
                    var found = await PackageRuns.ChocolateyOutdatedAsync(choco);
                    foreach (var p in found ?? []) ChocolateyUpdates.Add(new ChocolateyUpdateRow(p));
                    ShowChocolateyNote(() => found is null ? Loc.Instance["Apps_ChocoCheckFailed"]
                        : found.Count == 0 ? Loc.Instance["Apps_ChocoNone"]
                        : Loc.Instance.Format("Apps_ChocoCount", found.Count));
                }
                catch (TimeoutException)
                {
                    ShowChocolateyNote(() => Loc.Instance["Apps_ChocoTimeout"]);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
                {
                    ShowChocolateyNote(() => Loc.Instance.Format("Result_Error", ex.Message));
                }
            });
        }
        finally
        {
            IsCheckingChocolatey = false;
        }
    }

    /// <summary>choco upgrade for one package of the update list, elevated from the checked folder.</summary>
    [RelayCommand]
    private async Task UpdateChocolateyPackageAsync(ChocolateyUpdateRow? row)
    {
        if (row is null || row.IsUpdating || row.Updated || IsCheckingChocolatey || TrustedChocolatey is not { } choco || _managerDemo) return;
        row.IsUpdating = true;
        row.ShowState(() => Loc.Instance["Apps_Updating"]);
        var progress = new LiveOutput(text => ManagerOutput = text, OutputMax).Progress;
        try
        {
            if (!await RunWorkAsync($"choco upgrade {row.Name}", async () =>
                {
                    // Inside the work, as for Check Chocolatey updates: the runner would catch a failed start itself and the
                    // row would say nothing.
                    try
                    {
                        var code = await PackageRuns.ChocolateyUpgradeAsync(choco, row.Package.Id, progress);
                        row.Updated = Chocolatey.IsSuccess(code);
                        row.ShowState(row.Updated ? () => Loc.Instance["Apps_Updated"] : () => Loc.Instance.Format("Apps_ChocoUpdateFailed", code));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or ArgumentException)
                    {
                        row.ShowState(() => Loc.Instance.Format("Result_Error", ex.Message));
                    }
                }))
                row.ShowState(null);
        }
        finally
        {
            row.IsUpdating = false;
        }
    }

    /// <summary>Copies a developer tool's commands; Tunero never runs them.</summary>
    [RelayCommand]
    private void CopyManagerCommand(ManagerRow? row)
    {
        if (row is null || row.CommandText.Length == 0) return;
        if (ClipboardText.TryCopy(row.CommandText)) row.CopyState = Loc.Instance["Apps_Copied"];
        else Owner.ShowResult(Loc.Instance["Log_CopyFailed"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }
}
