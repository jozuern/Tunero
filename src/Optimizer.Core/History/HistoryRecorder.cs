using Optimizer.Core.Logging;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.History;

/// <summary>
/// Writes the history. <see cref="ChangeSession"/> records every change through it, the pages what they do outside the
/// engine (a cleanup, a removed app), and the window its full scans. What belongs together shares a run id: a hold of the
/// change lock is one run, and a caller that takes several holds for one thing (an import) opens the run around them with
/// <see cref="BeginRun"/>. The methods write to the disk: call them off the window's thread. None of them throws.
/// </summary>
/// <param name="store">Null: nothing is recorded (tests that are not about the history); runs still have ids.</param>
/// <param name="userSid">The account the app works for; only a hash of it is stored.</param>
/// <param name="seed">What the history starts with when there is none (<see cref="HistorySeed"/>).</param>
public sealed class HistoryRecorder(HistoryStore? store, string app, string windows, string? userSid = null, Func<IEnumerable<HistoryRecord>>? seed = null,
    Func<DateTimeOffset>? now = null)
{
    // Flows into awaits and Task.Run like the hold of ChangeSession, and like there a task that goes on after the run keeps
    // its own copy: the run is an object that ends, not a value.
    private readonly AsyncLocal<Run?> _run = new();
    private bool _versionNoted;

    private sealed class Run(string id, HistorySource source, bool reapply, Run? outer) : IDisposable
    {
        public string Id => id;
        public HistorySource Source => source;
        public bool Reapply => reapply;
        public Run? Outer => outer;
        public bool Active { get; private set; } = true;
        public Action? Ended { get; init; }

        public void Dispose()
        {
            Active = false;
            Ended?.Invoke();
        }
    }

    /// <summary>What starts a run that does not say it: the window, unless a command line run sets it.</summary>
    public HistorySource DefaultSource { get; set; } = HistorySource.Window;

    private Run? Current => _run.Value is { Active: true } run ? run : null;

    /// <summary>The id of the run that is going on; a new one outside a run.</summary>
    public string RunId => Current?.Id ?? NewId();

    /// <summary>The run applies reset changes again.</summary>
    public bool Reapplies => Current?.Reapply == true;

    /// <summary>The account in the records: eight characters of a hash, enough to tell the accounts of one PC apart.</summary>
    public string? Account { get; } = AccountOf(userSid);

    public static string? AccountOf(string? sid) => ResultEntry.HashOf(sid?.ToUpperInvariant());

    private static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// Everything recorded until the result is disposed is one run. Inside another run it stays that run. Call it from the
    /// async method the run spans (not from one that returns before), so the run flows into what that method awaits.
    /// </summary>
    /// <param name="reapply">The changes of this run apply again what was no longer in place.</param>
    public IDisposable BeginRun(HistorySource? source = null, bool reapply = false)
    {
        // Before the first change: a backup that change makes would otherwise be taken over as an older one.
        if (!_begun) Begin();
        var outer = Current;
        var run = new Run(outer?.Id ?? NewId(), source ?? outer?.Source ?? DefaultSource, reapply || outer?.Reapply == true, outer) { Ended = () => _run.Value = outer };
        _run.Value = run;
        return run;
    }

    /// <summary>At the window's start: begins the history, or drops what is too old in it.</summary>
    public void Prepare()
    {
        if (!Begin()) store?.Prune();
    }

    private bool _begun;

    /// <summary>Takes over what the backups know, once per account; true when this call did it.</summary>
    private bool Begin()
    {
        _begun = true;
        return store is not null && seed is not null && store.Start(seed, Account);
    }

    /// <summary>Every record, oldest first.</summary>
    public IReadOnlyList<HistoryRecord> Read() => store?.Read() ?? [];

    /// <summary>What was done, oldest first, without the scans.</summary>
    public IReadOnlyList<HistoryRecord> ReadActions() => store?.ReadActions() ?? [];

    /// <summary>Settings > Delete history.</summary>
    public bool Clear() => store?.Clear() ?? true;

    // ---------------- changes ----------------

    /// <summary>The results of an apply; one that changed nothing (blocked, already in place) is left out.</summary>
    /// <param name="again">They were no longer in place and were applied again.</param>
    internal void Applied(IEnumerable<(TweakDefinition Tweak, ApplyResult Result)> results, bool again = false)
    {
        if (store is null) return;
        var records = new List<TweakRecord>();
        foreach (var (t, r) in results)
        {
            HistoryResult? result = r.Outcome switch
            {
                ApplyOutcome.Applied => HistoryResult.Done,
                ApplyOutcome.AppliedIneffective => HistoryResult.NoEffect,
                ApplyOutcome.Failed => r.LeftChanged ? HistoryResult.FailedPartly : HistoryResult.Failed,
                _ => null,
            };
            if (result is not { } known) continue;
            records.Add((again ? For(new ReapplyRecord { Tweak = t.Id }, t) : For(new ChangeRecord { Tweak = t.Id }, t)) with { Result = known, Error = Error(r.Error), Failures = Failures(r.Failures), Value = r.Value });
        }
        // A change that fails at every sign-in is one line, not one a day.
        if (again && Current?.Source == HistorySource.SignInTask && records.Exists(Failed))
        {
            var before = store.Read().OfType<TweakRecord>().ToList();
            records.RemoveAll(r => Failed(r) && before.LastOrDefault(b => b.Tweak == r.Tweak) is ReapplyRecord last && Failed(last) && last.Windows == windows);
        }
        Write(records);

        static bool Failed(TweakRecord r) => r.Result is HistoryResult.Failed or HistoryResult.FailedPartly;
    }

    internal void Undone(IEnumerable<(TweakDefinition Tweak, RevertResult Result)> results) =>
        Write(results.Select(x => For(new UndoRecord { Tweak = x.Tweak.Id }, x.Tweak) with
        {
            Result = !x.Result.Success ? HistoryResult.Failed : x.Result.Kept ? HistoryResult.NoEffect : HistoryResult.Done,
            Error = x.Result.Success ? null : Error(string.Join("; ", x.Result.Errors)),
            Failures = Failures(x.Result.Errors),
        }).ToList());

    private static TweakRecord For(TweakRecord record, TweakDefinition t) => record with { Page = PageOf(t), Subject = SubjectOf(t) };

    /// <summary>The title's page when it is not the tweak's own.</summary>
    internal static string? PageOf(TweakDefinition? t) => t is null || t.DocId == t.Id ? null : t.DocId;

    /// <summary>What the change is about, without the account id some updaters put into the name of their task.</summary>
    internal static string? SubjectOf(TweakDefinition? t) => t?.Subject is { Length: > 0 } s ? CrashReport.Sanitize(s, null, null) : null;

    /// <summary>An error as Windows said it, without the user's folders and names it can contain.</summary>
    private static string? Error(string? text) => text is null ? null : CrashReport.Sanitize(text, Environment.UserName, Environment.MachineName);

    private static IReadOnlyList<FailedTarget>? Failures(IReadOnlyList<ChangeFailure>? failures) =>
        failures is { Count: > 0 } ? [.. failures.Select(f => new FailedTarget(Error(f.Reason)!, Error(f.Key)))] : null;

    // ---------------- what the pages do outside the engine ----------------

    /// <param name="bytes">Null when the tool does not say how much it freed.</param>
    /// <param name="areas">The ids of the cleaned categories.</param>
    public void CleanedUp(long? bytes, params IReadOnlyList<string> areas) => Write([new CleanupRecord { Bytes = bytes, Areas = areas }]);

    /// <param name="package">The package name ("Microsoft.WindowsCamera").</param>
    public void AppRemoved(string package) => Write([new AppRemovedRecord { Name = package }]);

    /// <summary>The program is gone from the list of installed programs (not only its uninstaller started).</summary>
    public void ProgramUninstalled(string name) => Write([new ProgramUninstalledRecord { Name = name }]);

    /// <summary>A driver of Windows Update was installed for a device, or (<paramref name="back"/>) the one before it put back.</summary>
    public void DriverChanged(string device, bool back, bool ok) =>
        Write([new DriverRecord { Device = device, Back = back, Result = ok ? HistoryResult.Done : HistoryResult.Failed }]);

    /// <param name="fix"><see cref="Tools.QuickFix.Id"/> or one of <see cref="OtherFixes"/>.</param>
    public void QuickFixRan(string fix, bool ok) => Write([new QuickFixRecord { Fix = fix, Result = ok ? HistoryResult.Done : HistoryResult.Failed }]);

    // ---------------- scans ----------------

    /// <summary>
    /// A full scan of the window: recorded when it differs from this account's last one, or when that one is from an earlier
    /// day (so the history shows on which days the PC was looked at).
    /// </summary>
    public void Scanned(ScanRecord scan)
    {
        if (store is null) return;
        var record = (ScanRecord)Stamped(scan);
        if (LastScan(store.Read()) is { } last && last.Time.LocalDateTime.Date == record.Time.LocalDateTime.Date && record.SameAs(last)) return;
        Write([record]);
    }

    /// <summary>This account's latest scan in <paramref name="records"/>.</summary>
    public ScanRecord? LastScan(IEnumerable<HistoryRecord> records) => records.OfType<ScanRecord>().LastOrDefault(s => s.Account == Account);

    /// <summary>
    /// A record as it is stored, with the time, the versions and the account. The window compares such a scan with the last
    /// one before it is written.
    /// </summary>
    public HistoryRecord Stamped(HistoryRecord record) =>
        record with { Time = now?.Invoke() ?? DateTimeOffset.Now, App = app, Windows = windows, Account = Account };

    private void Write(IReadOnlyCollection<HistoryRecord> records)
    {
        if (store is null || records.Count == 0) return;
        try
        {
            var run = Current;
            var id = RunId;
            var stamped = records.Select(r => Stamped(r is ActionRecord a ? a with { Run = id, Source = run?.Source ?? DefaultSource } : r)).ToList();
            store.Append([.. Update(stamped[0]), .. stamped]);
        }
        catch (Exception ex)
        {
            Log.Warn("history", $"not recorded: {ex.Message}");
        }
    }

    /// <summary>Before the first record of a Tunero version: that Tunero was updated, and from which version.</summary>
    private IEnumerable<HistoryRecord> Update(HistoryRecord first)
    {
        if (_versionNoted) return [];
        _versionNoted = true;
        // Records taken over from the backups name the version that made them, which may be years old.
        var last = store!.Read().LastOrDefault(r => r is not ActionRecord { Source: HistorySource.Backups });
        return last is null || last.App == app || last.App.Length == 0 ? [] : [Stamped(new UpdatedRecord { From = last.App, To = app }) with { Time = first.Time }];
    }
}
