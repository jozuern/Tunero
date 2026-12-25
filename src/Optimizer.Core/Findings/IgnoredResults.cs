namespace Optimizer.Core.Findings;

/// <summary>How a result read when it was ignored.</summary>
/// <param name="Severity"><see cref="Finding.Severity"/> then.</param>
/// <param name="At">When; null for a result ignored by a version that did not note it.</param>
public sealed record IgnoredStep(int Severity, DateTimeOffset? At);

/// <summary>
/// Results the user ignores: a game library on a hard disk kept there on purpose (a backup, copying being faster than
/// downloading), a check that does not apply to how this PC is used. One result is ignored, not the whole check, and
/// only as it read when it was ignored: when its status changes (an unknown disk reports a problem, a problem turns
/// critical) or it reaches a worse step (<see cref="Finding.Severity"/>: a full drive gets fuller) it shows again. An ignored result counts nowhere: not in the lists or the score, and not in the facts, so
/// nothing recommended for it is applied, in the window or by --apply-recommended.
/// </summary>
public static class IgnoredResults
{
    /// <summary>
    /// The check, the one result (its instance and what it is about: an instance key such as a disk number can move to
    /// another device after a hardware change, the device name does not), what it lists and its status.
    /// </summary>
    public static string Key(Finding f) => $"{f.Key}|{f.Identity}{(f.Contents is { Length: > 0 } c ? "=" + c : "")}@{f.Status}{(f.Critical ? "!" : "")}";

    /// <summary>
    /// Up to 1.8.5 the leftovers check knew only the slow timer, and its result had this key. The same result, with nothing
    /// else in its group, has the second one since the check lists more.
    /// </summary>
    private const string SlowTimerUntil185 = "F21.leftovers|@Problem", SlowTimer = "F21.leftovers#boot|@leftoverGroup.boot=boot.usePlatformClock@Info";

    /// <summary>Gives the results ignored in an earlier version the key they have now, once: a result shown again stays so.</summary>
    public static void Renew(IList<string>? keys)
    {
        if (keys?.IndexOf(SlowTimerUntil185) is >= 0 and var i) keys[i] = SlowTimer;
    }

    /// <summary>A problem, a note or an unknown on the Overview; not a passed check or game access.</summary>
    public static bool CanIgnore(Finding f) =>
        f.Kind is FindingKind.Finding or FindingKind.Advisor or FindingKind.Protection && f.Status is not (FindingStatus.Ok or FindingStatus.Unsupported);

    public static bool IsIgnored(Finding f, IReadOnlyCollection<string> keys) => keys.Count > 0 && CanIgnore(f) && keys.Contains(Key(f));

    /// <summary>
    /// The keys of <paramref name="keys"/> that still count for this scan: a result that is worse than when it was ignored is
    /// left out. A result without a noted step is ignored whatever its step.
    /// </summary>
    public static IReadOnlySet<string> StillIgnored(IReadOnlyList<Finding> findings, IReadOnlyCollection<string> keys, IReadOnlyDictionary<string, IgnoredStep>? steps)
    {
        var still = keys.ToHashSet(StringComparer.Ordinal);
        if (still.Count > 0 && steps is { Count: > 0 })
            foreach (var f in findings)
                if (steps.TryGetValue(Key(f), out var then) && f.Severity > then.Severity) still.Remove(Key(f));
        return still;
    }

    /// <summary>The results without the ignored ones.</summary>
    public static IReadOnlyList<Finding> Without(IReadOnlyList<Finding> findings, IReadOnlyCollection<string> keys) =>
        keys.Count == 0 ? findings : findings.Where(f => !IsIgnored(f, keys)).ToList();
}
