using System.Management;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Backup;

public interface IRestorePoints
{
    /// <summary>System Protection on the system drive: true/false, null = unknown.</summary>
    bool? IsEnabled();

    /// <summary>Turns System Protection on for the system drive with a size cap.</summary>
    void Enable(int maxPercent = 5);

    Task<bool> CreateAsync(string description);
}

/// <summary>
/// System Restore via WMI (root\default:SystemRestore). Restore points are the secondary safety net; the JSON backup is
/// primary. The 24 h creation limit is lifted by the hidden tweak "system.restorePointFrequency".
/// </summary>
public sealed class RestorePointService(IProcessRunner processes) : IRestorePoints
{
    public bool? IsEnabled()
    {
        if (Reg.HklmInt(@"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR") == 1) return false;
        bool? on = null;
        try
        {
            var cfg = Hardware.Wmi.Query("SELECT RPSessionInterval FROM SystemRestoreConfig", @"root\default").FirstOrDefault();
            if (cfg is not null) on = Hardware.Wmi.Int(cfg, "RPSessionInterval") is > 0;
        }
        catch (Exception ex)
        {
            Log.Warn("restore", $"SystemRestoreConfig unavailable: {ex.Message}");
        }
        on ??= Reg.HklmInt(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval") is { } v ? v > 0 : null;
        if (on != true) return on;
        // RPSessionInterval is 1 when protection is on for any drive: with D: alone, a restore point covered only D: (VM,
        // 2026-12-17). The protected volumes decide, where Windows lists them.
        var letter = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\', ':');
        return ProtectsSystemDrive(Reg.HklmValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients", SystemRestoreClient) as string[], SystemVolume(letter), letter) ?? true;
    }

    /// <summary>System Restore's entry in the System Protection client list: the volumes it protects.</summary>
    private const string SystemRestoreClient = "{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}";

    /// <summary>
    /// Whether the protected volumes include the system drive. Entries read "\\?\Volume{guid}\:(C%3A)", with a label
    /// before the bracket on some drives ("...:RPD (D%3A)"). Null when Windows lists none (unknown, not off).
    /// </summary>
    public static bool? ProtectsSystemDrive(string[]? clients, string? systemVolume, string systemLetter)
    {
        if (clients is not { Length: > 0 }) return null;
        return clients.Any(c => systemVolume is { Length: > 0 } && c.StartsWith(systemVolume, StringComparison.OrdinalIgnoreCase)
            || c.EndsWith($"({systemLetter}%3A)", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The system drive's volume name ("\\?\Volume{guid}\"); null when WMI does not answer.</summary>
    private static string? SystemVolume(string letter)
    {
        try
        {
            return Hardware.Wmi.Query($"SELECT DeviceID FROM Win32_Volume WHERE DriveLetter = '{letter}:'").Select(r => Hardware.Wmi.Str(r, "DeviceID")).FirstOrDefault(s => s.Length > 0);
        }
        catch (Exception ex)
        {
            Log.Warn("restore", $"Win32_Volume unavailable: {ex.Message}");
            return null;
        }
    }

    public void Enable(int maxPercent = 5)
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        using var cls = new ManagementClass(new ManagementScope(@"root\default"), new ManagementPath("SystemRestore"), null);
        var result = cls.InvokeMethod("Enable", [drive + "\\"]);
        Log.Info("restore", "enable system protection", new { drive, result });
        if (KeepsLimit(StorageLimit(drive), maxPercent))
        {
            Log.Info("restore", "the space for restore points is large enough and stays as it is");
            return;
        }
        processes.Run("vssadmin.exe", $"resize shadowstorage /for={drive} /on={drive} /maxsize={maxPercent}%");
    }

    /// <summary>
    /// The space for restore points is shared with point-in-time restore, and lowering its limit deletes copies the user may
    /// still need: a limit that is already as high stays. Unknown: it is set, as on a PC that never had one.
    /// </summary>
    internal static bool KeepsLimit((ulong Limit, ulong Drive)? storage, int maxPercent) =>
        storage is { Drive: > 0 } s && s.Limit / (double)s.Drive * 100 >= maxPercent;

    /// <summary>The limit and the size of the drive in bytes; null when Windows has none for it or does not say.</summary>
    private static (ulong Limit, ulong Drive)? StorageLimit(string drive)
    {
        try
        {
            var volume = Hardware.Wmi.Query($"SELECT DeviceID, Capacity FROM Win32_Volume WHERE DriveLetter = '{drive}'").FirstOrDefault();
            // The association names the volume by its WMI path, in which every backslash is doubled.
            if (volume is null || Hardware.Wmi.Str(volume, "DeviceID") is not { Length: > 0 } id || !ulong.TryParse(Hardware.Wmi.Str(volume, "Capacity"), out var size)) return null;
            var storage = Hardware.Wmi.Query("SELECT Volume, MaxSpace FROM Win32_ShadowStorage")
                .FirstOrDefault(r => Hardware.Wmi.Str(r, "Volume").Contains(id.Replace(@"\", @"\\"), StringComparison.OrdinalIgnoreCase));
            return storage is not null && ulong.TryParse(Hardware.Wmi.Str(storage, "MaxSpace"), out var limit) ? (limit, size) : null;
        }
        catch (Exception ex)
        {
            Log.Warn("restore", $"the space for restore points is unknown: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Windows makes a new restore point only when the newest one is older than SystemRestorePointCreationFrequency
    /// minutes (1440 when the value is not set, 0 = always); within that time it skips the request and still reports
    /// success. The engine would take that for a restore point made for this change, so the limit is checked first.
    /// (The new point shows in the list only some seconds after the call, so it cannot be checked afterwards.)
    /// </summary>
    public Task<bool> CreateAsync(string description) => Task.Run(() =>
    {
        try
        {
            if (WithinCreationLimit() is { } newest)
            {
                Log.Warn("restore", $"no new restore point: Windows makes one only after the creation limit, and the newest is from {newest:yyyy-MM-dd HH:mm}");
                return false;
            }
            using var cls = new ManagementClass(new ManagementScope(@"root\default"), new ManagementPath("SystemRestore"), null);
            // 12 = MODIFY_SETTINGS, 100 = BEGIN_SYSTEM_CHANGE
            var result = cls.InvokeMethod("CreateRestorePoint", [description, 12u, 100u]);
            var ok = Convert.ToUInt32(result) == 0;
            Log.Info("restore", "create restore point", new { description, result });
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("restore", "restore point failed", ex);
            return false;
        }
    });

    /// <summary>The time of the newest restore point when Windows would skip a new one now; null when it would not (or that is unknown).</summary>
    private static DateTime? WithinCreationLimit()
    {
        var minutes = Reg.HklmInt(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "SystemRestorePointCreationFrequency") ?? 1440;
        if (minutes <= 0) return null;
        try
        {
            var newest = Hardware.Wmi.Query("SELECT CreationTime FROM SystemRestore", @"root\default")
                .Select(r => Hardware.Wmi.Str(r, "CreationTime")).Where(t => t.Length > 0).Select(ManagementDateTimeConverter.ToDateTime).DefaultIfEmpty(DateTime.MinValue).Max();
            return DateTime.Now - newest < TimeSpan.FromMinutes(minutes) ? newest : null;
        }
        catch (Exception ex)
        {
            Log.Warn("restore", $"restore points not listed: {ex.Message}");
            return null;
        }
    }
}
