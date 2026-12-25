using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;

namespace Optimizer.App.ViewModels;

/// <summary>One reading in a component's full list. Its texts change in place on every read: no row is built again.</summary>
public sealed partial class SensorRow(string name) : ObservableObject
{
    public string Name { get; } = name;
    [ObservableProperty] private string _value = "";
    [ObservableProperty] private string _peak = "";

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Name}: {Value}";
}

/// <summary>The readings of one kind (temperatures, load, ...) of a component, under a heading in its full list.</summary>
public sealed record SensorSection(string Title, IReadOnlyList<SensorRow> Rows);

/// <summary>
/// A component's headline value of one kind: the hottest temperature, the total load, the fastest core clock, the
/// first power reading, the fastest fan. Which sensor that is can change from read to read; the tile names it.
/// </summary>
public sealed partial class SensorTile(string type, string title) : ObservableObject
{
    public string Type { get; } = type;
    public string Title { get; } = title;
    [ObservableProperty] private string _value = "";
    [ObservableProperty] private string _unit = "";
    [ObservableProperty] private string _source = "";
    [ObservableProperty] private string _peak = "";

    /// <summary>The value of the last two minutes, the newest last; NaN where nothing was read. A new list on every read.</summary>
    [ObservableProperty] private IReadOnlyList<double> _history = [];

    /// <summary>
    /// The graph's scale never zooms in on a small change: load from 0 to 100 %, temperature from 20 to 110 °C, the others
    /// from 0 to the highest value since the readings were switched on.
    /// </summary>
    [ObservableProperty] private double _scaleMax = type switch { "Load" => 100, "Temperature" => 110, _ => 1 };

    public double ScaleMin { get; } = type == "Temperature" ? 20 : 0;

    /// <param name="missed">Readings that did not take place since the last one (the page was not open).</param>
    public void Add(double value, double? peak, int missed)
    {
        if (Type is not ("Load" or "Temperature")) ScaleMax = Math.Max(ScaleMax, Math.Max(value, peak ?? 0));
        var gap = History.Count == 0 ? 0 : Math.Min(missed, Views.Sparkline.Points);
        History = [.. History.Concat(Enumerable.Repeat(double.NaN, gap)).Append(value).TakeLast(Views.Sparkline.Points)];
    }

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Title}: {Value} {Unit}, {Source}";
}

/// <summary>
/// One component (processor, graphics card, drive, ...): headline tiles, the programs using it and, folded, every
/// reading and every program.
/// </summary>
public sealed partial class SensorGroup(string id, string name, string kind, Wpf.Ui.Controls.SymbolRegular icon,
    IReadOnlyList<SensorTile> tiles, IReadOnlyList<SensorSection> sections, string allTitle) : ObservableObject
{
    /// <summary>The library's identifier of the component: keeps the full list open when the cards are built again.</summary>
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Kind { get; } = kind;
    public Wpf.Ui.Controls.SymbolRegular Icon { get; } = icon;
    public IReadOnlyList<SensorTile> Tiles { get; } = tiles;
    public IReadOnlyList<SensorSection> Sections { get; } = sections;
    [ObservableProperty] private string _allTitle = allTitle;
    [ObservableProperty] private bool _isExpanded;

    /// <summary>The library's hardware type (Cpu, GpuNvidia, Storage, ...).</summary>
    public string HardwareType { get; init; } = "";

    /// <summary>The programs using this component; null for components without such a list (mainboard, battery).</summary>
    public ActivityList? Activity { get; init; }

    /// <summary>False while the program list cannot be read for this component (no GPU engine counters).</summary>
    [ObservableProperty] private bool _showsActivity = true;

    /// <summary>
    /// What a screen reader adds to the name on the header: the tiles and the busiest programs as one text. It changes with
    /// every read and is spoken only when somebody comes to the header or asks for it.
    /// </summary>
    [ObservableProperty] private string _spokenText = "";

    public void UpdateSpokenText()
    {
        var parts = Tiles.Where(t => t.Value.Length > 0).Select(t => $"{t.Title} {t.Value} {t.Unit}{(t.Peak.Length > 0 ? ", " + t.Peak : "")}.").ToList();
        if (ShowsActivity && Activity is { Top.Count: > 0 } activity)
            parts.Add($"{Loc.Instance["Activity_UsingNow"]}: {string.Join(", ", activity.Top.Select(r => $"{r.Name} {r.Now}"))}.");
        SpokenText = string.Join(" ", parts);
    }

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;
}

