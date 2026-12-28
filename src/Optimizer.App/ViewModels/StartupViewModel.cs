using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Activity;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// What the place Startup lists, each kind in a table of its own. The first ones are the tabs of the Startup page, in this
/// order; the tasks and the services stand on their own page (<see cref="ServicesViewModel"/>), which reads all of them and
/// not only what starts with Windows.
/// </summary>
public enum StartupTab
{
    SignIn, Drivers, Advanced, BootTimes, Tasks, Services,
}

public sealed partial class StartupViewModel : PageViewModel, IStartPage
{
    private readonly AppServices _services;
    private readonly ChangeRunner _runner;

    public StartupViewModel(IPageHost owner, AppServices services, ChangeRunner runner) : base(owner)
    {
        (_services, _runner) = (services, runner);
        VirusTotal = new VirusTotalCheck(owner);
        VirusTotal.Found += (path, result) =>
        {
            foreach (var row in _all.Where(r => string.Equals(r.File, path, StringComparison.OrdinalIgnoreCase))) row.ShowVirusTotal(result, Lang);
            foreach (var table in Tables) table.VirusTotalFound(path);
        };
        Programs = new StartTable(StartupTab.SignIn, owner, services, this);
        Drivers = new StartTable(StartupTab.Drivers, owner, services, this);
        Places = new StartTable(StartupTab.Advanced, owner, services, this);
        Programs.Filled += (_, _) => FillSimple();
    }

    protected override IReadOnlyList<Page> ShownOn => [Page.Startup];

    protected override bool AffectedBy(TweakDefinition? change) => ChangesStart(change);

    /// <summary>A change of what starts with Windows, for this page and Services: made on either of them, or a tweak that sets a service or a task.</summary>
    internal static bool ChangesStart(TweakDefinition? change) => change is null or { Category: "Startup" or "Services" }
        || change.Actions.Any(a => a is ServiceAction or ScheduledTaskAction or ScheduledTaskDeleteAction);

    // ---- the tables ----

    /// <summary>What starts at sign-in: Run keys, the Startup folder, tasks at sign-in or boot, policy and RunOnce entries.</summary>
    public StartTable Programs { get; }

    public StartTable Drivers { get; }

    /// <summary>The other places Windows and programs load code from.</summary>
    public StartTable Places { get; }

    internal IReadOnlyList<StartTable> Tables => [Programs, Drivers, Places];

    /// <summary>How many tabs the page has: the tables of the tasks and the services stand on their own page.</summary>
    internal const int TabCount = (int)StartupTab.BootTimes + 1;

