using Optimizer.Core.Catalog;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Findings;

/// <summary>Runs all read-only checks. A failing check yields an Unknown result instead of breaking the scan.</summary>
/// <param name="bcd">Reads the BCD elements of {current} (bcdedit needs admin rights); null or a null result = unknown.</param>
/// <param name="today">Today's date for the age checks (BIOS, graphics driver, updates); null: the PC's clock. Tests fix it.</param>
/// <param name="leftovers">What the check for leftovers of other tools reads besides the registry and the boot options; null = unknown.</param>
public sealed class FindingEngine(CatalogData catalog, Actions.IRegistryRoots? registry = null, Func<IReadOnlyDictionary<string, string>?>? bcd = null,
    Func<DateTime>? today = null, LeftoverReads? leftovers = null)
{
    /// <summary>All checks; <paramref name="registry"/> gives access to the session user's hive (F4).</summary>
    /// <param name="today">Today's date for the BIOS and graphics driver age; null: the PC's clock.</param>
    public static IReadOnlyList<IFindingCheck> CreateChecks(Actions.IRegistryRoots? registry, Func<IReadOnlyDictionary<string, string>?>? bcd = null,
        Func<DateTime>? today = null, LeftoverReads? leftovers = null) =>
    [
        new RefreshRateCheck(),
        new EdidRefreshCheck(),
        new VrrCheck(),
        new NvidiaGlobalCheck(),
        new DlssModelCheck(),
        new PowerModeCheck(),
        new MemoryIntegrityCheck(),
        new OverlaysCheck(),
        new AmdChipsetCheck(),
        new SecureBootCertsCheck(),
        new EthernetSpeedCheck(),
        new WifiBandCheck(),
        new NvmeLinkCheck(),
        new UsbSpeedCheck(),
        new LaptopPanelCheck(),
        new ApoCheck(),
        new AmdFtpmCheck(),
        new RyzenMemoryCheck(),
        new BiosAgeCheck(today),
        new IgpuUnusedCheck(),
        new SystemOnHddCheck(),
        new AmdAdrenalinCheck(),
        new StartupCountCheck(),
        new ThrottleCheck(),
        new DiskHealthCheck(),
        new SsdFirmwareCheck(),
        new BackgroundCpuCheck(),
        new GpuPreferenceCheck(registry),
        new LeftoverCheck(registry, bcd, leftovers),
        new ProtectionCheck(),
        new UpdatesCheck(today),
        new DefenderExclusionsCheck(),
        new RescueCheck(),
        new UnusualAutostartCheck(),
        new RemoteToolsCheck(),
        new MonitorOnIgpuCheck(),
        new BasicDisplayAdapterCheck(),
        new TurboDisabledCheck(),
        new X3dCheck(registry),
        new PowerSaverCheck(),
        new EnergySaverCheck(),
        new LowRamCheck(),
        new GamesOnHddCheck(),
        new GpuDriverAgeCheck(today),
        new KnownFaultCheck(),
        new LowDiskSpaceCheck(),
        new TrimCheck(),
        new XmpCheck(),
        new DualChannelCheck(),
        new MixedMemoryCheck(),
        new UsableMemoryCheck(),
        new VirtualizationCheck(),
        new UnexpectedRestartCheck(),
        new HardwareErrorCheck(),
        new GraphicsResetCheck(),
        new StorageErrorCheck(),
        new DriverPolicyCheck(),
        new ProblemDeviceCheck(),
        new RestartPendingCheck(registry),
        new RebarCheck(),
        new PcieLinkCheck(),
        new VideoMemoryCheck(),
        new MicrocodeCheck(),
        new OnBatteryCheck(),
        new BatteryWearCheck(),
        new GameAccessCheck(),
    ];

    public IReadOnlyList<Finding> Evaluate(HardwareProfile profile) => Evaluate(profile, CreateChecks(registry, bcd, today, leftovers), catalog);

    /// <summary>
    /// Runs <paramref name="checks"/>. A check that throws contributes exactly one Unknown of its own kind, never the
    /// results it yielded before the exception.
    /// </summary>
    public static IReadOnlyList<Finding> Evaluate(HardwareProfile profile, IEnumerable<IFindingCheck> checks, CatalogData catalog)
    {
        var results = new List<Finding>();
        var common = Docs.CommonParams.For(profile, catalog);
        var virtualMachine = profile.System?.IsVirtualMachine == true;
        foreach (var check in checks)
        {
            if (virtualMachine && check is IPhysicalHardwareCheck) continue;
            try
            {
                results.AddRange(CheckNeeds.Judge(check.DocIds.FirstOrDefault() ?? "", check.Evaluate(profile, catalog).ToList(), profile));
            }
            catch (Exception ex)
            {
                Log.Error("findings", $"{check.GetType().Name} failed", ex);
                results.Add(new Finding { Id = check.DocIds.FirstOrDefault() ?? check.GetType().Name, Kind = check.Kind, Status = FindingStatus.Unknown });
            }
        }
        // The values every page can use (the board, whether the drive is encrypted) come from here, not from each check.
        return Sort(results.Select(f => f with { Params = Docs.CommonParams.Under(common, f.Params) }));
    }

    /// <summary>
    /// Problems first (critical first, then by ⚡), then Info, Unknown, Unsupported, OK. A check that could not be read found
    /// nothing: above the notes it looked like the worst result of the PC.
    /// </summary>
    public static IReadOnlyList<Finding> Sort(IEnumerable<Finding> findings) =>
        findings
            .OrderBy(f => f.Status switch
            {
                FindingStatus.Problem => 0,
                FindingStatus.Info => 1,
                FindingStatus.Unknown => 2,
                FindingStatus.Unsupported => 3,
                _ => 4,
            })
            .ThenByDescending(f => f.Critical)
            .ThenByDescending(f => f.Impact ?? -1)
            .ThenBy(f => f.Id, StringComparer.Ordinal)
            .ToList();
}

/// <summary>What one problem takes off the score.</summary>
public sealed record ScorePart(Finding Finding, int Points);

/// <summary>
/// Gaming Readiness score: computed only from findings, weighted by ⚡. Tweaks never add points, and game access, protection,
/// security prerequisites and stability (findings whose only effect is one of the two) never count: a power cut three weeks
/// ago says nothing about how ready the PC is for games. Outside the gaming profiles a finding's effect is the profile's
/// goal (<see cref="Profiles.ProfileView.Findings"/>), so there every problem the profile lists counts.
/// </summary>
public static class ReadinessScore
{
    public static int Weight(int impact) => impact switch { >= 5 => 20, 4 => 12, 3 => 7, 2 => 3, 1 => 1, _ => 0 };

    public static int Compute(IEnumerable<Finding> findings) => Math.Clamp(100 - Parts(findings).Sum(p => p.Points), 0, 100);

    /// <summary>
    /// The calculation behind the number, the largest deduction first: 100 minus these points, never below 0. The window and
    /// a report show it from here, so what they list always adds up to the score.
    /// </summary>
    public static IReadOnlyList<ScorePart> Parts(IEnumerable<Finding> findings) =>
        findings.Where(Counts).Select(f => new ScorePart(f, f.Critical ? 20 : Weight(f.Impact ?? 0))).Where(p => p.Points > 0)
            .OrderByDescending(p => p.Points).ToList();

    private static bool Counts(Finding f) =>
        f.Kind is not (FindingKind.GameAccess or FindingKind.Protection) && f.Status == FindingStatus.Problem
        && !(f.Effects.Count > 0 && f.Effects.All(e => e is Effect.Prerequisite or Effect.Stability));
}
