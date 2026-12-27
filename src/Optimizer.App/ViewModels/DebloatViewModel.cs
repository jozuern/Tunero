using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

// ---------------- Debloat ----------------

public sealed partial class DebloatItem(Optimizer.Core.Debloat.DebloatItem item, string lang, bool elevated) : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;

    public Optimizer.Core.Debloat.DebloatItem Item { get; } = item;
    public string Name { get; } = item.Entry.Label(lang);
    public string PackageName => Item.Installed.Name;

    /// <summary>"Camera (Microsoft.WindowsCamera)", for the confirmations.</summary>
    public string NameWithPackage => $"{Name} ({PackageName})";

    /// <summary>"Remove Camera": what a screen reader says for the button (each row has one).</summary>
    public string RemoveLabel => Optimizer.App.Services.Loc.Instance.Format("Debloat_RemoveName", Name);
    public string Text { get; } = item.Entry.Text(lang);
    public string Version => Item.Installed.Version;

    /// <summary>
    /// Whether the app can come back, on the row before it is ticked: it was said only in the confirmation. Most apps of
    /// other publishers and of PC makers have no Store entry the catalog confirms.
    /// </summary>
    public string ReinstallText { get; } = Loc.Instance[item.Entry.CanReinstall ? "Debloat_RowReinstall" : "Debloat_RowNoReinstall"];

    /// <summary>A row whose app may not come back: its line in the caution color.</summary>
    public bool MayNotReturn => !Item.Entry.CanReinstall;

    /// <summary>The group of the reviewed list ("Xbox components"): the page lists the apps under a header per group.</summary>
    public string Group { get; } = Labels.Current.Get(lang, $"debloatGroup.{item.Entry.Group}");

    // Removing for all users needs administrator rights: the page says that once above the list, so the row only
    // shows reasons that belong to this app.
    public string? BlockText { get; } = item.BlockKey is { } k ? Labels.Current.Get(lang, k) : null;
    public bool CanRemove => BlockText is null && elevated;

    /// <summary>Ticked for "Remove selected"; only an app that can be removed can be ticked.</summary>
    [ObservableProperty] private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();

    /// <summary>Tells the page that the number of ticked apps changed.</summary>
    internal Action? SelectionChanged { get; set; }

    public string SelectLabel => Optimizer.App.Services.Loc.Instance.Format("Programs_SelectName", Name);
}

/// <summary>
/// Removing several reviewed apps, the same for Remove selected and for the apps an imported file lists: what the
/// confirmation says about them, and the removal one after the other.
/// </summary>
internal static class AppRemoval
{
    /// <summary>"Camera (Microsoft.WindowsCamera)", one in a line, so twenty of them can be read: with the package names, as Settings promises for every confirmation.</summary>
    public static string Names(IEnumerable<Optimizer.Core.Debloat.DebloatItem> apps, string lang) =>
        string.Join("\n", apps.Select(a => $"{a.Entry.Label(lang)} ({a.Installed.Name})"));

    /// <summary>The question with the apps that may not come back named under it, when there are any.</summary>
    public static string WithoutStore(string question, IEnumerable<Optimizer.Core.Debloat.DebloatItem> apps, string lang) =>
        apps.Where(a => !a.Entry.CanReinstall).Select(a => a.Entry.Label(lang)).ToList() is { Count: > 0 } noStore
            ? question + "\n\n" + Loc.Instance.Format("Debloat_ConfirmSelectedNoStore", string.Join("\n", noStore))
            : question;

    /// <summary>Removes the app, records it in the history when it went, and returns the error otherwise.</summary>
    public static Task<string?> RemoveAsync(Optimizer.Core.Debloat.DebloatService service, HistoryRecorder history, Optimizer.Core.Debloat.InstalledAppx app,
        Optimizer.Core.Debloat.AppxEntry? entry = null) => Task.Run(() =>
    {
        var error = service.Remove(app, entry);
        if (error is null) history.AppRemoved(app.Name);
        return error;
    });

