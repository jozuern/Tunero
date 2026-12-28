using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Measure;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>Where the guided test stands.</summary>
public enum TrialStep
{
    /// <summary>Only its heading and the button that starts it.</summary>
    Closed,

    /// <summary>The game and what to test are picked.</summary>
    Setup,

    /// <summary>The runs before the change; also after one failed, until it is tried again.</summary>
    Before,

    /// <summary>The change is next.</summary>
    Change,

    /// <summary>The change is made, the runs after it are next.</summary>
    Ready,

    /// <summary>The runs after the change; also after one failed.</summary>
    After,

    /// <summary>The answer, and the choice to keep the changes or to take them back.</summary>
    Result,

    /// <summary>Stopped while the changes of the test are made: the same choice without an answer.</summary>
    Stopped,

    /// <summary>Over: what is on now.</summary>
    Ended,
}

/// <summary>A change the test can make, with a box.</summary>
public sealed partial class TrialChangeRow(TweakDefinition tweak, string title, string? text) : ObservableObject
{
    public TweakDefinition Tweak { get; } = tweak;
    public string Title { get; } = title;

    /// <summary>What it does, in one line.</summary>
    public string? Text { get; } = text;

    [ObservableProperty] private bool _isTicked;

    internal Action<TrialChangeRow>? Ticked { get; set; }
    partial void OnIsTickedChanged(bool value) => Ticked?.Invoke(this);

    // What screen readers announce for this row.
    public override string ToString() => Title;
}

/// <summary>
/// "Before and after": measures a game, makes the chosen changes, measures again and compares, one step after the other.
/// A guided way through what is there: the runs are the frame rate benchmark's (<see cref="BenchmarkViewModel"/>) and stay
/// saved there, the changes go through the runner and can be undone like every other. What the test changed is what the
/// backups say, before against after, so taking it back means exactly those changes, and stopping always says what is on.
/// </summary>
/// <param name="openBenchmark">Opens the benchmark's own card, for all runs and for what is changed by hand.</param>
public sealed partial class BeforeAfterViewModel : ObservableObject
{
    private readonly IPageHost _owner;
    private readonly Action _openBenchmark;

    /// <summary>The user's own ticks, by id: they survive a scan that fills the list again.</summary>
    private readonly Dictionary<string, bool> _ticks = new(StringComparer.Ordinal);

    // The test that runs: the game, the sets of its runs, and what it changes.
    private string _game = "", _gameTitle = "";
    private int? _before, _after;
    private bool _off;
    private IReadOnlyList<TweakDefinition> _chosen = [], _changed = [];
    private RunSet? _runsBefore, _runsAfter;

    /// <summary>The last sentence of a test that is over: its text key and the changes it names.</summary>
    private (string Key, IReadOnlyList<TweakDefinition> Tweaks) _end = ("Trial_StoppedClean", []);

    /// <summary>What stands in the way of the step, as a text key; the reason of a run that failed is the benchmark's status.</summary>
    private string? _note;

