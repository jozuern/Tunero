using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Optimizer.Core.Actions;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Network;

/// <summary>
/// The connection check's questions to the real PC and network. Every wait is short: a check of a dead connection ends
/// within half a minute. It sends no more than it must, no program name and nothing about the PC.
/// </summary>
public sealed class SystemConnectionProbe(IRegistryRoots registry) : IConnectionProbe
{
    private static readonly TimeSpan PingTime = TimeSpan.FromSeconds(1), NeighborTime = TimeSpan.FromSeconds(3), LookupTime = TimeSpan.FromSeconds(6),
        QueryTime = TimeSpan.FromSeconds(1.5), ConnectTime = TimeSpan.FromSeconds(5), PageTime = TimeSpan.FromSeconds(8);

    /// <summary>The most of a page that is read: both test pages are shorter.</summary>
    private const int PageBytes = 256;

    public IReadOnlyList<ConnectionAdapter> Adapters()
    {
        var physical = NicAdapters.Enumerate(registry, includeSynthetic: true).Select(a => a.InterfaceGuid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var adapters = new List<ConnectionAdapter>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (KindOf(n.NetworkInterfaceType, n.Description, physical.Contains(n.Id)) is not { } kind) continue;
            var ip = n.GetIPProperties();
            adapters.Add(new ConnectionAdapter(kind, n.OperationalStatus == OperationalStatus.Up,
                ip.UnicastAddresses.Select(a => a.Address).ToList(),
                ip.GatewayAddresses.Select(g => g.Address).Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)).ToList(),
                ip.DnsAddresses.ToList(), IsFixed(ip)));
        }
        return adapters;
    }

    /// <summary>Null for what is no way out of the PC: the loopback adapter and Windows' IPv6 tunnels (Teredo, ISATAP, 6to4).</summary>
    internal static AdapterKind? KindOf(NetworkInterfaceType type, string description, bool physical)
    {
        if (type == NetworkInterfaceType.Loopback) return null;
        if (physical)
            return type switch
            {
                NetworkInterfaceType.Wireless80211 => AdapterKind.Wifi,
                NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => AdapterKind.Mobile,
                _ => AdapterKind.Cable,
            };
        // 53: IF_TYPE_PROP_VIRTUAL, the type of WireGuard's and most providers' adapters. OpenVPN's older ones call themselves Ethernet.
        if (type == NetworkInterfaceType.Ppp || (int)type == 53 || VpnNames.Any(v => description.Contains(v, StringComparison.OrdinalIgnoreCase))) return AdapterKind.Vpn;
        return type == NetworkInterfaceType.Tunnel ? null : AdapterKind.Virtual;
    }

    private static readonly string[] VpnNames = ["VPN", "TAP-Windows", "WireGuard", "Wintun"];

    private static bool IsFixed(IPInterfaceProperties ip)
    {
        try
        {
            return ip.GetIPv4Properties() is { IsDhcpEnabled: false };
        }
        catch (NetworkInformationException)
        {
            return false;   // no IPv4 on this adapter
        }
    }

    public async Task<bool> ReachesAsync(IPAddress router, CancellationToken ct)
    {
        using var ping = new Ping();
        for (var i = 0; i < 2; i++)
        {
            try
            {
                if ((await ping.SendPingAsync(router, PingTime, cancellationToken: ct)).Status == IPStatus.Success) return true;
            }
            catch (PingException)
            {
                // No way there at all, or a policy forbids it: the neighbor question below decides.
            }
        }
        // A router that ignores pings still has to say which device it is, or nothing could be sent to it.
        if (router.AddressFamily != AddressFamily.InterNetwork) return false;
        try
        {
            return await Task.Run(() => IsNeighbor(router), ct).WaitAsync(NeighborTime, ct);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private static bool IsNeighbor(IPAddress address)
    {
        var hardware = new byte[8];
        var length = (uint)hardware.Length;
        return Native.SendARP(BitConverter.ToUInt32(address.GetAddressBytes()), 0, hardware, ref length) == 0 && length > 0;
    }

    public async Task<bool> LooksUpAsync(string name, CancellationToken ct)
    {
        try
        {
            return await Task.Run(() =>
            {
                var status = Native.DnsQuery(name, Native.DnsTypeA, Native.DnsQueryBypassCache, IntPtr.Zero, out var records, IntPtr.Zero);
                if (records != IntPtr.Zero) Native.DnsFree(records, Native.DnsFreeRecordList);
                return IsAnswer(status);
            }, ct).WaitAsync(LookupTime, ct);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>"There is no such name" is an answer too: a filter for ads gives it for Microsoft's test address, and other names work.</summary>
    internal static bool IsAnswer(int dnsStatus) => dnsStatus is 0 or Native.DnsErrorRcodeNameError or Native.DnsInfoNoRecords;

    public async Task<bool> AnswersAsync(IPAddress server, string name, CancellationToken ct)
    {
        // Twice: a single small packet can get lost on a working line.
        for (var i = 0; i < 2; i++)
            if (await DnsBenchmark.AnswersAsync(server, name, QueryTime, ct)) return true;
        return false;
    }

    public async Task<WebAnswer> OpensAsync(WebTest test, bool withoutProxy, CancellationToken ct)
    {
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = !withoutProxy, ConnectCallback = ConnectAsync };
        using var http = new HttpClient(handler) { Timeout = PageTime };
        try
        {
            using var response = await http.GetAsync(test.Address, HttpCompletionOption.ResponseHeadersRead, ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(PageTime);
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            var bytes = new byte[PageBytes];
            var read = await body.ReadAtLeastAsync(bytes, PageBytes, throwOnEndOfStream: false, limit.Token);
            return test.Judge((int)response.StatusCode, Encoding.UTF8.GetString(bytes, 0, read));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return WebAnswer.None;
        }
    }

    /// <summary>
    /// Connects over IPv4 and IPv6 at the same time, as browsers do: where IPv6 is set up and broken, trying it first would
    /// wait until the check gave up, while the user's browser opens every page.
    /// </summary>
    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ConnectTime);
        var tries = addresses.GroupBy(a => a.AddressFamily).Select(g => OpenAsync(g.First(), context.DnsEndPoint.Port, limit.Token)).ToList();
        Exception error = new SocketException((int)SocketError.HostNotFound);
        while (tries.Count > 0)
        {
            var done = await Task.WhenAny(tries);
            tries.Remove(done);
            try
            {
                var socket = await done;
                await limit.CancelAsync();
                foreach (var late in tries) _ = CloseLateAsync(late);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                error = ex;
            }
        }
        ct.ThrowIfCancellationRequested();
        throw new HttpRequestException("no address of the test page could be reached", error);
    }

    private static async Task<Socket> OpenAsync(IPAddress address, int port, CancellationToken ct)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(address, port, ct);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task CloseLateAsync(Task<Socket> attempt)
    {
        try
        {
            (await attempt).Dispose();
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            // Cancelled or refused, as expected of the slower one.
        }
    }

    public bool ProxySet() => ProxySet(registry);

    internal static bool ProxySet(IRegistryRoots registry)
    {
        try
        {
            using var key = registry.Open(Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: false);
            return key is not null && ((key.GetValue("ProxyEnable") is 1 && key.GetValue("ProxyServer") is string { Length: > 0 }) || key.GetValue("AutoConfigURL") is string { Length: > 0 });
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;   // the signed-in user is not known, or their settings cannot be read
        }
    }
}