    /// <summary>Removes the apps and returns those that failed, each logged with its reason; one failure does not stop the others.</summary>
    public static async Task<IReadOnlyList<(string Name, string Error)>> RunAsync(Optimizer.Core.Debloat.DebloatService service,
        IReadOnlyList<Optimizer.Core.Debloat.DebloatItem> apps, string lang, HistoryRecorder history, WorkProgress.Scope? scope = null)
    {
        var failed = new List<(string Name, string Error)>();
        for (var i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            scope?.Step(i, apps.Count, app.Entry.Label(lang));
            if (await RemoveAsync(service, history, app.Installed, app.Entry) is not { } error) continue;
            failed.Add((app.Entry.Label(lang), error));
            Log.Warn("debloat", $"{app.Entry.Name} not removed: {error}");
        }
        return failed;
    }
}

/// <summary>An installed package the reviewed list does not cover: its package name is all the app knows about it.</summary>
public sealed record UnreviewedRow(Optimizer.Core.Debloat.InstalledAppx App, bool CanRemove)
{
    public string Name => App.Name;
    public string Meta => Loc.Instance.Format("Debloat_UnreviewedMeta", App.Version);

    /// <summary>"Remove Xbox": what a screen reader says for the row's button.</summary>
    public string RemoveLabel => Loc.Instance.Format("Debloat_RemoveName", Name);

    // What screen readers announce for this item in a list.
    public override string ToString() => Name;
}

public sealed record RemovedRow(string Name, string When, string? StoreLink)
{
    /// <summary>"Reinstall Xbox": what a screen reader says for the row's button.</summary>
    public string ReinstallLabel => Loc.Instance.Format("Debloat_ReinstallName", Name);

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;
}

