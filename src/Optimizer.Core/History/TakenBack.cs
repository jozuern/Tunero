namespace Optimizer.Core.History;

/// <summary>
/// The changes the user took back: whoever undoes a recommended change has decided about it, and recommending it again at
/// the next scan said that the decision did not count. Read from the history, so every way to undo counts (a switch, the
/// Changes page, the command line, a setup), and deleting the history forgets it.
/// </summary>
public static class TakenBack
{
    /// <summary>The changes whose last successful step was an undo, with its time, by tweak id.</summary>
    /// <param name="history">Oldest first.</param>
    /// <param name="account">
    /// The account the app works for (<see cref="HistoryRecorder.Account"/>): what somebody else on this PC undid is not this
    /// user's decision. A record without one counts for everybody.
    /// </param>
    /// <param name="recommendedAgain">The changes the user wants to see again, with the time they said so: only a later undo counts.</param>
    public static IReadOnlyDictionary<string, DateTimeOffset> Of(IEnumerable<HistoryRecord> history, string? account,
        IReadOnlyDictionary<string, DateTimeOffset>? recommendedAgain = null)
    {
        var taken = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var r in history.OfType<TweakRecord>())
        {
            if (r.Account is { } whose && account is not null && whose != account) continue;
            // An undo that failed left the change in place, and an apply that failed as a whole changed nothing.
            if (r is UndoRecord { Result: HistoryResult.Done or HistoryResult.NoEffect }) taken[r.Tweak] = r.Time;
            else if (r is not UndoRecord && r.Result is not HistoryResult.Failed) taken.Remove(r.Tweak);
        }
        return Without(taken, recommendedAgain);
    }

    /// <summary>Those of <paramref name="taken"/> the user has not asked to see again since.</summary>
    public static IReadOnlyDictionary<string, DateTimeOffset> Without(IReadOnlyDictionary<string, DateTimeOffset> taken, IReadOnlyDictionary<string, DateTimeOffset>? recommendedAgain) =>
        recommendedAgain is not { Count: > 0 } ? taken
            : taken.Where(t => !recommendedAgain.TryGetValue(t.Key, out var since) || t.Value > since).ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal);
}
