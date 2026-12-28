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

/// <summary>
/// Remove apps, Installed programs: the desktop programs of this PC, their own uninstallers (one, or a queue of the
/// selected ones), what they left behind and Program Files folders nothing uses. Install &amp; update takes the
/// installed state of its app list from here (<see cref="Installed"/>), so one read of the programs serves both pages.
/// </summary>
public sealed partial class ProgramsViewModel(IPageHost owner, AppServices services, IDialogs dialogs) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Debloat];

    /// <summary>An uninstall removes a program, and often a game or a launcher the checks name.</summary>
    protected override Optimizer.Core.Hardware.StaleParts WorkMakesStale => Optimizer.Core.Hardware.StaleParts.Current | Optimizer.Core.Hardware.StaleParts.Programs;

    /// <summary>An entry taken out of the list here (or put back on Changes) changes what the list shows.</summary>
    protected override bool AffectedBy(TweakDefinition? change) => change is null || change.Docs == BrokenUninstall.DocId;

    private List<ProgramRow> _allPrograms = [];
    private bool _restorePointReady;

    /// <summary>Starts a program's uninstaller (elevated: its exit code; as the user: null) and stops waiting for it at the token; tests give their own.</summary>
    internal Func<UninstallCommand, CancellationToken, Task<int?>> RunUninstaller { get; init; } = (command, ct) => ProgramUninstaller.RunAsync(command, services.Elevation, ct);

    /// <summary>Looks for what removed programs left behind; null: <see cref="FindLeftoversAsync"/>. Tests give their own.</summary>
    internal Func<IReadOnlyList<DesktopProgram>, Task>? LeftoverSearch { get; init; }

    /// <summary>What keeps a program from being uninstalled, only where its entry can be taken out of the list; tests give their own.</summary>
    internal Func<DesktopProgram, UninstallProblem?> FindProblem { get; init; } = p => BrokenUninstall.RemoveEntry(p) is null ? null : BrokenUninstall.Find(p, services.UserPaths);

    /// <summary>Moves one leftover to the Recycle Bin (false: Windows refused); tests give their own.</summary>
    internal Func<string, bool> Recycle { get; init; } = StorageAnalyzer.RecycleLeftover;

    /// <summary>What still points into program folders; null: <see cref="InUseEvidence"/>. Tests give their own.</summary>
    internal Func<OrphanEvidence>? ReadInUse { get; init; }

    public ObservableCollection<ProgramRow> ProgramRows { get; } = [];

    /// <summary>What uninstalled programs left behind, for the user to review (see <see cref="ProgramLeftovers"/>).</summary>
    public ObservableCollection<LeftoverRow> Leftovers { get; } = [];

    [ObservableProperty] private string _programSearch = "";
    [ObservableProperty] private string _programsText = "";
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private bool _quietUninstall = true;
    [ObservableProperty] private bool _isQueueRunning;
    [ObservableProperty] private bool _isWaitingForUninstaller;
    [ObservableProperty] private string _queueText = "";
    [ObservableProperty] private bool _isRecycling;

    protected override Task LoadAsync() => LoadProgramsAsync();

    /// <summary>
    /// The load of Install &amp; update reads the programs through this page: the first time as this page's first load,
    /// later as a reload. So this page knows that it has rows, and a language switch relabels them.
    /// </summary>
    internal Task ReadAgainAsync() => WasLoaded ? ReloadAsync() : EnsureLoadedAsync();

    // A language switch builds the rows from the programs already read.
    protected override Task RelabelAsync()
    {
        if (Installed is null) return LoadAsync();
        RelabelSort();
        // The rows stay (an uninstall may write to one); sizes and dates follow the new language, in the search too.
        foreach (var row in _allPrograms) row.Relabel();
        UpdateProgramSearch();
        FilterPrograms();
        for (var i = 0; i < Leftovers.Count; i++)
            Leftovers[i] = new LeftoverRow(Leftovers[i].Leftover, Leftovers[i].ProgramName) { Selected = Leftovers[i].Selected };
        OnPropertyChanged(nameof(ProgramSelectionText));
        return Task.CompletedTask;
    }

    /// <summary>
    /// The sort options in the new language. A box that gets options with other texts drops its selection with the old
    /// ones and writes null into the property it is bound to (the box stood empty): the choice is put back after the list.
    /// </summary>
    internal void RelabelSort()
    {
        var sort = ProgramSort ?? "name";
        OnPropertyChanged(nameof(ProgramSorts));
        ProgramSort = sort;
    }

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
    /// Null until the first read: the app list of Install &amp; update then uses the last scan's.
    /// </summary>
    internal IReadOnlyList<Optimizer.Core.Hardware.Probes.InstalledProgram>? Installed { get; private set; }

    /// <summary>After each read of the programs: Install &amp; update follows with the installed state of its app list.</summary>
    internal event Action? InstalledRead;

    /// <summary>
    /// Refresh: a program whose uninstaller crashed can be repaired by now, which its entry does not tell. Its button starts
    /// the uninstaller again.
    /// </summary>
    [RelayCommand]
    private Task LoadPrograms()
    {
        foreach (var r in _allPrograms.Where(r => r is { IsRemoving: false, Problem: UninstallProblem.Crashed })) r.Problem = null;
        return LoadProgramsAsync();
    }

    internal async Task LoadProgramsAsync()
    {
        // One read for both lists, through the page's registry: the uninstall list leaves out the system components, the
        // app catalog needs them (WebView2 registers that way).
        var user = services.UserPaths;
        var (all, icons) = await Task.Run(() =>
        {
            var read = Programs.Read(services.Context.Registry, systemComponents: true);
            return (read, read.Where(p => !p.SystemComponent).ToDictionary(p => p.RegistryKey, p => IconFile.Of(p, services.Context.Registry, user), StringComparer.OrdinalIgnoreCase));
        });
        Installed = Optimizer.Core.Hardware.Probes.InstalledPrograms.From(all);
        var list = all.Where(p => !p.SystemComponent);
        // A program still listed keeps its row when nothing about it changed, or while its uninstall runs (the uninstall
        // writes its result to that row). Otherwise a new row keeps the selection and the state line.
        var old = _allPrograms.GroupBy(r => r.Program.RegistryKey, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        _allPrograms = list.Select(p =>
        {
            old.TryGetValue(p.RegistryKey, out var o);
            if (o is not null && (o.IsRemoving || o.Program == p)) return o;
            var icon = icons[p.RegistryKey];
            return o is null ? new ProgramRow(p, icon) { SelectionChanged = UpdateSelection }
                : new ProgramRow(p, icon) { IsSelected = o.IsSelected, StateText = o.StateText, SelectionChanged = UpdateSelection };
        }).ToList();
        UpdateSelection();
        UpdateProgramSearch();
        FilterPrograms();
        InstalledRead?.Invoke();
        LookForLeftoversOfGone(all);
        // After the list is on screen: it asks the drives for each uninstaller's file.
        var rows = _allPrograms;
        var problems = await Task.Run(() => rows.Select(r => FindProblem(r.Program)).ToList());
        for (var i = 0; i < rows.Count; i++)
            if (problems[i] is not null || rows[i].Problem != UninstallProblem.Crashed) rows[i].Problem = problems[i];
    }

    /// <summary>The icon of the installed program an app of the catalog is, by the pattern that finds it; null without one.</summary>
    internal IconFile? IconOf(AppEntry app) =>
        _allPrograms.FirstOrDefault(r => r.Icon is not null && app.IsNamed(r.Name))?.Icon;

    /// <summary>
    /// A program whose uninstaller is missing or broken: its entry leaves the list through the engine (confirmed, saved,
    /// undone on the Changes page), then its folder and shortcuts are listed for review as after an uninstall.
    /// </summary>
    private async Task RemoveEntryAsync(ProgramRow row)
    {
        if (BrokenUninstall.RemoveEntry(row.Program) is not { } tweak)
        {
            row.StateText = Loc.Instance["Programs_NoUninstaller"];
            return;
        }
        row.IsRemoving = true;
        try
        {
            using (OwnChange())
                if (!await Owner.Runner.ApplyAsync(tweak)) return;
        }
        finally
        {
            row.IsRemoving = false;
        }
        var program = row.Program;
        // Not also as a program its own uninstaller removed, when an earlier try still waited for that.
        _awaitingRemoval.Remove(program.RegistryKey);
        await LoadProgramsAsync();
        LookForRestAsync(program).Forget("leftovers of a broken program");
    }

    private async Task LookForRestAsync(DesktopProgram program)
    {
        await SearchLeftoversAsync([program]);
        if (Leftovers.Any(l => l.ProgramName == program.Name))
        {
            Owner.ShowResult(Loc.Instance.Format("Programs_EntryRemovedRest", program.Name));
            return;
        }
        // Its folder stays while something still starts from it: said by name, with the page where that can be turned off.
        var starting = await Task.Run(() => BrokenUninstall.StillStarting(program,
            new StartupScanner(services.Context.Registry, services.Context.Tasks, services.ProfilePath).ScanAll(includeServicesAndDrivers: true, includeWmi: false), services.UserPaths));
        Owner.ShowResult(starting.Count > 0 ? Loc.Instance.Format("Programs_EntryRemovedInUse", program.Name, string.Join(", ", starting)) : Loc.Instance.Format("Programs_EntryRemoved", program.Name));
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
        RecordAsync(gone).Forget("uninstall in the history");
        if (gone.Count == 1) ProgramsText = Loc.Instance.Format("Programs_RemovedName", gone[0].Name);
        // Not awaited: the folders can take up to a minute to settle, and this read also runs inside the page load.
        LookForLeftoversAsync(gone).Forget("leftovers after uninstall");
    }

    /// <summary>Programs that are gone after their uninstaller ran, for the history.</summary>
    private Task RecordAsync(IReadOnlyList<DesktopProgram> gone) => Task.Run(() =>
    {
        foreach (var p in gone) services.History.ProgramUninstalled(p.Name);
    });

    private Task SearchLeftoversAsync(IReadOnlyList<DesktopProgram> removed) => (LeftoverSearch ?? FindLeftoversAsync)(removed);

    /// <summary>
    /// After an uninstall. The page promises to show what is left, so it also says when nothing was found, and what this
    /// search does not look at: a folder in AppData that somebody finds later looked like one Tunero had missed.
    /// </summary>
    private async Task LookForLeftoversAsync(IReadOnlyList<DesktopProgram> removed)
    {
        await SearchLeftoversAsync(removed);
        if (Leftovers.Any(l => removed.Any(p => p.Name == l.ProgramName))) return;
        var nothing = Loc.Instance["Programs_NothingLeft"];
        ProgramsText = removed.Count == 1 ? $"{Loc.Instance.Format("Programs_RemovedName", removed[0].Name)} {nothing}" : nothing;
    }

    /// <summary>Runs the program's own uninstaller (see <see cref="Programs.Command"/> for when it runs elevated).</summary>
    [RelayCommand]
    private async Task UninstallProgramAsync(ProgramRow? row)
    {
        if (row is null || row.IsRemoving) return;
        if (row.Problem is not null)
        {
            await RemoveEntryAsync(row);
            return;
        }
        if (Programs.Command(row.Program, user: services.UserPaths) is not { } command)
        {
            row.StateText = Loc.Instance["Programs_NoUninstaller"];
            return;
        }
        if (RefusedAsBusy()) return;
        var text = Loc.Instance.Format("Programs_ConfirmText", row.Name) + RestorePointNote() + (command.Mode == UninstallMode.AsUser ? "\n\n" + Loc.Instance["Programs_AsUser"] : "");
        if (!dialogs.Ask(Loc.Instance["Programs_ConfirmTitle"], text, Loc.Instance["Programs_Uninstall"])) return;
        row.IsRemoving = true;
        row.HelpLink = null;
        row.StateText = Loc.Instance["Programs_Running"];
        string? state = null;
        DesktopProgram? removed = null;
        // Stop ends the wait for an uninstaller that hangs, as in the queue below; the uninstaller itself goes on.
        using var stop = new CancellationTokenSource();
        try
        {
            await RunWorkAsync($"uninstall {row.Name}", Loc.Instance.Format("Work_UninstallName", row.Name), async _ =>
            {
                if (!await EnsureRestorePointAsync())
                {
                    state = "";
                    return;
                }
                var msi = await MsiFoldersAsync([row.Program]);
                if (stop.IsCancellationRequested)
                {
                    state = "";
                    return;
                }
                // An earlier try may still wait for this program to go: this run looks for its leftovers itself, and
                // the read of the list below must not start a second search for it.
                _awaitingRemoval.Remove(row.Program.RegistryKey);
                int? code;
                try
                {
                    code = await RunUninstaller(command, stop.Token);
                }
                catch (OperationCanceledException)
                {
                    state = Loc.Instance["Programs_MaybeStillRunning"];
                    _awaitingRemoval[row.Program.RegistryKey] = WithMsiFolder(row.Program, msi);
                    return;
                }
                catch (System.ComponentModel.Win32Exception ex) when (BrokenUninstall.RemoveEntry(row.Program) is not null && BrokenUninstall.CannotStart(ex.NativeErrorCode))
                {
                    state = "";
                    row.Problem = UninstallProblem.Crashed;
                    return;
                }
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
                    if (code != 0) ShowFailed(still, command, code.Value);
                    else still.StateText = Loc.Instance["Programs_MaybeStillRunning"];
                    if (code == 0) _awaitingRemoval[row.Program.RegistryKey] = WithMsiFolder(row.Program, msi);
                }
                else
                {
                    ProgramsText = Loc.Instance.Format("Programs_RemovedName", row.Name);
                    removed = WithMsiFolder(row.Program, msi);
                    await RecordAsync([row.Program]);
                }
            }, stop);
        }
        finally
        {
            row.IsRemoving = false;
            if (state is not null) row.StateText = state;
            else if (row.StateText == Loc.Instance["Programs_Running"]) row.StateText = "";
        }
        // After the work and not awaited: the folders can take up to a minute to settle, and until the command ends its button
        // is off on every row.
        if (removed is not null) LookForLeftoversAsync([removed]).Forget("leftovers after uninstall");
    }

    /// <summary>
    /// The uninstaller ended with an error and the program is still listed: a crash is said as one, and the button then
    /// removes what is left; for Windows Installer with a link to Microsoft's help; every other code can be a cancel.
    /// </summary>
    private void ShowFailed(ProgramRow row, UninstallCommand command, int code)
    {
        if (BrokenUninstall.IsCrash(code) && BrokenUninstall.RemoveEntry(row.Program) is not null)
        {
            row.StateText = "";
            row.Problem = UninstallProblem.Crashed;
            return;
        }
        row.StateText = Loc.Instance.Format("Programs_StillThere", code);
        row.HelpLink = BrokenUninstall.InstallerFailed(row.Program, command, code) ? BrokenUninstall.InstallerHelp(Lang) : null;
    }

    [RelayCommand]
    private void OpenUninstallHelp(string? link)
    {
        if (link is not null) Owner.OpenLink(link);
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
        foreach (var p in plan.Where(p => p.Command is null && p.Row.Problem is null)) p.Row.StateText = Loc.Instance["Programs_NoUninstaller"];
        var queue = plan.Where(p => p.Command is not null && p.Row.Problem is null).ToList();
        // A program without a working uninstaller goes one at a time, with its own question: its row has the button.
        if (queue.Count == 0 && plan.Any(p => p.Row.Problem is not null)) Owner.ShowResult(Loc.Instance["Programs_BrokenNotQueued"]);
        if (queue.Count == 0 || RefusedAsBusy()) return;
        var text = Loc.Instance.Format("Programs_BulkConfirmText", queue.Count) + RestorePointNote();
        if (queue.Where(p => p.Quiet).Select(p => p.Row.Name).ToList() is { Count: > 0 } quietNames)
            text += "\n\n" + Loc.Instance.Format("Programs_BulkQuiet", string.Join("\n", quietNames));
        if (queue.Where(p => !p.Quiet).Select(p => p.Row.Name).ToList() is { Count: > 0 } windowNames)
            text += "\n\n" + Loc.Instance.Format("Programs_BulkWindow", string.Join("\n", windowNames));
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
                    row.HelpLink = null;
                    row.StateText = Loc.Instance["Programs_Running"];
                    try
                    {
                        // Stop ends the wait for a running uninstaller too (one that hangs without a window kept the queue,
                        // the change gate and the window's Close); the uninstaller itself goes on.
                        // The queue searches the leftovers of what it saw go: not a second time through an earlier try.
                        _awaitingRemoval.Remove(row.Program.RegistryKey);
                        var code = await RunUninstaller(command!, stop.Token);
                        // Started as the user, or ended at once after starting a copy of itself: wait for the entry to go.
                        if (code is null || Programs.Succeeded(code.Value)) await WaitUntilGoneAsync(row.Program, stop.Token);
                        if (!await Task.Run(() => Programs.StillListed(services.Context.Registry, row.Program)))
                        {
                            removed.Add(WithMsiFolder(row.Program, msi));
                            await RecordAsync([row.Program]);
                            row.StateText = Loc.Instance.Format("Programs_RemovedName", row.Name);
                        }
                        else if (code is { } c && !Programs.Succeeded(c))
                        {
                            ShowFailed(row, command!, c);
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
                    catch (System.ComponentModel.Win32Exception ex) when (BrokenUninstall.RemoveEntry(row.Program) is not null && BrokenUninstall.CannotStart(ex.NativeErrorCode))
                    {
                        row.StateText = "";
                        row.Problem = UninstallProblem.Crashed;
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
        var waited = _awaitingRemoval.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        await LoadProgramsAsync();
        // Gone, though its own uninstaller did not take it away: another one of the queue did (Firefox and its maintenance
        // service). What the read above waited for is in the history and searched already.
        var listed = _allPrograms.Select(r => r.Program.RegistryKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = queue.Take(started).Select(q => q.Row.Program).Where(p => !listed.Contains(p.RegistryKey)).ToList();
        var along = gone.Where(p => !waited.Contains(p.RegistryKey) && removed.All(r => !r.RegistryKey.Equals(p.RegistryKey, StringComparison.OrdinalIgnoreCase))).ToList();
        removed.AddRange(along);
        await RecordAsync(along);
        var count = Math.Max(gone.Count, removed.Count);
        Owner.ShowResult(Loc.Instance.Format("Programs_BulkDone", count, queue.Count),
            count == queue.Count ? Wpf.Ui.Controls.InfoBarSeverity.Success : Wpf.Ui.Controls.InfoBarSeverity.Warning);
        if (removed.Count > 0) LookForLeftoversAsync(removed).Forget("leftovers after uninstall");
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
        var roots = LeftoverRoots.ForPc(services.ProfilePath, services.SessionDesktopFolder());
        var user = services.UserPaths;
        var found = await Task.Run(async () =>
        {
            // Some uninstallers remove their entry first and delete the files afterwards: wait until the folders stop
            // changing (at most a minute), so nothing is offered while it is still being deleted.
            // Only folders that can be offered: some installers record Program Files itself, and counting all of it takes long.
            var folders = removed.SelectMany(p => ProgramLeftovers.Folders(p, user: user)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(f => ProgramLeftovers.MayOffer(f, roots, [])).ToList();
            var last = ProgramLeftovers.Footprint(folders);
            for (var i = 0; i < 30; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                var now = ProgramLeftovers.Footprint(folders);
                if (now == last) break;
                last = now;
            }
            // Without the environment variables: the PATH entry of a program often outlives its uninstall, and the
            // folder it names is what was left behind.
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
    /// Runs as the only change, so no uninstall starts and the window does not close in the middle of it.
    /// </summary>
    [RelayCommand]
    private async Task RecycleLeftoversAsync()
    {
        var picked = Leftovers.Where(r => r.Selected).ToList();
        if (picked.Count == 0 || IsRecycling || RefusedAsBusy()) return;
        // The Recycle Bin of the account this process runs as: another one than the user's under a separate administrator.
        var text = services.Elevation is { UserMismatch: true } other
            ? Loc.Instance.Format("Leftovers_ConfirmTextOtherAccount", picked.Count) + "\n\n" + Loc.Instance.Format("Storage_RecycleOtherAccount", other.ProcessUser)
            : Loc.Instance.Format("Leftovers_ConfirmText", picked.Count);
        if (!dialogs.Ask(Loc.Instance["Leftovers_ConfirmTitle"], text, Loc.Instance["Leftovers_Recycle"])) return;
        IsRecycling = true;
        try
        {
            var roots = LeftoverRoots.ForPc(services.ProfilePath, services.SessionDesktopFolder());
            List<LeftoverRow> inUse = [], failed = [];
            var ran = await RunWorkAsync("recycle leftovers", Loc.Instance["Work_Recycle"], async work => (inUse, failed) = await Task.Run(() =>
            {
                // Each row by the evidence that offered it: an unused folder (no program named) also by the environment variables.
                var evidence = (ReadInUse ?? InUseEvidence)();
                var (used, usedAll) = (evidence.Paths, evidence.AllPaths);
                var nowUsed = picked.Where(r => r.Leftover.Kind == LeftoverKind.Folder && Path.Exists(r.Path)
                                                && !ProgramLeftovers.MayOffer(r.Path, roots, r.ProgramName.Length == 0 ? usedAll : used)).ToList();
                // Gone already (the uninstaller finished after the check): nothing left to move.
                var notMoved = StorageViewModel.RecycleEach(picked.Except(nowUsed).ToList(), r => !Path.Exists(r.Path) || Recycle(r.Path));
                return (nowUsed, notMoved);
            }));
            // Not run (another change was running): nothing was moved.
            if (!ran) return;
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
            var roots = LeftoverRoots.ForPc(services.ProfilePath, services.SessionDesktopFolder());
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
}
