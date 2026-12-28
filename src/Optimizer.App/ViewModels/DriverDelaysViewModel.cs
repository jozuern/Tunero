using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.App.Views;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Tools;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>One of the lengths a measurement can have.</summary>
public sealed partial class DelayDuration(int seconds, bool isChosen) : ObservableObject
{
    public int Seconds => seconds;
    public string Text => Loc.Instance.Format("Delays_Seconds", seconds);

    [ObservableProperty] private bool _isChosen = isChosen;

    internal void Relabel() => OnPropertyChanged(nameof(Text));
}

/// <summary>One kept measurement in the list of the earlier ones.</summary>
public sealed record DelayEntryRow(string Measured, string Text)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Measured}: {Text}";
}

/// <summary>Measure, Driver delays: which drivers hold up the processors and for how long (<see cref="DriverDelayMeasurement"/>).</summary>
public sealed partial class DriverDelaysViewModel : PageViewModel
{
    /// <summary>The keys of the columns, for <see cref="Sort"/>.</summary>
    public const string ByName = "name", ByVendor = "vendor", ByLongest = "longest", ByOver = "over", ByShare = "share";

    private CancellationTokenSource? _cancel;
    private DriverDelayResult? _result;
    private DateTimeOffset _measured;

    /// <summary>Why the last start gave no result; null when it gave one.</summary>
    private Func<(string Title, string Text)>? _failure;

    private IReadOnlyList<DriverDelayEntry> _kept = [];

    public DriverDelaysViewModel(IPageHost owner) : base(owner)
    {
        Sort.Changed += (_, _) => FillRows();
    }

    protected override IReadOnlyList<Page> ShownOn => [Page.DriverDelays];

    /// <summary>The measurement itself, the folder of the kept ones and the clock; tests give their own.</summary>
    internal Func<TimeSpan, IProgress<TimeSpan>?, CancellationToken, Task<DriverDelayResult>> Measure { get; set; } = DriverDelayMeasurement.RunAsync;
    internal string Folder { get; init; } = HealthStore.DefaultFolder;
    internal Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.Now;
    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;
    internal Action<string> Say { get; init; } = Announcer.Say;

    /// <summary>Opens the list of the drivers with their age.</summary>
    internal Action OpenDrivers { get; init; } = () => { };

    /// <summary>Windows records driver calls for administrators only.</summary>
    public bool CanMeasure => Owner.Services.Elevation.IsElevated;

    public IReadOnlyList<DelayDuration> Durations { get; } = [new(10, false), new(30, true), new(60, false)];

    public ObservableCollection<DriverDelayItemViewModel> Rows { get; } = [];
    public ObservableCollection<DelayEntryRow> Earlier { get; } = [];
    public TableSort Sort { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(HasRows), nameof(HasResult), nameof(NextText))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    private bool _isRunning;

    /// <summary>How much of the time is over, 0 to 1.</summary>
    [ObservableProperty] private double _progress;

    [ObservableProperty] private string _heroTitle = "";
    [ObservableProperty] private string _heroText = "";
    [ObservableProperty] private Tone _heroTone;
    [ObservableProperty] private SymbolRegular _heroSymbol = SymbolRegular.Timer24;

    /// <summary>When the shown result was measured and what the measuring took; empty without one.</summary>
    [ObservableProperty] private string _measuredText = "";

    /// <summary>A line about the last start that ended without a new result while an older one still shows.</summary>
    [ObservableProperty] private string _note = "";

    /// <summary>One button for start and stop, so the keyboard focus stays on it.</summary>
    public string ButtonText => Loc.Instance[IsRunning ? "Common_Stop" : "Delays_Start"];

    /// <summary>A result with numbers is there to be copied.</summary>
    public bool HasResult => !IsRunning && _result is { Longest: not null };

    public bool HasRows => !IsRunning && Rows.Count > 0;

    /// <summary>What to do with the result: only how to find out more, since long calls prove no fault.</summary>
    public string NextText => HasResult ? Loc.Instance[_result!.LongCalls > 0 ? "Delays_NextLong" : "Delays_NextShort"] : "";

    public string RowsTitle => Loc.Instance.Format("Delays_Drivers", Rows.Count);

    protected override async Task LoadAsync()
    {
        _kept = await Task.Run(() => DriverDelayHistory.Load(Folder));
        Show();
    }

    /// <summary>The numbers stay, their words change.</summary>
    protected override Task RelabelAsync()
    {
        foreach (var d in Durations) d.Relabel();
        Show();
        return Task.CompletedTask;
    }

