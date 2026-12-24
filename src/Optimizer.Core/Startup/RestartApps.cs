using Optimizer.Core.Actions;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Startup;

/// <summary>
/// "Automatically save my restartable apps and restart them when I sign back in" (Settings > Accounts > Sign-in options):
/// with it, Windows opens apps again that were open before a restart, also ones without a startup entry. Off unless the
/// user turned it on. Tunero only reads it: the setting has its own switch in Windows, and the value behind it is not
/// documented by Microsoft.
/// </summary>
public static class RestartApps
{
    /// <summary>The page of Windows Settings with the switch.</summary>
    public const string SettingsPage = "ms-settings:signinoptions";

    /// <summary>True when the signed-in user has it on; false also when it cannot be read.</summary>
    public static bool IsOn(IRegistryRoots registry)
    {
        try
        {
            using var key = registry.Open(Hive.User, StartupScanner.Winlogon, writable: false);
            return key?.GetValue("RestartApps") is 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
