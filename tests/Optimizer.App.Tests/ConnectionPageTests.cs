using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Network;
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// "Check the internet connection" on Tools, tab Network: what the card says for each result and what its button does, on
/// the made-up networks of <see cref="FakeConnection"/>. No address is contacted and no page of Windows opens.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ConnectionPageTests : IDisposable
{
    private const string Nic = "{AAAA}";

    private readonly AppFixture _fx = new(elevated: true, Nic);
    private readonly FakeConnection _net = new();
    private readonly List<string> _said = [], _fixes = [], _settings = [], _copied = [];
    private bool _fixWorks = true;

    public void Dispose() => _fx.Dispose();

    private ConnectionViewModel Card(Func<ConnectionReport, ConnectionStep>? dns = null) =>
        new(_fx.Host, () => _net, id => { _fixes.Add(id); return Task.FromResult(_fixWorks); }, _settings.Add, dns ?? (_ => new ConnectionStep("dns")))
        {
            Say = _said.Add,
            CopyText = text => { _copied.Add(text); return true; },
        };

    private static string Text(string key, params object[] values) => Loc.Instance.Format(key, values);

    /// <summary>The network drives' card: only with drives, their server paths to copy, and what the setting for them says now.</summary>
    [Fact]
    public async Task NetworkDrivesAreListedWithTheirPaths()
    {
        var page = new NetworkViewModel(_fx.Host, _fx.Services) { CurrentServers = () => [], CopyText = text => { _copied.Add(text); return true; } };
        await page.EnsureLoadedAsync();
        Assert.Empty(page.Drives);

        using (var key = _fx.Pc.Registry.Open(Hive.User, @"Network\Z", writable: true, create: true)!) key.SetValue("RemotePath", @"\\nas\backup");
        page.Rebuild();
        var drive = Assert.Single(page.Drives);
        Assert.Equal((@"Z: \\nas\backup", Text("Net_DrivesCopyName", "Z:"), Text("Net_DrivesHidden")), (drive.ToString(), drive.CopyName, page.DrivesText));
        page.CopyDrivePathCommand.Execute(drive);
        Assert.Equal(@"\\nas\backup", Assert.Single(_copied));

        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLinkedConnections", "dword", "1");
        page.Rebuild();
        Assert.Equal(Text("Net_DrivesLinked"), page.DrivesText);
    }

    [Fact]
    public void AWorkingConnectionIsSaid() => SingleThread.Run(async () =>
    {
        var card = Card();
        Assert.Equal((Text("Net_CheckStart"), "", 0), (card.ButtonText, card.Verdict, card.Rows.Count));
        Assert.Empty(_net.Asked);   // opening the page asks nothing

        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(5, card.Rows.Count);
        Assert.All(card.Rows, r => Assert.True(r.IsOk));
        Assert.Equal((Text("Net_CheckSays_Works"), Text("Net_CheckDo_Works"), null, Text("Net_CheckAgain"), ""), (card.Verdict, card.Advice, card.NextText, card.ButtonText, card.Status));
        Assert.Equal($"{card.Verdict} {card.Advice}", Assert.Single(_said));
        Assert.Equal($"Router: OK. {Text("Net_CheckIs_RouterReached_At", FakeConnection.Router)}", card.Rows[2].ToString());
    });

    /// <summary>Every place, state and finding has its texts in both languages, and every cause a verdict and an advice.</summary>
    [Fact]
    public void EveryResultHasItsTexts()
    {
        var before = Loc.Instance.Language;
        try
        {
            foreach (var language in new[] { "en", "de" })
            {
                Loc.Instance.SetLanguage(language);
                var missing = new List<string>();
                void Need(string key) { if (Loc.Instance[key] == key) missing.Add(key); }
                foreach (var part in Enum.GetValues<ConnectionPart>()) Need($"Net_Check{part}");
                foreach (var state in Enum.GetValues<PartState>()) Need($"Net_CheckState_{state}");
                foreach (var finding in Enum.GetValues<ConnectionFinding>()) Need($"Net_CheckIs_{finding}");
                foreach (var cause in Causes) Need($"Net_CheckSays_{cause}");
                Assert.Empty(missing);

                var card = Card();
                foreach (var cause in Causes)
                {
                    card.Show(Report(cause));
                    foreach (var text in new[] { card.Verdict, card.Advice, card.NextText ?? "" }.Concat(card.Rows.Select(r => r.ToString())))
                        Assert.False(text.Contains("Net_", StringComparison.Ordinal) || text.Contains("Quick_", StringComparison.Ordinal) || text.Contains('{'), $"{language} {cause}: {text}");
                }
            }
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    private static readonly ConnectionFinding[] Causes =
    [
        ConnectionFinding.NotConnected, ConnectionFinding.NoAdapter, ConnectionFinding.NoAddress, ConnectionFinding.RouterDead, ConnectionFinding.NoRouter, ConnectionFinding.FixedWithoutRouter,
        ConnectionFinding.ServersSilent, ConnectionFinding.NoServers, ConnectionFinding.LookupFails, ConnectionFinding.LineDown, ConnectionFinding.SignInPage, ConnectionFinding.ProxyFails,
        ConnectionFinding.ProxySignIn, ConnectionFinding.WebBlocked,
    ];

    private static ConnectionReport Report(ConnectionFinding? cause, bool vpn = false, ConnectionFinding? note = null) => new(
        Enum.GetValues<ConnectionPart>().Select(p => p == ConnectionPart.Names && (cause ?? note) is { } f
            ? new PartResult(p, cause is null ? PartState.Note : PartState.Problem, f, [])
            : new PartResult(p, PartState.NotChecked, ConnectionFinding.NotChecked, [])).ToList(), cause, vpn, null);

    /// <summary>The one step that fits: a repair of this tab, a page of Windows Settings, the sign-in page, or only a sentence.</summary>
    [Theory]
    [InlineData(ConnectionFinding.NoAddress, "fix IpRenew")]
    [InlineData(ConnectionFinding.NoRouter, "fix IpRenew")]
    [InlineData(ConnectionFinding.LookupFails, "fix Dns")]
    [InlineData(ConnectionFinding.WebBlocked, "fix Winsock")]
    [InlineData(ConnectionFinding.NotConnected, "ms-settings:network")]
    [InlineData(ConnectionFinding.FixedWithoutRouter, "ms-settings:network")]
    [InlineData(ConnectionFinding.NoAdapter, "ms-settings:network-advancedsettings")]
    [InlineData(ConnectionFinding.ProxyFails, "ms-settings:network-proxy")]
    [InlineData(ConnectionFinding.SignInPage, ConnectionCheck.SignInAddress)]
    [InlineData(ConnectionFinding.RouterDead, null)]
    [InlineData(ConnectionFinding.LineDown, null)]
    [InlineData(ConnectionFinding.ProxySignIn, null)]
    public async Task TheStepThatFits(ConnectionFinding cause, string? step)
    {
        _fx.Host.Links = [];
        var card = Card();
        card.Show(Report(cause));
        Assert.Equal(step is not null, card.NextText is not null);
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal(step is null ? [] : [step], _fixes.Select(f => "fix " + f).Concat(_settings).Concat(_fx.Host.Links));
        // The repair it names is one of this tab.
        Assert.All(_fixes, f => Assert.Contains(f, ToolsViewModel.NetworkFixes));
        Assert.All(_fixes, f => Assert.Contains(QuickFixes.All, q => q.Id == f));
    }

    [Fact]
    public void ANoteOfAWorkingConnectionGetsItsAdvice()
    {
        var card = Card();
        card.Show(Report(null, note: ConnectionFinding.SomeServersSilent));
        Assert.Equal((Text("Net_CheckSays_Works"), Text("Net_CheckDo_SomeServersSilent")), (card.Verdict, card.Advice));
        card.Show(Report(null, note: ConnectionFinding.OnlyIpv6));
        Assert.Equal((Text("Net_CheckDo_OnlyIpv6"), Text("Quick_IpRenew")), (card.Advice, card.NextText));
    }

    /// <summary>Many VPNs stop every lookup outside their tunnel: other servers would be silent as well, so none are recommended.</summary>
    [Fact]
    public void WithAVpnASilentServerIsNormal()
    {
        var card = Card();
        card.Show(Report(null, vpn: true, note: ConnectionFinding.SomeServersSilent));
        Assert.Equal((Text("Net_CheckSays_Works"), Text("Net_CheckDo_SomeServersSilentVpn"), null), (card.Verdict, card.Advice, card.NextText));
    }

    /// <summary>A repair that worked makes the result one from before it: it goes, with what was done and the way to a new one.</summary>
    [Fact]
    public async Task ARepairTakesTheOldResultAway()
    {
        var card = Card();
        card.Show(Report(ConnectionFinding.LookupFails));
        var done = 0;
        card.StepEnded += (_, _) => done++;
        // Canceled or failed: nothing changed, so the result stands.
        _fixWorks = false;
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal((Text("Net_CheckSays_LookupFails"), 5, 1), (card.Verdict, card.Rows.Count, done));
        Assert.Empty(_said);

        _fixWorks = true;
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal((Text("Quick_DnsDone"), Text("Net_CheckChanged"), null, Text("Net_CheckAgain"), 0, 2), (card.Verdict, card.Advice, card.NextText, card.ButtonText, card.Rows.Count, done));
        Assert.Equal($"{card.Verdict} {card.Advice}", Assert.Single(_said));
        card.CopyCommand.Execute(null);
        Assert.Empty(_copied);
    }

    /// <summary>A page of Windows Settings changes nothing by itself.</summary>
    [Fact]
    public async Task OpeningSettingsLeavesTheResult()
    {
        var card = Card();
        card.Show(Report(ConnectionFinding.ProxyFails));
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal((Text("Net_CheckSays_ProxyFails"), 5), (card.Verdict, card.Rows.Count));
    }

    /// <summary>A VPN is the first thing to turn off where it carries the connection, not when the PC has no address.</summary>
    [Fact]
    public void AVpnComesFirstBehindTheRouter()
    {
        var card = Card();
        card.Show(Report(ConnectionFinding.WebBlocked, vpn: true));
        Assert.StartsWith(Text("Net_CheckVpn"), card.Advice, StringComparison.Ordinal);
        card.Show(Report(ConnectionFinding.WebBlocked));
        Assert.Equal(Text("Net_CheckDo_WebBlocked"), card.Advice);
        card.Show(Report(ConnectionFinding.NoAddress, vpn: true));
        Assert.Equal(Text("Net_CheckDo_NoAddress"), card.Advice);
    }

    [Fact]
    public void TheCopiedResultNamesNoPublicAddress() => SingleThread.Run(async () =>
    {
        // The router has announced its own address on the internet as DNS server, as many do over IPv6.
        _net.Devices = [FakeConnection.Adapter(AdapterKind.Cable, addresses: "203.0.113.9 192.168.1.20 2001:db8::9", dns: $"{FakeConnection.Router} 2001:db8::1")];
        var card = Card();
        card.CopyCommand.Execute(null);
        Assert.Empty(_copied);
        await card.ToggleCommand.ExecuteAsync(null);
        card.CopyCommand.Execute(null);
        var text = Assert.Single(_copied);
        Assert.Contains("192.168.1.20", text);
        Assert.DoesNotContain("203.0.113.9", text);
        Assert.DoesNotContain("2001:db8", text);
        Assert.Contains(Text("Net_CheckIs_NamesFound_At", $"{FakeConnection.Router}, {Text("Net_CheckThisNetwork")}"), text);
        Assert.Equal(8, text.Split('\n').Length);
        Assert.Equal(Text("Bench_Copied"), Assert.Single(_fx.Host.Results).Text);
    });

    /// <summary>The same button stops the check: no verdict is made up, and the next check starts afresh.</summary>
    [Fact]
    public void TheButtonStopsARunningCheck() => SingleThread.Run(async () =>
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _net.BeforePages = ct =>
        {
            reached.TrySetResult();
            return Task.Delay(Timeout.Infinite, ct);
        };
        var card = Card();
        var running = card.ToggleCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((true, Text("Common_Stop")), (card.IsRunning, card.ButtonText));
        await card.ToggleCommand.ExecuteAsync(null);
        await running;
        Assert.Equal((false, Text("Net_CheckStopped"), 0, ""), (card.IsRunning, card.Verdict, card.Rows.Count, card.Status));
        Assert.Empty(_said);

        _net.BeforePages = _ => Task.CompletedTask;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(Text("Net_CheckSays_Works"), card.Verdict);
    });

    [Fact]
    public void AnotherLanguageShowsTheResultAgain() => SingleThread.Run(async () =>
    {
        var before = Loc.Instance.Language;
        try
        {
            Loc.Instance.SetLanguage("en");
            var card = Card();
            await card.ToggleCommand.ExecuteAsync(null);
            Loc.Instance.SetLanguage("de");
            card.Relabel();
            Assert.Equal((Text("Net_CheckSays_Works"), Text("Net_CheckAgain")), (card.Verdict, card.ButtonText));
            Assert.Contains("WLAN", card.Rows[0].Text);
            Assert.Equal(5, card.Rows.Count);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    });

    // ---------- the DNS choice beside the card ----------

    private string NameServer => RegistryValue.Read(_fx.Pc.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{Nic}", "NameServer").Data ?? "";

    private async Task<NetworkViewModel> Page()
    {
        var page = new NetworkViewModel(_fx.Host, _fx.Services) { CurrentServers = () => [], ConnectionProbe = () => _net };
        await page.EnsureLoadedAsync();
        return page;
    }

    /// <summary>Tunero set the servers that are dead now: the step is to undo that, with the date.</summary>
    [Fact]
    public void DeadServersTuneroSetAreUndone() => SingleThread.Run(async () =>
    {
        _fx.Pc.Network.SetDns(Nic, ["192.168.1.1"]);
        Assert.True(await _fx.Runner.ApplyAsync(TweakCatalog.Current.Get("network.dns.cloudflare")!));
        _net.Devices = [FakeConnection.Adapter(AdapterKind.Cable, dns: "1.1.1.1 1.0.0.1")];
        _net.Silent.UnionWith(["1.1.1.1", "1.0.0.1"]);
        var card = (await Page()).Connection;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(Text("Net_CheckDo_OwnDns", "Cloudflare", DateText.Date(DateTime.Now)), card.Advice);
        Assert.Equal(Text("Confirm_Undo"), card.NextText);
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal("192.168.1.1", NameServer);
        // The result was about the servers that are gone.
        Assert.Equal((Text("Net_CheckDnsChanged"), null, 0), (card.Verdict, card.NextText, card.Rows.Count));
    });

    /// <summary>In a hotel that lets only its own DNS server through, the preset is the cause: undoing it is the step, not a restart of the router.</summary>
    [Fact]
    public void APresetTheNetworkBlocksIsUndone() => SingleThread.Run(async () =>
    {
        _fx.Pc.Network.SetDns(Nic, null);
        Assert.True(await _fx.Runner.ApplyAsync(TweakCatalog.Current.Get("network.dns.cloudflare")!));
        _net.Devices = [FakeConnection.Adapter(AdapterKind.Wifi, dns: "1.1.1.1 1.0.0.1")];
        _net.Silent.UnionWith(["1.1.1.1", "1.0.0.1", "9.9.9.9"]);
        var card = (await Page()).Connection;
        await card.ToggleCommand.ExecuteAsync(null);
        var own = Text("Net_CheckDo_OwnDns", "Cloudflare", DateText.Date(DateTime.Now));
        Assert.Equal((Text("Net_CheckSays_ServersSilent"), $"{Text("Net_CheckRouterAnswers")} {own}", Text("Confirm_Undo")), (card.Verdict, card.Advice, card.NextText));

        // The router's DNS is silent too: the line may be down, or the network blocks the servers. Both are said.
        _net.Silent.Add(FakeConnection.Router);
        _net.RouterAnswersPing = true;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal((Text("Net_CheckSays_LineDown"), $"{Text("Net_CheckDo_LineDown")} {Text("Net_CheckNetworkDns")} {own}", Text("Confirm_Undo")), (card.Verdict, card.Advice, card.NextText));
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal("", NameServer);
    });

    /// <summary>The same with servers somebody entered by hand: back to automatic, through the DNS choice with its question.</summary>
    [Fact]
    public void ServersEnteredByHandGoBackToAutomatic() => SingleThread.Run(async () =>
    {
        _fx.Pc.Network.SetDns(Nic, ["192.0.2.53"]);
        _net.Devices = [FakeConnection.Adapter(AdapterKind.Wifi, dns: "192.0.2.53")];
        _net.Silent.UnionWith(["192.0.2.53", "1.1.1.1", "9.9.9.9"]);
        var card = (await Page()).Connection;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(($"{Text("Net_CheckRouterAnswers")} {Text("Net_CheckDo_Automatic")}", Text("Net_CheckUseAutomatic")), (card.Advice, card.NextText));

        // The question was answered with no: nothing changed.
        _fx.Dialogs.ConfirmApplyResult = null;
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal(("192.0.2.53", Text("Net_CheckSays_ServersSilent")), (NameServer, card.Verdict));
        _fx.Dialogs.ConfirmApplyResult = new ConfirmResult(false);
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal(("", Text("Net_CheckDnsChanged")), (NameServer, card.Verdict));
    });

    /// <summary>The servers are the network's own already: another choice cannot help, the router can.</summary>
    [Fact]
    public void WithAutomaticServersTheRouterIsRestarted() => SingleThread.Run(async () =>
    {
        _fx.Pc.Network.SetDns(Nic, null);
        _net.Devices = [FakeConnection.Adapter(AdapterKind.Wifi, dns: "192.0.2.53")];
        _net.Silent.UnionWith(["192.0.2.53", "1.1.1.1", "9.9.9.9"]);
        var card = (await Page()).Connection;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal((Text("Net_CheckSays_ServersSilent"), Text("Net_CheckDo_LineDown"), null), (card.Verdict, card.Advice, card.NextText));
    });

    /// <summary>Servers of the router or set elsewhere: the step is the public server that answered, through the DNS choice with its question.</summary>
    [Fact]
    public void DeadServersOfOthersAreReplaced() => SingleThread.Run(async () =>
    {
        _fx.Pc.Network.SetDns(Nic, null);
        _net.Silent.UnionWith([FakeConnection.Router, "1.1.1.1"]);
        var card = (await Page()).Connection;
        await card.ToggleCommand.ExecuteAsync(null);
        Assert.Equal((Text("Net_CheckDo_ServersSilent", "Quad9"), Text("Net_CheckUseDns", "Quad9")), (card.Advice, card.NextText));
        // The button waits for the change, so the old result goes only after it.
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal("9.9.9.9,149.112.112.112", NameServer);
        Assert.Equal(1, _fx.Dialogs.ConfirmApplyCalls);
        Assert.Equal((Text("Net_CheckDnsChanged"), 0), (card.Verdict, card.Rows.Count));
    });

    /// <summary>The services on fakes have no network: a page a test forgot to give one fails instead of contacting an address.</summary>
    [Fact]
    public void TheFakesHaveNoNetwork() => Assert.Throws<InvalidOperationException>(() => _fx.Services.Connection);
}
