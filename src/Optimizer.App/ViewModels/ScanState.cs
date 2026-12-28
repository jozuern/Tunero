using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>What <see cref="ScanState.Updated"/> says changed; the window builds the matching rows again.</summary>
internal enum ScanUpdate
{
    /// <summary>A scan started (<see cref="ScanState.IsScanning"/>).</summary>
    Started,

    /// <summary>Every tweak's state was read again: explanations built from the old states are out of date.</summary>
    StatesRead,

    /// <summary>The scan's result is in (profile, findings, tweak states, plan): every list is built again.</summary>
    Scanned,

    /// <summary>The scan is over, after its result or with an error (<see cref="ScanState.ScanFailed"/>).</summary>
    Ended,

    /// <summary>
    /// The checks ran again (the background CPU sample or a late part completed the hardware profile, or the language
    /// changed); lists follow with one of the next two, or with <see cref="Scanned"/> when the hardware they show changed.
    /// </summary>
    SampleAdded,

    /// <summary>The tweak states were read again after the sample: every list is built again.</summary>
    TweaksRead,

    /// <summary>Only the findings and the plan changed (the sample): the finding lists and the plan are built again.</summary>
    FindingsChanged,
}

/// <summary>Where a check's result shows after the last scan (<see cref="ScanState.PlaceOf"/>), for the search.</summary>
internal enum FindingPlace
{
    /// <summary>In a list as long as nothing is filtered: a problem, a note, an unknown result, or the game access card.</summary>
    Listed,

    /// <summary>Under "Ignored results" on the Overview.</summary>
    Ignored,

    /// <summary>Passed: listed only when the user picks "Passed" over the results.</summary>
    Passed,

    /// <summary>Its only result says that the check is not for this hardware: in no list, but its details say why.</summary>
    NotForThisPc,

    /// <summary>The scan has a result, but the active profile does not show the check.</summary>
    HiddenByProfile,

    /// <summary>No result on this PC (the check does not apply, such as a battery check on a desktop), or no scan yet.</summary>
    NoResult,
}

/// <summary>A problem the user says they have solved.</summary>
/// <param name="At">When they said it.</param>
/// <param name="Back">A newer sign came since: it is on the list again, and its row says so.</param>
public sealed record DoneStep(DateTimeOffset At, bool Back = false);

/// <summary>Why a problem the check still finds asks nothing of the user.</summary>
public enum SettledBy
{
    /// <summary>They solved it, and the check looks back over weeks in which it was not.</summary>
    Done,

    /// <summary>They undid the change that solves it.</summary>
    TakenBack,
}

/// <param name="At">When the user did it.</param>
public sealed record Settled(SettledBy By, DateTimeOffset At);

/// <summary>The data of the "all changes survived the Windows update" notice.</summary>
internal sealed record WindowsUpdateNotice(string Last, string Current, int Backups);

