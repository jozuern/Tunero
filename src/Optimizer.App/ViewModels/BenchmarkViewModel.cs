using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Measure;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <param name="Label">A1, A2, B1: side and order.</param>
/// <param name="Details">The rest of the numbers and how the game showed its frames (PresentMon's name), shown with Technical details on.</param>
/// <param name="Note">What is wrong with the run (another program was in front); empty for a clean one.</param>
public sealed record RunRow(string Label, string AvgFps, string Low, string Spikes, string Latency, string Details, string Note)
{
    /// <summary>The set the run belongs to, and its place in it.</summary>
    public int Set { get; init; }
    public int Index { get; init; }

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => string.Join(", ", new[] { Label, AvgFps, Low, Spikes, Latency, Note }.Where(t => t.Length > 0));
}

/// <summary>A program the benchmark can measure: the exe name PresentMon needs and a name people recognize.</summary>
/// <param name="Path">The running program's file; null for an installed game that is not running, or when Windows does not say.</param>
public sealed record GameProcess(string Exe, string Title, string? Path = null)
{
    /// <summary>"not running" in the UI language for an installed game that is not started; empty for a running program.</summary>
    public string Status { get; init; } = "";

    /// <summary>A game of the scan or of the catalog, not just any program with a window.</summary>
    public bool IsGame { get; init; }

    // The list shows both: the name to find the game, the exe name to tell two of the same name apart.
    public override string ToString() =>
        (string.Equals(Title, Exe, StringComparison.OrdinalIgnoreCase) ? Exe : $"{Title} ({Exe})") + (Status.Length > 0 ? $", {Status}" : "");
}

/// <summary>A saved set in the lists of A and B; <see cref="BenchmarkViewModel.NewSet"/> is the one the next run starts.</summary>
public sealed record SetChoice(int Id, string Name)
{
    public override string ToString() => Name;
}