/// <summary>Performance: the live readings, the frame rate benchmark and the throttling check.</summary>
/// <param name="addPriorityRule">Opens the start priority rules with this exe name (Live readings' program details).</param>
/// <param name="processes">Runs PresentMon (<see cref="Benchmark"/>) and winget; null: the app's own runner (tests pass a fake).</param>
public sealed partial class PerformanceViewModel(IPageHost owner, IDialogs dialogs, Action<string>? addPriorityRule = null,
    Optimizer.Core.Actions.IProcessRunner? processes = null) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Performance];

    /// <summary>The frame rate benchmark's card.</summary>
    public BenchmarkViewModel Benchmark { get; init; } = new(owner, dialogs, processes);

    private Optimizer.Core.Actions.IProcessRunner ToolRunner => processes ?? Owner.Services.Context.Processes;

    private PlayCheckViewModel? _playCheck;

    /// <summary>"What limits my game". While it records it has the readers of the programs for itself, and the live readings pause.</summary>
    public PlayCheckViewModel PlayCheck => _playCheck ??= NewPlayCheck?.Invoke(Benchmark) ?? new PlayCheckViewModel(Owner, dialogs, Benchmark, PauseReadings, ContinueReadings, id => OpenCheck(id), id => IsCheckOpen(id)) { Names = ActivityNames };

    /// <summary>Tests build their own, with the readers and folders of a test.</summary>
    internal Func<BenchmarkViewModel, PlayCheckViewModel>? NewPlayCheck { get; init; }

    /// <summary>Shows the check with this id on its page.</summary>
    internal Action<string> OpenCheck { get; init; } = _ => { };

    /// <summary>Whether the last scan found something to do in the check with this id.</summary>
    internal Func<string, bool> IsCheckOpen { get; init; } = _ => false;

    /// <summary>The results of the scan, or what the user ignores of them, are others.</summary>
    internal void ResultsChanged() => _playCheck?.ResultsChanged();

    private void PauseReadings()
    {
        SlowNow.Leave();
        CloseActivity();
    }

    private void ContinueReadings()
    {
        if (SensorsOn && _sensors is not null && Owner.CurrentPage == Page.Performance) OpenActivityAsync().Forget("program activity");
    }

    /// <summary>winget installed an app of the catalog from this page (PawnIO): Install &amp; update shows it as installed.</summary>
    internal Action<string>? AppInstalled { get; init; }

    /// <summary>The conditions of a benchmark run come from the scan result: shown again after every scan.</summary>
    protected override bool UsesProfile => true;

    protected override void ProfileUpdated() => Benchmark.ShowRuns();

    private ISensorSource? _sensors;

    /// <summary>Opens the sensor library; tests give their own.</summary>
    internal Func<ISensorSource> OpenSensors { get; init; } = () => new Sensors();

    /// <summary>Whether the PawnIO driver is on this PC; tests give their own.</summary>
    internal Func<bool> PawnIoInstalled { get; init; } = () => Sensors.PawnIoInstalled;

    /// <summary>The winget that installs PawnIO; tests give their own.</summary>
    internal Func<string?> FindWinget { get; init; } = Winget.FindTrusted;

    private System.Windows.Threading.DispatcherTimer? _timer;
    public ObservableCollection<SensorGroup> SensorGroups { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SensorsButtonText))]
    private bool _sensorsOn;

    /// <summary>One button for on and off, so the keyboard focus stays on it.</summary>
    public string SensorsButtonText => Loc.Instance[SensorsOn ? "Sensors_Stop" : "Sensors_Start"];

    [RelayCommand] private void ToggleSensors() => SensorsOn = !SensorsOn;

    /// <summary>While the sensors open, or when they report nothing; empty once readings show.</summary>
    [ObservableProperty] private string _sensorsStatus = "";
    [ObservableProperty] private string _pawnIoText = "";
    [ObservableProperty] private bool _canInstallPawnIo;

    protected override async Task LoadAsync()
    {
        // First: the benchmark's list picks its last game, and the card then shows that game's result.
        _ = PlayCheck;
        await Benchmark.LoadAsync();
        await PlayCheck.LoadAsync();
        UpdatePawnIo(always: true);
        OnPropertyChanged(nameof(SensorsButtonText));
        ShowThrottle();
        SlowNow.Relabel();
    }

    // Sensors (opt-in)

    /// <summary>At exit: a recording ends, and the sensor library (and its driver) is closed, not left to the end of the process.</summary>
    public void CloseSensors()
    {
        _playCheck?.Close();
        Benchmark.Close();
        if (SensorsOn) SensorsOn = false;
    }

    partial void OnSensorsOnChanged(bool value)
    {
        if (value)
        {
            StartSensorsAsync().Forget("sensors");
        }
        else
        {
            _timer?.Stop();
            _timer = null;
            // A read still running keeps the library open; it is closed when that read ends.
            var open = _sensors;
            _sensors = null;
            if (!_readingSensors) CloseUnused(open);
            // "Slow right now" reads the same programs: it closes them when it ends.
            if (!SlowNow.IsRunning) ForgetActivity();
            _activityLists.Clear();
            SensorGroups.Clear();
            _sensorLayout = "";
            SensorsStatus = "";
            _announced = false;
        }
    }

    /// <summary>Closes a sensor library that neither the live readings nor a cooling test use any more.</summary>
    private void CloseUnused(ISensorSource? source)
    {
        if (source is not null && !ReferenceEquals(source, _sensors) && !ReferenceEquals(source, _testSensors)) source.Dispose();
    }

    // Programs per device (opened with the sensors; the disk trace runs only while the Performance page shows)

    private Optimizer.Core.Activity.ActivityModel? _activityModel;
    private ActivityConnection? _activityConnection;

    /// <summary>Developer aid (--activity-demo): fixed programs and one demo drive card instead of this PC's.</summary>
    private bool _activityDemo;

    public void UseActivityDemo() => _activityDemo = true;

    /// <summary>Developer aid (--select-program): selects a row of that name as a click would, on a drive card first.</summary>
    public void SelectProgram(string name)
    {
        foreach (var group in SensorGroups.OrderBy(g => g.Activity?.Kind == Optimizer.Core.Activity.DeviceKind.Drive ? 0 : 1))
            if (group.Activity?.Rows.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)) is { } row)
            {
                group.IsExpanded = true;
                group.Activity.Selected = row;
                return;
            }
    }

    private static readonly SensorReading[] DemoDrive =
    [
        new("/nvme/1", "Samsung SSD 990 PRO 2TB", "Storage", "Temperature", "Temperature", 52, 55),
        new("/nvme/1", "Samsung SSD 990 PRO 2TB", "Storage", "Total Activity", "Load", 80, 92),
        new("/nvme/1", "Samsung SSD 990 PRO 2TB", "Storage", "Read Activity", "Load", 78, 90),
        new("/nvme/1", "Samsung SSD 990 PRO 2TB", "Storage", "Write Activity", "Load", 6, 21),
    ];

    /// <summary>
    /// The page shows or hides: the disk trace and the GPU counters close when it hides, Since on carries over, and a benchmark
    /// that waits for its key gives the key back.
    /// </summary>
    public void PageShown(bool shown)
    {
        // PawnIO may have been installed on Install & update, or removed, since the page was last shown.
        if (shown && WasLoaded) UpdatePawnIo(always: false);
        Benchmark.PageShown(shown);
        PlayCheck.PageShown(shown);
        if (!shown)
        {
            SlowNow.Leave();
            LeaveThrottle();
            CloseActivity();
        }
        else if (SensorsOn && _sensors is not null) OpenActivityAsync().Forget("program activity");
    }

    private Task OpenActivityAsync()
    {
        if (PlayCheck.IsRecording) return Task.CompletedTask;
        _activityModel ??= new Optimizer.Core.Activity.ActivityModel(_activityDemo ? DemoActivitySources.Names() : ActivityNames(),
            Environment.ProcessorCount, TimeSpan.FromSeconds(30));
        if (_activityConnection is null)
        {
            var demo = _activityDemo;
            _activityConnection = new ActivityConnection(() => Task.Run(() => demo
                ? new DemoActivitySources()
                : (Optimizer.Core.Activity.IActivitySources)Optimizer.Core.Activity.NativeActivitySources.Open(DataPaths.ProcessIsElevated)));
            // Last resort: the disk trace session must never outlive the app (CloseSensors at exit closes it first).
            AppDomain.CurrentDomain.ProcessExit += (_, _) => CloseActivity();
        }
        return _activityConnection.OpenAsync();
    }

    private void CloseActivity() => _activityConnection?.Close();

    private void ForgetActivity()
    {
        CloseActivity();
        _activityModel = null;
    }

    private SlowNowViewModel? _slowNow;

    /// <summary>
    /// "Slow right now". It reads the programs through the page's own connection: two disk traces of one app must not meet.
    /// While it runs it does the reading for the program lists of the live readings too.
    /// </summary>
    public SlowNowViewModel SlowNow => _slowNow ??= new SlowNowViewModel(_activityActions ??= ActivityActions(), OpenActivityAsync, ReadActivity,
        shown: result =>
        {
            if (SensorsOn && result is not null) ShowActivity(result);
        },
        ended: () =>
        {
            if (!SensorsOn) ForgetActivity();
        });

    private ActivityActions? _activityActions;

    private Optimizer.Core.Activity.ActivityResult? ReadActivity() =>
        _activityModel is { } model ? _activityConnection?.Read(model) : null;

    /// <summary>What a program's details do on this PC: read its signature, end it, show it in Explorer, add a rule.</summary>
    private ActivityActions ActivityActions() => new(dialogs, Owner, Optimizer.Core.Activity.ProcessControl.End,
        p => ProgramDetails.Build(p, Optimizer.Core.Activity.ProcessSnapshotReader.IsCritical, Optimizer.Core.Startup.SignatureVerifier.Verify, Environment.ProcessId,
            canEnd: Optimizer.Core.Activity.ProcessControl.CanEnd),
        path => Owner.ShowInExplorer(path, Owner.Services.Elevation),
        exe => addPriorityRule?.Invoke(exe));

    private static Optimizer.Core.Activity.ProgramNames ActivityNames() => new(
        Optimizer.Core.Activity.ProcessSnapshotReader.ImagePath,
        path =>
        {
            try
            {
                return FileVersionInfo.GetVersionInfo(path).FileDescription;
            }
            catch (Exception)
            {
                return null;
            }
        },
        Optimizer.Core.Activity.ServiceHosts.Read,
        services => Loc.Instance.Format("Activity_ServiceHost", services.Count <= 3
            ? string.Join(", ", services)
            : Loc.Instance.Format("Activity_AndMore", string.Join(", ", services.Take(3)), services.Count - 3)));

    /// <summary>
    /// Opening the sensor library enumerates processor, board, drives, memory and battery and can take seconds: done off
    /// the UI thread. Switched off meanwhile: the copy that is not needed is closed.
    /// </summary>
    private async Task StartSensorsAsync()
    {
        ISensorSource opened;
        SensorsStatus = Loc.Instance["Sensors_Opening"];
        await _library.WaitAsync();
        try
        {
            // Switched off meanwhile, or off and on again: then the opening before this one brought the readings.
            if (!SensorsOn || _sensors is not null) return;
            // A cooling test has the library open already.
            opened = _testSensors ?? await Task.Run(OpenSensors);
            if (!SensorsOn)
            {
                await Task.Run(() => CloseUnused(opened));
                return;
            }
            _sensors = opened;
        }
        catch (Exception ex)
        {
            Owner.ShowResult(Loc.Instance.Format("Result_Error", ex.Message), Wpf.Ui.Controls.InfoBarSeverity.Error);
            SensorsOn = false;
            SensorsStatus = "";
            return;
        }
        finally
        {
            _library.Release();
        }
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = ReadingInterval };
        _timer.Tick += (_, _) => ReadSensorsAsync().Forget("sensor reading");
        _timer.Start();
        if (Owner.CurrentPage == Page.Performance) await OpenActivityAsync();
        ReadSensorsAsync().Forget("sensor reading");
    }

    private bool _readingSensors;

    /// <summary>One at a time: opening, reading and closing the library. Closing one copy also ends static parts another copy uses.</summary>
    private readonly SemaphoreSlim _library = new(1, 1);

    /// <summary>
    /// The library looks for the PawnIO driver only while it opens: once the driver is there it is closed and opened again,
    /// after an opening or a read that still runs.
    /// </summary>
    private async Task ReopenSensorsAsync()
    {
        await _library.WaitAsync();
        try
        {
            if (!SensorsOn) return;
            _timer?.Stop();
            _timer = null;
            if (_sensors is { } old)
            {
                _sensors = null;
                await Task.Run(() => CloseUnused(old));
            }
        }
        finally
        {
            _library.Release();
        }
        if (SensorsOn) await StartSensorsAsync();
    }

    /// <summary>
    /// One read at a time and only while the Performance page is open: a slow read (a sensor driver that hangs for a moment)
    /// is never overlapped by the next tick, and switching the sensors off during a read closes them after it.
    /// </summary>
    private async Task ReadSensorsAsync()
    {
        if (_sensors is not { } s || Owner.CurrentPage != Page.Performance || PlayCheck.IsRecording || !_library.Wait(0)) return;
        _readingSensors = true;
        IReadOnlyList<SensorReading>? readings;
        Optimizer.Core.Activity.ActivityResult? activity = null;
        try
        {
            var programs = !SlowNow.IsRunning;
            (readings, activity) = await Task.Run(() => (s.Read(), programs ? ReadActivity() : null));
        }
        catch (Exception ex)
        {
            // The last values stay: one failed read is no reason to empty the cards.
            Log.Warn("sensors", $"read failed: {ex.Message}");
            readings = null;
        }
        finally
        {
            _readingSensors = false;
            try
            {
                CloseUnused(s);
            }
            finally
            {
                _library.Release();
            }
        }
        if (readings is null || !ReferenceEquals(s, _sensors)) return;
        ShowSensorReadings(_activityDemo ? [.. readings, .. DemoDrive] : readings);
        if (_activityDemo && !_announced) ShowDemoHistory();
        if (activity is not null) ShowActivity(activity);
        if (_announced || SensorGroups.Count == 0) return;
        // The first values can take seconds: said once, or a screen reader user does not know that there is something now.
        _announced = true;
        Say(SensorGroups.Count == 1 ? Loc.Instance["Sensors_AnnounceOne"] : Loc.Instance.Format("Sensors_Announce", SensorGroups.Count));
    }

    private bool _announced;

    /// <summary>Two minutes of made-up values before the first real one, so a screenshot shows full graphs.</summary>
    private void ShowDemoHistory()
    {
        foreach (var tile in SensorGroups.SelectMany(g => g.Tiles).Where(t => t.History.Count > 0))
        {
            var (now, span) = (tile.History[^1], tile.ScaleMax - tile.ScaleMin);
            tile.History = [.. Enumerable.Range(1 - Views.Sparkline.Points, Views.Sparkline.Points)
                .Select(i => Math.Clamp(now + span * 0.12 * (Math.Sin(i / 5.0) + Math.Sin(i / 1.7) / 3) * Math.Min(1, -i / 6.0), tile.ScaleMin, tile.ScaleMax))];
        }
    }

    /// <summary>Tells a screen reader; tests listen.</summary>
    internal Action<string> Say { get; init; } = Announcer.Say;

    /// <summary>Puts text on the clipboard; tests give their own.</summary>
    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;

    /// <summary>Every reading with its peak as plain text, for a forum or a note.</summary>
    [RelayCommand]
    private void CopyReadings()
    {
        var text = new System.Text.StringBuilder();
        foreach (var group in SensorGroups)
        {
            if (text.Length > 0) text.AppendLine();
            text.AppendLine(group.Kind.Length > 0 ? $"{group.Name} ({group.Kind})" : group.Name);
            foreach (var section in group.Sections)
                foreach (var row in section.Rows)
                    text.AppendLine($"  {section.Title}, {row.Name}: {row.Value}{(row.Peak.Length > 0 ? $" ({Loc.Instance.Format("Sensors_Peak", row.Peak)})" : "")}");
        }
        if (text.Length == 0) return;
        if (CopyText(text.ToString())) Owner.ShowResult(Loc.Instance["Sensors_Copied"], Wpf.Ui.Controls.InfoBarSeverity.Success);
        else Owner.ShowResult(Loc.Instance["Log_CopyFailed"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    /// <summary>Each card's program list from one activity reading; the GPU cards find their adapter by name.</summary>
    private void ShowActivity(Optimizer.Core.Activity.ActivityResult result)
    {
        var adapters = _activityConnection?.Adapters ?? [];
        foreach (var group in SensorGroups)
        {
            if (group.Activity is not { } list) continue;
            var key = DeviceOf(group, adapters);
            var unavailable = list.Kind == Optimizer.Core.Activity.DeviceKind.Drive && result.DiskUnavailableKey is { } why
                ? Loc.Instance.Format("Activity_DiskUnavailable", Loc.Instance[why])
                : null;
            group.ShowsActivity = key is not null && (list.Kind != Optimizer.Core.Activity.DeviceKind.Gpu || result.GpuAvailable);
            list.Update(key is { } k ? result.Devices.GetValueOrDefault(k) : null, unavailable);
            group.AllTitle = Loc.Instance.Format("Sensors_AllWithPrograms", group.Sections.Sum(s => s.Rows.Count), list.ProgramCount);
            group.UpdateSpokenText();
        }
    }

    private static Optimizer.Core.Activity.DeviceKey? DeviceOf(SensorGroup group, IReadOnlyList<Optimizer.Core.Activity.GpuAdapter> adapters) => group.Activity?.Kind switch
    {
        Optimizer.Core.Activity.DeviceKind.Processor => new(Optimizer.Core.Activity.DeviceKind.Processor, 0),
        Optimizer.Core.Activity.DeviceKind.Memory => new(Optimizer.Core.Activity.DeviceKind.Memory, 0),
        Optimizer.Core.Activity.DeviceKind.Drive => Optimizer.Core.Activity.DeviceMapping.DiskNumber(group.Id) is { } n
            ? new(Optimizer.Core.Activity.DeviceKind.Drive, n) : null,
        Optimizer.Core.Activity.DeviceKind.Gpu => Optimizer.Core.Activity.DeviceMapping.GpuLuid(group.Name, adapters) is { } luid
            ? new(Optimizer.Core.Activity.DeviceKind.Gpu, luid) : null,
        _ => null,
    };

    /// <summary>Which components get a program list.</summary>
    private static Optimizer.Core.Activity.DeviceKind? ActivityKind(string hardwareType) => hardwareType switch
    {
        "Cpu" => Optimizer.Core.Activity.DeviceKind.Processor,
        "GpuNvidia" or "GpuAmd" or "GpuIntel" => Optimizer.Core.Activity.DeviceKind.Gpu,
        "Memory" => Optimizer.Core.Activity.DeviceKind.Memory,
        "Storage" => Optimizer.Core.Activity.DeviceKind.Drive,
        _ => null,
    };

    /// <summary>The kinds of reading shown, in the order of the tiles and of the sections in the full list.</summary>
    private static readonly string[] SensorTypes = ["Temperature", "Load", "Clock", "Power", "Fan"];

    /// <summary>The sensors and language the cards were built for: a different set (a drive added) builds them again.</summary>
    private string _sensorLayout = "";

    /// <summary>The row of every shown reading, by its place in the read; the tiles with the readings they choose from.</summary>
    private SensorRow[] _sensorRows = [];
    private readonly List<(SensorTile Tile, int[] Readings)> _sensorTiles = [];

    /// <summary>Program lists by component: kept when the cards are built again, so sorting and the selection stay.</summary>
    private readonly Dictionary<string, ActivityList> _activityLists = [];

    /// <summary>
    /// Fills the cards in place every two seconds: they are built only when the set of sensors changes, so an open full
    /// list stays open and nothing flickers.
    /// </summary>
    internal void ShowSensorReadings(IReadOnlyList<SensorReading> readings)
    {
        var shown = readings.Where(r => r.Value is not null && !r.IsEmpty && !r.IsLimit && SensorTypes.Contains(r.Type)).Select(MergeMemory).ToList();
        var layout = Loc.Instance.Language + "\n" + string.Join("\n", shown.Select(r => $"{r.HardwareId}|{r.Type}|{r.Sensor}"));
        if (layout != _sensorLayout)
        {
            BuildSensorGroups(shown);
            _sensorLayout = layout;
        }
        SensorsStatus = shown.Count == 0 ? Loc.Instance["Sensors_None"] : "";
        var now = Clock();
        // The time in which the page was not open is a gap in the graphs, not a straight line.
        var missed = _lastReading is { } last ? Math.Max(0, (int)Math.Round((now - last) / ReadingInterval) - 1) : 0;
        _lastReading = now;
        for (var i = 0; i < shown.Count; i++)
        {
            var r = shown[i];
            _sensorRows[i].Value = SensorText(r.Type, r.Value!.Value);
            _sensorRows[i].Peak = r.Max is { } max ? SensorText(r.Type, max) : "";
        }
        foreach (var (tile, indices) in _sensorTiles)
        {
            if (Headline(tile.Type, indices.Select(i => shown[i]).ToList()) is not { Value: { } value } r) continue;
            (tile.Value, tile.Unit) = SensorNumber(r.Type, value);
            tile.Source = SensorName(r.Sensor);
            tile.Peak = r.Max is { } max ? Loc.Instance.Format("Sensors_Peak", SensorText(r.Type, max)) : "";
            tile.Add(value, r.Max, missed);
        }
        foreach (var group in SensorGroups) group.UpdateSpokenText();
    }

    private static readonly TimeSpan ReadingInterval = TimeSpan.FromSeconds(2);
    private DateTime? _lastReading;

    /// <summary>The time of a reading; tests give their own.</summary>
    internal Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

    /// <summary>
    /// The library reports memory as two components with one reading each ("Total Memory", "Virtual Memory", both
    /// named "Memory"): one card with both, each reading named after its component.
    /// </summary>
    private static SensorReading MergeMemory(SensorReading r) =>
        r.HardwareType == "Memory" ? r with { HardwareId = "memory", Hardware = Loc.Instance["Hw_Memory"], Sensor = r.Hardware } : r;

    /// <summary>The library's English name of a common sensor in the app's language, on the tile and in the full list alike; any other name as it is.</summary>
    private static string SensorName(string name) =>
        Labels.Current.Has(Loc.Instance.Language, $"sensor.{name}") ? Labels.Current.Get(Loc.Instance.Language, $"sensor.{name}") : name;

    private void BuildSensorGroups(List<SensorReading> shown)
    {
        var l = Loc.Instance;
        var open = SensorGroups.Where(g => g.IsExpanded).Select(g => g.Id).ToHashSet();
        // A drive that was plugged in or another language builds the cards again: the graphs go on.
        var histories = SensorGroups.SelectMany(g => g.Tiles.Select(t => (Key: (g.Id, t.Type), Tile: t))).ToDictionary(t => t.Key, t => t.Tile);
        SensorGroups.Clear();
        _sensorTiles.Clear();
        _sensorRows = new SensorRow[shown.Count];
        // Processor and graphics first, as on the System info page; the library's order within a kind.
        var components = shown.Select((r, i) => (Reading: r, Index: i)).GroupBy(x => x.Reading.HardwareId)
            .OrderBy(g => SensorKind(g.First().Reading.HardwareType).Rank);
        foreach (var component in components)
        {
            var first = component.First().Reading;
            var (kind, icon, _) = SensorKind(first.HardwareType);
            if (first.HardwareType == "Storage" && Optimizer.Core.Activity.DeviceMapping.DiskNumber(first.HardwareId) is { } disk)
                kind = l.Format("Sensors_DriveNumber", disk);
            var tiles = new List<SensorTile>();
            var sections = new List<SensorSection>();
            foreach (var type in SensorTypes)
            {
                var ofType = component.Where(x => x.Reading.Type == type).ToList();
                if (ofType.Count == 0) continue;
                var rows = new List<SensorRow>();
                foreach (var (reading, index) in ofType) rows.Add(_sensorRows[index] = new SensorRow(SensorName(reading.Sensor)));
                sections.Add(new SensorSection(l[$"SensorType_{type}"], rows));
                if (Headline(type, ofType.Select(x => x.Reading).ToList()) is null) continue;
                var tile = new SensorTile(type, l[$"SensorType_{type}"]);
                if (histories.GetValueOrDefault((first.HardwareId, type)) is { } earlier) (tile.History, tile.ScaleMax) = (earlier.History, earlier.ScaleMax);
                tiles.Add(tile);
                _sensorTiles.Add((tile, ofType.Select(x => x.Index).ToArray()));
            }
            var activityKind = ActivityKind(first.HardwareType);
            SensorGroups.Add(new SensorGroup(first.HardwareId, first.Hardware, kind, icon, tiles, sections, l.Format("Sensors_All", component.Count()))
            {
                IsExpanded = open.Contains(first.HardwareId),
                HardwareType = first.HardwareType,
                Activity = activityKind is { } k ? _activityLists.GetValueOrDefault(first.HardwareId) ?? new ActivityList(k, _activityDemo ? DemoActivitySources.Actions(dialogs, Owner) : ActivityActions()) : null,
            });
            if (SensorGroups[^1].Activity is { } list) _activityLists[first.HardwareId] = list;
        }
    }

    /// <summary>
    /// The reading a tile shows: the hottest temperature (not "Distance to TjMax", the headroom left), the total load,
    /// the fastest core clock, the fastest fan, otherwise the first reading (package power). Null: no tile.
    /// </summary>
    private static SensorReading? Headline(string type, List<SensorReading> readings) => type switch
    {
        "Temperature" => readings.Where(r => !r.Sensor.Contains("Distance", StringComparison.OrdinalIgnoreCase)).MaxBy(r => r.Value),
        "Load" => readings.FirstOrDefault(r => r.Sensor.Contains("Total", StringComparison.OrdinalIgnoreCase)) ?? readings.FirstOrDefault(),
        "Clock" => readings.Where(r => r.Sensor.Contains("Core", StringComparison.OrdinalIgnoreCase)).MaxBy(r => r.Value) ?? readings.FirstOrDefault(),
        "Fan" => readings.MaxBy(r => r.Value),
        _ => readings.FirstOrDefault(),
    };

    private static (string Kind, Wpf.Ui.Controls.SymbolRegular Icon, int Rank) SensorKind(string hardwareType) => hardwareType switch
    {
        "Cpu" => (Loc.Instance["Hw_Cpu"], Wpf.Ui.Controls.SymbolRegular.DeveloperBoard24, 0),
        "GpuNvidia" or "GpuAmd" or "GpuIntel" => (Loc.Instance["Hw_Gpu"], Wpf.Ui.Controls.SymbolRegular.DesktopPulse24, 1),
        "Memory" => ("", Wpf.Ui.Controls.SymbolRegular.Ram20, 2), // the card is already called memory (MergeMemory)
        "Motherboard" or "SuperIO" or "EmbeddedController" => (Loc.Instance["Hw_Board"], Wpf.Ui.Controls.SymbolRegular.DeveloperBoardLightning20, 3),
        "Storage" => (Loc.Instance["Sensors_Drive"], Wpf.Ui.Controls.SymbolRegular.Storage24, 4),
        "Battery" => (Loc.Instance["Sensors_Battery"], Wpf.Ui.Controls.SymbolRegular.Battery1024, 5),
        _ => ("", Wpf.Ui.Controls.SymbolRegular.Gauge24, 6),
    };

    /// <summary>Number and unit apart: the tiles set the number large. Formatted in the app's language.</summary>
    private static (string Number, string Unit) SensorNumber(string type, float value) => type switch
    {
        "Temperature" => ($"{value:0}", "°C"),
        "Load" => ($"{value:0}", "%"),
        "Clock" => ($"{value:N0}", "MHz"),
        "Power" => ($"{value:0.0}", "W"),
        "Fan" => ($"{value:N0}", "RPM"),
        _ => ($"{value}", ""),
    };

    private static string SensorText(string type, float value)
    {
        var (number, unit) = SensorNumber(type, value);
        return $"{number} {unit}";
    }

    /// <summary>What the card last said about the driver; null before the first look.</summary>
    private bool? _pawnIoShown;

    private void ShowPawnIo(bool installed)
    {
        _pawnIoShown = installed;
        CanInstallPawnIo = !installed;
        PawnIoText = Loc.Instance[installed ? "Sensors_PawnIoOn" : "Sensors_PawnIoOff"];
    }

    /// <summary>
    /// The driver as it is now, on the card; with <paramref name="always"/> also when nothing changed (another language).
    /// Without it a failed install keeps its message. While the card's own install runs, that says what comes of it.
    /// </summary>
    private void UpdatePawnIo(bool always)
    {
        if (IsWorking) return;
        var (before, installed) = (_pawnIoShown, PawnIoInstalled());
        if (!always && installed == before) return;
        ShowPawnIo(installed);
        if (installed && before == false && SensorsOn) ReopenSensorsAsync().Forget("sensors with PawnIO");
    }

    [RelayCommand]
    private async Task InstallPawnIoAsync()
    {
        if (CatalogData.Current.Apps.Apps.FirstOrDefault(a => a.Id == "namazso.PawnIO") is not { } app) return;
        if (await Task.Run(FindWinget) is not { } winget)
        {
            PawnIoText = Loc.Instance["Apps_NoWinget"];
            return;
        }
        if (RefusedAsBusy()) return;
        if (!dialogs.Ask(Loc.Instance["Sensors_PawnIoTitle"], Loc.Instance["Sensors_PawnIoText"], Loc.Instance["Apps_Install"])) return;
        var installed = false;
        await RunWorkAsync("install PawnIO", async () =>
        {
            var code = await Winget.InstallAsync(ToolRunner, winget, app, null, CancellationToken.None);
            installed = Winget.IsSuccess(code);
            if (installed) ShowPawnIo(true);
            else PawnIoText = Loc.Instance.Format("Apps_Failed", $"0x{code:X8}");
            if (Winget.IsSuccess(code)) AppInstalled?.Invoke(app.Id);
        });
        if (installed && SensorsOn) await ReopenSensorsAsync();
    }
}