public sealed partial class DebloatViewModel(IPageHost owner, AppServices services, IDialogs dialogs) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Debloat];

    /// <summary>OneDrive is an installed program, and the scan counts Xbox (its Gaming Services app) as a launcher.</summary>
    protected override Optimizer.Core.Hardware.StaleParts WorkMakesStale => Optimizer.Core.Hardware.StaleParts.Current | Optimizer.Core.Hardware.StaleParts.Programs;

    /// <summary>Offers and guards depend on the scan result (games, platform).</summary>
    protected override bool UsesProfile => true;
    private Optimizer.Core.Debloat.DebloatService Service => new(services.Context.Processes, AppServices.DataFolder);

    /// <summary>OneDrive's state (its files under Program Files and the profile, the account folders); tests give their own.</summary>
    internal Func<Optimizer.Core.Debloat.OneDriveState> ReadOneDrive { get; init; } = () => Optimizer.Core.Debloat.OneDrive.Read(services.Context.Registry, services.ProfilePath);

    /// <summary>Edge's state (its uninstall entry and Windows' region policy file in System32); tests give their own.</summary>
    internal Func<Optimizer.Core.Debloat.EdgeState> ReadEdge { get; init; } = () => Optimizer.Core.Debloat.Edge.Read(services.Context.Registry);

    public ObservableCollection<DebloatItem> Items { get; } = [];
    public ObservableCollection<RemovedRow> Removed { get; } = [];

    /// <summary>Apps the reviewed list does not cover (DebloatService.Unreviewed), shown only when the switch is on.</summary>
    public ObservableCollection<UnreviewedRow> Unreviewed { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnreviewedEmpty))]
    private bool _showUnreviewed;

    partial void OnShowUnreviewedChanged(bool value)
    {
        if (_data is not null) ShowUnreviewedRows(_data);
    }

    /// <summary>The switch is on and nothing beyond the reviewed list can be removed.</summary>
    public bool UnreviewedEmpty => ShowUnreviewed && !IsLoading && Unreviewed.Count == 0;

    [ObservableProperty] private string _oneDriveText = "";
    [ObservableProperty] private string? _oneDriveBlock;
    [ObservableProperty] private string? _cameBackText;
    [ObservableProperty] private bool _canUninstallOneDrive;
    [ObservableProperty] private bool _oneDriveInstalled;

    /// <summary>Why Windows does not let the user remove Edge here (not installed, region), or null.</summary>
    [ObservableProperty] private string? _edgeBlock;
    [ObservableProperty] private bool _canRemoveEdge;
    [ObservableProperty] private bool _edgeInstalled;
    [ObservableProperty] private string? _edgeMissing;

    public bool ItemsEmpty => !IsLoading && Items.Count == 0;

    /// <summary>Apps ticked for "Remove selected", as on Installed programs.</summary>
    [ObservableProperty] private int _selectedCount;

    public bool HasSelection => SelectedCount > 0;

    /// <summary>The bar above the list: how many apps are ticked; nothing while none is (the disabled button says enough).</summary>
    public string? SelectionText => SelectedCount == 0 ? null : Loc.Instance.Format("Debloat_SelectedCount", SelectedCount);

    partial void OnSelectedCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
    }

    private void UpdateSelection() => SelectedCount = Items.Count(i => i.IsSelected);

    protected override void LoadingChanged()
    {
        OnPropertyChanged(nameof(ItemsEmpty));
        OnPropertyChanged(nameof(UnreviewedEmpty));
        OnPropertyChanged(nameof(RemovedEmpty));
    }

    /// <summary>"No apps removed yet", only once the list was read: while it loads the section would say something untrue.</summary>
    public bool RemovedEmpty => !IsLoading && Removed.Count == 0;

    private sealed record DebloatData(
        IReadOnlyList<Optimizer.Core.Debloat.DebloatItem> Offered,
        IReadOnlyList<Optimizer.Core.Debloat.RemovedApp> Removed,
        Optimizer.Core.Debloat.OneDriveState OneDrive,
        Optimizer.Core.Debloat.EdgeState Edge,
        IReadOnlyList<Optimizer.Core.Debloat.RemovedApp> CameBack,
        IReadOnlyList<Optimizer.Core.Debloat.InstalledAppx> Unreviewed);

    private DebloatData? _data;

    /// <summary>The apps were read once: what stands below the list shows from then on, also while they are read again.</summary>
    public bool HasData => _data is not null;

    protected override async Task LoadAsync()
    {
        var profile = Owner.Profile;
        var elevated = services.Elevation.IsElevated;
        _data = await Task.Run(() =>
        {
            var service = Service;
            var installed = service.ListInstalled(allUsers: elevated);
            var offer = profile is null ? [] : Optimizer.Core.Debloat.DebloatService.Offer(Optimizer.Core.Catalog.CatalogData.Current.Appx, installed, profile, Optimizer.Core.Catalog.CatalogData.Current);
            var state = ReadOneDrive();
            var removedList = service.Removed();
            var edge = ReadEdge();
            return new DebloatData(offer, removedList, state, edge, Optimizer.Core.Debloat.DebloatService.CameBack(removedList, installed),
                Optimizer.Core.Debloat.DebloatService.Unreviewed(Optimizer.Core.Catalog.CatalogData.Current.Appx, installed));
        });
        Show(_data);
    }

    // A language switch builds the rows from the app list already read (listing the apps starts PowerShell).
    protected override Task RelabelAsync()
    {
        if (_data is null) return LoadAsync();
        Show(_data);
        return Task.CompletedTask;
    }

    private void Show(DebloatData data)
    {
        var lang = Lang;
        var elevated = services.Elevation.IsElevated;
        var (offered, removed, oneDrive, edge, cameBack, _) = data;
        // The ticks survive a reload and a language switch for the apps that are still listed.
        var ticked = Items.Where(i => i.IsSelected).Select(i => i.PackageName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Items.Clear();
        foreach (var i in offered.OrderBy(i => i.Entry.Group).ThenBy(i => i.Entry.Label(lang)))
        {
            var item = new DebloatItem(i, lang, elevated);
            item.IsSelected = item.CanRemove && ticked.Contains(item.PackageName);
            item.SelectionChanged = UpdateSelection;
            Items.Add(item);
        }
        UpdateSelection();
        // A language switch with the count unchanged: the bar's text in the new language.
        OnPropertyChanged(nameof(SelectionText));
        _cameBack = cameBack.Select(r => r.Name).ToList();
        CameBackText = cameBack.Count == 0 ? null : Loc.Instance.Format("Debloat_CameBack", string.Join(", ", cameBack.Select(r => r.Name)));
        Removed.Clear();
        // The app name from the catalog (the record keeps the package name); the package name for apps no longer listed.
        var apps = Optimizer.Core.Catalog.CatalogData.Current.Appx.Apps;
        foreach (var r in removed.OrderByDescending(r => r.RemovedAt))
            Removed.Add(new RemovedRow(apps.FirstOrDefault(a => a.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase))?.Label(lang) ?? r.Name,
                DateText.DateAndClock(r.RemovedAt.LocalDateTime), r.StoreLink));
        // "Not installed" is already the description; repeating it as a warning adds nothing.
        OneDriveBlock = oneDrive.Installed && oneDrive.BlockKey is { } b ? Labels.Current.Get(lang, b) : null;
        CanUninstallOneDrive = oneDrive.BlockKey is null;
        OneDriveInstalled = oneDrive.Installed;
        OneDriveText = oneDrive.Installed
            ? Loc.Instance.Format("Debloat_OneDriveInstalled", oneDrive.UserFolder ?? Loc.Instance["Debloat_OneDriveNotSignedIn"])
            : Loc.Instance["Debloat_NotInstalled"];
        // As for OneDrive: "not installed" is plain text, only a reason Windows gives is a warning.
        EdgeBlock = edge.Installed && edge.BlockKey is { } eb ? Labels.Current.Get(lang, eb) : null;
        EdgeMissing = edge.Installed ? null : Loc.Instance["Debloat_NotInstalled"];
        CanRemoveEdge = edge.WindowsAllows;
        EdgeInstalled = edge.Installed;
        OnPropertyChanged(nameof(ItemsEmpty));
        OnPropertyChanged(nameof(RemovedEmpty));
        OnPropertyChanged(nameof(HasData));
        ShowUnreviewedRows(data);
    }

    private void ShowUnreviewedRows(DebloatData data)
    {
        Unreviewed.Clear();
        if (ShowUnreviewed)
            foreach (var app in data.Unreviewed) Unreviewed.Add(new UnreviewedRow(app, services.Elevation.IsElevated));
        OnPropertyChanged(nameof(UnreviewedEmpty));
        // The search finds what the page lists: the reviewed apps, and the unreviewed ones while the switch shows them.
        services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.DebloatApp,
            Items.Select(i => ("Debloat", i.PackageName, i.Name, i.Text)).Concat(Unreviewed.Select(u => ("Debloat", u.Name, u.Name, u.Meta))));
    }

    /// <summary>An app nobody reviewed: its own warning in the confirmation, removed like a reviewed one (all users, no Store link).</summary>
    [RelayCommand]
    private async Task RemoveUnreviewedAsync(UnreviewedRow? row)
    {
        if (row is null || !row.CanRemove || RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance.Format("Debloat_ConfirmTitle", row.Name), Loc.Instance.Format("Debloat_UnreviewedConfirm", row.Name), Loc.Instance["Debloat_Remove"])) return;
        await RunWorkAsync($"remove unreviewed {row.Name}", async () =>
        {
            var error = await AppRemoval.RemoveAsync(Service, services.History, row.App);
            Owner.ShowResult(error is null ? Loc.Instance.Format("Debloat_Removed", row.Name) : Loc.Instance.Format("Result_Error", error),
                error is null ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Error);
        });
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task RemoveAsync(DebloatItem? item)
    {
        if (item is null || !item.CanRemove || RefusedAsBusy()) return;
        var confirm = item.Item.Entry.CanReinstall ? "Debloat_ConfirmText" : "Debloat_ConfirmTextNoStore";
        // The package name whatever the technical details switch says, as Settings promises for every confirmation.
        if (!dialogs.Ask(Loc.Instance.Format("Debloat_ConfirmTitle", item.Name), Loc.Instance.Format(confirm, $"{item.NameWithPackage}\n{item.Text}"),
                Loc.Instance["Debloat_Remove"])) return;
        await RunWorkAsync($"remove {item.Item.Entry.Name}", async () =>
        {
            var error = await AppRemoval.RemoveAsync(Service, services.History, item.Item.Installed, item.Item.Entry);
            Owner.ShowResult(error is null ? Loc.Instance.Format("Debloat_Removed", item.Name) : Loc.Instance.Format("Result_Error", error),
                error is null ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Error);
        });
        await ReloadAsync();
    }

    /// <summary>
    /// Removes the ticked apps one after the other after one confirmation that names each of them (and the ones the Store
    /// no longer offers). An app that fails does not stop the others; the result names it, the log has the reason.
    /// </summary>
    [RelayCommand]
    private async Task RemoveSelectedAsync()
    {
        var picked = Items.Where(i => i.IsSelected && i.CanRemove).ToList();
        if (picked.Count == 0 || RefusedAsBusy()) return;
        var apps = picked.Select(i => i.Item).ToList();
        var text = AppRemoval.WithoutStore(Loc.Instance.Format("Debloat_ConfirmSelected", AppRemoval.Names(apps, Lang)), apps, Lang);
        if (!dialogs.Ask(Loc.Instance["Debloat_ConfirmSelectedTitle"], text, Loc.Instance["Debloat_Remove"])) return;
        IReadOnlyList<(string Name, string Error)> failed = [];
        var ran = await RunWorkAsync("remove selected apps", Loc.Instance["Debloat_Removing"],
            async scope => failed = await AppRemoval.RunAsync(Service, apps, Lang, services.History, scope));
        var removed = apps.Count - failed.Count;
        if (ran)
            Owner.ShowResult(failed.Count == 0 ? Loc.Instance.Format("Debloat_RemovedCount", removed) : Loc.Instance.Format("Debloat_RemovedSome", removed, string.Join(", ", failed.Select(f => f.Name))),
                failed.Count == 0 ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
        await ReloadAsync();
    }

    private IReadOnlyList<string> _cameBack = [];

    /// <summary>The removed apps that are installed again; empty until the page was read.</summary>
    public IReadOnlyList<string> CameBack => _cameBack;

    /// <summary>The user installed the apps again on purpose (for example with the Store link): stop the notice for them.</summary>
    [RelayCommand]
    private async Task DismissCameBackAsync()
    {
        var names = _cameBack;
        await Task.Run(() => Service.Forget(names));
        CameBackText = null;
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task UninstallOneDriveAsync()
    {
        if (RefusedAsBusy()) return;
        var state = await Task.Run(ReadOneDrive);
        if (state.BlockKey is { } block)
        {
            Owner.ShowResult(Labels.Current.Get(Lang, block));
            return;
        }
        if (!dialogs.Ask(Loc.Instance["Debloat_OneDriveTitle"], Loc.Instance["Debloat_OneDriveConfirm"], Loc.Instance["Debloat_Remove"])) return;
        // Through the change gate like every other change: not while a tweak, a scan or an update runs.
        await RunWorkAsync("OneDrive uninstall", () =>
        {
            try
            {
                var path = Optimizer.Core.Debloat.OneDrive.Uninstall(state, services.Elevation);
                Owner.ShowResult(path == Optimizer.Core.Platform.DeElevatedLauncher.Path.Failed ? Loc.Instance.Format("Result_Error", "OneDriveSetup") : Loc.Instance["Debloat_OneDriveStarted"]);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // OneDriveSetup.exe could not be started (removed or blocked meanwhile).
                Owner.ShowResult(Loc.Instance.Format("Result_Error", $"OneDriveSetup: {ex.Message}"), Wpf.Ui.Controls.InfoBarSeverity.Error);
            }
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Opens Installed apps in Settings: Edge's uninstaller refuses to run for Tunero (Optimizer.Core.Debloat.Edge), so
    /// Windows removes it there. Read again first: the page may have been open for a while.
    /// </summary>
    [RelayCommand]
    private async Task RemoveEdgeAsync()
    {
        var state = await Task.Run(ReadEdge);
        if (state.BlockKey is { } block)
        {
            Owner.ShowResult(Labels.Current.Get(Lang, block));
            await ReloadAsync();
            return;
        }
        try
        {
            var path = Optimizer.Core.Platform.DeElevatedLauncher.Open(Optimizer.Core.Debloat.Edge.InstalledAppsPage, null, services.Elevation);
            Owner.ShowResult(path == Optimizer.Core.Platform.DeElevatedLauncher.Path.Failed
                ? Loc.Instance.Format("Result_Error", Optimizer.Core.Debloat.Edge.InstalledAppsPage)
                : Loc.Instance["Debloat_EdgeOpened"]);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Owner.ShowResult(Loc.Instance.Format("Result_Error", $"{Optimizer.Core.Debloat.Edge.InstalledAppsPage}: {ex.Message}"), Wpf.Ui.Controls.InfoBarSeverity.Error);
        }
    }

    [RelayCommand]
    private void OpenStore(string link) => Owner.OpenLink(link);
}
