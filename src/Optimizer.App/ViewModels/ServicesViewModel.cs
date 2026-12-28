using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Platform;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>Every service and every scheduled task of this PC, each in a table: whatever starts them, and whether they are on or off.</summary>
public sealed class ServicesViewModel : PageViewModel, IServiceStartPage, IStartPage
{
    private readonly AppServices _services;
    private readonly ChangeRunner _runner;
    private readonly StartupViewModel? _startup;

    /// <param name="startup">The other page of the place: one VirusTotal check, one snapshot and one export for both.</param>
    public ServicesViewModel(IPageHost owner, AppServices services, ChangeRunner runner, StartupViewModel? startup = null) : base(owner)
    {
        (_services, _runner, _startup) = (services, runner, startup);
        VirusTotal = startup?.VirusTotal ?? new VirusTotalCheck(owner);
        VirusTotal.Found += (path, result) =>
        {
            if (VirusTotalCheck.IsAboutFile(result)) _lookedUp = new Dictionary<string, VirusTotalResult>(_lookedUp, StringComparer.OrdinalIgnoreCase) { [path] = result };
            foreach (var table in Tables)
            {
                foreach (var line in table.Lines.Where(l => string.Equals(l.Row.File, path, StringComparison.OrdinalIgnoreCase))) line.Row.ShowVirusTotal(result, Lang);
                table.VirusTotalFound(path);
            }
        };
        ServiceTable = new StartTable(StartupTab.Services, owner, services, this);
        TaskTable = new StartTable(StartupTab.Tasks, owner, services, this);
        if (startup is null) return;
        startup.Compared += (_, _) =>
        {
            _newKeys = startup.NewKeys;
            foreach (var table in Tables)
            {
                foreach (var line in table.Lines) line.Row.IsNew = IsNew(line.Key);
                table.Refresh(fill: true);
            }
        };
    }

    protected override IReadOnlyList<Page> ShownOn => [Page.Services];

    protected override bool AffectedBy(TweakDefinition? change) => StartupViewModel.ChangesStart(change);

    /// <summary>The tabs of the page.</summary>
    public const int TabServices = 0, TabTasks = 1;

    public StartTable ServiceTable { get; }
    public StartTable TaskTable { get; }

    internal IReadOnlyList<StartTable> Tables => [ServiceTable, TaskTable];

    public VirusTotalCheck VirusTotal { get; }

    /// <summary>What a comparison with the snapshot found new, on the page Startup.</summary>
    private IReadOnlySet<string> _newKeys = new HashSet<string>();

    /// <summary>A task counts as new too when one of its further actions is ("task:\Path#2").</summary>
    private bool IsNew(string key) => _newKeys.Contains(key) || _newKeys.Any(k => k.StartsWith(key + "#", StringComparison.OrdinalIgnoreCase));

    // ---- reading ----

    private IReadOnlyList<ServiceRow>? _serviceRows;
    private IReadOnlyList<TaskRow> _taskRows = [];

    /// <summary>What the last check said about each task, by its path; kept for the session, so a new read shows it at once.</summary>
    private IReadOnlyDictionary<string, TaskCheck> _taskChecks = new Dictionary<string, TaskCheck>();

    /// <summary>Who signed the services' files, as far as it was read in this session.</summary>
    private Dictionary<string, SignatureInfo> _signatures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>This PC's services: WMI for state and paths, the start types through the context. A row that brings its signature is not checked again; tests give their own list.</summary>
    internal Func<IReadOnlyList<ServiceRow>> ReadServices
    {
        get => field ?? (() => ServiceManager.List(_services.Context.Services, CatalogData.Current.Services));
        init;
    }

    /// <summary>Who signed a file (the verifier remembers the files); tests give their own.</summary>
    internal Func<string?, SignatureInfo> VerifySignature { get; init; } = SignatureVerifier.VerifyRemembered;

    /// <summary>The company a file names in its details; tests give their own.</summary>
    internal Func<string?, string?> ReadCompany { get; init; } = StartupScanner.FileCompany;

    /// <summary>The accounts whose tasks need them in the title, by SID (<see cref="TaskTitles.Accounts"/>).</summary>
    private IReadOnlyDictionary<string, string> _accounts = new Dictionary<string, string>();

    /// <summary>"PC\Anna" for an account's SID; tests give their own.</summary>
    internal Func<string, string?> AccountName { get; init; } = Optimizer.Core.Platform.ElevationInfo.AccountName;

    /// <summary>By file, for the services whose certificate does not say who made them.</summary>
    private Dictionary<string, string?> _companies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What VirusTotal said in this session, by file, as of the last read: a row that is built again shows it.</summary>
    private IReadOnlyDictionary<string, VirusTotalResult> _lookedUp = new Dictionary<string, VirusTotalResult>(StringComparer.OrdinalIgnoreCase);

