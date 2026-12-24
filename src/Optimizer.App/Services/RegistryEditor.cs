using System.IO;
using Microsoft.Win32;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

/// <summary>
/// Opens the Registry Editor of Windows at a key. It has no switch for that: it starts where it was closed, which it keeps
/// in LastKey of the account it runs as, so that is written first. Nothing in the registry is changed by it.
/// </summary>
public static class RegistryEditor
{
    private const string Remembered = @"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit";

    /// <summary>The key the first registry action of <paramref name="t"/> writes to; null for a tweak without one.</summary>
    public static (Hive Hive, string Path)? KeyOf(TweakDefinition t) => t.Actions.Select(a => a switch
    {
        RegistryAction { Hive: Hive.Machine or Hive.User } r => (r.Hive, r.Path),
        RegistryBitsAction { Hive: Hive.Machine or Hive.User } b => (b.Hive, b.Path),
        RegistryBinaryBitsAction { Hive: Hive.Machine or Hive.User } b => (b.Hive, b.Path),
        RegistryTokenAction { Hive: Hive.Machine or Hive.User } k => (k.Hive, k.Path),
        _ => ((Hive, string)?)null,
    }).FirstOrDefault(k => k is not null);

    /// <summary>
    /// The address as the Registry Editor writes it: the key itself, or while it does not exist yet the closest one above it.
    /// </summary>
    /// <param name="root">What the editor calls the top of its tree ("Computer").</param>
    /// <param name="userSid">The account whose settings are meant when this app runs as another one; null for its own.</param>
    internal static string Address(string root, Hive hive, string path, string? userSid, Func<string, bool> exists)
    {
        var top = hive == Hive.Machine ? "HKEY_LOCAL_MACHINE" : userSid is null ? "HKEY_CURRENT_USER" : $@"HKEY_USERS\{userSid}";
        var key = path.Trim('\\');
        while (key.Length > 0 && !exists(key)) key = key[..Math.Max(key.LastIndexOf('\\'), 0)];
        return key.Length == 0 ? $@"{root}\{top}" : $@"{root}\{top}\{key}";
    }

    /// <summary>False when the editor could not be started (this app without administrator rights, or a policy).</summary>
    public static bool Open(IRegistryRoots registry, ElevationInfo? elevation, Hive hive, string path)
    {
        try
        {
            bool Exists(string key)
            {
                using var k = registry.Open(hive, key, writable: false);
                return k is not null;
            }
            // This process's own account, which the editor runs as too: not the signed-in user's hive.
            using (var last = Registry.CurrentUser.CreateSubKey(Remembered, writable: true))
            {
                var root = (last.GetValue("LastKey") as string)?.Split('\\')[0] is { Length: > 0 } named && !named.StartsWith("HKEY", StringComparison.Ordinal) ? named : "Computer";
                last.SetValue("LastKey", Address(root, hive, path, elevation is { UserMismatch: true } ? elevation.SessionUserSid : null, Exists));
            }
            // /m: an editor that is already open keeps its place.
            ProcessLauncher.StartDetached(ProcessLauncher.Info(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe"), "/m", hidden: false));
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("ui", $"the Registry Editor did not open: {ex.Message}");
            return false;
        }
    }
}
