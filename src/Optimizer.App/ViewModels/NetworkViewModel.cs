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

/// <summary>A network drive of the signed-in user, with what a screen reader says for its copy button.</summary>
public sealed record NetworkDriveRow(string Letter, string Path, string CopyName)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Letter} {Path}";
}

/// <summary>The DNS servers and the DNS test (Tools, tab Network); the network repairs beside them are rows of <see cref="ToolsViewModel"/>.</summary>
public sealed partial class NetworkViewModel(IPageHost owner, AppServices services) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Tools];

    private ConnectionViewModel? _connection;

    /// <summary>The connection check at the top of the tab.</summary>
    public ConnectionViewModel Connection => _connection ??= new ConnectionViewModel(Owner, ConnectionProbe, RunFix, OpenSettings, DnsStep);

    /// <summary>The check's questions to the network; tests give their own.</summary>
    internal Func<IConnectionProbe> ConnectionProbe { get; init; } = () => services.Connection;

    /// <summary>Runs a network repair by its id (they are rows of <see cref="ToolsViewModel"/>).</summary>
    internal Func<string, Task<bool>> RunFix { get; init; } = _ => Task.FromResult(false);

    /// <summary>Opens a page of Windows Settings.</summary>
    internal Action<string> OpenSettings { get; init; } = _ => { };

    /// <summary>
    /// No DNS server in use answers: undo the preset Tunero set, when those are its servers, use the public server that did
    /// answer, or go back to the network's own. All ask first, as the choice below does.
    /// </summary>
    private ConnectionStep DnsStep(ConnectionReport report)
    {
        var l = Loc.Instance;
        var silent = report[ConnectionPart.Names].Values;
        // Not a single answer: the line may be down, or this network blocks the servers set on this PC.
        var lineDown = report.Cause == ConnectionFinding.LineDown;
        var other = report.AnsweringServer is { } server ? DnsChoices.FirstOrDefault(c => c.Item.Tweak.Id == DnsBenchmark.PresetFor(server)) : null;
        var why = lineDown ? $"{l["Net_CheckDo_LineDown"]} {l["Net_CheckNetworkDns"]} " : report.AnsweringServer is not null && other is null ? $"{l["Net_CheckRouterAnswers"]} " : "";
        if (DnsChoices.FirstOrDefault(c => c.Item.HasBackup && (lineDown ? c.Item.IsOn : DnsPresets.ServersOf(c.Item.Tweak).Any(s => silent.Contains(s.ToString())))) is { } own && SetOn(own) is { } date)
            return new(why + l.Format("Net_CheckDo_OwnDns", own.Name, date), l["Confirm_Undo"], async () => await Owner.Runner.UndoAsync(own.Item.Tweak) ? "Net_CheckDnsChanged" : null);
        if (other is not null) return new(l.Format("Net_CheckDo_ServersSilent", other.Name), l.Format("Net_CheckUseDns", other.Name), () => UseDnsAsync(other));
        if (report.Cause == ConnectionFinding.NoServers) return new(l["Net_CheckDo_NoServers"]);
        return DnsChoices.FirstOrDefault(c => c.Item.Tweak.Subject is null) is { } automatic && !IsFullyOn(automatic.Item.Status_)
            ? new(why + l["Net_CheckDo_Automatic"], l["Net_CheckUseAutomatic"], () => UseDnsAsync(automatic))
            : new(l["Net_CheckDo_LineDown"]);
    }

    /// <summary>The choice below as the connection check's step: that waits for the change, to say what was done.</summary>
    private async Task<string?> UseDnsAsync(DnsChoice choice)
    {
        // A scan since the check has built the choices again.
        _selectedDns = DnsChoices.FirstOrDefault(c => c.Item.Key == choice.Item.Key) ?? choice;
        OnPropertyChanged(nameof(SelectedDns));
        return await ChooseDnsAsync(_selectedDns) ? "Net_CheckDnsChanged" : null;
    }

    /// <summary>When Tunero last set the preset; null when its backup cannot be read.</summary>
    private string? SetOn(DnsChoice choice)
    {
        try
        {
            return services.Store.Get(choice.Item.Tweak.Id) is { } backup ? DateText.Date(backup.LastApplied.LocalDateTime) : null;
        }
        catch (Optimizer.Core.Backup.BackupUnreadableException)
        {
            return null;
        }
    }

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
        // A preset counts as chosen when only a part of its servers is set (IPv4 ones from before Tunero set both, or an
        // adapter that came later). "Automatic" needs all of it: IPv6 is automatic on most PCs whose IPv4 servers are set by hand.
        _selectedDns = DnsChoices.FirstOrDefault(c => IsFullyOn(c.Item.Status_)) ?? DnsChoices.FirstOrDefault(c => c.Item.IsOn && c.Item.Tweak.Subject is not null);
        DnsIsCustom = _selectedDns is null && DnsChoices.Count > 0;
        OnPropertyChanged(nameof(SelectedDns));
        ShowOtherDns();
    }

    private static bool IsFullyOn(TweakStatus status) => status.IsOn && status.State != TweakState.Partial;

    /// <summary>Where lookups still go beside the chosen preset; null when all its adapters ask only its servers.</summary>
    [ObservableProperty] private string? _otherDnsText;

    /// <summary>The button that sets the preset's missing servers; null when there is nothing to add.</summary>
    [ObservableProperty] private string? _completeDnsText;

    private void ShowOtherDns()
    {
        var others = SelectedDns is { } chosen && _dnsServers is { } inUse && ReferenceEquals(_dnsReadFor, Owner.DeviceStates) ? DnsPresets.OthersInUse(chosen.Item.Tweak, inUse) : [];
        if (others.Count == 0)
        {
            (OtherDnsText, CompleteDnsText) = (null, null);
            return;
        }
        var l = Loc.Instance;
        var names = others.All(ConnectionCheck.IsPrivate) ? l.Format("Net_DnsRouter", Addresses(others)) : Addresses(others);
        var partly = SelectedDns!.Item.Status_.State == TweakState.Partial;
        var ipv6 = others.All(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6);
        OtherDnsText = l.Format(partly && ipv6 ? "Net_DnsOtherIpv6" : "Net_DnsOther", names);
        CompleteDnsText = !partly ? null : l[ipv6 ? "Net_DnsAddIpv6" : "Net_DnsSetAll"];
    }

    /// <summary>Sets the servers of the chosen preset that are missing (with the usual confirmation); the ones already set keep their backup.</summary>
    [RelayCommand]
    private async Task CompleteDnsAsync()
    {
        if (SelectedDns is { } choice) await Owner.Runner.ApplyAsync(choice.Item.Tweak);
    }

    private async Task<bool> ChooseDnsAsync(DnsChoice choice)
    {
        // Not inside the combo box's selection change: the confirmation dialog opens from here.
        await Task.Yield();
        return await Owner.Runner.InTurnAsync(() => SetDnsAsync(choice));
    }

    /// <summary>False when the servers are still the ones from before.</summary>
    private async Task<bool> SetDnsAsync(DnsChoice choice)
    {
        var undone = false;
        try
        {
            // The rescan that ran at the click built the choices again: what is set now is on the new ones.
            choice = DnsChoices.FirstOrDefault(c => c.Item.Key == choice.Item.Key) ?? choice;
            if (IsFullyOn(choice.Item.Status_)) return false;
            if (!ChangeGate.Instance.CanChange)
            {
                Owner.ShowResult(Loc.Instance["Change_Busy"]);
                return false;
            }
            // Presets block each other while one has a backup: undo the one this app set first.
            if (DnsChoices.FirstOrDefault(c => c.Item.HasBackup && !ReferenceEquals(c, choice)) is { } current)
            {
                if (!await Owner.Runner.UndoAsync(current.Item.Tweak)) return false;
                undone = true;
                // The undo starts a rescan, and no change can run while it does: wait for it (it also brings the facts the
                // check below needs up to date) instead of having the apply refused as busy.
                // Not ScanCommand: a call during that rescan asks for one more, a full one, and the apply waited for it.
                await Owner.ScanInProgress;
                // Undo brings back the servers from before, which may already be the choice (usually automatic).
                var facts = Owner.Facts;
                if (IsFullyOn(await Task.Run(() => services.Engine.Detect(choice.Item.Tweak, facts)))) return true;
            }
            return await Owner.Runner.ApplyAsync(choice.Item.Tweak) || undone;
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

    protected override Task RelabelAsync()
    {
        BuildRows();
        Connection.Relabel();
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
        ShowDrives(NetworkDrives.Of(services.Context.Registry), NetworkDrives.AreLinked(services.Context.Registry));
    }

    /// <summary>The user's network drives; their card shows only when there are some.</summary>
    public ObservableCollection<NetworkDriveRow> Drives { get; } = [];

    [ObservableProperty] private string _drivesText = "";

    private void ShowDrives(IReadOnlyList<NetworkDrive> drives, bool linked)
    {
        var rows = drives.Select(d => new NetworkDriveRow(d.Letter, d.Path, Loc.Instance.Format("Net_DrivesCopyName", d.Letter))).ToList();
        if (!Drives.SequenceEqual(rows))
        {
            Drives.Clear();
            foreach (var row in rows) Drives.Add(row);
        }
        DrivesText = Loc.Instance[linked ? "Net_DrivesLinked" : "Net_DrivesHidden"];
    }

    /// <summary>Copies the path of a network drive, to enter it where the letter is missing.</summary>
    [RelayCommand]
    private void CopyDrivePath(NetworkDriveRow? drive)
    {
        if (drive is null) return;
        if (CopyText(drive.Path)) Owner.ShowResult(Loc.Instance["Net_DrivesCopied"], Wpf.Ui.Controls.InfoBarSeverity.Success);
        else Owner.ShowResult(Loc.Instance["Log_CopyFailed"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    /// <summary>Puts text on the clipboard; tests give their own.</summary>
    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;

    /// <summary>Developer aid (--connection-demo drives): two made-up network drives; nothing is connected.</summary>
    internal void ShowDrivesDemo() => ShowDrives([new("M:", @"\\nas\movies"), new("Z:", @"\\nas\backup")], linked: false);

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
        ShowOtherDns();
        CurrentDnsDetail = detail;
        CurrentDns = servers.Count == 0 ? Loc.Instance["Net_NoDns"]
            : servers.All(ConnectionCheck.IsPrivate) ? Loc.Instance.Format("Net_DnsRouter", Addresses(servers))
            : detail;
    }

    /// <summary>Link-local addresses are left out of the short line, unless they are all there is ("Your router ()" said nothing).</summary>
    private static string Addresses(IReadOnlyList<System.Net.IPAddress> servers) =>
        string.Join(", ", servers.Any(s => !s.IsIPv6LinkLocal) ? servers.Where(s => !s.IsIPv6LinkLocal) : servers);

    [ObservableProperty] private string? _currentDnsDetail;

    /// <summary>The DNS servers of this PC's network adapters; tests give their own.</summary>
    internal Func<IReadOnlyList<System.Net.IPAddress>> CurrentServers { get; init; } = DnsBenchmark.CurrentServers;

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
