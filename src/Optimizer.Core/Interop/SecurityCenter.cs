using System.Runtime.InteropServices;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Interop;

/// <summary>Windows Security Center (wscapi.dll), read-only: how healthy each kind of protection is, whichever product provides it.</summary>
public static class SecurityCenter
{
    [DllImport("wscapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WscGetSecurityProviderHealth(uint providers, out int health);

    // WSC_SECURITY_PROVIDER
    private const uint Firewall = 0x1, UpdateSettings = 0x2, Antivirus = 0x4, UserAccountControl = 0x20;

    /// <summary>One question per kind: asked for several at once, Windows only answers with the worst of them.</summary>
    public static SecurityHealth Read() => new(Ask(Antivirus), Ask(Firewall), Ask(UserAccountControl), Ask(UpdateSettings));

    private static ProviderHealth Ask(uint provider) => From(WscGetSecurityProviderHealth(provider, out var health), health);

    /// <summary>
    /// S_FALSE is no failure code: it says that the Security Center service does not run, and the health is then always
    /// "poor". That is unknown, not a PC without protection.
    /// </summary>
    internal static ProviderHealth From(int result, int health) => (result, health) switch
    {
        (0, 0) => ProviderHealth.Good,
        (0, 1) => ProviderHealth.NotMonitored,
        (0, 2) => ProviderHealth.Poor,
        (0, 3) => ProviderHealth.Snooze,
        _ => ProviderHealth.Unknown,
    };
}
