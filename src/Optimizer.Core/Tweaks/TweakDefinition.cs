using System.Text.Json.Serialization;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

public enum Risk { Safe, Moderate, Expert }

public enum Reversibility { Reversible, Reinstall, Permanent }

public enum TweakScope { Machine, User }

public sealed class ImpactInfo
{
    /// <summary>0-5 gaming impact before hardware overrides.</summary>
    public int Gaming { get; init; }

    /// <summary>measured | situational | disputed.</summary>
    public string Basis { get; init; } = "situational";

    public List<string> Effect { get; init; } = [];
}

public sealed class ImpactOverride
{
    public required Condition When { get; init; }
    public int Gaming { get; init; }
    public List<string>? Effect { get; init; }
    public string? ReasonKey { get; init; }
}

public sealed class AppliesTo
{
    public int MinBuild { get; init; } = 26100;
    public int? MaxBuild { get; init; }
    public List<string>? CpuVendor { get; init; }
    public List<string>? GpuVendor { get; init; }

    /// <summary>any | desktop | laptop.</summary>
    public string FormFactor { get; init; } = "any";

    public Condition? When { get; init; }
}

/// <summary>One catalog entry (schema v2). Text lives in Catalog/Docs, not here.</summary>
public sealed class TweakDefinition
{
    public required string Id { get; init; }
    public required string Category { get; init; }

    /// <summary>Shown after the title for tweaks built for one device or game (e.g. the game name).</summary>
    public string? Subject { get; init; }

    /// <summary>Explanation page id; defaults to <see cref="Id"/>.</summary>
    public string? Docs { get; init; }

    public required ImpactInfo Impact { get; init; }
    public List<ImpactOverride> ImpactOverrides { get; init; } = [];
    public Risk Risk { get; init; } = Risk.Safe;
    public Reversibility Reversibility { get; init; } = Reversibility.Reversible;
    public bool Restart { get; init; }

    /// <summary>Sign out and in again (per-session settings such as visual effects).</summary>
    public bool SignOut { get; init; }

    public TweakScope Scope { get; init; } = TweakScope.Machine;
    public bool BootCritical { get; init; }
    public bool AntiCheatSensitive { get; init; }

    /// <summary>
    /// Risky enough that it needs testing on real Windows before it can be called safe, and that testing has not been
    /// done yet (only the registry sandbox and fakes). Shown as "Preview" and never part of "Apply recommended".
    /// </summary>
    public bool Preview { get; init; }

    /// <summary>
    /// The value or interface the tweak uses is not documented by Microsoft or the vendor: the value behind a documented
    /// Settings switch, or a value known from widely used tools. Allowed only for harmless, fully reversible changes; the
    /// explanation page says so and the app shows a badge (CONTRIBUTING, "Undocumented values").
    /// </summary>
    public bool Undocumented { get; init; }

    /// <summary>
    /// For <see cref="Undocumented"/> tweaks: what proves that the value works (a VM test result that checked the effect,
    /// or a source that shows it working). Without proof an undocumented tweak stays a <see cref="Preview"/>.
    /// </summary>
    public List<string> Proof { get; init; } = [];

    /// <summary>
    /// For a <see cref="Preview"/>: the results file of a test VM in which this change, with the values it still writes, was
    /// applied and undone ("docs/x.md in git 60c3a93^"). What it does may not have been visible there, so it stays a preview.
    /// </summary>
    public string? Tried { get; init; }

    /// <summary>The label that says how far a <see cref="Preview"/> was tested.</summary>
    public string PreviewKey => Tried is null ? "preview.warning" : "preview.warningTried";

    /// <summary>
    /// The Windows version an <see cref="Undocumented"/> tweak was last seen working on (its <see cref="Proof"/>): Windows
    /// changes such values with monthly updates, so the build alone says too little.
    /// </summary>
    public ProvenVersion? ProvenOn { get; init; }

    /// <summary>
    /// The Windows version from which on the tweak has no effect any more. From there it is not offered, and where it is on it
    /// reads as applied without effect; Undo works as before.
    /// </summary>
    public WindowsRevision? BrokenFrom { get; init; }

    /// <summary>
    /// The page of Windows Settings with the same or the nearest switch ("ms-settings:taskbar"), for the tweaks that an
    /// edition of Windows or its protection driver keeps from working (<see cref="NotApplicableReason"/>).
    /// </summary>
    public string? SettingsUri { get; init; }

    /// <summary>
    /// What can stop working after the change; only what the trade-offs on the explanation page say (the docs lint checks it).
    /// A catalog entry names it; for a change built in code it comes from <see cref="SideEffects"/>.
    /// </summary>
    public List<Symptom> CanAffect { get => _canAffect is { Count: > 0 } ? _canAffect : SideEffects.Of(this); init => _canAffect = value; }
    private readonly List<Symptom>? _canAffect;

