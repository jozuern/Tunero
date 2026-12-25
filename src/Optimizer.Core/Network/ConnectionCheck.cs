using System.Net;
using System.Net.Sockets;

namespace Optimizer.Core.Network;

/// <summary>The five places a connection passes, in this order.</summary>
public enum ConnectionPart { Adapter, Address, Router, Names, Web }

/// <summary>How one place did. A note is something odd that does not break the connection.</summary>
public enum PartState { Ok, Note, Problem, NotChecked }

/// <summary>What was found at a place; the window has a text for each, and an advice for each that ends the connection.</summary>
public enum ConnectionFinding
{
    /// <summary>A step before it already ended the connection.</summary>
    NotChecked,

    Cable, Wifi, OtherAdapter,
    /// <summary>There are adapters, and none is connected.</summary>
    NotConnected,
    /// <summary>Windows lists no network adapter: turned off, or without a driver.</summary>
    NoAdapter,

    HasAddress,
    /// <summary>The router gave no IPv4 address, and the connection works over IPv6.</summary>
    OnlyIpv6,
    /// <summary>No address, or the one Windows gives itself when no router answers (169.254).</summary>
    NoAddress,

    RouterReached,
    /// <summary>No answer from the router, and everything behind it answers: some routers never do.</summary>
    RouterSilent,
    /// <summary>No answer from the router, and nothing behind it either.</summary>
    RouterDead,
    /// <summary>The network names no router; that is so for some direct connections, and only a cause when nothing answers.</summary>
    NoRouter,
    /// <summary>The same with an address set by hand.</summary>
    FixedWithoutRouter,

    NamesFound,
    /// <summary>Names are found, but one of the DNS servers does not answer.</summary>
    SomeServersSilent,
    /// <summary>The DNS servers in use do not answer, and a public one does.</summary>
    ServersSilent,
    /// <summary>No DNS server is set at all.</summary>
    NoServers,
    /// <summary>The DNS servers answer, and Windows still finds no name.</summary>
    LookupFails,
    /// <summary>The router is there, and nothing behind it answers.</summary>
    LineDown,
    /// <summary>Windows finds no name, and a proxy server is set: it looks them up itself.</summary>
    NamesByProxy,

    WebReached,
    /// <summary>Pages open, only Microsoft's test address does not: Windows can say "No internet" then.</summary>
    OnlyTestBlocked,
    /// <summary>The network answers with a page of its own: a sign-in page as in a hotel.</summary>
    SignInPage,
    /// <summary>Pages open only without the proxy server set in Windows.</summary>
    ProxyFails,
    /// <summary>The proxy server asks for a sign-in: browsers do that, this check does not, so nothing behind it was tested.</summary>
    ProxySignIn,
    /// <summary>Everything before works, and no page opens.</summary>
    WebBlocked,
}

public enum AdapterKind { Cable, Wifi, Mobile, Virtual, Vpn }

/// <summary>One network adapter as Windows describes it now.</summary>
/// <param name="FixedAddress">Its address was set by hand (no DHCP).</param>
public sealed record ConnectionAdapter(AdapterKind Kind, bool Connected, IReadOnlyList<IPAddress> Addresses, IReadOnlyList<IPAddress> Routers,
    IReadOnlyList<IPAddress> DnsServers, bool FixedAddress = false);

/// <summary>What a test address answered: what it always answers, something else, nothing, or the proxy server on the way asked who is there.</summary>
public enum WebAnswer { Expected, Other, None, ProxySignIn }

/// <summary>An address whose only purpose is to tell whether the internet is reached.</summary>
/// <param name="Text">What the page starts with; null for one that answers "204 No Content".</param>
public sealed record WebTest(Uri Address, string? Text)
{
    /// <summary>An error page (a filter, a proxy) is no answer; a redirect or another page is one from the network itself.</summary>
    public WebAnswer Judge(int status, string body) => status switch
    {
        204 when Text is null => WebAnswer.Expected,
        200 when Text is not null && body.StartsWith(Text, StringComparison.Ordinal) => WebAnswer.Expected,
        >= 200 and < 400 or 511 => WebAnswer.Other,
        407 => WebAnswer.ProxySignIn,
        _ => WebAnswer.None,
    };
}

