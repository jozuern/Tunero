using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

public sealed partial class AppsViewModel
{
    // ---------------- apps left out of Update all ----------------

    /// <summary>What Update all would install with winget, from the last check.</summary>
    public ObservableCollection<UpgradeRow> Upgrades { get; } = [];

    /// <summary>The programs winget leaves out, with the way back.</summary>
    public ObservableCollection<LeftOutRow> LeftOut { get; } = [];

    /// <summary>The pins of this account without the one Update all may set on Tunero itself.</summary>
    private IReadOnlyList<WingetSearchResult> _leftOut = [];

    /// <summary>The card is unfolded; folded when the page opens.</summary>
    [ObservableProperty] private bool _upgradesExpanded;
    [ObservableProperty] private bool _hasUpgradeCard;
    [ObservableProperty] private bool _hasUpgrades;
    [ObservableProperty] private bool _hasLeftOut;
    [ObservableProperty] private string _upgradesSummary = "";

    /// <summary>The folded card's name for screen readers: its title and the summary under it.</summary>
    [ObservableProperty] private string _upgradesAutomationName = "";

    /// <summary>
    /// winget keeps pins per account. Under a separate administrator account a pin set here would not hold for the programs
    /// of the signed-in user, so none is offered.
    /// </summary>
    public bool CanLeaveOut => !services.Elevation.UserMismatch;

    /// <summary>Reads winget's pins. A failure leaves the list as it was: the check itself has worked.</summary>
    /// <param name="limit">How long winget may take; null: as long as for every list.</param>
    private async Task ReadLeftOutAsync(string winget, TimeSpan? limit = null)
    {
        try
        {
            var pins = await Task.Run(() => Winget.ListPinsAsync(services.Context.Processes, winget, CancellationToken.None, limit));
            _leftOut = [.. pins.Where(p => !p.Id.Equals(Optimizer.Core.Updates.WingetPackage.Id, StringComparison.OrdinalIgnoreCase))];
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"winget pins not read: {ex.Message}");
        }
    }

    private void ShowUpgradeRows()
    {
        Upgrades.Clear();
        foreach (var u in _upgrades ?? []) Upgrades.Add(new UpgradeRow(u));
        LeftOut.Clear();
        foreach (var p in _leftOut) LeftOut.Add(new LeftOutRow(p));
        HasUpgrades = Upgrades.Count > 0;
        HasLeftOut = LeftOut.Count > 0;
        HasUpgradeCard = HasUpgrades || HasLeftOut;
        UpgradesSummary = Loc.Instance.Format("Apps_UpgradesSummary", Upgrades.Count, LeftOut.Count);
        UpgradesAutomationName = Loc.Instance["Apps_UpgradesTitle"] + ", " + UpgradesSummary;
    }

    /// <summary>A winget pin on the program: no "upgrade --all" of this account installs it any more, here or in a terminal.</summary>
    [RelayCommand]
    private async Task LeaveOutAsync(UpgradeRow? row)
    {
        if (row is null || !await SetPinAsync("add", row.Upgrade.Id, row.Name)) return;
        _leftOut = [.. _leftOut, new WingetSearchResult(row.Name, row.Upgrade.Id, row.Upgrade.Version)];
        _upgrades = _upgrades?.Where(u => !string.Equals(u.Id, row.Upgrade.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        UpdateUpgradesText();
        Owner.ShowResult(Loc.Instance.Format("Apps_LeftOutDone", row.Name), Wpf.Ui.Controls.InfoBarSeverity.Success);
    }

    [RelayCommand]
    private async Task TakeBackAsync(LeftOutRow? row)
    {
        if (row is null || !await SetPinAsync("remove", row.Id, row.Name)) return;
        _leftOut = [.. _leftOut.Where(p => !string.Equals(p.Id, row.Id, StringComparison.OrdinalIgnoreCase))];
        ShowUpgradeRows();
        Owner.ShowResult(Loc.Instance.Format("Apps_TakenBack", row.Name), Wpf.Ui.Controls.InfoBarSeverity.Success);
    }

    private async Task<bool> SetPinAsync(string verb, string id, string name)
    {
        if (_winget is not { } winget || RefusedAsBusy()) return false;
        var done = false;
        await RunWorkAsync($"winget pin {verb} {id}", async () =>
        {
            var code = await services.Context.Processes.RunAsync(winget, Winget.PinArguments(verb, id), ToolTimeouts.PackageList, CancellationToken.None, null);
            done = code == 0;
            if (!done) Owner.ShowResult(Loc.Instance.Format("Apps_PinFailed", name, $"0x{code:X8}"), Wpf.Ui.Controls.InfoBarSeverity.Warning);
        });
        return done;
    }
}
