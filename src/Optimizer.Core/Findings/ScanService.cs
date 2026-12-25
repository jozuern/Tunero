using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Findings;

/// <param name="PendingSample">The 3 second background CPU sample when the scan did not wait for it; complete the result with <see cref="ScanService.WithSample"/>.</param>
public sealed record ScanResult(HardwareProfile Profile, IReadOnlyList<Finding> Findings, Task<IReadOnlyList<ProcessCpu>>? PendingSample)
{
    /// <summary>
    /// The parts that had not answered yet when the scan did not wait for them; null: every part had. Each profile it brings
    /// is evaluated with <see cref="ScanService.WithSample"/>.
    /// </summary>
    public Task<LateHardware>? Late { get; init; }
}

/// <summary>
/// One scan, in the order the app needs it and the same for the window and the --report switch: the tweak reads that
/// start tools (PowerShell, DISM, bcdedit) begin beside the hardware probes, the background CPU sample starts after those
/// tools ended (they would count as background activity), the NVIDIA reads of the detection follow the scan's own NVIDIA
/// read in the same driver session (<see cref="SystemNvidiaSettings.ReadShared"/>), and the checks are evaluated on the result.
/// </summary>
/// <param name="engine">Reads ahead for the tweak detection that follows, and knows the changes already made; null when no detection follows (the report).</param>
/// <param name="today">Today's date for the age checks (<see cref="FindingEngine"/>); null: the PC's clock.</param>
/// <param name="leftovers">For the check F21; null: through <paramref name="engine"/>, and unknown without one.</param>
/// <param name="ownChanges">Tunero's own changes, which the stability checks compare faults with; null: no comparison.</param>
/// <param name="addedGames">The games the user added by hand: they join the launchers' games in every scan, also a quick one; null: none.</param>
public sealed class ScanService(CatalogData catalog, IRegistryRoots? registry, Func<IReadOnlyDictionary<string, string>?>? bcd, TweakEngine? engine = null,
    IEnumerable<TweakDefinition>? tweaks = null, Func<DateTime>? today = null, Checks.LeftoverReads? leftovers = null,
    Func<IReadOnlyList<Stability.OwnChange>>? ownChanges = null, Func<IReadOnlyList<InstalledGame>>? addedGames = null)
{
    /// <param name="previous">The last result, after a change made by this app: slow parts no change can affect are reused.</param>
    /// <param name="lastSample">The last finished background CPU sample, reused by a quick rescan after a change.</param>
    /// <param name="stale">With <paramref name="previous"/>: what else is read again, because a change made it out of date.</param>
    /// <param name="waitForAll">
    /// False: return without the CPU sample and without a part that hangs, and leave them in <see cref="ScanResult.PendingSample"/>
    /// and <see cref="ScanResult.Late"/>.
    /// </param>
    /// <param name="first">The first result of the window, also without the parts only two notes need (<see cref="HardwareScanner.ScanAsync"/>).</param>
    public async Task<ScanResult> RunAsync(IProgress<string>? progress = null, HardwareProfile? previous = null, IReadOnlyList<ProcessCpu>? lastSample = null,
        bool waitForAll = true, CancellationToken ct = default, StaleParts stale = StaleParts.None, bool first = false)
    {
        var visible = tweaks?.ToList() ?? [];
        var toolReads = engine?.PrefetchReads(visible, EarlyRead.WithScan);
        Observe(toolReads, "early tool reads");
        var changes = Task.Run(OwnChanges, ct);
        var scanner = new HardwareScanner(catalog);
        var scanned = await scanner.ScanAsync(progress, ct, previous, waitForAll, toolReads, stale, first).ConfigureAwait(false);
        Observe(engine?.PrefetchReads(visible, EarlyRead.AfterScan), "early NVIDIA reads");
        var own = await changes.ConfigureAwait(false);
        var games = addedGames?.Invoke();
        scanned = Complete(scanned);
        var step = System.Diagnostics.Stopwatch.StartNew();
        var findings = Evaluate(scanned);
        Log.Debug("scan", "findings evaluated", new { ms = step.ElapsedMilliseconds });
        return new ScanResult(scanned, findings, scanner.PendingBackgroundSample) { Late = LateHardware.With(scanner.Late, Complete) };

        // What the scan does not read itself, on its result and on those with the late parts
        HardwareProfile Complete(HardwareProfile p)
        {
            // A quick rescan after a change reuses the last finished sample.
            if (p.Extras is { BackgroundCpu: null } && scanner.PendingBackgroundSample is null && lastSample is { } last) p = HardwareScanner.WithBackgroundSample(p, last);
            if (ownChanges is not null && p.Extras is { } extras) p = p with { Extras = extras with { OwnChanges = own } };
            return games is not null && p.Software is { } software ? p with { Software = AddedGames.Merge(software, games) } : p;
        }
    }

    /// <summary>Read again by every scan, a quick one too: it follows a change. Without them a check only says less.</summary>
    private IReadOnlyList<Stability.OwnChange>? OwnChanges()
    {
        try
        {
            return ownChanges?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("scan", $"own changes not read: {ex.Message}");
            return null;
        }
    }

    /// <summary>The results of the checks. A fix that is part of a change already made has that one's id (<see cref="Checks.RuntimeFixes.WithEarlierId"/>).</summary>
    public IReadOnlyList<Finding> Evaluate(HardwareProfile profile)
    {
        var results = new FindingEngine(catalog, registry, bcd, today, leftovers ?? (engine is null ? null : Checks.LeftoverReads.From(engine))).Evaluate(profile);
        return engine is null ? results
            : [.. results.Select(f => f.Fix is { } fix ? f with { Fix = Checks.RuntimeFixes.WithEarlierId(fix, profile.Displays, engine.Store.Exists, engine.Resolve) } : f)];
    }

    /// <summary>The result with the background CPU sample that finished after it, and the checks evaluated again.</summary>
    public (HardwareProfile Profile, IReadOnlyList<Finding> Findings) WithSample(HardwareProfile scanned, IReadOnlyList<ProcessCpu>? sample)
    {
        var completed = HardwareScanner.WithBackgroundSample(scanned, sample);
        return (completed, Evaluate(completed));
    }

    /// <summary>A read ahead that fails only costs time later: it is logged, never lost as an unobserved task exception.</summary>
    private static void Observe(Task? task, string what) =>
        task?.ContinueWith(t => Log.Warn("scan", $"{what} failed: {t.Exception?.GetBaseException().Message}"), TaskContinuationOptions.OnlyOnFaulted);
}