/// <summary>What the connection check asks of the PC and the network; tests answer with a made-up network.</summary>
public interface IConnectionProbe
{
    IReadOnlyList<ConnectionAdapter> Adapters();

    /// <summary>The router answers a ping, or at least says on the local network that it is there.</summary>
    Task<bool> ReachesAsync(IPAddress router, CancellationToken ct);

    /// <summary>Windows itself finds the name, asking its DNS servers and not its cache.</summary>
    Task<bool> LooksUpAsync(string name, CancellationToken ct);

    /// <summary>This DNS server answers a query for the name.</summary>
    Task<bool> AnswersAsync(IPAddress server, string name, CancellationToken ct);

    Task<WebAnswer> OpensAsync(WebTest test, bool withoutProxy, CancellationToken ct);

    /// <summary>The signed-in user has a proxy server or a setup script set in Windows.</summary>
    bool ProxySet();
}

/// <param name="Values">The addresses the text names (or <see cref="ConnectionCheck.InThisNetwork"/>); a public address of this PC is never among them.</param>
public sealed record PartResult(ConnectionPart Part, PartState State, ConnectionFinding Finding, IReadOnlyList<string> Values);

/// <param name="Parts">Always all five, in order.</param>
/// <param name="Cause">What ends the connection, or the check (<see cref="ConnectionFinding.ProxySignIn"/>); null when it works.</param>
/// <param name="VpnConnected">A VPN is connected: with a problem behind the router it is the first thing to turn off.</param>
/// <param name="AnsweringServer">The DNS server that answered where the ones in use did not: a public one, or else the router.</param>
public sealed record ConnectionReport(IReadOnlyList<PartResult> Parts, ConnectionFinding? Cause, bool VpnConnected, IPAddress? AnsweringServer)
{
    public PartResult this[ConnectionPart part] => Parts[(int)part];
}

/// <summary>
/// "Where does my connection break?": adapter, address, router, names (DNS) and a web page, one after another, up to the
/// first one that fails. It only reads and asks; nothing is changed. It contacts the router, the DNS servers in use and
/// Microsoft's test address; only when one of those fails also Mozilla's test address or the public DNS servers of
/// Cloudflare and Quad9, to tell a broken server from a dead line. It never signs in anywhere, not even at a proxy: the app
/// runs elevated and hands out no credentials. docs/PRIVACY.md lists what is contacted.
/// </summary>
public static class ConnectionCheck
{
    /// <summary>The address Windows itself asks to decide between "Internet access" and "No internet" (NCSI).</summary>
    public static readonly WebTest Microsoft = new(new Uri("http://www.msftconnecttest.com/connecttest.txt"), "Microsoft Connect Test");

    /// <summary>The address Firefox asks for the same purpose.</summary>
    public static readonly WebTest Mozilla = new(new Uri("http://firefox-portal-detection.com/generate_204"), null);

    /// <summary>Where Windows sends the browser when a network wants a sign-in first.</summary>
    public const string SignInAddress = "http://www.msftconnecttest.com/redirect";

    /// <summary>
    /// Stands in <see cref="PartResult.Values"/> for a server inside the home network whose address is a public one: over
    /// IPv6 its first half is that of every device there and names the line. The window has words for it.
    /// </summary>
    public const string InThisNetwork = "@network";

    /// <summary>Asked only when the DNS servers in use or both test addresses do not answer.</summary>
    public static readonly IReadOnlyList<IPAddress> PublicServers = [IPAddress.Parse("1.1.1.1"), IPAddress.Parse("9.9.9.9")];