    /// <summary>The open tab, kept for the session: first the programs at sign-in, as Task Manager lists them.</summary>
    [ObservableProperty] private int _selectedTab;

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(OpenTable));
    }

    /// <summary>The table that is open; null on the boot times.</summary>
    public StartTable? OpenTable => Tables.FirstOrDefault(t => t.Tab == CurrentTab);

    private StartupTab CurrentTab => (StartupTab)Math.Clamp(SelectedTab, 0, TabCount - 1);

    /// <summary>The tab an entry is listed on; the services and the tasks that do not run at sign-in are on the page Services.</summary>
    public static StartupTab TabOf(StartupEntry e) => e.Kind switch
    {
        StartupKind.RunKey or StartupKind.StartupFolder or StartupKind.PolicyRun or StartupKind.RunOnce => StartupTab.SignIn,
        StartupKind.LogonTask => e.StartsWithWindows ? StartupTab.SignIn : StartupTab.Tasks,
        StartupKind.Service => StartupTab.Services,
        StartupKind.Driver => StartupTab.Drivers,
        _ => StartupTab.Advanced,
    };

    public static string TabName(StartupTab tab) => Loc.Instance[tab switch
    {
        StartupTab.SignIn => "Section_StartPrograms",
        StartupTab.Tasks => "Section_Tasks",
        StartupTab.Services => "Section_Services",
        StartupTab.Drivers => "Section_StartDrivers",
        StartupTab.BootTimes => "Section_StartTimes",
        _ => "Section_StartMore",
    }];

    // ---- the simple view ----

    /// <summary>
    /// The programs as the simple view lists them: without what belongs to Windows, what starts first and then what is off,
    /// each by name. Switching one leaves it where it is until the list is read again.
    /// </summary>
    public StartRows SimpleRows { get; } = [];

    /// <summary>What was on when the list was read.</summary>
    private HashSet<string> _wasOn = [];

    private void FillSimple()
    {
        var words = Programs.Search.Trim();
        SimpleRows.Show([.. Programs.Lines
            // One that belongs to Windows only by its whole name: the search over all pages leads to it.
            .Where(l => l.Row.IsWindows ? words.Length > 0 && words.Equals(l.Entry?.Name, StringComparison.CurrentCultureIgnoreCase) : words.Length == 0 || l.Row.Matches(words))
            .OrderByDescending(l => _wasOn.Contains(l.Key))]);
        HasUnknownMaker = Programs.OwnLines.Any(l => l.Row.LacksSignature);
        OnPropertyChanged(nameof(NoProgramFound));
        OnPropertyChanged(nameof(SimpleEmpty));
        OnPropertyChanged(nameof(MoreText));
    }

    public bool NoProgramFound => SimpleRows.Count == 0 && Programs.Search.Trim().Length > 0 && _all.Count > 0;

    /// <summary>The list was read, and no program starts by itself.</summary>
    public bool SimpleEmpty => SimpleRows.Count == 0 && Programs.Search.Trim().Length == 0 && _all.Count > 0;

    /// <summary>A program of the simple list has no maker Windows knows: a line says what that means and what it does not.</summary>
    [ObservableProperty] private bool _hasUnknownMaker;

    /// <summary>What the simple view leaves out, with its number; null until it is known.</summary>
    public string? MoreText => _all.Count == 0 ? null : Loc.Instance.Format("Start_MoreInFull", _all.Count - Programs.OwnLines.Count());

    // ---- reading ----

    private List<StartupRow> _all = [];

    /// <summary>What one read found about an entry; the signature comes after it.</summary>
    private sealed record Found(StartupEntry Entry, StartupRow.Live Now, string? Description, VirusTotalResult? VirusTotal);

    /// <summary>What the signature check said about an entry. Kept for the session: a new read shows it at once and then checks again.</summary>
    private sealed record Checked(SignatureInfo Signature, bool RunsScriptHost, StartupProgram? Program);

    private IReadOnlyList<Found>? _found;

    /// <summary>The accounts whose tasks need them in the title, by SID (<see cref="TaskTitles.Accounts"/>).</summary>
    private IReadOnlyDictionary<string, string> _accounts = new Dictionary<string, string>();

    /// <summary>"PC\Anna" for an account's SID; tests give their own.</summary>
    internal Func<string, string?> AccountName { get; init; } = Optimizer.Core.Platform.ElevationInfo.AccountName;

    private Dictionary<(string Key, string? File, string? Command), Checked> _checked = [];

    /// <summary>Every autostart entry of this PC; tests read only the places they filled.</summary>
    internal Func<StartupScanner, IEnumerable<StartupEntry>> ReadEntries { get; init; } = scanner => scanner.ScanAll();

    /// <summary>Who signed an entry's file (the verifier remembers the files); tests give their own.</summary>
    internal Func<string?, SignatureInfo> VerifySignature { get; init; } = SignatureVerifier.VerifyRemembered;

    /// <summary>What Windows measured of the programs at the last sign-in; tests give their own.</summary>
    internal Func<string?, StartMeasures> ReadMeasures { get; init; } = sid => StartMeasures.Read(sid);

    /// <summary>The programs that run now, by their path; tests give their own.</summary>
    internal Func<IReadOnlySet<string>> ReadRunning { get; init; } = () =>
    {
        try
        {
            return ProcessSnapshotReader.Read().Processes.Select(p => ProcessSnapshotReader.ImagePath(p.Pid)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            Log.Warn("startup", $"running programs not read: {ex.Message}");
            return new HashSet<string>();
        }
    };

    protected override async Task LoadAsync()
    {
        if (ReadsAgain) _services.Context.Tasks.ForgetList();
        var scanner = new StartupScanner(_services.Context.Registry, _services.Context.Tasks, _services.ProfilePath);
        (_found, _accounts) = await Task.Run(() =>
        {
            var found = Read(scanner);
            return (found, TaskTitles.Accounts(found.Where(f => StartupRow.HasTitle(f.Entry.Kind)).Select(f => f.Entry.Name), AccountName));
        });
        (_bootTimes, AppsComeBack) = await Task.Run(() => (ReadBootTimes(), RestartApps.IsOn(_services.Context.Registry)));
        await ShowBootTimesAsync();
        await ShowAsync(_found);
    }

    /// <summary>What starts with Windows and whether it is on: Task Manager and the programs themselves change it too.</summary>
    protected override Func<bool> OutsideCheck()
    {
        var shown = _all.Select(r => (r.Entry.Key, On: r.Entry.Enabled is null ? (bool?)null : r.IsOn)).ToHashSet();
        return () =>
        {
            _services.Context.Tasks.ForgetList();
            var scanner = new StartupScanner(_services.Context.Registry, _services.Context.Tasks, _services.ProfilePath);
            return !shown.SetEquals(ReadEntries(scanner).Concat(TurnedOffServices(scanner)).Select(e => (e.Key, e.Enabled)));
        };
    }

    /// <summary>The entries and what Windows knows about them right now, for a background thread.</summary>
    private List<Found> Read(StartupScanner scanner)
    {
        List<StartupEntry> entries = [.. ReadEntries(scanner), .. TurnedOffServices(scanner)];
        var running = ReadRunning();
        var measures = ReadMeasures(_services.UserSid);
        // Several entries start one file with other arguments (an updater that starts several apps).
        var shared = entries.Where(e => TabOf(e) == StartupTab.SignIn && e.ImagePath is not null).GroupBy(e => e.ImagePath!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return entries.AsParallel().AsOrdered().WithDegreeOfParallelism(SignatureVerifier.Parallelism)
            .Select(e => new Found(e, LiveOf(e), StartupRow.FileDescription(e), VirusTotal.Known(e.ImagePath))).ToList();

        StartupRow.Live LiveOf(StartupEntry e) => TabOf(e) switch
        {
            StartupTab.SignIn => new(e.ImagePath is { } file && running.Contains(file) ? true : null,
                Impact: e.Enabled == false ? null : measures.Of(e.ImagePath, e.Command, e.ImagePath is { } path && shared.Contains(path))),
            StartupTab.Drivers when e.Target is { } driver => new(_services.Context.Services.IsRunning(driver), _services.Context.Services.GetStartType(driver), Company: StartupScanner.FileCompany(e.ImagePath)),
            StartupTab.Advanced => new(Company: StartupScanner.FileCompany(e.ImagePath)),
            _ => new(),
        };
    }

    /// <summary>
    /// Services that started with Windows until Tunero set them to Manual or Disabled: the scan does not list them any more,
    /// and a comparison with a snapshot would call them removed (the backups of their changes name them).
    /// </summary>
    private IEnumerable<StartupEntry> TurnedOffServices(StartupScanner scanner) =>
        _services.Store.All().Where(b => b.TweakId.StartsWith("startup.off.service.", StringComparison.Ordinal) || WasAutomatic(b))
            .Select(b => _services.Engine.Resolve(b)?.Actions.OfType<ServiceAction>().FirstOrDefault()?.Name).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(scanner.AnyService).OfType<StartupEntry>().Where(e => e.Enabled == false);

    // A language switch builds the rows from the entries already read; the signatures come from the last check.
    protected override async Task RelabelAsync()
    {
        if (_found is not { } found)
        {
            await LoadAsync();
            return;
        }
        await ShowBootTimesAsync();
        await ShowAsync(found);
    }

    private static (string, string?, string?) CheckKey(StartupEntry e) => (e.Key, e.ImagePath, e.Command);

    /// <summary>
    /// The names and states first, then who signed the files: a line stays where it is when its signature arrives, and after
    /// a new read it has the last known one right away.
    /// </summary>
    private async Task ShowAsync(IReadOnlyList<Found> found)
    {
        var lang = Lang;
        WatchExpertMode();
        var expert = Owner.ExpertMode;
        var rows = found.Select(f => new StartupRow(f.Entry, lang, _services, _runner, _ => Switched(), expert) { OwnChange = OwnChange, Now = f.Now }).ToList();
        TellApart(rows);
        var known = true;
        foreach (var (row, f) in rows.Zip(found))
        {
            row.ShowFileName(f.Description);
            if (_checked.TryGetValue(CheckKey(f.Entry), out var check)) row.SetSignature(check.Signature, check.RunsScriptHost, lang, f.Description, check.Program);
            else known = false;
            if (f.VirusTotal is { } result) row.ShowVirusTotal(result, lang);
        }
        NamePrograms(rows);
        _all = rows;
        if (_compareAfterLoad && await Task.Run(() => StartupSnapshot.Load(SnapshotFile)) is { } snapshot) ShowComparison(StartupSnapshot.Compare(snapshot, rows.Select(r => r.Entry)));
        _wasOn = [.. rows.Where(r => r.IsAutomatic).Select(r => r.Entry.Key)];
        FillTables(checking: !known, keepOrder: false);

        var checks = await Task.Run(() =>
        {
            var read = rows.AsParallel().AsOrdered().WithDegreeOfParallelism(SignatureVerifier.Parallelism).Select(row =>
            {
                var signature = VerifySignature(row.Entry.ImagePath);
                return new Checked(signature, row.Entry.RunsScriptHost, CatalogData.Current.StartupPrograms.Find(signature, row.Entry));
            }).ToList();
            SignatureVerifier.SaveRemembered();
            return read;
        });
        // Read again meanwhile (another language): those rows have their own check.
        if (_all != rows) return;
        for (var i = 0; i < rows.Count; i++) rows[i].SetSignature(checks[i].Signature, checks[i].RunsScriptHost, lang, found[i].Description, checks[i].Program);
        NamePrograms(rows);
        _checked = rows.Zip(checks).GroupBy(x => CheckKey(x.First.Entry)).ToDictionary(g => g.Key, g => g.First().Second);
        // Services and drivers are not found one by one here; tasks that do not run at sign-in are on the page Services.
        _services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.StartupEntry,
            rows.Where(r => r.Tab is StartupTab.SignIn or StartupTab.Advanced).Select(r => ("Startup", r.Name, r.DisplayName, r.MetaText)));
        FillTables(checking: false, keepOrder: true);
    }

    private void FillTables(bool checking, bool keepOrder)
    {
        Programs.HasImpact = _all.Any(r => r.Tab == StartupTab.SignIn && r.Now.Impact is not null);
        foreach (var table in Tables) table.Show(_all.Where(r => r.Tab == table.Tab), checking, keepOrder);
    }

    /// <summary>A switch was flipped: the numbers of the filters follow, and so does the comparison of the starts.</summary>
    private void Switched()
    {
        foreach (var table in Tables) table.Refresh();
        ShowBootTimesAsync().Forget("start times");
    }

    /// <summary>Rows that would carry the same name, and so the same button names for a screen reader: tasks, and entries listed for 64-bit and 32-bit programs.</summary>
    private void TellApart(IReadOnlyList<StartupRow> rows)
    {
        var titled = rows.Where(r => StartupRow.HasTitle(r.Entry.Kind)).ToList();
        var titles = TaskTitles.ForList(titled.Select(r => r.Name), _accounts);
        foreach (var r in titled) r.ShowTitle(titles[r.Name]);
        foreach (var g in rows.Where(r => r.Tab == StartupTab.Advanced).GroupBy(r => (r.Entry.Kind, r.Name.ToUpperInvariant())).Where(g => g.DistinctBy(r => r.IsFor32Bit).Count() > 1))
            foreach (var r in g) r.ShowBitness();
    }

    /// <summary>Tasks at sign-in take the name of the program they start (<see cref="StartupRow.ProgramName"/>), unless another row has it already.</summary>
    private static void NamePrograms(IReadOnlyList<StartupRow> rows)
    {
        var listed = rows.Where(r => r.Tab == StartupTab.SignIn).ToList();
        var names = listed.Select(r => r.ProgramName ?? r.DisplayName).GroupBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.CurrentCultureIgnoreCase);
        foreach (var r in listed)
            if (r.ProgramName is { } name && names[name] == 1) r.ShowTitle(name);
    }

    private bool _watchingExpertMode;

    /// <summary>Expert mode turned on or off in Settings: the rows' Expert switches (program redirects) follow without a new scan.</summary>
    private void WatchExpertMode()
    {
        if (_watchingExpertMode || Owner is not System.ComponentModel.INotifyPropertyChanged host) return;
        _watchingExpertMode = true;
        host.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(IPageHost.ExpertMode)) return;
            var expert = Owner.ExpertMode;
            foreach (var r in _all) r.SetExpertMode(expert);
            foreach (var table in Tables) table.Refresh();
        };
    }

    /// <summary>Shows these rows as a finished load does, with their signatures already set (tests).</summary>
    internal void ShowRows(IEnumerable<StartupRow> rows)
    {
        WatchExpertMode();
        _all = [.. rows];
        _wasOn = [.. _all.Where(r => r.IsAutomatic).Select(r => r.Entry.Key)];
        FillTables(checking: false, keepOrder: false);
    }

    IStartRow IStartPage.WithSignature(IStartRow row, SignatureInfo signature)
    {
        if (row is not StartupRow entry) return row;
        entry.SetSignature(signature, entry.Entry.RunsScriptHost, Lang, program: CatalogData.Current.StartupPrograms.Find(signature, entry.Entry));
        return entry;
    }

    Task IStartPage.ReloadAsync() => ReloadAsync();

    IDisposable IStartPage.OwnChange() => OwnChange();

    /// <summary>The page with the key for VirusTotal and with Tunero's own task.</summary>
    internal Action OpenSettings { get; init; } = () => { };

    void IStartPage.OpenSettings() => OpenSettings();

    /// <summary>A search result: its tab, everything shown again that a filter could hide, and its name in the search box.</summary>
    public void Reveal(string name)
    {
        var table = Tables.FirstOrDefault(t => t.Lines.Any(l => l.Entry?.Name == name)) ?? Programs;
        SelectedTab = (int)table.Tab;
        table.Reveal(name);
    }

    // ---- how long Windows takes to start ----

    /// <summary>How long Windows took to start, by its own log; tests give their own.</summary>
    internal Func<BootTimes> ReadBootTimes { get; init; } = () => Optimizer.Core.Startup.BootTimes.Read(new Optimizer.Core.Stability.WindowsEventLog());

    private BootTimes? _bootTimes;

    /// <summary>The last starts of Windows: a section of its own in the full view, a card under the programs in the simple one.</summary>
    public BootTimesViewModel BootTimes { get; } = new();

    /// <summary>Windows opens the apps of the last session again (<see cref="RestartApps"/>): an app without an entry here can still come back.</summary>
    [ObservableProperty] private bool _appsComeBack;

    private async Task ShowBootTimesAsync()
    {
        if (_bootTimes is { } times) BootTimes.Show(times, await Task.Run(() => _services.Store.All().Where(TurnedOff).Select(b => b.Created).ToList()));
    }

    /// <summary>A change that takes something off the start: an entry turned off or deleted, a service that no longer starts with Windows.</summary>
    private static bool TurnedOff(TweakBackup b) => b.TweakId.StartsWith("startup.off.", StringComparison.Ordinal)
        || b.TweakId.StartsWith("startup.delete.", StringComparison.Ordinal) || WasAutomatic(b);

    /// <summary>The start type of a service that started with Windows was changed.</summary>
    private static bool WasAutomatic(TweakBackup b) => b.TweakId.StartsWith("service.start.", StringComparison.Ordinal)
        && b.Entries.FirstOrDefault()?.Original.Data is nameof(ServiceStart.Automatic) or nameof(ServiceStart.AutomaticDelayed);

    /// <summary>The page of Windows Settings with the switch for apps that come back.</summary>
    [RelayCommand]
    private void OpenRestartApps()
    {
        try
        {
            if (DeElevatedLauncher.Open(RestartApps.SettingsPage, null, _services.Elevation) != DeElevatedLauncher.Path.Failed) return;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Warn("startup", $"{RestartApps.SettingsPage}: {ex.Message}");
        }
        Owner.ShowResult(Loc.Instance.Format("Result_Error", RestartApps.SettingsPage), Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    // ---- VirusTotal, the snapshot and the export: the menu "More" of this page and of Services ----

    /// <summary>The one check for all tables, here and on the page Services.</summary>
    public VirusTotalCheck VirusTotal { get; }

    /// <summary>What the last snapshot, comparison or export said.</summary>
    [ObservableProperty] private string _snapshotText = "";

    [ObservableProperty] private bool _hasComparison;

    private bool _compareAfterLoad;

    /// <summary>The keys of the entries that are new or changed since the snapshot; empty without a comparison.</summary>
    internal IReadOnlySet<string> NewKeys { get; private set; } = new HashSet<string>();

    /// <summary>A comparison was made or taken back: the tables of the page Services mark their rows by it too.</summary>
    internal event EventHandler? Compared;

    /// <summary>Where the snapshot is kept; tests give their own.</summary>
    internal string SnapshotFile { get; init; } = StartupSnapshot.DefaultFile;

    /// <summary>The whole list is there: from the page Services it may not have been read yet, and half a list would replace a good snapshot.</summary>
    private async Task<bool> HasListAsync()
    {
        if (_all.Count == 0 && !IsLoading) await EnsureLoadedAsync();
        if (!IsLoading && _all.Count > 0) return true;
        SnapshotText = Loc.Instance["Startup_SnapshotWait"];
        return false;
    }

    /// <summary>Saves the current list, so a later comparison shows what an installer or update added.</summary>
    [RelayCommand]
    private async Task SaveSnapshotAsync()
    {
        if (!await HasListAsync()) return;
        var entries = _all.Select(r => r.Entry).ToList();
        try
        {
            await Task.Run(() => StartupSnapshot.Save(SnapshotFile, StartupSnapshot.Take(entries, DateTimeOffset.Now)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SnapshotText = Loc.Instance.Format("Result_Error", ex.Message);
            return;
        }
        _compareAfterLoad = false;
        HasComparison = false;
        MarkNew(new HashSet<string>());
        SnapshotText = Loc.Instance.Format("Startup_SnapshotSaved", entries.Count);
    }

    [RelayCommand]
    private async Task CompareSnapshotAsync()
    {
        if (!await HasListAsync()) return;
        if (await Task.Run(() => StartupSnapshot.Load(SnapshotFile)) is not { } snapshot)
        {
            SnapshotText = Loc.Instance["Startup_NoSnapshot"];
            return;
        }
        _compareAfterLoad = true;
        ShowComparison(StartupSnapshot.Compare(snapshot, _all.Select(r => r.Entry)));
    }

    /// <summary>How many entries the comparison names; the rest is a number.</summary>
    private const int Named = 10;

    private void ShowComparison(SnapshotDiff diff)
    {
        var text = new List<string> { Loc.Instance.Format("Startup_SnapshotDiff", DateText.DateAndClock(diff.TakenAt.LocalDateTime), diff.NewKeys.Count, diff.Removed.Count) };
        // With the section each is in: the new one can be a task, while the programs are open.
        if (_all.Where(r => diff.NewKeys.Contains(r.Entry.Key)).ToList() is { Count: > 0 } added)
            text.Add(Loc.Instance.Format("Start_SnapshotNew", Names(added.Select(r => $"{r.DisplayName} ({TabName(r.Tab)})"), added.Count)));
        if (diff.Removed.Count > 0) text.Add(Loc.Instance.Format("Startup_SnapshotRemoved", Names(diff.Removed.Select(e => e.Name), diff.Removed.Count)));
        SnapshotText = string.Join("\n", text);
        HasComparison = true;
        MarkNew(diff.NewKeys);

        static string Names(IEnumerable<string> names, int count) => string.Join(", ", names.Take(Named)) + (count > Named ? $" (+{count - Named})" : "");
    }

    private void MarkNew(IReadOnlySet<string> keys)
    {
        NewKeys = keys;
        foreach (var r in _all) r.IsNew = keys.Contains(r.Entry.Key);
        foreach (var table in Tables) table.Refresh(fill: true);
        Compared?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Saves every entry (not only the filtered ones) as a CSV file, in the UI language.</summary>
    [RelayCommand]
    private async Task ExportListAsync()
    {
        if (!await HasListAsync()) return;
        var name = $"Tunero-Startup-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}.csv";
        if (Owner.PickSaveFile(name, Loc.Instance["Startup_ExportFileType"], ".csv") is not { } path) return;
        // The state of the switch, also after a change on this page; the signature in words, also Not signed.
        var rows = _all.Select(r => new StartupExportRow(r.Name, r.KindText,
            r.Entry.Enabled is null ? Loc.Instance["Startup_ReadOnly"] : r.IsOn ? Loc.Instance["Startup_ExportOn"] : Loc.Instance["Startup_ExportOff"],
            r.PublisherText, r.ExportSignatureText, r.Command, r.Entry.ImagePath, r.Location)).ToList();
        string[] headers = [.. Loc.Instance["Startup_ExportHeaders"].Split('|')];
        try
        {
            var csv = StartupExport.ToCsv(rows, headers, StartupExport.SeparatorFor(Loc.Regional));
            await Task.Run(() => SafeDelete.WriteReplacing(path, csv, byteOrderMark: true));
            Owner.ShowResult(Loc.Instance.Format("Startup_Exported", rows.Count, Path.GetFileName(path)), Wpf.Ui.Controls.InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Owner.ShowResult(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message),
                Wpf.Ui.Controls.InfoBarSeverity.Error);
        }
    }
}
