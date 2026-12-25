using System.Net;
using System.Net.NetworkInformation;
using Optimizer.Core.Actions;
using Optimizer.Core.Network;

namespace Optimizer.Core.Tests;

/// <summary>Where the connection check says a connection breaks, on made-up networks (<see cref="FakeConnection"/>), and what it contacts to find out.</summary>
public class ConnectionCheckTests
{
    private const string TestName = "www.msftconnecttest.com";
    private const string MicrosoftPage = "open http://www.msftconnecttest.com/connecttest.txt", MozillaPage = "open http://firefox-portal-detection.com/generate_204";

    private static string States(ConnectionReport r) => string.Concat(r.Parts.Select(p => p.State switch
    {
        PartState.Ok => '+',
        PartState.Note => '!',
        PartState.Problem => 'X',
        _ => '-',
    }));

    /// <summary>A working connection: all five in order, and only the router, its DNS and Microsoft's test address were asked.</summary>
    [Fact]
    public async Task AWorkingConnectionContactsOnlyWindowsOwnTest()
    {
        var net = new FakeConnection();
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Null(r.Cause);
        Assert.Equal("+++++", States(r));
        Assert.Equal([ConnectionFinding.Wifi, ConnectionFinding.HasAddress, ConnectionFinding.RouterReached, ConnectionFinding.NamesFound, ConnectionFinding.WebReached],
            r.Parts.Select(p => p.Finding));
        Assert.Equal([FakeConnection.Own, FakeConnection.Router, FakeConnection.Router], r.Parts.SelectMany(p => p.Values));
        Assert.Equal([$"ping {FakeConnection.Router}", $"dns {FakeConnection.Router} {TestName}", $"lookup {TestName}", MicrosoftPage], net.Asked);
    }

