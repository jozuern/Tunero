using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// Turning a change off for a while and on again, for the search for a cause (<see cref="CulpritSearch"/>). Unlike an undo
/// it leaves the backup where it is: the originals in it stay the first ones, and turning on again is no new change.
/// </summary>
public sealed partial class TweakEngine
{
    /// <summary>The block reason of a change that is asked for while a search runs.</summary>
    public const string SearchBlock = "block.search";

    private static readonly IReadOnlySet<string> NonePaused = new HashSet<string>();

    /// <summary>A search for a cause runs, of this account or another one: until it ends nothing else is applied.</summary>
    public bool SearchRuns => CulpritSearch.Load(store) is not null;

    /// <summary>The changes a running search has turned off, or may have when its last step was cut off.</summary>
    private IReadOnlySet<string> PausedIds() =>
        CulpritSearch.Load(store) is { } s ? s.Items.Where(i => !i.On || s.Switching).Select(i => i.TweakId).ToHashSet(StringComparer.Ordinal) : NonePaused;

    /// <summary>
    /// What a change wrote that is still in place, with how to turn it off and on again; null when nothing of it is.
    /// </summary>
    /// <param name="complete">False when an entry has no action to restore it with.</param>
    internal PausedChange? Snapshot(TweakBackup backup, TweakDefinition t, out bool complete)
    {
        complete = true;
        var current = new Dictionary<string, TweakAction>();
        foreach (var a in Expand(t)) current.TryAdd(a.TargetKey, a);
        var waits = IsRestartPending(backup);
        var entries = new List<PausedEntry>();
        foreach (var entry in backup.Entries)
        {
            if ((StoredAction(entry) ?? current.GetValueOrDefault(entry.TargetKey)) is not { } a)
            {
                complete = false;
                continue;
            }
            // Until the restart such a value still reads as before the change, although the change is made.
            var waiting = a.TakesEffectAfterRestart && waits;
            if (SafeRead(a) is not { } now || entry.Applied is not { } applied) continue;
            // It goes off and comes back as it is now.
            if (IsStillThisNumber(t, current.GetValueOrDefault(entry.TargetKey))) applied = now;
            if (!waiting && !a.IsStillApplied(ctx, applied)) continue;
            entries.Add(new PausedEntry
            {
                TargetKey = entry.TargetKey, Original = entry.Original, Applied = applied, Before = now,
                Action = entry.Action ?? JsonSerializer.Serialize(a, TweakCatalog.JsonOptions),
                // A later catalog version can have written another value than the stored action: then the value read now goes back.
                Applies = waiting || SafeState(a) == ActionState.Applied,
            });
        }
        return entries.Count == 0 ? null : new PausedChange
        {
            TweakId = t.Id, Page = t.DocId == t.Id ? null : t.DocId, Subject = t.Subject, Restart = t.Restart || entries.Exists(e => ActionOf(e)?.TakesEffectAfterRestart == true),
            SignOut = t.SignOut || StartsAtSignIn(t), Entries = entries, Order = backup.LastApplied, On = true, WasInEffect = !waits,
        };
    }

    /// <summary>
    /// A program that starts at sign-in, or does not: applying that needs no sign-out, so the change itself asks for none. Whether
    /// it causes a problem shows only after the next sign-in, as the program runs on (or is still missing) until then.
    /// </summary>
    private static bool StartsAtSignIn(TweakDefinition t) => t.DocId is "startup.runkey" or "startup.startupfolder" or "startup.logontask";

    private static TweakAction? ActionOf(PausedEntry e) =>
        StoredAction(new BackupEntry { TargetKey = e.TargetKey, Description = e.TargetKey, Original = e.Original, Action = e.Action });

