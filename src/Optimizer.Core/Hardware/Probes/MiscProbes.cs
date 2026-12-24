using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware.Probes;

public static class MemoryProbe
{
    public static MemoryInfo Read()
    {
        var modules = Wmi.Query("SELECT Capacity, Speed, ConfiguredClockSpeed, PartNumber, Manufacturer, DeviceLocator, BankLabel, SMBIOSMemoryType, FormFactor FROM Win32_PhysicalMemory")
            .Select(r => new MemoryModule(
                r.Long("Capacity") ?? 0,
                r.Int("Speed"),
                r.Int("ConfiguredClockSpeed"),
                r.Str("PartNumber"),
                r.Str("Manufacturer"),
                r.Str("DeviceLocator"),
                r.Str("BankLabel"),
                r.Int("SMBIOSMemoryType") ?? 0,
                r.Int("FormFactor") ?? 0))
            .ToList();
        var usable = Wmi.Query("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem").FirstOrDefault()?.Long("TotalPhysicalMemory");
        var status = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        return Combine(modules, usable, Native.GetPhysicallyInstalledSystemMemory(out var kilobytes) ? (long)kilobytes * 1024 : null) with
        {
            InUseBytes = Native.GlobalMemoryStatusEx(ref status) ? (long)(status.ullTotalPhys - status.ullAvailPhys) : null,
            Slots = ReadSlots(modules.Count),
        };
    }

