using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>One line of the connection check: the place, how it did and what was found there.</summary>
public sealed record ConnectionRow(string Name, string StateName, string Text, PartState State)
{
    public bool IsOk => State == PartState.Ok;
    public bool IsNote => State == PartState.Note;
    public bool IsProblem => State == PartState.Problem;
    public bool IsNotChecked => State == PartState.NotChecked;

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Name}: {StateName}. {Text}";
}

/// <summary>What to do about the result: a sentence, and a button where Tunero or Windows has the step.</summary>
internal sealed record ConnectionStep(string Advice, string? Button = null, Func<Task>? Run = null);

/// <summary>
/// "Check the internet connection" on Tools, tab Network: the five places of <see cref="ConnectionCheck"/>, a verdict, and
/// the one step that fits. It runs only when the user starts it, changes nothing, and keeps nothing.
/// </summary>
public sealed partial class ConnectionViewModel : ObservableObject
{
    private readonly IPageHost _owner;
    private readonly Func<IConnectionProbe> _probe;
    private readonly Func<string, Task> _runFix;
    private readonly Action<string> _openSettings;
    private readonly Func<ConnectionReport, ConnectionStep> _dnsStep;
    private CancellationTokenSource? _cancel;
    private ConnectionReport? _last;
    private ConnectionStep? _step;

    /// <param name="probe">The questions to the network; tests give a made-up one.</param>
    /// <param name="runFix">Runs a repair of this tab by its id, with its own question.</param>
    /// <param name="openSettings">Opens a page of Windows Settings.</param>
    /// <param name="dnsStep">The step when no DNS server in use answers: only the DNS choice beside this card knows who set them.</param>
    internal ConnectionViewModel(IPageHost owner, Func<IConnectionProbe> probe, Func<string, Task> runFix, Action<string> openSettings, Func<ConnectionReport, ConnectionStep> dnsStep) =>
        (_owner, _probe, _runFix, _openSettings, _dnsStep) = (owner, probe, runFix, openSettings, dnsStep);

    internal Action<string> Say { get; init; } = Announcer.Say;
    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    private bool _isRunning;

    [ObservableProperty] private string _status = "";

    /// <summary>Where the connection breaks, or that it works; empty before the first check.</summary>
    [ObservableProperty] private string _verdict = "";

    [ObservableProperty] private string _advice = "";

    /// <summary>The button of the next step; null when there is nothing to press.</summary>
    [ObservableProperty] private string? _nextText;

    public ObservableCollection<ConnectionRow> Rows { get; } = [];

    /// <summary>One button for start and stop, so the keyboard focus stays on it.</summary>
    public string ButtonText => Loc.Instance[IsRunning ? "Common_Stop" : _last is null ? "Net_CheckStart" : "Net_CheckAgain"];