    public static async Task<ConnectionReport> RunAsync(IConnectionProbe probe, IProgress<ConnectionPart>? progress = null, CancellationToken ct = default)
    {
        var parts = Enum.GetValues<ConnectionPart>().Select(p => new PartResult(p, PartState.NotChecked, ConnectionFinding.NotChecked, [])).ToArray();
        var vpn = false;
        IPAddress? answering = null;

        void Set(ConnectionPart part, PartState state, ConnectionFinding finding, params IEnumerable<string> values) =>
            parts[(int)part] = new PartResult(part, state, finding, [.. values]);
        ConnectionReport Works() => new(parts, null, vpn, null);
        ConnectionReport Breaks(ConnectionPart part, ConnectionFinding cause, params IEnumerable<string> values)
        {
            Set(part, PartState.Problem, cause, values);
            return new ConnectionReport(parts, cause, vpn, answering);
        }

        // ---------- adapter ----------
        progress?.Report(ConnectionPart.Adapter);
        var adapters = probe.Adapters();
        vpn = adapters.Any(a => a is { Connected: true, Kind: AdapterKind.Vpn });
        if (InUse(adapters) is not { } adapter)
            return Breaks(ConnectionPart.Adapter, adapters.Any(a => a.Kind is AdapterKind.Cable or AdapterKind.Wifi or AdapterKind.Mobile) ? ConnectionFinding.NotConnected : ConnectionFinding.NoAdapter);
        Set(ConnectionPart.Adapter, PartState.Ok, adapter.Kind switch
        {
            AdapterKind.Cable => ConnectionFinding.Cable,
            AdapterKind.Wifi => ConnectionFinding.Wifi,
            _ => ConnectionFinding.OtherAdapter,
        });

        // ---------- address ----------
        progress?.Report(ConnectionPart.Address);
        var usable = adapter.Addresses.Where(IsUsable).ToList();
        // A connection the PC dials itself on a modem (PPPoE) looks like a VPN and has the address; the adapter below it has none.
        var dialed = usable.Count == 0 && adapters.Any(a => a is { Connected: true, Kind: AdapterKind.Vpn } && a.Addresses.Any(IsUsable));
        if (usable.Count == 0 && !dialed) return Breaks(ConnectionPart.Address, ConnectionFinding.NoAddress);
        // It is no VPN to turn off: nothing would be left.
        if (dialed) vpn = false;
        // An IPv4 address Windows gave itself beside a real IPv6 one: the router's DHCP did not answer. Judged at the end.
        var selfGiven = !dialed && adapter.Addresses.Any(IsSelfGiven) && usable.All(a => a.AddressFamily == AddressFamily.InterNetworkV6);
        Set(ConnectionPart.Address, PartState.Ok, ConnectionFinding.HasAddress, usable.Where(IsPrivate).OrderBy(a => a.AddressFamily).Take(1).Select(Text));

        // ---------- router: whether its silence means anything shows behind it ----------
        progress?.Report(ConnectionPart.Router);
        ct.ThrowIfCancellationRequested();
        var routers = adapter.Routers.OrderBy(a => a.AddressFamily).ToList();
        var routerReached = routers.Count > 0 && (await Task.WhenAll(routers.Select(r => probe.ReachesAsync(r, ct)))).Any(ok => ok);
        var shownRouter = routers.Where(IsPrivate).Take(1).Select(Text).ToList();
        if (routerReached) Set(ConnectionPart.Router, PartState.Ok, ConnectionFinding.RouterReached, shownRouter);
        else if (routers.Count > 0) Set(ConnectionPart.Router, PartState.Note, ConnectionFinding.RouterSilent, shownRouter);
        else Set(ConnectionPart.Router, PartState.NotChecked, ConnectionFinding.NoRouter);

        // Nothing behind the router answers: the first place that is not right is the cause.
        ConnectionReport NothingBehind(ConnectionPart failed)
        {
            if (selfGiven || dialed) return Breaks(ConnectionPart.Address, ConnectionFinding.NoAddress);
            if (routerReached) return Breaks(failed, ConnectionFinding.LineDown);
            Set(failed, PartState.Problem, ConnectionFinding.LineDown);
            return Breaks(ConnectionPart.Router, routers.Count > 0 ? ConnectionFinding.RouterDead
                : adapter.FixedAddress ? ConnectionFinding.FixedWithoutRouter : ConnectionFinding.NoRouter, shownRouter);
        }

        // ---------- names ----------
        progress?.Report(ConnectionPart.Names);
        ct.ThrowIfCancellationRequested();
        var name = Microsoft.Address.Host;
        var connected = adapters.Where(a => a.Connected).ToList();
        var own = connected.SelectMany(a => a.Addresses).ToList();
        var inUse = DnsBenchmark.Usable(connected.SelectMany(a => a.DnsServers));
        // The IPv6 servers of a preset cannot answer in a network without IPv6: their silence says nothing, so they are not asked.
        var servers = inUse.Where(s => IsPrivate(s) || own.Any(a => ReachesInternet(a, s.AddressFamily))).ToList();
        if (servers.Count == 0) servers = [.. inUse];
        IEnumerable<string> Shown(IEnumerable<IPAddress> dns) => dns.Select(s => !IsPrivate(s) && own.Any(a => InSameNetwork(a, s)) ? InThisNetwork : Text(s)).Distinct();
        var asked = servers.Select(s => probe.AnswersAsync(s, name, ct)).ToList();
        var found = await probe.LooksUpAsync(name, ct);
        var answers = await Task.WhenAll(asked);
        var silent = servers.Where((_, i) => !answers[i]).ToList();

        async Task<IPAddress?> FirstAnswerAsync(IEnumerable<IPAddress> candidates)
        {
            var others = candidates.Except(servers).ToList();
            var replies = await Task.WhenAll(others.Select(s => probe.AnswersAsync(s, name, ct)));
            return others.Where((_, i) => replies[i]).FirstOrDefault();
        }

        WebAnswer? page = null;
        // Behind a proxy it is the proxy that looks names up, and a company's DNS servers may know none from outside.
        if (!found && probe.ProxySet()) page = await probe.OpensAsync(Microsoft, withoutProxy: false, ct);
        if (!found && page is null or WebAnswer.None)
        {
            if (silent.Count < servers.Count) return Breaks(ConnectionPart.Names, ConnectionFinding.LookupFails);
            // A network that lets only its own DNS server through (a hotel, a company) silences the public ones too. Its router
            // still answers: then the servers set on this PC are the cause, and not the line.
            answering = await FirstAnswerAsync(PublicServers) ?? await FirstAnswerAsync(routers);
            if (answering is null) return NothingBehind(ConnectionPart.Names);
            return servers.Count == 0 ? Breaks(ConnectionPart.Names, ConnectionFinding.NoServers) : Breaks(ConnectionPart.Names, ConnectionFinding.ServersSilent, Shown(servers));
        }
        if (!found) Set(ConnectionPart.Names, PartState.Note, ConnectionFinding.NamesByProxy);
        // All silent while Windows finds names: they are asked another way (DNS over HTTPS only), which is fine.
        else if (silent.Count > 0 && silent.Count < servers.Count) Set(ConnectionPart.Names, PartState.Note, ConnectionFinding.SomeServersSilent, Shown(silent));
        else Set(ConnectionPart.Names, PartState.Ok, ConnectionFinding.NamesFound, Shown(servers));

        // ---------- a web page ----------
        progress?.Report(ConnectionPart.Web);
        // Nothing was tested behind such a proxy, so nothing is called broken.
        ConnectionReport AsksWhoIsThere()
        {
            Set(ConnectionPart.Web, PartState.Note, ConnectionFinding.ProxySignIn);
            return new ConnectionReport(parts, ConnectionFinding.ProxySignIn, vpn, null);
        }
        var first = page ?? await probe.OpensAsync(Microsoft, withoutProxy: false, ct);
        if (first == WebAnswer.ProxySignIn) return AsksWhoIsThere();
        if (first == WebAnswer.Expected)
        {
            Set(ConnectionPart.Web, PartState.Ok, ConnectionFinding.WebReached);
        }
        else
        {
            var second = await probe.OpensAsync(Mozilla, withoutProxy: false, ct);
            if (second == WebAnswer.ProxySignIn) return AsksWhoIsThere();
            if (second != WebAnswer.Expected)
            {
                if (first == WebAnswer.Other || second == WebAnswer.Other) return Breaks(ConnectionPart.Web, ConnectionFinding.SignInPage);
                if (probe.ProxySet() && await probe.OpensAsync(Microsoft, withoutProxy: true, ct) == WebAnswer.Expected)
                    return Breaks(ConnectionPart.Web, ConnectionFinding.ProxyFails);
                // The names can come from the router's memory while the line behind it is down.
                var lineUp = servers.Where((s, i) => answers[i] && !IsPrivate(s)).Any() || await FirstAnswerAsync(PublicServers) is not null;
                return lineUp ? Breaks(ConnectionPart.Web, ConnectionFinding.WebBlocked) : NothingBehind(ConnectionPart.Web);
            }
            Set(ConnectionPart.Web, PartState.Note, ConnectionFinding.OnlyTestBlocked);
        }
        if (selfGiven) Set(ConnectionPart.Address, PartState.Note, ConnectionFinding.OnlyIpv6);
        return Works();
    }

