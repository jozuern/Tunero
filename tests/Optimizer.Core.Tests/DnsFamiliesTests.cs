using System.Net;
using System.Net.Sockets;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// A DNS preset sets the servers of both address families, and undo brings back what each adapter had for each family:
/// servers set by hand, automatic, or a value Windows never wrote. Registry sandbox and a fake network, no real adapter.
/// </summary>
public class DnsFamiliesTests
{
    private const string Nic = "{33333333-3333-3333-3333-333333333333}";
    private const string Other = "{44444444-4444-4444-4444-444444444444}";

    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false);
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };
    private static readonly TweakDefinition Quad9 = TweakCatalog.Current.Get("network.dns.quad9")!;

    private const string Quad9V4 = "9.9.9.9,149.112.112.112";
    private const string Quad9V6 = "2620:fe::fe,2620:fe::9";

    private static string Key(string service, string nic) => $@"SYSTEM\CurrentControlSet\Services\{service}\Parameters\Interfaces\{nic}";

    private static string? V4(EngineFixture fx, string nic = Nic) => RegistryValue.Read(fx.Registry, Hive.Machine, Key("Tcpip", nic), "NameServer").Data;
    private static string? V6(EngineFixture fx, string nic = Nic) => RegistryValue.Read(fx.Registry, Hive.Machine, Key("Tcpip6", nic), "NameServer").Data;

    /// <summary>A PC whose adapters all use IPv6, with the keys Windows makes: no NameServer value for IPv6 until somebody sets one.</summary>
    private static EngineFixture Pc(params string[] nics)
    {
        var fx = new EngineFixture(nics);
        foreach (var nic in nics)
        {
            fx.Network.SetDns(nic, null);
            RegistryValue.Write(fx.Registry, Hive.Machine, Key("Tcpip6", nic), "EnableDHCP", "dword", "1");
            fx.Ipv6Nics.Add(nic);
        }
        return fx;
    }

    private static async Task Apply(EngineFixture fx, TweakDefinition t)
    {
        var r = await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.True(r.Outcome == ApplyOutcome.Applied, $"{r.Outcome} {r.Error}");
    }

    [Fact]
    public async Task APresetSetsBothFamiliesAndUndoBringsBackEachOne()
    {
        using var fx = Pc(Nic);
        fx.Network.SetDns(Nic, ["192.168.1.1"]);
        fx.Network.SetDns6(Nic, ["fd00::1", "fd00::2"]);

        await Apply(fx, Quad9);
        Assert.Equal((Quad9V4, Quad9V6), (V4(fx), V6(fx)));
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(Quad9, Facts));
        Assert.Equal([$"dns:{Nic}", $"dns6:{Nic}"], fx.Store.Get(Quad9.Id)!.Entries.Select(e => e.TargetKey));

        Assert.True(fx.Engine.Revert(Quad9).Success);
        Assert.Equal(("192.168.1.1", "fd00::1,fd00::2"), (V4(fx), V6(fx)));
        Assert.Null(fx.Store.Get(Quad9.Id));
    }

    /// <summary>No IPv6 servers before: they are automatic again after the undo, as the IPv4 ones.</summary>
    [Fact]
    public async Task AnAdapterThatHadNoneIsAutomaticAgain()
    {
        using var fx = Pc(Nic);
        await Apply(fx, Quad9);
        Assert.True(fx.Engine.Revert(Quad9).Success);
        Assert.Equal(("", ""), (V4(fx), V6(fx)));
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(TweakCatalog.Current.Get("network.dns.automatic")!, Facts));
    }

    /// <summary>An adapter that does not use IPv6 gets the IPv4 servers only, and the preset still reads as fully on.</summary>
    [Fact]
    public async Task AnAdapterWithoutIpv6KeepsItsIpv6SettingsUntouched()
    {
        using var fx = Pc(Nic, Other);
        fx.Ipv6Nics.Remove(Other);
        fx.Network.SetDns6(Other, ["fd00::7"]);

        await Apply(fx, Quad9);
        Assert.Equal((Quad9V4, Quad9V6), (V4(fx), V6(fx)));
        Assert.Equal((Quad9V4, "fd00::7"), (V4(fx, Other), V6(fx, Other)));
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(Quad9, Facts));

        Assert.True(fx.Engine.Revert(Quad9).Success);
        Assert.Equal(("", "fd00::7"), (V4(fx, Other), V6(fx, Other)));
    }

    /// <summary>Without the IPv6 key (the protocol was never installed for the adapter) nothing is written there.</summary>
    [Fact]
    public async Task AnAdapterWithoutAnIpv6KeyIsLeftOut()
    {
        using var fx = new EngineFixture(Nic);
        fx.Network.SetDns(Nic, null);
        fx.Ipv6Nics.Add(Nic);
        await Apply(fx, Quad9);
        Assert.Equal((Quad9V4, null), (V4(fx), V6(fx)));
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(Quad9, Facts));
        Assert.True(fx.Engine.Revert(Quad9).Success);
        Assert.Equal(("", null), (V4(fx), V6(fx)));
    }

    /// <summary>A dock that was unplugged for good: its keys are gone, the other adapter still gets both families back.</summary>
    [Fact]
    public async Task AnAdapterThatIsGoneDoesNotStopTheUndoOfTheOther()
    {
        using var fx = Pc(Nic, Other);
        fx.Network.SetDns6(Nic, ["fd00::1"]);
        await Apply(fx, Quad9);
        foreach (var service in new[] { "Tcpip", "Tcpip6" })
            using (var parent = fx.Registry.Open(Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{service}\Parameters\Interfaces", writable: true)!)
                parent.DeleteSubKeyTree(Other);

        var undo = new TweakEngine(fx.ContextWith(nics: [Nic]), fx.Store, fx.RestorePoints, "test", 26300).Revert(Quad9);
        Assert.True(undo.Success, string.Join("; ", undo.Errors));
        Assert.Equal(("", "fd00::1"), (V4(fx), V6(fx)));
        // The undo does not make keys for an adapter that no longer exists.
        Assert.Equal((null, null), (V4(fx, Other), V6(fx, Other)));
        Assert.Null(fx.Store.Get(Quad9.Id));
    }

    /// <summary>The user set other IPv6 servers since: those stay, and the IPv4 servers go back.</summary>
    [Fact]
    public async Task AFamilyChangedSinceIsLeftAlone()
    {
        using var fx = Pc(Nic);
        await Apply(fx, Quad9);
        fx.Network.SetDns6(Nic, ["fd00::9"]);
        var undo = fx.Engine.Revert(Quad9);
        Assert.True(undo.Success);
        Assert.Contains("IPv6", Assert.Single(undo.AlreadyRevertedByWindows));
        Assert.Equal(("", "fd00::9"), (V4(fx), V6(fx)));
    }

    /// <summary>
    /// A preset applied by a version that knew only the IPv4 servers: partly on and not "reset by Windows", its undo leaves
    /// the IPv6 servers alone, and applying it again adds them without touching the IPv4 original.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangeFromBeforeIpv6StillUndoes(bool applyAgain)
    {
        using var fx = Pc(Nic);
        fx.Network.SetDns(Nic, ["192.168.1.1"]);
        fx.Network.SetDns6(Nic, ["fd00::1"]);
        // As version 1.8.5 stored it: one entry, for IPv4.
        File.WriteAllText(Path.Combine(fx.Store.BackupFolder, Quad9.Id + ".json"),
            File.ReadAllText(RepoPaths.Of185("network.dns.quad9.json")).Replace("{11111111-2222-3333-4444-555555555555}", Nic, StringComparison.Ordinal));
        fx.Network.SetDns(Nic, Quad9V4.Split(','));
        Assert.Equal($"dns:{Nic}", Assert.Single(fx.Store.Get(Quad9.Id)!.Entries).TargetKey);

        Assert.Equal(TweakState.Partial, fx.Engine.DetectState(Quad9, Facts));
        Assert.Empty(fx.Engine.CheckDrift(Facts));
        if (applyAgain)
        {
            await Apply(fx, Quad9);
            Assert.Equal((Quad9V4, Quad9V6), (V4(fx), V6(fx)));
        }
        Assert.True(fx.Engine.Revert(Quad9).Success);
        Assert.Equal(("192.168.1.1", "fd00::1"), (V4(fx), V6(fx)));
    }

    /// <summary>Windows refuses the IPv6 servers: the IPv4 ones that were already written go back, nothing stays half done.</summary>
    [Fact]
    public async Task AFailedFamilyRollsBackTheOther()
    {
        using var fx = Pc(Nic);
        fx.Network.SetDns(Nic, ["192.168.1.1"]);
        fx.Network.RefuseIpv6 = true;
        var r = await fx.Engine.ApplyAsync(Quad9, Facts, Options);
        Assert.Equal((ApplyOutcome.Failed, false), (r.Outcome, r.LeftChanged));
        Assert.Equal(("192.168.1.1", ""), (V4(fx), V6(fx)));
        Assert.Null(fx.Store.Get(Quad9.Id));
    }

    /// <summary>"Automatic" takes back servers somebody entered for either family, and leaves an adapter with a fixed address alone.</summary>
    [Fact]
    public async Task AutomaticCoversBothFamilies()
    {
        using var fx = Pc(Nic, Other);
        var automatic = TweakCatalog.Current.Get("network.dns.automatic")!;
        fx.Network.SetDns6(Nic, ["fd00::1"]);
        fx.Network.SetDns(Other, ["192.168.1.1"]);
        fx.Network.SetDns6(Other, ["fd00::1"]);
        RegistryValue.Write(fx.Registry, Hive.Machine, Key("Tcpip", Other), "EnableDHCP", "dword", "0");

        await Apply(fx, automatic);
        Assert.Equal(("", ""), (V4(fx), V6(fx)));
        Assert.Equal(("192.168.1.1", "fd00::1"), (V4(fx, Other), V6(fx, Other)));
        Assert.True(fx.Engine.Revert(automatic).Success);
        Assert.Equal(("", "fd00::1"), (V4(fx), V6(fx)));
    }

    /// <summary>An IPv6 address has many spellings; the same server entered by hand is the same server.</summary>
    [Fact]
    public void AnotherSpellingOfAServerIsTheSameServer()
    {
        using var fx = Pc(Nic);
        fx.Network.SetDns(Nic, Quad9V4.Split(','));
        fx.Network.SetDns6(Nic, ["2620:00FE:0:0:0:0:0:FE", "2620:fe:0::9"]);
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(Quad9, Facts));
    }

    /// <summary>
    /// SetInterfaceDnsSettings failed for an adapter that is not connected: the servers go into the key Windows reads when it
    /// comes up again. On a connected adapter the error is reported and nothing is written beside it.
    /// </summary>
    [Fact]
    public void Ipv6ServersOfADisconnectedAdapterGoIntoItsKey()
    {
        using var fx = Pc(Nic);
        var adapter = new Guid(Nic);
        SystemNetworkManager.Finish6(fx.Registry, adapter, ["2620:fe::fe"], code: 0, connected: true);
        Assert.Null(V6(fx));
        Assert.Throws<InvalidOperationException>(() => SystemNetworkManager.Finish6(fx.Registry, adapter, ["2620:fe::fe"], code: 87, connected: true));
        Assert.Null(V6(fx));
        SystemNetworkManager.Finish6(fx.Registry, adapter, ["2620:fe::fe"], code: 87, connected: false);
        Assert.Equal("2620:fe::fe", V6(fx));
        SystemNetworkManager.Finish6(fx.Registry, adapter, null, code: 87, connected: false);
        Assert.Equal("", V6(fx));
        Assert.Throws<InvalidOperationException>(() => SystemNetworkManager.Finish6(fx.Registry, Guid.NewGuid(), null, code: 2, connected: false));
    }

    /// <summary>What counts as using IPv6: an address for the internet or a DNS server, not what every adapter has anyway.</summary>
    [Theory]
    [InlineData("192.168.1.20 fe80::1%5", "192.168.1.1 fec0:0:0:ffff::1 fec0:0:0:ffff::2", false)]
    [InlineData("192.168.1.20 fe80::1%5 fd00::20", "192.168.1.1", false)]
    [InlineData("192.168.1.20 fe80::1%5 2003:e1::20", "192.168.1.1", true)]
    [InlineData("192.168.1.20 fe80::1%5", "192.168.1.1 fe80::1%5", true)]
    [InlineData("192.168.1.20 fe80::1%5 fd00::20", "fd00::1", true)]
    [InlineData("192.168.1.20", "192.168.1.1", false)]
    public void OnlyAnAdapterThatUsesIpv6Counts(string addresses, string servers, bool uses)
    {
        static IEnumerable<IPAddress> Parse(string list) => list.Split(' ').Select(IPAddress.Parse);
        Assert.Equal(uses, NicAdapters.UsesIpv6(Parse(addresses), Parse(servers)));
    }

    /// <summary>Every preset has two servers of each family, and none stands in the other family's list.</summary>
    [Fact]
    public void EveryPresetNamesServersOfBothFamilies()
    {
        var presets = TweakCatalog.Current.Tweaks.Where(t => t.Id.StartsWith("network.dns.", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, presets.Count);
        foreach (var t in presets)
        {
            Assert.Equal([typeof(DnsAction), typeof(Dns6Action)], t.Actions.Select(a => a.GetType()));
            Assert.All(t.Actions.Cast<DnsServersAction>(), a => Assert.Equal("{nic}", a.InterfaceGuid));
            var (v4, v6) = (((DnsServersAction)t.Actions[0]).Servers, ((DnsServersAction)t.Actions[1]).Servers);
            Assert.Equal(v4 == "dhcp", v6 == "dhcp");
            if (v4 == "dhcp") continue;
            Assert.Equal([AddressFamily.InterNetwork, AddressFamily.InterNetwork], v4.Split(',').Select(a => IPAddress.Parse(a).AddressFamily));
            Assert.Equal([AddressFamily.InterNetworkV6, AddressFamily.InterNetworkV6], v6.Split(',').Select(a => IPAddress.Parse(a).AddressFamily));
            // Written as Windows and Read spell them, or a preset in place would read as off.
            Assert.Equal(v6, string.Join(",", v6.Split(',').Select(a => IPAddress.Parse(a).ToString())));
        }
    }
}
