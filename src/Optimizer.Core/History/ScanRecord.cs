using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Profiles;

namespace Optimizer.Core.History;

/// <summary>
/// What a full scan of the window found, small enough to keep one a day: every result by its key, and the facts a later
/// scan is compared with (<see cref="ScanComparison"/>). Values are language-neutral. No user name and no account id is in
/// it: a folder shows as its drive and a hash (<see cref="ResultEntry.KeyOf"/>), a sign-in program without the id in its name.
/// </summary>
public sealed partial record ScanRecord : HistoryRecord
{
    /// <summary>The usage profile's id.</summary>
    public required string Profile { get; init; }
    public required int Score { get; init; }
    public IReadOnlyList<ResultEntry> Results { get; init; } = [];
    public ScanFacts Facts { get; init; } = new();

    /// <summary>
    /// Checks whose result says how the PC is used at this moment, not how it is set up: programs busy in the background,
    /// running overlays, a laptop on battery, Energy Saver, a restart that waits, what is plugged in. They are not recorded, or every other
    /// visit would report them as new or solved.
    /// </summary>
    public static readonly IReadOnlySet<string> Passing = new HashSet<string>(StringComparer.Ordinal)
    {
        BackgroundCpuCheck.Id, OverlaysCheck.Id, OnBatteryCheck.Id, EnergySaverCheck.Id, RestartPendingCheck.Id, UsbSpeedCheck.Id,
    };

    /// <param name="findings">Every result of the scan, as the checks gave it: the profile and the ignored results do not change the record.</param>
    /// <param name="score">The readiness score for <paramref name="usage"/>.</param>
    /// <param name="activeChanges">The ids of the changes Tunero made that are not undone, without the ones the user leaves turned back.</param>
    /// <param name="startupEntries">The programs that start at sign-in (<see cref="HardwareExtras.StartupPrograms"/>); null when they were not read.</param>
    public static ScanRecord From(HardwareProfile profile, IReadOnlyList<Finding> findings, UsageProfile usage, int score,
        IEnumerable<string> activeChanges, IReadOnlyList<string>? startupEntries) => new()
    {
        Profile = usage.Id,
        Score = score,
        // A check that is silent because its part was not read is noted as unknown, or its problem would be new at the next visit.
        Results = findings.Select(ResultEntry.From).Concat(CheckNeeds.NotLookedAt(findings, profile).Select(id => new ResultEntry(id, FindingStatus.Unknown)))
            .Where(r => !Passing.Contains(r.Id)).ToList(),
        Facts = FactsOf(profile) with
        {
            Startup = startupEntries?.Select(StartupName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList(),
            Changes = activeChanges.Order(StringComparer.Ordinal).ToList(),
        },
    };

    private static ScanFacts FactsOf(HardwareProfile p) => new()
    {
        Cpu = p.Cpu?.Name,
        Board = p.Firmware?.Board is { Length: > 0 } board ? board : null,
        Bios = p.Firmware?.BiosVersion is { Length: > 0 } bios ? bios : null,
        Graphics = p.Gpus?.Where(g => g.Kind is GpuKind.Discrete or GpuKind.Integrated && g.DriverVersion is not null)
            .Select(g => new GraphicsFact(g.ShortName, g.NvidiaDriverVersion ?? g.DriverVersion!)).ToList(),
        Memory = p.Memory is { } memory ? MemoryFact.From(memory) : null,
        Displays = p.Displays?.Select(DisplayFact.From).ToList(),
        Volumes = p.Storage?.Volumes.Select(v => new VolumeFact(v.Root, v.SizeBytes, v.FreeBytes)).ToList(),
        Drives = p.Extras is { DiskHealthUnread: false } x ? x.DiskHealth.Select(d => new DriveFact(d.Name, d.WearPercent)).ToList() : null,
        Battery = p.Battery is { } battery ? new BatteryFact(battery.FullChargedMwh, battery.DesignedMwh) : null,
    };

    /// <summary>
    /// The name of a sign-in program without the account id or the GUID some updaters put into their task's name: both would
    /// identify the account, and a GUID that changes with every update would read as a new program.
    /// </summary>
    internal static string StartupName(string name) => AccountOrGuid().Replace(name, "").Trim(' ', '-', '_', '{', '}');

    [GeneratedRegex(@"S-1-\d+(-\d+)+|\{?[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\}?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AccountOrGuid();

    /// <summary>
    /// The same scan again: nothing a record keeps is different. Free space changes with every minute the PC runs, so it
    /// counts only from <see cref="ScanComparison.NotedSpace"/> on. A battery's own estimate of its capacity moves a little
    /// with every charge, so that counts from 2 % on.
    /// </summary>
    public bool SameAs(ScanRecord other)
    {
        return App == other.App && Windows == other.Windows && Account == other.Account && Profile == other.Profile && Score == other.Score
            && Json(Results) == Json(other.Results) && Json(Facts with { Volumes = null, Battery = null }) == Json(other.Facts with { Volumes = null, Battery = null })
            && SameVolumes(Facts.Volumes, other.Facts.Volumes) && SameBattery(Facts.Battery, other.Facts.Battery);

        static string Json<T>(T value) => JsonSerializer.Serialize(value, HistoryStore.Json);

        static bool SameBattery(BatteryFact? a, BatteryFact? b) =>
            a is null || b is null ? a is null && b is null : a.New == b.New && Math.Abs(a.Full - b.Full) * 50 < a.New;

        static bool SameVolumes(IReadOnlyList<VolumeFact>? a, IReadOnlyList<VolumeFact>? b) =>
            a is null || b is null ? a is null && b is null
            : a.Count == b.Count && a.All(v => b.Any(o => o.Root == v.Root && o.Size == v.Size && Math.Abs(o.Free - v.Free) < ScanComparison.NotedSpace));
    }
}

/// <summary>One result of a scan.</summary>
/// <param name="Key">The check, and which of its results (<see cref="KeyOf"/>).</param>
public sealed record ResultEntry(string Key, [property: JsonConverter(typeof(NamedOrUnknown<FindingStatus>))] FindingStatus Status)
{
    /// <summary>
    /// A hash of what the result is about (the monitor, the drive): a key such as disk1 can move to another device after a
    /// hardware change, and the hash tells that it did.
    /// </summary>
    public string? Subject { get; init; }

    /// <summary><see cref="Finding.Severity"/>.</summary>
    public int? Severity { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Critical { get; init; }

    /// <summary>The check's id, which is its explanation page too.</summary>
    [JsonIgnore]
    public string Id => Key.Split('#', 2)[0];

    public static ResultEntry From(Finding f) =>
        // A measurement that is out of date says nothing about today: it is not solved because it is old.
        new(KeyOf(f), f is { Id: ThrottleCheck.Id, Variant: ThrottleCheck.Stale } ? FindingStatus.Unknown : f.Status)
        {
            Subject = HashOf(f.Identity), Severity = f.Severity, Critical = f.Critical,
        };

    /// <summary>
    /// <see cref="Finding.Key"/> as the history stores it. A result about a folder (a game library) keeps only its drive and a
    /// hash of the path, which can hold the user's name.
    /// </summary>
    public static string KeyOf(Finding f) =>
        f.InstanceKey is { Length: > 3 } path && path[1..3] == @":\" ? $"{f.Id}#{path[..3]}{HashOf(path)}" : f.Key;

    internal static string? HashOf(string? subject) =>
        string.IsNullOrEmpty(subject) ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject)))[..8].ToLowerInvariant();
}

/// <summary>
/// The facts a later scan is compared with. A part that could not be read is null and is not compared. In the records below
/// a value that can be null has a default: it is left out of the line, and reading needs every other one.
/// </summary>
public sealed record ScanFacts
{
    public string? Cpu { get; init; }
    public string? Board { get; init; }

