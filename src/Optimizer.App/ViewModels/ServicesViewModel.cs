using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed record StartOption(ServiceStart Start, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;
}

public sealed partial class ServiceRowVm : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => DisplayName;

    private readonly IServiceStartPage _page;
    private bool _suppress;

    /// <param name="allowRisky">Expert mode is on: Windows' own services that are not protected can get every start type.</param>
    public ServiceRowVm(ServiceRow row, string lang, IServiceStartPage page, bool allowRisky = false)
    {
        _page = page;
        Row = row;
        var edit = row.EditWhen(allowRisky);
        CanEdit = edit == ServiceEdit.Full;
        // Why a protected service stays as it is, else what the catalog knows about it.
        Note = row.Protection?.Text(lang) ?? WithoutName(row.Note?.Text(lang), row.DisplayName);
        // A description that only repeats the name ("ChatGPT") adds nothing under it.
        Description = string.Equals(row.Description?.Trim(), row.DisplayName.Trim(), StringComparison.CurrentCultureIgnoreCase) ? null : row.Description;
        StateText = Loc.Instance[row.Running ? "Svc_Running" : "Svc_Stopped"];
        Publisher = StartupRow.PublisherName(row.Signature) ?? "";
        MetaText = string.Join(", ", new[] { row.Name, StateText, Publisher }.Where(x => x.Length > 0));
        // The state starts this line (the service's name is left out), so it takes the capital letter: "Running, Valve Corp.".
        var state = StartupRow.Capital(StateText);
        SimpleMetaText = string.Join(", ", new[] { state, Publisher }.Where(x => x.Length > 0));
        CanSetManual = edit == ServiceEdit.ManualOnly && row.Start != ServiceStart.Manual;
        // Every row shows its start type in the same combo box, so the column reads the same all the way down: all four
        // start types, the current one and Manual for a Windows service the app explains, or only the current one
        // (disabled, with a lock) when there is nothing to choose. Choosing goes through the same confirmation.
        Options = CanEdit || CanSetManual ? row.Choices(allowRisky).Select(s => Opt(s, lang)).ToList() : [];
        LockTip = row.Protection is not null ? Note! : Loc.Instance[edit == ServiceEdit.ReadOnly ? "Svc_LockTipExpert" : "Svc_LockTipManual"];
        if (row.Start is { } current && Options.All(o => o.Start != current)) Options = [Opt(current, lang), .. Options];
        _selected = Options.FirstOrDefault(o => o.Start == row.Start);
        EditText = edit switch
        {
            ServiceEdit.ReadOnly => Loc.Instance[row.Protection is not null ? "Svc_ReadOnly" : "Startup_NeedsExpert"],
            // A service already on Manual says so: its disabled box with the lock would otherwise look broken.
            ServiceEdit.ManualOnly when !CanSetManual => Loc.Instance["Svc_AlreadyManual"],
            // A warning only when there is something to choose.
            _ => row.Note?.Mode == ServiceMode.Warn ? Loc.Instance["Svc_Warn"] : null,
        };
    }

    private static StartOption Opt(ServiceStart s, string lang) => new(s, Labels.Current.Get(lang, $"serviceStart.{s}"));

    /// <summary>
    /// The catalog's note without the service's name in front: the notes start with the English or German name
    /// ("Bluetooth-Unterstützungsdienst: für Bluetooth-Controller"), which the row's title already shows when Windows has
    /// the app's language. The names are compared without case, spaces and hyphens, since the catalog and Windows do not
    /// always write them alike ("Xbox Live-Authentifizierungs-Manager", "Xbox Live Authentifizierungs-Manager"). The rest
    /// starts with a capital letter, as the note's own sentences do.
    /// </summary>
    internal static string? WithoutName(string? note, string displayName)
    {
        var name = Plain(displayName);
        if (note is null || name.Length == 0) return note;
        for (var colon = note.IndexOf(':'); colon > 0; colon = note.IndexOf(':', colon + 1))
        {
            if (Plain(note[..colon]) != name) continue;
            var rest = note[(colon + 1)..].TrimStart();
            return rest.Length == 0 ? note : char.ToUpper(rest[0], System.Globalization.CultureInfo.CurrentCulture) + rest[1..];
        }
        return note;

        static string Plain(string s) =>
            new(s.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '‐' && c != '‑').Select(char.ToLowerInvariant).ToArray());
    }

    public ServiceRow Row { get; }

    /// <summary>The program's own icon; most of Windows' services run in a shared host without one and keep the neutral symbol.</summary>
    public IconFile? Icon => IconFile.Of(Row.File);

    public string Name => Row.Name;
    public string DisplayName => Row.DisplayName;
    public string? Description { get; }
    public string? Note { get; }
    public string StateText { get; }
    public string Publisher { get; }

    /// <summary>Service name, state and publisher (Technical details).</summary>
    public string MetaText { get; }

    /// <summary>The same line in the simple view: state and publisher, without the service's internal name.</summary>
    public string SimpleMetaText { get; }

    public string? EditText { get; }
    public IReadOnlyList<StartOption> Options { get; }
    public bool CanEdit { get; }

    /// <summary>A Windows service the app explains: the only change offered is Manual.</summary>
    public bool CanSetManual { get; }

    /// <summary>Nothing to choose: the start type in a disabled combo box with a lock, and why in its tooltip.</summary>
    public bool IsLocked => !CanEdit && !CanSetManual;

    public bool CanChoose => !IsLocked;

    public string LockTip { get; }

    /// <summary>The lock's reason as the tooltip of a locked row; rows with a choice have none.</summary>
    public string? LockTipShown => IsLocked ? LockTip : null;

    /// <summary>"Start type of Print Spooler": what a screen reader says for the combo box.</summary>
    public string StartTypeLabel => Loc.Instance.Format("Svc_StartTypeName", DisplayName);

    [ObservableProperty] private StartOption? _selected;

    partial void OnSelectedChanged(StartOption? oldValue, StartOption? newValue)
    {
        if (_suppress || newValue is null || newValue.Start == Row.Start) return;
        ChangeAsync(oldValue, newValue).Forget("service start type");
    }

    private async Task ChangeAsync(StartOption? oldValue, StartOption newValue)
    {
        // Not inside the combo box's selection change: the confirmation dialog opens from here, and setting the selection
        // back after a cancel would otherwise happen while the combo box is still changing it.
        await Task.Yield();
        var written = false;
        try
        {
            written = await _page.ChangeStartAsync(this, newValue.Start);
        }
        finally
        {
            // Cancelled or failed (also by an exception): show the real start type again, not one that was never written.
            if (!written)
            {
                _suppress = true;
                Selected = oldValue;
                _suppress = false;
            }
        }
    }
}

