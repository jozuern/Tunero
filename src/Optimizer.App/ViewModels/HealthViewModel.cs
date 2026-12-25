using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Platform;
using Optimizer.Core.Stability;

namespace Optimizer.App.ViewModels;

/// <param name="More">What an NVMe drive counts over its life, and how its wear changed; null for a drive that says nothing.</param>
public sealed record DiskRow(string Name, string Health, string Status, string Details, string? More = null)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;
}

/// <summary>
/// Health: is this PC stable, protected and in good condition? Three parts, each with the results of its checks: the last 30
/// days, the protection Windows reports, and the drives and the battery. Everything comes from the last scan.
/// </summary>
public sealed partial class HealthViewModel(IPageHost owner) : PageViewModel(owner)
{
    /// <summary>The tabs of the page (<see cref="MainViewModel.HealthTab"/>).</summary>
    public const int TabStability = 0, TabProtection = 1, TabCondition = 2, TabCount = 3;

    protected override IReadOnlyList<Page> ShownOn => [Page.Health];

    /// <summary>Days and drives come from the scan result: built again after every scan.</summary>
    protected override bool UsesProfile => true;

    protected override void ProfileUpdated()
    {
        BuildDays();
        BuildCondition();
    }

    /// <summary>The window's rows for these checks, whatever the active profile shows (<see cref="MainViewModel"/> has the results).</summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<FindingItemViewModel>> Results { get; init; } = _ => [];

    /// <summary>The earlier scans, for how the battery and the drives changed.</summary>
    public Func<IReadOnlyList<HistoryRecord>> History { get; init; } = () => [];

    /// <summary>The scan ended without a result: nothing will fill the page.</summary>
    public Func<bool> ScanFailed { get; init; } = () => false;

    public HealthPart Stability { get; } = new(HealthPart.StabilityChecks, foldPassed: true);
    public HealthPart Protection { get; } = new(HealthPart.ProtectionChecks, foldPassed: false);
    public HealthPart Condition { get; } = new(HealthPart.ConditionChecks, foldPassed: true);

    /// <summary>The page's answer in one line: "Stability: 1 problem. Protection and data: no problems. Condition: no problems."</summary>
    [ObservableProperty] private string _answer = "";

    /// <summary>The third tab: "Drives and battery" on a laptop, "Drives" elsewhere.</summary>
    [ObservableProperty] private string _conditionTitle = "";

    /// <summary>What stands in place of all three parts while there is no scan result; null with one.</summary>
    [ObservableProperty] private string? _note;

    public bool HasResult => Note is null;

    partial void OnNoteChanged(string? value) => OnPropertyChanged(nameof(HasResult));

    /// <summary>Every row of the page that opens the details.</summary>
    internal IEnumerable<FindingItemViewModel> AllRows => new[] { Stability, Protection, Condition }.SelectMany(p => p.Rows.Concat(p.Folded));

    protected override async Task LoadAsync()
    {
        BuildResults();
        BuildDays();
        // Up to 5 MB of lines: not on the window's thread. Later scans of this run add nothing old enough to compare with.
        _history = await Task.Run(History);
        BuildCondition();
    }

    /// <summary>
    /// The checks' rows, after everything that changes a result: a scan, another profile, an ignored result. Only once the
    /// page was opened; until then nobody sees them, and opening it builds them.
    /// </summary>
    public void Rebuild()
    {
        if (WasLoaded) BuildResults();
    }

    internal void BuildResults()
    {
        var l = Loc.Instance;
        Note = Owner.Profile is not null ? null : l[ScanFailed() ? "Health_NoResult" : "Health_Scanning"];
        foreach (var part in new[] { Stability, Protection, Condition }) part.Show(Results(part.Checks));
        ConditionTitle = l[Owner.Profile?.IsLaptop == true ? "Health_Condition" : "Health_Disks"];
        Answer = HasResult ? l.Format("Health_Answer", Stability.Answer, Protection.Answer, Condition.Answer, ConditionTitle) : "";
    }

    // ---------------- the last 30 days ----------------

    /// <summary>The days in view: the newest with something on them, or all.</summary>
    public ObservableCollection<TimelineDay> Days { get; } = [];

    private IReadOnlyList<TimelineDay> _days = [];

    /// <summary>A month can have a line for nearly every day: the first few show, "Show all" opens the rest.</summary>
    internal const int DaysShownFirst = 7;

    [ObservableProperty] private bool _showAllDays;

    /// <summary>"Show all 19 days", "Show fewer days"; null when the first few are all there are. The button stays, and with it the keyboard focus.</summary>
    [ObservableProperty] private string? _showAllDaysText;

    /// <summary>"7 faults in the last 30 days", or that the logs are still being read or could not be.</summary>
    [ObservableProperty] private string _daysTitle = "";

    /// <summary>"Program crashed: 5, Unexpected shutdown: 2".</summary>
    [ObservableProperty] private string? _daysCounts;

    /// <summary>What the logs do not cover.</summary>
    [ObservableProperty] private string? _daysLimits;