    /// <summary>
    /// Writes the originals of a change back, or what it had written. When one value cannot be written, the ones before it go
    /// back where they were. Returns the error; null when the change is as asked.
    /// </summary>
    internal string? Switch(PausedChange change, bool on)
    {
        var done = new List<PausedEntry>();
        foreach (var e in on ? change.Entries : Enumerable.Reverse(change.Entries))
        {
            try
            {
                Write(e, on);
                done.Add(e);
            }
            catch (Exception ex)
            {
                Log.Error("search", $"{change.TweakId}: {e.TargetKey} could not be turned {(on ? "on" : "off")}", ex);
                foreach (var back in Enumerable.Reverse(done).Prepend(e))
                {
                    try
                    {
                        Write(back, !on);
                    }
                    catch (Exception again)
                    {
                        Log.Error("search", $"{change.TweakId}: {back.TargetKey} could not be put back", again);
                    }
                }
                return ex.Message;
            }
        }
        Log.Info("search", $"{change.TweakId} turned {(on ? "on again" : "off for a test")}");
        return null;
    }

    /// <summary>What <see cref="Switch"/> wrote is on the disk (<see cref="IRegistryRoots.Flush"/>): before a step is noted as done.</summary>
    internal void FlushRegistry() => ctx.Registry.Flush();

    private void Write(PausedEntry e, bool on)
    {
        var a = ActionOf(e) ?? throw new InvalidOperationException($"\"{e.TargetKey}\": the stored change cannot be read");
        // Already so (a step that was cut off runs once more): a deleted startup file, for one, cannot be written twice.
        if (!a.TakesEffectAfterRestart && a.Read(ctx) is { } now && a.HoldsSame(now, on ? e.Before : e.Original)) return;
        switch (a)
        {
            // Only switched: the plan the change created stays, with its settings, for the way back.
            case PowerSchemeAction when on && Guid.TryParse(e.Before.Data, out var plan):
                if (!ctx.Power.SchemeExists(plan)) throw new InvalidOperationException("The power plan no longer exists");
                ctx.Power.SetActive(plan);
                break;
            case PowerSchemeAction when !on:
                a.RestoreIfUnchanged(ctx, e.Original, e.Applied with { Kind = PowerSchemeAction.ExistingKind });
                break;
            default:
                if (!on) a.Restore(ctx, e.Original);
                else if (e.Applies) a.Apply(ctx);
                else a.Restore(ctx, e.Before);
                break;
        }
        // Written without an error, and still not there (a policy or a program holds the value).
        if (on && !a.TakesEffectAfterRestart && a.Read(ctx) is { } after && !(e.Applies ? SafeState(a) == ActionState.Applied : a.HoldsSame(after, e.Before)))
            throw new InvalidOperationException($"\"{e.TargetKey}\" did not take the value");
    }

    /// <summary>
    /// After a change was turned on again: when a restart in between ended its effect, the next one brings it back, and the
    /// backup says so. Nothing else of a backup changes in a search.
    /// </summary>
    internal void NoteTurnedOn(PausedChange change)
    {
        if (!change.WaitsForBoot(BootTime())) return;
        SaveAfterChange(() =>
        {
            if (store.Get(change.TweakId) is not { } backup) return;
            backup.PendingRestartSince = DateTimeOffset.Now;
            store.Save(backup);
        }, change.TweakId);
    }

    /// <summary>A change the search leaves off: from now on it is undone, and its backup goes to the history of backups.</summary>
    internal RevertResult LeaveOff(PausedChange change)
    {
        var waits = change.WaitsForBoot(BootTime());
        var t = Resolve(change.TweakId) ?? Placeholder(change.TweakId);
        var result = Revert(t);
        // The values went back in the search, so the undo found nothing left to write and has no restart of its own.
        if (result.Success && waits)
            SaveAfterChange(() => store.SavePendingUndo(new PendingUndo
            {
                TweakId = change.TweakId, UntilBoot = true, InEffect = true,
                Entries = change.Entries.Select(e => new BackupEntry { TargetKey = e.TargetKey, Description = e.TargetKey, Original = e.Original, Applied = e.Applied, Action = e.Action }).ToList(),
            }), change.TweakId);
        return result with { AlreadyRevertedByWindows = [], Stays = 0, Restart = waits };
    }
}
