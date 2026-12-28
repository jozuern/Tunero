using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tweaks;

/// <summary>Changes as a script for another PC, or to keep: read from this PC, nothing is changed.</summary>
public sealed partial class TweakEngine
{
    /// <summary>
    /// These changes as scripts, each with the number it carries (<see cref="TweakDefinition.WithValue"/>) or would get. The
    /// undo writes the originals of the backup, or what is there now while a change is off; for one that something else
    /// turned on there is none.
    /// </summary>
    public ScriptSet ScriptsFor(IEnumerable<TweakDefinition> tweaks) => new(tweaks.DistinctBy(t => t.Id).Select(t => ScriptOf(t, PeekBackup(t.Id))).ToList());

    /// <summary>Everything Tunero changed on this PC and that the user did not leave turned back, the oldest change first.</summary>
    public ScriptSet ScriptsForChanges() => new(store.Active().OrderBy(b => b.LastApplied).Select(b => ScriptOf(Resolve(b) ?? Placeholder(b.TweakId), b)).ToList());

    private ScriptChange ScriptOf(TweakDefinition t, TweakBackup? backup)
    {
        try
        {
            using var hold = HoldHives(t);
            var actions = Expand(t);
            var apply = actions.Select(a => new ScriptPart(a.TargetLabel(ctx), StepOf(a, a.Desired(ctx)))).ToList();
            return new ScriptChange(t, apply, backup is null ? UndoNow(actions) : UndoOf(backup, actions));
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"{t.Id}: no script: {ex.Message}");
            return new ScriptChange(t, [new ScriptPart(TargetText.Verbatim(ex.Message), null)], null);
        }
    }

    /// <summary>The change is off: what is there now is what an undo has to bring back.</summary>
    private List<ScriptPart>? UndoNow(IReadOnlyList<TweakAction> actions)
    {
        if (actions.Count > 0 && !actions.Any(a => SafeState(a) == ActionState.NotApplied)) return null;
        var undo = new List<ScriptPart>();
        foreach (var a in actions.Reverse())
        {
            StoredValue? now;
            try
            {
                now = a.Read(ctx);
            }
            catch (Exception)
            {
                return null; // there, and not known: an undo without it would leave a part of the change
            }
            // Not on this PC (a service that is not installed): nothing to change, and nothing to bring back.
            if (now is not null) undo.Add(new ScriptPart(a.TargetLabel(ctx), StepOf(a, now, undo: true)));
        }
        return undo.Count > 0 || actions.Count == 0 ? undo : null;
    }

    /// <summary>As <see cref="Revert"/> goes through a backup: every entry, by the action that wrote it.</summary>
    private List<ScriptPart>? UndoOf(TweakBackup backup, IReadOnlyList<TweakAction> actions)
    {
        var undo = new List<ScriptPart>();
        foreach (var entry in Enumerable.Reverse(backup.Entries))
        {
            if ((StoredAction(entry) ?? actions.FirstOrDefault(a => a.TargetKey == entry.TargetKey)) is not { } a) return null;
            undo.Add(new ScriptPart(entry.Label ?? a.TargetLabel(ctx), StepOf(a, entry.Original, undo: true)));
        }
        return undo.Count > 0 ? undo : null;
    }

    /// <summary>
    /// What a script writes for <paramref name="a"/>; null for the kinds that go through a driver, a tool, the boot settings or
    /// a power plan as a whole.
    /// </summary>
    /// <param name="value">What the change writes, or with <paramref name="undo"/> the original.</param>
    private static ScriptStep? StepOf(TweakAction a, StoredValue value, bool undo = false)
    {
        switch (a)
        {
            case RegistryAction r:
                return ScriptStep.Reaches(r.Hive)
                    ? new ScriptValue(r.Hive, r.Path, r.Name, value, undo ? KeyToRemove(r.Path, value, r.RemoveKeyOnUndo) : null)
                    {
                        SettingKey = r.RemoveKeyOnUndo is { Length: > 0 } key ? key.TrimEnd('\\') : null,
                    }
                    : null;
            case RegistryBitsAction b:
                var mask = b.Set | b.Clear;
                if (!undo) return new ScriptBits(b.Hive, b.Path, b.Name, mask, b.Set & ~b.Clear);
                var before = value is { Existed: true, Data: { } data } && uint.TryParse(data, out var bits) ? bits : 0u;
                return new ScriptBits(b.Hive, b.Path, b.Name, mask, before & mask, !value.Existed, KeyToRemove(b.Path, value));
            case RegistryTokenAction k:
                return new ScriptToken(k.Hive, k.Path, k.Name, k.Token, value.Existed ? value.Data ?? "" : null, undo ? KeyToRemove(k.Path, value) : null);
            case ServiceAction s when Enum.TryParse<ServiceStart>(value.Data, out var start):
                return new ScriptService(s.Name, start);
            case ScheduledTaskAction task:
                return new ScriptTask(task.Path, value.Data == "Enabled");
            case PowerSettingAction p when value.Data?.Split(';') is { Length: >= 3 } sides && Guid.TryParse(sides[0], out var plan):
                return ScriptPower.Of(undo ? plan : null, p.GroupId, p.SettingId, p.Ac is null ? null : sides[1], p.Dc is null ? null : sides[2]);
            case HibernationAction:
                return new ScriptHibernation(value.Data != "Off", HibernationAction.ParseFile(value.Data));
            default:
                return null;
        }
    }

    /// <summary>
    /// The topmost of the keys an undo removes when they are empty: those the change created, as the original recorded them, in
    /// older backups the one the catalog names (as <see cref="RegistryAction.Restore"/> does).
    /// </summary>
    private static string? KeyToRemove(string path, StoredValue original, string? removeKeyOnUndo = null) => original.Existed ? null
        : RegistryValue.CreatedKeys(original) is { } created ? created > 0 ? RegistryValue.Ancestor(path, created - 1) : null
        : removeKeyOnUndo is { Length: > 0 } ? removeKeyOnUndo : null;
}
