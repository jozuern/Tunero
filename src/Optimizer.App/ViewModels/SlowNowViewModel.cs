using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Activity;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Tools;

namespace Optimizer.App.ViewModels;

/// <summary>One thing that is overloaded: what, by which program, and what to do about it.</summary>
public sealed partial class SlowRow(SlowCause cause, string title, string program) : ObservableObject
{
    public SlowCause Cause { get; } = cause;
    public string Title { get; } = title;

    /// <summary>The program with the largest share, or why none can be named; empty when it is no program's doing.</summary>
    public string Program { get; } = program;

    [ObservableProperty] private string _advice = "";

    /// <summary>The button "End task" is there: Windows does not need the program.</summary>
    [ObservableProperty] private bool _canEnd;

    /// <summary>The button's name for screen readers, with the program.</summary>
    public string EndName => $"{Loc.Instance["Activity_EndButton"]}: {Cause.Program?.Program.Name}";

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => string.Join(" ", new[] { Title, Program, Advice }.Where(t => t.Length > 0));
}

/// <summary>
/// "Slow right now": watches the PC for twenty seconds and names at most three things that are overloaded
/// (<see cref="Optimizer.Core.Activity.SlowNow"/>), or says that nothing is. It reads only, and keeps nothing.
/// </summary>
/// <param name="open">Opens the page's readers of the programs (shared with the live readings).</param>
/// <param name="read">One reading of them; null while they are closed.</param>
/// <param name="shown">Gets every reading, so the live readings' lists go on meanwhile.</param>
/// <param name="ended">The readers are not needed here any more.</param>
public sealed partial class SlowNowViewModel(ActivityActions actions, Func<Task> open, Func<ActivityResult?> read, Action<ActivityResult?> shown, Action ended) : ObservableObject
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private CancellationTokenSource? _cancel;
    private (SlowReport Report, string? DiskUnavailableKey)? _last;

    /// <summary>The counters of memory, drives and processor, the wait between two readings and a screen reader; tests give their own.</summary>
    internal Func<ISystemLoadSource> OpenLoad { get; set; } = () => new SystemLoadReader();

    internal Func<TimeSpan, CancellationToken, Task> Wait { get; set; } = Task.Delay;
    internal Action<string> Say { get; set; } = Announcer.Say;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    private bool _isRunning;

    [ObservableProperty] private string _status = "";

    /// <summary>The verdict; empty before the first check.</summary>
    [ObservableProperty] private string _verdict = "";

    /// <summary>The averages behind it.</summary>
    [ObservableProperty] private string _numbers = "";

    public ObservableCollection<SlowRow> Causes { get; } = [];

    /// <summary>One button for start and stop, so the keyboard focus stays on it.</summary>
    public string ButtonText => Loc.Instance[IsRunning ? "Common_Stop" : "Slow_Start"];

    /// <summary>Another page was opened: the readers close there, so the check ends without a verdict.</summary>
    public void Leave() => _cancel?.Cancel();

    /// <summary>Another language: the button and the last result again.</summary>
    public void Relabel()
    {
        OnPropertyChanged(nameof(ButtonText));
        if (!IsRunning && _last is { } last) ShowAsync(last.Report, last.DiskUnavailableKey).Forget("slow right now");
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
        IsRunning = true;
        _last = null;
        (Verdict, Numbers) = ("", "");
        Causes.Clear();
        Status = Loc.Instance.Format("Slow_Watching", 0, SlowNow.Seconds);
        try
        {
            await open();
            using var load = await Task.Run(OpenLoad);
            var log = new ActivityLog(Environment.ProcessId);
            var loads = new List<SystemLoad>();
            string? unavailable = null;
            // The first reading only gives the counters their start.
            await Task.Run(read, cancel.Token);
            for (var seconds = (int)Interval.TotalSeconds; seconds <= SlowNow.Seconds; seconds += (int)Interval.TotalSeconds)
            {
                await Wait(Interval, cancel.Token);
                var (system, programs) = await Task.Run(() => (load.Read(), read()), cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                loads.Add(system);
                if (programs is not null)
                {
                    log.Add(DateTime.UtcNow, programs);
                    unavailable = programs.DiskUnavailableKey;
                }
                shown(programs);
                Status = Loc.Instance.Format("Slow_Watching", seconds, SlowNow.Seconds);
            }
            var report = SlowNow.Judge(loads, log);
            await ShowAsync(report, unavailable);
            _last = (report, unavailable);
            Say(string.Join(" ", Causes.Select(c => c.ToString()).Prepend(Verdict)));
        }
        catch (OperationCanceledException)
        {
            Verdict = Loc.Instance["Slow_Stopped"];
            Say(Verdict);
        }
        catch (Exception ex)
        {
            Log.Warn("activity", $"slow right now: {ex.Message}");
            Verdict = Loc.Instance.Format("Result_Error", ex.Message);
            Say(Verdict);
        }
        finally
        {
            IsRunning = false;
            Status = "";
            _cancel = null;
            ended();
        }
    }

    internal async Task ShowAsync(SlowReport report, string? diskUnavailableKey)
    {
        var l = Loc.Instance;
        var rows = report.Causes.Select(c => new SlowRow(c, Title(c), Program(c, diskUnavailableKey))).ToList();
        foreach (var row in rows)
        {
            var program = row.Cause.Program;
            // Reads the program's processes and its signature: not on the window's thread.
            var details = program is null or { Ended: true } ? null : await Task.Run(() => actions.Details(program));
            row.CanEnd = details?.CanEnd == true && ProgramRules.WindowsNoteKey(program!.Program.ImageName) is null;
            row.Advice = program is { Ended: true } ? l["Slow_Ended"] : Advice(row.Cause, details, row.CanEnd);
        }
        Causes.Clear();
        foreach (var row in rows) Causes.Add(row);
        Verdict = rows.Count switch { 0 => l[report.Incomplete ? "Slow_NothingRead" : "Slow_Nothing"], 1 => l["Slow_FoundOne"], _ => l.Format("Slow_Found", rows.Count) };
        var drive = report.BusiestDrive is { } d ? l.Format("Slow_NumbersDrive", DriveName(d), Percent(d.Busy)) : "";
        Numbers = l.Format("Slow_Numbers", SlowNow.Seconds, Share(report.Processor), Bytes(report.MemoryUsed), Bytes(report.MemoryTotal), Share(report.Gpu)) + drive;
    }

    /// <summary>"12 %", or that Windows did not say: never 0 % for something that was not read.</summary>
    private static string Share(double? value) => value is { } percent ? Loc.Instance.Format("Activity_Percent", Percent(percent)) : Loc.Instance["Throttle_NotReported"];

    private static string Percent(double value) => Loc.Instance.Format("{0:0}", value);
    private static string Bytes(double value) => ByteSize.Format((long)value);
    private static string DriveName(DriveLoad d) => d.Name.Length > 0 ? d.Name : Loc.Instance.Format("Slow_Disk", d.Disk);

    private static string Title(SlowCause c) => c.Kind switch
    {
        SlowKind.Memory or SlowKind.Commit => Loc.Instance.Format($"Slow_{c.Kind}", Bytes(c.Value), Bytes(c.Total)),
        SlowKind.Drive => c.Drive.Length > 0 ? Loc.Instance.Format("Slow_Drive", c.Drive, Percent(c.Value)) : Loc.Instance.Format("Slow_DriveUnnamed", Percent(c.Value)),
        SlowKind.EnergySaver => Loc.Instance["Slow_EnergySaver"],
        _ => Loc.Instance.Format($"Slow_{c.Kind}", Percent(c.Value)),
    };

    private static string Program(SlowCause c, string? diskUnavailableKey)
    {
        if (c.Program is { } program)
            return Loc.Instance.Format("Slow_Program", program.Program.Name, c.Kind switch
            {
                SlowKind.Memory or SlowKind.Commit => Bytes(c.ProgramValue),
                SlowKind.Drive => ActivityList.Rate(c.ProgramValue),
                _ => Loc.Instance.Format("Activity_Percent", Percent(c.ProgramValue)),
            });
        return c.Kind == SlowKind.Drive && diskUnavailableKey is not null ? Loc.Instance.Format("Activity_DiskUnavailable", Loc.Instance[diskUnavailableKey]) : "";
    }

    private static string Advice(SlowCause c, ProgramDetails? details, bool canEnd)
    {
        var l = Loc.Instance;
        if (c.Kind is SlowKind.ProcessorHeld or SlowKind.EnergySaver) return l[$"Slow_{c.Kind}Advice"];
        if (details is null) return c.Kind is SlowKind.Memory or SlowKind.Commit ? l["Slow_CloseSome"] : "";
        if (canEnd) return l["Slow_EndAdvice"];
        // Windows' own work ends by itself; the kernel's and the memory's notes say what they are.
        var ends = c.Program!.Program.ImageName.ToLowerInvariant() is "tiworker.exe" or "trustedinstaller.exe" or "msmpeng.exe" or "searchindexer.exe";
        return string.Join(" ", new[] { details.Note, ends ? l["Slow_LetFinish"] : details.EndRefusal }.Where(t => !string.IsNullOrEmpty(t)));
    }

    /// <summary>Asks first, as End task in the live readings does.</summary>
    [RelayCommand]
    private async Task EndTaskAsync(SlowRow row)
    {
        if (row.Cause.Program is not { } program || !await ActivityList.EndAsync(actions, program)) return;
        row.CanEnd = false;
        row.Advice = Loc.Instance.Format("Activity_EndDone", program.Program.Name);
    }

    /// <summary>Developer aid (--measure-demo): a fixed result with a program to end, one of Windows' own and a held processor.</summary>
    internal Task ShowDemoAsync()
    {
        static ProgramActivity Program(string name, string image) =>
            new(new ProgramIdentity(new ProgramKey(image), name, null, image, []), [new ProcessRef(int.MaxValue - 1, 1)], 1, 0, 0, 1, 1, null, false);
        const double gb = 1024.0 * 1024 * 1024;
        var report = new SlowReport(
        [
            new SlowCause(SlowKind.Memory, 15.4 * gb, 16 * gb, Program("Google Chrome", "chrome.exe"), 6.1 * gb),
            new SlowCause(SlowKind.Drive, 98, 100, Program("TiWorker", "TiWorker.exe"), 84 * 1024 * 1024, "C:"),
            new SlowCause(SlowKind.ProcessorHeld, 55, 100),
        ], 62, 15.4 * gb, 16 * gb, new DriveLoad(0, "C:", 98), 8);
        _last = (report, null);
        return ShowAsync(report, null);
    }
}
