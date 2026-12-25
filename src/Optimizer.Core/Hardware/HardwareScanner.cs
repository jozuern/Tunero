using System.Diagnostics;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware;

/// <summary>What a change made out of date in the last scan's result: the quick rescan reads it again.</summary>
[Flags]
public enum StaleParts
{
    None = 0,

    /// <summary>What every quick rescan reads anyway: free space, startup programs, services, drivers' settings, displays.</summary>
    Current = 1,

    /// <summary>A program came or went: the installed programs, games and anti-cheats, which a quick rescan otherwise keeps.</summary>
    Programs = 2,

    /// <summary>
    /// Another program may have changed something while the user worked in it: the settings this app keeps in memory between
    /// quick rescans because only it writes them (the NVIDIA driver's, the list of scheduled tasks), and what is set in
    /// Windows' own pages (exclusions of Microsoft Defender, paused updates, copies of the drive).
    /// </summary>
    Outside = 4,
}

/// <summary>
/// The hardware as it is once more parts have answered than an earlier result had, and what still follows; null: every part
/// has answered.
/// </summary>
/// <param name="Came">The parts (<see cref="ScanPart"/>) that answered, or whose time was up, since the result before.</param>
public sealed record LateHardware(HardwareProfile Profile, IReadOnlySet<string> Came, Task<LateHardware>? Next)
{
    /// <summary>The same parts with <paramref name="change"/> made to this profile and to every one that follows.</summary>
    public static Task<LateHardware>? With(Task<LateHardware>? late, Func<HardwareProfile, HardwareProfile> change)
    {
        return late is null ? null : ChangedAsync();

        async Task<LateHardware> ChangedAsync()
        {
            var next = await late.ConfigureAwait(false);
            return next with { Profile = change(next.Profile), Next = With(next.Next, change) };
        }
    }
}