    private T ShowLookup<T>(T row) where T : IStartRow
    {
        if (row.File is { } file && _lookedUp.GetValueOrDefault(file) is { } result) row.ShowVirusTotal(result, Lang);
        return row;
    }

    /// <summary>
    /// How the services start and which tasks are on: the Services console and Task Scheduler change them too. Not whether a service
    /// runs: Windows starts and stops them all the time, and the list would be read again at each return.
    /// </summary>
    protected override Func<bool> OutsideCheck()
    {
        var services = (_serviceRows ?? []).Select(r => (r.Name, r.Start)).ToHashSet();
        var tasks = _taskRows.Select(t => (t.Path, t.Task.Enabled)).ToHashSet();
        return () =>
        {
            _services.Context.Tasks.ForgetList();
            return !services.SetEquals(ReadServices().Select(r => (r.Name, r.Start))) || !tasks.SetEquals(_services.Context.Tasks.List().Select(t => (t.Path, t.Enabled)));
        };
    }

    /// <summary>The names and states first, then who signed the files: a line stays where it is when its signature arrives.</summary>
    protected override async Task LoadAsync()
    {
        WatchExpertMode();
        var known = _signatures;
        var services = await Task.Run(() => ReadServices().Select(r => r.Signature is null && r.File is { } file && known.TryGetValue(file, out var signature) ? r with { Signature = signature } : r).ToList());
        _serviceRows = services;
        _lookedUp = await Task.Run(VirusTotal.AllKnown);
        _services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.Service, services.Select(r => ("Services", r.Name, r.DisplayName, r.Description ?? r.Name)));
        ShowServices(checking: services.Any(r => r.Signature is null), keepOrder: false);

