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

public sealed partial class AppRow(AppEntry app, string lang, bool installed) : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;

    public AppEntry App { get; } = app;
    public string Name => App.Name;
    public string Text { get; } = app.Text(lang);
    public bool PerUser => App.Scope == AppScope.User;

    /// <summary>Category heading above the first app of each category the search and the category filter leave in view.</summary>
    [ObservableProperty] private string? _groupHeader;

    [ObservableProperty] private bool _installed = installed;

    /// <summary>"Install Discord": what a screen reader says for the button (each row has one).</summary>
    public string InstallLabel => Loc.Instance.Format("Apps_InstallName", Name);

    public string UpdateLabel => Loc.Instance.Format("Apps_UpdateName", Name);

    /// <summary>
    /// Installed for the whole PC (per-user apps update in their own installer) and "Check for updates" found a newer
    /// version in winget. Before a check nothing is known, so the row shows no Update button.
    /// </summary>
    public bool CanUpdate => Installed && !PerUser && AvailableVersion is not null;

    private bool _updatesChecked;

    /// <summary>The newer version winget offers, after "Check for updates".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpdate))]
    private string? _availableVersion;

    /// <summary>What the update check found for this app: a newer version ("23.01 to 26.04"), or none.</summary>
    public void ShowUpdate(WingetUpgrade? upgrade)
    {
        if (!Installed || PerUser) return;
        _updatesChecked = true;
        AvailableVersion = upgrade?.Available;
        StateText = upgrade is null ? Loc.Instance["Apps_UpToDate"] : Loc.Instance.Format("Apps_UpdateAvailable", upgrade.Version, upgrade.Available);
        OnPropertyChanged(nameof(CanUpdate));
    }

    /// <summary>Back to the state before a check (after Update all): the row says "Installed" until the next check.</summary>
    public void ForgetUpdateCheck()
    {
        if (!_updatesChecked) return;
        _updatesChecked = false;
        AvailableVersion = null;
        StateText = Installed ? Loc.Instance["Apps_Installed"] : "";
        OnPropertyChanged(nameof(CanUpdate));
    }

    partial void OnInstalledChanged(bool value) => OnPropertyChanged(nameof(CanUpdate));
    [ObservableProperty] private bool _isInstalling;
    [ObservableProperty] private string _stateText = installed ? Loc.Instance["Apps_Installed"] : "";
}

/// <summary>A package from a winget search: not on the reviewed list, installed only after its own confirmation.</summary>
public sealed partial class WingetResultRow(WingetSearchResult package) : ObservableObject
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public WingetSearchResult Package { get; } = package;
    public string Name => Package.Name;
    public string Meta { get; } = Loc.Instance.Format("Apps_SearchMeta", package.Id, package.Version);
    public string InstallLabel => Loc.Instance.Format("Apps_InstallName", Name);

    [ObservableProperty] private bool _isInstalling;
    [ObservableProperty] private string _stateText = "";
}

/// <summary>A package manager or developer tool on the Package managers card.</summary>
public sealed partial class ManagerRow(PackageManagerInfo info) : ObservableObject
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public PackageManagerInfo Info { get; } = info;
    public string Name => Info.Name;
    /// <summary>The tool's own version; for pip the version of the Python it belongs to, labelled as such.</summary>
    public string VersionText { get; } = info.Version is not { } v ? ""
        : info.Kind == ManagerKind.Pip ? Loc.Instance.Format("Apps_PythonVersion", v)
        : Loc.Instance.Format("Apps_ManagerVersion", v);

    /// <summary>The check mark: Update all runs it (the Store only opens its page, which says so in words).</summary>
    public bool Included => Info.InUpdateAll && Info.Run != ManagerRun.StorePage;

    public string StatusText { get; } = info.Run == ManagerRun.StorePage ? Loc.Instance["Apps_ManagerOpensPage"]
        : info.InUpdateAll ? Loc.Instance["Apps_ManagerIncluded"] : Loc.Instance["Apps_ManagerExcluded"];

    /// <summary>What Update all does with it, or for a developer tool what its command does.</summary>
    public string Meta { get; } = (info.Kind, info.Run) switch
    {
        (ManagerKind.Winget, ManagerRun.Elevated) when info.UserPath is null => Loc.Instance["Apps_HowWingetMachine"],
        (ManagerKind.Winget, ManagerRun.Elevated) => Loc.Instance["Apps_HowWinget"],
        (ManagerKind.Winget, _) => Loc.Instance["Apps_HowWingetUser"],
        (ManagerKind.Chocolatey, ManagerRun.Elevated) => Loc.Instance["Apps_HowChoco"],
        (ManagerKind.Chocolatey, _) when info.TooOld => Loc.Instance["Apps_HowChocoTooOld"],
        (ManagerKind.Chocolatey, _) => Loc.Instance["Apps_HowChocoUntrusted"],
        (ManagerKind.Scoop, _) => Loc.Instance["Apps_HowScoop"],
        (ManagerKind.Store, _) => Loc.Instance["Apps_HowStore"],
        (ManagerKind.Npm, _) => Loc.Instance["Apps_DevNpm"],
        (ManagerKind.Pip, _) when info.CommandPrompt => Loc.Instance["Apps_DevPip"] + " " + Loc.Instance["Apps_DevInCommandPrompt"],
        (ManagerKind.Pip, _) => Loc.Instance["Apps_DevPip"],
        (ManagerKind.DotnetTools, _) => Loc.Instance["Apps_DevDotnet"],
        _ => info.Commands is [PackageManagers.CargoUpdateAll] ? Loc.Instance["Apps_DevCargoUpdate"] : Loc.Instance["Apps_DevCargo"],
    };

    /// <summary>The developer tool's commands, one per line, as they are copied.</summary>
    public string CommandText { get; } = string.Join(Environment.NewLine, info.Commands);

    public string CopyLabel => Loc.Instance.Format("Apps_CopyCommandName", Name);

    [ObservableProperty] private string _copyState = "";
}

/// <summary>
/// A package from Chocolatey's update list. A language switch relabels the row instead of replacing it: an update that
/// runs keeps its row, so its Update button stays off until it ends.
/// </summary>
public sealed partial class ChocolateyUpdateRow(ChocolateyOutdated package) : ObservableObject
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public ChocolateyOutdated Package { get; } = package;
    public string Name => Package.Id;
    public string Meta => Loc.Instance.Format("Apps_ChocoMeta", Package.Current, Package.Available);
    public string UpdateLabel => Loc.Instance.Format("Apps_UpdateName", Name);

    [ObservableProperty] private bool _isUpdating;
    [ObservableProperty] private bool _updated;
    [ObservableProperty] private string _stateText = "";

    /// <summary>The state line as a function, so a language switch can say it again in the new language.</summary>
    private Func<string>? _state;

    public void ShowState(Func<string>? state)
    {
        _state = state;
        StateText = state?.Invoke() ?? "";
    }

    public void Relabel()
    {
        OnPropertyChanged(nameof(Meta));
        OnPropertyChanged(nameof(UpdateLabel));
        if (_state is not null) StateText = _state();
    }
}