    /// <summary>The BIOS version.</summary>
    public string? Bios { get; init; }
    public IReadOnlyList<GraphicsFact>? Graphics { get; init; }
    public MemoryFact? Memory { get; init; }
    public IReadOnlyList<DisplayFact>? Displays { get; init; }
    public IReadOnlyList<VolumeFact>? Volumes { get; init; }
    public IReadOnlyList<DriveFact>? Drives { get; init; }
    public BatteryFact? Battery { get; init; }

    /// <summary>The programs that start at sign-in, by name.</summary>
    public IReadOnlyList<string>? Startup { get; init; }

    /// <summary>The ids of the changes Tunero made that were active.</summary>
    public IReadOnlyList<string> Changes { get; init; } = [];
}

/// <param name="Driver">The version as its maker numbers it (NVIDIA 610.47), else Windows' driver version.</param>
public sealed record GraphicsFact(string Name, string Driver);

/// <param name="Modules">Part numbers and sizes ("2x 16 GB CMK32GX5M2B6000"): only the same modules are compared by speed.</param>
/// <param name="Mts">The speed of the slowest module; null when one could not be read.</param>
public sealed record MemoryFact(int Gb, string Modules, int? Mts = null)
{
    public static MemoryFact From(MemoryInfo memory)
    {
        var speeds = memory.Modules.Select(RamSpeed.NormalizeConfigured).ToList();
        var bytes = memory.Modules.Count > 0 ? memory.Modules.Sum(m => m.CapacityBytes) : memory.TotalBytes;
        var modules = memory.Modules.GroupBy(m => $"{m.CapacityBytes >> 30} GB {m.PartNumber.Trim()}".Trim(), StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Count().ToString(CultureInfo.InvariantCulture)}x {g.Key}");
        return new MemoryFact((int)Math.Round(bytes / (double)(1L << 30)), string.Join(", ", modules), speeds.Count > 0 && speeds.All(s => s is not null) ? speeds.Min() : null);
    }
}

/// <param name="Model">The monitor's model id from its EDID ("GSM5B7F"), else its name: the port and the display number change when a cable moves.</param>
/// <param name="Hz">The refresh rate, rounded: 143.98 and 144 are the same rate.</param>
/// <param name="MaxHz">The highest rate it offers at this resolution; null when unknown.</param>
public sealed record DisplayFact(string Model, string Name, int Width, int Height, int Hz, int? MaxHz = null)
{
    /// <summary>A laptop's own panel, whose rate Windows lowers on battery.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Internal { get; init; }

    public static DisplayFact From(DisplayInfo d)
    {
        // \\?\DISPLAY#GSM5B7F#5&2a4b1c&0&UID4352#{...}
        var parts = d.MonitorDevicePath.Split('#');
        return new DisplayFact(parts.Length > 2 && parts[1].Length > 0 ? parts[1] : d.FriendlyName, d.FriendlyName, d.Width, d.Height, (int)Math.Round(d.CurrentRefresh.Hz),
            d.MaxOfferedRefreshAtCurrentResolution > 0 ? d.MaxOfferedRefreshAtCurrentResolution : null) { Internal = d.IsInternal };
    }
}

public sealed record VolumeFact(string Root, long Size, long Free);

/// <param name="Wear">Used share of the rated write endurance in percent; null when the drive does not report it.</param>
public sealed record DriveFact(string Name, int? Wear = null);

/// <param name="Full">What a full charge held, in mWh.</param>
/// <param name="New">What it held when new. Another number is another battery.</param>
public sealed record BatteryFact(long Full, long New);