    /// <summary>Start; while a measurement runs the same button stops it.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleAsync()
    {
        if (IsRunning)
        {
            Stop();
            return;
        }
        if (!CanMeasure) return;
        var seconds = Durations.Single(d => d.IsChosen).Seconds;
        using var cancel = _cancel = new CancellationTokenSource();
        CloseRow();
        _failure = null;
        Note = "";
        IsRunning = true;
        ShowProgress(TimeSpan.Zero, seconds);
        Say(Loc.Instance["Delays_Started"]);
        try
        {
            var progress = new Progress<TimeSpan>(done =>
            {
                if (IsRunning && _cancel == cancel) ShowProgress(done, seconds);
            });
            _result = await Measure(TimeSpan.FromSeconds(seconds), progress, cancel.Token);
            _measured = Now();
            await KeepAsync(_result, _measured);
        }
        catch (OperationCanceledException)
        {
            _failure = () => (Loc.Instance["Delays_StoppedTitle"], Loc.Instance["Delays_Stopped"]);
        }
        catch (DriverDelayException ex)
        {
            var failure = ex.Failure;
            _failure = () => (Loc.Instance["Delays_Failed"], DriverDelayText.Failure(failure, Lang));
        }
        catch (InvalidOperationException ex)
        {
            Log.Warn("delays", $"a measurement runs already: {ex.Message}");
            _failure = () => (Loc.Instance["Delays_Failed"], Loc.Instance["Delays_RunsAlready"]);
        }
        catch (Exception ex)
        {
            Log.Error("delays", "driver delays failed", ex);
            var message = ex.Message;
            _failure = () => (Loc.Instance["Delays_Failed"], Loc.Instance.Format("Result_Error", message));
        }
        finally
        {
            _cancel = null;
            IsRunning = false;
        }
        Show();
        Say(Note.Length > 0 ? Note : $"{HeroTitle}. {HeroText}");
    }

    /// <summary>The window closes: the recording ends with it.</summary>
    public void Stop() => _cancel?.Cancel();

    private async Task KeepAsync(DriverDelayResult result, DateTimeOffset now)
    {
        if (DriverDelayEntry.Of(result, now) is not { } entry) return;
        // First in memory: a folder that cannot be written costs the entry after the next start, not the result.
        _kept = [.. _kept.Prepend(entry).Take(DriverDelayHistory.MaxEntries)];
        try
        {
            await Task.Run(() => DriverDelayHistory.Add(Folder, entry));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Warn("delays", $"the measurement is not kept: {ex.Message}");
        }
    }

    private void ShowProgress(TimeSpan done, int seconds)
    {
        var passed = Math.Clamp((int)done.TotalSeconds, 0, seconds);
        Progress = (double)passed / seconds;
        (HeroTone, HeroSymbol) = (Tone.Accent, SymbolRegular.Timer24);
        HeroTitle = passed < seconds ? Loc.Instance.Format("Delays_Running", passed, seconds) : Loc.Instance["Delays_Reading"];
        HeroText = Loc.Instance["Delays_RunningText"];
        MeasuredText = "";
    }

    /// <summary>Everything the page says, from the last result and the last failure.</summary>
    private void Show()
    {
        OnPropertyChanged(nameof(ButtonText));
        ActivityList.Sync(Earlier, _kept.Skip(HasResult ? 1 : 0).Select(EntryRow).ToList());
        // A language switch during a run: its progress brings the words of the new one.
        if (IsRunning) return;
        ShowRows();
        Note = "";
        if (_result is { } result)
        {
            (HeroTone, HeroSymbol, HeroTitle) = result.Verdict switch
            {
                DriverDelayVerdict.WithinGuidance => (Tone.Success, SymbolRegular.CheckmarkCircle24, Loc.Instance["Delays_AllShort"]),
                // No caution: a long call alone is no fault of this PC.
                DriverDelayVerdict.SomeLonger => (Tone.Neutral, SymbolRegular.Timer24, Loc.Instance["Delays_SomeLong"]),
                _ => (Tone.Neutral, SymbolRegular.Timer24, Loc.Instance["Delays_NoResult"]),
            };
            HeroText = DriverDelayText.Verdict(result, Lang);
            MeasuredText = HasResult ? $"{Loc.Instance.Format("Delays_Measured", DateText.DateAndClock(_measured.LocalDateTime), Math.Round(result.Run.Measured.TotalSeconds))} {DriverDelayText.Cost(result, Lang)}" : "";
            if (_failure?.Invoke() is { } failed) Note = failed.Text;
        }
        else
        {
            (HeroTone, HeroSymbol, MeasuredText) = (Tone.Neutral, SymbolRegular.Timer24, "");
            (HeroTitle, HeroText) = _failure?.Invoke() ?? (Loc.Instance["Delays_Ready"], Loc.Instance["Delays_ReadyText"]);
        }
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(NextText));
        CopyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The rows in the measurement's own order: the driver with the longest call that took too long first, what belongs to no driver last.</summary>
    private IReadOnlyList<DriverDelayItemViewModel> _rows = [];

