using Optimizer.Core.History;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// What was changed since the account signed in, from the history: a change that Windows reads at the sign-in waits for the
/// next one, whether Tunero was closed in between or not.
/// </summary>
public static class SignInWaits
{
    /// <summary>
    /// The changes made since <paramref name="signedIn"/>, each with whether it was turned on or undone. A change and its
    /// undo cancel each other out. Which of them need a sign-in at all is up to the caller.
    /// </summary>
    /// <param name="records">What was done for this account, oldest first.</param>
    public static IReadOnlyList<(string Tweak, bool On)> Since(DateTimeOffset signedIn, IEnumerable<TweakRecord> records)
    {
        var waits = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var r in records.Where(r => r.Time >= signedIn && r.Result == HistoryResult.Done))
        {
            var on = r is not UndoRecord;
            if (waits.TryGetValue(r.Tweak, out var before) && before != on) waits.Remove(r.Tweak);
            else waits[r.Tweak] = on;
        }
        return [.. waits.Select(w => (w.Key, w.Value))];
    }
}
