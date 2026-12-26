using Optimizer.Core.Backup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Setups;

/// <summary>
/// What switching to a setup would do: <paramref name="Apply"/> sorts its changes for this PC like an import (together, one
/// by one, left out with the reason), and <paramref name="Undo"/> are the changes a setup turned on that are not in this
/// one, the newest first. What the user turned on outside a setup is in neither: it stays.
/// </summary>
public sealed record SetupPlan(Setup Setup, ImportPlan Apply, IReadOnlyList<TweakDefinition> Undo)
{
    /// <summary>The PC is as the setup says, as far as this PC can have it.</summary>
    public bool IsEmpty => Apply.Together.Count == 0 && Apply.OneByOne.Count == 0 && Undo.Count == 0;

    /// <summary>Works out the difference from what is given alone; reads and changes nothing.</summary>
    /// <param name="applied">The tweaks that are on, by id.</param>
    /// <param name="values">Their numbers (<see cref="ChangeTransfer.ValuesOf"/>): one that is on with another number is applied again with the setup's.</param>
    /// <param name="backups">The changes Tunero made; each says whether a setup made it (<see cref="TweakBackup.Setup"/>).</param>
    /// <param name="resolve">The definition of a change (<see cref="TweakEngine.Resolve(TweakBackup)"/>).</param>
    /// <param name="leftToPolicy">As for an import (<see cref="TweakEngine.IsLeftToPolicy"/>).</param>
    public static SetupPlan Between(Setup target, TweakCatalog catalog, Facts facts, IReadOnlySet<string> applied, IReadOnlyDictionary<string, long> values,
        IEnumerable<TweakBackup> backups, Func<TweakBackup, TweakDefinition?> resolve, Func<TweakDefinition, bool>? leftToPolicy = null)
    {
        // A setup the user changed since counts like another one: what it turned on and no longer has goes back too. One the
        // user left turned back is not on any more, and nothing to say about.
        var undo = backups.Where(b => b is { Setup: not null, LeftAt: null } && !target.Contains(b.TweakId))
            .OrderByDescending(b => b.LastApplied).Select(resolve).OfType<TweakDefinition>().ToList();
        var apply = ChangeTransfer.Plan(target.ToFile(catalog, "", ""), catalog, facts, applied, new TransferTargets(null, null, null) { Values = values }, leftToPolicy);
        return new SetupPlan(target, apply, undo);
    }

    /// <summary>The same, read from this PC now: only the setup's own tweaks and the backups, not a whole scan.</summary>
    public static SetupPlan Read(Setup target, TweakEngine engine, TweakCatalog catalog, Facts facts)
    {
        var tweaks = target.Changes.Select(c => ChangeTransfer.Resolve(catalog, c.TweakId)).OfType<TweakDefinition>().DistinctBy(t => t.Id).ToList();
        var states = engine.DetectAll(tweaks, facts);
        return Between(target, catalog, facts, states.Where(s => s.State is TweakState.Applied or TweakState.PendingRestart).Select(s => s.Tweak.Id).ToHashSet(StringComparer.Ordinal),
            ChangeTransfer.ValuesOf(states), engine.Store.All(), engine.Resolve, t => engine.IsLeftToPolicy(t, facts));
    }
}

/// <summary>What a switch did (<see cref="ChangeSession.SwitchSetupAsync"/>).</summary>
public sealed record SetupOutcome(UndoAllOutcome Undone, BatchOutcome Applied)
{
    internal static readonly SetupOutcome Nothing = new(new UndoAllOutcome([]), BatchOutcome.Cancelled);

    /// <summary>The user cancelled at the question about the restore point: nothing was changed.</summary>
    public bool Cancelled { get; init; }

    /// <summary>No restore point came of it, or a search for a cause runs: nothing was changed.</summary>
    public Block? Refused { get; init; }

    public int Failed => Undone.Failed + Applied.Failed;
}