/// <summary>
/// The window's scan and plan state without WPF: the last scan's hardware profile, findings and tweak states, the
/// profile in use and the plan the Overview's checklist applies, the changes no longer in place, and the logic around them (one
/// scan at a time, the background CPU sample and late parts merged after the page is ready, the profile choice after a scan, ignored
/// results and recommendations). <see cref="MainViewModel"/> keeps the text, the observable properties and the rows and
/// builds them again on <see cref="Updated"/>.
/// <para>
/// Single-threaded: every call, and every continuation after an await, runs on the caller's thread (the window's UI
/// thread). The system is read off that thread through <see cref="IScanSource"/> in one trip per step, and every await
/// here comes back to the caller's context (none is configured to skip it), so a result always reaches the thread that
/// owns this state. ArchitectureTests holds that.
/// </para>
/// </summary>
/// <param name="saveSettings">Saves <paramref name="settings"/> (the profile the first scan picks, the ignore lists, the Windows version seen).</param>
/// <param name="changeBusy">A change runs now: it rescans when it is done, so the background sample does not read the states in the middle of it.</param>
/// <param name="now">The clock for <see cref="LastScanTime"/>; null: the PC's.</param>
/// <param name="visits">Compares the scans with the last visit and records them; null: neither (a screenshot, a timing run, tests).</param>
internal sealed class ScanState(CatalogData catalog, AppSettings settings, Action saveSettings, IScanSource source, Func<bool> changeBusy,
    Func<DateTime>? now = null, VisitState? visits = null)
{
    private Task? _scan;

    /// <summary>Counts the scans: what came late for an earlier one is out of date.</summary>
    private int _scans;

    /// <summary>The changes in place when the states were read last, for the scan's record.</summary>
    private IReadOnlyList<string> _activeChanges = [];

    /// <summary>The changes the user undid, as the states were read last, also those recommended again since.</summary>
    private IReadOnlyDictionary<string, DateTimeOffset> _undone = new Dictionary<string, DateTimeOffset>();

    /// <summary>The record of the last full scan, until it is written: once, when nothing is still being read or a new scan starts.</summary>
    private ScanRecord? _unrecorded;

    /// <summary>
    /// What the pages have not been told of a late part or a new language, because a change ran when it came: a confirmation
    /// that is cancelled and an install that fails end without a scan (<see cref="CatchUpAsync"/>).
    /// </summary>
    private ScanUpdate? _owed;
    private bool _rescanRequested;

    /// <summary>Someone asked for a scan that reads everything: the next one that starts does, whatever else was asked for.</summary>
    private bool _fullRequested;

    private StaleParts _stale;

    /// <summary>What changed; raised on the thread that owns this state, before the call or scan that changed it goes on.</summary>
    public event Action<ScanUpdate>? Updated;

    /// <summary>A probe of the running scan started (its name, for the status line).</summary>
    public event Action<string>? Probed;

    /// <summary>
    /// What the window refreshes after every scan, good or failed, before the next one starts or the background sample is
    /// merged (the Changes page's backups); the scan task includes it.
    /// </summary>
    public Func<Task>? AfterScan { get; set; }

    /// <summary>Developer switch --profile: use this profile for the session without saving it.</summary>
    public string? ProfileOverride { get; set; }

    /// <summary>The hardware the last scan read; null before the first scan has finished.</summary>
    public HardwareProfile? Profile { get; private set; }
    public IReadOnlyList<Finding> Findings { get; private set; } = [];
    public IReadOnlyList<TweakStatus> TweakStates { get; private set; } = [];
    public IReadOnlyList<TweakStatus> DeviceStates { get; private set; } = [];
    public IReadOnlyList<DriftItem> Drift { get; private set; } = [];

    /// <summary>The changes no longer in place that the user leaves as they are: on the Changes page, and mentioned nowhere else.</summary>
    public IReadOnlyList<DriftItem> Left { get; private set; } = [];
    public Facts Facts { get; private set; } = new();
    public DateTime? LastScanTime { get; private set; }

    /// <summary>Once per Windows update, when every change survived it (a reset shows in the drift banner instead).</summary>
    public WindowsUpdateNotice? UpdateNotice { get; private set; }

    /// <summary>What is different since the last visit; null on the first one.</summary>
    public VisitComparison? Since => visits?.Since;

    /// <summary>What the re-apply task applied again since the window was last open; said once, at the start after it.</summary>
    public ReapplyNotice? Reapplied => visits?.Reapplied;

    /// <summary>What was changed and undone before this start; known after the first scan.</summary>
    public IReadOnlyList<Core.History.TweakRecord> ChangedBefore => visits?.Changes ?? [];

    /// <summary>
    /// The results that show again because they got worse since they were ignored, with the time they were (null: not known),
    /// by <see cref="IgnoredResults.Key"/>.
    /// </summary>
    public IReadOnlyDictionary<string, DateTimeOffset?> ShownAgain => settings.ShownAgain;

    /// <summary>Usage profile: decides recommendations, impact, "works against" and which findings count (no setting by itself).</summary>
    public UsageProfile Usage { get; private set; } = catalog.Profiles.Default;

    /// <summary>The profile that fits this PC best (the picker offers it when another one is in use).</summary>
    public UsageProfile? Suggested { get; private set; }

    /// <summary>The first scan picked and saved the profile (a banner mentions it once).</summary>
    public bool ProfileAutoSet { get; private set; }

    public IReadOnlyList<ProfiledTweak> Profiled { get; private set; } = [];
    public IReadOnlyList<Finding> ProfiledFindings { get; private set; } = [];

    /// <summary>The ignored results the active profile would show, with its impact (set with the plan, <see cref="ApplyProfile"/>).</summary>
    public IReadOnlyList<Finding> IgnoredFindings { get; private set; } = [];
    public RecommendationPlan Plan { get; private set; } = new([], []);

    /// <summary>The changes the user undid and has not asked for again, by tweak id: none of them is recommended or offered as a fix.</summary>
    public IReadOnlyDictionary<string, DateTimeOffset> TakenBack { get; private set; } = new Dictionary<string, DateTimeOffset>();

    public bool IsScanning { get; private set; }

    /// <summary>
    /// The scan that runs, or the last one, is the quick rescan (after a change, or when the page with the results was opened
    /// after one): the results shown meanwhile are the last ones, and changes may be asked for.
    /// </summary>
    public bool IsRefresh { get; private set; }

    /// <summary>What changes since the last scan started made out of date in its result (<see cref="MarkStale"/>).</summary>
    public StaleParts Stale => _stale;

    /// <summary>
    /// The problems the last quick rescan no longer found, as they were listed before it; empty after a full scan. A
    /// problem whose check could not answer this time is not solved, and neither is one the user ignored.
    /// </summary>
    public IReadOnlyList<Finding> Solved { get; private set; } = [];

    /// <summary>The last scan stopped with an error.</summary>
    public bool ScanFailed { get; private set; }

    /// <summary>The last finished background CPU sample, reused by a quick rescan after a change.</summary>
    public IReadOnlyList<ProcessCpu>? LastBackgroundSample { get; private set; }

    /// <summary>The scan that runs now, or a finished task.</summary>
    public Task ScanInProgress => _scan is { IsCompleted: false } scan ? scan : Task.CompletedTask;

    /// <summary>
    /// Ends once the parts are shown that the first scan did not wait for (<see cref="HardwareProfile.Following"/>), at once
    /// without any. Not for a part that hangs: that one may never answer.
    /// </summary>
    public Task FollowingShown { get; private set; } = Task.CompletedTask;

    /// <summary>The parts of the scan (<see cref="ScanPart"/>) that have not answered yet: their checks say so instead of a result.</summary>
    public IReadOnlySet<string> StillReading => Profile?.StillReading ?? new HashSet<string>();

    private void Raise(ScanUpdate update) => Updated?.Invoke(update);

    /// <summary>The ignored results' keys, as a copy a background read can use while the list changes.</summary>
    public IReadOnlySet<string> IgnoredKeys() => settings.IgnoredFindings.ToHashSet(StringComparer.Ordinal);

    /// <summary>The ids of the tweaks whose recommendation the user ignores.</summary>
    public IReadOnlySet<string> IgnoredTweakIds() => settings.IgnoredTweaks.ToHashSet(StringComparer.Ordinal);

    /// <summary>Passed, or not for this hardware: the finding lists leave it out (<see cref="CheckResults"/>).</summary>
    public static bool IsPassed(Finding f) => f.Kind != FindingKind.GameAccess && CheckResults.Of(f, CatalogData.Current.Guide) is null or CheckResult.Passed;

    /// <summary>
    /// Where the result of check <paramref name="id"/> shows: the search opens it there. A check with several results (one
    /// per drive) counts as listed when one of them is.
    /// </summary>
    public FindingPlace PlaceOf(string id)
    {
        var shown = ProfiledFindings.Where(f => f.Id == id).ToList();
        if (shown.Any(f => f.Kind == FindingKind.GameAccess || !IsPassed(f))) return FindingPlace.Listed;
        if (IgnoredFindings.Any(f => f.Id == id)) return FindingPlace.Ignored;
        if (shown.Any(f => CheckResults.Of(f, CatalogData.Current.Guide) == CheckResult.Passed)) return FindingPlace.Passed;
        if (shown.Count > 0) return FindingPlace.NotForThisPc;
        return Findings.Any(f => f.Id == id) ? FindingPlace.HiddenByProfile : FindingPlace.NoResult;
    }

    /// <summary>
    /// One scan at a time. A call while a scan runs asks for one more scan after it (the running one may have read the
    /// system before a change finished) and returns the task that ends after both, so two scans never race and an
    /// older result can never overwrite a newer one.
    /// </summary>
    /// <param name="reuseSlowParts">After a change: only what a change can affect is read again, unless a full scan was asked for too.</param>
    public Task ScanAsync(bool reuseSlowParts = false)
    {
        if (!reuseSlowParts) _fullRequested = true;
        if (_scan is { IsCompleted: false })
        {
            _rescanRequested = true;
            return _scan;
        }
        return _scan = ScanUntilCurrentAsync();
    }

    /// <summary>A change was made that no scan followed yet (a cleanup, an uninstall, a startup entry): the next quick rescan reads it.</summary>
    public void MarkStale(StaleParts parts) => _stale |= parts;

    private async Task ScanUntilCurrentAsync()
    {
        // Several scans in a row are one to the window: what is solved is counted from before the first.
        var before = ProfiledFindings;
        do
        {
            _rescanRequested = false;
            await ScanOnceAsync(before);
        }
        while (_rescanRequested);
    }

    private async Task ScanOnceAsync(IReadOnlyList<Finding> before)
    {
        Task<IReadOnlyList<ProcessCpu>>? pendingSample = null;
        Task<LateHardware>? late = null;
        _scans++;
        // After a change only what a change can affect is read again; "Scan again" reads everything.
        var previous = _fullRequested ? null : Profile;
        _fullRequested = false;
        // Taken now: a change that ends while this scan runs marks its part again, for the next one.
        var stale = _stale;
        _stale = StaleParts.None;
        IsRefresh = previous is not null;
        Solved = [];
        // The parts still missing in it are this scan's from here on.
        var visit = _unrecorded;
        _unrecorded = null;
        IsScanning = true;
        Raise(ScanUpdate.Started);
        var failed = false;
        try
        {
            var progress = new Progress<string>(probe => Probed?.Invoke(probe));
            var lastSample = LastBackgroundSample;
            var ignored = IgnoredKeys();
            var steps = new Dictionary<string, IgnoredStep>(settings.IgnoredSteps, StringComparer.Ordinal);
            // Scan, findings and every tweak's state in one trip to the background: at the start the UI thread is busy
            // drawing the window, and a return to it in between waited for that (the states were read only after the
            // window was drawn). The page is ready without the 3 second background CPU sample; that one check follows
            // when it is done.
            (var scanned, var tweaks, ignored, var earlier) = await Task.Run(async () =>
            {
                if (visit is not null) visits!.Record(visit);
                var result = await source.RunAsync(progress, previous, lastSample, stale);
                // A result that got worse since it was ignored counts again.
                var still = IgnoredResults.StillIgnored(result.Findings, ignored, steps);
                return (result, source.ReadStates(result.Profile, result.Findings, still), still, visits?.ReadEarlier());
            });
            ReviewIgnored(scanned.Findings, scanned.Profile);
            visits?.Begin(earlier);
            // A result ignored while the scan ran is not in the facts it read: read the states again with it, or a
            // tweak recommended for that result would stay recommended until the next scan.
            for (var current = IgnoredKeys(); !current.SetEquals(ignored); current = IgnoredKeys())
            {
                var keys = ignored = current;
                tweaks = await Task.Run(() => source.ReadStates(scanned.Profile, scanned.Findings, keys));
            }
            pendingSample = scanned.PendingSample;
            late = scanned.Late;
            if (previous is not null) Solved = SolvedBy(before, scanned.Findings, scanned.Profile);
            Findings = scanned.Findings;
            Profile = scanned.Profile;
            ShowTweakStates(tweaks);
            LastScanTime = Now;
            _owed = null;
            var record = CompareVisit();
            // A quick rescan after a change is no visit of its own: only a full scan is recorded.
            if (previous is null) _unrecorded = record;
            Raise(ScanUpdate.Scanned);
        }
        catch (Exception ex)
        {
            Log.Error("ui", "scan failed", ex);
            failed = true;
            _stale |= stale;
        }
        finally
        {
            ScanFailed = failed;
            IsScanning = false;
            Raise(ScanUpdate.Ended);
        }
        if (AfterScan is { } after) await after();
        // What is still read belongs to this visit: the startup programs that follow in a moment, and a part that hangs.
        if (late is null || IsComplete) await RecordVisitAsync();
        if (late is not null)
        {
            var completing = CompleteAsync(late);
            if (Profile?.Following.Count > 0) FollowingShown = completing;
            completing.Forget("late parts");
        }
        if (pendingSample is not null) CompleteBackgroundSampleAsync(pendingSample).Forget("background CPU sample");
    }

    /// <summary>Compares the result as it is now with the last visit; null without a history. The record that waits takes it over.</summary>
    private ScanRecord? CompareVisit()
    {
        if (visits is null || Profile is null) return null;
        var record = ScanRecord.From(Profile, Findings, Usage, ReadinessScore.Compute(ProfiledFindings), _activeChanges, Profile.Extras?.StartupPrograms);
        visits.Compare(record);
        if (_unrecorded is not null) _unrecorded = record;
        return record;
    }

    /// <summary>Every part answered or its time is up, and the pages show it. A part that answers after its time is compared, but no longer recorded.</summary>
    private bool IsComplete => _owed is null && Profile is { Following.Count: 0, StillReading.Count: 0 };

    private async Task RecordVisitAsync()
    {
        if (_unrecorded is not { } record) return;
        _unrecorded = null;
        await Task.Run(() => visits!.Record(record));
    }

    /// <summary>
    /// The problems of <paramref name="before"/> that <paramref name="after"/> no longer has. A check that names its drive or
    /// display only for a problem reports the passed result without it, so a result that is gone counts as solved too, unless
    /// its check now has an unknown result or lacks a part it needs in <paramref name="profile"/>: it can be silent then.
    /// A result that lists less than before or is no longer critical is better, not solved: what it lists and its step,
    /// which the ignore list goes by (<see cref="IgnoredResults.Key"/>), do not count here.
    /// </summary>
    internal static IReadOnlyList<Finding> SolvedBy(IEnumerable<Finding> before, IReadOnlyList<Finding> after, HardwareProfile profile)
    {
        static string Which(Finding f) => $"{f.Key}|{f.Identity}";
        var problems = after.Where(f => f.IsProblem).Select(Which).ToHashSet(StringComparer.Ordinal);
        return before.Where(f => f.IsProblem && !problems.Contains(Which(f)) && WasLookedAt(f.Id, after, profile)).ToList();
    }

    /// <summary>The scan could judge check <paramref name="id"/>: no result of it then means that there is nothing to say.</summary>
    private static bool WasLookedAt(string id, IReadOnlyList<Finding> results, HardwareProfile profile) =>
        !CheckNeeds.IsMissing(id, profile) && !results.Any(f => f.Id == id && f.Status == FindingStatus.Unknown);

    private DateTime Now => now?.Invoke() ?? DateTime.Now;

    /// <summary>
    /// The ignore list after a scan: a result ignored by an older version takes the step it has now, and one that is worse than
    /// when it was ignored leaves the list and is marked (<see cref="ShownAgain"/>) until it is ignored again or gone.
    /// </summary>
    private void ReviewIgnored(IReadOnlyList<Finding> findings, HardwareProfile profile)
    {
        var changed = false;
        foreach (var f in findings)
        {
            var key = IgnoredResults.Key(f);
            if (f.Severity is not { } step || !settings.IgnoredFindings.Contains(key, StringComparer.Ordinal)) continue;
            if (!settings.IgnoredSteps.TryGetValue(key, out var then))
            {
                settings.IgnoredSteps[key] = new IgnoredStep(step, null);
                changed = true;
            }
            else if (step > then.Severity)
            {
                settings.IgnoredFindings.RemoveAll(k => k == key);
                settings.IgnoredSteps.Remove(key);
                settings.ShownAgain[key] = then.At;
                changed = true;
                Log.Info("findings", "an ignored result got worse and shows again", new { key, then.Severity, now = step });
            }
        }
        var current = findings.Select(IgnoredResults.Key).ToHashSet(StringComparer.Ordinal);
        // Without what it needs a check has no result: that solves nothing.
        foreach (var gone in settings.ShownAgain.Keys.Where(k => !current.Contains(k) && WasLookedAt(k.Split('#', '|')[0], findings, profile)).ToList())
            changed |= settings.ShownAgain.Remove(gone);
        changed |= ReviewDone(findings, profile);
        if (changed) saveSettings();
    }

    /// <summary>The problem itself, whatever its step or the number of things it lists: what the user says they have solved.</summary>
    internal static string ProblemKey(Finding f) => $"{f.Key}|{f.Identity}";

    /// <summary>
    /// What the user said they had solved, after a scan: one the check no longer calls a problem is over, and one with a newer
    /// sign is back on the list. A check that could not look says neither.
    /// </summary>
    private bool ReviewDone(IReadOnlyList<Finding> findings, HardwareProfile profile)
    {
        var changed = false;
        foreach (var (key, done) in settings.DoneSteps.ToList())
        {
            var problem = findings.FirstOrDefault(f => f.IsProblem && ProblemKey(f) == key);
            if (problem is null)
            {
                if (WasLookedAt(key.Split('#', '|')[0], findings, profile)) changed |= settings.DoneSteps.Remove(key);
            }
            else if (!done.Back && !IsBefore(problem, done.At))
            {
                settings.DoneSteps[key] = done with { Back = true };
                changed = true;
                Log.Info("findings", "a problem the user had solved is back", new { key, done.At, sign = problem.LastSign });
            }
        }
        return changed;
    }

    /// <summary>Every sign of the problem is older than <paramref name="at"/>. One that is seen as it is now never is.</summary>
    private static bool IsBefore(Finding problem, DateTimeOffset at) => problem.LastSign is { } sign && DateTime.SpecifyKind(sign, DateTimeKind.Utc) <= at.UtcDateTime;

    /// <summary>
    /// The user says they have solved it. Kept only for a check that looks back: any other one sees at the next scan whether
    /// it is so.
    /// </summary>
    public void NoteDone(Finding problem)
    {
        if (problem is not { IsProblem: true, LastSign: not null }) return;
        settings.DoneSteps[ProblemKey(problem)] = new DoneStep(Now);
        saveSettings();
    }

    /// <summary>Not solved after all: back on the list.</summary>
    public void ForgetDone(Finding problem)
    {
        if (settings.DoneSteps.Remove(ProblemKey(problem))) saveSettings();
    }

    /// <summary>What the user said about solving it, also when it is back since.</summary>
    public DoneStep? DoneOf(Finding problem) => problem.IsProblem ? settings.DoneSteps.GetValueOrDefault(ProblemKey(problem)) : null;

    /// <summary>
    /// Why the problem is off the user's list although the check still finds it; null: it is on it. An undone fix settles only
    /// what the user can decide: missing protection and a critical result stay.
    /// </summary>
    public Settled? SettledOf(Finding problem)
    {
        if (!problem.IsProblem) return null;
        if (DoneOf(problem) is { Back: false } done) return new Settled(SettledBy.Done, done.At);
        if (problem.Critical || problem.Kind == FindingKind.Protection) return null;
        var undone = UndoneFixesOf(problem).ToList();
        // Another change solves it as well: that one is recommended in its place.
        return undone.Count == 0 || Plan.Items.Concat(Plan.Excluded).Any(i => i.Solves(problem))
            || problem.Fix is null && Profiled.Any(p => !p.Ignored && !p.Status.LeftAsIs && p.CanFix(problem.Id)) ? null
            : new Settled(SettledBy.TakenBack, undone.Max(id => TakenBack[id]));
    }

    private IEnumerable<string> UndoneFixesOf(Finding problem) => problem.Fix is { } own ? TakenBack.ContainsKey(own.Id) ? [own.Id] : []
        : Profiled.Where(p => p.TakenBack is not null && p.Tweak.Fixes.Contains(problem.Id)).Select(p => p.Tweak.Id);

    /// <summary>The user wants undone changes recommended again: the plan is rated again, nothing is read.</summary>
    public void RecommendAgain(IReadOnlyCollection<string> tweakIds)
    {
        if (tweakIds.Count == 0) return;
        foreach (var id in tweakIds) settings.RecommendedAgain[id] = Now;
        saveSettings();
        ApplyProfile();
    }

    /// <summary>The same for what solves this problem.</summary>
    public void RecommendFixesAgain(Finding problem) => RecommendAgain(UndoneFixesOf(problem).ToList());

    /// <summary>The history was deleted (Settings): the lines about the last visit go with it.</summary>
    public void ForgetVisits() => visits?.Forget();

    /// <summary>
    /// The 3 second background CPU sample finished after the page was ready: its check (F11) is evaluated now. Skipped
    /// when a newer scan replaced the result meanwhile; that scan's own sample follows.
    /// </summary>
    private async Task CompleteBackgroundSampleAsync(Task<IReadOnlyList<ProcessCpu>> pending)
    {
        var scan = _scans;
        IReadOnlyList<ProcessCpu>? sample;
        try
        {
            sample = await pending;
        }
        catch (Exception ex)
        {
            Log.Warn("scan", $"background CPU sample failed: {ex.Message}");
            return;
        }
        LastBackgroundSample = sample;
        await InTurnAsync(scan, shown => ReevaluateAsync(shown, shown, sample, keepProfile: false));
    }

    /// <summary>
    /// The next parts that answered after the result of this scan was shown: the checks run again with them. What still
    /// hangs then gets a round of its own when it answers. The next scan ends it: that one reads everything itself.
    /// </summary>
    private async Task CompleteAsync(Task<LateHardware> late)
    {
        var scan = _scans;
        LateHardware? came = null;
        try
        {
            came = await late;
        }
        catch (Exception ex)
        {
            Log.Warn("scan", $"late parts failed: {ex.Message}");
        }
        // More than the two notes hangs on any other part: the tweaks that fit this PC, and the pages that show its hardware.
        if (came is not null)
            await InTurnAsync(scan, shown => ReevaluateAsync(shown, came.Profile, shown.Extras?.BackgroundCpu, keepProfile: false, hardwareChanged: !came.Came.IsSubsetOf(ScanPart.OnlyNotes)));
        if (scan != _scans) return;
        if (came is null || IsComplete) await RecordVisitAsync();
        if (came?.Next is { } next && scan == _scans) CompleteAsync(next).Forget("late parts");
    }

    private Task _turn = Task.CompletedTask;

    /// <summary>
    /// Runs <paramref name="merge"/> after the one before it, on the result as it is then: the sample, a late part and a new
    /// language can come together, and each would replace the result of the other. Not when a newer scan runs or has run.
    /// </summary>
    private Task InTurnAsync(int scan, Func<HardwareProfile, Task> merge)
    {
        return _turn = AfterAsync(_turn);

        async Task AfterAsync(Task before)
        {
            await before.ContinueWith(_ => { }, TaskScheduler.Default);
            if (scan == _scans && !IsScanning && Profile is { } shown) await merge(shown);
        }
    }

    /// <summary>
    /// The language changed: the checks format numbers in their facts ("59,94 Hz") when they run, so they run again on
    /// the kept profile and the result pages show the new language's format.
    /// </summary>
    public Task ReevaluateForLanguageAsync() =>
        InTurnAsync(_scans, shown => ReevaluateAsync(shown, shown, shown.Extras?.BackgroundCpu, keepProfile: true));

    /// <summary>The checks evaluated again on <paramref name="hardware"/>; skipped when a newer scan replaced <paramref name="shown"/> meanwhile.</summary>
    /// <param name="hardwareChanged">Tweaks and pages show what is new in it: everything is built again.</param>
    private async Task ReevaluateAsync(HardwareProfile shown, HardwareProfile hardware, IReadOnlyList<ProcessCpu>? sample, bool keepProfile, bool hardwareChanged = false)
    {
        var (evaluated, findings) = await Task.Run(() => source.WithSample(hardware, sample));
        if (!ReferenceEquals(Profile, shown) || IsScanning) return;
        if (!keepProfile) ReviewIgnored(findings, hardware);
        var ignored = IgnoredKeys();
        var completed = keepProfile ? shown : evaluated;
        var facts = await Task.Run(() => source.BuildFacts(completed, findings, ignored));
        if (!ReferenceEquals(Profile, shown) || IsScanning) return;
        Findings = findings;
        Profile = completed;
        Raise(ScanUpdate.SampleAdded);
        // Reading every tweak's state takes most of a second and recreating every row makes each page draw again; the
        // sample changes only its own check, which no tweak reads today. Both happen only when a tweak depends on it, or
        // when a result was ignored meanwhile (the facts just built still hold it).
        if (_owed is not null || hardwareChanged || TweaksDependOn(Facts, facts) || !ignored.SetEquals(IgnoredKeys()))
        {
            _owed = hardwareChanged || _owed == ScanUpdate.Scanned ? ScanUpdate.Scanned : ScanUpdate.TweaksRead;
            await ShowOwedAsync();
            return;
        }
        Facts = facts;
        ApplyProfile();
        CompareVisit();
        Raise(ScanUpdate.FindingsChanged);
    }

    /// <summary>No change runs any more: what came during it and no scan has shown since is shown now.</summary>
    public async Task CatchUpAsync()
    {
        if (_owed is null || changeBusy()) return;
        var scan = _scans;
        await InTurnAsync(scan, _ => ShowOwedAsync());
        // The visit waited for it.
        if (scan == _scans && IsComplete) await RecordVisitAsync();
    }

    private async Task ShowOwedAsync()
    {
        // A change that runs now rescans when it is done; states read in the middle of it would only be older.
        if (_owed is not { } update || changeBusy()) return;
        var profile = Profile;
        await RefreshTweaksAsync();
        // A scan or change that started meanwhile has newer states: its rebuild follows.
        if (!ReferenceEquals(Profile, profile) || IsScanning) return;
        _owed = null;
        CompareVisit();
        Raise(update);
    }

    /// <summary>
    /// True when the facts differ in one the tweak rows depend on: any fact that is not a finding's (the engine reads
    /// hardware and system facts directly), or a finding that a tweak fixes or a tweak or profile condition reads.
    /// </summary>
    private bool TweaksDependOn(Facts before, Facts after) =>
        TweaksDependOn(before, after, TweakStates.Concat(DeviceStates).Select(s => s.Tweak), catalog.Profiles);

    /// <inheritdoc cref="TweaksDependOn(Facts, Facts)"/>
    internal static bool TweaksDependOn(Facts before, Facts after, IEnumerable<TweakDefinition> tweakDefinitions, ProfileCatalog profileCatalog)
    {
        var changed = before.All.Keys.Union(after.All.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(k => !Equals(before.Get(k), after.Get(k))).ToList();
        if (changed.Count == 0) return false;
        if (changed.Any(k => !k.StartsWith("finding.", StringComparison.OrdinalIgnoreCase))) return true;
        var tweaks = tweakDefinitions.ToList();
        // "finding.F31.memoryIntegrity.problem": the result's id has a dot of its own (FactsBuilder adds .problem and .status).
        var findingIds = changed.Select(FindingId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (tweaks.Any(t => t.Fixes.Any(findingIds.Contains))) return true;
        var profiles = profileCatalog.Profiles;
        var read = tweaks.SelectMany(t => t.Conditions())
            .Concat(profiles.Select(p => p.SuggestWhen).OfType<Condition>())
            .Concat(profiles.SelectMany(p => p.Tweaks).SelectMany(pt => pt.Conditions()))
            .SelectMany(c => c.ReferencedFacts())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return changed.Any(read.Contains);

        static string FindingId(string fact)
        {
            const string prefix = "finding.";
            var dot = fact.LastIndexOf('.');
            return dot > prefix.Length ? fact[prefix.Length..dot] : fact[prefix.Length..];
        }
    }

    /// <summary>
    /// Re-reads every tweak's state (after the ignore lists or the background sample changed; a scan reads them in its
    /// own background trip, and after a change the window rescans). While a scan runs nothing is read: the scan reads them
    /// when it ends, with the ignore lists as they are then, and the plan is only rated again now.
    /// </summary>
    public async Task RefreshTweaksAsync()
    {
        if (Profile is null) return;
        if (IsScanning)
        {
            ApplyProfile();
            return;
        }
        var profile = Profile;
        var findings = Findings;
        var ignored = IgnoredKeys();
        // One trip to the background and back (each return to the UI thread waits for what it is drawing).
        var read = await Task.Run(() => source.ReadStates(profile, findings, ignored));
        // A scan that started or ended meanwhile reads (or read) newer states.
        if (!ReferenceEquals(Profile, profile) || IsScanning) return;
        ShowTweakStates(read);
    }

    private void ShowTweakStates(TweakRead read)
    {
        (Facts, TweakStates, DeviceStates, _activeChanges, _undone) = (read.Facts, read.Catalog, read.Device, read.ActiveChanges, read.TakenBack);
        ShowDrift(read.Drift);
        Raise(ScanUpdate.StatesRead);
        EnsureProfile();
        ApplyProfile();
        foreach (var d in Drift)
            Log.Warn("drift", $"{d.Tweak.Id} is no longer in place", new { d.AppliedOn, d.Current, d.WindowsUpdatedSince, d.WindowsSetBack });

        // Once per Windows update: say so when all changes survived it. A reset shows in the drift banner instead, and what the
        // re-apply task put back in its own notice. An older version than last time is no update (Windows was set back).
        var current = source.WindowsBuild;
        if (settings.LastSeenWindowsVersion is { } last && DriftItem.IsNewerVersion(last, current) && read.Backups > 0 && Drift.Count == 0 && Reapplied is null)
            UpdateNotice = new WindowsUpdateNotice(last, current, read.Backups);
        if (settings.LastSeenWindowsVersion != current)
        {
            settings.LastSeenWindowsVersion = current;
            saveSettings();
        }
    }

    /// <summary>
    /// Picks the active profile after a scan (<see cref="ChooseProfile"/>); on the first start the one that fits this PC
    /// best is saved, and a banner then mentions it once.
    /// </summary>
    private void EnsureProfile()
    {
        Suggested = catalog.Profiles.Suggest(Facts);
        var choice = ChooseProfile(catalog.Profiles, ProfileOverride, settings.Profile, Facts);
        Usage = choice.Profile;
        if (choice.Source != ProfileSource.Suggested) return;
        // Picked for good only from hardware that was read: a laptop whose data did not come in time looks like a desktop.
        if (Profile is { } pc && ScanPart.DecideProfile.Any(pc.ProbeFailed)) return;
        ProfileAutoSet = true;
        settings.Profile = Usage.Id;
        saveSettings();
        Log.Info("profile", "profile suggested", new { profile = Usage.Id });
    }

    /// <summary>
    /// The window's profile: --profile when this PC offers it (one it does not offer is passed over here, where the
    /// command line stops), else the command line's rule without it (<see cref="ProfileCatalog.Choose(string?, Facts)"/>):
    /// a laptop profile copied to a desktop, or one no longer offered, is Gaming for this session only.
    /// </summary>
    private static ProfileChoice ChooseProfile(ProfileCatalog profiles, string? forced, string? saved, Facts facts) =>
        profiles.Choose(forced, saved, facts) ?? profiles.Choose(saved, facts);

    /// <summary>
    /// Rates tweaks and findings through the active profile and rebuilds the recommendation plan: the scan's catalog tweak
    /// states and every result, with the results and recommendations the user ignores, through the function
    /// --apply-recommended uses too.
    /// </summary>
    private void ApplyProfile()
    {
        TakenBack = Core.History.TakenBack.Without(_undone, settings.RecommendedAgain);
        (Profiled, ProfiledFindings, IgnoredFindings, Plan) = Recommendations.ForProfile(Usage, TweakStates, Findings, Facts,
            settings.IgnoredFindings.ToHashSet(StringComparer.Ordinal), IgnoredTweakIds(), Left.Select(d => d.Tweak.Id).ToHashSet(StringComparer.Ordinal), TakenBack);
    }

    /// <summary>Another profile, from the picker (<paramref name="save"/>) or for this session only: everything is rated again, nothing is read.</summary>
    public void SetProfile(string id, bool save)
    {
        Usage = catalog.Profiles.Get(id);
        if (save)
        {
            ProfileAutoSet = false;
            settings.Profile = Usage.Id;
            saveSettings();
            Log.Info("profile", "profile changed", new { profile = Usage.Id });
        }
        ApplyProfile();
    }

    /// <summary>
    /// Ignores a result (a passed check cannot be ignored) or stops ignoring it. The facts change with the ignored results
    /// (what is recommended for them): the states are read again.
    /// </summary>
    public async Task SetResultIgnoredAsync(Finding finding, bool ignored)
    {
        var key = IgnoredResults.Key(finding);
        if (ignored)
        {
            if (!IgnoredResults.CanIgnore(finding)) return;
            if (!settings.IgnoredFindings.Contains(key, StringComparer.Ordinal)) settings.IgnoredFindings.Add(key);
            if (finding.Severity is { } step) settings.IgnoredSteps[key] = new IgnoredStep(step, Now);
            settings.ShownAgain.Remove(key);
        }
        else
        {
            settings.IgnoredFindings.RemoveAll(k => k == key);
            settings.IgnoredSteps.Remove(key);
        }
        saveSettings();
        await RefreshTweaksAsync();
    }

    /// <summary>The facts do not depend on ignored tweaks: the plan is rated again, nothing is read.</summary>
    public void SetTweakIgnored(string tweakId, bool ignored)
    {
        settings.IgnoredTweaks.RemoveAll(id => id == tweakId);
        if (ignored) settings.IgnoredTweaks.Add(tweakId);
        saveSettings();
        ApplyProfile();
    }

    /// <summary>What the user still has to decide about, apart from what they decided to leave.</summary>
    private void ShowDrift(IReadOnlyList<DriftItem> items) => (Drift, Left) = (items.Where(d => !d.LeftAsIs).ToList(), items.Where(d => d.LeftAsIs).ToList());

    /// <summary>Developer aid for screenshots: shows these changes as no longer in place, without touching anything.</summary>
    public void PreviewDrift(IReadOnlyList<DriftItem> items) => ShowDrift(items);
}