        if (ReadsAgain) _services.Context.Tasks.ForgetList();
        var scanner = new StartupScanner(_services.Context.Registry, _services.Context.Tasks, _services.ProfilePath);
        (var tasks, _accounts) = await Task.Run(() =>
        {
            var list = TaskRow.List(_services.Context.Tasks, scanner);
            return (list, TaskTitles.Accounts(list.Select(t => t.Path), AccountName));
        });
        _taskRows = tasks;
        _services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.ScheduledTask, tasks.Select(t => ("Services", t.Path, t.Path.TrimStart('\\'), t.Task.Command ?? "")));
        ShowTasks(checking: tasks.Any(t => !_taskChecks.ContainsKey(t.Path)), keepOrder: false);

        var (rows, checks, companies) = await Task.Run(() =>
        {
            var checkedRows = services.AsParallel().AsOrdered().WithDegreeOfParallelism(SignatureVerifier.Parallelism).Select(r => r with { Signature = VerifySignature(r.File) }).ToList();
            var taskChecks = tasks.AsParallel().WithDegreeOfParallelism(SignatureVerifier.Parallelism).Select(t => (t.Path, Check: CheckTask(t.Task, t.Actions, VerifySignature)))
                .GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Check, StringComparer.OrdinalIgnoreCase);
            SignatureVerifier.SaveRemembered();
            var companies = checkedRows.Where(r => r is { File: not null, Signature.IsDriverSigning: true }).Select(r => r.File!).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(f => f, f => ReadCompany(f), StringComparer.OrdinalIgnoreCase);
            return (checkedRows, taskChecks, companies);
        });
        (_serviceRows, _taskChecks, _companies) = (rows, checks, companies);
        _signatures = rows.Where(r => r is { File: not null, Signature: not null }).GroupBy(r => r.File!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Signature!, StringComparer.OrdinalIgnoreCase);
        ShowServices(checking: false, keepOrder: true);
        ShowTasks(checking: false, keepOrder: true);
    }

    /// <summary>
    /// What a task runs and who signed it, read once per load in the background (the verifier caches the files).
    /// <paramref name="UserOwnClass"/>: a COM handler the signed-in user's own registration replaces (<see cref="StartupScanner.TaskAction"/>).
    /// </summary>
    internal sealed record TaskCheck(string? Command, string? Image, SignatureInfo Signature, bool RunsScriptHost, bool UserOwnClass = false)
    {
        /// <summary>What Tunero knows about the program the task runs.</summary>
        public StartupProgram? Program { get; init; }
    }

    /// <summary>
    /// The check a task's row shows: every action is checked, as the Startup page lists each on its own, and the first one
    /// that needs a look decides (not signed by Microsoft, a script host, or a COM handler the user's own registration
    /// replaces), so a second program cannot hide behind a signed first one. When all are Windows' own, the first action's.
    /// </summary>
    internal static TaskCheck CheckTask(ScheduledTaskInfo t, IReadOnlyList<StartupScanner.TaskAction> actions, Func<string?, SignatureInfo> verify)
    {
        TaskCheck? first = null;
        foreach (var a in actions)
        {
            var check = new TaskCheck(a.Command, a.Image, verify(a.Image), CommandLine.RunsUnverifiedScript(a.Command, PathExpander.Machine.Expand), a.UserOwnClass);
            check = check with { Program = CatalogData.Current.StartupPrograms.Find(check.Signature, a.Image, t.Path) };
            first ??= check;
            if (!StartupRow.IsWindowsTaskFile(check.Signature.IsMicrosoft, check.Signature.Status, t.Path) || check.RunsScriptHost || check.UserOwnClass)
                return check;
        }
        return first ?? new TaskCheck(null, null, verify(null), false);
    }

    private bool _watchingExpertMode;

    /// <summary>Expert mode turned on or off in Settings: what can be chosen follows, from the services and tasks already read.</summary>
    private void WatchExpertMode()
    {
        if (_watchingExpertMode || Owner is not System.ComponentModel.INotifyPropertyChanged host) return;
        _watchingExpertMode = true;
        host.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(IPageHost.ExpertMode) || _serviceRows is null) return;
            ShowServices(ServiceTable.IsChecking, keepOrder: true);
            foreach (var row in TaskTable.Lines.Select(l => l.Row).OfType<StartupRow>()) row.SetExpertMode(Owner.ExpertMode);
            TaskTable.Refresh();
        };
    }

    // A language switch builds the rows from the services and tasks already read.
    protected override Task RelabelAsync()
    {
        if (_serviceRows is null) return LoadAsync();
        ShowServices(checking: false, keepOrder: false);
        ShowTasks(checking: false, keepOrder: false);
        return Task.CompletedTask;
    }

    private void ShowServices(bool checking, bool keepOrder) => ServiceTable.Show((_serviceRows ?? []).Select(NewRow), checking, keepOrder);

    private ServiceRowVm NewRow(ServiceRow row)
    {
        var made = new ServiceRowVm(row, Lang, this, Owner.ExpertMode) { Company = row.File is { } file ? _companies.GetValueOrDefault(file) : null };
        made.IsNew = IsNew(made.Key);
        return ShowLookup(made);
    }

    /// <summary>A task switched on this page: the list the rows are built from follows, so another language shows the new state.</summary>
    private void TaskSwitched(string path, bool enabled)
    {
        _taskRows = [.. _taskRows.Select(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase) ? t with { Task = t.Task with { Enabled = enabled } } : t)];
        TaskTable.Refresh();
    }

    private void ShowTasks(bool checking, bool keepOrder)
    {
        var lang = Lang;
        var names = TaskTitles.ForTasks(_taskRows.Select(t => t.Path), _accounts);
        TaskTable.Show(_taskRows.Select(t =>
        {
            var check = _taskChecks.GetValueOrDefault(t.Path);
            // The action that needs a look (CheckTask), which is the first one when none does. Full command with arguments:
            // rundll32 resolves to its DLL, and script hosts are judged by what they run.
            var entry = new StartupEntry(StartupKind.LogonTask, t.Path.TrimStart('\\'), check is null ? t.Runs : check.Command, check is null ? t.Actions.FirstOrDefault()?.Image : check.Image,
                t.Path, Hive.Machine, t.Task.Enabled, $"task:{t.Path}")
            {
                Target = t.Path,
                StartsWithWindows = t.Task.AtLogon || t.Task.AtBoot,
                AtBootOnly = t.Task.AtBoot && !t.Task.AtLogon,
                Suspicious = check?.UserOwnClass == true,
            };
            var row = new StartupRow(entry, lang, _services, _runner, on => TaskSwitched(t.Path, on), Owner.ExpertMode) { OwnChange = OwnChange, Task = t };
            row.ShowTitle(names[t.Path]);
            row.IsNew = IsNew(entry.Key);
            if (check is not null) row.SetSignature(check.Signature, check.RunsScriptHost, lang, program: check.Program);
            return ShowLookup(row);
        }), checking, keepOrder);
    }

    IStartRow IStartPage.WithSignature(IStartRow row, SignatureInfo signature)
    {
        if (row is ServiceRowVm service)
        {
            var now = service.Row with { Signature = signature };
            _serviceRows = [.. (_serviceRows ?? []).Select(r => ReferenceEquals(r, service.Row) ? now : r)];
            return NewRow(now);
        }
        if (row is StartupRow task) task.SetSignature(signature, task.Entry.RunsScriptHost, Lang, program: CatalogData.Current.StartupPrograms.Find(signature, task.Entry.ImagePath, task.Entry.Target));
        return row;
    }

    Task IStartPage.ReloadAsync() => ReloadAsync();

    IDisposable IStartPage.OwnChange() => OwnChange();

    void IStartPage.OpenSettings() => _startup?.OpenSettings();

    public async Task<bool> ChangeStartAsync(ServiceRowVm row, ServiceStart start)
    {
        // The list is read once, after all of it: the change undone first and the new one belong together.
        bool changed;
        using (OwnChange()) changed = await new ServiceStartChanges(Owner, _services, _runner).ChangeAsync(row.Row, start);
        if (changed) await ReloadAsync();
        return changed;
    }
}
