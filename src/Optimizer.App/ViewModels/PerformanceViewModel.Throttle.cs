using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Tools;

namespace Optimizer.App.ViewModels;

/// <summary>Who loads the PC during a throttle check.</summary>
public sealed record LoadChoice(bool Own, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;
}

/// <summary>One kept throttle check in the list of the earlier ones.</summary>
public sealed record ThrottleRow(string Measured, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Measured}: {Text}";
}

/// <summary>The throttle check, with a game or with a processor load of Tunero's own (a cooling test).</summary>
public sealed partial class PerformanceViewModel
{
    private CancellationTokenSource? _throttleCancel;

    /// <summary>The sensor library while a cooling test reads the temperature; the live readings share it.</summary>
    private ISensorSource? _testSensors;

    /// <summary>The folder of the kept results, the reader of the limits, the load and the wait of a second; tests give their own.</summary>
    internal string ThrottleFolder { get; init; } = HealthStore.DefaultFolder;

    internal Func<IThrottleSampler> OpenSampler { get; init; } = () => new ThrottleMonitor();
    internal Func<TimeSpan, IDisposable> LoadProcessor { get; init; } = longest => new ProcessorLoad(longest);
    internal Func<TimeSpan, CancellationToken, Task> WaitSecond { get; init; } = Task.Delay;

    public ObservableCollection<int> DurationOptions { get; } = [60, 120, 300];
    public ObservableCollection<LoadChoice> LoadOptions { get; } = [];
    public ObservableCollection<ThrottleRow> EarlierThrottles { get; } = [];

    [ObservableProperty] private int _throttleSeconds = 120;