    /// <summary>Software and devices the change is known to touch, by the same rule. A tweak without it is not guaranteed to leave them alone.</summary>
    public List<Touched> Touches { get; init; } = [];

    /// <summary>
    /// An Edge policy that Microsoft lists as not applying to a profile signed in with a Microsoft account: Edge keeps its
    /// own setting there although the policy is set.
    /// </summary>
    public bool IgnoredInMicrosoftProfile { get; init; }

    /// <summary>Internal tweaks are not listed (e.g. the restore point frequency the engine sets itself).</summary>
    public bool Hidden { get; init; }

    public AppliesTo AppliesTo { get; init; } = new();

    public required List<TweakAction> Actions { get => _actions; init => _actions = value; }
    private List<TweakAction> _actions = [];

    /// <summary>The number of this tweak that the user may choose; null for a tweak that is only on or off.</summary>
    public TweakValue? Value { get; init; }

    /// <summary>The number Tunero recommends: the one the catalog's actions write.</summary>
    [JsonIgnore]
    public long? RecommendedValue => Value is null ? null : _recommended ?? WrittenValue;
    private long? _recommended;

    /// <summary>The number the actions of this definition write: the recommended one, or the one of <see cref="WithValue"/>.</summary>
    [JsonIgnore]
    public long? WrittenValue => Value is { Targets: [var first, ..] } && Actions.Find(first.Is) is { } a ? ValueTarget.NumberOf(a) : null;

    /// <summary>The number was chosen with <see cref="WithValue"/>, so nothing replaces it by the one that is set on the PC.</summary>
    [JsonIgnore]
    internal bool HasChosenValue { get; private set; }

    /// <summary>
    /// The same tweak writing <paramref name="value"/>. The id and everything else stay: on the PC it is one change, with one
    /// backup, whatever the number.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The tweak takes no number, or not this one (<see cref="TweakValue.Accepts"/>).</exception>
    public TweakDefinition WithValue(long value)
    {
        if (Value?.Accepts(value) != true) throw new ArgumentOutOfRangeException(nameof(value), value, $"{Id} does not take this number");
        var copy = (TweakDefinition)MemberwiseClone();
        copy._recommended = RecommendedValue;
        copy._actions = [.. Actions.Select(a => Value.TargetOf(a) is { } target ? a.WithNumber(target.For(value)) : a)];
        copy.HasChosenValue = true;
        return copy;
    }

    public List<string> ConflictsWith { get; init; } = [];
    public List<Condition> BlockedWhen { get; init; } = [];
    public Condition? RecommendWhen { get; init; }

    /// <summary>Every condition of this tweak: applies to, blocked when, recommended when and the impact overrides.</summary>
    public IEnumerable<Condition> Conditions() =>
        BlockedWhen.Concat(ImpactOverrides.Select(o => o.When)).Append(RecommendWhen).Append(AppliesTo.When).OfType<Condition>();

    /// <summary>Label key that explains why the tweak is recommended for this PC (shown next to "Recommended").</summary>
    public string? RecommendReasonKey { get; init; }

    /// <summary>"actions" (re-read after apply) or "afterRestart" (confirmed on the next boot).</summary>
    public string Verify { get; init; } = "actions";

    public List<string> Sources { get; init; } = [];

    /// <summary>Finding ids this tweak fixes (the finding shows a one-click fix).</summary>
    public List<string> Fixes { get; init; } = [];

    [JsonIgnore]
    public string DocId => Docs ?? Id;

    /// <summary>Boot-critical tweaks are always Expert.</summary>
    [JsonIgnore]
    public Risk EffectiveRisk => BootCritical || Actions.Any(a => a.IsBootCritical) ? Risk.Expert : Risk;

    [JsonIgnore]
    public bool IsBootCritical => BootCritical || Actions.Any(a => a.IsBootCritical);

    /// <summary>One of its actions can take several minutes (<see cref="TweakAction.TakesMinutes"/>), so new tweaks of that kind get the tag too.</summary>
    [JsonIgnore]
    public bool TakesMinutes => Actions.Any(a => a.TakesMinutes);

    /// <summary>
    /// May be part of "Apply recommended": Safe or Moderate, fully reversible, not boot-critical, no anti-cheat
    /// sensitivity, not a preview. Expert items are never included.
    /// </summary>
    [JsonIgnore]
    public bool IsBatchSafe => EffectiveRisk != Risk.Expert && Reversibility == Reversibility.Reversible && !IsBootCritical && !AntiCheatSensitive && !Preview;

    /// <summary>
    /// May be one of several the user ticked by hand and confirms together by name (<see cref="ApplyOptions.ChosenByHand"/>):
    /// also a risky one or one that is a preview, as Expert mode offers it, but none that asks a question of its own.
    /// </summary>
    [JsonIgnore]
    public bool CanBeChosenTogether => IsBatchSafe || Reversibility == Reversibility.Reversible && !IsBootCritical && !AntiCheatSensitive;
}
