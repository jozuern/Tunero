using System.Collections.Concurrent;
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
/// Runs every probe in isolation: a failing probe leaves its section null (-> findings say Unknown)
/// instead of breaking the scan. Read-only.
/// </summary>
public sealed class HardwareScanner(CatalogData catalog)
{
    /// <summary>
    /// Longest wait for one probe. A hung WMI service or driver call cannot be cancelled, but the scan no longer waits
    /// for it: the section stays empty (findings say Unknown) and the timeout is recorded in the probe errors.
    /// </summary>
    public static readonly TimeSpan ProbeTimeLimit = TimeSpan.FromSeconds(60);

    /// <summary>Probes that timed out and are still running, by name.</summary>
    private static readonly ConcurrentDictionary<string, Task> StillRunning = new();

    /// <summary>
    /// The background CPU sample of the last scan when the scan did not wait for it (it measures for a fixed 3
    /// seconds, and once more when it found a busy program). Complete it with <see cref="WithBackgroundSample"/>; only the background activity check (F11) needs it.
    /// </summary>
    public Task<IReadOnlyList<Tools.ProcessCpu>>? PendingBackgroundSample { get; private set; }

    /// <summary>The profile with the finished background CPU sample.</summary>
    public static HardwareProfile WithBackgroundSample(HardwareProfile profile, IReadOnlyList<Tools.ProcessCpu>? sample) =>
        profile.Extras is { } extras ? profile with { Extras = extras with { BackgroundCpu = sample } } : profile;

    /// <summary>
    /// The probes run about 20 parts at once, and most of them wait inside WMI, COM, the registry or a tool. The thread
    /// pool starts with one thread per processor and adds more only slowly, so on a PC with 2 to 4 threads the parts
    /// would wait for each other. Raised once to a minimum of 32 threads.
    /// </summary>
    private static void EnsureThreads()
    {
        ThreadPool.GetMinThreads(out var workers, out var io);
        if (workers < 32) ThreadPool.SetMinThreads(32, io);
    }