public sealed record DriverItem(string Device, string ClassText, string Provider, string Version, string DateText, string AgeText, bool Old)
{
    // What screen readers announce for this item in a list or combo box: the age is part of what the row says.
    public override string ToString() => AgeText.Length == 0 ? Device : $"{Device}, {AgeText}";

    /// <summary>Class, provider and version, then the date; a driver without one of them shows no empty part.</summary>
    public string MetaText => string.Join(", ", new[] { ClassText, $"{Provider} {Version}".Trim(), DateText }.Where(x => x.Length > 0));

    /// <summary>Heading above the first driver of an update source ("Update source: Intel"), with one link for the group.</summary>
    public string? GroupHeader { get; init; }

    public string? GroupUrl { get; init; }

    /// <summary>
    /// A graphics, network or audio driver more than two years old: worth a look for an update, which the age says in
    /// words (the caution color only repeats it). Whether a newer one exists is not known here.
    /// </summary>
    public static bool IsOld(int? ageDays, string driverClass) => ageDays > 2 * 365 && driverClass is "DISPLAY" or "NET" or "MEDIA";

    /// <summary>
    /// The date in the app language ("10.08.2018", for the caption) and a rounded age ("about 8 years old", on the right of
    /// the card; for an <paramref name="old"/> driver "about 8 years old, check for an update"). A placeholder date is not
    /// shown; the age place says that the package gives no real one.
    /// </summary>
    public static (string Date, string Age) Describe(DateTime? date, int? ageDays, bool old = false)
    {
        if (date is not { } d) return ("", "");
        if (ageDays is not { } a) return ("", Loc.Instance["Drv_NoRealDate"]);
        var shown = d.ToString("d", System.Globalization.CultureInfo.CurrentCulture);
        // A date after today (some inbox drivers carry one) has no meaningful age.
        if (a < 0) return (shown, "");
        var age = a < 60 ? Loc.Instance["Drv_AgeNew"]
            : a < 730 ? Loc.Instance.Format("Drv_AgeMonths", (int)Math.Round(a / 30.44))
            : Loc.Instance.Format(old ? "Drv_AgeOld" : "Drv_AgeYears", (int)Math.Round(a / 365.25));
        return (shown, age);
    }
}

/// <summary>A desktop program in the uninstall list.</summary>
public sealed partial class ProgramRow(DesktopProgram program) : ObservableObject
{
    public DesktopProgram Program { get; } = program;
    public string Name => Program.Name;