    private void ShowRows()
    {
        var open = (Owner.SelectedItem as DriverDelayItemViewModel)?.Key;
        _rows = _result is not { } result ? []
            : [.. (result.Unassigned is { } rest ? result.Drivers.Append(rest) : result.Drivers).Select(d => new DriverDelayItemViewModel(d, Lang))];
        FillRows();
        if (open is not null) Owner.SelectedItem = RowOf(open);
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(RowsTitle));
    }

    private void FillRows()
    {
        Rows.Clear();
        foreach (var row in Sort.Order(_rows, DriverDelayItemViewModel.SortValue)) Rows.Add(row);
    }

    /// <summary>The row with this key, for the details pane; null when the last result has none.</summary>
    internal DriverDelayItemViewModel? RowOf(string key) => _rows.FirstOrDefault(r => r.Key == key);

    /// <summary>The details belong to the result that goes.</summary>
    private void CloseRow()
    {
        if (Owner.SelectedItem is DriverDelayItemViewModel) Owner.SelectedItem = null;
    }

    private static DelayEntryRow EntryRow(DriverDelayEntry e)
    {
        var driver = e.Driver.Length > 0 ? e.Driver : Loc.Instance["Delays_Unassigned"];
        return new DelayEntryRow(DateText.DateAndClock(e.Measured.LocalDateTime), e.LongCalls > 0
            ? Loc.Instance.Format("Delays_EarlierLong", e.Seconds, e.LongCalls, e.Calls, Math.Round(e.LongestUs), driver)
            : Loc.Instance.Format("Delays_EarlierShort", e.Seconds, e.Calls, Math.Round(e.LongestUs), driver));
    }

    [RelayCommand]
    private void Open(DriverDelayItemViewModel row) => Owner.SelectedItem = row;

    [RelayCommand(CanExecute = nameof(HasResult))]
    private void Copy()
    {
        if (_result is not { } result) return;
        if (CopyText(DriverDelayText.Report(result, Lang))) Owner.ShowResult(Loc.Instance["Delays_Copied"], InfoBarSeverity.Success);
        else Owner.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    [RelayCommand]
    private void OpenLimits() => Owner.OpenLink(DriverDelays.LimitSource);

    [RelayCommand]
    private void ShowDrivers() => OpenDrivers();

    /// <summary>Developer aid (--delays-demo): a finished measurement of a made-up PC; nothing is recorded or kept.</summary>
    internal void ShowDemo()
    {
        static DriverDelay Driver(string name, string? what, string? vendor, CallStats dpc, CallStats isr) =>
            new(new DriverFile(name, $@"\SystemRoot\System32\drivers\{name}", what, vendor), dpc, isr, (dpc.TotalUs + isr.TotalUs) / (30e6 * 16));
        const string microsoft = "Microsoft Corporation";
        DriverDelay[] drivers =
        [
            Driver("nvlddmkm.sys", "NVIDIA Windows Kernel Mode Driver", "NVIDIA Corporation", new(48_210, 612_400, 412.6, 37), new(24_105, 61_300, 9.4, 0)),
            Driver("ndis.sys", "Network Driver Interface Specification (NDIS)", microsoft, new(18_730, 142_800, 131.5, 2), default),
            Driver("ntoskrnl.exe", "NT Kernel & System", microsoft, new(96_480, 401_900, 88.1, 0), default),
            Driver("dxgkrnl.sys", "DirectX Graphics Kernel", microsoft, new(4_020, 96_200, 71.3, 0), new(24_105, 84_700, 18.8, 0)),
            Driver("USBXHCI.SYS", "USB XHCI Driver", microsoft, new(31_900, 118_300, 62.7, 0), new(32_040, 40_100, 6.2, 0)),
            Driver("storport.sys", "Microsoft Storage Port Driver", microsoft, new(9_310, 52_600, 44.9, 0), new(9_310, 11_800, 5.1, 0)),
            Driver("Wdf01000.sys", "Kernel Mode Driver Framework Runtime", microsoft, new(2_640, 13_300, 38.2, 0), new(1_210, 2_900, 5.6, 0)),
            Driver("HDAudBus.sys", "High Definition Audio Bus Driver", microsoft, new(3_000, 16_900, 21.4, 0), new(3_000, 5_100, 4.0, 0)),
        ];
        _result = new DriverDelayResult(new DriverDelayRun(TimeSpan.FromSeconds(30), 16, default, false, TimeSpan.FromSeconds(1.4)), DriverDelayVerdict.SomeLonger,
            drivers, null, (drivers[0], DriverCallKind.Dpc), drivers.Sum(d => d.Dpc.Count + d.Isr.Count), 39);
        _measured = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
        _failure = null;
        _kept =
        [
            DriverDelayEntry.Of(_result, _measured)!, new(_measured.AddMinutes(-6), 10, 101_240, 0, 74.2, "ntoskrnl.exe"),
            new(_measured.AddDays(-2), 60, 640_880, 112, 538.9, "nvlddmkm.sys"),
        ];
        Show();
    }
}

