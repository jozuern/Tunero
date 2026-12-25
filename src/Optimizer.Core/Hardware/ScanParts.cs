using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Hardware;

/// <summary>
/// The parts a scan reads, each on its own, by the name <see cref="HardwareProfile.ProbeErrors"/>, the Hardware page and the
/// log use.
/// </summary>
public static class ScanPart
{
    public const string Elevation = "Elevation", Managed = "Managed", Cpu = "CPU", Gpu = "GPU", Memory = "Memory", Displays = "Displays", Firmware = "Firmware",
        Power = "Power", Storage = "Storage", Network = "Network", Software = "Software", System = "System", AcpiTables = "ACPI tables", Battery = "Battery";

    public const string Nics = "network adapters", Agesa = "AGESA", Tpm = "TPM", Trim = "TRIM", SecureBoot = "Secure Boot certificates", PowerMode = "power mode",
        Wifi = "Wi-Fi", NvmeLinks = "NVMe links", Overlays = "overlays", Services = "services", Nvidia = "NVIDIA settings", NvidiaDisplays = "NVIDIA displays",
        NvidiaDlss = "NVIDIA DLSS", Programs = "installed programs", Startup = "startup programs", Edge = "Edge profiles", DiskHealth = "drive health",
        Virtualization = "virtualization", EventLogs = "event logs", Devices = "devices", Usb = "USB devices", PowerHistory = "power history",
        Throttle = "throttle checks", Msi = "interrupts";

    public const string SecurityCenter = "security center", Defender = "defender", Updates = "updates", Recovery = "recovery", DriveCopies = "drive copies",
        RemoteTools = "remote tools", UnusualAutostart = "unusual autostart";

    private static readonly Dictionary<string, string> ByName =
        typeof(ScanPart).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!, StringComparer.OrdinalIgnoreCase);

    /// <summary>The names above: what a report may say of a part that failed.</summary>
    public static IReadOnlyList<string> All { get; } = [.. ByName.Values];

    /// <summary>The part by the name it has here ("EventLogs") or in the log ("event logs"). An unknown one is an error: a hang nobody simulated looks like a passed test.</summary>
    internal static string Named(string name) =>
        ByName.TryGetValue(name, out var part) ? part : All.Contains(name) ? name : throw new ArgumentException($"No part of the scan is called {name}. There are: {string.Join(", ", ByName.Keys)}");

    /// <summary>Developer aid (--scan-hangs): this part hangs in every scan of this process, as with a stuck drive.</summary>
    public static string? NeverAnswers
    {
        get => _neverAnswers;
        set => _neverAnswers = value is null ? null : Named(value);
    }

    private static string? _neverAnswers;

    /// <summary>
    /// They wait for the list of scheduled tasks, which Windows takes longer to give than for everything else together. Two
    /// notes hang on them (F16 and P.autostart) and no change does, so the first scan shows its result before they are in.
    /// </summary>
    public static readonly IReadOnlySet<string> OnlyNotes = new HashSet<string>(StringComparer.Ordinal) { Startup, UnusualAutostart };

    /// <summary>
    /// What the first scan of a new user picks the profile from: a laptop, its graphics card, its memory, whether it has games
    /// and whether Windows is on a hard disk. A choice made without one of them is not saved.
    /// </summary>
    public static readonly IReadOnlySet<string> DecideProfile = new HashSet<string>(StringComparer.Ordinal) { System, Gpu, Memory, Software, Storage };

    /// <summary>What a part is about, in the few words the window has for it (Strings, "Part_" and the name of the group).</summary>
    public static ScanGroup GroupOf(string part) => part switch
    {
        Cpu or Memory => ScanGroup.Processor,
        Gpu or Nvidia or NvidiaDlss or Msi or Throttle => ScanGroup.Graphics,
        Displays or NvidiaDisplays => ScanGroup.Displays,
        Firmware or AcpiTables or Agesa or Tpm or SecureBoot => ScanGroup.Firmware,
        Storage or NvmeLinks or DiskHealth or Trim => ScanGroup.Drives,
        Network or Nics or Wifi => ScanGroup.Network,
        Power or PowerMode or Battery or PowerHistory => ScanGroup.Power,
        Software or Programs or Overlays or Services or Edge => ScanGroup.Programs,
        Startup or UnusualAutostart => ScanGroup.Startup,
        SecurityCenter or Defender or Updates or Recovery or DriveCopies or RemoteTools => ScanGroup.Protection,
        _ => ScanGroup.Windows,
    };
}

