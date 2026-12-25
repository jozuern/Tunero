using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <param name="Minutes">The longest a recording may take.</param>
public sealed record LengthChoice(int Minutes, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// "What limits my game": records while the user plays (<see cref="PlayRecorder"/>) and says afterwards what the numbers
/// carry (<see cref="PlayVerdict"/>). The game, the start after some seconds or with a key, and the tones are the
/// benchmark's, which stands below it on the page and never records at the same time.
/// </summary>
/// <param name="pause">Closes the page's own readers before a recording: two disk traces of one app must not meet.</param>
/// <param name="ended">The page's readers may go on.</param>
/// <param name="openCheck">Shows the check with this id.</param>
/// <param name="isOpen">Whether the last scan found something to do in the check with this id: only then a sentence leads to it.</param>
public sealed partial class PlayCheckViewModel : ObservableObject
{
    private readonly IPageHost _owner;
    private readonly IDialogs _dialogs;
    private readonly BenchmarkViewModel _benchmark;
    private readonly Action _pause, _ended;
    private readonly Action<string> _openCheck;
    private readonly Func<string, bool> _isOpen;

    public PlayCheckViewModel(IPageHost owner, IDialogs dialogs, BenchmarkViewModel benchmark, Action pause, Action ended, Action<string> openCheck, Func<string, bool> isOpen)
    {
        (_owner, _dialogs, _benchmark, _pause, _ended, _openCheck, _isOpen) = (owner, dialogs, benchmark, pause, ended, openCheck, isOpen);
        benchmark.PropertyChanged += BenchmarkChanged;
    }

    /// <summary>The saved results lie beside the benchmark's.</summary>
    private string Folder => _benchmark.BenchFolder;

    /// <summary>Records a game; tests give a made-up session, the app PresentMon and its own readers.</summary>
    internal Func<PlayRequest, CancellationToken, Task<PlaySession?>>? Record { get; init; }

    /// <summary>Stops the trace session at once, for the end of the app.</summary>
    internal Action StopSession { get; init; } = PresentMon.StopSession;

    /// <summary>Names of the programs in the result, as in the live readings.</summary>
    internal Func<Optimizer.Core.Activity.IProgramNames>? Names { get; init; }

    // ---------------- The result on screen ----------------

    private PlayResult? _result;

    public ObservableCollection<PlayRow> Rows { get; } = [];
    public ObservableCollection<string> Notes { get; } = [];

    /// <summary>Which game, when, how long and how fast; empty without a result.</summary>
    [ObservableProperty] private string _head = "";

    [ObservableProperty] private PlayPlot? _plot;
    [ObservableProperty] private string _plotText = "";
    [ObservableProperty] private string _plotTop = "";
    [ObservableProperty] private string _plotStart = "";
    [ObservableProperty] private string _plotEnd = "";

    private bool _latestShown;

    /// <summary>The page was opened, or the language changed: the texts again, and the first time the last result.</summary>
    public async Task LoadAsync()
    {
        FillLengths();
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(StartOff));
        if (!_latestShown)
        {
            _latestShown = true;
            var picked = _benchmark.SelectedProcess;
            if (_result is null) _result = await Task.Run(() => picked is null ? PlayStore.Latest(Folder) : PlayStore.Load(Folder, picked));
        }
        Show();
        if (_statusText is { } s) Status = Loc.Instance.Format(s.Key, s.Args);
    }

    /// <summary>
    /// The results of the last scan are others: which sentences lead to a check. The checks looked at the PC during the scan
    /// and not at the game, so the page of one that passed would say the opposite of the sentence.
    /// </summary>
    internal void ResultsChanged() =>
        ActivityList.Sync(Rows, _result is null ? [] : [.. PlayCheckText.Rows(_result.Verdict).Select(r => r.Check is { } check && !_isOpen(check) ? r with { Check = null } : r)]);

    private void Show()
    {
        ResultsChanged();
        ActivityList.Sync(Notes, _result is null ? [] : PlayCheckText.Notes(_result.Verdict));
        Head = _result is null ? "" : PlayCheckText.Head(_result);
        var plot = _result?.Plot;
        PlotText = plot is null ? "" : PlayCheckText.Describe(plot);
        PlotTop = plot is null ? "" : Loc.Instance.Format("Play_GraphTop", Loc.Instance.Format("{0:0}", plot.Top));
        var began = _result?.PlotStarted ?? _result?.Started ?? default;
        PlotStart = plot is null ? "" : DateText.Clock(began.ToLocalTime());
        PlotEnd = plot is null ? "" : DateText.Clock(began.AddSeconds(plot.Seconds).ToLocalTime());
        Plot = plot;
    }

    /// <summary>The benchmark's game list is this card's too: another game brings its own last result.</summary>
    private void BenchmarkChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(BenchmarkViewModel.IsCapturing) or nameof(BenchmarkViewModel.SelectedProcess))) return;
        OnPropertyChanged(nameof(CanToggle));
        OnPropertyChanged(nameof(StartOff));
        if (e.PropertyName != nameof(BenchmarkViewModel.SelectedProcess)) return;
        // Null is the moment the list is filled again, not a choice.
        if (_benchmark.SelectedProcess is not { } game || IsRecording || BenchmarkViewModel.SameProgram(game, _result?.Game) || _demo) return;
        Disarm();
        _result = PlayStore.Load(Folder, game);
        ClearStatus();
        Show();
    }

    [RelayCommand]
    private void OpenCheck(PlayRow row)
    {
        if (row.Check is { } check) _openCheck(check);
    }

    [RelayCommand]
    private void Copy()
    {
        if (_result is null) return;
        if (_benchmark.CopyText(PlayCheckText.Report(_result))) _owner.ShowResult(Loc.Instance["Bench_Copied"]);
        else _owner.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    [RelayCommand]
    private void Delete()
    {
        if (IsRecording || _result is not { } result) return;
        if (!_dialogs.Ask(Loc.Instance["Play_DeleteTitle"], Loc.Instance.Format("Play_DeleteText", result.Title ?? result.Game), Loc.Instance["Bench_DeletePrimary"])) return;
        if (!_demo && !PlayStore.Delete(Folder, result.Game))
        {
            _owner.ShowResult(Loc.Instance["Play_NotDeleted"], InfoBarSeverity.Warning);
            return;
        }
        _result = null;
        _demo = false;
        ClearStatus();
        Show();
        Deleted++;
    }

    /// <summary>Counts the deletions: the button goes with the result, so the page puts the focus elsewhere.</summary>
    [ObservableProperty] private int _deleted;

    // ---------------- Recording ----------------

    public ObservableCollection<LengthChoice> Lengths { get; } = [];

    /// <summary>The longest a recording may take, in minutes. Null is the moment the list is filled again.</summary>
    [ObservableProperty] private int? _minutes = 15;

    private void FillLengths()
    {
        LengthChoice[] wanted = [.. new[] { 5, 15, 60, 180, 360 }.Select(m => new LengthChoice(m, PlayCheckText.Length(m * 60)))];
        if (wanted.SequenceEqual(Lengths)) return;
        var minutes = Minutes ?? 15;
        ActivityList.Sync(Lengths, wanted);
        // The row of the choice was built again: the list picks it again.
        Minutes = minutes;
        OnPropertyChanged(nameof(Minutes));
    }

    /// <summary>From the start until the result: the wait before it, the recording and the work on it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(CanToggle), nameof(CanChoose))]
    private bool _isRecording;

    /// <summary>The key is taken and waits for a press.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(CanToggle), nameof(CanChoose))]
    private bool _isArmed;

    /// <summary>One button for start and stop, so the keyboard focus stays on it.</summary>
    public string ButtonText => Loc.Instance[IsRecording || IsArmed ? "Common_Stop" : "Play_Start"];

    public bool CanToggle => IsRecording || IsArmed || _benchmark is { SelectedProcess: not null, IsCapturing: false };

    /// <summary>Why it is off: the benchmark below records, or no game is chosen.</summary>
    public string? StartOff => CanToggle ? null
        : _benchmark.IsCapturing ? Loc.Instance.Format("Off_WaitRecording", Loc.Instance["Bench_Title"]) : Loc.Instance["Off_PickGame"];

    /// <summary>Game, length and start hold still while a recording waits or runs.</summary>
    public bool CanChoose => !IsRecording && !IsArmed;

    private CancellationTokenSource? _stop, _keyTime;
    private int _key;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleAsync()
    {
        if (IsRecording || IsArmed) Stop();
        else if (!CanToggle) return;
        else if (_benchmark.StartAfter is > 0 and var seconds) await RecordAsync(seconds);
        else Arm();
    }

    private void Arm()
    {
        _benchmark.Disarm();
        if (_benchmark.Key.Take(KeyPressed) is not { } key)
        {
            SetStatus("Bench_KeyTaken", BenchmarkViewModel.KeyName(9), BenchmarkViewModel.KeyName(10), BenchmarkViewModel.KeyName(11));
            _benchmark.Say(Status);
            return;
        }
        _key = key;
        IsArmed = true;
        SetStatus("Play_Armed", BenchmarkViewModel.KeyName(key));
        _benchmark.Say(Status);
        _keyTime = new CancellationTokenSource();
        ReleaseLaterAsync(_keyTime.Token).Forget("play check key");
    }

    /// <summary>The first press starts the recording, the next one ends it.</summary>
    private void KeyPressed()
    {
        if (IsRecording) EndRecording();
        else if (IsArmed) RecordAsync(BenchmarkViewModel.DelayAfterKey).Forget("play check");
    }

    private async Task ReleaseLaterAsync(CancellationToken ct)
    {
        try
        {
            await _benchmark.Wait(BenchmarkViewModel.KeyTime, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (ct.IsCancellationRequested || !IsArmed) return;
        Disarm();
        SetStatus("Bench_KeyReleased");
        _benchmark.Say(Status);
    }

    private void Disarm()
    {
        _keyTime?.Cancel();
        _keyTime = null;
        if (!IsArmed) return;
        _benchmark.Key.Release();
        IsArmed = false;
        if (!IsRecording) ClearStatus();
    }

    /// <summary>PresentMon needs a moment to write the rest of its file, so the card says at once that the recording is over.</summary>
    private void EndRecording()
    {
        if (_stop is not { IsCancellationRequested: false } stop) return;
        stop.Cancel();
        SetStatus("Play_Ending");
    }

    /// <summary>Ends the recording and keeps what there is, or the wait for the key.</summary>
    private void Stop()
    {
        if (IsRecording)
        {
            EndRecording();
            return;
        }
        Disarm();
        SetStatus("Bench_KeyStopped");
        _benchmark.Say(Status);
    }

    /// <summary>Another page: a key nobody sees any more goes back. A recording goes on.</summary>
    public void PageShown(bool shown)
    {
        if (!shown && !IsRecording) Disarm();
    }

    /// <summary>At exit: the trace session ends now, and PresentMon with it. A result there is not.</summary>
    public void Close()
    {
        Disarm();
        if (!IsRecording) return;
        _stop?.Cancel();
        StopSession();
    }

    private async Task<PlaySession?> RecordWithPresentMonAsync(PlayRequest request, CancellationToken stop)
    {
        var frames = new PresentMonFrames(_owner.Services.Context.Processes, () => PresentMon.Extract(AppServices.ToolsFolder), DataPaths.Captures);
        var names = Names!();
        // Which program uses a drive tells only the kernel's trace, and only to an administrator.
        var drivePrograms = !request.IsLong && DataPaths.ProcessIsElevated;
        return await new PlayRecorder(frames, () => PlayReader.Open(request.Program, names, drivePrograms, _benchmark.ProgramInFront)).RecordAsync(request, stop);
    }

    private async Task RecordAsync(int delay)
    {
        if (_benchmark.SelectedProcess is not { } game || IsRecording || _benchmark.IsCapturing) return;
        _keyTime?.Cancel();
        if (!IsArmed) _benchmark.Disarm();
        var length = TimeSpan.FromMinutes(Minutes ?? 15);
        var title = _benchmark.TitleOfGame(game) ?? game;
        IsRecording = _benchmark.OtherRecording = true;
        _stop = new CancellationTokenSource();
        using var watching = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        bool began = false, kept = false;
        try
        {
            _pause();
            var program = await _benchmark.RunningProgramAsync(game);
            var limits = MeasureContext.LimitsOf(await _benchmark.ReadConditions());
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ShowCountdown(delay);
            _benchmark.Say(Status);
            var watch = WatchAsync(delay, started.Task, title, length, () => began = true, watching.Token);
            var session = await (Record ?? RecordWithPresentMonAsync)(new PlayRequest(program.Exe, length, delay) { Limits = limits, Started = () => started.TrySetResult() }, _stop.Token);
            await watching.CancelAsync();
            await watch;
            if (session is null)
            {
                SetStatus(_stop.IsCancellationRequested ? "Play_Stopped" : "Bench_NoFrames");
            }
            else
            {
                SetStatus("Play_Ending");
                _result = await Task.Run(() => PlayResult.Of(session, game, title));
                _demo = false;
                kept = true;
                Show();
                if (Save(_result)) ClearStatus();
                else SetStatus("Play_NotSaved");
            }
        }
        catch (CaptureFailedException ex)
        {
            SetStatus("Bench_TraceFailed", ex.ExitCode);
        }
        catch (Exception ex)
        {
            Log.Error("playcheck", "recording failed", ex);
            SetStatus("Result_Error", ex.Message);
        }
        finally
        {
            await watching.CancelAsync();
            _stop.Dispose();
            _stop = null;
            IsRecording = _benchmark.OtherRecording = false;
            // One press starts it and one ends it: the key goes back with the result.
            var status = _statusText;
            Disarm();
            if (status is { } s) SetStatus(s.Key, s.Args);
            _ended();
        }
        if (began && _benchmark.PlaySound) _benchmark.PlayTones(2).Forget("play check tone");
        SayEnd(kept);
    }

    /// <summary>Counts the delay down and says when it records. After that nothing on screen moves until the end: that would cost the game something.</summary>
    private async Task WatchAsync(int delay, Task started, string title, TimeSpan length, Action recording, CancellationToken ended)
    {
        try
        {
            await started.WaitAsync(ended);
            // It can have failed before the window came to hear of the start: the reason on screen stays.
            ended.ThrowIfCancellationRequested();
            for (var left = delay; left > 0; left--)
            {
                ShowCountdown(left);
                await _benchmark.Wait(TimeSpan.FromSeconds(1), ended);
            }
            recording();
            var (since, longest) = (DateText.Clock(DateTime.Now), PlayCheckText.Length(length.TotalSeconds));
            if (IsArmed) SetStatus("Play_RecordingKey", title, since, longest, BenchmarkViewModel.KeyName(_key));
            else SetStatus("Play_Recording", title, since, longest);
            if (_benchmark.PlaySound) _benchmark.PlayTones(1).Forget("play check tone");
        }
        catch (OperationCanceledException)
        {
            // It is over already.
        }
    }

    private void ShowCountdown(int left)
    {
        if (IsArmed) SetStatus("Bench_KeyPressed");
        else SetStatus(_benchmark.PlaySound ? "Bench_GoBackTones" : "Bench_GoBack", left);
    }

    private bool Save(PlayResult result)
    {
        try
        {
            PlayStore.Save(Folder, result);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("playcheck", $"result not saved: {ex.Message}");
            return false;
        }
    }

    // ---------------- Status and speech ----------------

    [ObservableProperty] private string _status = "";

    /// <summary>The status as a text key and its values, so a language switch can format it again.</summary>
    private (string Key, object?[] Args)? _statusText;

    private void SetStatus(string key, params object?[] args)
    {
        _statusText = (key, args);
        Status = Loc.Instance.Format(key, args);
    }

    private void ClearStatus()
    {
        _statusText = null;
        Status = "";
    }

    /// <summary>What was said while the game was in front: screen readers drop what a program in the background says.</summary>
    private string? _unheard;

    private void SayEnd(bool kept)
    {
        var text = string.Join(" ", new[] { Status, kept ? Loc.Instance.Format("Play_Done", string.Join(" ", Rows.Take(3).Select(r => r.Text))) : "" }.Where(t => t.Length > 0));
        _benchmark.Say(text);
        _unheard = _benchmark.ProgramInFront() is { } front && !BenchmarkViewModel.SameProgram(front, Path.GetFileName(Environment.ProcessPath)) ? text : null;
    }

    /// <summary>Tunero is in front again: the end that nobody could hear is said once more.</summary>
    public void WindowActivated()
    {
        if (_unheard is not { } text) return;
        _unheard = null;
        _benchmark.Say(text);
    }

    // ---------------- From elsewhere ----------------

    /// <summary>Counts the games picked from elsewhere (<see cref="ChooseGameAsync"/>): the page then shows the card with the pick.</summary>
    [ObservableProperty] private int _gamesChosen;

    /// <summary>From a game's row on the Games page. While something records the card is only shown.</summary>
    internal async Task ChooseGameAsync(string exe, string title)
    {
        if (!IsRecording) await _benchmark.PickAsync(exe, title);
        GamesChosen++;
    }

    /// <summary>The result shown is made up (--play-demo): nothing is written or deleted.</summary>
    private bool _demo;

    /// <summary>Developer aid (--play-demo): a finished recording of a made-up game.</summary>
    internal void ShowDemo()
    {
        const double minute = 60_000;
        PlayLine Line(PlayFinding kind) => new(kind);
        var started = new DateTime(2026, 12, 23, 18, 0, 0, DateTimeKind.Local).ToUniversalTime();
        var random = new Random(3);
        var marks = Enumerable.Range(0, 14).Select(i => new PlayMark((i + 0.4 + random.NextDouble() / 3) / 14, 38 + random.NextDouble() * 60)).ToList();
        var values = Enumerable.Range(0, 240).Select(i => i is > 160 and < 172 ? 33.3 : 11.6 + 1.4 * Math.Sin(i / 9.0) + random.NextDouble() * 0.8).ToList();
        _result = new PlayResult("game.exe", started, new PlayVerdict(
            Line(PlayFinding.GraphicsCard) with { Share = 0.82 },
            [Line(PlayFinding.GraphicsMemoryFull) with { Share = 0.47, Value = 7.8 * 1024 * 1024 * 1024, Total = 8.0 * 1024 * 1024 * 1024 }],
            [Line(PlayFinding.Spikes) with { Count = 23, Of = 14, Share = 19.2, Value = 98 }, Line(PlayFinding.BusyProgram) with { Name = "Backup", Count = 9, Of = 14, Share = 0.021 }, Line(PlayFinding.PerhapsChance) with { Count = 2, Of = 14 }, Line(PlayFinding.Unexplained) with { Count = 3, Of = 14 }],
            [Line(PlayFinding.Drop) with { At = started.AddMilliseconds(8 * minute), Seconds = 36, Value = 30, Total = 84, With = [Line(PlayFinding.Steady) with { Value = 30 }] }],
            [Line(PlayFinding.Behind) with { Share = 0.06 }]) { Seconds = 720, AverageFps = 81, SpikeCount = 23 }, new PlayPlot(values, marks, 100, 720)) { Title = "Example Game" };
        _demo = _latestShown = true;
        Show();
    }
}
