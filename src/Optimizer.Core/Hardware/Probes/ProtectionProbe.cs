using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.Win32;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Reads <see cref="ProtectionInfo"/>: what Windows says about its protection, the last update, Defender's exclusions, the
/// ways back, unusual autostart entries and remote control programs. Read-only, and nothing leaves the PC.
/// </summary>
public static class ProtectionProbe
{
    /// <summary>Starts every part and returns what puts together the ones that have answered by then.</summary>
    /// <param name="userSid">The signed-in user's SID; asked when a part runs, and so is <paramref name="elevated"/>.</param>
    /// <param name="part">Runs one part on its own, with a time limit: a failure or a hang leaves only its result empty.</param>
    /// <param name="reuse">The last result, for a quick rescan: what nothing can have changed since is taken from it, unless it could not be read.</param>
    /// <param name="stale">
    /// With <paramref name="reuse"/>, what is read again: the exclusions and a pause of updates are changed in Windows' own
    /// pages, and with an antivirus program gone another one protects the PC.
    /// </param>
    internal static Func<ProtectionInfo> Start(CatalogData catalog, Func<string?> userSid, Func<bool> elevated, ProtectionInfo? reuse, IPartRunner part, StaleParts stale = StaleParts.None)
    {
        Func<T?> Unless<T>(StaleParts changed, Func<ProtectionInfo, T?> last, string name, Func<T?> read) where T : class =>
            reuse is not null && (stale & changed) == 0 && last(reuse) is { } kept ? () => kept : part.Run(name, read);

        var health = part.Run(ScanPart.SecurityCenter, Interop.SecurityCenter.Read);
        var defender = Unless(StaleParts.Outside | StaleParts.Programs, r => r.Defender, ScanPart.Defender, () => ReadDefender(elevated()));
        var updates = Unless(StaleParts.Outside, r => r.Updates, ScanPart.Updates, ReadUpdates);
        // System Protection is read every time: this app turns it on itself.
        var recovery = part.Run(ScanPart.Recovery, ReadRescue);
        var copies = Unless(StaleParts.Outside, r => r.Rescue?.Snapshots, ScanPart.DriveCopies, () => elevated() ? Snapshots() : null);
        var remote = Unless(StaleParts.Outside | StaleParts.Programs, r => r.RemoteTools, ScanPart.RemoteTools, () => ReadRemoteTools(catalog.RemoteTools, userSid()));
        var autostart = part.Run(ScanPart.UnusualAutostart, () => ReadUnusualAutostarts(userSid()));
        return () => new ProtectionInfo
        {
            Health = health(), Defender = defender(), Updates = updates(), Rescue = recovery() is { } r ? r with { Snapshots = copies() } : null,
            RemoteTools = remote(), UnusualAutostarts = autostart(),
        };
    }

    // ---------------- Defender ----------------

    private static DefenderInfo ReadDefender(bool elevated)
    {
        const string scope = @"root\Microsoft\Windows\Defender";
        var status = Wmi.Query("SELECT AntivirusEnabled FROM MSFT_MpComputerStatus", scope).FirstOrDefault();
        var active = status?.Bool("AntivirusEnabled") == true;
        // Asked by a normal user, Windows answers with a sentence in place of every list.
        var row = active && elevated ? Wmi.Query("SELECT ExclusionPath, ExclusionExtension, ExclusionProcess FROM MSFT_MpPreference", scope).FirstOrDefault() : null;
        return Defender(active, row is null ? null : name => row.GetValueOrDefault(name) as string[]);
    }

    /// <summary>
    /// The exclusions as Defender lists them, null for none. A policy can hide them from administrators as well: a list then
    /// holds one sentence ("N/A: ...") and no entry, which is unknown and not "no exclusions".
    /// </summary>
    internal static DefenderInfo Defender(bool active, Func<string, string[]?>? lists)
    {
        if (lists is null) return new DefenderInfo(active, false, [], [], []);
        string[] folders = lists("ExclusionPath") ?? [], extensions = lists("ExclusionExtension") ?? [], processes = lists("ExclusionProcess") ?? [];
        var hidden = folders.Concat(extensions).Concat(processes).Any(e => e.StartsWith("N/A", StringComparison.OrdinalIgnoreCase));
        return hidden ? new DefenderInfo(active, false, [], [], []) : new DefenderInfo(active, true, folders, extensions, processes);
    }

    // ---------------- updates ----------------

    private const string Packages = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages";

