using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

// ---------------- Tools, tab Network ----------------

public sealed record DnsResultRow(string Name, string Server, string Median, string Best, string Answered)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;
}

/// <summary>The DNS servers and the DNS test (Tools, tab Network); the network repairs beside them are rows of <see cref="ToolsViewModel"/>.</summary>
public sealed partial class NetworkViewModel(IPageHost owner, AppServices services) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Tools];

    public ObservableCollection<TweakItemViewModel> DnsOptions { get; } = [];
    public ObservableCollection<DnsResultRow> DnsResults { get; } = [];

    [ObservableProperty] private string _currentDns = "";
    [ObservableProperty] private string _benchmarkStatus = "";

    /// <summary>The DNS presets as one choice: only one can be in use, so a list of switches said the wrong thing.</summary>
    public ObservableCollection<DnsChoice> DnsChoices { get; } = [];

    /// <summary>Shown when no preset matches the servers in use (set by hand or by another program).</summary>
    [ObservableProperty] private bool _dnsIsCustom;

    private DnsChoice? _selectedDns;

    /// <summary>Bound to the DNS combo box: choosing an entry undoes the preset this app set (if any) and applies the new one.</summary>
    public DnsChoice? SelectedDns
    {
        get => _selectedDns;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedDns)) return;
            _selectedDns = value;
            OnPropertyChanged();
            ChooseDnsAsync(value).Forget("DNS choice");
        }
    }

    /// <summary>Opens the explanation of the DNS presets (one page for all of them) in the details pane.</summary>
    [RelayCommand]
    private void ShowDnsDetails() => Owner.SelectedItem = (SelectedDns ?? DnsChoices.FirstOrDefault())?.Item;

    private void ShowDnsSelection()
    {
        _selectedDns = DnsChoices.FirstOrDefault(c => c.Item.IsOn);
        DnsIsCustom = _selectedDns is null && DnsChoices.Count > 0;
        OnPropertyChanged(nameof(SelectedDns));
    }

    private async Task ChooseDnsAsync(DnsChoice choice)
    {
        // Not inside the combo box's selection change: the confirmation dialog opens from here.
        await Task.Yield();
        await Owner.Runner.InTurnAsync(() => SetDnsAsync(choice));
    }

    private async Task SetDnsAsync(DnsChoice choice)
    {
        try
        {
            // The rescan that ran at the click built the choices again: what is set now is on the new ones.
            choice = DnsChoices.FirstOrDefault(c => c.Item.Key == choice.Item.Key) ?? choice;
            if (choice.Item.IsOn) return;
            if (!ChangeGate.Instance.CanChange)
            {
                Owner.ShowResult(Loc.Instance["Change_Busy"]);
                return;
            }
            // Presets block each other while one has a backup: undo the one this app set first.
            if (DnsChoices.FirstOrDefault(c => c.Item.HasBackup && !ReferenceEquals(c, choice)) is { } current)
            {
                if (!await Owner.Runner.UndoAsync(current.Item.Tweak)) return;
                // The undo starts a rescan, and no change can run while it does: wait for it (it also brings the facts the
                // check below needs up to date) instead of having the apply refused as busy.
                // Not ScanCommand: a call during that rescan asks for one more, a full one, and the apply waited for it.
                await Owner.ScanInProgress;
                // Undo brings back the servers from before, which may already be the choice (usually automatic).
                var facts = Owner.Facts;
                if ((await Task.Run(() => services.Engine.Detect(choice.Item.Tweak, facts))).IsOn) return;
            }
            await Owner.Runner.ApplyAsync(choice.Item.Tweak);
        }
        finally
        {
            // A cancelled dialog shows the servers in use again; after a change the rescan rebuilds the list.
            ShowDnsSelection();
        }
    }

    protected override Task LoadAsync()
    {
        BuildRows();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Rebuilt after every scan and switch (device states come from the main scan), once the page was opened: until
    /// then nobody sees the rows, and opening the page builds them.
    /// </summary>
    public void Rebuild()
    {
        if (WasLoaded) BuildRows();
    }

    private void BuildRows()
    {
        DnsOptions.Clear();
        foreach (var t in Owner.CatalogItems(t => t.Id.StartsWith("network.dns.", StringComparison.Ordinal))) DnsOptions.Add(t);
        DnsChoices.Clear();
        // Automatic (from the router) first, then the public resolvers in catalog order.
        foreach (var t in DnsOptions.OrderBy(t => t.Tweak.Subject is null ? 0 : 1))
            DnsChoices.Add(new DnsChoice(t, t.Tweak.Subject ?? Loc.Instance["Net_DnsAutomatic"]));
        ShowDnsSelection();
        ShowCurrentDnsAsync().Forget("current DNS servers");
    }

    /// <summary>The scan whose DNS servers were read (its device states), and those servers; null before the first read ended.</summary>
    private IReadOnlyList<TweakStatus>? _dnsReadFor;

    private IReadOnlyList<System.Net.IPAddress>? _dnsServers;

    /// <summary>
    /// The DNS servers in use, read off the UI thread (it asks every network adapter) once per scan: a DNS choice rescans,
    /// and a switch, Ignore or the language only builds the rows again, which shows the servers already read.
    /// </summary>
    private async Task ShowCurrentDnsAsync()
    {
        if (ReferenceEquals(_dnsReadFor, Owner.DeviceStates) && _dnsServers is { } known)
        {
            ShowDns(known);
            return;
        }
        var scan = Owner.DeviceStates;
        _dnsReadFor = scan;
        _dnsServers = null;
        IReadOnlyList<System.Net.IPAddress> servers;
        try
        {
            servers = await Task.Run(CurrentServers);
        }
        catch (Exception)
        {
            servers = [];
        }
        // A read for an older scan that ends after a newer one started shows nothing.
        if (!ReferenceEquals(_dnsReadFor, scan)) return;
        _dnsServers = servers;
        ShowDns(servers);
    }

    private void ShowDns(IReadOnlyList<System.Net.IPAddress> servers)
    {
        // The router's own address (or a link-local one) means nothing to most people: "Your router", the addresses in the tooltip.
        var detail = string.Join(", ", servers);
        // Link-local addresses are left out of the short line, unless they are all there is ("Your router ()" said nothing).
        var shown = servers.Where(s => !s.IsIPv6LinkLocal).ToList();
        if (shown.Count == 0) shown = [.. servers];
        CurrentDns = servers.Count == 0 ? Loc.Instance["Net_NoDns"]
            : servers.All(IsLocal) ? Loc.Instance.Format("Net_DnsRouter", string.Join(", ", shown))
            : detail;
        CurrentDnsDetail = detail;
    }

    [ObservableProperty] private string? _currentDnsDetail;

    /// <summary>The DNS servers of this PC's network adapters; tests give their own.</summary>
    internal Func<IReadOnlyList<System.Net.IPAddress>> CurrentServers { get; init; } = DnsBenchmark.CurrentServers;

    /// <summary>An address in the home network: private IPv4 ranges, link-local or unique-local IPv6.</summary>
    private static bool IsLocal(System.Net.IPAddress a)
    {
        if (a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal || a.IsIPv6SiteLocal) return true;
        if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }

    private string? _fastestPresetId;
    [ObservableProperty] private string? _fastestText;

    /// <summary>Turns on the DNS preset of the fastest public server from the benchmark (with the usual confirmation).</summary>
    [RelayCommand]
    private void UseFastest()
    {
        if (DnsChoices.FirstOrDefault(c => c.Item.Tweak.Id == _fastestPresetId) is { } preset) SelectedDns = preset;
        FastestText = null;
    }

    [RelayCommand]
    private async Task RunDnsBenchmarkAsync()
    {
        FastestText = null;
        IsWorking = true;
        DnsResults.Clear();
        try
        {
            var current = (await Task.Run(CurrentServers)).Select((a, i) => (Loc.Instance.Format("Net_CurrentServer", i + 1), a));
            var servers = current.Concat(DnsBenchmark.PublicServers).DistinctBy(s => s.Item2).ToList();
            var progress = new Progress<string>(name => BenchmarkStatus = Loc.Instance.Format("Net_Testing", name));
            var results = await Task.Run(() => DnsBenchmark.RunAsync(servers, 2, progress));
            var best = results.FirstOrDefault(r => r.MedianMs is not null);
            // A preset for the fastest server, unless it is already in use.
            _fastestPresetId = best is null ? null : DnsBenchmark.PresetFor(best.Server);
            var preset = DnsOptions.FirstOrDefault(o => o.Tweak.Id == _fastestPresetId);
            // Offered unless it is in use already; choosing it undoes another preset of this app first.
            FastestText = preset is { IsOn: false } ? Loc.Instance.Format("Net_UseFastest", preset.Tweak.Subject ?? best!.Name) : null;
            foreach (var r in results)
                DnsResults.Add(new DnsResultRow(r.Name, r.Server.ToString(), r.MedianMs is { } m ? $"{m:0.0} ms" : Loc.Instance["Net_NoAnswer"],
                    r.BestMs is { } b ? $"{b:0.0} ms" : "", $"{r.Answered}/{r.Sent}"));
            BenchmarkStatus = Loc.Instance["Net_BenchmarkDone"];
        }
        catch (Exception ex)
        {
            BenchmarkStatus = Loc.Instance.Format("Result_Error", ex.Message);
        }
        finally
        {
            IsWorking = false;
        }
    }
}

/// <summary>One entry of the DNS combo box: the preset's row (state, explanation) and its short name.</summary>
public sealed record DnsChoice(TweakItemViewModel Item, string Name)
{
    // What screen readers announce for this item in a combo box.
    public override string ToString() => Name;
}
