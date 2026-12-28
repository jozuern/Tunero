using Optimizer.App.Services;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.History;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Developer aid (--overview-demo with --screenshot): the states of the Overview that this PC is not in. nothing: every
/// check passed; failed: the scan breaks off; scanning: it takes three seconds longer; every other state: some settings read
/// as not applied, so the checklist has lines. fixable adds a problem whose fix needs something first and two settings
/// against the Gaming profile, busy six problems more than there are, open opens the row of the settings. What it shows is
/// made up, and nothing is changed.
/// </summary>
internal sealed class OverviewDemoScan(IScanSource source, string state) : IScanSource
{
    public async Task<ScanResult> RunAsync(IProgress<string>? progress, HardwareProfile? previous, IReadOnlyList<ProcessCpu>? lastSample, StaleParts stale)
    {
        if (state == "failed") throw new InvalidOperationException("--overview-demo failed");
        var scan = await source.RunAsync(progress, previous, lastSample, stale);
        // Long enough for --shot-scanning, however fast this PC is.
        if (state == "scanning") await Task.Delay(TimeSpan.FromSeconds(3));
        return state switch
        {
            "nothing" => new ScanResult(scan.Profile, OnlyPassed(scan.Findings), null),
            "fixable" => new ScanResult(scan.Profile, scan.Findings.Select(f => f.Id == Blocked ? f with { Status = FindingStatus.Problem } : f).ToList(), null),
            "busy" => new ScanResult(scan.Profile, Busy(scan.Findings), null),
            _ => scan,
        };
    }

    /// <summary>TRIM is off; its fix needs administrator rights, which the Debug exe does not have.</summary>
    private const string Blocked = "F18.trim", BlockedFix = "storage.trimOn";
    private static readonly string[] Against = ["quiet.boostOff", "quiet.powerModeEfficiency"];

    private static List<Finding> Busy(IReadOnlyList<Finding> findings)
    {
        var more = findings.Where(f => f is { Status: FindingStatus.Ok, Kind: FindingKind.Finding, Impact: > 0 }).DistinctBy(f => f.Id).Take(6).ToHashSet();
        return [.. findings.Select(f => more.Contains(f) ? f with { Status = FindingStatus.Problem } : f)];
    }

    private static IReadOnlyList<Finding> OnlyPassed(IReadOnlyList<Finding> findings) =>
        findings.Where(f => CheckResults.Of(f, Core.Catalog.CatalogData.Current.Guide) is null or CheckResult.Passed).ToList();

    public (HardwareProfile Profile, IReadOnlyList<Finding> Findings) WithSample(HardwareProfile scanned, IReadOnlyList<ProcessCpu>? sample) => source.WithSample(scanned, sample);

    public Facts BuildFacts(HardwareProfile profile, IReadOnlyList<Finding> findings, IReadOnlySet<string> ignoredResults) => source.BuildFacts(profile, findings, ignoredResults);

    public TweakRead ReadStates(HardwareProfile profile, IReadOnlyList<Finding> findings, IReadOnlySet<string> ignoredResults)
    {
        var read = source.ReadStates(profile, findings, ignoredResults);
        var open = state == "nothing" ? []
            : read.Catalog.Where(s => s.Tweak is { Hidden: false, Preview: false } && s.Impact > 0 && s.State is not (TweakState.NotApplicable or TweakState.Unsupported))
                .GroupBy(s => s.Tweak.IsBatchSafe).SelectMany(g => g.OrderByDescending(s => s.Impact).Take(g.Key ? 4 : 1)).Select(s => s.Tweak.Id).ToHashSet();
        return read with
        {
            Catalog = read.Catalog.Select(s => state == "fixable" && s.Tweak.Id == BlockedFix ? s with { State = TweakState.NotApplied, Recommended = false }
                : state == "fixable" && Against.Contains(s.Tweak.Id) ? s with { State = TweakState.Applied, HasBackup = s.Tweak.Id == Against[0] }
                : open.Contains(s.Tweak.Id) ? s with { State = TweakState.NotApplied, Recommended = true, HasBackup = false, Blocks = [] }
                : s.Recommended ? s with { Recommended = false } : s).ToList(),
            Drift = [],
        };
    }

    public string WindowsBuild => source.WindowsBuild;
}

public sealed partial class MainViewModel
{
    /// <summary>Developer aid for screenshots: the cards of the Overview that come after a change, a restart, an update or a visit (<see cref="OverviewDemoScan"/>).</summary>
    public void PreviewOverview(string state)
    {
        var tweaks = _services.Catalog.Tweaks.Where(t => t is { Hidden: false, Preview: false, IsBatchSafe: true } && t.Impact.Effect.Count > 0).ToList();
        switch (state)
        {
            case "done" or "restart":
                var applied = tweaks.Where(t => !t.Restart && !t.SignOut).Take(2).Concat(tweaks.Where(t => state == "restart" ? t.Restart : t.SignOut).Take(1)).ToList();
                var failed = tweaks.First(t => !applied.Contains(t));
                var solved = _state.Findings.Where(f => CheckResults.Of(f, _catalog.Guide) == CheckResult.Passed && f.Kind == FindingKind.Finding).Take(1)
                    .Select(f => f with { Status = FindingStatus.Problem }).ToList();
                _cardMadeUp = true;
                _before = new Before(new AppliedChanges(
                    [.. applied.Select(t => new BatchItemResult(t, new ApplyResult(ApplyOutcome.Applied, []))),
                     new BatchItemResult(failed, new ApplyResult(ApplyOutcome.Failed, [], "0x80070005"))]) { IsBatch = true },
                    [.. _state.ProfiledFindings, .. solved]) { Came = new Outcome(solved, Open: false) };
                BuildResultCard();
                BuildBanners();
                break;
            case "ineffect":
                _cardMadeUp = true;
                _inEffect = tweaks.Where(t => t.Restart).Take(3).Select(t => t.Id).ToList();
                BuildResultCard();
                break;
            case "since" or "update":
                var lines = new List<VisitLine>
                {
                    new(VisitChange.BiosAndMemory) { From = "1654", To = "1807", FromValue = 6000, ToValue = 4800, Finding = "A.xmp" },
                    new(VisitChange.LessFreeSpace) { Name = "C:", FromValue = 212L << 30, ToValue = 148L << 30 },
                    new(VisitChange.NewStartup) { Names = ["Discord", "Epic Games Launcher"] },
                };
                if (state == "update") lines.Add(new(VisitChange.Windows) { From = "26200.7171", To = "26300.1120" });
                var now = new DateTimeOffset(_system.Now());
                _sinceMadeUp = true;
                Since = new SinceCard(VisitText.Title(now.AddDays(-6), now),
                    VisitText.Rows(new VisitComparison(now.AddDays(-6), lines), _state.Findings, _ => true, new UpdateReport(2, 1, 2, 0)));
                break;
            case "open":
                OpenTodo(Todos.FirstOrDefault(r => r.IsSettings));
                break;
            case "goal":
                PreviewGoal();
                break;
            case "news" when _catalog.News.Versions is [var newest, ..]:
                RunningVersion = newest.Number;
                OnPropertyChanged(nameof(HasNews));
                _newsWanted = NewsOpen = true;
                BuildNews();
                break;
        }
    }
}
