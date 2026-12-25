using System.Security;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Network;

/// <summary>A network drive that Windows connects again at every sign-in: its letter ("Z:") and the path of its server.</summary>
public sealed record NetworkDrive(string Letter, string Path);

/// <summary>
/// The signed-in user's network drives. Windows keeps a drive letter for the session it was connected in, so programs run
/// as administrator (this app is one) do not see it, unless EnableLinkedConnections adds it to both sessions.
/// </summary>
public static class NetworkDrives
{
    /// <summary>The catalog tweak that sets EnableLinkedConnections.</summary>
    public const string TweakId = "network.linkedConnections";

    private const string Policies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    /// <summary>The user's network drives by letter; empty when there are none or the user's settings cannot be read. Asks no server.</summary>
    public static IReadOnlyList<NetworkDrive> Of(IRegistryRoots registry)
    {
        try
        {
            using var key = registry.Open(Hive.User, "Network", writable: false);
            var drives = new List<NetworkDrive>();
            foreach (var letter in key?.GetSubKeyNames() ?? [])
            {
                if (letter.Length != 1 || !char.IsAsciiLetter(letter[0])) continue;
                using var drive = key!.OpenSubKey(letter);
                if (drive?.GetValue("RemotePath") is string { Length: > 0 } path) drives.Add(new NetworkDrive($"{char.ToUpperInvariant(letter[0])}:", path));
            }
            return [.. drives.OrderBy(d => d.Letter, StringComparer.Ordinal)];
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SecurityException)
        {
            return [];
        }
    }

    /// <summary>Windows is set to show the drive letters to programs run as administrator too (after the restart that follows the change).</summary>
    public static bool AreLinked(IRegistryRoots registry)
    {
        try
        {
            using var key = registry.Open(Hive.Machine, Policies, writable: false);
            return key?.GetValue("EnableLinkedConnections") is int and not 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }
}