/// <summary>A driver in the table and, opened, in the details pane.</summary>
public sealed class DriverDelayItemViewModel : InspectorItem, ITableRow
{
    private readonly DriverDelay _driver;

    public DriverDelayItemViewModel(DriverDelay driver, string lang)
    {
        _driver = driver;
        Title = DriverDelayText.Name(driver, lang);
        Vendor = driver.File.Vendor ?? "";
        Summary = driver.File.Description ?? "";
        LongestText = Loc.Instance.Format("Delays_Microseconds", Longest);
        OverText = $"{Over:N0}";
        ShareText = $"{100 * driver.ShareOfProcessorTime:0.000} %";
        RowHelp = Loc.Instance.Format("Delays_RowHelp", Vendor.Length > 0 ? Vendor : Loc.Instance["Delays_NoVendor"], LongestText, OverText, ShareText);
        Status = "Info";
        StatusText = Loc.Instance.Format("Delays_LongestCall", LongestText);
        Note = DriverDelayText.Hosts(driver, lang);
        MarkdownFactory = () => Document(driver);
    }

    public override string Key => $"driverDelay:{(_driver.File.Path.Length > 0 ? _driver.File.Path : _driver.File.Name)}";

    /// <summary>The numbers of another measurement are another page.</summary>
    protected override string DocumentKey => $"{Key}:{_driver.Dpc}:{_driver.Isr}";

    public string RowName => Title;
    public string? RowHelp { get; }

    /// <summary>As the other tables' rows: the template binds it.</summary>
    public bool IsPicked => false;

    public string Vendor { get; }
    public string LongestText { get; }
    public string OverText { get; }
    public string ShareText { get; }

    private double Longest => Math.Max(_driver.Dpc.LongestUs, _driver.Isr.LongestUs);
    private int Over => _driver.Dpc.Over + _driver.Isr.Over;

    internal static object? SortValue(DriverDelayItemViewModel row, string key) => key switch
    {
        DriverDelaysViewModel.ByName => row.Title,
        DriverDelaysViewModel.ByVendor => row.Vendor.Length > 0 ? row.Vendor : null,
        DriverDelaysViewModel.ByLongest => row.Longest,
        DriverDelaysViewModel.ByOver => row.Over,
        _ => row._driver.ShareOfProcessorTime,
    };

    private static string Document(DriverDelay driver)
    {
        var loc = Loc.Instance;
        var text = new System.Text.StringBuilder();
        void Line(string line) => text.AppendLine(line).AppendLine();
        void Calls(string heading, string what, DriverCallKind kind)
        {
            Line($"## {loc[heading]}");
            Line(loc[what]);
            var s = driver.Of(kind);
            if (s.Count == 0)
            {
                Line(loc["Delays_DocNone"]);
                return;
            }
            text.AppendLine($"- {loc.Format("Delays_DocCount", s.Count, s.TotalUs / 1000)}");
            text.AppendLine($"- {loc.Format("Delays_DocLongest", s.LongestUs)}");
            Line($"- {loc.Format("Delays_DocOver", DriverDelays.LimitUs(kind), s.Over)}");
        }
        Line($"# {DriverDelayText.Name(driver, loc.Language)}");
        if (driver.File.Description is { } description) Line(description);
        Calls("Delays_DocDpc", "Delays_DocDpcText", DriverCallKind.Dpc);
        Calls("Delays_DocIsr", "Delays_DocIsrText", DriverCallKind.Isr);
        Line($"## {loc["Delays_DocShare"]}");
        Line(loc.Format("Delays_DocShareText", 100 * driver.ShareOfProcessorTime));
        if (driver.File.Path.Length > 0)
        {
            Line($"## {loc["Delays_DocFile"]}");
            Line($"`{driver.File.Path}`");
        }
        Line($"## {loc["Delays_DocSource"]}");
        Line(loc.Format("Delays_DocSourceText", DriverDelays.LimitSource));
        return text.ToString();
    }
}
