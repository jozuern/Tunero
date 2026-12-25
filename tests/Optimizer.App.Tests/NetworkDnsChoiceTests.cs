using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The DNS choice on Tools, tab Network (<see cref="NetworkViewModel.SelectedDns"/>): the presets block each other while
/// one has a backup, so choosing another one undoes the preset this app set, waits for the rescan that follows, and
/// applies the new one only when the undo did not already bring it back. One adapter in the registry sandbox, the
/// change runner on the engine with fakes; the page's current-servers line reads nothing from this PC.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class NetworkDnsChoiceTests : IDisposable
{
    private const string Nic = "{AAAA}";
    private const string Interface = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{Nic}";

    private readonly AppFixture _fx = new(elevated: true, Nic);

    public void Dispose() => _fx.Dispose();

    private string NameServer => RegistryValue.Read(_fx.Pc.Registry, Hive.Machine, Interface, "NameServer").Data ?? "";

    private static TweakDefinition Preset(string id) => TweakCatalog.Current.Get($"network.dns.{id}")!;

    /// <summary>The adapter starts with <paramref name="servers"/> ("" for automatic), then this app sets Cloudflare and the page opens.</summary>
    private async Task<NetworkViewModel> PageWithCloudflare(string servers)
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, Interface, "NameServer", "string", servers);
        Assert.True(await _fx.Runner.ApplyAsync(Preset("cloudflare")));
        Assert.Equal("1.1.1.1,1.0.0.1", NameServer);
        _fx.Dialogs.ConfirmApplyRequests.Clear();
        var page = new NetworkViewModel(_fx.Host, _fx.Services) { CurrentServers = () => [] };
        await page.EnsureLoadedAsync();
        Assert.Equal(Preset("cloudflare").Id, page.SelectedDns?.Item.Tweak.Id);
        return page;
    }

    /// <summary>Chooses a preset as the combo box does and waits until the page shows the selection again (after the change or its refusal).</summary>
    private static async Task Choose(NetworkViewModel page, string id)
    {
        var notices = 0;
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NetworkViewModel.SelectedDns)) Interlocked.Increment(ref notices);
        };
        page.SelectedDns = page.DnsChoices.Single(c => c.Item.Tweak.Id == Preset(id).Id);
        // One notice from the setter, one when the choice has run.
        await SingleThread.Until(() => Volatile.Read(ref notices) >= 2, "the DNS choice to end");
    }

    /// <summary>
    /// The servers in use are read once per scan: a rebuild for a switch, Ignore or the language shows the ones already
    /// read (asking every adapter each time was the cost), and the next scan reads them again.
    /// </summary>
    [Fact]
    public async Task TheServersInUseAreReadOncePerScan()
    {
        var reads = 0;
        var page = new NetworkViewModel(_fx.Host, _fx.Services)
        {
            CurrentServers = () =>
            {
                Interlocked.Increment(ref reads);
                return [System.Net.IPAddress.Parse("9.9.9.9")];
            },
        };
        await page.EnsureLoadedAsync();
        await SingleThread.Until(() => page.CurrentDns == "9.9.9.9", "the first read");
        page.Rebuild();
        page.Rebuild();
        Assert.Equal(1, Volatile.Read(ref reads));
        Assert.Equal("9.9.9.9", page.CurrentDns);

        _fx.Host.DeviceStates = new List<TweakStatus>();   // a new scan's list (not [], which may be the same empty array)
        page.Rebuild();
        await SingleThread.Until(() => Volatile.Read(ref reads) == 2, "the read after the scan");
    }

    /// <summary>A network whose only DNS server is the router's link-local IPv6 address shows that address, not "Your router ()".</summary>
    [Fact]
    public async Task ALinkLocalRouterAloneIsNamed()
    {
        var page = new NetworkViewModel(_fx.Host, _fx.Services) { CurrentServers = () => [System.Net.IPAddress.Parse("fe80::1")] };
        await page.EnsureLoadedAsync();
        var expected = Loc.Instance.Format("Net_DnsRouter", "fe80::1");
        await SingleThread.Until(() => page.CurrentDns == expected, "the router line");
    }

    [Fact]
    public async Task ChoosingAnotherPresetUndoesTheOldOneFirst()
    {
        var page = await PageWithCloudflare("192.168.1.1");
        // As the window: every change starts a rescan, and the next change waits for it.
        var rescan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fx.Runner.Changed += (_, _) => _fx.Host.ScanInProgress = rescan.Task;

        var choosing = Choose(page, "google");
        await SingleThread.Until(() => _fx.Dialogs.ConfirmApplyCalls == 1 && NameServer == "192.168.1.1", "the undo of Cloudflare");
        Assert.True(_fx.Dialogs.ConfirmApplyRequests[0].IsUndo);
        await Task.Delay(50);
        // Nothing is applied while the rescan runs.
        Assert.Equal(1, _fx.Dialogs.ConfirmApplyCalls);

        rescan.SetResult();
        await choosing.WaitAsync(TimeSpan.FromSeconds(10));
        var apply = _fx.Dialogs.ConfirmApplyRequests[1];
        Assert.False(apply.IsUndo);
        Assert.Equal(_fx.Runner.Title(Preset("google")), apply.Title);
        Assert.Equal("8.8.8.8,8.8.4.4", NameServer);
        Assert.False(_fx.Services.Store.Exists(Preset("cloudflare").Id));
        Assert.True(_fx.Services.Store.Exists(Preset("google").Id));
    }

    private const string Interface6 = $@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{Nic}";

    private string NameServer6 => RegistryValue.Read(_fx.Pc.Registry, Hive.Machine, Interface6, "NameServer").Data ?? "";

    private async Task<NetworkViewModel> PageAsking(params string[] servers)
    {
        var page = new NetworkViewModel(_fx.Host, _fx.Services) { CurrentServers = () => servers.Select(System.Net.IPAddress.Parse).ToList() };
        await page.EnsureLoadedAsync();
        await SingleThread.Until(() => page.CurrentDns.Length > 0, "the servers in use");
        return page;
    }

    /// <summary>
    /// Cloudflare set by a version that knew only IPv4: still the choice, the card says that IPv6 lookups go to the router,
    /// and one button adds the missing servers.
    /// </summary>
    [Fact]
    public async Task APresetWithoutItsIpv6ServersSaysSoAndAddsThem()
    {
        _fx.Pc.Network.SetDns6(Nic, null);
        _fx.Pc.Ipv6Nics.Add(Nic);
        _fx.Pc.Network.SetDns(Nic, ["1.1.1.1", "1.0.0.1"]);
        var page = await PageAsking("1.1.1.1", "1.0.0.1", "fe80::1");
        Assert.Equal(Preset("cloudflare").Id, page.SelectedDns?.Item.Tweak.Id);
        Assert.False(page.DnsIsCustom);
        Assert.Equal(Loc.Instance.Format("Net_DnsOtherIpv6", Loc.Instance.Format("Net_DnsRouter", "fe80::1")), page.OtherDnsText);
        Assert.Equal(Loc.Instance["Net_DnsAddIpv6"], page.CompleteDnsText);

        await page.CompleteDnsCommand.ExecuteAsync(null);
        Assert.Equal("2606:4700:4700::1111,2606:4700:4700::1001", NameServer6);
        page = await PageAsking("1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001");
        Assert.Equal((null, null), (page.OtherDnsText, page.CompleteDnsText));
    }

    /// <summary>A preset that is all set, beside servers of a VPN: said, without a button, since Tunero leaves a VPN's servers alone.</summary>
    [Fact]
    public async Task ServersOfAnotherAdapterAreNamed()
    {
        _fx.Pc.Network.SetDns(Nic, ["1.1.1.1", "1.0.0.1"]);
        var page = await PageAsking("1.1.1.1", "1.0.0.1", "203.0.113.53");
        Assert.Equal((Loc.Instance.Format("Net_DnsOther", "203.0.113.53"), null), (page.OtherDnsText, page.CompleteDnsText));
    }

    /// <summary>
    /// IPv4 servers set by hand while IPv6 is automatic, as on most PCs: that is not the choice "automatic", and choosing it
    /// takes the servers back. Automatic itself has no other servers to warn about.
    /// </summary>
    [Fact]
    public async Task ServersSetByHandAreNotAutomatic()
    {
        _fx.Pc.Network.SetDns6(Nic, null);
        _fx.Pc.Ipv6Nics.Add(Nic);
        _fx.Pc.Network.SetDns(Nic, ["192.0.2.53"]);
        var page = await PageAsking("192.0.2.53");
        Assert.Equal((null, true), (page.SelectedDns, page.DnsIsCustom));

        await Choose(page, "automatic");
        Assert.Equal(("", ""), (NameServer, NameServer6));
        page = await PageAsking("192.168.1.1");
        Assert.Equal(Preset("automatic").Id, page.SelectedDns?.Item.Tweak.Id);
        Assert.Null(page.OtherDnsText);
    }

    [Fact]
    public async Task ACancelledUndoAppliesNothing()
    {
        var page = await PageWithCloudflare("192.168.1.1");
        _fx.Dialogs.ConfirmApplyResult = null;

        await Choose(page, "google");
        Assert.True(Assert.Single(_fx.Dialogs.ConfirmApplyRequests).IsUndo);
        Assert.Equal("1.1.1.1,1.0.0.1", NameServer);
        Assert.True(_fx.Services.Store.Exists(Preset("cloudflare").Id));
        // The combo box shows the servers in use again, not the cancelled choice.
        Assert.Equal(Preset("cloudflare").Id, page.SelectedDns?.Item.Tweak.Id);
    }

    [Fact]
    public async Task AnUndoThatRestoresTheChoiceAppliesNothing()
    {
        // Automatic before Cloudflare: undoing Cloudflare already is the choice.
        var page = await PageWithCloudflare("");

        await Choose(page, "automatic");
        Assert.True(Assert.Single(_fx.Dialogs.ConfirmApplyRequests).IsUndo);
        Assert.Equal("", NameServer);
        Assert.False(_fx.Services.Store.Exists(Preset("automatic").Id));
        Assert.False(_fx.Services.Store.Exists(Preset("cloudflare").Id));
    }
}