    /// <summary>Another language: the button and the last result again.</summary>
    public void Relabel()
    {
        OnPropertyChanged(nameof(ButtonText));
        if (!IsRunning && _last is { } last) Show(last);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleAsync()
    {
        if (IsRunning)
        {
            _cancel?.Cancel();
            return;
        }
        using var cancel = _cancel = new CancellationTokenSource();
        var token = cancel.Token;
        IsRunning = true;
        Clear();
        try
        {
            var progress = new Progress<ConnectionPart>(part =>
            {
                if (IsRunning) Status = Loc.Instance.Format("Net_CheckRunning", Loc.Instance[$"Net_Check{part}"]);
            });
            // Listing the adapters can take a moment: not on the window's thread.
            var report = await Task.Run(() => ConnectionCheck.RunAsync(_probe(), progress, token), token);
            // Which places failed, without any address.
            Log.Info("network", "connection check", new { cause = report.Cause?.ToString() ?? "none", states = string.Join(",", report.Parts.Select(p => p.State)), vpn = report.VpnConnected });
            Show(report);
            Say($"{Verdict} {Advice}");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Verdict = Loc.Instance["Net_CheckStopped"];
        }
        catch (Exception ex)
        {
            Log.Warn("network", $"connection check: {ex.Message}");
            Verdict = Loc.Instance.Format("Result_Error", ex.Message);
        }
        finally
        {
            IsRunning = false;
            Status = "";
            _cancel = null;
        }
    }

    private void Clear()
    {
        _last = null;
        _step = null;
        (Status, Verdict, Advice, NextText) = ("", "", "", null);
        Rows.Clear();
    }

    /// <summary>The notes of a working connection that have a step of their own, the more important first.</summary>
    private static readonly ConnectionFinding[] NotesWithAdvice = [ConnectionFinding.OnlyIpv6, ConnectionFinding.OnlyTestBlocked, ConnectionFinding.SomeServersSilent];

    /// <summary>Behind the router, where a VPN carries the connection, it is the first thing to turn off.</summary>
    private static readonly ConnectionFinding[] VpnCanCause =
        [ConnectionFinding.LineDown, ConnectionFinding.NoServers, ConnectionFinding.ServersSilent, ConnectionFinding.LookupFails, ConnectionFinding.WebBlocked];

    internal void Show(ConnectionReport report)
    {
        var l = Loc.Instance;
        _last = report;
        OnPropertyChanged(nameof(ButtonText));
        Rows.Clear();
        foreach (var part in report.Parts)
            Rows.Add(new ConnectionRow(l[$"Net_Check{part.Part}"], l[$"Net_CheckState_{part.State}"],
                part.Values.Count > 0 ? l.Format($"Net_CheckIs_{part.Finding}_At", string.Join(", ", part.Values)) : l[$"Net_CheckIs_{part.Finding}"], part.State));
        Verdict = l[$"Net_CheckSays_{report.Cause?.ToString() ?? "Works"}"];
        _step = StepFor(report);
        Advice = report.VpnConnected && report.Cause is { } cause && VpnCanCause.Contains(cause) ? $"{l["Net_CheckVpn"]} {_step.Advice}" : _step.Advice;
        NextText = _step.Button;
    }

    private ConnectionStep StepFor(ConnectionReport report)
    {
        var l = Loc.Instance;
        var finding = report.Cause ?? NotesWithAdvice.Cast<ConnectionFinding?>().FirstOrDefault(n => report.Parts.Any(p => p.Finding == n));
        if (finding is ConnectionFinding.ServersSilent or ConnectionFinding.NoServers) return _dnsStep(report);
        // A router without an address to go through gets a new one the same way as a PC without one.
        var advice = l[$"Net_CheckDo_{(finding is ConnectionFinding.NoRouter ? ConnectionFinding.NoAddress : finding)?.ToString() ?? "Works"}"];
        ConnectionStep Settings(string text, string page) => new(advice, l[text], () => Done(() => _openSettings(page)));
        ConnectionStep Fix(string id) => new(advice, l[$"Quick_{id}"], () => _runFix(id));
        return finding switch
        {
            ConnectionFinding.NotConnected or ConnectionFinding.FixedWithoutRouter => Settings("Net_CheckOpenNetwork", "ms-settings:network"),
            ConnectionFinding.NoAdapter => Settings("Net_CheckOpenNetwork", "ms-settings:network-advancedsettings"),
            ConnectionFinding.NoAddress or ConnectionFinding.NoRouter or ConnectionFinding.OnlyIpv6 => Fix("IpRenew"),
            ConnectionFinding.LookupFails => Fix("Dns"),
            ConnectionFinding.WebBlocked => Fix("Winsock"),
            ConnectionFinding.ProxyFails => Settings("Net_CheckOpenProxy", "ms-settings:network-proxy"),
            ConnectionFinding.SignInPage => new(advice, l["Net_CheckOpenSignIn"], () => Done(() => _owner.OpenLink(ConnectionCheck.SignInAddress))),
            _ => new(advice),
        };
    }

    private static Task Done(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    /// <summary>Presses the button of the next step: a repair asks first as from its own card, everything else only opens a page.</summary>
    [RelayCommand]
    private async Task NextAsync()
    {
        if (_step?.Run is { } run) await run();
    }

    /// <summary>The result as text, for someone who helps. This PC's public address is never in it.</summary>
    [RelayCommand]
    private void Copy()
    {
        if (_last is null) return;
        var text = new StringBuilder(Loc.Instance["Net_Check"]).Append(" (Tunero ").Append(AppInfo.Version.ToString(3)).AppendLine(")");
        foreach (var row in Rows) text.AppendLine(row.ToString());
        text.AppendLine(Verdict).Append(Advice);
        if (CopyText(text.ToString())) _owner.ShowResult(Loc.Instance["Bench_Copied"], InfoBarSeverity.Success);
        else _owner.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    /// <summary>Developer aid (--connection-demo): a finished check of a made-up network; nothing is asked or sent.</summary>
    internal void ShowDemo(string which)
    {
        static PartResult Part(ConnectionPart part, PartState state, ConnectionFinding finding, params string[] values) => new(part, state, finding, values);
        PartResult[] parts =
        [
            Part(ConnectionPart.Adapter, PartState.Ok, ConnectionFinding.Wifi),
            Part(ConnectionPart.Address, PartState.Ok, ConnectionFinding.HasAddress, "192.168.178.24"),
            Part(ConnectionPart.Router, PartState.Ok, ConnectionFinding.RouterReached, "192.168.178.1"),
            Part(ConnectionPart.Names, PartState.Ok, ConnectionFinding.NamesFound, "192.168.178.1"),
            Part(ConnectionPart.Web, PartState.Ok, ConnectionFinding.WebReached),
        ];
        var unchecked_ = Part(ConnectionPart.Web, PartState.NotChecked, ConnectionFinding.NotChecked);
        Show(which switch
        {
            "works" => new ConnectionReport([parts[0], parts[1], Part(ConnectionPart.Router, PartState.Note, ConnectionFinding.RouterSilent, "192.168.178.1"), parts[3], parts[4]], null, false, null),
            "router" => new ConnectionReport([parts[0], parts[1], Part(ConnectionPart.Router, PartState.Problem, ConnectionFinding.RouterDead, "192.168.178.1"),
                Part(ConnectionPart.Names, PartState.Problem, ConnectionFinding.LineDown), unchecked_], ConnectionFinding.RouterDead, false, null),
            _ => new ConnectionReport([parts[0], parts[1], parts[2], Part(ConnectionPart.Names, PartState.Problem, ConnectionFinding.ServersSilent, "192.0.2.53"), unchecked_],
                ConnectionFinding.ServersSilent, true, ConnectionCheck.PublicServers[1]),
        });
    }
}