    /// <summary>The slots of the system memory (Use 3). Fewer than there are modules is a table nobody filled in.</summary>
    private static int? ReadSlots(int modules)
    {
        try
        {
            var slots = Wmi.Query("SELECT MemoryDevices, Use FROM Win32_PhysicalMemoryArray").Where(r => r.Int("Use") == 3).Sum(r => r.Int("MemoryDevices") ?? 0);
            return slots >= Math.Max(1, modules) ? slots : null;
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            // Only the number of slots is missing then, not the memory.
            Logging.Log.Info("scan", $"memory slots: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The installed amount is the largest of the three: the modules, what the firmware sums up (soldered memory is not
    /// always listed as modules) and, where neither is known, what Windows can use.
    /// </summary>
    internal static MemoryInfo Combine(IReadOnlyList<MemoryModule> modules, long? usable, long? installed) =>
        new(Math.Max(Math.Max(usable ?? 0, installed ?? 0), modules.Sum(m => m.CapacityBytes)), modules) { UsableBytes = usable is > 0 ? usable : null };
}

public static class SystemProbe
{
    public static SystemInfo Read()
    {
        var cs = Wmi.Query("SELECT Manufacturer, Model, SystemFamily, HypervisorPresent FROM Win32_ComputerSystem").FirstOrDefault() ?? [];
        var chassis = Wmi.Query("SELECT ChassisTypes FROM Win32_SystemEnclosure").SelectMany(r => r.IntArray("ChassisTypes")).ToList();
        return new SystemInfo(cs.Str("Manufacturer"), cs.Str("Model"), chassis, PowerProbe.HasBattery(), PowerProbe.HasLid(), cs.Bool("HypervisorPresent") ?? false)
        {
            Family = cs.Str("SystemFamily"),
        };
    }
}

public static class StorageProbe
{
    public static StorageInfo Read(CatalogData catalog)
    {
        const string ns = @"root\Microsoft\Windows\Storage";
        // The disks come from Windows' storage provider, which can fail or hang; free space does not need it, so a full
        // system drive is still reported then.
        List<PhysicalDisk> disks;
        var letterToDisk = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var disksUnread = false;
        try
        {
            disks = ReadDisks(catalog);
            foreach (var p in Wmi.Query("SELECT DiskNumber, DriveLetter FROM MSFT_Partition", ns))
            {
                var letter = p.Str("DriveLetter");
                if (letter.Length == 1 && letter[0] != '\0' && p.Int("DiskNumber") is { } n) letterToDisk[letter] = n;
            }
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or TimeoutException or UnauthorizedAccessException)
        {
            Logging.Log.Warn("scan", $"disks not read: {ex.Message}");
            disks = [];
            letterToDisk.Clear();
            disksUnread = true;
        }

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        var volumes = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new Volume(d.RootDirectory.FullName, d.VolumeLabel, d.TotalSize, d.AvailableFreeSpace,
                letterToDisk.TryGetValue(d.Name[..1], out var n) ? n : null,
                string.Equals(d.RootDirectory.FullName, systemRoot, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return new StorageInfo(disks, volumes) { DisksUnread = disksUnread };
    }

    private static List<PhysicalDisk> ReadDisks(CatalogData catalog) =>
        Wmi.PhysicalDisks()
            .Select(r =>
            {
                var name = r.Str("FriendlyName");
                var model = r.Str("Model");
                return new PhysicalDisk(
                    r.Int("DeviceId") ?? -1,
                    name,
                    DiskCodes.Media(r.Int("MediaType")),
                    DiskCodes.Bus(r.Int("BusType")),
                    r.Long("Size") ?? 0,
                    DiskCodes.Health(r.Int("HealthStatus")),
                    catalog.Storage.IsSmr(model) || catalog.Storage.IsSmr(name))
                {
                    Model = model,
                    FirmwareVersion = r.Str("FirmwareVersion") is { Length: > 0 } firmware ? firmware : null,
                };
            })
            .ToList();
}

public static class NetworkProbe
{
    /// <summary>Real network cards only (<see cref="Actions.NicAdapters.IsPhysical"/>): a VPN or a virtual switch reported as Ethernet is not counted.</summary>
    public static List<NetworkAdapterInfo> Read()
    {
        var physical = Actions.NicAdapters.Enumerate(new SystemRegistryRoots(null), includeSynthetic: true)
            .Select(a => a.InterfaceGuid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet)
            .Where(n => physical.Contains(n.Id))
            .Select(n => new NetworkAdapterInfo(n.Name, n.Description,
                n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet",
                n.OperationalStatus == OperationalStatus.Up ? n.Speed : 0,
                n.OperationalStatus == OperationalStatus.Up))
            .ToList();
    }
}

public static partial class SoftwareProbe
{
    /// <param name="userSid">The signed-in user, whose OBS settings are read; null leaves the recording folders unknown.</param>
    public static SoftwareInfo Read(CatalogData catalog, string? userSid = null)
    {
        var antiCheats = new List<AntiCheatPresence>();
        foreach (var ac in catalog.AntiCheat.AntiCheats)
        {
            // Registration under Services, not running state (Vanguard On-Demand only loads while a Riot game runs).
            var found = ac.Services.Where(s => Reg.HklmKeyExists($@"SYSTEM\CurrentControlSet\Services\{s}")).ToList();
            if (found.Count > 0) antiCheats.Add(new AntiCheatPresence(ac.Id, ac.Name, found));
        }

        var launchers = new List<string>();
        var libraries = new List<string>();

        // Machine-wide keys only: under elevation HKCU may belong to another account.
        var steam = Reg.HklmString(@"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        if (steam is not null)
        {
            launchers.Add(GameLaunchers.Steam);
            libraries.AddRange(SteamLibraries(steam));
        }
        if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher")))
            launchers.Add(GameLaunchers.Epic);
        if (Reg.HklmKeyExists(GogGames.Key)) launchers.Add(GameLaunchers.Gog);
        if (Reg.HklmKeyExists(@"SYSTEM\CurrentControlSet\Services\GamingServices")) launchers.Add(GameLaunchers.Xbox);
        if (Reg.HklmKeyExists(@"SOFTWARE\WOW6432Node\Riot Games") || Reg.HklmKeyExists(@"SYSTEM\CurrentControlSet\Services\vgc")) launchers.Add(GameLaunchers.Riot);
        if (Reg.HklmKeyExists(@"SOFTWARE\WOW6432Node\Blizzard Entertainment\Battle.net")) launchers.Add(GameLaunchers.BattleNet);
        if (Reg.HklmKeyExists(@"SOFTWARE\Electronic Arts\EA Desktop")) launchers.Add(GameLaunchers.Ea);
        if (Reg.HklmKeyExists(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher")) launchers.Add(GameLaunchers.Ubisoft);
        if (Reg.HklmKeyExists(@"SOFTWARE\WOW6432Node\Rockstar Games\Launcher")) launchers.Add(GameLaunchers.Rockstar);

        var xbox = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).SelectMany(d => XboxLibraries(d.RootDirectory.FullName)).ToList();
        var steamLibraries = libraries.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var libs = steamLibraries.Concat(xbox).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var places = new GamePlaces(new SystemRegistryRoots(null), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), steamLibraries, xbox);
        var (games, folders) = GameLibrary.Read(places, catalog.Games);
        if (games.Any(g => g.Launcher == GameLaunchers.Minecraft)) launchers.Add(GameLaunchers.Minecraft);
        return new SoftwareInfo(antiCheats, launchers, libs)
        {
            Games = games,
            OtherGameFolders = folders.Where(f => !libs.Any(l => f.StartsWith(l.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase))).ToList(),
            RecordingFolders = RecordingFolders(userSid),
        };
    }

    private static IReadOnlyList<string>? RecordingFolders(string? userSid)
    {
        try
        {
            var profile = userSid is null ? null : Reg.HklmString($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{userSid}", "ProfileImagePath");
            return ObsRecording.Folders(profile is null ? null : Path.Combine(profile, @"AppData\Roaming"));
        }
        catch (Exception ex)
        {
            // Not worth the games and anti-cheats read before.
            Logging.Log.Warn("probe", $"OBS settings not readable: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The Xbox app's library folders on a drive. Its ".GamingRoot" marker in the drive root names them (after "RGBX" and
    /// their number, folder names relative to the root in UTF-16, separated by zeros); "XboxGames" is the default name. Only
    /// folders that exist are returned.
    /// </summary>
    public static IReadOnlyList<string> XboxLibraries(string driveRoot)
    {
        var marker = Path.Combine(driveRoot, ".GamingRoot");
        if (!File.Exists(marker)) return [];
        var found = new List<string>();
        try
        {
            var bytes = File.ReadAllBytes(marker);
            if (bytes.Length > 8 && bytes.Length < 64 * 1024 && bytes.AsSpan().StartsWith("RGBX"u8))
                foreach (var name in System.Text.Encoding.Unicode.GetString(bytes, 8, (bytes.Length - 8) & ~1).Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    var relative = name.Trim().TrimStart('\\');
                    if (relative.Length == 0 || relative.Contains(':') || relative.Contains("..", StringComparison.Ordinal) || relative.Any(char.IsControl)) continue;
                    var folder = Path.Combine(driveRoot, relative);
                    if (Directory.Exists(folder)) found.Add(folder);
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Logging.Log.Warn("probe", $"Xbox library marker {marker} not readable: {ex.Message}");
        }
        var standard = Path.Combine(driveRoot, "XboxGames");
        if (found.Count == 0 && Directory.Exists(standard)) found.Add(standard);
        return found;
    }

    /// <summary>
    /// A path on a local drive letter ("D:\SteamLibrary"). The library and install paths come from files standard users
    /// can write: a network share ("\\host\share") would make this elevated scan sign in to that host and wait for it,
    /// and a device or relative path is never a game folder.
    /// </summary>
    internal static bool IsLocalPath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/' && Path.IsPathFullyQualified(path);

    /// <summary><see cref="IsLocalPath"/> on a drive Windows reports as a local disk (not a network drive or an optical drive).</summary>
    internal static bool IsLocalFolder(string path)
    {
        if (!IsLocalPath(path)) return false;
        try
        {
            return new DriveInfo(path[..1]).DriveType is DriveType.Fixed or DriveType.Removable;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The Steam library folders from libraryfolders.vdf (the Steam folder itself without it); local folders only.</summary>
    internal static IReadOnlyList<string> SteamLibraries(string steamPath)
    {
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        List<string> paths;
        try
        {
            paths = File.Exists(vdf) ? VdfPathRegex().Matches(File.ReadAllText(vdf)).Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).ToList() : [steamPath];
        }
        catch (Exception)
        {
            paths = [steamPath];
        }
        return paths.Where(IsLocalFolder).ToList();
    }

    /// <summary>An appmanifest's installdir: one folder name under steamapps\common, never a path that leads elsewhere.</summary>
    internal static bool IsSingleFolderName(string dir) =>
        dir.Length > 0 && dir.Trim() is not ("." or "..") && dir.IndexOfAny(['\\', '/', ':']) < 0 && dir.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex VdfPathRegex();
}