/// <param name="Seconds">How long to wait; <see cref="BenchmarkViewModel.WithKey"/>: until the key is pressed.</param>
public sealed record StartChoice(int Seconds, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A saved set in the list under the comparison, where it gets its name or goes.</summary>
public sealed partial class SavedSetRow(int id, string? name, string automaticName, string details, Action<int, string?> rename) : ObservableObject
{
    public int Id { get; } = id;

    /// <summary>What the set is called without a name of its own: the hint in the empty box.</summary>
    public string AutomaticName { get; } = automaticName;
    public string Details { get; } = details;

    [ObservableProperty] private string _name = name ?? "";

    partial void OnNameChanged(string value) => rename(Id, value.Trim() is { Length: > 0 } text ? text : null);

    public override string ToString() => Name.Length > 0 ? Name : AutomaticName;
}

/// <summary>
/// The frame rate benchmark: records runs of a game in two sets, A and B, and says whether they differ. A run starts some
/// seconds after the button or with a key pressed in the game, so that the way back into it is not part of the run. The sets
/// stay saved with their conditions, so a new driver can be held against an old one.
/// </summary>
/// <param name="processes">Runs PresentMon; null: the app's own runner (tests pass a fake).</param>
public sealed partial class BenchmarkViewModel(IPageHost owner, IDialogs dialogs, IProcessRunner? processes = null) : ObservableObject
{
    /// <summary>The place in the lists of A and B that is not a set yet.</summary>
    public const int NewSet = 0;

    /// <summary>The start that waits for the key (<see cref="StartAfter"/>).</summary>
    public const int WithKey = 0;

    /// <summary>With the key the game is in front already: PresentMon only gets the time to start.</summary>
    internal const int DelayAfterKey = 1;

    /// <summary>The key goes back when nobody pressed it for this long.</summary>
    internal static readonly TimeSpan KeyTime = TimeSpan.FromMinutes(10);

    /// <summary>How often the program in front is looked at during a run.</summary>
    private static readonly TimeSpan Glance = TimeSpan.FromMilliseconds(500);

    private readonly IPageHost _owner = owner;
    private readonly IDialogs _dialogs = dialogs;

    // What the window, the PC and the clock are asked for; tests give their own.

    /// <summary>Where the runs are saved per game; tests use a temp folder.</summary>
    internal string BenchFolder { get; set; } = BenchmarkStore.DefaultFolder;

    /// <summary>Stops the trace session at once, for the end of the app.</summary>
    internal Action StopSession { get; init; } = PresentMon.StopSession;

    /// <summary>Captures one run; tests set a fake, the app runs PresentMon.</summary>
    internal Func<CaptureRequest, CancellationToken, Task<FrameStats?>>? CaptureRun { get; set; }

    /// <summary>What a run is recorded with, read again for each one.</summary>
    internal Func<Task<HardwareProfile>> ReadConditions { get; init; } = () => Task.Run(() => RunConditions.ReadAsync(CatalogData.Current));

    internal IStartKey Key { get; init; } = new StartKey();
    internal Func<int, Task> PlayTones { get; init; } = Tones.PlayAsync;
    internal Action<string> Say { get; init; } = Announcer.Say;
    internal Func<string?> ProgramInFront { get; init; } = FrontProgram.Name;
    internal Func<TimeSpan, CancellationToken, Task> Wait { get; init; } = Task.Delay;
    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;

    /// <summary>Holds how a run starts and whether it plays a tone.</summary>
    internal AppSettings Settings { get; init; } = new();
    internal Action SaveSettings { get; init; } = () => { };

    // ---------------- The game and its sets ----------------

    /// <summary>The sets of the game on screen; null before a game was picked.</summary>
    private SavedBenchmark? _saved;

    /// <summary>The runs saved last were shown once when the page first loaded; a relabel does not bring back deleted ones.</summary>
    private bool _savedRunsShown;

    /// <summary>The runs shown are made up (--bench-demo): nothing is written.</summary>
    private bool _demo;

    public ObservableCollection<GameProcess> Processes { get; } = [];
    public ObservableCollection<SetChoice> SetChoices { get; } = [];
    public ObservableCollection<SavedSetRow> SavedSets { get; } = [];
    public ObservableCollection<RunRow> Runs { get; } = [];
    public ObservableCollection<int> CaptureOptions { get; } = [30, 60, 90];
    public ObservableCollection<StartChoice> StartOptions { get; } = [];

    [ObservableProperty] private int _captureSeconds = 60;

    /// <summary>The exe name of the picked game (the list's <see cref="GameProcess.Exe"/>).</summary>
    [ObservableProperty] private string? _selectedProcess;

    /// <summary>The set of each side (<see cref="NewSet"/>: the next run starts one). Null is the moment the lists are filled again, not a choice.</summary>
    [ObservableProperty] private int? _beforeSet = NewSet;
    [ObservableProperty] private int? _afterSet = NewSet;

    private RunSet? Before => _saved?.Set(BeforeSet);
    private RunSet? After => _saved?.Set(AfterSet);

    internal static bool SameProgram(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public async Task LoadAsync()
    {
        if (!_savedRunsShown)
        {
            _savedRunsShown = true;
            var latest = await Task.Run(() => BenchmarkStore.Latest(BenchFolder));
            if (_saved is null && latest is not null) Show(latest);
        }
        await RefreshProcessesAsync();
        // After a language switch the runs on screen follow it (a relabel runs this load again).
        ShowRuns();
    }

    /// <summary>
    /// Sets belong to one game: picking another one brings that game's, so A and B never mix two games. Null is the moment
    /// the list is filled again, not a choice, and changes nothing.
    /// </summary>
    partial void OnSelectedProcessChanged(string? value)
    {
        if (value is not null && !SameProgram(value, _saved?.Game))
        {
            Disarm();
            _demo = false;
            Show(BenchmarkStore.Load(BenchFolder, value) ?? new SavedBenchmark(value, DateTime.UtcNow, []));
        }
        else
        {
            UpdateStep();
        }
    }

    /// <summary>The game's sets on screen as if just recorded, so a change that needs a restart keeps its A runs; the status line says which game and when.</summary>
    private void Show(SavedBenchmark game)
    {
        _saved = game;
        _newSetNote = null;
        Select(game.Before, game.After);
        if (!IsCapturing)
        {
            if (game.Sets.Count > 0) SetStatus("Bench_Loaded", game.Title ?? game.Game, DateText.DateAndClock(game.Updated.ToLocalTime()));
            else ClearStatus();
        }
        ShowRuns();
    }

    private bool _selecting;

    private void Select(int? before, int? after)
    {
        _selecting = true;
        BeforeSet = _saved?.Set(before)?.Id ?? NewSet;
        AfterSet = _saved?.Set(after)?.Id ?? NewSet;
        _selecting = false;
    }

    partial void OnBeforeSetChanged(int? oldValue, int? newValue) => SetPicked(oldValue, newValue, before: true);

    partial void OnAfterSetChanged(int? oldValue, int? newValue) => SetPicked(oldValue, newValue, before: false);

    /// <summary>
    /// A set was picked for a side. The set of the other side changes places with it: a set compared with itself says
    /// nothing, and this is also the way to turn a comparison around.
    /// </summary>
    private void SetPicked(int? old, int? picked, bool before)
    {
        if (_selecting || picked is null) return;
        _newSetNote = null;
        if (picked != NewSet && picked == (before ? AfterSet : BeforeSet)) Select(before ? picked : old, before ? old : picked);
        if (_saved is { Sets.Count: > 0 }) Save();
        ShowRuns();
    }

    /// <summary>The sets of the game on disk, so a restart keeps them. False when they could not be written (kept in memory).</summary>
    private bool Save()
    {
        if (_saved is not { } game) return false;
        _saved = game = game with { Before = Before?.Id, After = After?.Id };
        if (_demo) return true;
        try
        {
            BenchmarkStore.Save(BenchFolder, game);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Optimizer.Core.Logging.Log.Warn("benchmark", $"runs not saved: {ex.Message}");
            return false;
        }
    }

    private void Rename(int id, string? name)
    {
        if (_saved?.Set(id) is not { } set || set.Name == name) return;
        _saved = _saved.Replace(set with { Name = name });
        Save();
        FillSetChoices();
    }

    [RelayCommand]
    private void DeleteSet(SavedSetRow row)
    {
        if (IsCapturing || _saved?.Set(row.Id) is not { } set) return;
        var count = set.Runs.Count == 1 ? Loc.Instance["Bench_RunCountOne"] : Loc.Instance.Format("Bench_RunCount", set.Runs.Count);
        if (!_dialogs.Ask(Loc.Instance["Bench_SetDeleteTitle"], Loc.Instance.Format("Bench_SetDeleteText", BenchmarkText.NameOf(set), count), Loc.Instance["Bench_DeletePrimary"])) return;
        Keep(_saved.Without(set.Id));
    }

    [RelayCommand]
    private void DeleteRun(RunRow row)
    {
        if (IsCapturing || _saved is null) return;
        if (!_dialogs.Ask(Loc.Instance.Format("Bench_RunDeleteTitle", row.Label), Loc.Instance["Bench_RunDeleteText"], Loc.Instance["Bench_DeletePrimary"])) return;
        Keep(_saved.Without(row.Set, row.Index));
    }

    /// <summary>All sets of this game go, from the screen and from the disk.</summary>
    [RelayCommand]
    private void ClearRuns()
    {
        if (IsCapturing || _saved is not { Sets.Count: > 0 } game) return;
        if (!_dialogs.Ask(Loc.Instance["Bench_ClearTitle"], Loc.Instance.Format("Bench_ClearText", game.Title ?? game.Game), Loc.Instance["Bench_DeletePrimary"])) return;
        Keep(game with { Sets = [] });
    }

    /// <summary>What is left after a deletion, on screen and on disk.</summary>
    private void Keep(SavedBenchmark rest)
    {
        int? before = BeforeSet, after = AfterSet;
        _saved = rest;
        _newSetNote = null;
        Select(before, after);
        if (rest.Sets.Count > 0) Save();
        else if (!_demo && !BenchmarkStore.Delete(BenchFolder, rest.Game)) _owner.ShowResult(Loc.Instance["Bench_NotDeleted"], InfoBarSeverity.Warning);
        // "Run saved" was about runs that may be gone.
        ClearStatus();
        ShowRuns();
    }

    /// <summary>The next comparison starts from this one: B becomes A, and B is a new set. Nothing is deleted.</summary>
    [RelayCommand]
    private void Continue()
    {
        if (IsCapturing || After is not { } last) return;
        _newSetNote = null;
        Select(last.Id, null);
        Save();
        ClearStatus();
        ShowRuns();
        Say(BenchmarkStep);
    }

    /// <summary>Opens the picture to share with this game's runs; set by the window.</summary>
    internal Action<SavedBenchmark> Share { get; init; } = _ => { };

    /// <summary>The game on the card with the two sides that are compared there.</summary>
    internal SavedBenchmark? Shown => _saved is { } saved ? saved with { Before = Before?.Id, After = After?.Id, Title = saved.Title ?? TitleOfGame(saved.Game) } : null;

    [RelayCommand]
    private void SharePicture()
    {
        if (Shown is { } shown) Share(shown);
    }

    [RelayCommand]
    private void CopyResult()
    {
        if (_saved is null) return;
        if (CopyText(BenchmarkText.Report(_saved, Before, After, TitleOf))) _owner.ShowResult(Loc.Instance["Bench_Copied"]);
        else _owner.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    internal string? TitleOfGame(string exe) => Processes.FirstOrDefault(p => SameProgram(p.Exe, exe))?.Title;

    private string TitleOf(string id) => PageHosts.ChangeTitle(_owner, id) ?? id;

    // ---------------- Recording ----------------

    /// <summary>A run is on: the wait before it, the recording and reading its file.</summary>
    [ObservableProperty] private bool _isCapturing;

    /// <summary>The key is taken and waits for a press.</summary>
    [ObservableProperty] private bool _isArmed;

    partial void OnIsCapturingChanged(bool value) => CanCaptureChanged();

    partial void OnIsArmedChanged(bool value) => OnPropertyChanged(nameof(CanStop));

    /// <summary>The play check above records: one PresentMon at a time, and the picked game stays as it is.</summary>
    [ObservableProperty] private bool _otherRecording;

    partial void OnOtherRecordingChanged(bool value) => CanCaptureChanged();

    /// <summary>The game can be changed: nothing records it.</summary>
    public bool CanPickGame => !IsCapturing && !OtherRecording;

    private void CanCaptureChanged()
    {
        OnPropertyChanged(nameof(CanPickGame));
        OnPropertyChanged(nameof(CanCaptureBefore));
        OnPropertyChanged(nameof(CanCaptureAfter));
        OnPropertyChanged(nameof(BeforeOff));
        OnPropertyChanged(nameof(AfterOff));
        OnPropertyChanged(nameof(CanStop));
    }

    /// <summary>A capture needs the game; B also needs a run of A to compare with. One capture at a time.</summary>
    public bool CanCaptureBefore => SelectedProcess is not null && CanPickGame;

    public bool CanCaptureAfter => SelectedProcess is not null && CanPickGame && Before is not null;

    /// <summary>Why Capture A is off; null while this card records itself, which its status says.</summary>
    public string? BeforeOff => IsCapturing ? null
        : OtherRecording ? Loc.Instance.Format("Off_WaitRecording", Loc.Instance["Play_Title"])
        : SelectedProcess is null ? Loc.Instance["Off_PickGame"] : null;

    /// <summary>The same for Capture B, which also needs a run of A.</summary>
    public string? AfterOff => !CanPickGame ? BeforeOff
        : SelectedProcess is null ? Loc.Instance["Off_PickGameAndA"]
        : Before is null ? Loc.Instance["Off_CaptureA"] : null;

    public bool CanStop => IsCapturing || IsArmed;

    /// <summary>5, 10 or 20 seconds, or <see cref="WithKey"/>. Null is the moment the list is filled again.</summary>
    public int? StartAfter
    {
        get => Settings.BenchmarkStart is WithKey or 5 or 20 ? Settings.BenchmarkStart : 10;
        set
        {
            if (value is not { } seconds || seconds == StartAfter) return;
            Disarm();
            Settings.BenchmarkStart = seconds;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    public bool PlaySound
    {
        get => Settings.BenchmarkSound;
        set
        {
            if (value == Settings.BenchmarkSound) return;
            Settings.BenchmarkSound = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    [RelayCommand] private Task CaptureBeforeAsync() => StartAsync(before: true);
    [RelayCommand] private Task CaptureAfterAsync() => StartAsync(before: false);

    private CancellationTokenSource? _captureCancel;
    private CancellationTokenSource? _keyTime;

    private async Task StartAsync(bool before)
    {
        if (!(before ? CanCaptureBefore : CanCaptureAfter)) return;
        if (StartAfter is > 0 and var seconds)
        {
            await RunAsync(before, seconds);
            return;
        }
        Disarm();
        if (Key.Take(() => KeyPressed(before)) is not { } key)
        {
            SetStatus("Bench_KeyTaken", KeyName(9), KeyName(10), KeyName(11));
            Say(BenchmarkStatus);
            return;
        }
        _key = key;
        IsArmed = true;
        SetStatus("Bench_Armed", KeyName(key));
        Say(BenchmarkStatus);
        StartKeyTime();
    }

    private int _key;

    internal static string KeyName(int number) => Loc.Instance.Format("Bench_Key", number);

    /// <summary>One press, one run. The key stays taken for the next run of that side, so three runs need one switch to the game.</summary>
    private void KeyPressed(bool before)
    {
        if (!IsArmed || IsCapturing) return;
        RunAsync(before, DelayAfterKey).Forget("benchmark run");
    }

    /// <summary>From now on the key goes back when nobody presses it for <see cref="KeyTime"/>.</summary>
    private void StartKeyTime()
    {
        _keyTime?.Cancel();
        _keyTime = new CancellationTokenSource();
        ReleaseLaterAsync(_keyTime.Token).Forget("benchmark key");
    }

    private async Task ReleaseLaterAsync(CancellationToken ct)
    {
        try
        {
            await Wait(KeyTime, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (ct.IsCancellationRequested || !IsArmed) return;
        Disarm();
        SetStatus("Bench_KeyReleased");
        Say(BenchmarkStatus);
    }

    /// <summary>The key goes back to Windows; a run that is on goes on.</summary>
    internal void Disarm()
    {
        _keyTime?.Cancel();
        _keyTime = null;
        if (!IsArmed) return;
        Key.Release();
        IsArmed = false;
        if (!IsCapturing) ClearStatus();
    }

    /// <summary>The page shows or hides: hidden, nothing says that the key is taken, so it goes back.</summary>
    public void PageShown(bool shown)
    {
        if (!shown) Disarm();
    }

    /// <summary>At exit: the key goes back, and a run ends with its trace session, or PresentMon would record on for nobody.</summary>
    public void Close()
    {
        Disarm();
        if (!IsCapturing) return;
        _captureCancel?.Cancel();
        StopSession();
    }

    [RelayCommand]
    private void Stop()
    {
        var waited = IsArmed && !IsCapturing;
        Disarm();
        if (waited)
        {
            SetStatus("Bench_KeyStopped");
            Say(BenchmarkStatus);
        }
        _captureCancel?.Cancel();
    }

    private async Task<FrameStats?> CaptureWithPresentMonAsync(CaptureRequest request, CancellationToken ct)
    {
        var exe = await Task.Run(() => PresentMon.Extract(AppServices.ToolsFolder), ct);
        return await PresentMon.CaptureAsync(processes ?? _owner.Services.Context.Processes, exe, request, Optimizer.Core.Platform.DataPaths.Captures, ct);
    }

    /// <summary>How a run or several at one go ended; the status says why one failed.</summary>
    internal enum RunEnd { Recorded, Stopped, Failed }

    /// <summary>One run of the picked game into the set of a side.</summary>
    private async Task RunAsync(bool before, int delay)
    {
        if (SelectedProcess is not { } game || !CanPickGame) return;
        _keyTime?.Cancel();
        IsCapturing = true;
        _captureCancel = new CancellationTokenSource();
        RunEnd end;
        try
        {
            end = await RecordAsync(game, before, delay, last: true, _captureCancel.Token);
        }
        finally
        {
            _captureCancel.Dispose();
            _captureCancel = null;
            IsCapturing = false;
        }
        if (IsArmed)
        {
            // What went wrong stays on screen; the key works all the same.
            if (end == RunEnd.Recorded && _benchmarkStatusText?.Key == "Bench_Done") SetStatus("Bench_DoneKey", KeyName(_key));
            StartKeyTime();
        }
        SayEnd(before);
    }

    // ---------------- Several runs at one go ----------------

    /// <summary>Between two runs of a series: the game is in front already, so this is only a breath.</summary>
    internal const int NextRunDelay = 5;

    /// <summary>The number of the run of a series, from 1; 0 for a run on its own.</summary>
    private int _seriesRun;

    /// <summary>
    /// For the guided test (<see cref="BeforeAfterViewModel"/>): the game and the set of each side as the test left them, whatever
    /// was picked on the card meanwhile. Null starts a new set. False when a set is gone or something records.
    /// </summary>
    internal async Task<bool> TakeSidesAsync(string game, string title, int? before, int? after)
    {
        await PickAsync(game, title);
        if (!CanPickGame || !SameProgram(game, SelectedProcess)) return false;
        if (before is not null && _saved?.Set(before) is null || after is not null && _saved?.Set(after) is null) return false;
        _newSetNote = null;
        Select(before, after);
        if (_saved is { Sets.Count: > 0 }) Save();
        ShowRuns();
        return true;
    }

    /// <summary>The set of a side as it is now.</summary>
    internal RunSet? SetOf(bool before) => before ? Before : After;

    /// <summary>
    /// Records runs one after the other into the set of a side, with one way into the game: a tone at the start of each, two
    /// after the last. Stop ends all of it, and what was recorded until then stays in the set.
    /// </summary>
    /// <param name="starting">Before each run.</param>
    internal async Task<RunEnd> RunSeriesAsync(bool before, int runs, Action starting)
    {
        if (SelectedProcess is not { } game || !CanPickGame) return RunEnd.Failed;
        Disarm();
        IsCapturing = true;
        _captureCancel = new CancellationTokenSource();
        try
        {
            for (_seriesRun = 1; _seriesRun <= runs; _seriesRun++)
            {
                starting();
                var delay = _seriesRun > 1 ? NextRunDelay : StartAfter is > 0 and var seconds ? seconds : 10;
                var end = await RecordAsync(game, before, delay, last: _seriesRun == runs, _captureCancel.Token);
                if (end != RunEnd.Recorded) return end;
            }
            return RunEnd.Recorded;
        }
        finally
        {
            _seriesRun = 0;
            _captureCancel.Dispose();
            _captureCancel = null;
            IsCapturing = false;
        }
    }

    /// <summary>Records one run of a game into the set of a side; the status says how it went.</summary>
    /// <param name="last">Two tones at its end: the reader comes back from the game.</param>
    private async Task<RunEnd> RecordAsync(string game, bool before, int delay, bool last, CancellationToken stop)
    {
        using var watching = new CancellationTokenSource();
        var recorded = false;
        var end = RunEnd.Failed;
        try
        {
            var program = await RunningProgramAsync(game);
            // Not from the last scan: a driver installed a moment ago would be missing, and the run would join the old one's set.
            var conditions = await ReadConditions();
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = new CaptureRequest(program.Exe, CaptureSeconds, delay) { Limits = MeasureContext.LimitsOf(conditions), Started = () => started.TrySetResult() };
            ShowCountdown(delay);
            Say(BenchmarkStatus);
            var watch = WatchAsync(request, game, started.Task, () => recorded = true, watching.Token);
            var stats = await (CaptureRun ?? CaptureWithPresentMonAsync)(request, stop);
            watching.Cancel();
            var behind = await watch;
            if (stats is null)
            {
                SetStatus("Bench_NoFrames");
            }
            else
            {
                // Which changes are on comes from the scan: one that runs still (after a change right before the run) is waited for.
                await _owner.ScanInProgress;
                _read = (conditions with { Memory = _owner.Profile?.Memory, System = _owner.Profile?.System }, _owner.Profile);
                var context = MeasureContext.Of(_read.Value.Conditions, _owner.AppliedIds(), WrittenAt(program.Path));
                SetStatus(Add(game, before, new SavedRun(DateTime.UtcNow, stats with { BehindShare = behind }, context)) ? "Bench_Done" : "Bench_DoneNotSaved");
                ShowRuns();
                end = RunEnd.Recorded;
            }
        }
        catch (OperationCanceledException)
        {
            recorded = false;
            end = RunEnd.Stopped;
            SetStatus("Bench_Stopped");
        }
        catch (TimeoutException)
        {
            SetStatus("Bench_TimedOut");
        }
        catch (CaptureFailedException ex)
        {
            SetStatus("Bench_TraceFailed", ex.ExitCode);
        }
        catch (Exception ex)
        {
            Optimizer.Core.Logging.Log.Error("benchmark", "capture failed", ex);
            SetStatus("Result_Error", ex.Message);
        }
        finally
        {
            watching.Cancel();
        }
        // Whoever stopped the run is not in the game; everybody else waits for the end there. One that failed is the last too.
        if (recorded && PlaySound && (last || end == RunEnd.Failed)) PlayTones(2).Forget("benchmark tone");
        return end;
    }

    /// <summary>The conditions of the last run, and the scan there was then: newer than that scan until the next one.</summary>
    private (HardwareProfile Conditions, HardwareProfile? Scan)? _read;

    private static DateTime? WrittenAt(string? path)
    {
        try
        {
            // A file that is not there reads as 1601. Whole seconds: the saved value has to compare equal later.
            return path is not null && File.GetLastWriteTimeUtc(path) is { Year: > 1980 } at ? new DateTime(at.Ticks - at.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Follows a run on the clock: counts the delay down, plays the tone when the recording begins and looks which program
    /// is in front until it ends. Returns the share of the recording in which it was surely not the game: a look Windows gives
    /// no answer to (a Store game) counts as a look and not against the run. Null when no look had an answer.
    /// </summary>
    private async Task<double?> WatchAsync(CaptureRequest request, string game, Task started, Action recording, CancellationToken ended)
    {
        int looks = 0, answers = 0, behind = 0;
        try
        {
            await started.WaitAsync(ended);
            // It can have failed before the window came to hear of the start: the reason on screen stays.
            ended.ThrowIfCancellationRequested();
            for (var left = request.Delay; left > 0; left--)
            {
                ShowCountdown(left);
                await Wait(TimeSpan.FromSeconds(1), ended);
            }
            recording();
            SetStatus("Bench_Capturing", TitleOfGame(game) ?? game, request.Seconds);
            if (PlaySound) PlayTones(1).Forget("benchmark tone");
            // The first second does not count, so it does not matter either who is in front then.
            await Wait(PresentMon.Beginning, ended);
            for (var passed = TimeSpan.Zero; passed < TimeSpan.FromSeconds(request.Seconds); passed += Glance)
            {
                looks++;
                if (ProgramInFront() is { } front)
                {
                    answers++;
                    if (!SameProgram(front, request.Program)) behind++;
                }
                await Wait(Glance, ended);
            }
        }
        catch (OperationCanceledException)
        {
            // The run is over.
        }
        return answers == 0 ? null : (double)behind / looks;
    }

    private void ShowCountdown(int left)
    {
        if (_seriesRun > 1) SetStatus("Trial_Next", left);
        else if (_seriesRun == 1) SetStatus(PlaySound ? "Trial_GoBackTones" : "Trial_GoBack", left);
        else if (left > DelayAfterKey || !IsArmed) SetStatus(PlaySound ? "Bench_GoBackTones" : "Bench_GoBack", left);
        else SetStatus("Bench_KeyPressed");
    }

    /// <summary>Why the run that was just made went into a new set; gone with the next choice.</summary>
    private (string Key, string Side)? _newSetNote;

    /// <summary>
    /// The run into the set of its side. A set stands for one driver and one Windows, so with another one a new set begins
    /// and the old one stays as it is; the same for a set of Tunero 1.x, whose runs hold the way back into the game.
    /// </summary>
    private bool Add(string game, bool before, SavedRun run)
    {
        var saved = _saved ?? new SavedBenchmark(game, DateTime.UtcNow, []);
        var set = before ? Before : After;
        _newSetNote = null;
        if (set is not null)
        {
            var other = set.Context is null ? "Bench_NewSetOld"
                : MeasureContext.Differences(set.Context, run.Context).Any(d => d.Part is ContextPart.GraphicsCard or ContextPart.GraphicsDriver or ContextPart.Windows) ? "Bench_NewSetDriver" : null;
            if (other is not null)
            {
                _newSetNote = (other, before ? "A" : "B");
                set = null;
            }
        }
        _saved = saved.With(run, set?.Id, out var added) with
        {
            Updated = DateTime.UtcNow,
            Title = TitleOfGame(game) ?? saved.Title,
        };
        Select(before ? added : BeforeSet, before ? AfterSet : added);
        return Save();
    }

    /// <summary>What was said while the game was in front: screen readers drop what a program in the background says.</summary>
    private string? _unheard;

    private void SayEnd(bool before)
    {
        var done = (before ? Before : After)?.Runs.Count ?? 0;
        var compared = Math.Min(Before?.Runs.Count ?? 0, After?.Runs.Count ?? 0) >= RunComparer.MinRuns;
        var text = string.Join(" ", new[]
        {
            BenchmarkStatus, Loc.Instance.Format("Bench_SideDone", before ? "A" : "B", done), compared ? ComparisonText : BenchmarkStep, compared ? LowComparisonText : "",
        }.Where(t => t.Length > 0));
        SayAtEnd(text);
    }

    /// <summary>Says how a run ended, and once more when Tunero is in front again.</summary>
    internal void SayAtEnd(string text)
    {
        Say(text);
        _unheard = ProgramInFront() is { } front && !SameProgram(front, Path.GetFileName(Environment.ProcessPath)) ? text : null;
    }

    /// <summary>Tunero is in front again: the end of a run that nobody could hear is said once more.</summary>
    public void WindowActivated()
    {
        if (_unheard is not { } text) return;
        _unheard = null;
        Say(text);
    }


    // ---------------- What the card shows ----------------

    /// <summary>1 to 4 while the steps run, 5 when both sides have their runs: drives the four marks above the step.</summary>
    [ObservableProperty] private int _benchmarkStepNumber = 1;

    /// <summary>"Step 2 of 4" or "Done", above the instruction.</summary>
    [ObservableProperty] private string _benchmarkStepLabel = "";

    /// <summary>Where the before and after measurement stands: which step is next, with the runs done so far.</summary>
    [ObservableProperty] private string _benchmarkStep = "";

    [ObservableProperty] private string _benchmarkStatus = "";

    /// <summary>The status as a text key and its values, so a language switch can format it again.</summary>
    private (string Key, object?[] Args)? _benchmarkStatusText;

    /// <summary>The average FPS of A and B compared: the answer.</summary>
    [ObservableProperty] private string _comparisonText = "";
    [ObservableProperty] private string _rangesText = "";

    /// <summary>The runs of A and B by average FPS and by 1 % low as charts, each with the same content in words for screen readers.</summary>
    [ObservableProperty] private RunPlot? _averagePlot;
    [ObservableProperty] private RunPlot? _lowPlot;
    [ObservableProperty] private string _averagePlotText = "";
    [ObservableProperty] private string _lowPlotText = "";

    /// <summary>The difference as one large number; empty while there is none that can be measured.</summary>
    [ObservableProperty] private string _changeText = "";

    /// <summary>The 1 % low compared like the average; empty until both sides have enough runs.</summary>
    [ObservableProperty] private string _lowComparisonText = "";
    [ObservableProperty] private string _limitText = "";

    /// <summary>What was different between the two sets, as one text; empty without two sets.</summary>
    [ObservableProperty] private string _differencesText = "";

    /// <summary>The graphics driver or Windows is another one than at the last runs of this game.</summary>
    [ObservableProperty] private string _newDriverText = "";

    public ObservableCollection<string> OtherValues { get; } = [];
    public ObservableCollection<string> Hints { get; } = [];

    public bool HasRuns => Runs.Count > 0;
    public bool HasSets => SavedSets.Count > 0;
    public bool CanContinue => After is not null;

    /// <summary>The list of all saved sets is open.</summary>
    [ObservableProperty] private bool _showsSets;

    private void SetStatus(string key, params object?[] args)
    {
        _benchmarkStatusText = (key, args);
        BenchmarkStatus = Loc.Instance.Format(key, args);
    }

    private void ClearStatus()
    {
        _benchmarkStatusText = null;
        BenchmarkStatus = "";
    }

    /// <summary>Three runs before (A), the change, three runs after (B): the result counts only with enough runs on both sides.</summary>
    private void UpdateStep()
    {
        int a = Before?.Runs.Count ?? 0, b = After?.Runs.Count ?? 0;
        BenchmarkStepNumber = SelectedProcess is null ? 1 : a < RunComparer.MinRuns ? 2 : b == 0 ? 3 : b < RunComparer.MinRuns ? 4 : 5;
        BenchmarkStep = BenchmarkStepNumber switch
        {
            1 => Loc.Instance["Bench_Step1"],
            2 => Loc.Instance.Format("Bench_Step2", a),
            3 => Loc.Instance["Bench_Step3"],
            4 => Loc.Instance.Format("Bench_Step4", b),
            _ => Loc.Instance["Bench_StepDone"],
        };
        BenchmarkStepLabel = BenchmarkStepNumber <= 4 ? Loc.Instance.Format("Bench_StepOf", BenchmarkStepNumber) : Loc.Instance["Bench_StepLabelDone"];
        CanCaptureChanged();
        OnPropertyChanged(nameof(CanContinue));
        OnPropertyChanged(nameof(HasRuns));
        OnPropertyChanged(nameof(HasSets));
    }

    /// <summary>Everything the card says about the runs, again from the measured values and in the current language.</summary>
    internal void ShowRuns()
    {
        FillStartOptions();
        FillSetChoices();
        // The same sets as before keep their rows: somebody may be typing a name in one.
        var sets = (_saved?.Sets ?? []).Select(s => new SavedSetRow(s.Id, s.Name, BenchmarkText.AutomaticName(s), BenchmarkText.Conditions(s), Rename)).ToList();
        if (!sets.Select(r => (r.Id, r.AutomaticName, r.Details)).SequenceEqual(SavedSets.Select(r => (r.Id, r.AutomaticName, r.Details))))
        {
            SavedSets.Clear();
            foreach (var row in sets) SavedSets.Add(row);
        }

        RunSet? before = Before, after = After;
        ActivityList.Sync(Runs, [.. new[] { ("A", before), ("B", after) }.SelectMany(s => (s.Item2?.Runs ?? []).Select((run, i) => BenchmarkText.Row($"{s.Item1}{i + 1}", s.Item2!.Id, i, run)))]);

        IReadOnlyList<FrameStats> a = [.. before?.Stats ?? []], b = [.. after?.Stats ?? []];
        ComparisonText = Runs.Count == 0 ? "" : BenchmarkText.Average(a, b);
        RangesText = BenchmarkText.Ranges(a, b);
        LowComparisonText = BenchmarkText.Low(a, b);
        ChangeText = BenchmarkText.Change(a, b);
        AveragePlot = RunPlot.Of(a, b, r => r.AverageFps);
        LowPlot = RunPlot.Of(a, b, r => r.OnePercentLowFps);
        AveragePlotText = BenchmarkText.Plot(AveragePlot, "Bench_ChartAverage");
        LowPlotText = BenchmarkText.Plot(LowPlot, "Bench_ChartLow");
        LimitText = BenchmarkText.Limit(a, b) ?? "";
        ActivityList.Sync(OtherValues, BenchmarkText.Others(a, b));
        DifferencesText = before?.Context is not { } first || after?.Context is not { } second ? ""
            : BenchmarkText.Differences(MeasureContext.Differences(first, second), TitleOf) is { Count: > 0 } lines ? string.Join("\n", lines) : Loc.Instance["Bench_DiffNone"];
        ActivityList.Sync(Hints, [.. _newSetNote is { } note ? [Loc.Instance.Format(note.Key, note.Side)] : Array.Empty<string>(), .. BenchmarkText.Hints(before, after)]);
        NewDriverText = NewDriver();
        if (_benchmarkStatusText is { } s) BenchmarkStatus = Loc.Instance.Format(s.Key, s.Args);
        UpdateStep();
    }

    private void FillStartOptions()
    {
        StartChoice[] wanted = [.. new[] { 5, 10, 20 }.Select(s => new StartChoice(s, Loc.Instance.Format("Bench_StartAfter", s))), new(WithKey, Loc.Instance["Bench_StartKey"])];
        if (wanted.SequenceEqual(StartOptions)) return;
        ActivityList.Sync(StartOptions, wanted);
        // The row of the choice was built again: the list picks it again.
        OnPropertyChanged(nameof(StartAfter));
    }

    private void FillSetChoices()
    {
        SetChoice[] wanted = [.. (_saved?.Sets ?? []).Select(s => new SetChoice(s.Id, BenchmarkText.NameOf(s))), new(NewSet, Loc.Instance["Bench_NewSet"])];
        if (wanted.SequenceEqual(SetChoices)) return;
        int? before = BeforeSet, after = AfterSet;
        _selecting = true;
        ActivityList.Sync(SetChoices, wanted);
        _selecting = false;
        Select(before, after);
        OnPropertyChanged(nameof(BeforeSet));
        OnPropertyChanged(nameof(AfterSet));
    }

    /// <summary>
    /// The driver or Windows changed since the newest runs of this game: the moment to measure again. Says how, depending on
    /// whether B is still open.
    /// </summary>
    private string NewDriver()
    {
        var last = _saved?.Sets.SelectMany(s => s.Runs).Where(r => r.Context is not null).MaxBy(r => r.Captured)?.Context;
        if (last is null || (_read is { } read && ReferenceEquals(read.Scan, _owner.Profile) ? read.Conditions : _owner.Profile) is not { } profile) return "";
        var changed = MeasureContext.Differences(last, MeasureContext.Of(profile, [], null));
        var line = changed.Select(d => d.Part switch
        {
            ContextPart.GraphicsDriver => Loc.Instance.Format("Bench_DriverNew", d.Before.GraphicsDriver, d.After.GraphicsDriver),
            ContextPart.Windows => Loc.Instance.Format("Bench_WindowsNew", d.Before.Windows, d.After.Windows),
            _ => null,
        }).OfType<string>().FirstOrDefault();
        return line is null ? "" : line + " " + Loc.Instance[After is null ? "Bench_NewCaptureB" : "Bench_NewContinue"];
    }

    // ---------------- The list of games ----------------

    /// <summary>File descriptions by exe path: read once per program, the list is filled again each time it opens.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> _descriptions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The programs with a window, from this PC's processes; tests give their own list.</summary>
    internal Func<IReadOnlyList<GameProcess>>? ListWindows { get; set; }

    private IReadOnlyList<GameProcess> ProgramsWithAWindow()
    {
        var list = new List<GameProcess>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.Id == Environment.ProcessId) continue;
                    var exe = p.ProcessName + ".exe";
                    var path = Optimizer.Core.Activity.ProcessSnapshotReader.ImagePath(p.Id);
                    list.Add(new GameProcess(exe, WindowName(exe, path is null ? null : _descriptions.GetOrAdd(path, Description), p.MainWindowTitle), path));
                }
                catch (Exception)
                {
                    // protected process, or it ended meanwhile
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Running games and programs with a window, then the games of the scan that are not running; listing processes runs
    /// off the UI thread. Runs when the page loads and each time the list opens, so a game started after that is there.
    /// The list changes in place: an open list does not flicker and the picked game stays picked.
    /// </summary>
    [RelayCommand]
    private async Task RefreshProcessesAsync()
    {
        var games = _owner.Profile?.Software?.Games ?? [];
        var windows = await Task.Run(ListWindows ?? ProgramsWithAWindow);
        var selected = SelectedProcess;
        ActivityList.Sync(Processes, GameList(games, windows));
        // Taking the picked game's row out (its name changed) clears the pick: it comes back while the game is there.
        // With none picked, the game of the runs on screen (saved before a restart) is picked once it runs.
        selected ??= _saved?.Game;
        SelectedProcess = selected is not null && Processes.FirstOrDefault(p => SameProgram(p.Exe, selected)) is { } row ? row.Exe : null;
        UpdateStep();
    }

    /// <summary>Counts the games picked from elsewhere (<see cref="ChooseGameAsync"/>): the page then shows the list with the pick.</summary>
    [ObservableProperty] private int _gamesChosen;

    /// <summary>From a game's row on the Games page: picks the game, also one the last scan does not know yet. Not while a run is recorded.</summary>
    internal async Task ChooseGameAsync(string exe, string title)
    {
        await PickAsync(exe, title);
        GamesChosen++;
    }

    internal async Task PickAsync(string exe, string title)
    {
        if (!CanPickGame) return;
        await RefreshProcessesAsync();
        var row = Processes.FirstOrDefault(p => SameProgram(p.Exe, exe));
        // A name PresentMon cannot take is not offered.
        if (row is null && PresentMon.IsSafeProcessName(exe)) Processes.Add(row = new GameProcess(exe, title) { Status = Loc.Instance["Bench_NotRunning"] });
        if (row is not null) SelectedProcess = row.Exe;
    }

    private static string? Description(string path)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(path).FileDescription;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// A program's name in the list: its file description ("Google Chrome"), else its window title, else the exe name.
    /// A description that only repeats the exe name says nothing (many games ship one like that). A program that runs
    /// others (Java) is named by its window: Minecraft's says "Minecraft 1.21", its description names only Java.
    /// </summary>
    internal static string WindowName(string exe, string? description, string? windowTitle)
    {
        if (GameCatalog.HostPrograms.Contains(exe) && windowTitle?.Trim() is { Length: > 0 } window) return window;
        if (description?.Trim() is { Length: > 0 } d && !string.Equals(d, Path.GetFileNameWithoutExtension(exe), StringComparison.OrdinalIgnoreCase)
            && !string.Equals(d, exe, StringComparison.OrdinalIgnoreCase)) return d;
        return windowTitle?.Trim() is { Length: > 0 } t ? t : exe;
    }

    /// <summary>
    /// What can be measured now comes first: the scan's games that run, under their own names, then the other programs
    /// with a window. Below them, marked, the installed games that are not running. Each part by name, one row per exe;
    /// names PresentMon cannot take safely stay out.
    /// </summary>
    internal static List<GameProcess> GameList(IEnumerable<InstalledGame> games, IEnumerable<GameProcess> windows)
    {
        var open = windows.Where(w => PresentMon.IsSafeProcessName(w.Exe)).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<GameProcess> running = [], idle = [];
        foreach (var g in games)
        {
            var title = string.IsNullOrWhiteSpace(g.Name) ? null : g.Name.Trim();
            // The scan's program is the key of the row and of the saved runs, also while the game runs as another one.
            var exe = Path.GetFileName(g.Executable) is { Length: > 0 } main && PresentMon.IsSafeProcessName(main) ? main : null;
            if (RunningAs(g, open) is { } window)
            {
                if (seen.Add(exe ?? window.Exe)) running.Add(new GameProcess(exe ?? window.Exe, title ?? window.Title, window.Path) { IsGame = true });
                seen.Add(window.Exe);
            }
            else if (exe is not null && !idle.Any(i => string.Equals(i.Exe, exe, StringComparison.OrdinalIgnoreCase)))
            {
                idle.Add(new GameProcess(exe, title ?? exe) { Status = Loc.Instance["Bench_NotRunning"], IsGame = true });
            }
        }
        // A game no launcher lists (Roblox) is known by its file name.
        var others = open.Where(w => seen.Add(w.Exe)).Select(w => CatalogData.Current.Games.OfProcess(w.Exe) is { } known ? w with { Title = known.Name, IsGame = true } : w).ToList();
        var byName = StringComparer.CurrentCultureIgnoreCase;
        return [.. running.OrderBy(g => g.Title, byName), .. others.OrderBy(w => w.Title, byName), .. idle.Where(i => !seen.Contains(i.Exe)).OrderBy(g => g.Title, byName)];
    }

    /// <summary>
    /// The window of a game: one of its known programs, else another program from its folder. Two games can share a file
    /// name (Path of Exile 1 and 2), so the folder has to fit when Windows says it.
    /// </summary>
    private static GameProcess? RunningAs(InstalledGame game, IReadOnlyList<GameProcess> windows) =>
        windows.FirstOrDefault(w => game.HasProgram(w.Exe) && (w.Path is null || game.OwnsProgram(w.Path))) ?? windows.FirstOrDefault(w => game.OwnsProgram(w.Path));

    /// <summary>
    /// The program to measure for the picked one: itself, or the one its game really runs as, when the scan's guess is not
    /// running but another program from the game's folder is.
    /// </summary>
    internal async Task<GameProcess> RunningProgramAsync(string exe)
    {
        var windows = (await Task.Run(ListWindows ?? ProgramsWithAWindow)).Where(w => PresentMon.IsSafeProcessName(w.Exe)).ToList();
        if (windows.FirstOrDefault(w => SameProgram(w.Exe, exe)) is { } itself) return itself;
        var game = _owner.Profile?.Software?.Games.FirstOrDefault(g => g.HasProgram(exe));
        return (game is null ? null : RunningAs(game, windows)) ?? new GameProcess(exe, exe);
    }

    /// <summary>Developer aid (--trial-demo): the countdown of a series, standing still.</summary>
    internal void ShowSeriesDemo()
    {
        IsCapturing = true;
        _seriesRun = 1;
        ShowCountdown(8);
    }

    /// <summary>Developer aid (--bench-demo): a finished comparison of a made-up game. Nothing is recorded, read or written.</summary>
    internal void ShowDemo()
    {
        _savedRunsShown = _demo = true;
        var day = new DateTime(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc);
        var context = new MeasureContext
        {
            GraphicsCard = "NVIDIA GeForce RTX 4070", GraphicsDriver = "610.47", Windows = "26300.9550", Width = 2560, Height = 1440, RefreshHz = 164.9, MemoryMts = 6000, PowerPlan = "Balanced",
        };
        SavedRun Run(int minute, double fps, double low, int spikes, double latency, MeasureContext at) => new(day.AddMinutes(minute),
            new FrameStats((int)(fps * 60), 60, fps, low, 1000 / low, "Hardware: Independent Flip")
            {
                PointOnePercentLowFps = low * 0.82, Spikes = spikes, LongestFrameMs = 41, DisplayedFps = fps, DroppedShare = 0, GeneratedShare = 0, GpuBusyShare = 0.71, CpuBusyShare = 0.96,
                LatencyMs = latency, LatencySource = LatencySource.Frame, Limit = FrameLimit.NotGraphicsCard, BehindShare = minute == 2 ? 0.12 : 0,
            }, at);
        var later = context with { GraphicsDriver = "621.10" };
        _saved = new SavedBenchmark("game.exe", day.AddMinutes(20),
        [
            new RunSet(1, [Run(0, 141.2, 98.4, 6, 17.9, context), Run(2, 142.6, 97.1, 7, 17.6, context), Run(4, 140.9, 99.0, 5, 18.1, context)]) { Name = "Baseline" },
            new RunSet(2, [Run(14, 147.8, 109.3, 2, 16.8, later), Run(16, 146.5, 108.1, 3, 17.0, later), Run(18, 148.3, 110.6, 2, 16.7, later)]),
        ]) { Title = "Game", Before = 1, After = 2 };
        Processes.Clear();
        Processes.Add(new GameProcess("game.exe", "Game"));
        SelectedProcess = "game.exe";
        Show(_saved);
        ShowsSets = true;
    }
}