    /// <param name="previous">The last result, after a change made by this app: slow parts no change can affect are reused.</param>
    /// <param name="waitForBackgroundSample">
    /// False: return as soon as everything else is read and leave the 3 second CPU sample in <see cref="PendingBackgroundSample"/>.
    /// </param>
    /// <param name="stale">With <paramref name="previous"/>: what else is out of date and read again (<see cref="StaleParts"/>).</param>
    /// <param name="sampleAfter">Other work of the app the CPU sample must not overlap (tools it started meanwhile).</param>
    public async Task<HardwareProfile> ScanAsync(IProgress<string>? progress = null, CancellationToken ct = default, HardwareProfile? previous = null,
        bool waitForBackgroundSample = true, Task? sampleAfter = null, StaleParts stale = StaleParts.None)
    {
        EnsureThreads();
        var errors = new ConcurrentDictionary<string, string>();
        var sw = Stopwatch.StartNew();

        async Task<T?> Run<T>(string name, Func<T> probe, TimeSpan? limit = null) where T : class
        {
            var timeLimit = limit ?? ProbeTimeLimit;
            // A probe that timed out cannot be cancelled and still holds its thread: "Scan again" does not start a second
            // one beside it (every rescan would add a thread while WMI stays stuck).
            if (StillRunning.TryGetValue(name, out var earlier))
            {
                if (!earlier.IsCompleted)
                {
                    errors[name] = "the previous read has not answered yet";
                    return null;
                }
                StillRunning.TryRemove(name, out _);
            }
            var work = Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(name);
                var t = Stopwatch.StartNew();
                try
                {
                    var result = probe();
                    Log.Debug("scan", $"{name} ok", new { ms = t.ElapsedMilliseconds });
                    return result;
                }
                catch (Exception ex)
                {
                    errors[name] = ex.Message;
                    Log.Error("scan", $"{name} failed", ex);
                    return null;
                }
            }, ct);
            try
            {
                // Not back on the caller's thread: the app starts the scan on the UI thread, which is busy building the
                // window meanwhile, and the extras wait for some of these results.
                return await work.WaitAsync(timeLimit, ct).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                StillRunning[name] = work;
                errors[name] = $"no answer within {timeLimit.TotalSeconds:0} s";
                Log.Error("scan", $"{name} timed out");
                return null;
            }
        }

        // The scheduled tasks and the NVIDIA settings: loaded again by a full scan and when another program may have changed
        // them, kept by the quick rescan after a change of this app (the settings alone are half its time)
        var fresh = previous is null || stale.HasFlag(StaleParts.Outside);
        if (fresh) SystemTaskScheduler.ForgetList();
        if (fresh) Actions.SystemNvidiaSettings.ForgetReads();
        else Actions.SystemNvidiaSettings.KeepReads();

        var os = BuildInfo.Read();
        var elevation = Run("Elevation", ElevationInfo.Read);
        var managed = Run("Managed", ManagedDeviceInfo.Read);
        var cpu = Run("CPU", CpuProbe.Read);
        var gpus = Run<IReadOnlyList<GpuInfo>>("GPU", () => GpuProbe.Read(catalog));
        var memory = Run("Memory", MemoryProbe.Read);
        var displays = Run<IReadOnlyList<DisplayInfo>>("Displays", () => DisplayProbe.Read(catalog));
        var firmware = Run("Firmware", () => FirmwareProbe.Read(previous?.Firmware));
        var power = Run("Power", PowerProbe.Read);
        var storage = Run("Storage", () => StorageProbe.Read(catalog));
        var network = Run<IReadOnlyList<NetworkAdapterInfo>>("Network", NetworkProbe.Read);
        // Games, launchers and anti-cheat: no change of this app installs or removes them (like the installed programs of
        // the extras, reused after a change; "Scan again" and an uninstall read them).
        var programsStale = stale.HasFlag(StaleParts.Programs);
        var software = !programsStale && previous?.Software is { } reusedSoftware ? Task.FromResult<SoftwareInfo?>(reusedSoftware) : Run("Software", () =>
        {
            var user = elevation.GetAwaiter().GetResult();
            return SoftwareProbe.Read(catalog, user?.SessionUserSid ?? user?.ProcessUserSid);
        });
        var system = Run("System", SystemProbe.Read);
        // Set by the firmware at the start: the same list for as long as Windows runs.
        var acpiTables = previous is null ? Run("ACPI tables", () => IommuProbe.AcpiTables()!) : Task.FromResult<IReadOnlyList<string>?>(null);
        // Null (no battery or no usable driver data) is a valid result, not a probe error.
        var battery = Run<BatteryHealth>("Battery", () => BatteryProbe.Read()!);
        // The extras start with the probes (the startup programs and installed programs alone take a second); their few
        // parts that need a probe's result wait for it. Two time limits: a probe it waits for may use up one of them.
        var extrasTask = Run("Extras", () => ExtrasProbe.Read(catalog, cpu, gpus, firmware, displays, elevation, software, previous?.Extras, stale), 2 * ProbeTimeLimit);

        await Task.WhenAll(elevation, managed, cpu, gpus, memory, displays, firmware, power, storage, network, software, system, battery, acpiTables, extrasTask).ConfigureAwait(false);

        var gpuList = gpus.Result;
        var extras = extrasTask.Result;
        // The background CPU sample measures other programs for a fixed 3 seconds. It starts once the scan's own work is
        // done (the probes, and the virus scanner checking the files they open, would count as background activity);
        // a rescan after a change keeps the last sample.
        var sample = previous is null ? SampleAfterAsync(sampleAfter) : null;
        PendingBackgroundSample = waitForBackgroundSample ? null : sample;
        var displayList = displays.Result?.Select(d => d with { AdapterName = MatchAdapter(d.AdapterDevicePath, gpuList) }).ToList();

        var profile = new HardwareProfile
        {
            Os = os,
            Elevation = elevation.Result,
            Managed = managed.Result,
            Cpu = cpu.Result,
            Gpus = gpuList,
            Memory = memory.Result,
            Displays = displayList,
            Firmware = firmware.Result is { } fw
                ? fw with { Iommu = previous?.Firmware?.Iommu ?? IommuProbe.Judge(fw.DmaProtectionAvailable, acpiTables.Result, cpu.Result, system.Result) }
                : null,
            Power = power.Result,
            Storage = storage.Result,
            Network = network.Result,
            Software = software.Result,
            System = system.Result,
            Battery = battery.Result,
            Extras = extras,
            ProbeErrors = new Dictionary<string, string>(errors),
        };
        Log.Info("scan", "scan finished", new { ms = sw.ElapsedMilliseconds, errors = errors.Count });
        if (waitForBackgroundSample && sample is not null) profile = WithBackgroundSample(profile, await SampleOrNullAsync(sample).ConfigureAwait(false));
        return profile;
    }

    private static async Task<IReadOnlyList<Tools.ProcessCpu>> SampleAfterAsync(Task? before)
    {
        if (before is not null)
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