/// <inheritdoc cref="ScanPart.GroupOf"/>
public enum ScanGroup { Windows, Processor, Graphics, Displays, Firmware, Drives, Network, Power, Programs, Startup, Protection }

/// <summary>
/// One part of a scan while it is read and afterwards. A read inside WMI, a driver or a service cannot be cancelled: when
/// its time is up the scan goes on without it, and what it answers later still counts.
/// </summary>
internal abstract class PartRead(string name, bool later)
{
    private volatile string? _failure, _gaveUp;

    public string Name { get; } = name;

    /// <summary>The scan's first result does not wait for it (<see cref="ScanPart.OnlyNotes"/>).</summary>
    public bool Later { get; } = later;

    /// <summary>The read itself, over when it answered or failed. It never throws.</summary>
    public abstract Task Work { get; }

    /// <summary>The read is over, or its time is up.</summary>
    public Task Settled { get; set; } = Task.CompletedTask;

    public bool Ended => Work.IsCompleted;

    /// <summary>Its time was up before it answered. Stays true when it answers later.</summary>
    public bool GaveUp => _gaveUp is not null;

    /// <summary>Why there is no value; null when there is one, and while the read still has time.</summary>
    public string? Error => Ended ? _failure : _gaveUp;

    public void Fail(string message) => _failure = message;

    public void GiveUp(string message) => _gaveUp = message;
}

/// <inheritdoc/>
internal sealed class PartRead<T>(string name, bool later) : PartRead(name, later)
{
    private Task<T?> _work = Task.FromResult<T?>(default);

    public override Task Work => _work;

    /// <summary>What the read answered; the default while it runs and when it failed.</summary>
    public T? Value => _work.IsCompletedSuccessfully ? _work.Result : default;

    internal void Start(Task<T?> work) => _work = work;

    /// <summary>A value that was not read now: the quick rescan keeps it from the scan before.</summary>
    public static PartRead<T> Kept(string name, T? value)
    {
        var part = new PartRead<T>(name, later: false);
        part.Start(Task.FromResult(value));
        return part;
    }
}

/// <summary>
/// The last read of each part, across scans. A read that hangs holds its thread for as long as it hangs, so a new scan does
/// not start a second one beside it: it waits for the first and then reads again.
/// </summary>
internal sealed class PartHistory
{
    /// <summary>The one of this process.</summary>
    public static readonly PartHistory Shared = new();

    private readonly ConcurrentDictionary<string, PartRead> _last = new(StringComparer.Ordinal);

    /// <summary>Remembers <paramref name="part"/> and returns the read before it when that still runs.</summary>
    public PartRead? Swap(PartRead part)
    {
        _last.TryGetValue(part.Name, out var before);
        _last[part.Name] = part;
        return before is { Ended: false } ? before : null;
    }
}

/// <summary>
/// The parts of one scan: started side by side, each isolated (one that fails or hangs leaves only its own value empty),
/// and handed out as soon as waiting longer brings nothing.
/// </summary>
internal sealed class ScanParts(PartHistory history, IProgress<string>? progress = null)
{
    /// <summary>
    /// What a scan has at one moment. <see cref="Errors"/> also names the parts that are still read after the others are in;
    /// <see cref="Following"/> are those nobody has to miss yet.
    /// </summary>
    internal sealed record State(IReadOnlyDictionary<string, string> Errors, IReadOnlySet<string> StillReading, IReadOnlySet<string> Following, IReadOnlySet<string> Open);

    /// <summary>How long answers that come one after another are gathered, so the page is not built again for each.</summary>
    private static readonly TimeSpan Gather = TimeSpan.FromMilliseconds(250);

    private readonly List<PartRead> _parts = [];

