using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Stability;

/// <summary>What one read of the event logs gives: the shutdowns the scan always had, and everything else.</summary>
public sealed record StabilityRead(IReadOnlyList<UnexpectedShutdown>? Shutdowns, StabilityData? Data);

/// <summary>What the reader needs from the device manager; tests give their own.</summary>
public sealed record StabilityDevices(
    Func<PciLocation, PciErrorDevice?> FindPci,
    Func<IReadOnlyList<SystemChange>> GraphicsDrivers,
    DateTime? WindowsInstalled);

/// <summary>Where a PCI Express error happened, as the event has it.</summary>
public sealed record PciLocation(int Vendor, int Device, int Bus, int Slot, int Function)
{
    public string Id => FormattableString.Invariant($"{Vendor:X4}:{Device:X4}");
}

/// <summary>
/// The one reader of the event logs for the stability checks and the timeline: 30 days, XML fields only. Always filtered by
/// provider and event id together, since other providers write the same ids all day (153 at every start, 55 for processor
/// speeds). The queries run side by side, and one that fails, hangs or finds its log closed only leaves its own part unknown.
/// </summary>
public static partial class StabilityReader
{
    public const int Days = 30;

    /// <summary>Longest wait for all queries together; it ends before the scan gives up on the whole part.</summary>
    internal static TimeSpan TimeLimit { get; set; } = TimeSpan.FromSeconds(20);

    private const string SystemLog = "System", ApplicationLog = "Application", PnpLog = "Microsoft-Windows-Kernel-PnP/Configuration",
        CodeIntegrityLog = "Microsoft-Windows-CodeIntegrity/Operational";

    internal const string Recent = "TimeCreated[timediff(@SystemTime) <= 2592000000]";

    /// <summary>The most events one filter gives; there are more in the log when it gives this many.</summary>
    internal const int MostEvents = 1000;

    // Every filter walks the whole log once, so there is one per subject and not one per event. What can come hundreds of
    // times a day (corrected errors of a PCI Express link, the graphics driver's own errors, repeated reads) has a filter and
    // with it a limit of its own: a rare and serious event from three weeks ago is not pushed out by it.
    internal const string ShutdownFilter = "*[System[(Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41) or Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and (EventID=1001)) and " + Recent + "]]";
    internal const string FatalHardwareFilter = "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=1 or EventID=16 or EventID=18 or EventID=20 or EventID=22 or EventID=24 or EventID=26 or EventID=29 or EventID=40 or EventID=42 or EventID=44 or EventID=46 or EventID=48) and " + Recent + "]]";
    internal const string CorrectedHardwareFilter = "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=2 or EventID=19 or EventID=21 or EventID=23 or EventID=25 or EventID=27 or EventID=28 or EventID=43 or EventID=45 or EventID=47 or EventID=49) and " + Recent + "]]";
    internal const string CorrectedPcieFilter = "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=17 or EventID=41) and " + Recent + "]]";
    internal const string GraphicsResetFilter = "*[System[Provider[@Name='Display'] and (EventID=4101) and " + Recent + "]]";
    internal const string GraphicsDriverFilter = "*[System[Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=14 or EventID=153) and " + Recent + "]]";
    internal const string DriveDefectFilter = "*[System[Provider[@Name='disk'] and (EventID=7 or EventID=154) and " + Recent + "]]";
    internal const string DriveControllerFilter = "*[System[Provider[@Name='stornvme' or @Name='storahci'] and (EventID=11 or EventID=129) and " + Recent + "]]";
    internal const string DriveRetryFilter = "*[System[Provider[@Name='disk'] and (EventID=153) and " + Recent + "]]";
    internal const string DrivePagingFilter = "*[System[Provider[@Name='disk'] and (EventID=51) and " + Recent + "]]";
    internal const string FileSystemFilter = "*[System[Provider[@Name='Ntfs' or @Name='Microsoft-Windows-Ntfs'] and (EventID=55 or EventID=131) and " + Recent + "]]";
    internal const string VolumeStateFilter = "*[System[Provider[@Name='Microsoft-Windows-Ntfs'] and (EventID=98) and " + Recent + "]]";
    internal const string VolumeDamageFilter = "*[System[Provider[@Name='Microsoft-Windows-Ntfs'] and (EventID=98) and " + Recent + "] and EventData[Data[@Name='CorruptionActionState']!='0']]";
    internal const string LiveDumpFilter = "*[System[Provider[@Name='Windows Error Reporting'] and (EventID=1001) and " + Recent + "] and EventData[Data='LiveKernelEvent']]";
    internal const string ProgramFilter = "*[System[(Provider[@Name='Application Error'] and (EventID=1000) or Provider[@Name='Application Hang'] and (EventID=1002)) and " + Recent + "]]";
    internal const string UpdateFilter = "*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=19) and " + Recent + "] and EventData[Data[@Name='serviceGuid']!='" + StoreService + "']]";
    internal const string ServiceInstallFilter = "*[System[(Provider[@Name='Microsoft-Windows-UserPnp'] and (EventID=20003) or Provider[@Name='User32'] and (EventID=1074)) and " + Recent + "]]";
    internal const string DeviceInstallFilter = "*[System[Provider[@Name='Microsoft-Windows-Kernel-PnP'] and (EventID=400) and " + Recent + "] and EventData[Data[@Name='DriverInbox']='false' and (Data[@Name='ClassGuid']='" + DisplayClass
        + "' or Data[@Name='ClassGuid']='" + NetClass + "' or Data[@Name='ClassGuid']='" + MediaClass + "')]]";
    internal const string PolicyBlockFilter = "*[System[(EventID=3077) and " + Recent + "] and EventData[Data[@Name='PolicyGUID']='" + EnforcedPolicy + "' or Data[@Name='PolicyGUID']='" + BlocklistPolicy + "']]";
    internal const string PolicyAuditFilter = "*[System[(EventID=3076) and " + Recent + "] and EventData[Data[@Name='PolicyGUID']='" + AuditPolicy + "']]";
    internal const string PolicyStageFilter = "*[System[(EventID=3099) and " + Recent + "] and EventData[Data[@Name='PolicyGUID']='" + AuditPolicy + "' or Data[@Name='PolicyGUID']='" + EnforcedPolicy + "']]";