    /// <summary>True: Tunero loads the processor; false: a game the user starts.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OwnLoadHint))]
    private bool _ownLoad;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThrottleButtonText))]
    private bool _isThrottleRunning;

    [ObservableProperty] private string _throttleStatus = "";
    [ObservableProperty] private string _throttleResult = "";

    /// <summary>One button for start and stop, so the keyboard focus stays on it.</summary>
    public string ThrottleButtonText => Loc.Instance[IsThrottleRunning ? "Common_Stop" : "Throttle_Start"];

    /// <summary>What the cooling test can show and what not, before it is started; empty for a check with a game.</summary>
    public string OwnLoadHint => !OwnLoad ? "" : Loc.Instance["Throttle_OwnHint"] + (PawnIoInstalled() ? "" : " " + Loc.Instance["Throttle_OwnNoTemperature"]);

    private void FillLoadOptions()
    {
        LoadChoice[] wanted = [new(false, Loc.Instance["Throttle_LoadGame"]), new(true, Loc.Instance["Throttle_LoadOwn"])];
        if (wanted.SequenceEqual(LoadOptions)) return;
        var own = OwnLoad;
        ActivityList.Sync(LoadOptions, wanted);
        // The row of the choice was built again: the list picks it again.
        OwnLoad = own;
        OnPropertyChanged(nameof(OwnLoad));
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleThrottleAsync()
    {
        if (IsThrottleRunning)
        {
            _throttleCancel?.Cancel();
            return;
        }
        var own = OwnLoad;
        var seconds = ThrottleSeconds;
        if (own && !dialogs.Ask(Loc.Instance["Throttle_OwnTitle"], Loc.Instance.Format("Throttle_OwnText", seconds), Loc.Instance["Throttle_OwnStart"])) return;
        _throttleCancel = new CancellationTokenSource();
        IsThrottleRunning = true;
        try
        {
            if (own) await OpenTestSensorsAsync();
            using var sampler = OpenSampler();
            var progress = new Progress<ThrottleProgress>(p =>
            {
                if (IsThrottleRunning) ThrottleStatus = Status(p, own, seconds);
            });
            var run = new ThrottleRun(sampler)
            {
                LoadProcessor = own ? () => LoadProcessor(ThrottleRun.LongestLoad) : null,
                ReadHeat = own ? ReadHeatAsync : null,
                Wait = WaitSecond,
            };
            var result = await run.RunAsync(seconds, progress, _throttleCancel.Token);
            if (result.Samples >= Optimizer.Core.Tools.ThrottleResult.MinSamples || result.StoppedAtLimit)
            {
                HealthStore.SaveThrottle(ThrottleFolder, result);
                ShowThrottle();
            }
            else
            {
                ThrottleResult = Loc.Instance[own ? "Throttle_OwnTooShort" : "Throttle_TooShort"];
            }
            Say(ThrottleResult);
        }
        catch (Exception ex)
        {
            ThrottleResult = Loc.Instance.Format("Result_Error", ex.Message);
            Say(ThrottleResult);
        }
        finally
        {
            IsThrottleRunning = false;
            ThrottleStatus = "";
            _throttleCancel.Dispose();
            _throttleCancel = null;
            await CloseTestSensorsAsync();
        }
        if (!RescanAfterThrottle) return;
        // Updates the throttling finding, after a scan that began without it; while a change or an update runs the next one does it.
        await Owner.ScanInProgress;
        if (Owner.ScanCommand.CanExecute(null)) await Owner.ScanCommand.ExecuteAsync(null);
    }

    /// <summary>False in tests, whose window has no scan.</summary>
    internal bool RescanAfterThrottle { get; init; } = true;

    private static string Status(ThrottleProgress p, bool own, int seconds)
    {
        var none = Loc.Instance["Throttle_NotReported"];
        string Percent(double? value) => value is { } v ? $"{v:0} %" : none;
        return own
            ? Loc.Instance.Format("Throttle_OwnSample", p.Seconds, seconds, p.Heat is { } h ? $"{h.MaxC:0} °C" : none, Percent(p.Sample.CpuPerformance), Percent(p.Sample.CpuPerformanceLimit))
            : Loc.Instance.Format("Throttle_Sample", p.Seconds, Percent(p.Sample.CpuPerformanceLimit), Percent(p.Sample.CpuUtility),
                p.Sample.Gpus.FirstOrDefault()?.TempC is { } t ? $"{t} °C" : none);
    }

    /// <summary>
    /// The processor's temperature needs the PawnIO driver. The library is opened only once in the app: the live readings'
    /// copy when they are on, else one of the test's own, which they take over when they are switched on meanwhile.
    /// </summary>
    private async Task OpenTestSensorsAsync()
    {
        if (!PawnIoInstalled()) return;
        ThrottleStatus = Loc.Instance["Sensors_Opening"];
        await _library.WaitAsync();
        try
        {
            _testSensors = _sensors ?? await Task.Run(OpenSensors);
        }
        catch (Exception ex)
        {
            Log.Warn("sensors", $"not opened for the cooling test: {ex.Message}");
        }
        finally
        {
            _library.Release();
        }
    }

    private async Task CloseTestSensorsAsync()
    {
        if (_testSensors is not { } source) return;
        await _library.WaitAsync();
        try
        {
            _testSensors = null;
            await Task.Run(() => CloseUnused(source));
        }
        finally
        {
            _library.Release();
        }
    }

    private async Task<ProcessorHeat?> ReadHeatAsync()
    {
        if (_testSensors is not { } source) return null;
        await _library.WaitAsync();
        try
        {
            return ProcessorHeat.From(await Task.Run(source.Read));
        }
        catch (Exception ex)
        {
            Log.Warn("sensors", $"read failed: {ex.Message}");
            return null;
        }
        finally
        {
            _library.Release();
        }
    }

    /// <summary>A load nobody sees any more ends; a check with a game goes on, since the user is in the game.</summary>
    private void LeaveThrottle()
    {
        if (IsThrottleRunning && _testRunsOwnLoad) _throttleCancel?.Cancel();
    }

    private bool _testRunsOwnLoad;

    partial void OnIsThrottleRunningChanged(bool value) => _testRunsOwnLoad = value && OwnLoad;

    /// <summary>The newest check, the one before it to compare with (did cleaning the fans help?), and the list of all.</summary>
    private void ShowThrottle() => ShowThrottles(HealthStore.LoadThrottles(ThrottleFolder));

    internal void ShowThrottles(IReadOnlyList<ThrottleResult> results)
    {
        FillLoadOptions();
        OnPropertyChanged(nameof(ThrottleButtonText));
        OnPropertyChanged(nameof(OwnLoadHint));
        ActivityList.Sync(EarlierThrottles, results.Skip(1).Select(Row).ToList());
        if (results.Count > 0) ThrottleResult = Describe(results[0], HealthStore.Before(results), Owner.Profile?.IsLaptop == true);
    }

    /// <summary>Developer aid (--measure-demo): a cooling test, the checks before it and a finished "Slow right now".</summary>
    internal Task ShowMeasureDemoAsync()
    {
        var day = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
        var reasons = new Dictionary<string, double> { [ThrottleReason.Thermal] = 0, [ThrottleReason.PowerLimit] = 0.62 };
        ThrottleResult Game(int days, double limited, int gpu) => new(day.AddDays(days), 120, limited, 88, 0.8, reasons, gpu);
        ThrottleResult Cooling(int days, double hottest) => new(day.AddDays(days), 120, 0, 100, 1, reasons, 41)
        {
            OwnLoad = true, CpuMaxTempC = hottest, CpuLimitDistanceC = 100 - hottest, CpuSpeedStart = 142, CpuSpeedEnd = 131,
        };
        OwnLoad = true;
        ShowThrottles([Cooling(3, 84), Game(2, 0.03, 71), Cooling(1, 97), Game(0, 0.21, 83)]);
        return SlowNow.ShowDemoAsync();
    }

    private static ThrottleRow Row(ThrottleResult r)
    {
        var none = Loc.Instance["Throttle_NotReported"];
        var hottest = r.CpuMaxTempC is { } c ? $"{c:0} °C" : none;
        return new ThrottleRow(DateText.DateAndClock(r.Measured.LocalDateTime), !r.OwnLoad ? Loc.Instance.Format("Throttle_RowGame", Limited(r), r.GpuMaxTempC is { } g ? $"{g} °C" : none)
            : r.StoppedEarly ? Loc.Instance.Format("Throttle_RowOwnStopped", SecondsOf(r), Limited(r), hottest) : Loc.Instance.Format("Throttle_RowOwn", Limited(r), hottest));
    }

    /// <summary>The share of the time in which the processor was limited, or that Windows did not say it.</summary>
    private static string Limited(ThrottleResult r) => r.CpuUnread || r.CpuLowestLimit is null ? Loc.Instance["Throttle_NotReported"] : $"{r.CpuLimitedShare * 100:0} %";

    private static int SecondsOf(ThrottleResult r) => r.Seconds ?? r.Samples;

    /// <param name="laptop">Only there a drained battery means a weak charger, as in the finding: a desktop's battery is that of a UPS.</param>
    internal static string Describe(ThrottleResult r, ThrottleResult? before, bool laptop)
    {
        var text = r.OwnLoad ? DescribeOwn(r) : Describe(r, laptop);
        if (before is null) return text;
        var none = Loc.Instance["Throttle_NotReported"];
        return text + "\n" + (r.OwnLoad
            ? Loc.Instance.Format("Throttle_OwnBefore", DateText.DateAndClock(before.Measured.LocalDateTime), Limited(before), before.CpuMaxTempC is { } c ? $"{c:0} °C" : none)
            : Loc.Instance.Format("Throttle_Before", DateText.DateAndClock(before.Measured.LocalDateTime), Limited(before), before.GpuMaxTempC is { } t ? $"{t} °C" : none));
    }

    private static string Describe(ThrottleResult r, bool laptop)
    {
        var measured = DateText.DateAndClock(r.Measured.LocalDateTime);
        // The limit reasons come from NVML: both or neither are there.
        var graphics = r.GpuReasonShare.TryGetValue(ThrottleReason.Thermal, out var th) && r.GpuReasonShare.TryGetValue(ThrottleReason.PowerLimit, out var pw)
            ? Loc.Instance.Format("Throttle_Gpu", $"{th * 100:0}", $"{pw * 100:0}")
            : Loc.Instance["Throttle_GpuNone"];
        var verdict = Loc.Instance[laptop && r.SupplyTooWeak || r.CpuThrottled || r.GpuThermal || r.GpuSlowdown ? "Throttle_Verdict_Bad"
            : !r.CpuKnown ? "Throttle_Verdict_Unread" : !r.CpuJudged ? "Throttle_Verdict_NoLoad" : "Throttle_Verdict_Ok"];
        var text = r.CpuKnown ? Loc.Instance.Format("Throttle_Result", measured, r.Samples, $"{r.CpuBusyShare * 100:0}", $"{r.CpuLimitedShare * 100:0}", graphics, verdict)
            : Loc.Instance.Format("Throttle_ResultUnread", measured, r.Samples, graphics, verdict);
        // What the card did while it worked. The link at idle is lower to save power, so only this one counts.
        foreach (var link in r.GpuLinks ?? []) text += " " + Loc.Instance.Format("Throttle_Link", link.Gpu, PcieLink.Format(link.Gen, link.Width));
        if (r.GpuPowerLimitW is { } limit && r.GpuPowerW is { } power) text += " " + Loc.Instance.Format("Throttle_Power", $"{power:0}", $"{limit:0}");
        if (laptop && r.WeakSupplyShare is > 0 and var weak) text += " " + Loc.Instance.Format("Throttle_Supply", $"{weak * 100:0}");
        return text;
    }

    /// <summary>The cooling test: what the temperature and the speed did under Tunero's load, and no more than that.</summary>
    private static string DescribeOwn(ThrottleResult r)
    {
        var l = Loc.Instance;
        string? hottest = r.CpuMaxTempC is { } max ? $"{max:0}" : null;
        var slowed = l[r.CpuJudged ? "Throttle_OwnNoLimit" : "Throttle_OwnUnread"];
        var verdict = r.StoppedEarly ? l.Format("Throttle_OwnStopped", SecondsOf(r)) + (hottest is null ? "" : " " + l.Format("Throttle_OwnHottest", hottest))
            : r.StoppedAtLimit
                ? r.CpuLimitDistanceC is not null ? l.Format("Throttle_OwnAtLimit", hottest, SecondsOf(r)) : l.Format("Throttle_OwnAtLine", hottest, SecondsOf(r))
            : r.CpuThrottled ? l["Throttle_Verdict_Bad"] + (hottest is null ? "" : " " + l.Format("Throttle_OwnHottest", hottest))
            : hottest is null ? slowed + " " + l["Throttle_OwnNoTemperature"]
            // One reading at the limit does not end the load, but it is no reserve either.
            : r.CpuLimitDistanceC is { } distance ? new ProcessorHeat(r.CpuMaxTempC!.Value, distance).AtLimit ? l.Format("Throttle_OwnTouchedLimit", hottest) : l.Format("Throttle_OwnKeepsUp", hottest, $"{distance:0}")
            : slowed + " " + l.Format("Throttle_OwnHottestUnknown", hottest);
        var measured = DateText.DateAndClock(r.Measured.LocalDateTime);
        var text = verdict + " " + (r.CpuKnown ? l.Format("Throttle_OwnResult", measured, SecondsOf(r), $"{r.CpuLimitedShare * 100:0}") : l.Format("Throttle_OwnResultUnread", measured, SecondsOf(r)));
        return r is { CpuSpeedStart: { } start, CpuSpeedEnd: { } end } ? text + " " + l.Format("Throttle_OwnSpeed", $"{start:0}", $"{end:0}") : text;
    }
}