public sealed partial class ServicesViewModel(IPageHost owner, AppServices services, ChangeRunner runner) : PageViewModel(owner), IServiceStartPage
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Services];

    protected override bool AffectedBy(TweakDefinition? change) => StartupViewModel.ChangesStart(change);

    private List<ServiceRowVm> _all = [];

    public ObservableCollection<ServiceRowVm> Rows { get; } = [];
    public ObservableCollection<StartupRow> Tasks { get; } = [];

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _showWindowsServices;
    [ObservableProperty] private bool _showMicrosoftTasks;

    /// <summary>Scheduled tasks tab: words in the task's path or command.</summary>
    [ObservableProperty] private string _taskSearch = "";

    /// <summary>The More options menu of the task rows, as on the Startup page: show the file, copy the path, delete the task.</summary>
    public StartupEntryActions EntryActions => _entryActions ??= new StartupEntryActions(Owner, services, runner, ReloadAsync);

    private StartupEntryActions? _entryActions;

    /// <summary>The services or tasks were read but the search and filters leave none: the page says so.</summary>
    public bool RowsNoMatch => _all.Count > 0 && Rows.Count == 0;

    public bool TasksNoMatch => _taskList.Count > 0 && Tasks.Count == 0;

    /// <summary>What the search finds among Windows' own services and tasks while those are hidden ("Show matches outside the filters (2)"); null when nothing.</summary>
    [ObservableProperty] private string? _hiddenServiceMatches;

    [ObservableProperty] private string? _hiddenTaskMatches;

    [RelayCommand] private void ShowHiddenServiceMatches() => ShowWindowsServices = true;

    [RelayCommand] private void ShowHiddenTaskMatches() => ShowMicrosoftTasks = true;

    partial void OnTaskSearchChanged(string value) => FillTasks();

    partial void OnSearchChanged(string value) => Filter();
    partial void OnShowWindowsServicesChanged(bool value) => Filter();
    // The task list is kept: switching the filter shows or hides rows without reading every service and task again.
    partial void OnShowMicrosoftTasksChanged(bool value) => FillTasks();

    private IReadOnlyList<ScheduledTaskInfo> _taskList = [];

    private IReadOnlyList<ServiceRow>? _serviceRows;

    /// <summary>
    /// This PC's services (WMI for state and paths, the start types through the context) with the signatures of their
    /// files; tests give their own list.
    /// </summary>
    internal Func<IReadOnlyList<ServiceRow>> ReadServices { get; init; } = () =>
    {
        var list = ServiceManager.List(services.Context.Services, CatalogData.Current.Services);
        // The signature decides whose a service is where the catalog does not say it.
        var rows = list.AsParallel().AsOrdered().WithDegreeOfParallelism(SignatureVerifier.Parallelism)
            .Select(r => r with { Signature = SignatureVerifier.VerifyRemembered(r.File) }).ToList();
        SignatureVerifier.SaveRemembered();
        return rows;
    };

    /// <summary>Who signed a task's file (the verifier caches the files); tests give their own.</summary>
    internal Func<string?, SignatureInfo> VerifySignature { get; init; } = SignatureVerifier.VerifyRemembered;

    protected override async Task LoadAsync()
    {
        WatchExpertMode();
        _serviceRows = await Task.Run(ReadServices);
        ShowServices(_serviceRows);

        _taskList = await Task.Run(() => services.Context.Tasks.List());
        _taskChecks = null;
        services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.ScheduledTask,
            _taskList.Select(t => ("Services", t.Path, t.Path.TrimStart('\\'), t.Command ?? "")));
        FillTasks();
        _taskChecks = await Task.Run(() => CheckTasks(_taskList));
        FillTasks();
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
    /// Until the signatures are read, Windows' own tasks are told by their folder (\Microsoft\); after that by the rule
    /// of the Startup page (<see cref="StartupRow.IsPlainMicrosoft"/>), so both pages hide the same tasks: a Windows task
    /// in the root folder too, and not a task another program put below \Microsoft\.
    /// </summary>
    private IReadOnlyDictionary<string, TaskCheck>? _taskChecks;

    private Dictionary<string, TaskCheck> CheckTasks(IReadOnlyList<ScheduledTaskInfo> tasks)
    {
        var scanner = new StartupScanner(services.Context.Registry, services.Context.Tasks, services.ProfilePath);
        var verify = VerifySignature;
        var checks = tasks.AsParallel().WithDegreeOfParallelism(SignatureVerifier.Parallelism).Select(t => (t.Path, Check: CheckTask(t, scanner.TaskActions(t), verify)))
            .GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Check, StringComparer.OrdinalIgnoreCase);
        SignatureVerifier.SaveRemembered();
        return checks;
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
            if (e.PropertyName != nameof(IPageHost.ExpertMode) || _serviceRows is not { } rows) return;
            ShowServices(rows);
            FillTasks();
        };
    }

    // A language switch builds the rows from the services and tasks already read.
    protected override Task RelabelAsync()
    {
        if (_serviceRows is null) return LoadAsync();
        ShowServices(_serviceRows);
        FillTasks();
        return Task.CompletedTask;
    }

    private void ShowServices(IReadOnlyList<ServiceRow> rows)
    {
        var lang = Lang;
        _all = rows.OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(r => new ServiceRowVm(r, lang, this, Owner.ExpertMode)).ToList();
        services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.Service, _all.Select(r => ("Services", r.Name, r.DisplayName, r.Description ?? r.Name)));
        Filter();
    }

    /// <summary>A task switched on this page: the list the rows are built from follows, so a search or filter shows the new state.</summary>
    private void TaskSwitched(string path, bool enabled)
    {
        _taskList = _taskList.Select(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase) ? t with { Enabled = enabled } : t).ToList();
    }

    private void FillTasks()
    {
        var lang = Lang;
        var showMs = ShowMicrosoftTasks;
        var q = TaskSearch.Trim();
        // A task's program as the signed-in user's sign-in would start it (as the Startup page reads it).
        var userPaths = services.UserPaths;
        var checks = _taskChecks;
        var sameTitles = StartupRow.SameTitles(_taskList.Select(t => t.Path.TrimStart('\\')));
        var hidden = 0;
        Tasks.Clear();
        foreach (var t in _taskList.Where(t => q.Length == 0 || t.Path.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Command?.Contains(q, StringComparison.OrdinalIgnoreCase) == true
                                               || t.OtherActions?.Any(a => a.Command.Contains(q, StringComparison.OrdinalIgnoreCase)) == true)
                     .OrderBy(t => t.Path, StringComparer.OrdinalIgnoreCase))
        {
            var check = checks?.GetValueOrDefault(t.Path);
            if (!showMs && check is null && t.Path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase))
            {
                hidden++;
                continue;
            }
            // Full command with arguments: rundll32 resolves to its DLL, and script hosts are judged by what they run. Once
            // checked, the action that needs a look (CheckTask), which is the first one when none does.
            var command = check is null ? StartupScanner.TaskCommand(t.Command, t.Arguments) : check.Command;
            var entry = new StartupEntry(StartupKind.LogonTask, t.Path.TrimStart('\\'), command, check is null ? CommandLine.ImagePath(command, userPaths.Expand) : check.Image,
                t.Path, Hive.Machine, t.Enabled, $"task:{t.Path}")
            {
                Target = t.Path,
                // As the Startup page reads a task: the path is its location, the trigger the row's line (StartupRow.TriggerText).
                StartsWithWindows = t.AtLogon || t.AtBoot,
                AtBootOnly = t.AtBoot && !t.AtLogon,
                Suspicious = check?.UserOwnClass == true,
            };
            var path = t.Path;
            var row = new StartupRow(entry, lang, services, runner, on => TaskSwitched(path, on), Owner.ExpertMode) { OwnChange = OwnChange };
            if (sameTitles.Contains(entry.Name)) row.ShowFullName();
            if (check is not null)
            {
                row.SetSignature(check.Signature, check.RunsScriptHost, lang, program: check.Program);
                if (!showMs && row.IsPlainMicrosoft)
                {
                    hidden++;
                    continue;
                }
            }
            Tasks.Add(row);
        }
        HiddenTaskMatches = q.Length > 0 && hidden > 0 ? Loc.Instance.Format("List_HiddenMatches", hidden) : null;
        OnPropertyChanged(nameof(TasksNoMatch));
    }

    private void Filter()
    {
        var q = Search.Trim();
        var matches = _all.Where(r => q.Length == 0 || r.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        Rows.Clear();
        foreach (var r in matches.Where(r => ShowWindowsServices || r.Row.Edit != ServiceEdit.ReadOnly)) Rows.Add(r);
        HiddenServiceMatches = q.Length > 0 && matches.Count > Rows.Count ? Loc.Instance.Format("List_HiddenMatches", matches.Count - Rows.Count) : null;
        OnPropertyChanged(nameof(RowsNoMatch));
    }

    public async Task<bool> ChangeStartAsync(ServiceRowVm row, ServiceStart start)
    {
        // The list is read once, after all of it: the change undone first and the new one belong together.
        bool changed;
        using (OwnChange()) changed = await new ServiceStartChanges(Owner, services, runner).ChangeAsync(row.Row, start);
        if (changed) await ReloadAsync();
        return changed;
    }
}
