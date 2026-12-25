using System.Net;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Network;

/// <summary>What the DNS presets of the catalog mean beside the servers a PC really asks.</summary>
public static class DnsPresets
{
    /// <summary>The servers a preset sets, IPv4 and IPv6; empty for "automatic".</summary>
    public static IReadOnlyList<IPAddress> ServersOf(TweakDefinition preset) =>
        preset.Actions.OfType<DnsServersAction>().Where(a => a.Servers != "dhcp").SelectMany(a => a.Servers.Split(',')).Select(IPAddress.Parse).ToList();

    /// <summary>
    /// The servers in use that are not the preset's: Windows can still send lookups there. They come from an adapter the
    /// preset does not cover (a VPN, one connected later), from the DNS setting of one network, or over IPv6 where a preset
    /// was set before it covered that. Empty for "automatic", which has no servers of its own.
    /// </summary>
    public static IReadOnlyList<IPAddress> OthersInUse(TweakDefinition preset, IReadOnlyList<IPAddress> inUse)
    {
        var own = ServersOf(preset);
        return own.Count == 0 ? [] : inUse.Where(s => !own.Contains(s)).ToList();
    }
}