    /// <param name="read">Runs on a thread of its own once every part in <paramref name="after"/> has answered.</param>
    /// <param name="limit">From when it starts to read; then the scan goes on without it.</param>
    /// <param name="later"><inheritdoc cref="PartRead.Later"/></param>
    public PartRead<T> Read<T>(string name, TimeSpan limit, Func<T?> read, bool later = false, params PartRead[] after)
    {
        var part = new PartRead<T>(name, later);
        var earlier = history.Swap(part);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        part.Start(Task.Run(async () =>
        {
            foreach (var needed in after) await needed.Work.ConfigureAwait(false);
            started.SetResult();
            if (earlier is not null) await earlier.Work.ConfigureAwait(false);
            progress?.Report(name);
            var watch = Stopwatch.StartNew();
            try
            {
                if (name == ScanPart.NeverAnswers) Thread.Sleep(Timeout.Infinite);
                var value = read();
                Log.Debug("scan", $"{name} ok", new { ms = watch.ElapsedMilliseconds });
                return value;
            }
            catch (Exception ex)
            {
                part.Fail(ex.Message);
                Log.Error("scan", $"{name} failed", ex);
                return default;
            }
        }));
        part.Settled = SettleAsync(part, limit, earlier, started.Task, after);
        _parts.Add(part);
        return part;
    }

    private static async Task SettleAsync(PartRead part, TimeSpan limit, PartRead? earlier, Task started, PartRead[] after)
    {
        foreach (var needed in after)
        {
            await needed.Settled.ConfigureAwait(false);
            if (needed.Ended) continue;
            part.GiveUp($"needs {needed.Name}, which did not answer");
            return;
        }
        await started.ConfigureAwait(false);
        if (earlier is { GaveUp: true, Ended: false })
        {
            part.GiveUp("the previous read has not answered yet");
            return;
        }
        try
        {
            await part.Work.WaitAsync(limit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            part.GiveUp($"no answer within {limit.TotalSeconds:0} s");
            Log.Error("scan", $"{part.Name} timed out");
        }
    }

    /// <summary>Every part answered, or its time is up.</summary>
    public Task AllAsync() => Task.WhenAll(_parts.Select(p => p.Settled));

    /// <summary>
    /// Waits until every part is settled, but not for one that hangs: when no other part has come in for
    /// <paramref name="patience"/>, the rest is shown without it. A slow PC, where one part comes after the other, gets one
    /// complete result; only silence ends the wait.
    /// </summary>
    /// <param name="withLater">Also the parts a first result does not wait for.</param>
    public async Task ReadyAsync(TimeSpan patience, bool withLater)
    {
        while (_parts.Where(p => (withLater || !p.Later) && !p.Settled.IsCompleted).Select(p => p.Settled).ToList() is { Count: > 0 } open)
        {
            var next = Task.WhenAny(open);
            if (await Task.WhenAny(next, Task.Delay(patience)).ConfigureAwait(false) == next) continue;
            Log.Warn("scan", $"shown without: {string.Join(", ", _parts.Where(p => (withLater || !p.Later) && !p.Settled.IsCompleted).Select(p => p.Name))}");
            return;
        }
    }

    /// <param name="first">The first result, which leaves the later parts out without a word.</param>
    public State Now(bool first)
    {
        // Taken before the values: a part that answers in between counts as open once more, never as read without its value.
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        HashSet<string> reading = new(StringComparer.Ordinal), following = new(StringComparer.Ordinal), open = new(StringComparer.Ordinal);
        foreach (var part in _parts)
        {
            var ended = part.Ended;
            var error = part.Error;
            if (!ended) open.Add(part.Name);
            if (error is not null) errors[part.Name] = error;
            else if (!ended && first && part.Later) following.Add(part.Name);
            else if (!ended)
            {
                reading.Add(part.Name);
                errors[part.Name] = "still being read";
            }
        }
        return new State(errors, reading, following, open);
    }

    /// <summary>
    /// Waits for the next answer that <paramref name="shown"/> does not have: the later parts together, then each part that
    /// hung, when its time is up and when it answers after all. Only for a state with open parts.
    /// </summary>
    public async Task NextAsync(State shown, TimeSpan patience)
    {
        if (shown.Following.Count > 0)
        {
            await ReadyAsync(patience, withLater: true).ConfigureAwait(false);
            return;
        }
        await Task.WhenAny(_parts.Where(p => shown.Open.Contains(p.Name)).Select(p => shown.StillReading.Contains(p.Name) ? p.Settled : p.Work)).ConfigureAwait(false);
        await Task.Delay(Gather).ConfigureAwait(false);
    }
}