    partial void OnShowAllDaysChanged(bool value) => ShowDays();

    [RelayCommand]
    private void ToggleDays() => ShowAllDays = !ShowAllDays;

    internal void BuildDays()
    {
        var extras = Owner.Profile?.Extras;
        var timeline = StabilityTimeline.Build(extras);
        var now = DateTime.Now;
        DaysTitle = timeline is null ? Missing(ScanPart.EventLogs, "Health_DaysUnread") : TimelineText.Summary(timeline, now);
        DaysCounts = timeline is null ? null : TimelineText.Counts(timeline);
        DaysLimits = timeline is null ? null : TimelineText.Limits(timeline, extras?.Stability, now);
        _days = timeline is null ? [] : TimelineText.Days(timeline, ChangeTitle, now);
        ShowDays();
    }

    /// <summary>In place of what is not there: that it is still being read, or that it could not be.</summary>
    private string Missing(string part, string unread) => Loc.Instance[Owner.Profile?.IsBeingRead(part) == true ? "Scan_StillReadingDetails" : unread];

    private void ShowDays()
    {
        Days.Clear();
        foreach (var day in ShowAllDays ? _days : _days.Take(DaysShownFirst)) Days.Add(day);
        ShowAllDaysText = _days.Count <= DaysShownFirst ? null
            : ShowAllDays ? Loc.Instance["Health_ShowFewerDays"] : Loc.Instance.Format("Health_ShowAllDays", _days.Count);
    }

    private string? ChangeTitle(string id) => Owner.ResolveTweak(id) is { } tweak ? Owner.Runner.Title(tweak) : null;

    // ---------------- condition ----------------

    private IReadOnlyList<HistoryRecord> _history = [];

    private void BuildCondition()
    {
        BuildDisks();
        BuildBattery();
    }

    public ObservableCollection<DiskRow> Disks { get; } = [];

    /// <summary>Shown in place of the drives when the scan read none.</summary>
    [ObservableProperty] private bool _disksEmpty;

    [ObservableProperty] private string _disksEmptyText = "";

    /// <summary>The battery's rows; empty on a PC without one.</summary>
    public ObservableCollection<SummaryItem> Battery { get; } = [];

    internal void BuildDisks()
    {
        Disks.Clear();
        var lang = Lang;
        // The scan reads the reliability counters; run elevated, a drive without them simply reports none (USB
        // enclosures, card readers, virtual disks), so only a scan without administrator rights points to them.
        var elevated = Owner.Profile?.Elevation?.IsElevated ?? DataPaths.ProcessIsElevated;
        foreach (var d in Owner.Profile?.Extras?.DiskHealth ?? [])
        {
            var details = new List<string>();
            void Add(List<string> to, string label, string value) => to.Add($"{Labels.Current.Get(lang, label)}: {value}");
            if (d.TemperatureC is { } t) Add(details, "fact.diskTemperature", $"{t} °C");
            if (d.WearPercent is { } w) Add(details, "fact.diskWear", $"{w} %");
            if (d.PowerOnHours is { } h) Add(details, "fact.diskPowerOnHours", $"{h:N0}");
            var more = new List<string>();
            if (d.Nvme is { } nvme)
            {
                Add(more, "fact.diskSpare", $"{nvme.AvailableSparePercent} %");
                if (nvme.BytesWritten is { } written) Add(more, "fact.diskWritten", ByteSize.Format(written));
                if (nvme.MediaErrors is { } errors) Add(more, "fact.diskMediaErrors", $"{errors:N0}");
            }
            var line = more.Count > 0 ? string.Join(", ", more) + "." : null;
            if (ConditionTrend.Wear(_history, d.Name, d.WearPercent, DateTimeOffset.Now) is { } earlier)
                line = (line is null ? "" : line + " ") + Loc.Instance.Format("Health_WearBefore", earlier.Value, VisitText.Day(earlier.Since.LocalDateTime, DateTime.Now));
            Disks.Add(new DiskRow(Labels.Current.Value(lang, Optimizer.Core.Findings.FactValues.Disk(d.Name, d.MediaType, d.BusType)), Labels.Current.Get(lang, $"value.health{d.Health}"),
                d.IsCritical ? "Critical" : d.IsProblem ? "Problem" : d.Health == Optimizer.Core.Hardware.DiskHealthStatus.Unknown ? "Unknown" : "Ok",
                details.Count > 0 ? string.Join(", ", details) : Loc.Instance[elevated ? "Health_NoCounters" : "Health_CountersNeedAdmin"], line));
        }
        DisksEmptyText = Missing(ScanPart.DiskHealth, "Health_DisksNone");
        DisksEmpty = Disks.Count == 0;
    }

    internal void BuildBattery()
    {
        Battery.Clear();
        if (Owner.Profile is not { } profile) return;
        var usage = CatalogData.Current.Profiles.Profiles.FirstOrDefault(p => p.Id == "battery");
        foreach (var row in BatteryText.Rows(profile, _history, usage, ChangeTitle, DateTime.Now)) Battery.Add(row);
    }
}