    [Fact]
    public async Task WithoutAConnectedAdapterNothingIsAsked()
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Cable, connected: false, "", "", ""), FakeConnection.Adapter(AdapterKind.Wifi, connected: false, "", "", "")] };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.NotConnected, "X----"), (r.Cause, States(r)));
        Assert.Empty(net.Asked);

        // A virtual switch of this PC, a VPN without a network under it: still not connected.
        net.Devices = [FakeConnection.Adapter(AdapterKind.Virtual, addresses: "172.20.0.1", routers: "", dns: "")];
        Assert.Equal(ConnectionFinding.NoAdapter, (await ConnectionCheck.RunAsync(net)).Cause);
        net.Devices = [];
        Assert.Equal(ConnectionFinding.NoAdapter, (await ConnectionCheck.RunAsync(net)).Cause);
    }

    [Theory]
    [InlineData("169.254.10.20 fe80::5%7")]
    [InlineData("fe80::5%7")]
    [InlineData("")]
    public async Task TheAddressWindowsGivesItselfIsNone(string addresses)
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Cable, addresses: addresses, routers: "", dns: "")] };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.NoAddress, "+X---"), (r.Cause, States(r)));
        Assert.Empty(net.Asked);
    }

    /// <summary>Some routers never answer: with everything behind it working that is a note, not a problem.</summary>
    [Fact]
    public async Task ASilentRouterIsNoProblemWhileTheRestWorks()
    {
        var net = new FakeConnection();
        net.Silent.Add(FakeConnection.Router);
        net.WindowsFindsNames = true;
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Null(r.Cause);
        Assert.Equal("++!++", States(r));
        Assert.Equal(ConnectionFinding.RouterSilent, r[ConnectionPart.Router].Finding);
    }

    [Fact]
    public async Task ASilentRouterWithNothingBehindItIsTheCause()
    {
        var net = new FakeConnection { LineDown = true };
        net.Silent.Add(FakeConnection.Router);
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.RouterDead, "++XX-"), (r.Cause, States(r)));
        Assert.Equal([FakeConnection.Router], r[ConnectionPart.Router].Values);
    }

    /// <summary>The router is there and nothing behind it answers, neither its DNS nor the public servers.</summary>
    [Fact]
    public async Task ADeadLineIsNotTheDnsServersFault()
    {
        var net = new FakeConnection { LineDown = true, WindowsFindsNames = false, Devices = [FakeConnection.Adapter(AdapterKind.Cable, dns: "8.8.8.8 8.8.4.4")] };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.LineDown, "+++X-"), (r.Cause, States(r)));
        Assert.Null(r.AnsweringServer);
        Assert.Contains($"dns 1.1.1.1 {TestName}", net.Asked);
        Assert.Contains($"dns 9.9.9.9 {TestName}", net.Asked);
        Assert.DoesNotContain(MicrosoftPage, net.Asked);
    }

    /// <summary>The router's own memory still knows the name, and no page opens: the line behind it is down.</summary>
    [Fact]
    public async Task ANameFromTheRoutersMemoryDoesNotHideADeadLine()
    {
        var net = new FakeConnection { LineDown = true };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.LineDown, "++++X"), (r.Cause, States(r)));
    }

    /// <summary>The servers in use are dead and a public one answers: that is the cause, and the report names the one that works.</summary>
    [Fact]
    public async Task DeadDnsServersAreFound()
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Cable, dns: "1.1.1.1 192.0.2.53")] };
        net.Silent.UnionWith(["1.1.1.1", "192.0.2.53"]);
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.ServersSilent, "+++X-"), (r.Cause, States(r)));
        Assert.Equal(["1.1.1.1", "192.0.2.53"], r[ConnectionPart.Names].Values);
        Assert.Equal("9.9.9.9", r.AnsweringServer?.ToString());
        // A server already asked is not asked again as a public one.
        Assert.Single(net.Asked, a => a.StartsWith("dns 1.1.1.1", StringComparison.Ordinal));

        // Windows lists fec0 addresses while it knows no server.
        net.Devices = [FakeConnection.Adapter(AdapterKind.Cable, dns: "fec0:0:0:ffff::1")];
        net.WindowsFindsNames = false;
        Assert.Equal(ConnectionFinding.NoServers, (await ConnectionCheck.RunAsync(net)).Cause);
    }

    [Fact]
    public async Task OneDeadDnsServerIsANote()
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Cable, dns: "192.168.1.1 192.0.2.53")] };
        net.Silent.Add("192.0.2.53");
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Null(r.Cause);
        Assert.Equal("+++!+", States(r));
        Assert.Equal(["192.0.2.53"], r[ConnectionPart.Names].Values);
    }

    /// <summary>No plain DNS answers at all, and Windows finds names: it asks another way (DNS over HTTPS only).</summary>
    [Fact]
    public async Task EncryptedDnsOnlyIsFine()
    {
        var net = new FakeConnection { WindowsFindsNames = true };
        net.Silent.Add(FakeConnection.Router);
        Assert.Equal(PartState.Ok, (await ConnectionCheck.RunAsync(net))[ConnectionPart.Names].State);
    }

    [Fact]
    public async Task ServersThatAnswerWithoutWindowsFindingANamePointAtWindows()
    {
        var net = new FakeConnection { WindowsFindsNames = false };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((ConnectionFinding.LookupFails, "+++X-"), (r.Cause, States(r)));
        Assert.DoesNotContain(net.Asked, a => a.StartsWith("dns 1.1.1.1", StringComparison.Ordinal));
    }

    /// <summary>Hotel and train networks answer every page with their own: that is no broken connection.</summary>
    [Theory]
    [InlineData(WebAnswer.Other, WebAnswer.Other)]
    [InlineData(WebAnswer.Other, WebAnswer.None)]
    [InlineData(WebAnswer.None, WebAnswer.Other)]
    public async Task ASignInPageIsNamed(WebAnswer microsoft, WebAnswer mozilla)
    {
        var r = await ConnectionCheck.RunAsync(new FakeConnection { MicrosoftPage = microsoft, MozillaPage = mozilla });
        Assert.Equal((ConnectionFinding.SignInPage, "++++X"), (r.Cause, States(r)));
    }

    /// <summary>A filter that blocks Microsoft's address (with nothing, or with a page of its own) does not break the connection.</summary>
    [Theory]
    [InlineData(WebAnswer.None)]
    [InlineData(WebAnswer.Other)]
    public async Task ABlockedTestAddressIsANote(WebAnswer microsoft)
    {
        var net = new FakeConnection { MicrosoftPage = microsoft };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Null(r.Cause);
        Assert.Equal(("++++!", ConnectionFinding.OnlyTestBlocked), (States(r), r[ConnectionPart.Web].Finding));
        Assert.Equal([MicrosoftPage, MozillaPage], net.Asked.Where(a => a.StartsWith("open", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(WebAnswer.Expected, ConnectionFinding.ProxyFails)]
    [InlineData(WebAnswer.None, ConnectionFinding.WebBlocked)]
    [InlineData(null, ConnectionFinding.WebBlocked)]
    public async Task ABrokenProxyIsToldFromABlockedWeb(WebAnswer? withoutProxy, ConnectionFinding cause)
    {
        var net = new FakeConnection { MicrosoftPage = WebAnswer.None, MozillaPage = WebAnswer.None, WithoutProxy = withoutProxy };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal(cause, r.Cause);
        Assert.Equal(withoutProxy is not null, net.Asked.Contains(MicrosoftPage + " direct"));
    }

    /// <summary>A public DNS server in use that answers proves the line, so no other one is asked.</summary>
    [Fact]
    public async Task AnAnsweringPublicServerProvesTheLine()
    {
        var net = new FakeConnection { MicrosoftPage = WebAnswer.None, MozillaPage = WebAnswer.None, Devices = [FakeConnection.Adapter(AdapterKind.Cable, dns: "8.8.8.8")] };
        Assert.Equal(ConnectionFinding.WebBlocked, (await ConnectionCheck.RunAsync(net)).Cause);
        Assert.DoesNotContain(net.Asked, a => a.StartsWith("dns 1.1.1.1", StringComparison.Ordinal));
    }

    /// <summary>No router: fine for a direct connection that works, the cause when nothing answers.</summary>
    [Theory]
    [InlineData(false, ConnectionFinding.NoRouter)]
    [InlineData(true, ConnectionFinding.FixedWithoutRouter)]
    public async Task WithoutARouter(bool fixedAddress, ConnectionFinding cause)
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Cable, routers: "", dns: "192.0.2.53", fixedAddress: fixedAddress)] };
        var works = await ConnectionCheck.RunAsync(net);
        Assert.Equal((null, "++-++"), (works.Cause, States(works)));

        net.LineDown = true;
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Equal((cause, "++XX-"), (r.Cause, States(r)));
    }

    /// <summary>IPv6 came, IPv4 did not: a note while the web is reached, the missing address when it is not.</summary>
    [Fact]
    public async Task AMissingIpv4AddressBesideIpv6()
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Cable, addresses: "169.254.3.4 2001:db8::20", routers: FakeConnection.RouterV6, dns: FakeConnection.RouterV6)] };
        var works = await ConnectionCheck.RunAsync(net);
        Assert.Equal((null, "+!+++", ConnectionFinding.OnlyIpv6), (works.Cause, States(works), works[ConnectionPart.Address].Finding));
        // The address of this PC on the internet is not in the report, and the router's one without Windows' adapter number.
        Assert.Equal(["fe80::1", "fe80::1"], works.Parts.SelectMany(p => p.Values));

        net.LineDown = true;
        Assert.Equal(ConnectionFinding.NoAddress, (await ConnectionCheck.RunAsync(net)).Cause);
    }

    [Fact]
    public async Task APublicAddressOfThisPcIsNotShown()
    {
        var net = new FakeConnection { Devices = [FakeConnection.Adapter(AdapterKind.Mobile, addresses: "203.0.113.9 2001:db8::9", routers: "203.0.113.1")] };
        var r = await ConnectionCheck.RunAsync(net);
        Assert.Empty(r[ConnectionPart.Address].Values);
        Assert.Empty(r[ConnectionPart.Router].Values);
        Assert.Equal(ConnectionFinding.OtherAdapter, r[ConnectionPart.Adapter].Finding);
    }

    /// <summary>The adapter with the router counts, cable before Wi-Fi; a VPN is noted beside it, and its DNS servers are in use too.</summary>
    [Fact]
    public async Task AVpnIsNotedAndTheRealAdapterChecked()
    {
        var net = new FakeConnection
        {
            Devices =
            [
                FakeConnection.Adapter(AdapterKind.Vpn, addresses: "10.8.0.2", routers: "", dns: "10.8.0.1"),
                FakeConnection.Adapter(AdapterKind.Cable, addresses: "169.254.1.1", routers: "", dns: ""),
                FakeConnection.Adapter(AdapterKind.Wifi),
            ],
        };
        net.Silent.Add("10.8.0.1");
        var r = await ConnectionCheck.RunAsync(net);
        Assert.True(r.VpnConnected);
        Assert.Equal(ConnectionFinding.Wifi, r[ConnectionPart.Adapter].Finding);
        Assert.Equal(["10.8.0.1"], r[ConnectionPart.Names].Values);
        Assert.False((await ConnectionCheck.RunAsync(new FakeConnection())).VpnConnected);
    }

    [Fact]
    public async Task StoppingEndsTheCheck()
    {
        using var stop = new CancellationTokenSource();
        var net = new FakeConnection { BeforePages = _ => stop.CancelAsync() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ConnectionCheck.RunAsync(net, null, stop.Token));
        Assert.DoesNotContain(MozillaPage, net.Asked);
    }

    [Theory]
    [InlineData(200, "Microsoft Connect Test", WebAnswer.Expected)]
    [InlineData(200, "<html>Welcome to the hotel", WebAnswer.Other)]
    [InlineData(302, "", WebAnswer.Other)]
    [InlineData(511, "", WebAnswer.Other)]
    [InlineData(403, "blocked", WebAnswer.None)]
    [InlineData(502, "proxy error", WebAnswer.None)]
    public void WhatMicrosoftsPageAnswers(int status, string body, WebAnswer answer) => Assert.Equal(answer, ConnectionCheck.Microsoft.Judge(status, body));

    [Theory]
    [InlineData(204, WebAnswer.Expected)]
    [InlineData(200, WebAnswer.Other)]
    [InlineData(307, WebAnswer.Other)]
    [InlineData(404, WebAnswer.None)]
    public void WhatMozillasPageAnswers(int status, WebAnswer answer) => Assert.Equal(answer, ConnectionCheck.Mozilla.Judge(status, ""));

    [Theory]
    [InlineData(NetworkInterfaceType.Ethernet, "Intel(R) Ethernet Connection", true, AdapterKind.Cable)]
    [InlineData(NetworkInterfaceType.Wireless80211, "Intel(R) Wi-Fi 6E", true, AdapterKind.Wifi)]
    [InlineData(NetworkInterfaceType.Wwanpp, "Mobile Broadband", true, AdapterKind.Mobile)]
    [InlineData(NetworkInterfaceType.Ethernet, "Hyper-V Virtual Ethernet Adapter", false, AdapterKind.Virtual)]
    [InlineData(NetworkInterfaceType.Ethernet, "TAP-Windows Adapter V9", false, AdapterKind.Vpn)]
    [InlineData((NetworkInterfaceType)53, "Some Tunnel", false, AdapterKind.Vpn)]
    [InlineData(NetworkInterfaceType.Ppp, "Work", false, AdapterKind.Vpn)]
    [InlineData(NetworkInterfaceType.Tunnel, "Teredo Tunneling Pseudo-Interface", false, null)]
    [InlineData(NetworkInterfaceType.Loopback, "Software Loopback Interface 1", false, null)]
    public void WhatAnAdapterIs(NetworkInterfaceType type, string description, bool physical, AdapterKind? kind) =>
        Assert.Equal(kind, SystemConnectionProbe.KindOf(type, description, physical));

    /// <summary>"No such name" is an answer of a working server; a server failure (a router without a line) and a timeout are none.</summary>
    [Fact]
    public void WhatCountsAsADnsAnswer()
    {
        Assert.True(SystemConnectionProbe.IsAnswer(0));
        Assert.True(SystemConnectionProbe.IsAnswer(9003));
        Assert.False(SystemConnectionProbe.IsAnswer(9002));
        Assert.False(SystemConnectionProbe.IsAnswer(1460));

        static byte[] Reply(byte flags, byte code) => [0x12, 0x34, flags, code, 0, 1, 0, 0, 0, 0, 0, 0];
        Assert.True(DnsBenchmark.IsAnswerOrNoSuchName(Reply(0x81, 0x80), 0x1234));
        Assert.True(DnsBenchmark.IsAnswerOrNoSuchName(Reply(0x81, 0x83), 0x1234));
        Assert.False(DnsBenchmark.IsAnswerOrNoSuchName(Reply(0x81, 0x82), 0x1234));
        Assert.False(DnsBenchmark.IsAnswerOrNoSuchName(Reply(0x01, 0x80), 0x1234));
        Assert.False(DnsBenchmark.IsAnswerOrNoSuchName(Reply(0x81, 0x80), 0x4321));
        Assert.False(DnsBenchmark.IsAnswerTo(Reply(0x81, 0x83), 0x1234));
    }

    /// <summary>The proxy of the signed-in user, read from the registry sandbox: switched on with a server, or a setup script.</summary>
    [Fact]
    public void TheProxyIsTheSignedInUsers()
    {
        using var registry = new SandboxRegistry();
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        Assert.False(SystemConnectionProbe.ProxySet(registry));
        RegistryValue.Write(registry, Hive.User, key, "ProxyServer", "string", "proxy.example:8080");
        RegistryValue.Write(registry, Hive.User, key, "ProxyEnable", "dword", "0");
        Assert.False(SystemConnectionProbe.ProxySet(registry));
        RegistryValue.Write(registry, Hive.User, key, "ProxyEnable", "dword", "1");
        Assert.True(SystemConnectionProbe.ProxySet(registry));
        RegistryValue.Write(registry, Hive.User, key, "ProxyEnable", "dword", "0");
        RegistryValue.Write(registry, Hive.User, key, "AutoConfigURL", "string", "http://proxy.example/wpad.dat");
        Assert.True(SystemConnectionProbe.ProxySet(registry));
    }
}