    internal BeforeAfterViewModel(IPageHost owner, BenchmarkViewModel benchmark, Action openBenchmark)
    {
        _owner = owner;
        _openBenchmark = openBenchmark;
        Benchmark = benchmark;
        benchmark.Processes.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoGameRuns));
        benchmark.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(BenchmarkViewModel.SelectedProcess):
                    // "It is not running" was about the game picked before.
                    if (Step == TrialStep.Setup) SetNote(null);
                    NotifyCommands();
                    break;
                case nameof(BenchmarkViewModel.CanPickGame): NotifyStep(); break;
                case nameof(BenchmarkViewModel.BenchmarkStatus): OnPropertyChanged(nameof(Status)); break;
                case nameof(BenchmarkViewModel.CaptureSeconds): OnPropertyChanged(nameof(RunsText)); break;
                case nameof(BenchmarkViewModel.BeforeOff): OnPropertyChanged(nameof(MeasureOff)); break;
            }
        };
    }

    public BenchmarkViewModel Benchmark { get; }

    [ObservableProperty] private TrialStep _step;

    partial void OnStepChanged(TrialStep value)
    {
        _note = null;
        NotifyStep();
    }

    private void NotifyStep() => OnPropertyChanged(string.Empty);

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (string.IsNullOrEmpty(e.PropertyName)) NotifyCommands();
    }

    /// <summary>A scan or a change ended or began: the buttons that change something follow.</summary>
    internal void GateChanged()
    {
        ChangeCommand.NotifyCanExecuteChanged();
        TakeBackCommand.NotifyCanExecuteChanged();
    }

    private void NotifyCommands()
    {
        MeasureCommand.NotifyCanExecuteChanged();
        ChangeCommand.NotifyCanExecuteChanged();
        MeasureAgainCommand.NotifyCanExecuteChanged();
        TakeBackCommand.NotifyCanExecuteChanged();
    }

    // ---------------- What the steps show ----------------

    public bool IsClosed => Step == TrialStep.Closed;
    public bool IsOpen => !IsClosed;
    public bool IsSetup => Step == TrialStep.Setup;
    public bool IsMeasuring => Step is TrialStep.Before or TrialStep.After && Benchmark.IsCapturing;

    /// <summary>A run failed: its reason, and the button to try again.</summary>
    public bool HasFailed => Step is TrialStep.Before or TrialStep.After && !Benchmark.IsCapturing;
    public bool IsChange => Step == TrialStep.Change;
    public bool IsReady => Step == TrialStep.Ready;
    public bool IsResult => Step == TrialStep.Result;

    /// <summary>The changes of the test are on and wait for a decision.</summary>
    public bool Decides => Step is TrialStep.Result or TrialStep.Stopped;
    public bool IsEnded => Step == TrialStep.Ended;

    /// <summary>Nothing is changed, so nothing is lost: the view folds up again.</summary>
    public bool CanClose => Step is TrialStep.Setup or TrialStep.Ended;

    /// <summary>Stop is there while something of the test is still to come.</summary>
    public bool CanStop => Step is TrialStep.Before or TrialStep.Change or TrialStep.Ready or TrialStep.After;

    /// <summary>1 to 4 for the marks above the step; 0 once the test is over.</summary>
    public int StepNumber => Step switch
    {
        TrialStep.Setup => 1,
        TrialStep.Before => 2,
        TrialStep.Change or TrialStep.Ready or TrialStep.After => 3,
        TrialStep.Result => 4,
        _ => 0,
    };

    public string? StepLabel => StepNumber == 0 ? null : T("Bench_StepOf", StepNumber);

    public string StepTitle => T(Step switch
    {
        TrialStep.Setup => "Trial_Setup",
        TrialStep.Before => "Trial_Before",
        TrialStep.Change => _off ? "Trial_ChangeOff" : "Trial_ChangeOn",
        TrialStep.Ready or TrialStep.After => "Trial_After",
        TrialStep.Result => "Trial_Result",
        TrialStep.Stopped => "Trial_Stopped",
        _ => "Trial_Ended",
    });

    /// <summary>One or two sentences on what to do now.</summary>
    public string? StepText => Step switch
    {
        TrialStep.Setup => T("Trial_SetupText"),
        TrialStep.Change => T("Trial_Measured", Fps(_runsBefore)),
        TrialStep.Ready => T("Trial_ReadyText"),
        TrialStep.Stopped => T(_off ? "Trial_StoppedOff" : "Trial_StoppedOn"),
        TrialStep.Ended => T(_end.Key),
        _ => null,
    };

    /// <summary>The changes the step speaks of, one line each.</summary>
    public string? Names => (Step switch
    {
        TrialStep.Change => _chosen,
        TrialStep.Ready or TrialStep.Result or TrialStep.Stopped => StillChanged(),
        TrialStep.Ended => _end.Tweaks,
        _ => [],
    }) is { Count: > 0 } tweaks ? string.Join("\n", tweaks.Select(TitleOf)) : null;

    /// <summary>"Turned on for this test", above <see cref="Names"/>.</summary>
    public string? NamesTitle => Names is null ? null : Step switch
    {
        TrialStep.Change => T(_off ? "Trial_WillOff" : "Trial_WillOn"),
        TrialStep.Ended => null,
        _ => T(_off ? "Trial_IsOff" : "Trial_IsOn"),
    };

    /// <summary>The countdown and the run that is on; after a failure its reason.</summary>
    public string Status => Step is TrialStep.Before or TrialStep.After && _note is null ? Benchmark.BenchmarkStatus : "";

    public string? Note => _note is null ? null : T(_note);

    private void SetNote(string? key)
    {
        if (_note == key) return;
        _note = key;
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(Status));
        if (key is not null) Benchmark.Say(T(key));
    }

    public string ChangeText => T(_off ? "Trial_DoOff" : "Trial_DoOn");

    // ---- 1: what to test ----

    /// <summary>The list below holds other programs too, so an empty list alone would not say it.</summary>
    public bool NoGameRuns => !Benchmark.Processes.Any(p => p is { IsGame: true, Status: "" });

    /// <summary>What can be turned on, or turned off again.</summary>
    public ObservableCollection<TrialChangeRow> Rows { get; } = [];

    /// <summary>The other direction: takes away what Tunero turned on, to see whether it helps at all.</summary>
    [ObservableProperty] private bool _turnsOff;

    partial void OnTurnsOffChanged(bool value)
    {
        OnPropertyChanged(nameof(TurnsOn));
        BuildRows();
    }

    public bool TurnsOn
    {
        get => !TurnsOff;
        set => TurnsOff = !value;
    }

    /// <summary>There is something for both directions, so there is a choice.</summary>
    [ObservableProperty] private bool _hasBothWays;

    [ObservableProperty] private string? _moreText;

    public bool HasNothing => Rows.Count == 0;

    public string RunsText => T("Trial_Runs", Benchmark.CaptureSeconds);

    /// <summary>
    /// What the runs can show: it counts at once or from the next start of the game, and is about the pictures the PC draws.
    /// The way of a click over the network or from the mouse, and a drive that fills up over months, are not in them.
    /// </summary>
    internal static bool CanTest(TweakDefinition t) => t.IsBatchSafe && t is { Restart: false, SignOut: false } && t.Category is not ("Network" or "Input" or "Storage")
        && t.Impact.Effect.Intersect([Effect.Fps, Effect.Lows, Effect.Stutter, Effect.Latency]).Any();

    private void BuildRows()
    {
        var items = _owner.CatalogItems(CanTest).Where(i => !i.IsIgnored).ToList();
        var on = items.Where(i => i is { IsOn: false, HasBackup: false, Status_.State: TweakState.NotApplied, AgainstNote: null }
            && !i.Status_.Blocks.Any(b => !b.CanOverride && b.ReasonKey != "block.notElevated")).ToList();
        var off = items.Where(i => i is { IsOn: true, HasBackup: true }).ToList();
        HasBothWays = Shown(on).Count > 0 && Shown(off).Count > 0;
        if (!HasBothWays && (TurnsOff ? Shown(off) : Shown(on)).Count == 0 && (TurnsOff ? Shown(on) : Shown(off)).Count > 0)
        {
            // Runs this again with the only direction there is.
            TurnsOff = !TurnsOff;
            return;
        }
        var wanted = TurnsOff ? off : on;
        var shown = Shown(wanted);
        Rows.Clear();
        foreach (var item in shown.OrderByDescending(i => i.Status_.Impact))
        {
            var plain = _owner.FullView ? null : PlainTexts.Of(item.Tweak.Id, Loc.Instance.Language);
            var row = new TrialChangeRow(item.Tweak, plain?.Title ?? item.Title, plain?.Notice ?? item.Summary);
            row.IsTicked = _ticks.TryGetValue(row.Tweak.Id, out var own) ? own : item.Status_.Impact > 0 && !Rows.Any(r => r.IsTicked && TargetOverlap.Conflict(r.Tweak, row.Tweak));
            row.Ticked = OnTicked;
            Rows.Add(row);
        }
        MoreText = wanted.Count - shown.Count is > 0 and var more ? T("Trial_More", more) : null;
        OnPropertyChanged(nameof(HasNothing));
        OnPropertyChanged(nameof(MeasureOff));
        NotifyCommands();

        // For what is rated 0 nothing shows a gain: only the full view offers to check it.
        List<TweakItemViewModel> Shown(List<TweakItemViewModel> all) => _owner.FullView ? all : [.. all.Where(i => i.Status_.Impact > 0)];
    }

    /// <summary>Of two changes that exclude each other (two power plans) only one stays ticked.</summary>
    private void OnTicked(TrialChangeRow row)
    {
        _ticks[row.Tweak.Id] = row.IsTicked;
        if (row.IsTicked)
            foreach (var other in Rows.Where(r => r != row && r.IsTicked && TargetOverlap.Conflict(r.Tweak, row.Tweak)).ToList()) other.IsTicked = false;
        OnPropertyChanged(nameof(MeasureOff));
        NotifyCommands();
    }

    /// <summary>Why the test cannot start yet.</summary>
    public string? MeasureOff => Benchmark.BeforeOff ?? (Rows.Any(r => r.IsTicked) ? null : Loc.Instance["Off_PickFirst"]);

    /// <summary>After a scan, a switch of the view or of the language: the list as it is now, and every text again.</summary>
    internal void Refresh()
    {
        if (Step == TrialStep.Setup) BuildRows();
        if (Step != TrialStep.Closed) NotifyStep();
    }

    // ---- 4: the answer ----

    private IReadOnlyList<FrameStats> A => [.. _runsBefore?.Stats ?? []];
    private IReadOnlyList<FrameStats> B => [.. _runsAfter?.Stats ?? []];
    private RunComparison Compared => RunComparer.Compare(A, B, r => r.AverageFps);

    /// <summary>The answer in three words, large.</summary>
    public string Headline => !IsResult ? "" : Compared is var c && c.Result == Comparison.Better ? T("Trial_Faster", N(c.ChangePercent))
        : c.Result == Comparison.Worse ? T("Trial_Slower", N(-c.ChangePercent))
        : T(c.Result switch { Comparison.TooSmall => "Trial_Hardly", Comparison.NoMeasurableDifference => "Trial_NotClear", _ => "Trial_Open" });

    /// <summary>How sure that is.</summary>
    public string SureText => !IsResult ? "" : Verdict(Compared, "Trial_", () => BenchmarkText.Average(A, B));

    /// <summary>The slowest moments judged like the average: a change can take away stutter and leave the average as it was.</summary>
    public string LowText => !IsResult ? "" : Verdict(RunComparer.Compare(A, B, r => r.OnePercentLowFps), "Trial_Low", () => BenchmarkText.Low(A, B));

    /// <summary>In words without A and B, which this page does not use for the two sides; where the benchmark's have none, they are the same.</summary>
    private static string Verdict(RunComparison c, string key, Func<string> other) => c.Result switch
    {
        Comparison.Better => T(key + "Better", N(c.ChangePercent), N(c.LowPercent), N(c.HighPercent)),
        Comparison.Worse => T(key + "Worse", N(-c.ChangePercent), N(-c.HighPercent), N(-c.LowPercent)),
        Comparison.TooSmall => T(key + (c.Difference > 0 ? "BetterSmall" : "WorseSmall"), N(Math.Abs(c.ChangePercent))),
        _ => other(),
    };

    public double BeforeMean => IsResult ? Compared.BeforeMean : 0;
    public double AfterMean => IsResult ? Compared.AfterMean : 0;
    public double BarEnd => IsResult ? Math.Max(1, Math.Max(BeforeMean, AfterMean)) : 1;
    public string BeforeFps => Fps(_runsBefore);
    public string AfterFps => Fps(_runsAfter);

    public RunPlot? Plot => IsResult ? RunPlot.Of(A, B, r => r.AverageFps) : null;
    public string PlotText => BenchmarkText.Plot(Plot, "Bench_ChartAverage");

    /// <summary>What was different besides the changes of the test, and what to watch out for.</summary>
    public IReadOnlyList<string> Hints
    {
        get
        {
            if (!IsResult) return [];
            var hints = new List<string>();
            hints.AddRange(BenchmarkText.Differences(OtherDifferences, TitleOfId));
            hints.AddRange(BenchmarkText.Hints(_runsBefore, _runsAfter));
            foreach (var (after, set) in new[] { ("", _runsBefore), ("After", _runsAfter) })
                foreach (var (i, run) in (set?.Runs ?? []).Index())
                {
                    // Not the benchmark's words: they speak of deleting a run, and nothing here deletes one.
                    var name = T("Trial_Run", i + 1, set!.Runs.Count);
                    if (run.Stats.BehindShare is > 0 and var behind) hints.Add(T("Trial_MarkBehind" + after, name, T("{0:0}", Math.Max(1, behind * 100))));
                    if (run.Stats.LeftOutShare is >= PlayVerdict.MissingPart and var gone) hints.Add(T("Trial_MarkLeftOut" + after, name, T("{0:0}", gone * 100)));
                    if (run.Stats.LostEvents) hints.Add($"{name}: {T("Bench_MarkLost")}");
                }
            return hints;
        }
    }

    /// <summary>Another driver, plan or screen mode between the two sides counts as much as the change.</summary>
    private IReadOnlyList<ContextDifference> OtherDifferences => _runsBefore?.Context is { } first && _runsAfter?.Context is { } second
        ? [.. MeasureContext.Differences(first, second).Where(d => d.Part != ContextPart.Changes && !(d.Part == ContextPart.PowerPlan && ChangesPlan))] : [];

    /// <summary>Said right under the answer, before the details: the test cannot tell which of the two it was.</summary>
    public string? AlsoText => IsResult && OtherDifferences is { Count: > 0 } other ? T("Trial_AlsoDifferent", string.Join(", ", other.Select(d => BenchmarkText.Part(d.Part)).Distinct())) : null;

    public bool HasHints => Hints.Count > 0;

    /// <summary>The power plan is what the test changes: that it differs is no news.</summary>
    private bool ChangesPlan => _changed.Any(t => t.Category == "Power");

    /// <summary>The accent goes to what the answer speaks for; without one, or where something else was different too, both buttons weigh the same.</summary>
    public bool SpeaksForKeeping => IsResult && OtherDifferences.Count == 0 && Compared.Result == Comparison.Better;
    public bool SpeaksForTakingBack => IsResult && OtherDifferences.Count == 0 && Compared.Result == Comparison.Worse;

    private static string T(string key) => Loc.Instance[key];
    private static string T(string key, params object?[] args) => Loc.Instance.Format(key, args);
    private static string N(double value) => T("{0:0.0}", value);
    private static string Fps(RunSet? set) => set is { Runs.Count: > 0 } ? T("Bench_Fps", N(set.Stats.Average(r => r.AverageFps))) : "";
    private string TitleOf(TweakDefinition t) => (_owner.FullView ? null : PlainTexts.Of(t.Id, Loc.Instance.Language)?.Title) ?? _owner.Runner.Title(t);
    private string TitleOfId(string id) => PageHosts.ChangeTitle(_owner, id) ?? id;

    // ---------------- The way through ----------------

    /// <summary>Opens the test, or starts another one after the last.</summary>
    [RelayCommand]
    private void Start()
    {
        _ticks.Clear();
        (_before, _after, _runsBefore, _runsAfter, _chosen, _changed) = (null, null, null, null, [], []);
        TurnsOff = false;
        BuildRows();
        Step = TrialStep.Setup;
        Benchmark.RefreshProcessesCommand.ExecuteAsync(null).Forget("games to test");
    }

    [RelayCommand]
    private void Close() => Step = TrialStep.Closed;

    [RelayCommand]
    private void OpenBenchmark() => _openBenchmark();

    private bool CanMeasure => _owner.Services.Elevation.IsElevated && Benchmark.CanCaptureBefore && (Step != TrialStep.Setup || Rows.Any(r => r.IsTicked));

    /// <summary>The runs before the change; pressed again after a failure it records what is missing.</summary>
    [RelayCommand(CanExecute = nameof(CanMeasure))]
    private async Task MeasureAsync()
    {
        if (Step == TrialStep.Setup)
        {
            // It may have been started, or have ended, since the list was read.
            await Benchmark.RefreshProcessesCommand.ExecuteAsync(null);
            // Closed or started meanwhile.
            if (Step != TrialStep.Setup) return;
            if (Benchmark.Processes.FirstOrDefault(p => BenchmarkViewModel.SameProgram(p.Exe, Benchmark.SelectedProcess)) is not { Status: "" } game)
            {
                SetNote("Trial_NotRunning");
                return;
            }
            (_game, _gameTitle, _off) = (game.Exe, game.Title, TurnsOff);
            _chosen = [.. Rows.Where(r => r.IsTicked).Select(r => r.Tweak)];
            Step = TrialStep.Before;
        }
        await RecordAsync(before: true);
    }

    private bool CanMeasureAgain => Benchmark.CanPickGame;

    [RelayCommand(CanExecute = nameof(CanMeasureAgain))]
    private Task MeasureAgainAsync()
    {
        if (Step == TrialStep.Before) return MeasureAsync();
        if (StillChanged().Count == 0)
        {
            // Undone meanwhile, in the result of the change or on another page: these runs would compare the same with the same.
            Step = TrialStep.Change;
            SetNote("Trial_NotChanged");
            return Task.CompletedTask;
        }
        Step = TrialStep.After;
        return RecordAsync(before: false);
    }

    private async Task RecordAsync(bool before)
    {
        SetNote(null);
        if (!await Benchmark.TakeSidesAsync(_game, _gameTitle, _before, before ? null : _after))
        {
            // Deleted on the benchmark's card meanwhile. Without the runs before the change there is nothing left to compare.
            if (Benchmark.CanPickGame) End("Trial_RunsGone");
            return;
        }
        var end = await Benchmark.RunSeriesAsync(before, RunComparer.MinRuns - (Benchmark.SetOf(before)?.Runs.Count ?? 0),
            () => RunLabel = T("Trial_Run", (Benchmark.SetOf(before)?.Runs.Count ?? 0) + 1, RunComparer.MinRuns));
        var set = Benchmark.SetOf(before);
        if (before) (_before, _runsBefore) = (set?.Id, set);
        else (_after, _runsAfter) = (set?.Id, set);
        if (end == BenchmarkViewModel.RunEnd.Recorded) Step = before ? TrialStep.Change : TrialStep.Result;
        else if (end == BenchmarkViewModel.RunEnd.Stopped) End("Trial_StoppedClean");
        else NotifyStep();
        Benchmark.SayAtEnd(Spoken);
    }

    /// <summary>"Run 2 of 3", above the countdown.</summary>
    [ObservableProperty] private string _runLabel = "";

    private bool HasBackup(TweakDefinition t) => _owner.Services.Store.Exists(t.Id);

    /// <summary>What turning a change off for the test takes with its backup: its number, and whose change it is.</summary>
    private ApplyOptions _asBefore = new();

    private ApplyOptions AsNow(IEnumerable<TweakDefinition> tweaks)
    {
        var backups = tweaks.Select(t => _owner.Services.Store.Get(t.Id)).OfType<TweakBackup>().ToList();
        return new ApplyOptions
        {
            Values = backups.Where(b => b.Value is not null).ToDictionary(b => b.TweakId, b => b.Value!.Value, StringComparer.Ordinal),
            Owners = backups.ToDictionary(b => b.TweakId, BackupOwner.Of, StringComparer.Ordinal),
        };
    }

    /// <summary>The changes of the test that are still as the test left them: one undone elsewhere meanwhile is no longer its own.</summary>
    private List<TweakDefinition> StillChanged() => [.. _changed.Where(t => _demo || HasBackup(t) != _off)];

    private bool CanChange() => ChangeGate.Instance.CanChange;

    /// <summary>The chosen changes in one confirmation, on or off again. Cancelled there, the test waits at this step.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task ChangeAsync() => _owner.Runner.InTurnAsync(async () =>
    {
        SetNote(null);
        // One that was changed on another page since then is not this test's.
        var open = _chosen.Where(t => HasBackup(t) == _off).ToList();
        if (_off)
        {
            _asBefore = AsNow(open);
            await _owner.Runner.UndoBatchAsync(open, T("Trial_Title"));
        }
        else await _owner.Runner.ApplyBatchAsync(open, T("Trial_Title"), T("Trial_ApplyIntro"));
        _changed = [.. open.Where(t => HasBackup(t) != _off)];
        if (_changed.Count > 0) Step = TrialStep.Ready;
        else SetNote("Trial_NotChanged");
    });

    /// <summary>Ends the test where it is. A run that is on is thrown away; changes that are made wait for a decision.</summary>
    [RelayCommand]
    private void Stop()
    {
        // The end of the recording ends the test.
        if (Benchmark.IsCapturing) Benchmark.StopCommand.Execute(null);
        else End("Trial_StoppedClean");
    }

    /// <summary>With changes that are still made the reader decides about them; else the test is over.</summary>
    private void End(string key)
    {
        if (StillChanged().Count > 0)
        {
            Step = TrialStep.Stopped;
            if (key != "Trial_StoppedClean") SetNote(key);
            return;
        }
        _end = (key, []);
        Step = TrialStep.Ended;
    }

    [RelayCommand]
    private void Keep()
    {
        var kept = StillChanged();
        _end = (kept.Count == 0 ? "Trial_TakenBack" : _off ? "Trial_KeptOff" : "Trial_KeptOn", kept);
        Step = TrialStep.Ended;
    }

    /// <summary>Exactly the changes of this test go back, those before it stay.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task TakeBackAsync() => _owner.Runner.InTurnAsync(async () =>
    {
        var open = StillChanged();
        IReadOnlyList<TweakDefinition> tried = [];
        if (_off) await _owner.Runner.ApplyBatchAsync(open, T("Trial_Title"), T("Trial_ApplyBack"), _asBefore);
        else tried = await _owner.Runner.UndoBatchAsync(open, T("Trial_Title"));
        var left = StillChanged();
        // Cancelled at the confirmation, or none of it worked, which the result line says: the choice stays.
        if (left.Count > 0 && left.Count == open.Count) return;
        // What stays off is no entry of the page Changes.
        // One whose tick was taken away in the question stays because the reader wants it.
        var stuck = left.Where(t => tried.Any(x => x.Id == t.Id)).ToList();
        _end = left.Count == 0 ? ("Trial_TakenBack", left) : _off ? ("Trial_KeptOff", left) : stuck.Count > 0 ? ("Trial_SomeLeft", stuck) : ("Trial_KeptOn", left);
        Step = TrialStep.Ended;
    });

    /// <summary>The step shown is made up (--trial-demo): nothing was changed.</summary>
    private bool _demo;

    /// <summary>Developer aid (--trial-demo): one step of a test of a made-up game. Nothing is recorded, changed or written.</summary>
    /// <param name="step">setup, measure, change, ready, result or stopped.</param>
    internal void ShowDemo(string step)
    {
        _demo = true;
        Benchmark.ShowDemo();
        BuildRows();
        _chosen = [.. TweakCatalog.Current.Visible.Where(t => CanTest(t) && t.Category == "Graphics").Take(2)];
        (_runsBefore, _runsAfter) = (Benchmark.SetOf(before: true), Benchmark.SetOf(before: false));
        if (step is not ("setup" or "measure" or "change")) _changed = _chosen;
        if (step == "measure")
        {
            RunLabel = T("Trial_Run", 1, RunComparer.MinRuns);
            Benchmark.ShowSeriesDemo();
        }
        Step = step switch
        {
            "measure" => TrialStep.Before,
            "change" => TrialStep.Change,
            "ready" => TrialStep.Ready,
            "result" => TrialStep.Result,
            "stopped" => TrialStep.Stopped,
            _ => TrialStep.Setup,
        };
    }

    /// <summary>The step in one text for a screen reader.</summary>
    internal string Spoken => string.Join(" ", new[] { StepTitle, Headline, SureText, StepText, NamesTitle, Names?.Replace("\n", ", ", StringComparison.Ordinal), HasFailed ? Status : null, Note }.Where(t => !string.IsNullOrEmpty(t)));
}
