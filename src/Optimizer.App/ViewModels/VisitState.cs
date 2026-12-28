using Optimizer.App.Services;
using Optimizer.Core.History;

namespace Optimizer.App.ViewModels;

/// <summary>What is different since this account's last visit, and when that was.</summary>
internal sealed record VisitComparison(DateTimeOffset Last, IReadOnlyList<VisitLine> Lines);

/// <summary>What the re-apply task did since the window last said it: a change it applied again, or could not.</summary>
/// <param name="Windows">The Windows version whose update had reset them.</param>
internal sealed record ReapplyNotice(DateTimeOffset At, string Windows, IReadOnlyList<ReapplyRecord> Applied, IReadOnlyList<ReapplyRecord> Failed);

/// <summary>
/// The window's memory of earlier visits, without WPF: the comparison of each scan with the last one before this start,
/// what the sign-in task did meanwhile (said once), and the record of each full scan. <see cref="ScanState"/> drives it:
/// <see cref="ReadEarlier"/> and <see cref="Record"/> touch the disk and run in the background, the rest runs on the thread
/// that owns the state.
/// </summary>
internal sealed class VisitState(HistoryRecorder history, AppSettings settings, Action saveSettings)
{
    /// <summary>What the history held before this visit's first scan.</summary>
    /// <param name="Changes">What was changed and undone for this account, oldest first.</param>
    internal sealed record Earlier(ScanRecord? LastScan, IReadOnlyList<ReapplyRecord> AtSignIn, IReadOnlyList<TweakRecord> Changes);

    private bool _begun;
    private ScanRecord? _lastVisit;

    /// <summary>Null on the first visit, and after the history was deleted.</summary>
    public VisitComparison? Since { get; private set; }

    /// <summary>Set by the first scan of a start when the task ran since the last one; stays for this start only.</summary>
    public ReapplyNotice? Reapplied { get; private set; }

    /// <summary>What was changed and undone for this account before this start, oldest first.</summary>
    public IReadOnlyList<TweakRecord> Changes { get; private set; } = [];

    /// <summary>Reads the history once per start; null when it was read before.</summary>
    public Earlier? ReadEarlier()
    {
        if (_begun) return null;
        history.Prepare();
        var records = history.Read();
        var changes = records.OfType<TweakRecord>().Where(r => r.Account == history.Account).ToList();
        return new Earlier(history.LastScan(records), changes.OfType<ReapplyRecord>().Where(r => r.Source == HistorySource.SignInTask).ToList(), changes);
    }

    /// <summary>Takes over what <see cref="ReadEarlier"/> read. The baseline stays for the whole visit: F5 does not make "since your last visit" mean "since a minute ago".</summary>
    public void Begin(Earlier? earlier)
    {
        if (earlier is null || _begun) return;
        _begun = true;
        _lastVisit = earlier.LastScan;
        Changes = earlier.Changes;
        var account = history.Account ?? "";
        var seen = settings.ReapplySeen.TryGetValue(account, out var at) ? at : DateTimeOffset.MinValue;
        // The latest word on each change: one that failed first and worked at the next sign-in was applied.
        var news = earlier.AtSignIn.Where(r => r.Time > seen).GroupBy(r => r.Tweak, StringComparer.Ordinal).Select(g => g.Last()).ToList();
        if (news.Count == 0) return;
        var last = news.MaxBy(r => r.Time)!;
        Reapplied = new ReapplyNotice(last.Time, last.Windows, news.Where(Worked).ToList(), news.Where(r => !Worked(r)).ToList());
        settings.ReapplySeen[account] = last.Time;
        saveSettings();

        static bool Worked(ReapplyRecord r) => r.Result == HistoryResult.Done;
    }

    /// <summary>Every scan is compared, a quick one after a change too, so a line about a problem goes when the problem does.</summary>
    public void Compare(ScanRecord scan) =>
        Since = _lastVisit is { } last ? new VisitComparison(last.Time, ScanComparison.Compare(last, (ScanRecord)history.Stamped(scan))) : null;

    public void Record(ScanRecord scan) => history.Scanned(scan);

    /// <summary>The history was deleted: nothing is left to compare with until the next start.</summary>
    public void Forget()
    {
        _lastVisit = null;
        Since = null;
    }
}