    /// <summary>Publisher, version, size and install date, in the format of the language of the moment (see <see cref="Relabel"/>).</summary>
    public string Meta => string.Join(", ", new[]
    {
        Program.Publisher, Program.Version,
        Program.SizeKb is { } kb ? CleanupViewModel.Size(kb * 1024) : null,
        Program.InstallDate?.ToString("d", System.Globalization.CultureInfo.CurrentCulture),
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>After a language switch: the row stays (an uninstall may write to it), its texts follow the new language.</summary>
    public void Relabel()
    {
        OnPropertyChanged(nameof(Meta));
        OnPropertyChanged(nameof(UninstallLabel));
        OnPropertyChanged(nameof(SelectLabel));
    }

    [ObservableProperty] private string? _stateText;
    [ObservableProperty] private bool _isRemoving;
    [ObservableProperty] private bool _isSelected;

    /// <summary>Tells the page that the number of selected programs changed.</summary>
    internal Action? SelectionChanged { get; init; }

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();

    /// <summary>"Uninstall Steam": what a screen reader says for the button (each row has one).</summary>
    public string UninstallLabel => Loc.Instance.Format("Programs_UninstallName", Name);

    public string SelectLabel => Loc.Instance.Format("Programs_SelectName", Name);
}

/// <summary>A folder or shortcut an uninstalled program left behind, offered for the Recycle Bin.</summary>
public sealed partial class LeftoverRow(Leftover leftover, string program) : ObservableObject
{
    public Leftover Leftover { get; } = leftover;
    public string ProgramName { get; } = program;
    public string Path => Leftover.Path;

    /// <summary>"Folder, 120 MB, left by App", in the language of the moment: a language switch builds new rows.</summary>
    public string Meta { get; } = leftover.LastChangeUtc is { } changed
        ? Loc.Instance.Format("Leftovers_OrphanMeta", CleanupViewModel.Size(leftover.Bytes), changed.ToLocalTime().ToString("d", System.Globalization.CultureInfo.CurrentCulture))
        : leftover.Kind == LeftoverKind.Folder
        ? Loc.Instance.Format("Leftovers_FolderMeta", CleanupViewModel.Size(leftover.Bytes), program)
        : Loc.Instance.Format("Leftovers_ShortcutMeta", program);

    [ObservableProperty] private bool _selected = true;
    [ObservableProperty] private string? _stateText;
}

public sealed partial class AppsViewModel(IPageHost owner, AppServices services, IDialogs dialogs, PackageUpdates? packageRuns = null) : PageViewModel(owner)
{
    // Remove apps lists the installed programs from here too.
    protected override IReadOnlyList<Page> ShownOn => [Page.Apps, Page.Debloat];

    /// <summary>
    /// The scan result gives the board maker for the driver update links, and the installed state of the catalog apps until
    /// this page has read the programs itself (<see cref="LoadProgramsAsync"/>).
    /// </summary>
    protected override bool UsesProfile => true;
    private List<ProgramRow> _allPrograms = [];
    private bool _restorePointReady;

    /// <summary>Starts a program's uninstaller (elevated: its exit code; as the user: null) and stops waiting for it at the token; tests give their own.</summary>
    internal Func<UninstallCommand, CancellationToken, Task<int?>> RunUninstaller { get; init; } = (command, ct) => ProgramUninstaller.RunAsync(command, services.Elevation, ct);

    /// <summary>Reads the drivers (a WMI query); tests give their own.</summary>
    internal Func<IReadOnlyList<DriverRow>> ReadDrivers { get; init; } = DriverInventory.Read;

    /// <summary>Looks for what removed programs left behind; null: <see cref="FindLeftoversAsync"/>. Tests give their own.</summary>
    internal Func<IReadOnlyList<DesktopProgram>, Task>? LeftoverSearch { get; init; }

    /// <summary>The goal of the usage profile ("gaming", "everyday", ...), which orders the app categories; null: the catalog's order.</summary>
    internal Func<string?> UsageGoal { get; init; } = () => null;

    public ObservableCollection<ProgramRow> ProgramRows { get; } = [];

    /// <summary>What uninstalled programs left behind, for the user to review (see <see cref="ProgramLeftovers"/>).</summary>
    public ObservableCollection<LeftoverRow> Leftovers { get; } = [];

    [ObservableProperty] private string _programSearch = "";
    [ObservableProperty] private string _programsText = "";
    [ObservableProperty] private bool _isUpdatingAll;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private bool _quietUninstall = true;
    [ObservableProperty] private bool _isQueueRunning;
    [ObservableProperty] private bool _isWaitingForUninstaller;
    [ObservableProperty] private string _queueText = "";
    [ObservableProperty] private bool _isRecycling;

    private CancellationTokenSource? _queueStop;
    private TaskCompletionSource? _skipWait;

    public bool HasSelection => SelectedCount > 0;

    /// <summary>Uninstall selected is there all the time (the list does not move at the first tick), on only with a tick and no queue running.</summary>
    public bool CanUninstallSelected => HasSelection && !IsQueueRunning;

    /// <summary>Programs were read but the search leaves none: the page says so.</summary>
    public bool ProgramsNoMatch => _allPrograms.Count > 0 && ProgramRows.Count == 0;

    /// <summary>Beside Uninstall selected: how to select several while nothing is ticked, then how many are.</summary>
    public string ProgramSelectionText => SelectedCount == 0 ? Loc.Instance["Programs_SelectHint"] : Loc.Instance.Format("Debloat_SelectedCount", SelectedCount);

    partial void OnSelectedCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanUninstallSelected));
        OnPropertyChanged(nameof(ProgramSelectionText));
    }

    partial void OnIsQueueRunningChanged(bool value) => OnPropertyChanged(nameof(CanUninstallSelected));

    private void UpdateSelection() => SelectedCount = _allPrograms.Count(r => r.IsSelected);

    partial void OnProgramSearchChanged(string value) => FilterPrograms();

    /// <summary>Installed programs by name (the default), size (largest first) or install date (newest first). Not saved.</summary>
    [ObservableProperty] private string _programSort = "name";

    partial void OnProgramSortChanged(string value) => FilterPrograms();

    public IReadOnlyList<FilterOption> ProgramSorts =>
    [
        new("name", Loc.Instance["Programs_SortName"]),
        new("size", Loc.Instance["Programs_SortSize"]),
        new("date", Loc.Instance["Programs_SortDate"]),
    ];

    private void FilterPrograms()
    {
        ProgramRows.Clear();
        var q = ProgramSearch.Trim();
        var shown = _allPrograms.Where(r => q.Length == 0 || r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                            || (r.Program.Publisher?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false));
        // Programs without a size or date go last; the list itself is by name, so ties stay in name order.
        shown = ProgramSort switch
        {
            "size" => shown.OrderByDescending(r => r.Program.SizeKb ?? -1),
            "date" => shown.OrderByDescending(r => r.Program.InstallDate ?? DateTime.MinValue),
            _ => shown,
        };
        foreach (var r in shown) ProgramRows.Add(r);
        // "73 programs." or, with a search, "Showing 5 of 73." as on Startup.
        ProgramsText = ProgramRows.Count != _allPrograms.Count ? Loc.Instance.Format("Programs_CountFiltered", ProgramRows.Count, _allPrograms.Count)
            : _allPrograms.Count == 1 ? Loc.Instance["Programs_CountOne"]
            : Loc.Instance.Format("Programs_Count", _allPrograms.Count);
        OnPropertyChanged(nameof(ProgramsNoMatch));
    }

    /// <summary>
    /// The installed programs as the app catalog matches them (system components included), from this page's own read.
    /// Null until the first read: the list then uses the last scan's.
    /// </summary>
    private IReadOnlyList<Optimizer.Core.Hardware.Probes.InstalledProgram>? _installed;

    [RelayCommand]
    private async Task LoadProgramsAsync()
    {
        // One read for both lists, through the page's registry: the uninstall list leaves out the system components, the
        // app catalog needs them (WebView2 registers that way).
        var all = await Task.Run(() => Programs.Read(services.Context.Registry, systemComponents: true));
        _installed = Optimizer.Core.Hardware.Probes.InstalledPrograms.From(all);
        var list = all.Where(p => !p.SystemComponent);
        // A program still listed keeps its row when nothing about it changed, or while its uninstall runs (the uninstall
        // writes its result to that row). Otherwise a new row keeps the selection and the state line.
        var old = _allPrograms.GroupBy(r => r.Program.RegistryKey, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        _allPrograms = list.Select(p =>
        {
            if (!old.TryGetValue(p.RegistryKey, out var o)) return new ProgramRow(p) { SelectionChanged = UpdateSelection };
            if (o.IsRemoving || o.Program == p) return o;
            return new ProgramRow(p) { IsSelected = o.IsSelected, StateText = o.StateText, SelectionChanged = UpdateSelection };
        }).ToList();
        UpdateSelection();
        UpdateProgramSearch();
        FilterPrograms();
        RefreshInstalled();
        LookForLeftoversOfGone(all);
    }

    /// <summary>The global search finds the programs with the meta line in the language of the moment.</summary>
    private void UpdateProgramSearch() =>
        services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.InstalledProgram, _allPrograms.Select(r => ("Debloat", r.Program.RegistryKey, r.Name, r.Meta)));

    /// <summary>
    /// Programs whose uninstaller was started but which were still listed when it ended: one started as the signed-in
    /// user, or one that starts a copy of itself and ends at once. A later read that no longer finds them looks for what
    /// they left behind, as the queue does for the programs it saw go.
    /// </summary>
    private readonly Dictionary<string, DesktopProgram> _awaitingRemoval = new(StringComparer.OrdinalIgnoreCase);

    private void LookForLeftoversOfGone(IReadOnlyList<DesktopProgram> all)
    {
        if (_awaitingRemoval.Count == 0) return;
        var listed = all.Select(p => p.RegistryKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = _awaitingRemoval.Values.Where(p => !listed.Contains(p.RegistryKey)).ToList();
        if (gone.Count == 0) return;
        foreach (var p in gone) _awaitingRemoval.Remove(p.RegistryKey);
        if (gone.Count == 1) ProgramsText = Loc.Instance.Format("Programs_RemovedName", gone[0].Name);
        // Not awaited: the folders can take up to a minute to settle, and this read also runs inside the page load.
        SearchLeftoversAsync(gone).Forget("leftovers after uninstall");
    }

    private Task SearchLeftoversAsync(IReadOnlyList<DesktopProgram> removed) => (LeftoverSearch ?? FindLeftoversAsync)(removed);

    /// <summary>
    /// After a read of the programs: rows of the app list whose installed state changed (installed here, removed in
    /// Installed programs, or outside Tunero) follow it. Only those rows change; the rest keep their state lines, and a
    /// row whose install or update runs is left to that run.
    /// </summary>
    private void RefreshInstalled()
    {
        if (_installed is not { } programs) return;
        foreach (var row in Apps)
        {
            if (row.IsInstalling) continue;
            var now = row.App.IsInstalled(programs);
            if (now == row.Installed) continue;
            row.Installed = now;
            row.StateText = now ? Loc.Instance["Apps_Installed"] : "";
            if (now && _upgrades is { } upgrades) row.ShowUpdate(upgrades.FirstOrDefault(u => string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)));
        }
    }

    /// <summary>Runs the program's own uninstaller (see <see cref="Programs.Command"/> for when it runs elevated).</summary>
    [RelayCommand]
    private async Task UninstallProgramAsync(ProgramRow? row)
    {
        if (row is null || row.IsRemoving) return;
        if (Programs.Command(row.Program, user: services.UserPaths) is not { } command)
        {
            row.StateText = Loc.Instance["Programs_NoUninstaller"];
            return;
        }
        if (RefusedAsBusy()) return;
        var text = Loc.Instance.Format("Programs_ConfirmText", row.Name) + RestorePointNote() + (command.Mode == UninstallMode.AsUser ? "\n\n" + Loc.Instance["Programs_AsUser"] : "");
        if (!dialogs.Ask(Loc.Instance["Programs_ConfirmTitle"], text, Loc.Instance["Programs_Uninstall"])) return;
        row.IsRemoving = true;
        row.StateText = Loc.Instance["Programs_Running"];
        string? state = null;
        try
        {
            await RunWorkAsync($"uninstall {row.Name}", async () =>
            {
                if (!await EnsureRestorePointAsync())
                {
                    state = "";
                    return;
                }
                var msi = await MsiFoldersAsync([row.Program]);
                var code = await RunUninstaller(command, CancellationToken.None);
                if (code is null)
                {
                    state = Loc.Instance["Programs_StartedAsUser"];
                    // Refresh after the user finished it finds it gone and looks for its leftovers.
                    _awaitingRemoval[row.Program.RegistryKey] = WithMsiFolder(row.Program, msi);
                    return;
                }
                await LoadProgramsAsync();
                // The list was read again: the row of the program (if it is still listed) may be a new object.
                var still = _allPrograms.FirstOrDefault(r => r.Program.RegistryKey == row.Program.RegistryKey);
                if (still is not null)
                {
                    // Many uninstallers start a copy of themselves and end at once (exit code 0): it may still be running.
                    still.StateText = code == 0 ? Loc.Instance["Programs_MaybeStillRunning"] : Loc.Instance.Format("Programs_StillThere", code);
                    if (code == 0) _awaitingRemoval[row.Program.RegistryKey] = WithMsiFolder(row.Program, msi);
                }
                else
                {
                    ProgramsText = Loc.Instance.Format("Programs_RemovedName", row.Name);
                    await SearchLeftoversAsync([WithMsiFolder(row.Program, msi)]);
                }
            });
        }
        finally
        {
            row.IsRemoving = false;
            if (state is not null) row.StateText = state;
            else if (row.StateText == Loc.Instance["Programs_Running"]) row.StateText = "";
        }
    }

    /// <summary>Before the first uninstall of the session, the question says that a restore point comes first.</summary>
    private string RestorePointNote() => _restorePointReady ? "" : " " + Loc.Instance["Programs_ConfirmRestorePoint"];

    /// <summary>
    /// A restore point before the first uninstall of the session. When none can be made (System Protection off, or
    /// Windows' limit of one per day), the user decides whether to go on.
    /// </summary>
    private async Task<bool> EnsureRestorePointAsync()
    {
        if (_restorePointReady) return true;
        var made = await Task.Run(() => services.RestorePoints.IsEnabled()) == true
                   && await services.RestorePoints.CreateAsync(Loc.Instance["Programs_RestorePointName"]);
        if (!made && !dialogs.Ask(Loc.Instance["Programs_NoRestorePointTitle"], Loc.Instance["Programs_NoRestorePointText"], Loc.Instance["Programs_Uninstall"]))
            return false;
        _restorePointReady = true;
        return true;
    }

    /// <summary>
    /// Uninstalls the selected programs one after the other (Bulk Crap Uninstaller's queue): quietly where the program
    /// has a quiet command and the switch is on, else with the uninstaller's window. The next one starts when the
    /// program has left the uninstall list, when the user selects Continue, or after 30 minutes; Stop starts no more.
    /// </summary>
    [RelayCommand]
    private async Task UninstallSelectedAsync()
    {
        if (IsQueueRunning) return;
        var quietOn = QuietUninstall;
        var user = services.UserPaths;
        var plan = _allPrograms.Where(r => r.IsSelected && !r.IsRemoving).Select(r =>
        {
            var quiet = quietOn ? Programs.QuietCommand(r.Program, user: user) : null;
            return (Row: r, Command: quiet ?? Programs.Command(r.Program, user: user), Quiet: quiet is not null);
        }).ToList();
        foreach (var p in plan.Where(p => p.Command is null)) p.Row.StateText = Loc.Instance["Programs_NoUninstaller"];
        var queue = plan.Where(p => p.Command is not null).ToList();
        if (queue.Count == 0 || RefusedAsBusy()) return;
        var text = Loc.Instance.Format("Programs_BulkConfirmText", queue.Count) + RestorePointNote();
        if (queue.Where(p => p.Quiet).Select(p => p.Row.Name).ToList() is { Count: > 0 } quietNames)
            text += "\n\n" + Loc.Instance.Format("Programs_BulkQuiet", string.Join(", ", quietNames));
        if (queue.Where(p => !p.Quiet).Select(p => p.Row.Name).ToList() is { Count: > 0 } windowNames)
            text += "\n\n" + Loc.Instance.Format("Programs_BulkWindow", string.Join(", ", windowNames));
        if (!dialogs.Ask(Loc.Instance["Programs_BulkConfirmTitle"], text, Loc.Instance["Programs_Uninstall"])) return;

        IsQueueRunning = true;
        using var stop = new CancellationTokenSource();
        _queueStop = stop;
        // Stop here or in the banner: no wait for the running uninstaller either.
        using var stopWaiting = stop.Token.Register(() => _skipWait?.TrySetResult());
        var removed = new List<DesktopProgram>();
        var started = 0;
        try
        {
            await RunWorkAsync("uninstall selected programs", Loc.Instance["Work_Uninstall"], async work =>
            {
                if (!await EnsureRestorePointAsync()) return;
                var msi = await MsiFoldersAsync(queue.Select(q => q.Row.Program));
                foreach (var (row, command, _) in queue)
                {
                    if (stop.IsCancellationRequested) break;
                    work.Step(started, queue.Count, row.Name);
                    started++;
                    QueueText = Loc.Instance.Format("Programs_QueueProgress", started, queue.Count, row.Name);
                    row.IsRemoving = true;
                    row.StateText = Loc.Instance["Programs_Running"];
                    try
                    {
                        // Stop ends the wait for a running uninstaller too (one that hangs without a window kept the queue,
                        // the change gate and the window's Close); the uninstaller itself goes on.
                        var code = await RunUninstaller(command!, stop.Token);
                        // Started as the user, or ended at once after starting a copy of itself: wait for the entry to go.
                        if (code is null || Programs.Succeeded(code.Value)) await WaitUntilGoneAsync(row.Program, stop.Token);
                        if (!await Task.Run(() => Programs.StillListed(services.Context.Registry, row.Program)))
                        {
                            removed.Add(WithMsiFolder(row.Program, msi));
                            row.StateText = Loc.Instance.Format("Programs_RemovedName", row.Name);
                        }
                        else if (code is { } c && !Programs.Succeeded(c))
                        {
                            row.StateText = Loc.Instance.Format("Programs_StillThere", c);
                        }
                        else
                        {
                            row.StateText = Loc.Instance["Programs_MaybeStillRunning"];
                            _awaitingRemoval[row.Program.RegistryKey] = WithMsiFolder(row.Program, msi);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        row.StateText = Loc.Instance["Programs_MaybeStillRunning"];
                        _awaitingRemoval[row.Program.RegistryKey] = WithMsiFolder(row.Program, msi);
                        break;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        row.StateText = Loc.Instance.Format("Result_Error", ex.Message);
                    }
                    finally
                    {
                        row.IsRemoving = false;
                    }
                }
            }, stop);
        }
        finally
        {
            _queueStop = null;
            IsQueueRunning = false;
            IsWaitingForUninstaller = false;
            QueueText = "";
        }
        if (started == 0) return;
        await LoadProgramsAsync();
        Owner.ShowResult(Loc.Instance.Format("Programs_BulkDone", removed.Count, queue.Count),
            removed.Count == queue.Count ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
        if (removed.Count > 0) await SearchLeftoversAsync(removed);
    }

    private async Task WaitUntilGoneAsync(DesktopProgram program, CancellationToken stop)
    {
        var skip = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _skipWait = skip;
        IsWaitingForUninstaller = true;
        try
        {
            var until = DateTime.UtcNow.AddMinutes(30);
            while (DateTime.UtcNow < until && !stop.IsCancellationRequested && !skip.Task.IsCompleted
                   && await Task.Run(() => Programs.StillListed(services.Context.Registry, program)))
                await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(2), stop), skip.Task);
        }
        finally
        {
            _skipWait = null;
            IsWaitingForUninstaller = false;
        }
    }

    /// <summary>Starts the next uninstaller without waiting for the current one to leave the list.</summary>
    [RelayCommand]
    private void ContinueQueue() => _skipWait?.TrySetResult();

    /// <summary>Starts no further uninstaller; the one running goes on in its own window.</summary>
    [RelayCommand]
    private void StopQueue()
    {
        _queueStop?.Cancel();
        _skipWait?.TrySetResult();
    }

    /// <summary>Install folders of the Windows Installer programs without an install location, read before their uninstall removes the records.</summary>
    private Task<IReadOnlyDictionary<string, string>> MsiFoldersAsync(IEnumerable<DesktopProgram> programs)
    {
        var codes = programs.Where(p => p.ProductCode is not null && string.IsNullOrWhiteSpace(p.InstallLocation)).Select(p => p.ProductCode!).ToList();
        return Task.Run(() => ProgramLeftovers.MsiFolders(services.Context.Registry, codes));
    }

    private static DesktopProgram WithMsiFolder(DesktopProgram p, IReadOnlyDictionary<string, string> msi) =>
        p.ProductCode is { } code && string.IsNullOrWhiteSpace(p.InstallLocation) && msi.TryGetValue(code, out var folder) ? p with { InstallLocation = folder } : p;

    private async Task FindLeftoversAsync(IReadOnlyList<DesktopProgram> removed)
    {
        var roots = LeftoverRoots.ForPc(services.ProfilePath);
        var user = services.UserPaths;
        var found = await Task.Run(async () =>
        {
            // Some uninstallers remove their entry first and delete the files afterwards: wait until the folders stop
            // changing (at most a minute), so nothing is offered while it is still being deleted.
            var folders = removed.SelectMany(p => ProgramLeftovers.Folders(p, user: user)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var last = ProgramLeftovers.Footprint(folders);
            for (var i = 0; i < 30; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                var now = ProgramLeftovers.Footprint(folders);
                if (now == last) break;
                last = now;
            }
            return ProgramLeftovers.FindAll(removed, roots, InUseEvidence().Paths, user);
        });
        foreach (var (program, l) in found)
            if (!Leftovers.Any(x => string.Equals(x.Path, l.Path, StringComparison.OrdinalIgnoreCase))) Leftovers.Add(new LeftoverRow(l, program.Name));
    }

    /// <summary>
    /// Everything that still points into program folders, as the unused-folder search reads it: the files of Windows
    /// Installer products still installed (which often record no install location), App Paths, COM servers, every
    /// autostart location of the Startup page (services, drivers, tasks), running programs and taskbar pins.
    /// </summary>
    private OrphanEvidence InUseEvidence()
    {
        var inUse = new List<string>();
        inUse.AddRange(ProgramOrphans.PinnedTargets(services.ProfilePath));
        foreach (var e in new StartupScanner(services.Context.Registry, services.Context.Tasks, services.ProfilePath).ScanAll(includeServicesAndDrivers: true, includeWmi: false))
            if (e.ImagePath is { Length: > 0 } image) inUse.Add(image);
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.MainModule?.FileName is { } file) inUse.Add(file);
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // a protected or ended process
                }
            }
        }
        return ProgramOrphans.ReadEvidence(services.Context.Registry, inUse, services.UserPaths);
    }

    /// <summary>
    /// Moves the ticked leftovers to the Recycle Bin, where they can be restored, after a confirmation. Each folder is
    /// checked again first: the list can be minutes old, and a program installed since (the same one again) may use it.
    /// </summary>
    [RelayCommand]
    private async Task RecycleLeftoversAsync()
    {
        var picked = Leftovers.Where(r => r.Selected).ToList();
        if (picked.Count == 0 || IsRecycling) return;
        if (!dialogs.Ask(Loc.Instance["Leftovers_ConfirmTitle"], Loc.Instance.Format("Leftovers_ConfirmText", picked.Count), Loc.Instance["Leftovers_Recycle"])) return;
        IsRecycling = true;
        try
        {
            var roots = LeftoverRoots.ForPc(services.ProfilePath);
            var (inUse, failed) = await Task.Run(() =>
            {
                var used = InUseEvidence().Paths;
                var nowUsed = picked.Where(r => r.Leftover.Kind == LeftoverKind.Folder && Path.Exists(r.Path) && !ProgramLeftovers.MayOffer(r.Path, roots, used)).ToList();
                // Gone already (the uninstaller finished after the check): nothing left to move.
                var notMoved = picked.Except(nowUsed).Where(r => Path.Exists(r.Path) && !StorageAnalyzer.RecycleLeftover(r.Path)).ToList();
                return (nowUsed, notMoved);
            });
            foreach (var r in picked.Except(inUse).Except(failed)) Leftovers.Remove(r);
            foreach (var r in failed) r.StateText = Loc.Instance["Leftovers_Failed"];
            foreach (var r in inUse)
            {
                r.Selected = false;
                r.StateText = Loc.Instance["Leftovers_NowInUse"];
            }
            var moved = picked.Count - failed.Count - inUse.Count;
            Owner.ShowResult(Loc.Instance.Format("Leftovers_Recycled", moved),
                failed.Count + inUse.Count == 0 ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
        }
        finally
        {
            IsRecycling = false;
        }
    }

    [RelayCommand]
    private void DismissLeftovers() => Leftovers.Clear();

    [ObservableProperty] private bool _isFindingOrphans;

    /// <summary>
    /// Program Files folders that no installed program, service, autostart entry, COM server, running program or shortcut
    /// uses (<see cref="ProgramOrphans"/>). They join the Left behind list unticked: the user decides each one.
    /// </summary>
    [RelayCommand]
    private async Task FindOrphansAsync()
    {
        if (IsFindingOrphans) return;
        IsFindingOrphans = true;
        try
        {
            var roots = LeftoverRoots.ForPc(services.ProfilePath);
            var found = await Task.Run(() =>
            {
                var evidence = InUseEvidence();
                return ProgramOrphans.Find([Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)],
                    roots, evidence, DateTime.UtcNow);
            });
            foreach (var l in found)
                if (!Leftovers.Any(x => string.Equals(x.Path, l.Path, StringComparison.OrdinalIgnoreCase))) Leftovers.Add(new LeftoverRow(l, "") { Selected = false });
            Owner.ShowResult(found.Count == 0 ? Loc.Instance["Orphans_None"] : Loc.Instance.Format("Orphans_Found", found.Count),
                found.Count == 0 ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Informational);
        }
        finally
        {
            IsFindingOrphans = false;
        }
    }

    /// <summary>
    /// Developer aid for screenshots (--preview-uninstall): ticks the first two programs and shows a waiting queue and
    /// sample leftovers. Nothing is started, read from disk or moved.
    /// </summary>
    public void PreviewUninstall()
    {
        foreach (var r in _allPrograms.Take(2)) r.IsSelected = true;
        var name = _allPrograms.FirstOrDefault()?.Name ?? "Contoso";
        IsQueueRunning = true;
        IsWaitingForUninstaller = true;
        QueueText = Loc.Instance.Format("Programs_QueueProgress", 1, 2, name);
        var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Contoso Tool");
        Leftovers.Add(new LeftoverRow(new Leftover(LeftoverKind.Folder, folder, 48_234_496), "Contoso Tool"));
        Leftovers.Add(new LeftoverRow(new Leftover(LeftoverKind.Shortcut,
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Contoso Tool.lnk"), 0), "Contoso Tool"));
    }

    /// <summary>The packages winget can update, from the last "Check for updates" (null: not checked in this session).</summary>
    private IReadOnlyList<WingetUpgrade>? _upgrades;

    [ObservableProperty] private bool _isCheckingUpdates;

    /// <summary>"Updates available: 2", "All installed apps of the list are up to date", or why the check failed.</summary>
    [ObservableProperty] private string? _updatesText;

    /// <summary>
    /// Asks winget which installed packages have a newer version in its repository (it reads its catalog from Microsoft;
    /// started by the user, nothing is installed) and marks the list's apps: Update stays only where there is one.
    /// </summary>
    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        if (_winget is not { } winget || IsCheckingUpdates) return;
        IsCheckingUpdates = true;
        UpdatesText = Loc.Instance["Apps_CheckingUpdates"];
        try
        {
            _upgrades = await Task.Run(() => Winget.ListUpgradesAsync(services.Context.Processes, winget, CancellationToken.None));
            ShowUpgrades();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"update check failed: {ex.Message}");
            UpdatesText = Loc.Instance.Format("Apps_CheckUpdatesFailed", ex.Message);
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    private void ShowUpgrades()
    {
        if (_upgrades is not { } upgrades) return;
        foreach (var row in Apps)
            row.ShowUpdate(upgrades.FirstOrDefault(u => string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)));
        UpdateUpgradesText();
    }

    /// <summary>The count line from what is still to update (also after one app was updated from its row).</summary>
    private void UpdateUpgradesText()
    {
        if (_upgrades is not { } upgrades) return;
        var listed = Apps.Count(r => r.AvailableVersion is not null);
        // Update all also updates what winget installed outside this list: the count names both.
        UpdatesText = upgrades.Count == 0 ? Loc.Instance["Apps_NoUpdates"]
            : Loc.Instance.Format("Apps_UpdatesFound", upgrades.Count, listed);
    }

    /// <summary>
    /// Every package manager Update all may run, one after the other (<see cref="PackageUpdates"/>): winget, Chocolatey from
    /// its checked folder, Scoop as the signed-in user, then the Store's updates page. One question names them all.
    /// </summary>
    [RelayCommand]
    private async Task UpdateAllAsync()
    {
        var plan = PackageManagers.UpdateAllPlan(_managers);
        if (plan.Count == 0)
        {
            // No card to show it in: the result line says it.
            Owner.ShowResult(Loc.Instance["Apps_NoWinget"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            return;
        }
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance["Apps_UpdateAllTitle"], PackageUpdates.ConfirmText(plan), Loc.Instance["Apps_UpdateAll"])) return;
        // The screenshot demo's managers are not this PC's: nothing runs.
        if (_managerDemo) return;
        IsUpdatingAll = true;
        // The output and each manager's result line go to the Package managers card: unfolded, so a failure is seen.
        ManagersExpanded = true;
        WorkProgress.Scope? banner = null;
        var output = new LiveOutput(text => ManagerOutput = text, OutputMax, l =>
        {
            // "(2/5) Found ..." as winget starts each package; without it the bar keeps moving.
            if (ToolProgress.WingetPackage(l) is var (done, total)) banner?.Step(done, total, l[(l.IndexOf(')') + 1)..].Trim());
        });
        var ran = false;
        try
        {
            // No Stop: ending a package manager in the middle of an installer can leave a program half updated.
            ran = await RunWorkAsync("update all apps", Loc.Instance["Work_UpdateApps"], async work =>
            {
                banner = work;
                output.AddRange(await PackageRuns.RunAllAsync(plan, output.Progress));
            }, slow: true);
        }
        finally
        {
            IsUpdatingAll = false;
            // What the last check found is out of date now: the rows show their buttons again until the next check. A run
            // that was refused (another change was running) changed nothing, so the check stays.
            if (ran && _upgrades is not null)
            {
                _upgrades = null;
                UpdatesText = null;
                foreach (var row in Apps) row.ForgetUpdateCheck();
            }
        }
        // The new versions in Installed programs and the search.
        if (ran) ReadProgramsAfterInstall();
    }

    /// <summary>The lines an output box of this page keeps (install, update, Update all, Chocolatey); older ones go.</summary>
    private const int OutputMax = 40;

    // ---------------- package managers ----------------

    private IReadOnlyList<PackageManagerInfo> _managers = [];
    private bool _managerDemo;
    private PackageUpdates? _packageRuns = packageRuns;

    private PackageUpdates PackageRuns => _packageRuns ??= new PackageUpdates(new Launch { Processes = services.Context.Processes }, services.Elevation);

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
    /// <paramref name="expand"/> the card starts open.
    /// </summary>
    public void UseManagerDemo(bool expand = false)
    {
        _managerDemo = true;
        ManagersExpanded = expand;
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

    // Elevated installs only use winget from the protected package folder; per-user installs run as the user and may use the alias.
    private string? _winget;
    private string? _wingetForUser;

    /// <summary>Every app of the reviewed list, in the catalog's order.</summary>
    public ObservableCollection<AppRow> Apps { get; } = [];

    /// <summary>The apps the search and the category filter leave, categories in the order of the usage profile.</summary>
    public ObservableCollection<AppRow> ShownApps { get; } = [];

    public ObservableCollection<DriverItem> Drivers { get; } = [];

    [ObservableProperty] private string _output = "";
    [ObservableProperty] private bool _wingetMissing;

    private IReadOnlyList<DriverRow>? _drivers;

    /// <summary>Why the drivers could not be read (the rest of the page loaded), or null.</summary>
    private string? _driversFailure;

    /// <summary>The verdict above the driver list: none of the drivers that matter is old, or which ones are.</summary>
    [ObservableProperty] private string? _driversSummary;

    /// <summary>The driver read failed: said in the drivers section only, Remove apps and the app list work as usual.</summary>
    [ObservableProperty] private string? _driversError;

    protected override async Task LoadAsync()
    {
        (_winget, _wingetForUser, _managers) = await Task.Run(() =>
        {
            var trusted = Winget.FindTrusted();
            var forUser = Winget.FindForUser(services.ProfilePath);
            // Detection checks files only; nothing it finds is started here.
            var managers = _managerDemo ? PackageManagers.Demo()
                : PackageManagers.Detect(ManagerSystem.ForThisPc(services.Context.Registry, services.ProfilePath, trusted, forUser));
            return (trusted, forUser, managers);
        });
        WingetMissing = _winget is null && _wingetForUser is null;
        ShowManagers();
        ShowApps();
        await LoadProgramsAsync();
        await LoadDriversAsync();
    }

    /// <summary>Reads the drivers and builds their rows, the verdict above them or the reason they could not be read.</summary>
    internal async Task LoadDriversAsync()
    {
        (_drivers, _driversFailure) = await ReadDriversAsync();
        ShowDrivers(_drivers);
    }

    /// <summary>
    /// The drivers, or none and why: a broken or slow WMI fails only this part. The programs this view model also lists on
    /// Remove apps stay, and a language switch does not read everything again for a list that failed.
    /// </summary>
    private async Task<(IReadOnlyList<DriverRow> Drivers, string? Failure)> ReadDriversAsync()
    {
        try
        {
            return (await Task.Run(ReadDrivers), null);
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException
                                       or TimeoutException)
        {
            Optimizer.Core.Logging.Log.Warn("apps", $"drivers not read: {ex.Message}");
            return ([], ex.Message);
        }
    }

    // A language switch builds the rows from the programs and drivers already read.
    protected override Task RelabelAsync()
    {
        if (_drivers is null) return LoadAsync();
        ShowManagers();
        ShowApps();
        OnPropertyChanged(nameof(ProgramSorts));
        OnPropertyChanged(nameof(ProgramSort));
        OnPropertyChanged(nameof(AppCategories));
        OnPropertyChanged(nameof(AppCategory));
        // The rows stay (an uninstall may write to one); sizes and dates follow the new language, in the search too.
        foreach (var row in _allPrograms) row.Relabel();
        UpdateProgramSearch();
        FilterPrograms();
        ShowDrivers(_drivers);
        for (var i = 0; i < Leftovers.Count; i++)
            Leftovers[i] = new LeftoverRow(Leftovers[i].Leftover, Leftovers[i].ProgramName) { Selected = Leftovers[i].Selected };
        OnPropertyChanged(nameof(ProgramSelectionText));
        // A result being installed, or showing how its install went, keeps its row: the install writes to it.
        for (var i = 0; i < SearchResults.Count; i++)
            if (SearchResults[i] is { IsInstalling: false, StateText.Length: 0 } idle) SearchResults[i] = new WingetResultRow(idle.Package);
        if (!IsSearching && SearchResults.Count > 0) SearchNote = Loc.Instance.Format("Apps_SearchCount", SearchResults.Count);
        return Task.CompletedTask;
    }

    /// <summary>The rows of the reviewed list (internal for tests, which read no programs: the scan result's list is empty there).</summary>
    internal void ShowApps()
    {
        var lang = Lang;
        var programs = _installed ?? Owner.Profile?.Extras?.Programs ?? [];
        // A row whose install or update runs stays the same object: that run writes its progress and result to it.
        var running = new Dictionary<string, AppRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in Apps)
            if (r.IsInstalling) running[r.App.Id] = r;
        Apps.Clear();
        foreach (var a in CatalogData.Current.Apps.Apps)
            Apps.Add(running.TryGetValue(a.Id, out var busy) ? busy : new AppRow(a, lang, a.IsInstalled(programs)));
        ShowUpgrades();
        FilterApps();
    }

    // ---------------- finding an app in the reviewed list ----------------

    /// <summary>The one search field of the tab: it filters the reviewed list as the user types, and Search winget looks it up in all of winget.</summary>
    [ObservableProperty] private string _wingetQuery = "";

    partial void OnWingetQueryChanged(string value) => FilterApps();

    /// <summary>The category the list shows; "" for all of them.</summary>
    [ObservableProperty] private string _appCategory = "";

    partial void OnAppCategoryChanged(string value) => FilterApps();

    /// <summary>"All categories", then the categories in the order the list shows them.</summary>
    public IReadOnlyList<FilterOption> AppCategories =>
        [new("", Loc.Instance["Apps_AllCategories"]), .. CategoryOrder().Select(c => new FilterOption(c, Labels.Current.Get(Lang, $"appCategory.{c}")))];

    /// <summary>The search or the category leaves no app of the list: the page says so and points to Search winget.</summary>
    public bool AppsNoMatch => Apps.Count > 0 && ShownApps.Count == 0;

    /// <summary>
    /// Game launchers and streaming come first for a gaming profile, as in the catalog. Any other profile sees browsers,
    /// communication, media and tools first, and the gaming categories last.
    /// </summary>
    private IReadOnlyList<string> CategoryOrder()
    {
        var catalog = CatalogData.Current.Apps.Apps.Select(a => a.Category).Distinct().ToList();
        if (UsageGoal() is null or "gaming") return catalog;
        string[] first = ["browsers", "communication", "media", "tools"];
        string[] last = ["launchers", "streaming"];
        return first.Where(catalog.Contains).Concat(catalog.Where(c => !first.Contains(c) && !last.Contains(c))).Concat(last.Where(catalog.Contains)).ToList();
    }

    /// <summary>The goal the shown order was built for: a profile switch orders the list again (<see cref="FollowUsage"/>).</summary>
    private string? _shownForGoal;

    /// <summary>After the window rebuilt its rows (a scan, a switch, another profile): the category order follows a new profile.</summary>
    public void FollowUsage()
    {
        if (Apps.Count == 0 || UsageGoal() == _shownForGoal) return;
        FilterApps();
        OnPropertyChanged(nameof(AppCategories));
        OnPropertyChanged(nameof(AppCategory));
    }

    private void FilterApps()
    {
        _shownForGoal = UsageGoal();
        var q = (WingetQuery ?? "").Trim();
        var category = AppCategory ?? "";
        var rank = CategoryOrder().Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i, StringComparer.Ordinal);
        // OrderBy is stable: within a category the catalog's order stays.
        var shown = Apps.Where(r => (category.Length == 0 || r.App.Category == category)
                                    && (q.Length == 0 || r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.App.Id.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(r => rank.GetValueOrDefault(r.App.Category, int.MaxValue)).ToList();
        string? last = null;
        foreach (var r in shown)
        {
            r.GroupHeader = r.App.Category == last ? null : Labels.Current.Get(Lang, $"appCategory.{r.App.Category}");
            last = r.App.Category;
        }
        // Moved, not rebuilt: the list filters as the user types, and a row that stays keeps its card.
        var keep = shown.ToHashSet();
        for (var i = ShownApps.Count - 1; i >= 0; i--)
            if (!keep.Contains(ShownApps[i])) ShownApps.RemoveAt(i);
        for (var i = 0; i < shown.Count; i++)
        {
            if (i < ShownApps.Count && ReferenceEquals(ShownApps[i], shown[i])) continue;
            var at = ShownApps.IndexOf(shown[i]);
            if (at >= 0) ShownApps.Move(at, i);
            else ShownApps.Insert(i, shown[i]);
        }
        OnPropertyChanged(nameof(AppsNoMatch));
    }

    private void ShowDrivers(IReadOnlyList<DriverRow> drivers)
    {
        var vendor = CatalogData.Current.Bios.NormalizeVendor(Owner.Profile?.Firmware?.BoardManufacturer);
        var board = BiosAgeCheck.SupportUrl(vendor);
        DriversError = _driversFailure is { } failure ? Loc.Instance.Format("Drv_ReadFailed", failure) : null;
        Drivers.Clear();
        var today = DateTime.Today;
        // One link per update source instead of one per driver: most chipset rows lead to the same Intel page. Sources
        // keep the order of their first driver; drivers without a known source come last.
        var groups = drivers.GroupBy(d => DriverInventory.UpdateUrl(d, board) ?? "").OrderBy(g => g.Key.Length == 0);
        foreach (var g in groups)
        {
            var first = true;
            foreach (var d in g)
            {
                var url = g.Key.Length == 0 ? null : g.Key;
                var days = d.AgeDays(today);
                var old = DriverItem.IsOld(days, d.Class);
                var (date, age) = DriverItem.Describe(d.Date, days, old);
                Drivers.Add(new DriverItem(d.Device, Loc.Instance[$"DrvClass_{d.Class}"] is var c && c != $"DrvClass_{d.Class}" ? c : d.Class,
                    d.Provider ?? "", d.Version ?? "", date, age, old)
                {
                    GroupHeader = first ? GroupTitle(url) : null,
                    GroupUrl = first ? url : null,
                });
                first = false;
            }
        }
        DriversSummary = Summary(Drivers, _driversFailure is null);
    }

    /// <summary>
    /// One verdict for the tab (the rule that marks a row old): no graphics, network or audio driver is older than two
    /// years, or which ones are. Nothing when the drivers could not be read.
    /// </summary>
    internal static string? Summary(IReadOnlyCollection<DriverItem> drivers, bool read)
    {
        if (!read) return null;
        var old = drivers.Where(d => d.Old).Select(d => d.Device).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return old.Count == 0 ? Loc.Instance["Drv_SummaryOk"] : Loc.Instance.Format("Drv_SummaryOld", string.Join(", ", old));
    }

    /// <summary>Who the update link leads to, for the group heading.</summary>
    private static string GroupTitle(string? url) =>
        url is null ? Loc.Instance["Drv_GroupOther"]
        : url.Contains("nvidia.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "NVIDIA")
        : url.Contains("amd.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "AMD")
        : url.Contains("intel.", StringComparison.OrdinalIgnoreCase) ? Loc.Instance.Format("Drv_GroupFrom", "Intel")
        : Loc.Instance["Drv_GroupBoard"];

    [RelayCommand]
    private async Task InstallAsync(AppRow? row)
    {
        if (row is null) return;
        if (row.PerUser)
        {
            if (_wingetForUser is null) return;
            var path = Winget.InstallForUser(_wingetForUser, row.App, services.Elevation);
            row.StateText = path == DeElevatedLauncher.Path.Failed ? Loc.Instance.Format("Result_Error", "winget") : Loc.Instance["Apps_StartedForUser"];
            return;
        }
        if (_winget is null)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        row.IsInstalling = true;
        row.StateText = Loc.Instance["Apps_Installing"];
        var progress = new LiveOutput(text => Output = text, OutputMax).Progress;
        try
        {
            var winget = _winget;
            if (!await RunWorkAsync($"install {row.App.Id}", async () =>
                {
                    var code = await Winget.InstallAsync(services.Context.Processes, winget, row.App, progress, CancellationToken.None);
                    row.Installed = Winget.IsSuccess(code);
                    row.StateText = row.Installed ? Loc.Instance["Apps_Installed"] : Loc.Instance.Format("Apps_Failed", $"0x{code:X8}");
                }))
                row.StateText = "";
        }
        finally
        {
            row.IsInstalling = false;
        }
        if (row.Installed) ReadProgramsAfterInstall();
    }

    /// <summary>winget upgrade for one app: the newest version from the winget source, or "already up to date".</summary>
    [RelayCommand]
    private async Task UpdateAppAsync(AppRow? row)
    {
        if (row is null || !row.CanUpdate) return;
        if (_winget is null)
        {
            row.StateText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        row.IsInstalling = true;
        var before = row.StateText;
        var changed = false;
        row.StateText = Loc.Instance["Apps_Updating"];
        var progress = new LiveOutput(text => Output = text, OutputMax).Progress;
        try
        {
            var winget = _winget;
            if (!await RunWorkAsync($"update {row.App.Id}", async () =>
                {
                    var code = await Winget.UpgradeAsync(services.Context.Processes, winget, row.App, progress, CancellationToken.None);
                    row.StateText = code == Winget.UpdateNotApplicable ? Loc.Instance["Apps_UpToDate"]
                        : Winget.IsSuccess(code) ? Loc.Instance["Apps_Updated"]
                        : Loc.Instance.Format("Apps_UpdateFailed", $"0x{code:X8}");
                    // Updated (or nothing to update): the button goes; the line keeps what happened.
                    if (code == Winget.UpdateNotApplicable || Winget.IsSuccess(code))
                    {
                        _upgrades = _upgrades?.Where(u => !string.Equals(u.Id, row.App.Id, StringComparison.OrdinalIgnoreCase)).ToList();
                        var text = row.StateText;
                        row.ShowUpdate(null);
                        row.StateText = text;
                        // The count line no longer counts this app (the other rows keep their lines).
                        UpdateUpgradesText();
                        changed = Winget.IsSuccess(code);
                    }
                }))
                // Refused (another change was running) or failed before winget answered: the line shows what it showed.
                row.StateText = before;
        }
        finally
        {
            row.IsInstalling = false;
        }
        if (changed) ReadProgramsAfterInstall();
    }

    /// <summary>
    /// After an install or update: Installed programs, the installed state of the list and the global search show it at
    /// once, not only after Refresh. Not awaited and outside the page load, so a failed read is logged here. Only when the
    /// page has read the programs before; its load reads them anyway.
    /// </summary>
    private void ReadProgramsAfterInstall()
    {
        if (_installed is not null) LoadProgramsAsync().Forget("programs after install");
    }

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

    [RelayCommand]
    private void OpenDriverPage(string? url)
    {
        if (url is not null) Owner.OpenLink(url);
    }
}