    private static UpdateHistoryInfo ReadUpdates()
    {
        var installed = Reg.HklmValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "InstallDate") is int seconds && seconds != 0
            ? DateTimeOffset.FromUnixTimeSeconds((uint)seconds).LocalDateTime : (DateTime?)null;
        return new UpdateHistoryInfo(LastCumulativeUpdate(), installed, LastSearch(),
            ParsePause(Reg.HklmString(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesExpiryTime")));
    }

    /// <summary>
    /// The newest cumulative update by its servicing package (Package_for_RollupFix), whose installation time Windows keeps.
    /// Not the last successful run of Windows Update: Defender's daily definitions count there, so a PC without a Windows
    /// update for months looks current.
    /// </summary>
    private static DateTime? LastCumulativeUpdate()
    {
        using var root = Reg.OpenHklm(Packages) ?? throw new InvalidOperationException("the list of servicing packages is missing");
        DateTime? newest = null;
        foreach (var name in root.GetSubKeyNames().Where(n => n.StartsWith("Package_for_RollupFix", StringComparison.OrdinalIgnoreCase)))
        {
            using var key = root.OpenSubKey(name);
            if (InstallTime(key?.GetValue("CurrentState") as int?, key?.GetValue("InstallTimeHigh") as int?, key?.GetValue("InstallTimeLow") as int?) is { } at && !(at <= newest)) newest = at;
        }
        return newest;
    }

    /// <summary>When a servicing package was installed; null for one that is only staged (its time is empty).</summary>
    internal static DateTime? InstallTime(int? state, int? high, int? low)
    {
        // CbsInstallState: 80 superseded by a newer one, 112 installed. Both were installed at that time.
        if (state is not (80 or 112) || high is null || low is null) return null;
        var ticks = ((long)high.Value << 32) | (uint)low.Value;
        return ticks <= 0 ? null : DateTime.FromFileTime(ticks);
    }

    /// <summary>
    /// The last search of Windows Update that worked, from its own object on this PC (IAutomaticUpdatesResults): nothing is
    /// sent or searched. By its class id, and null when it does not answer; the check does not need it.
    /// </summary>
    private static DateTime? LastSearch()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("BFE18E9C-6D87-4450-B37C-E02F0B373803"), throwOnError: true)!;
            var updates = Activator.CreateInstance(type)!;
            var results = type.InvokeMember("Results", BindingFlags.GetProperty, null, updates, null, CultureInfo.InvariantCulture)!;
            return results.GetType().InvokeMember("LastSearchSuccessDate", BindingFlags.GetProperty, null, results, null, CultureInfo.InvariantCulture) is DateTime utc && utc.Year > 2000
                ? DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime() : null;
        }
        catch (Exception ex)
        {
            Log.Debug("scan", $"last update search not read: {ex.Message}");
            return null;
        }
    }

    /// <summary>"2026-12-30T16:19:14Z"; null when no pause was ever set.</summary>
    internal static DateTime? ParsePause(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var until) ? until : null;

    // ---------------- ways back ----------------

    /// <summary>Without the copies of the drive, a part of their own: Windows can take long to list them.</summary>
    private static RescueInfo ReadRescue()
    {
        var file = Path.Combine(Environment.SystemDirectory, "Recovery", "ReAgent.xml");
        return new RescueInfo(File.Exists(file) ? RecoveryEnvironmentOn(File.ReadAllText(file)) : null, new Backup.RestorePointService(new SystemProcessRunner()).IsEnabled(), null);
    }

    /// <summary>
    /// The state in the settings file of reagentc, the tool that turns the recovery environment on and off. The tool itself
    /// prints it in the language of Windows. Null when the file does not say.
    /// </summary>
    internal static bool? RecoveryEnvironmentOn(string reagentXml)
    {
        try
        {
            return XDocument.Parse(reagentXml).Root?.Element("InstallState")?.Attribute("state")?.Value switch { "1" => true, "0" => false, _ => null };
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    private static IReadOnlyList<DateTime>? Snapshots()
    {
        try
        {
            var drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
            var volume = Wmi.Query($"SELECT DeviceID FROM Win32_Volume WHERE DriveLetter = '{drive}'").Select(r => r.Str("DeviceID")).FirstOrDefault();
            return Wmi.Query("SELECT InstallDate, VolumeName FROM Win32_ShadowCopy")
                .Where(r => volume is { Length: > 0 } && r.Str("VolumeName").Equals(volume, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.Str("InstallDate")).Where(d => d.Length > 0).Select(System.Management.ManagementDateTimeConverter.ToDateTime).Order().ToList();
        }
        catch (Exception ex)
        {
            Log.Debug("scan", $"shadow copies not listed: {ex.Message}");
            return null;
        }
    }

    // ---------------- unusual autostart entries ----------------

    private static List<UnusualAutostart> ReadUnusualAutostarts(string? userSid)
    {
        var profile = userSid is null ? null : Reg.HklmString($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{userSid}", "ProfileImagePath");
        var scanner = new StartupScanner(new SystemRegistryRoots(userSid), new SystemTaskScheduler(), profile);
        return Unusual(scanner.ScanMarkable(), SignatureVerifier.VerifyRemembered);
    }

    /// <summary>
    /// The entries the scanner marks as unusual unless they are turned off, and enabled programs at sign-in whose
    /// signature is broken: their file was changed after its maker signed it. A program without a signature is not one of
    /// them, there are too many honest ones.
    /// Two kinds of marks have a harmless explanation the signature can prove: a debugger of Microsoft in place of a program
    /// (Process Explorer instead of Task Manager), and a signed program that registers a component for one user only.
    /// </summary>
    internal static List<UnusualAutostart> Unusual(IEnumerable<StartupEntry> entries, Func<string?, SignatureInfo> verify)
    {
        bool IsUnusual(StartupEntry e)
        {
            // Turned off is the answer to the question this list asks. An entry without a switch has no state (null).
            if (e.Enabled == false) return false;
            if (!e.Suspicious)
                return e.Kind is StartupKind.RunKey or StartupKind.StartupFolder or StartupKind.LogonTask && e.Enabled == true && verify(e.ImagePath).Status == SignatureStatus.Invalid;
            if (e.RunsScriptHost) return true;
            return e.Kind switch
            {
                StartupKind.ImageHijack => !verify(e.ImagePath).IsMicrosoft,
                StartupKind.ShellExtension or StartupKind.ExplorerAddOn or StartupKind.Codec or StartupKind.LogonTask => verify(e.ImagePath).Status != SignatureStatus.Signed,
                _ => true,
            };
        }
        return entries.Where(IsUnusual).Select(e => new UnusualAutostart(e.Kind, e.Name, e.Key)).DistinctBy(e => (e.Kind, e.Name)).ToList();
    }

    // ---------------- remote control programs ----------------

    /// <summary>A program file seen on this PC, for the comparison with the list of remote control programs.</summary>
    internal sealed record SeenFile(string Path, bool StartsWithWindows);

    private static IReadOnlyList<RemoteToolPresence> ReadRemoteTools(RemoteToolCatalog tools, string? userSid) =>
        RemoteTools(tools, ServiceFiles().Concat(SignInFiles(userSid)).Concat(RunningFiles(tools)),
            Apps.Programs.Read(new SystemRegistryRoots(userSid)).Select(p => p.Name), SignatureVerifier.VerifyRemembered);

    /// <summary>
    /// One entry per program, from its files (services, programs at sign-in, running programs) and its name in the list of
    /// installed programs. Only files whose name is on the list are checked for their signature.
    /// </summary>
    internal static List<RemoteToolPresence> RemoteTools(RemoteToolCatalog tools, IEnumerable<SeenFile> files, IEnumerable<string> programs, Func<string?, SignatureInfo> verify)
    {
        var seen = files.ToList();
        var names = programs.ToList();
        var found = new List<RemoteToolPresence>();
        foreach (var tool in tools.Entries)
        {
            var mine = seen.Where(f => tool.IsFile(System.IO.Path.GetFileName(f.Path))).ToList();
            var installed = names.Exists(tool.IsProgram);
            // Several programs of one maker share a signer, and some file names are common words: a file with another valid
            // signer is another program.
            var signed = mine.Select(f => (File: f, Signature: verify(f.Path))).Where(x => x.Signature.Status != SignatureStatus.Signed || tool.IsPublisher(x.Signature.Publisher)).ToList();
            if (signed.Count == 0 && !installed) continue;
            found.Add(new RemoteToolPresence(tool.Id, tool.Name, installed || signed.Exists(x => x.Signature.Status == SignatureStatus.Signed),
                signed.Count == 0 ? null : signed.Exists(x => x.File.StartsWithWindows)));
        }
        return found;
    }

    private static IEnumerable<SeenFile> ServiceFiles()
    {
        using var root = Reg.OpenHklm(@"SYSTEM\CurrentControlSet\Services");
        foreach (var name in root?.GetSubKeyNames() ?? [])
        {
            using var key = root!.OpenSubKey(name);
            // 0x10 and 0x20: programs, not drivers.
            if (key?.GetValue("Type") is not int type || (type & 0x30) == 0) continue;
            if (CommandLine.ImagePath(key.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString(), PathExpander.Machine.Expand) is { Length: > 0 } file)
                yield return new SeenFile(file, key.GetValue("Start") is 2);
        }
    }

    private static IEnumerable<SeenFile> SignInFiles(string? userSid)
    {
        var profile = userSid is null ? null : Reg.HklmString($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{userSid}", "ProfileImagePath");
        var scanner = new StartupScanner(new SystemRegistryRoots(userSid), new SystemTaskScheduler(), profile);
        return scanner.RunKeys().Concat(scanner.StartupFolders()).Where(e => e.ImagePath is { Length: > 0 }).Select(e => new SeenFile(e.ImagePath!, e.Enabled == true));
    }

    /// <summary>Running programs with a name on the list: a downloaded AnyDesk runs without being installed.</summary>
    private static List<SeenFile> RunningFiles(RemoteToolCatalog tools)
    {
        var files = new List<SeenFile>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (!tools.Entries.Exists(t => t.IsFile(process.ProcessName + ".exe"))) continue;
                try
                {
                    if (process.MainModule?.FileName is { Length: > 0 } file) files.Add(new SeenFile(file, false));
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Ended meanwhile, or a program this process may not look into: its service or its entry still names it.
                    Log.Debug("scan", $"{process.ProcessName}: file not read: {ex.Message}");
                }
            }
        }
        return files;
    }
}

/// <summary>Runs one part of the extras on its own (<see cref="ExtrasProbe"/>).</summary>
internal interface IPartRunner
{
    /// <summary>Starts the read and returns what gives its value: null until it has answered, and when it failed.</summary>
    Func<T?> Run<T>(string part, Func<T?> read) where T : class;
}