/// <summary>
/// Runs every probe in isolation: a failing probe leaves its section null (-> findings say Unknown)
/// instead of breaking the scan. Read-only.
/// </summary>
public sealed class HardwareScanner(CatalogData catalog)
{
    /// <summary>
    /// Longest time for one probe. A hung WMI service or driver call cannot be cancelled: after it the section counts as
    /// not read (findings say Unknown), and the timeout is recorded in the probe errors.
    /// </summary>
    public static readonly TimeSpan ProbeTimeLimit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long the window's scan waits without a single part coming in before it shows the others (<see cref="Late"/>).
    /// Longer than any read that works takes on a slow PC, so the result comes in two steps only when one really hangs.
    /// </summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>The longest the CPU sample waits for a part that hangs: one that waits for an answer uses no processor time.</summary>
    private static readonly TimeSpan SampleWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The background CPU sample of the last scan when the scan did not wait for it (it measures for a fixed 3
    /// seconds, and once more when it found a busy program). Complete it with <see cref="WithBackgroundSample"/>; only the background activity check (F11) needs it.
    /// </summary>
    public Task<IReadOnlyList<Tools.ProcessCpu>>? PendingBackgroundSample { get; private set; }

    /// <summary>The parts of the last scan that had not answered when it returned; null: every part had.</summary>
    public Task<LateHardware>? Late { get; private set; }

    /// <summary>The profile with the finished background CPU sample.</summary>
    public static HardwareProfile WithBackgroundSample(HardwareProfile profile, IReadOnlyList<Tools.ProcessCpu>? sample) =>
        profile.Extras is { } extras ? profile with { Extras = extras with { BackgroundCpu = sample } } : profile;

    /// <summary>
    /// The probes run about 45 parts at once, and most of them wait inside WMI, COM, the registry or a tool. The thread
    /// pool starts with one thread per processor and adds more only slowly, so on a PC with 2 to 4 threads the parts
    /// would wait for each other. Raised once to a minimum of 32 threads.
    /// </summary>
    private static void EnsureThreads()
    {
        ThreadPool.GetMinThreads(out var workers, out var io);
        if (workers < 32) ThreadPool.SetMinThreads(32, io);
    }

    /// <param name="previous">The last result, after a change made by this app: slow parts no change can affect are reused.</param>
    /// <param name="waitForAll">
    /// False, for the window: return without the 3 second CPU sample (<see cref="PendingBackgroundSample"/>) and without a
    /// part that hangs (<see cref="Late"/>). True, for a report and the command line: wait for each part until its time is up.
    /// </param>
    /// <param name="stale">With <paramref name="previous"/>: what else is out of date and read again (<see cref="StaleParts"/>).</param>
    /// <param name="sampleAfter">Other work of the app the CPU sample must not overlap (tools it started meanwhile).</param>
    /// <param name="first">The first result of the window: also without the parts only two notes need (<see cref="ScanPart.OnlyNotes"/>).</param>
    public async Task<HardwareProfile> ScanAsync(IProgress<string>? progress = null, CancellationToken ct = default, HardwareProfile? previous = null,
        bool waitForAll = true, Task? sampleAfter = null, StaleParts stale = StaleParts.None, bool first = false)
    {
        EnsureThreads();
        var sw = Stopwatch.StartNew();
        var parts = new ScanParts(PartHistory.Shared, progress);
        PartRead<T> Run<T>(string name, Func<T?> probe, params PartRead[] after) where T : class => parts.Read(name, ProbeTimeLimit, probe, after: after);
        // A part the last scan could not read is read again, whatever else is kept.
        bool Keeps(string part) => previous is not null && !previous.ProbeFailed(part);

        // The scheduled tasks and the NVIDIA settings: loaded again by a full scan and when another program may have changed
        // them, kept by the quick rescan after a change of this app (the settings alone are half its time)
        var fresh = previous is null || stale.HasFlag(StaleParts.Outside);
        if (fresh) SystemTaskScheduler.ForgetList();
        if (fresh) Actions.SystemNvidiaSettings.ForgetReads();
        else Actions.SystemNvidiaSettings.KeepReads();

        var os = BuildInfo.Read();
        var elevation = Run(ScanPart.Elevation, ElevationInfo.Read);
        var managed = Run(ScanPart.Managed, ManagedDeviceInfo.Read);
        var cpu = Run(ScanPart.Cpu, CpuProbe.Read);
        var gpus = Run<IReadOnlyList<GpuInfo>>(ScanPart.Gpu, () => GpuProbe.Read(catalog));
        var memory = Run(ScanPart.Memory, MemoryProbe.Read);
        var displays = Run<IReadOnlyList<DisplayInfo>>(ScanPart.Displays, () => DisplayProbe.Read(catalog));
        var firmware = Run(ScanPart.Firmware, () => FirmwareProbe.Read(previous?.Firmware));
        var power = Run(ScanPart.Power, PowerProbe.Read);
        var storage = Run(ScanPart.Storage, () => StorageProbe.Read(catalog));
        var network = Run<IReadOnlyList<NetworkAdapterInfo>>(ScanPart.Network, NetworkProbe.Read);
        // Games, launchers and anti-cheat: no change of this app installs or removes them (like the installed programs of
        // the extras, reused after a change; "Scan again" and an uninstall read them).
        var software = !stale.HasFlag(StaleParts.Programs) && previous?.Software is { } reusedSoftware ? PartRead<SoftwareInfo>.Kept(ScanPart.Software, reusedSoftware)
            : Run(ScanPart.Software, () => SoftwareProbe.Read(catalog, elevation.Value?.SessionUserSid ?? elevation.Value?.ProcessUserSid), elevation);
        var system = Run(ScanPart.System, SystemProbe.Read);
        // Set by the firmware at the start: the same list for as long as Windows runs.
        var keepsAcpi = Keeps(ScanPart.AcpiTables);
        var acpiTables = keepsAcpi ? PartRead<IReadOnlyList<string>>.Kept(ScanPart.AcpiTables, null) : Run(ScanPart.AcpiTables, () => IommuProbe.AcpiTables());
        // Null (no battery or no usable driver data) is a valid result, not a probe error.
        var battery = Run(ScanPart.Battery, BatteryProbe.Read);
        // The extras start with the probes (the startup programs and installed programs alone take a second); their few
        // parts that need a probe's result wait for it.
        var extras = ExtrasProbe.Start(parts, catalog, cpu, gpus, firmware, displays, elevation, software, previous, stale, startupLater: first);

        if (waitForAll) await parts.AllAsync().WaitAsync(ct).ConfigureAwait(false);
        else await parts.ReadyAsync(Patience, withLater: !first).WaitAsync(ct).ConfigureAwait(false);

        // The background CPU sample measures other programs for a fixed 3 seconds. It starts once the scan's own work is
        // done (the probes, and the virus scanner checking the files they open, would count as background activity);
        // a rescan after a change keeps the last sample.
        var sample = previous is null ? SampleAfterAsync(Task.WhenAll(Task.WhenAny(parts.AllAsync(), Task.Delay(SampleWait, ct)), sampleAfter ?? Task.CompletedTask)) : null;
        PendingBackgroundSample = waitForAll ? null : sample;
        var (profile, state) = Profile(first);
        Late = !waitForAll && state.Open.Count > 0 ? LateAsync(state) : null;
        Log.Info("scan", "scan finished", new { ms = sw.ElapsedMilliseconds, errors = state.Errors.Count });
        if (waitForAll && sample is not null) profile = WithBackgroundSample(profile, await SampleOrNullAsync(sample).ConfigureAwait(false));
        return profile;

        async Task<LateHardware> LateAsync(ScanParts.State shown)
        {
            await parts.NextAsync(shown, Patience).ConfigureAwait(false);
            var (complete, now) = Profile(isFirst: false);
            // Also one whose time was up: its checks say something else now.
            var came = shown.Open.Where(p => !now.Open.Contains(p) || shown.StillReading.Contains(p) != now.StillReading.Contains(p)).ToHashSet(StringComparer.Ordinal);
            Log.Info("scan", "late parts", new { ms = sw.ElapsedMilliseconds, came = string.Join(", ", came) });
            return new LateHardware(complete, came, now.Open.Count > 0 ? LateAsync(now) : null);
        }

        (HardwareProfile Profile, ScanParts.State State) Profile(bool isFirst)
        {
            var state = parts.Now(isFirst);
            var gpuList = gpus.Value;
            return (new HardwareProfile
            {
                Os = os,
                Elevation = elevation.Value,
                Managed = managed.Value,
                Cpu = cpu.Value,
                Gpus = gpuList,
                Memory = memory.Value,
                Displays = displays.Value?.Select(d => d with { AdapterName = MatchAdapter(d.AdapterDevicePath, gpuList) }).ToList(),
                Firmware = firmware.Value is { } fw
                    ? fw with { Iommu = keepsAcpi && previous?.Firmware is { } before ? before.Iommu : IommuProbe.Judge(fw.DmaProtectionAvailable, acpiTables.Value, cpu.Value, system.Value) }
                    : null,
                Power = power.Value,
                Storage = storage.Value,
                Network = network.Value,
                Software = software.Value,
                System = system.Value,
                Battery = battery.Value,
                Extras = extras(),
                ProbeErrors = state.Errors,
                StillReading = state.StillReading,
                Following = state.Following,
            }, state);
        }
    }

    private static async Task<IReadOnlyList<Tools.ProcessCpu>> SampleAfterAsync(Task before)
    {
        try
        {
            await before.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Only the start of the sample waits for it.
            Log.Debug("scan", $"work before the CPU sample failed: {ex.Message}");
        }
        return await Task.Run(() => Tools.BackgroundLoad.SampleAsync(() => Tools.ProcessSampler.SampleAsync(ExtrasProbe.SampleWindow), Environment.ProcessorCount)).ConfigureAwait(false);
    }

    /// <summary>A failed sample leaves the background activity check without data, like a failed part of the extras.</summary>
    private static async Task<IReadOnlyList<Tools.ProcessCpu>?> SampleOrNullAsync(Task<IReadOnlyList<Tools.ProcessCpu>> sample)
    {
        try
        {
            return await sample.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warn("scan", $"extras/processes: {ex.Message}");
            return null;
        }
    }

    /// <summary>"\\?\PCI#VEN_10DE&amp;DEV_1F02&amp;...#4&amp;1f822d9d&amp;0&amp;0008#{guid}" ↔ GPU PNPDeviceID.</summary>
    private static string? MatchAdapter(string adapterPath, IReadOnlyList<GpuInfo>? gpus)
    {
        var instance = DisplayProbe.MonitorPathToInstanceId(adapterPath);
        if (instance is null || gpus is null) return null;
        return gpus.FirstOrDefault(g => string.Equals(g.PnpDeviceId, instance, StringComparison.OrdinalIgnoreCase))?.Name;
    }
}
