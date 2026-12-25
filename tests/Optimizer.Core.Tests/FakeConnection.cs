using System.Net;
using Optimizer.Core.Network;

namespace Optimizer.Core.Tests;

/// <summary>
/// A made-up network for the connection check: everything answers until a test breaks it. It notes what was asked, so a
/// test can say which addresses a check contacts. Nothing reaches a real network.
/// </summary>
internal sealed class FakeConnection : IConnectionProbe
{
    public const string Router = "192.168.1.1", RouterV6 = "fe80::1%7", Own = "192.168.1.20";

    public List<ConnectionAdapter> Devices { get; set; } = [Adapter(AdapterKind.Wifi)];

    /// <summary>What does not answer: routers and DNS servers by address.</summary>
    public HashSet<string> Silent { get; } = [];

    /// <summary>The router answers the ping although it is among the silent ones: only its DNS does not work.</summary>
    public bool RouterAnswersPing { get; set; }

    /// <summary>The line behind the router is down: no public DNS server and no page answers.</summary>
    public bool LineDown { get; set; }

    /// <summary>Windows finds names; null: as soon as one of the DNS servers in use answers.</summary>
    public bool? WindowsFindsNames { get; set; }

    public WebAnswer MicrosoftPage { get; set; } = WebAnswer.Expected;
    public WebAnswer MozillaPage { get; set; } = WebAnswer.Expected;

    /// <summary>Null: no proxy is set. Otherwise what Microsoft's page answers without it.</summary>
    public WebAnswer? WithoutProxy { get; set; }

    /// <summary>Waits here before the pages, for tests that stop or watch a running check.</summary>
    public Func<CancellationToken, Task> BeforePages { get; set; } = _ => Task.CompletedTask;

    /// <summary>Every question, in order: "ping x", "lookup name", "dns server name", "open address" ("direct" without the proxy).</summary>
    public List<string> Asked { get; } = [];

    public static ConnectionAdapter Adapter(AdapterKind kind, bool connected = true, string addresses = Own, string routers = Router, string dns = Router, bool fixedAddress = false) =>
        new(kind, connected, Parse(addresses), Parse(routers), Parse(dns), fixedAddress);

    private static List<IPAddress> Parse(string list) => list.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(IPAddress.Parse).ToList();

    public IReadOnlyList<ConnectionAdapter> Adapters() => Devices;

    public Task<bool> ReachesAsync(IPAddress router, CancellationToken ct) => Ask($"ping {router}", RouterAnswersPing || !Silent.Contains(router.ToString()));

    public Task<bool> LooksUpAsync(string name, CancellationToken ct) =>
        Ask($"lookup {name}", WindowsFindsNames ?? Devices.Where(d => d.Connected).SelectMany(d => d.DnsServers).Any(Answers));

    public Task<bool> AnswersAsync(IPAddress server, string name, CancellationToken ct) => Ask($"dns {server} {name}", Answers(server));

    private bool Answers(IPAddress server) => !Silent.Contains(server.ToString()) && !(LineDown && !ConnectionCheck.IsPrivate(server));

    public async Task<WebAnswer> OpensAsync(WebTest test, bool withoutProxy, CancellationToken ct)
    {
        await Ask($"open {test.Address}{(withoutProxy ? " direct" : "")}", true);
        await BeforePages(ct);
        ct.ThrowIfCancellationRequested();
        return LineDown ? WebAnswer.None : withoutProxy ? WithoutProxy ?? WebAnswer.None : test == ConnectionCheck.Microsoft ? MicrosoftPage : MozillaPage;
    }

    public bool ProxySet() => WithoutProxy is not null;

    private Task<bool> Ask(string question, bool answer)
    {
        lock (Asked) Asked.Add(question);
        return Task.FromResult(answer);
    }
}
