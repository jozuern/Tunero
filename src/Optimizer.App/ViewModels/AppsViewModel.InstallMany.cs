using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

public sealed partial class AppsViewModel
{
    // ---------------- several apps in one run ----------------

    /// <summary>The ticked apps by id: the rows are built again after a language switch and a read, the ticks stay.</summary>
    private readonly HashSet<string> _ticked = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(InstallSelectedText), nameof(CheckAppearance))]
    private int _selectedCount;

    public bool HasSelection => SelectedCount > 0;

    public string InstallSelectedText => Loc.Instance.Format("Apps_InstallSelected", SelectedCount);

    /// <summary>The page has one main action: Check for updates, or Install selected while apps are ticked.</summary>
    public Wpf.Ui.Controls.ControlAppearance CheckAppearance => HasSelection ? Wpf.Ui.Controls.ControlAppearance.Secondary : Wpf.Ui.Controls.ControlAppearance.Primary;

    private void OnTicked(AppRow row)
    {
        if (row.IsSelected) _ticked.Add(row.App.Id);
        else _ticked.Remove(row.App.Id);
        SelectedCount = Apps.Count(r => r.IsSelected);
    }

    private AppRow NewRow(AppEntry app, string lang, bool installed) =>
        new(app, lang, installed) { SelectionChanged = OnTicked, IsSelected = !installed && _ticked.Contains(app.Id) };

    /// <summary>Ticks the apps that are not installed yet, for a run the user then starts (what a first sign-in could not install).</summary>
    internal void Tick(IEnumerable<string> ids)
    {
        _ticked.UnionWith(ids);
        foreach (var row in Apps.Where(r => r.CanSelect && _ticked.Contains(r.App.Id))) row.IsSelected = true;
    }

    [RelayCommand]
    private void ClearSelection()
    {
        _ticked.Clear();
        foreach (var row in Apps) row.IsSelected = false;
    }

    /// <summary>
    /// The ticked apps after one question that names them, one after the other with the banner counting them. Stop ends the
    /// run after the app that installs. Every row says what became of it; those that did not work out stay ticked.
    /// </summary>
    [RelayCommand]
    private async Task InstallSelectedAsync()
    {
        var chosen = Apps.Where(r => r.IsSelected && r.CanSelect).Select(r => new ImportApp(r.App, true)).ToList();
        if (chosen.Count == 0 || RefusedAsBusy()) return;
        if (_winget is null)
        {
            Owner.ShowResult(Loc.Instance["Apps_NoWinget"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            return;
        }
        if (!dialogs.Ask(Loc.Instance["Apps_InstallManyTitle"], ConfirmText(chosen), Loc.Instance.Format("Apps_InstallSelected", chosen.Count), focusPrimary: true)) return;
        if (await InstallManyAsync(chosen) is { } result) Owner.ShowResult(result.Text, result.Severity);
    }

    /// <summary>The question before several installs: every app by name, and whose account the per-user ones go to.</summary>
    internal static string ConfirmText(IReadOnlyList<ImportApp> apps)
    {
        var text = Durations.WithSentence(Loc.Instance.Format("Apps_InstallManyText", string.Join(", ", InOrder(apps).Select(a => a.App.Name))));
        var forUser = apps.Where(a => a.App.Scope == AppScope.User).Select(a => a.App.Name).ToList();
        return forUser.Count == 0 ? text : text + "\n\n" + Loc.Instance.Format("Apps_InstallManyUser", string.Join(", ", forUser));
    }

    /// <summary>For the whole PC first, in this copy; then the ones for the signed-in user.</summary>
    private static List<ImportApp> InOrder(IReadOnlyList<ImportApp> apps) => [.. apps.OrderBy(a => a.App.Scope == AppScope.User)];

    /// <summary>
    /// Installs the apps in one run, confirmed by the caller, and returns the line that names what became of each. Null when
    /// it did not run (another change was running, which the bar says). Also for an import, before this page was opened.
    /// </summary>
    internal async Task<ResultMessage?> InstallManyAsync(IReadOnlyList<ImportApp> apps)
    {
        if (await TrustedWingetAsync() is not { } winget) return new ResultMessage(Loc.Instance["Apps_NoWinget"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
        var ordered = InOrder(apps);
        var installer = new AppInstaller(services, winget, _wingetForUser, InstallAsUser);
        var output = new LiveOutput(text => Output = text, OutputMax).Progress;
        AppRow? Row(AppEntry app) => Apps.FirstOrDefault(r => string.Equals(r.App.Id, app.Id, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<AppInstallResult> results = [];
        using var stop = new CancellationTokenSource();
        var ran = await RunWorkAsync("install several apps", Loc.Instance["Work_InstallApps"], async work =>
        {
            results = await installer.InstallAllAsync(ordered, output, (done, app) =>
            {
                work.Step(done, ordered.Count, app.Name);
                if (Row(app) is not { } row) return;
                row.IsInstalling = true;
                row.StateText = Loc.Instance["Apps_Installing"];
            }, result =>
            {
                if (result.State == AppInstallState.Installed) _installedHere.Add(result.App.Id);
                if (Row(result.App) is not { } row) return;
                row.IsInstalling = false;
                if (result.State == AppInstallState.Installed) ShowInstalled(row);
                else row.StateText = result.Text;
            }, stop.Token);
        }, stop, slow: true);
        if (!ran) return null;
        if (results.Any(r => r.State == AppInstallState.Installed)) ReadProgramsAfterInstall();
        return AppInstaller.Summary(results);
    }

    private bool _lookedForWinget;

    /// <summary>winget from the protected package folder, also before the page was opened; null when this PC has none.</summary>
    internal async Task<string?> TrustedWingetAsync()
    {
        if (_winget is null && !_lookedForWinget) await FindWingetAsync();
        return _winget;
    }

    /// <summary>The two copies of winget, for a run before the page was opened; its load looks for them again.</summary>
    private async Task FindWingetAsync()
    {
        _lookedForWinget = true;
        (_winget, _wingetForUser) = await Task.Run(() => (Winget.FindTrusted(), Winget.FindForUser(services.ProfilePath)));
    }
}
