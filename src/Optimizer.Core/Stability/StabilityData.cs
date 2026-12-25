namespace Optimizer.Core.Stability;

/// <summary>
/// What Windows' event logs say about faults and changes of the last 30 days, besides the unexpected shutdowns
/// (<see cref="Hardware.HardwareExtras.UnexpectedShutdowns"/>). All times are UTC, all lists newest first. A list is null
/// when its log could not be read: that is "unknown", never "nothing happened".
/// </summary>
public sealed record StabilityData
{
    /// <summary>
    /// From when on the System log has entries, at most 30 days back: a log that was cleared or ran full says nothing about
    /// the time before. Null when that could not be read.
    /// </summary>
    public DateTime? Since { get; init; }

    /// <summary>
    /// The start of a list that came to the most events the reader takes (<see cref="StabilityReader.MostEvents"/>): older
    /// ones are in the log and not in the list. Null: the list is whole.
    /// </summary>
    public DateTime? ShutdownsFrom { get; init; }
    public DateTime? HardwareErrorsFrom { get; init; }
    public DateTime? GraphicsEventsFrom { get; init; }
    public DateTime? ProgramFaultsFrom { get; init; }

    /// <summary>
    /// From when on the Application log has entries, when that is a day or more after <see cref="Since"/>. Program faults and
    /// the live dumps of the graphics card come from it, and it often goes back less far than the System log. Null: just as far, or unknown.
    /// </summary>
    public DateTime? ProgramLogFrom { get; init; }

    /// <summary>From when on lists with these starts say everything; null when unknown. What counts "before" and "since" begins here.</summary>
    public DateTime? StartOf(params DateTime?[] from) => Since is { } since ? from.OfType<DateTime>().Append(since).Max() : null;

    public IReadOnlyList<HardwareError>? HardwareErrors { get; init; }
    public IReadOnlyList<GraphicsEvent>? GraphicsEvents { get; init; }
    public IReadOnlyList<DriveEvent>? DriveEvents { get; init; }
    public IReadOnlyList<ProgramFault>? ProgramFaults { get; init; }
    public IReadOnlyList<RefusedDriver>? RefusedDrivers { get; init; }

    /// <summary>Whether Windows already enforces its driver policy or still evaluates it; null when the log does not say.</summary>
    public DriverPolicyStage? PolicyStage { get; init; }

    /// <summary>Windows updates and driver installs: context, no faults.</summary>
    public IReadOnlyList<SystemChange>? Changes { get; init; }
}

/// <summary>The part of the PC a hardware error came from, as the event id says it.</summary>
public enum HardwarePart
{
    Processor,
    Memory,
    PciExpress,

    /// <summary>The event names no part, or one of the old PCI bus.</summary>
    Other,
}

/// <summary>One WHEA-Logger event. Not fatal: the hardware corrected the error itself.</summary>
/// <param name="Device">PCI Express only: the device or port that reported it, as far as it was found.</param>
public sealed record HardwareError(DateTime Time, HardwarePart Part, bool Fatal, PciErrorDevice? Device = null);

/// <summary>What hangs on a PCI Express link, to compare its errors with those of the graphics card and the drives.</summary>
public enum PciUse { Other, Graphics, Storage }

/// <summary>
/// The device a PCI Express error names. A root port reports for what is plugged in behind it, so a port alone says
/// nothing about which of the two is at fault: <paramref name="Behind"/> names the devices connected to it.
/// </summary>
/// <param name="Id">Vendor and device id ("8086:06B0").</param>
public sealed record PciErrorDevice(string Id, string? Name, IReadOnlyList<string> Behind, PciUse Use)
{
    /// <summary>What is connected to the port, else the device itself, else its ids.</summary>
    public string DisplayName => Behind.Count > 0 ? string.Join(" / ", Behind) : Name ?? $"PCI {Id}";
}

public enum GraphicsEventKind
{
    /// <summary>Display 4101 or live dump 117: the graphics card did not answer in time and Windows reset it.</summary>
    Reset,

    /// <summary>Live dump 141: one engine of the card did not answer in time.</summary>
    EngineTimeout,

    /// <summary>Live dump 1A8 or 1B8 that Windows asked for: no picture on a connected monitor.</summary>
    BlackScreen,

    /// <summary>The same report asked for by the user with the key combination or the power button.</summary>
    ReportedByUser,

    /// <summary>nvlddmkm 13, 14 and 153. NVIDIA publishes no meaning for them, so they are only "the driver reported an error".</summary>
    DriverError,
}

/// <param name="Driver">The driver's file name without .sys (nvlddmkm, amdkmdag), where the event names it.</param>
/// <param name="Code">The event id or the live dump code, for the timeline.</param>
public sealed record GraphicsEvent(DateTime Time, GraphicsEventKind Kind, string? Driver, string Code);

public enum DriveEventKind
{
    /// <summary>disk 7: a sector that cannot be read.</summary>
    BadBlock,

    /// <summary>disk 154: a read or write failed because of a hardware error.</summary>
    HardwareFailure,

    /// <summary>disk 153: a read or write was tried again.</summary>
    Retry,

    /// <summary>disk 51. Also written without any harm, so it only supports another sign.</summary>
    PagingError,

    /// <summary>stornvme or storahci 129: the drive did not answer in time and Windows reset it.</summary>
    ControllerReset,

    /// <summary>stornvme or storahci 11.</summary>
    ControllerError,

    /// <summary>Ntfs 55 and 131, or 98 with a repair that needs the drive offline.</summary>
    FileSystemDamage,

    /// <summary>Ntfs 98: Windows wants to look at the file system during its next maintenance.</summary>
    FileSystemScan,
}

/// <param name="Disk">Windows' number of the disk at that time (Disk Management); it can belong to another disk today.</param>
/// <param name="Volume">Drive letter with colon ("D:") for file system events.</param>
public sealed record DriveEvent(DateTime Time, DriveEventKind Kind, int? Disk = null, string? Volume = null);

/// <summary>A program that crashed (Application Error 1000) or stopped responding (Application Hang 1002).</summary>
/// <param name="Module">Where it crashed, which is often a part of Windows and not the culprit.</param>
public sealed record ProgramFault(DateTime Time, string Program, bool Hang, string? Module = null, string? Code = null);

public enum DriverRefusal
{
    /// <summary>The Windows Driver Policy only took note: it will block the driver once it is enforced.</summary>
    WouldBlock,

    /// <summary>The Windows Driver Policy blocked it.</summary>
    Blocked,

    /// <summary>Microsoft's blocklist of drivers with a known security hole blocked it: another list, another remedy.</summary>
    Vulnerable,
}

public enum DriverPolicyStage { Evaluation, Enforced }

/// <param name="File">File name of the driver ("WinRing0x64.sys").</param>
/// <param name="Product">The product or description the file names itself after.</param>
public sealed record RefusedDriver(DateTime Time, string File, string? Product, DriverRefusal Refusal)
{
    /// <summary>"Example product (ExampleOld.sys)", or the file name alone.</summary>
    public string DisplayName => Product is null || Product.Equals(File, StringComparison.OrdinalIgnoreCase) ? File : $"{Product} ({File})";
}

public enum SystemChangeKind { WindowsUpdate, DriverInstall }

/// <param name="Subject">The update's title, or the maker or device of the driver.</param>
/// <param name="Code">The KB number, or the driver's version.</param>
/// <param name="Graphics">A graphics driver.</param>
public sealed record SystemChange(DateTime Time, SystemChangeKind Kind, string Subject, string? Code = null, bool Graphics = false);