    /// <summary>
    /// The adapter the internet comes over: connected, no VPN (that runs over another one), one with a router first, then
    /// cable before Wi-Fi. A virtual switch of this PC counts only with a router: then the real adapter is behind it.
    /// </summary>
    internal static ConnectionAdapter? InUse(IReadOnlyList<ConnectionAdapter> adapters) =>
        adapters.Where(a => a.Connected && a.Kind != AdapterKind.Vpn && (a.Kind != AdapterKind.Virtual || a.Routers.Count > 0))
            .OrderBy(a => a.Routers.Count > 0 ? 0 : 1).ThenBy(a => a.Kind).FirstOrDefault();

    /// <summary>169.254.x.x: Windows gives it to itself when no router answers.</summary>
    private static bool IsSelfGiven(IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && a.GetAddressBytes() is [169, 254, ..];

    private static bool IsUsable(IPAddress a) =>
        !IsSelfGiven(a) && !IPAddress.IsLoopback(a) && !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any) && !a.IsIPv6LinkLocal && !a.IsIPv6SiteLocal;

    /// <summary>An address inside the home network: private IPv4 ranges, link-local or unique-local IPv6. Nobody outside can use it.</summary>
    public static bool IsPrivate(IPAddress a)
    {
        if (a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal || a.IsIPv6SiteLocal) return true;
        return a.AddressFamily == AddressFamily.InterNetwork && a.GetAddressBytes() is [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..];
    }

    /// <summary>The PC's address <paramref name="a"/> leads to the internet in this family: over IPv4 also a private one, which the router translates.</summary>
    private static bool ReachesInternet(IPAddress a, AddressFamily family) =>
        a.AddressFamily == family && IsUsable(a) && (family == AddressFamily.InterNetwork || !IsPrivate(a));

    /// <summary>The first 56 bits, the block a line usually gets: the PC's own subnet, and a second one of the same router.</summary>
    private static bool InSameNetwork(IPAddress a, IPAddress b) =>
        a.AddressFamily == AddressFamily.InterNetworkV6 && b.AddressFamily == AddressFamily.InterNetworkV6 && a.GetAddressBytes().AsSpan(0, 7).SequenceEqual(b.GetAddressBytes().AsSpan(0, 7));

    /// <summary>Without the number of the adapter Windows adds to a link-local address (fe80::1%12).</summary>
    private static string Text(IPAddress a) => a.ToString().Split('%')[0];
}