    private const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}", NetClass = "{4d36e972-e325-11ce-bfc1-08002be10318}", MediaClass = "{4d36e96c-e325-11ce-bfc1-08002be10318}";

    // The Windows Driver Policy goes by these ids only: the policy the log calls "Microsoft Windows Driver Policy" is the
    // blocklist of vulnerable drivers, not the policy Microsoft calls that.
    private const string AuditPolicy = "{784c4414-79f4-4c32-a6a5-f0fb42a51d0d}", EnforcedPolicy = "{8f9cb695-5d48-48d6-a329-7202b44607e3}", BlocklistPolicy = "{d2bda982-ccf6-4344-ac5b-0b44427b6816}";

    /// <summary>Updates of Store apps come through this service, several a day.</summary>
    private const string StoreService = "{855e8a7c-ecb4-4ca3-b045-1dfa50104289}";

    /// <summary>Defender's definitions and platform, the Windows Security app and the Malicious Software Removal Tool: routine, not a change to look at.</summary>
    private static readonly string[] RoutineUpdates = ["KB2267602", "KB4052623", "KB5007651", "KB890830"];

    /// <summary>Windows writes a few driver errors while it shuts down: a driver that is being unloaded has not failed.</summary>
    private static readonly TimeSpan ShuttingDown = TimeSpan.FromMinutes(3);

    /// <summary>Errors around the install of a graphics driver belong to the install.</summary>
    private static readonly TimeSpan AroundInstall = TimeSpan.FromMinutes(10);

    /// <summary>Setup installs every driver of a new Windows: no change anybody made.</summary>
    private static readonly TimeSpan SetupTime = TimeSpan.FromHours(2);

    public static StabilityRead Read(IEventLog log, StabilityDevices devices)
    {
        var watch = Stopwatch.StartNew();
        async Task<Part<T>> Query<T>(string name, Func<T?> read, Task? after = null) where T : class
        {
            if (after is not null) await after.ConfigureAwait(false);
            return await Task.Run(() =>
            {
                var part = Stopwatch.StartNew();
                try
                {
                    return new Part<T>(name, read(), part.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    Log.Warn("scan", $"stability/{name}: {ex.Message}");
                    return new Part<T>(name, null, part.ElapsedMilliseconds);
                }
            }).ConfigureAwait(false);
        }

        // Five rows of queries, each one after the other: a query is a few milliseconds of work, and the scan's other
        // parts wait for threads too.
        var oldest = Query("log start", () => log.Oldest(SystemLog) is { } t ? new Start(t) : null);
        var shutdowns = Query("shutdowns", () => Found.In(log, SystemLog, ShutdownFilter), oldest);
        var hardware = Query("hardware", () => Found.In(log, SystemLog, FatalHardwareFilter, CorrectedHardwareFilter, CorrectedPcieFilter), shutdowns);
        var graphics = Query("graphics", () => Found.In(log, SystemLog, GraphicsResetFilter, GraphicsDriverFilter));
        var drives = Query("drives", () => Found.In(log, SystemLog, DriveDefectFilter, DriveControllerFilter, DriveRetryFilter, DrivePagingFilter), graphics);
        var fileSystem = Query("file system", () => FileSystemEvents(log), drives);
        var updates = Query("updates", () => log.Read(SystemLog, UpdateFilter, MostEvents));
        var services = Query("installs", () => log.Read(SystemLog, ServiceInstallFilter, 500), updates);
        var dumps = Query("live dumps", () => Found.In(log, ApplicationLog, LiveDumpFilter));
        var programs = Query("programs", () => Found.In(log, ApplicationLog, ProgramFilter), dumps);
        var programsOldest = Query("programs log start", () => log.Oldest(ApplicationLog) is { } t ? new Start(t) : null, programs);
        var pnp = Query("drivers", () => log.Read(PnpLog, DeviceInstallFilter, 200));
        var refused = Query("driver policy", () => Found.In(log, CodeIntegrityLog, PolicyBlockFilter, PolicyAuditFilter), pnp);
        var stage = Query("policy stage", () => log.Read(CodeIntegrityLog, PolicyStageFilter, 4), refused);
        var present = Query("graphics driver", devices.GraphicsDrivers, stage);
        Task[] all = [oldest, shutdowns, hardware, graphics, dumps, drives, fileSystem, programs, programsOldest, updates, services, pnp, refused, stage, present];
        if (!Task.WaitAll(all, TimeLimit)) Log.Warn("scan", $"stability: not every log answered within {TimeLimit.TotalSeconds:0} s");
        // A query that has not answered is unknown, like one that failed.
        T? Of<T>(Task<Part<T>> task) where T : class => task.IsCompletedSuccessfully ? task.Result.Value : null;

        var changes = Of(updates) is { } u && Of(services) is { } s && Of(pnp) is { } p
            ? Changes(u, s, p, Of(present) ?? [], devices.WindowsInstalled) : null;
        DateTime? since = Of(oldest) is { } start ? Since(start.Time, [Of(shutdowns)?.Events, Of(hardware)?.Events, Of(graphics)?.Events, Of(drives)?.Events, Of(updates), Of(services)]) : null;
        DateTime? programsSince = Of(programsOldest) is { } first ? Since(first.Time, [Of(dumps)?.Events, Of(programs)?.Events]) : null;
        var data = new StabilityData
        {
            Since = since,
            // On a new Windows the logs begin minutes apart: that is no gap.
            ProgramLogFrom = programsSince - since >= TimeSpan.FromDays(1) ? programsSince : null,
            ShutdownsFrom = Of(shutdowns)?.From,
            HardwareErrors = Of(hardware) is { } h ? HardwareErrors(h.Events, devices.FindPci) : null,
            HardwareErrorsFrom = Of(hardware)?.From,
            // Both logs, or unknown: without the live dumps "no reset" would be a guess.
            GraphicsEvents = Of(graphics) is { } g && Of(dumps) is { } d ? GraphicsEvents(g.Events, d.Events, Of(services) ?? [], changes ?? []) : null,
            GraphicsEventsFrom = Found.Later(Of(graphics)?.From, Of(dumps)?.From),
            DriveEvents = Of(drives) is { } dr && Of(fileSystem) is { } fs ? DriveEvents(dr.Events.Concat(fs)) : null,
            ProgramFaults = Of(programs) is { } pf ? ProgramFaults(pf.Events) : null,
            ProgramFaultsFrom = Of(programs)?.From,
            RefusedDrivers = Of(refused) is { } r ? RefusedDrivers(r.Events) : null,
            PolicyStage = Of(stage) is { } st ? Stage(st) : null,
            Changes = changes,
        };
        Log.Debug("scan", "stability read", new
        {
            ms = watch.ElapsedMilliseconds,
            parts = string.Join(", ", new[] { Ms(oldest), Ms(shutdowns), Ms(hardware), Ms(graphics), Ms(dumps), Ms(drives), Ms(fileSystem), Ms(programs), Ms(programsOldest), Ms(updates), Ms(services), Ms(pnp), Ms(refused), Ms(stage), Ms(present) }),
        });
        return new StabilityRead(Of(shutdowns) is { } sh ? Shutdowns(sh.Events) : null, data);

        static string Ms<T>(Task<Part<T>> task) where T : class => task.IsCompletedSuccessfully ? $"{task.Result.Name} {task.Result.Ms}" : "no answer";
    }

    private sealed record Part<T>(string Name, T? Value, long Ms) where T : class;

    private sealed record Start(DateTime Time);

    /// <summary>The events of one subject, each filter up to its own limit.</summary>
    /// <param name="From">From when on they are all there; null when no filter reached its limit.</param>
    private sealed record Found(IReadOnlyList<LoggedEvent> Events, DateTime? From)
    {
        public static Found In(IEventLog log, string channel, params string[] filters)
        {
            var events = new List<LoggedEvent>();
            DateTime? from = null;
            foreach (var filter in filters)
            {
                var some = log.Read(channel, filter, MostEvents);
                events.AddRange(some);
                if (some.Count >= MostEvents) from = Later(from, some.Min(e => e.Time));
            }
            return new Found(events, from);
        }

        public static DateTime? Later(DateTime? a, DateTime? b) => a is null || b > a ? b : a;
    }

    /// <summary>
    /// The time the oldest entry of the log has, or an earlier one that was read: Windows' setup sets the clock back after the
    /// log began, so the first entry can carry a later time than those after it.
    /// </summary>
    private static DateTime Since(DateTime oldest, IEnumerable<IReadOnlyList<LoggedEvent>?> read)
    {
        var first = read.SelectMany(events => events ?? []).Select(e => e.Time).Append(oldest).Min();
        var window = DateTime.UtcNow.AddDays(-Days);
        return first > window ? first : window;
    }

    /// <summary>
    /// Damage Windows found, and the state it gave each drive. Event 98 comes for every drive at every start and says
    /// "healthy" nearly always, so all of them are read only when one does not: the newest per drive counts.
    /// </summary>
    private static IReadOnlyList<LoggedEvent> FileSystemEvents(IEventLog log)
    {
        var damage = log.Read(SystemLog, FileSystemFilter, 200);
        if (log.Read(SystemLog, VolumeDamageFilter, 1).Count == 0) return damage;
        var latest = log.Read(SystemLog, VolumeStateFilter, 1000).GroupBy(e => e.Text("DriveName") ?? "", StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(e => e.Time)!);
        return [.. damage, .. latest];
    }

    // ---------------- events to facts ----------------

    /// <summary>
    /// Kernel-Power 41, and the Stop code of Windows' own crash report (1001) where 41 has none: Windows writes both at the
    /// start after a blue screen, and it could not always store the code for 41. A report without a 41 counts as well.
    /// </summary>
    internal static IReadOnlyList<UnexpectedShutdown> Shutdowns(IEnumerable<LoggedEvent> events)
    {
        var all = events.ToList();
        var reports = all.Where(e => e.Id == 1001).Select(e => (e.Time, Code: ReportedCode(e.Text("param1", 0)))).Where(r => r.Code != 0).ToList();
        var list = new List<UnexpectedShutdown>();
        foreach (var e in all.Where(e => e.Id == 41))
        {
            var code = (uint)(e.Number("BugcheckCode") ?? 0);
            var report = reports.FindIndex(r => (r.Time - e.Time).Duration() <= SameStart && (code == 0 || r.Code == code));
            if (report >= 0)
            {
                code = reports[report].Code;
                reports.RemoveAt(report);
            }
            list.Add(new UnexpectedShutdown(e.Time, code, e.Number("PowerButtonTimestamp") is > 0 || code == Catalog.StopCodeCatalog.PowerButtonHeld));
        }
        list.AddRange(reports.Select(r => new UnexpectedShutdown(r.Time, r.Code, r.Code == Catalog.StopCodeCatalog.PowerButtonHeld)));
        return list.OrderByDescending(s => s.Time).ToList();
    }

    /// <summary>The crash report follows the start by up to a few minutes.</summary>
    private static readonly TimeSpan SameStart = TimeSpan.FromMinutes(5);

    /// <summary>"0x00000133 (0x..., 0x...)": the part before the bracket.</summary>
    private static uint ReportedCode(string? text) =>
        text?.Split(' ')[0] is { Length: > 2 } code && code.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        && uint.TryParse(code.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value) ? value : 0;

    internal static IReadOnlyList<HardwareError> HardwareErrors(IEnumerable<LoggedEvent> events, Func<PciLocation, PciErrorDevice?> find)
    {
        var known = new Dictionary<PciLocation, PciErrorDevice>();
        PciErrorDevice? Device(LoggedEvent e)
        {
            if (Location(e) is not { } at) return null;
            if (!known.TryGetValue(at, out var device)) known[at] = device = find(at) ?? new PciErrorDevice(at.Id, null, [], PciUse.Other);
            return device;
        }
        // Every error of the WHEA-Logger manifest. 20 and 21 are the northbridge of AMD processors, which is a part of them.
        return events.Select(e => e.Id switch
        {
            16 or 17 or 40 or 41 => new HardwareError(e.Time, HardwarePart.PciExpress, e.Id is 16 or 40, Device(e)),
            18 or 19 or 20 or 21 or 28 or 29 => new HardwareError(e.Time, HardwarePart.Processor, e.Id is 18 or 20 or 29),
            22 or 23 or 46 or 47 or 48 or 49 => new HardwareError(e.Time, HardwarePart.Memory, e.Id is 22 or 46 or 48),
            // A record without a named part (1, 2) and the old PCI bus with its devices.
            1 or 2 or (>= 24 and <= 27) or (>= 42 and <= 45) => new HardwareError(e.Time, HardwarePart.Other, e.Id is 1 or 24 or 26 or 42 or 44),
            _ => null,
        }).OfType<HardwareError>().OrderByDescending(e => e.Time).ToList();
    }

    private static PciLocation? Location(LoggedEvent e)
    {
        // VendorID and DeviceID come without leading zeros (0x6b0 is DEV_06B0); the name field is empty in older reports.
        if (e.Number("VendorID") is not { } vendor || e.Number("DeviceID") is not { } device) return null;
        return new PciLocation((int)vendor, (int)device, (int)(e.Number("Bus") ?? -1), (int)(e.Number("Device") ?? -1), (int)(e.Number("Function") ?? -1));
    }

    /// <summary>
    /// The resets Windows logged, the live dumps, and NVIDIA's own errors without those of a shutdown or a driver install.
    /// Drivers of AMD and Intel write no event we could find documented; their resets come as Display 4101 and live dumps.
    /// </summary>
    internal static IReadOnlyList<GraphicsEvent> GraphicsEvents(IEnumerable<LoggedEvent> events, IEnumerable<LoggedEvent> liveDumps, IEnumerable<LoggedEvent> services, IEnumerable<SystemChange> changes)
    {
        var shuttingDown = services.Where(e => e.Id == 1074).Select(e => e.Time).ToList();
        var installs = changes.Where(c => c.Graphics).Select(c => c.Time).ToList();
        var list = new List<GraphicsEvent>();
        foreach (var e in events)
        {
            if (e.Id == 4101) list.Add(new GraphicsEvent(e.Time, GraphicsEventKind.Reset, LoggedEvent.Clean(e.Values.FirstOrDefault()), "4101"));
            else if (!shuttingDown.Any(t => e.Time >= t && e.Time - t <= ShuttingDown) && !installs.Any(t => (e.Time - t).Duration() <= AroundInstall))
                list.Add(new GraphicsEvent(e.Time, GraphicsEventKind.DriverError, "nvlddmkm", e.Id.ToString(CultureInfo.InvariantCulture)));
        }
        list.AddRange(LiveDumps(liveDumps));
        return list.OrderByDescending(e => e.Time).ToList();
    }

    /// <summary>
    /// The graphics reports among Windows' live dumps. Windows can report one dump several times, also days later, so each
    /// file counts once, at the time in its name.
    /// </summary>
    private static IEnumerable<GraphicsEvent> LiveDumps(IEnumerable<LoggedEvent> events)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Old reports have no field names: the event's name is at 2, P1 at 5, P2 at 6 and the files at 15.
        foreach (var e in events.OrderBy(e => e.Time))
        {
            if (e.Text("EventName", 2) != "LiveKernelEvent") continue;
            var code = e.Text("P1", 5)?.ToLowerInvariant();
            GraphicsEventKind? kind = code switch
            {
                "117" => GraphicsEventKind.Reset,
                "141" => GraphicsEventKind.EngineTimeout,
                // The first parameter says who asked for the report: the user (1, 2 and 8) or Windows (4 and a).
                "1a8" or "1b8" => e.Text("P2", 6) is "1" or "2" or "8" ? GraphicsEventKind.ReportedByUser : GraphicsEventKind.BlackScreen,
                _ => null,
            };
            if (kind is null) continue;
            var file = DumpFile().Match(e.Text("AttachedFiles", 15) ?? "");
            if (!seen.Add(file.Success ? file.Value : string.Join('|', code, e.Text("P2", 6), e.Text("P3", 7), e.Text("P4", 8), e.Text("P5", 9)))) continue;
            var time = e.Time;
            if (file.Success && DateTime.TryParseExact(file.Groups[1].Value + file.Groups[2].Value[..4], "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var written)
                && written <= time) time = written;
            // An old dump that Windows reported again.
            if (e.Time - time > TimeSpan.FromDays(Days)) continue;
            yield return new GraphicsEvent(time, kind.Value, null, code!.ToUpperInvariant());
        }
    }

    [GeneratedRegex(@"[\w-]+-(\d{8})-(\d{4,6})\.dmp", RegexOptions.IgnoreCase)]
    private static partial Regex DumpFile();

    internal static IReadOnlyList<DriveEvent> DriveEvents(IEnumerable<LoggedEvent> events)
    {
        var list = new List<DriveEvent>();
        foreach (var e in events)
        {
            if (e.Provider.Equals("disk", StringComparison.OrdinalIgnoreCase))
            {
                // Request status 08 and 0A: the drive was gone (pulled out, a backup's virtual disk detached), nothing failed.
                if (e.Id == 153 && e.Binary is { Length: > 0x2A } b && b[0x2A] is 0x08 or 0x0A) continue;
                DriveEventKind? kind = e.Id switch
                {
                    7 => DriveEventKind.BadBlock, 51 => DriveEventKind.PagingError, 153 => DriveEventKind.Retry, 154 => DriveEventKind.HardwareFailure, _ => null,
                };
                if (kind is { } k) list.Add(new DriveEvent(e.Time, k, DiskNumber(e.Values.FirstOrDefault())));
            }
            else if (e.Id is 129 or 11)
            {
                // The event names the controller (RaidPort), not the drive: no number to show.
                list.Add(new DriveEvent(e.Time, e.Id == 129 ? DriveEventKind.ControllerReset : DriveEventKind.ControllerError));
            }
            else if (e.Id is 55 or 131 or 98)
            {
                // Shadow copies and volumes without a letter: nothing the user could check. 131 has a field of another name.
                if ((e.Text("DriveName") ?? e.Text("VolumeId"))?.TrimEnd('\\') is not { } volume || !DriveLetter().IsMatch(volume)) continue;
                var state = e.Id == 98 ? e.Number("CorruptionActionState") : 3;
                if (state is > 0) list.Add(new DriveEvent(e.Time, state == 1 ? DriveEventKind.FileSystemScan : DriveEventKind.FileSystemDamage, null, volume.ToUpperInvariant()));
            }
        }
        return list.OrderByDescending(e => e.Time).ToList();
    }

    [GeneratedRegex("^[A-Za-z]:$")]
    private static partial Regex DriveLetter();

    private static int? DiskNumber(string? device) =>
        HarddiskName().Match(device ?? "") is { Success: true } m && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    [GeneratedRegex(@"\\Harddisk(\d+)\\", RegexOptions.IgnoreCase)]
    private static partial Regex HarddiskName();

    internal static IReadOnlyList<ProgramFault> ProgramFaults(IEnumerable<LoggedEvent> events) =>
        events.Select(e =>
        {
            if (LoggedEvent.Clean(e.Text("AppName", 0)) is not { } name) return null;
            // A store app that did not pause in time while in the background: nobody saw it.
            if (e.Id == 1002) return e.Text("HangType", 9)?.Equals("Quiesce", StringComparison.OrdinalIgnoreCase) == true ? null : new ProgramFault(e.Time, name, true);
            return new ProgramFault(e.Time, name, false, LoggedEvent.Clean(e.Text("ModuleName", 3)), LoggedEvent.Clean(e.Text("ExceptionCode", 6)));
        }).OfType<ProgramFault>().OrderByDescending(f => f.Time).ToList();

    internal static IReadOnlyList<RefusedDriver> RefusedDrivers(IEnumerable<LoggedEvent> events)
    {
        var list = new List<RefusedDriver>();
        foreach (var e in events)
        {
            DriverRefusal? refusal = (e.Id, e.Text("PolicyGUID")?.ToLowerInvariant()) switch
            {
                (3076, AuditPolicy) => DriverRefusal.WouldBlock,
                (3077, EnforcedPolicy) => DriverRefusal.Blocked,
                (3077, BlocklistPolicy) => DriverRefusal.Vulnerable,
                _ => null,
            };
            if (refusal is not { } r || LoggedEvent.Clean(e.Text("File Name")?.Split('\\')[^1]) is not { } file) continue;
            list.Add(new RefusedDriver(e.Time, file, LoggedEvent.Clean(e.Text("ProductName") ?? e.Text("FileDescription")), r));
        }
        return list.OrderByDescending(d => d.Time).ToList();
    }

    /// <summary>Windows logs its policies at every start: the newest entry says which one is in force now.</summary>
    internal static DriverPolicyStage? Stage(IEnumerable<LoggedEvent> events) =>
        events.MaxBy(e => e.Time) is not { } newest ? null
        : events.Any(e => newest.Time - e.Time < TimeSpan.FromMinutes(5) && EnforcedPolicy.Equals(e.Text("PolicyGUID"), StringComparison.OrdinalIgnoreCase)) ? DriverPolicyStage.Enforced
        : DriverPolicyStage.Evaluation;

    /// <summary>
    /// What changed: Windows updates, drivers that came with them, and drivers the user or a program installed. The device
    /// log misses NVIDIA's driver, which Windows installs the older way, so its trace in the System log and the install
    /// date of the driver in use are read too; what lies close together is one install.
    /// </summary>
    internal static IReadOnlyList<SystemChange> Changes(IEnumerable<LoggedEvent> updates, IEnumerable<LoggedEvent> services, IEnumerable<LoggedEvent> pnp,
        IEnumerable<SystemChange> graphicsDrivers, DateTime? windowsInstalled)
    {
        var list = new List<SystemChange>();
        foreach (var e in updates)
        {
            if (LoggedEvent.Clean(e.Text("updateTitle", 0)) is not { } title || RoutineUpdates.Any(kb => title.Contains(kb, StringComparison.OrdinalIgnoreCase))) continue;
            // The title is translated, the KB number in it is not. An update without one is a driver.
            var kbNumber = KbNumber().Match(title) is { Success: true } m ? m.Value.ToUpperInvariant() : null;
            list.Add(kbNumber is not null ? new SystemChange(e.Time, SystemChangeKind.WindowsUpdate, title, kbNumber)
                : DriverTitle().Match(title) is { Success: true } d ? new SystemChange(e.Time, SystemChangeKind.DriverInstall, $"{d.Groups["maker"].Value}, {d.Groups["kind"].Value}", d.Groups["version"].Value)
                : new SystemChange(e.Time, SystemChangeKind.DriverInstall, title));
        }
        var graphics = graphicsDrivers.Where(d => DateTime.UtcNow - d.Time <= TimeSpan.FromDays(Days)).ToList();
        foreach (var e in pnp)
        {
            var isGraphics = DisplayClass.Equals(e.Text("ClassGuid"), StringComparison.OrdinalIgnoreCase);
            if (e.Text("DriverInbox")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true || LoggedEvent.Clean(e.Text("DriverProvider")) is not { } maker) continue;
            (isGraphics ? graphics : list).Add(new SystemChange(e.Time, SystemChangeKind.DriverInstall, maker, LoggedEvent.Clean(e.Text("DriverVersion")), isGraphics));
        }
        foreach (var e in services)
            if (e.Id == 20003 && GraphicsService().IsMatch(e.Text("ServiceName") ?? "") && GraphicsDrivers.VendorOf(e.Text("ServiceName")) is { } vendor)
                graphics.Add(new SystemChange(e.Time, SystemChangeKind.DriverInstall, vendor.Name()!, null, true));
        // One install leaves up to three traces: the one with a version tells the most.
        foreach (var g in graphics.OrderByDescending(d => d.Code is not null).ThenByDescending(d => d.Time).ToList())
            if (!list.Any(c => c.Graphics && (c.Time - g.Time).Duration() <= AroundInstall)) list.Add(g);
        return list.Where(c => windowsInstalled is not { } setup || c.Kind != SystemChangeKind.DriverInstall || c.Time > setup + SetupTime)
            .OrderByDescending(c => c.Time).ToList();
    }

    /// <summary>Whole names: AMD's chipset drivers start with "amd" too.</summary>
    [GeneratedRegex("^(nvlddmkm|amdkmdag|amdwddmg|amduw.+|igfx.*|igdkmd.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex GraphicsService();

    /// <summary>How Windows Update names a driver: "Dell Inc. - Monitor - 1/27/2016 12:00:00 AM - 1.0.0.0", often without the date.</summary>
    [GeneratedRegex(@"^(?<maker>.+?) - (?<kind>.+?)(?: - \d{1,2}/\d{1,2}/\d{4} \d{1,2}:\d{2}:\d{2} [AP]M)? - (?<version>\d+(?:\.\d+)+)$")]
    private static partial Regex DriverTitle();

    [GeneratedRegex(@"\bKB\d{6,8}\b", RegexOptions.IgnoreCase)]
    private static partial Regex KbNumber();
}

/// <summary>Graphics drivers by the name Windows uses for them in the logs.</summary>
public static class GraphicsDrivers
{
    /// <summary>The maker of a graphics driver from its service or file name; null for one nobody of the three made.</summary>
    public static Vendor? VendorOf(string? driver) =>
        driver is null ? null
        : driver.StartsWith("nv", StringComparison.OrdinalIgnoreCase) ? Vendor.Nvidia
        : driver.StartsWith("amd", StringComparison.OrdinalIgnoreCase) || driver.StartsWith("ati", StringComparison.OrdinalIgnoreCase) ? Vendor.Amd
        : driver.StartsWith("igfx", StringComparison.OrdinalIgnoreCase) || driver.StartsWith("igdkmd", StringComparison.OrdinalIgnoreCase) ? Vendor.Intel
        : null;
}
