using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tweaks;

/// <summary>State of a tweak on this PC, as detected from the real values.</summary>
public enum TweakState
{
    Applied,
    NotApplied,
    Partial,
    NotApplicable,
    Unsupported,
    AppliedIneffective,
    RevertedByWindows,
    EnforcedByPolicy,
    PendingRestart,

    /// <summary>Undone, but the restored value takes effect only after the next restart (still reads as applied).</summary>
    UndoPendingRestart,
}

/// <summary>A reason that prevents applying, as a label key plus values for the text.</summary>
public sealed record Block(string ReasonKey, string? Detail = null, bool CanOverride = false)
{
    /// <summary>
    /// For "block.conflict": the other change (<see cref="Detail"/> is its id), so a fix built for this PC or a service
    /// change can be named by its title like a catalog tweak.
    /// </summary>
    public TweakDefinition? Other { get; init; }
}

public sealed record TweakStatus(
    TweakDefinition Tweak,
    TweakState State,
    int Impact,
    IReadOnlyList<string> Effects,
    string? ImpactReasonKey,
    bool Recommended,
    IReadOnlyList<Block> Blocks,
    bool HasBackup)
{
    public bool IsOn => State is TweakState.Applied or TweakState.PendingRestart or TweakState.AppliedIneffective or TweakState.Partial;

    /// <summary>Why the tweak does not apply (<see cref="TweakState.NotApplicable"/>); null in every other state.</summary>
    public NotApplicableReason? WhyNot { get; init; }

    /// <summary>With <see cref="NotApplicableReason.Hardware"/>: which part it is about; null when it is about several or another one.</summary>
    public HardwareInTheWay? Hardware { get; init; }

    /// <summary>
    /// The page of Windows Settings to offer in place of the switch: only where Windows itself keeps the tweak from working.
    /// Missing hardware or a missing program has nothing to change there either.
    /// </summary>
    public string? SettingsUri => WhyNot is NotApplicableReason.Edition or NotApplicableReason.ProtectionDriver ? Tweak.SettingsUri : null;

    /// <summary>
    /// Edge ignores this policy in a profile of this user, because that profile is signed in with a personal Microsoft
    /// account. False also when the account type is not known.
    /// </summary>
    public bool IgnoredByEdge { get; init; }

    /// <summary>
    /// The change is no longer in place (<see cref="TweakState.RevertedByWindows"/>) and the user leaves it so
    /// (<see cref="TweakBackup.LeftAt"/>).
    /// </summary>
    public bool LeftAsIs { get; init; }

    /// <summary>
    /// A value of the tweak is not as Windows ships it, whoever changed it. Null when that cannot be said: no source states
    /// every default (<see cref="WindowsDefaults.Offers"/>), or a value could not be read.
    /// </summary>
    public bool? DiffersFromDefault { get; init; }

    /// <summary>
    /// A value of the tweak under a Policies key is the organization's that manages this PC, or another tool's on it
    /// (<see cref="TweakEngine.IsLeftToPolicy"/>): Tunero does not write over it, also not with Windows' default.
    /// </summary>
    public bool HeldByPolicy { get; init; }

    /// <summary>
    /// The number on this PC now, also while the tweak is off (<see cref="TweakDefinition.Value"/>). Null for a tweak without
    /// one, and where Windows has no number set.
    /// </summary>
    public long? CurrentValue { get; init; }

    /// <summary>
    /// The number an apply writes that does not say one: the one in place, else the one chosen before, else the recommended
    /// one. Null for a tweak without a number.
    /// </summary>
    public long? NextValue { get; init; }
}

public sealed record ApplyOptions
{
    /// <summary>Expert mode is on (required for Expert and boot-critical tweaks).</summary>
    public bool ExpertMode { get; init; }

    /// <summary>The user confirmed the anti-cheat warning for this tweak.</summary>
    public bool AcknowledgeAntiCheat { get; init; }

    /// <summary>The user chose to continue although no restore point could be created.</summary>
    public bool ContinueWithoutRestorePoint { get; init; }

    /// <summary>
    /// No restore point is tried at all (the first sign-in on a new installation, which has nothing to go back to). A
    /// later change without this option still makes the session's one.
    /// </summary>
    public bool WithoutRestorePoint { get; init; }

    /// <summary>Called right before the restore point is made, which can take a minute (the progress banner says so).</summary>
    public Action? RestorePointStarting { get; init; }

    /// <summary>The run the change belongs to (<see cref="TweakBackup.RunId"/>); <see cref="ChangeSession"/> sets it.</summary>
    public string? RunId { get; init; }

    /// <summary>The change is applied again after a reset: its backup keeps the run it was made in.</summary>
    public bool Reapplies { get; init; }

    /// <summary>
    /// The numbers the user chose, by tweak id (<see cref="TweakDefinition.Value"/>). A tweak that is not named keeps the
    /// number it has (<see cref="TweakStatus.NextValue"/>). One outside the range is refused, never changed to the nearest.
    /// </summary>
    public IReadOnlyDictionary<string, long> Values { get; init; } = NoValues;

    public static readonly IReadOnlyDictionary<string, long> NoValues = new Dictionary<string, long>();

    /// <summary>The setup that asks for the change (<see cref="TweakBackup.Setup"/>); null when the user does.</summary>
    public string? Setup { get; init; }

    /// <summary>
    /// Whose the changes were before they were undone for a while, by tweak id: "Before and after" turns one off to measure
    /// without it and on again, which makes it nobody else's.
    /// </summary>
    public IReadOnlyDictionary<string, BackupOwner> Owners { get; init; } = NoOwners;

    private static readonly IReadOnlyDictionary<string, BackupOwner> NoOwners = new Dictionary<string, BackupOwner>();

    /// <summary>
    /// The user ticked every change of the batch and confirmed them together by name (several services set to Disabled): the
    /// batch takes those too that "Apply recommended" leaves out (<see cref="TweakDefinition.CanBeChosenTogether"/>). An Expert
    /// one still needs <see cref="ExpertMode"/>.
    /// </summary>
    public bool ChosenByHand { get; init; }

    /// <summary>The change is made together with others after one confirmation, and does not wait for one of its own.</summary>
    public bool TakesTogether(TweakDefinition t) => t.IsBatchSafe || ChosenByHand && t.CanBeChosenTogether;
}

/// <summary>
/// One target that could not be changed or put back. What it is stands apart from why: the target of a startup entry, a
/// service or a task holds its name, which a report leaves out.
/// </summary>
/// <param name="Reason">As Windows or the tool said it; what Tunero itself names in it stands in quotation marks.</param>
/// <param name="Key">The target (<see cref="Actions.TweakAction.TargetKey"/>); null for an error about no single one.</param>
/// <param name="Place">The target in words, for the window.</param>
public sealed record ChangeFailure(string Reason, string? Key = null, string? Place = null)
{
    /// <summary>The reason in the window's language, where Tunero knows it (<see cref="ChangeRefusedException"/>).</summary>
    public TargetText? Text { get; init; }

    internal static ChangeFailure Of(Exception ex, string? key = null, string? place = null) => new(ex.Message, key, place) { Text = (ex as ChangeRefusedException)?.Reason };

    public override string ToString() => Place is null ? Reason : $"{Place}: {Reason}";

    /// <summary>As <see cref="ToString"/>, in the window's language as far as it is known.</summary>
    public string In(string lang)
    {
        var reason = Text is null ? Reason : Docs.Labels.Current.Render(lang, Text);
        return Place is null ? reason : $"{Docs.Labels.Current.Target(lang, Place)}: {reason}";
    }
}

public enum ApplyOutcome { Applied, AppliedIneffective, Blocked, NeedsRestorePointDecision, Failed, NothingToDo }

/// <param name="LeftChanged">Failed, and part of the change could not be rolled back: the backup is kept for Undo.</param>
/// <param name="BackupNotUpdated">
/// Applied, but the backup could not be updated with what was written. The originals were saved before the first write,
/// so Undo still restores them; until the next change the app may not know that a restart is pending.
/// </param>
public sealed record ApplyResult(ApplyOutcome Outcome, IReadOnlyList<ChangeLine> Changes, string? Error = null, IReadOnlyList<Block>? Blocks = null, bool LeftChanged = false,
    bool BackupNotUpdated = false)
{
    /// <summary><see cref="Error"/> per target; null when nothing failed.</summary>
    public IReadOnlyList<ChangeFailure>? Failures { get; init; }

    /// <summary><see cref="Error"/> in the window's language, where the reason is one Tunero knows.</summary>
    public string? ErrorIn(string lang) => !LeftChanged && Failures is [{ Text: { } text }] ? Docs.Labels.Current.Render(lang, text) : Error;

    /// <summary>The number that was written, for a tweak that has one.</summary>
    public long? Value { get; init; }
}

public sealed record BatchItemResult(TweakDefinition Tweak, ApplyResult Result);

/// <summary>
/// Where a batch or undo all is: <paramref name="Tweak"/> starts after <paramref name="Done"/> of <paramref name="Total"/>,
/// or makes the restore point first (<paramref name="RestorePoint"/>).
/// </summary>
public sealed record BatchStep(int Done, int Total, TweakDefinition? Tweak, bool RestorePoint = false)
{
    /// <summary>
    /// What became of the change before this one, for a list that marks each row as it ends: a tick on a row whose change
    /// failed would be untrue until the run is over. Null at the first one; the last result comes with the outcome.
    /// </summary>
    public BatchItemResult? Applied { get; init; }

    /// <summary>The same in an undo.</summary>
    public (TweakDefinition Tweak, RevertResult Result)? Undone { get; init; }
}

public sealed record RevertResult(bool Success, IReadOnlyList<string> AlreadyRevertedByWindows, IReadOnlyList<ChangeFailure> Errors)
{
    /// <summary>A restored value takes effect only after a restart.</summary>
    public bool Restart { get; init; }

    /// <summary>A restored value takes effect only after signing out and in again.</summary>
    public bool SignOut { get; init; }

    /// <summary>How many targets keep a value, or a part of one, that was set since: not those that already had their original again.</summary>
    public int Stays { get; init; }

    /// <summary>Nothing went back: you, Windows or another program had set another value since, and it stays. No success to report.</summary>
    public bool Kept { get; init; }
}

/// <summary>
/// A change this app made that is no longer in place. <see cref="AppliedOn"/>: the Windows version it was last known to be
/// in place on (its last apply, or a later scan that still found it, <see cref="TweakBackup.KeptOnVersion"/>).
/// <see cref="Current"/>: the one it was first found gone on (<see cref="TweakBackup.GoneOnVersion"/>), else the PC's version now.
/// </summary>
public sealed record DriftItem(TweakDefinition Tweak, TweakBackup Backup, string? AppliedOn, string Current)
{
    /// <summary>The version (build and update revision) was newer when the change was found gone: an update is the likely cause.</summary>
    public bool WindowsUpdatedSince => Order(AppliedOn, Current) > 0;

    /// <summary>
    /// The version was older: Windows was set back (System Restore, an uninstalled update), and the changes made since went
    /// with it. The user did that, often because something was broken, so nothing puts them back without being asked.
    /// </summary>
    public bool WindowsSetBack => Order(AppliedOn, Current) < 0;

    /// <summary>
    /// Why this PC no longer gets the change (<see cref="TweakEngine.LastingBlock"/>): applying it again would be refused, now
    /// and after every scan. Null: it can be applied again.
    /// </summary>
    public Block? Blocked { get; init; }

    /// <summary>The user leaves it as it is: known, and nothing to mention.</summary>
    public bool LeftAsIs => Backup.LeftAt is not null;

    /// <summary>True when <paramref name="current"/> is another Windows version than <paramref name="on"/> (a build number alone compares by build).</summary>
    public static bool IsOtherVersion(string? on, string current) => Order(on, current) is not (null or 0);

    /// <summary>True when <paramref name="current"/> is a newer Windows version than <paramref name="on"/>.</summary>
    public static bool IsNewerVersion(string? on, string current) => Order(on, current) > 0;

    /// <summary>
    /// Whether <paramref name="current"/> is newer (1), the same (0) or older (-1) than <paramref name="on"/>; null when one
    /// of them is not known or not a version.
    /// </summary>
    internal static int? Order(string? on, string current)
    {
        if (Parts(on) is not { } a || Parts(current) is not { } b) return null;
        return a.Build != b.Build || a.Revision is null || b.Revision is null ? b.Build.CompareTo(a.Build) : b.Revision.Value.CompareTo(a.Revision.Value);

        static (int Build, int? Revision)? Parts(string? version)
        {
            var parts = (version ?? "").Split('.');
            var numbers = parts.Select(p => int.TryParse(p, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1).ToList();
            return numbers.Contains(-1) || numbers.Count > 2 ? null : (numbers[0], numbers.Count == 2 ? numbers[1] : null);
        }
    }
}

/// <summary>
/// Detect -> preflight -> restore point -> backup (first-original) -> apply with per-tweak rollback -> verify -> log
///. Undo restores originals unless Windows already changed the value (feature-update-aware).
/// </summary>
/// <param name="windowsVersion">Full Windows version ("26300.9550"); defaults to the build number.</param>
/// <param name="catalog">The tweak catalog (runtime tweaks are those it does not contain); null = the embedded catalog.</param>
public sealed partial class TweakEngine(ActionContext ctx, BackupStore store, IRestorePoints restorePoints, string appVersion, int windowsBuild, string? windowsVersion = null,
    TweakCatalog? catalog = null)
{
    private readonly TweakCatalog _catalog = catalog ?? TweakCatalog.Current;

    public string WindowsVersion { get; } = windowsVersion ?? windowsBuild.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public const string RestorePointFrequencyTweak = "system.restorePointFrequency";

    private bool _restorePointDone;

    /// <summary>The next change of this session first creates a restore point (when System Protection is on).</summary>
    public bool RestorePointPending => !_restorePointDone;

    /// <summary>For it, that change also lifts Windows' limit of one restore point a day; not where it is lifted already, or its backup is damaged.</summary>
    public bool LiftsRestorePointLimit => RestorePointPending && PeekBackup(RestorePointFrequencyTweak) is null && !store.IsDamaged(RestorePointFrequencyTweak)
        && _catalog.Get(RestorePointFrequencyTweak) is { } limit && Expand(limit).Any(a => SafeState(a) == ActionState.NotApplied);

    public ActionContext Context => ctx;
    public BackupStore Store => store;

    // ---------------- detection ----------------

    public IReadOnlyList<TweakStatus> DetectAll(IEnumerable<TweakDefinition> tweaks, Facts facts)
    {
        var list = tweaks.ToList();
        // One read of every backup file for the whole detection instead of several per tweak. It is passed along, not kept
        // in a field, so two detections at once (a scan and a page) never see each other's read.
        var view = ReadBackups() with { Paused = PausedIds() };
        var first = list.Select(t => (t, state: DetectState(t, facts, view))).ToList();
        return first.Select(x => BuildStatus(x.t, x.state, facts, view)).ToList();
    }

    private BackupView ReadBackups()
    {
        var read = store.ReadAll();
        return new BackupView(read.Own.ToDictionary(b => b.TweakId, StringComparer.Ordinal), read.OtherAccounts);
    }

    /// <summary>The backups as one detection read them; null outside a detection (each lookup reads the file).</summary>
    private sealed record BackupView(IReadOnlyDictionary<string, TweakBackup> Own, IReadOnlySet<string> OtherAccounts)
    {
        /// <summary>The changes a search for a cause has turned off (<see cref="PausedIds"/>).</summary>
        public IReadOnlySet<string> Paused { get; init; } = NonePaused;

        /// <summary>The actions each tweak expanded to in this detection, so the conflict check does not expand them again.</summary>
        public Dictionary<string, IReadOnlyList<TweakAction>> Expanded { get; } = new(StringComparer.Ordinal);

        /// <summary>The targets of the backups, built when the first tweak needs them.</summary>
        public TargetIndex? Targets { get; set; }
    }

    private TweakBackup? BackupOf(string id, BackupView? view) => view is null ? PeekBackup(id) : view.Own.GetValueOrDefault(id);

    /// <summary>What the backups of this account wrote: from the detection's read, or read now outside a detection.</summary>
    private TargetIndex TargetsOf(BackupView? view)
    {
        if (view?.Targets is { } kept) return kept;
        IEnumerable<TweakBackup> backups;
        if (view is not null)
        {
            backups = view.Own.Values;
        }
        else
        {
            try
            {
                backups = store.All();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("engine", $"backups unreadable for the conflict check: {ex.Message}");
                backups = [];
            }
        }
        var index = new TargetIndex(backups, Resolve, StoredAction);
        if (view is not null) view.Targets = index;
        return index;
    }

    private bool HeldByAnotherAccount(string id, BackupView? view) => view?.OtherAccounts.Contains(id) ?? store.HeldByAnotherAccount(id);

    /// <summary>For display and checks only: a backup that is locked right now counts as absent (apply and undo fail instead).</summary>
    private TweakBackup? PeekBackup(string id)
    {
        try
        {
            return store.Get(id);
        }
        catch (BackupUnreadableException ex)
        {
            Log.Warn("engine", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Starts the slow reads of <paramref name="when"/> side by side in the background (a tool takes up to seconds, the
    /// NVIDIA driver settings a quarter of a second to open), so that the tweak detection after the hardware scan finds
    /// them done instead of waiting for each in turn. Only for the app's context (its runner keeps results in
    /// <see cref="ReadCache"/>; test fakes do not). A read that fails is left for the detection to report.
    /// </summary>
    public Task PrefetchReads(IEnumerable<TweakDefinition> tweaks, EarlyRead when)
    {
        if (!ReadCache.IsEnabled(ctx.Processes)) return Task.CompletedTask;
        var actions = tweaks.SelectMany(t => t.Actions).Where(a => a.EarlyRead == when).ToList();
        return Task.WhenAll(actions.Select(a => Task.Run(() =>
        {
            try
            {
                a.Read(ctx);
            }
            catch (Exception ex)
            {
                Log.Debug("engine", $"early read of {a.TargetKey} failed: {ex.Message}");
            }
        })));
    }

    public TweakStatus Detect(TweakDefinition t, Facts facts) => BuildStatus(t, DetectState(t, facts), facts, null);

    private TweakStatus BuildStatus(TweakDefinition t, TweakState state, Facts facts, BackupView? view)
    {
        var (impact, effects, reason) = ImpactFor(t, facts);
        // Expert mode is a UI filter, not a reason to show a tweak as blocked; the anti-cheat warning is kept.
        var blocks = Preflight(t, facts, new ApplyOptions { ExpertMode = true }, view);
        var recommended = state is TweakState.NotApplied or TweakState.Partial or TweakState.RevertedByWindows
                          && t.RecommendWhen?.Evaluate(facts) == true && blocks.Count == 0;
        var backup = BackupOf(t.Id, view);
        var number = t.Value is null || state == TweakState.NotApplicable ? null : NumberNow(t);
        return new TweakStatus(t, state, impact, effects, reason, recommended, blocks, backup is not null)
        {
            CurrentValue = number,
            NextValue = NextNumber(t, number, backup),
            LeftAsIs = state == TweakState.RevertedByWindows && backup?.LeftAt is not null,
            WhyNot = state == TweakState.NotApplicable ? WhyNotApplicable(t, facts) : null,
            Hardware = state == TweakState.NotApplicable ? WhichHardware(t, facts) : null,
            IgnoredByEdge = t.IgnoredInMicrosoftProfile && facts.Get("edge.microsoftProfile") is true,
            DiffersFromDefault = state == TweakState.NotApplicable ? null : DiffersFromDefault(t, view),
            HeldByPolicy = state != TweakState.NotApplicable && HoldsForeignPolicy(t.Id, ActionsOf(t, view), facts, view),
        };
    }

    /// <summary>Compares every value of <paramref name="t"/> with its Windows default (<see cref="TweakStatus.DiffersFromDefault"/>).</summary>
    private bool? DiffersFromDefault(TweakDefinition t, BackupView? view)
    {
        if (!WindowsDefaults.Offers(t)) return null;
        using var hold = HoldHives(t);
        try
        {
            var differs = false;
            foreach (var a in (view?.Expanded.GetValueOrDefault(t.Id) ?? Expand(t)).OfType<RegistryAction>())
            {
                if (a.IsWindowsDefault(ctx) is not { } same) return null;
                differs |= !same;
            }
            return differs;
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"{t.Id}: could not compare with the Windows default: {ex.Message}");
            return null;
        }
    }

    public TweakState DetectState(TweakDefinition t, Facts facts) => DetectState(t, facts, null);

    private TweakState DetectState(TweakDefinition t, Facts facts, BackupView? view)
    {
        if (!AppliesTo(t, facts)) return TweakState.NotApplicable;
        using var hold = HoldHives(t);
        var actions = Expand(t, view);
        if (view is not null) view.Expanded[t.Id] = actions;
        var states = actions.Select(a => SafeState(a)).ToList();
        var supported = states.Where(s => s != ActionState.Unsupported).ToList();
        if (supported.Count == 0) return TweakState.Unsupported;
        if (ActivePendingUndo(t, actions) is not null) return TweakState.UndoPendingRestart;

        var appliedCount = supported.Count(s => s == ActionState.Applied);
        var state = appliedCount == supported.Count ? TweakState.Applied : appliedCount == 0 ? TweakState.NotApplied : TweakState.Partial;

        // Off for a test (CulpritSearch): neither reset by Windows nor waiting for a restart.
        if ((view?.Paused ?? PausedIds()).Contains(t.Id)) return state;

        // Before the backup is looked at: a policy that came after a change of this app is no reset to apply again.
        if (state != TweakState.Applied && HoldsForeignPolicy(t.Id, actions, facts, view)) return TweakState.EnforcedByPolicy;

        if (BackupOf(t.Id, view) is { } backup)
        {
            // Pending restart: everything reads as applied, except changes that only show their value after the restart.
            if (IsRestartPending(backup) && actions.Select((a, i) => (a, s: states[i])).All(x => x.s != ActionState.NotApplied || x.a.TakesEffectAfterRestart))
                return TweakState.PendingRestart;
            // We applied it, now it is gone: a feature update or another tool reset it (drift). Only
            // targets we changed count: a newly added adapter or a target outside the backup is simply not applied.
            // A target that still holds what the app wrote is not drift either: a newer catalog version asks for
            // another value there, and the tweak simply reads as not (fully) applied. Nor is a target that another change
            // of this app wrote since and still holds (two changes on one target from before the conflict check by
            // shared target): reapplying this one would undo that change. Nor is a change that a crash cut off before
            // it was in place (none of its entries says what was written): Windows reset nothing there.
            if (backup.Entries.Exists(e => e.Applied is not null) && actions.Select((a, i) => (a, s: states[i])).Any(x => x.s == ActionState.NotApplied && backup.Entry(x.a.TargetKey) is { } entry
                    && !StillHoldsWhatWasWritten(x.a, entry) && !HeldByAnotherChange(t.Id, x.a, view)))
                return TweakState.RevertedByWindows;
        }
        // The value is there, but this version of Windows no longer reads it.
        if (state == TweakState.Applied && t.BrokenFrom?.Reached(facts) == true) return TweakState.AppliedIneffective;
        return state;
    }

    private bool StillHoldsWhatWasWritten(TweakAction a, BackupEntry entry)
    {
        if (entry.Applied is not { } applied) return false;
        try
        {
            return a.IsStillApplied(ctx, applied);
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"{a.TargetKey}: could not compare with the written value: {ex.Message}");
            return false;
        }
    }

    /// <summary>Another tweak's change wrote an overlapping target and it still holds what that change wrote.</summary>
    private bool HeldByAnotherChange(string tweakId, TweakAction a, BackupView? view)
    {
        var index = TargetsOf(view);
        if (index.IsEmpty) return false;
        foreach (var target in TargetOverlap.Of(a))
            foreach (var w in index.Writers(target, tweakId))
                if (w.Entry.Applied is not null && (w.Action ?? CurrentAction(w)) is { } other && StillHoldsWhatWasWritten(other, w.Entry))
                    return true;
        return false;
    }

    /// <summary>For an entry stored without its action (older backups): the action its tweak expands to now under that key.</summary>
    private TweakAction? CurrentAction(TargetWriter w)
    {
        try
        {
            return Resolve(w.Backup) is { } t ? Expand(t).FirstOrDefault(x => x.TargetKey == w.Entry.TargetKey) : null;
        }
        catch (Exception ex)
        {
            Log.Debug("engine", $"{w.Backup.TweakId}: action of {w.Entry.TargetKey} unknown: {ex.Message}");
            return null;
        }
    }

    private ActionState SafeState(TweakAction a)
    {
        try
        {
            return a.State(ctx);
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"state of {a.TargetKey} unreadable: {ex.Message}");
            return ActionState.Unsupported;
        }
    }

    /// <summary>
    /// Whether what <paramref name="t"/> sets reads now as Windows ships it (<see cref="WindowsDefaults.Compare"/>);
    /// <see cref="DefaultMatch.Unknown"/> also when a value cannot be read.
    /// </summary>
    public DefaultMatch CompareWithDefault(TweakDefinition t)
    {
        try
        {
            using var hold = HoldHives(t);
            return WindowsDefaults.Compare(Expand(t), ctx);
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"{t.Id}: not compared with the Windows default: {ex.Message}");
            return DefaultMatch.Unknown;
        }
    }

    public static bool AppliesTo(TweakDefinition t, Facts facts) => WhyNotApplicable(t, facts) is null;

    /// <summary>
    /// Why <paramref name="t"/> does not apply to this PC; null when it does. With several reasons the one the user can do
    /// least about: a tweak for a laptop that also needs Pro has nothing to offer in Windows Settings on a desktop.
    /// </summary>
    public static NotApplicableReason? WhyNotApplicable(TweakDefinition t, Facts facts)
    {
        var a = t.AppliesTo;
        var build = facts.Get("os.build") as int? ?? 0;
        if (build != 0 && (build < a.MinBuild || (a.MaxBuild is { } max && build > max))) return NotApplicableReason.WindowsVersion;
        if (a.CpuVendor is { Count: > 0 } cpus && facts.Get("cpu.vendor") is string cpu && !cpus.Contains(cpu, StringComparer.OrdinalIgnoreCase)) return NotApplicableReason.Hardware;
        if (a.GpuVendor is { Count: > 0 } gpus && !gpus.Any(g => facts.Get($"gpu.has{char.ToUpperInvariant(g[0])}{g[1..]}") is true)) return NotApplicableReason.Hardware;
        if (a.FormFactor == "desktop" && facts.Get("system.laptop") is true) return NotApplicableReason.Hardware;
        if (a.FormFactor == "laptop" && facts.Get("system.laptop") is false) return NotApplicableReason.Hardware;
        if (a.When is not { } when || when.Evaluate(facts)) return null;
        // The parts of an "all" fail on their own; any other condition is one part.
        var reasons = (when.All ?? [when]).Where(c => !c.Evaluate(facts)).Select(c => ReasonOf(c, facts)).ToHashSet();
        NotApplicableReason[] order = [NotApplicableReason.Hardware, NotApplicableReason.Program, NotApplicableReason.Other, NotApplicableReason.Edition,
            NotApplicableReason.ProtectionDriver, NotApplicableReason.BalancedPlan];
        return order.Where(reasons.Contains).Cast<NotApplicableReason?>().FirstOrDefault() ?? NotApplicableReason.Other;
    }

    /// <summary>The part of the PC that keeps <paramref name="t"/> from applying, where it is one part.</summary>
    public static HardwareInTheWay? WhichHardware(TweakDefinition t, Facts facts)
    {
        if (WhyNotApplicable(t, facts) != NotApplicableReason.Hardware) return null;
        var a = t.AppliesTo;
        if (a.FormFactor == "desktop" && facts.Get("system.laptop") is true) return HardwareInTheWay.Desktop;
        if (a.FormFactor == "laptop" && facts.Get("system.laptop") is false) return HardwareInTheWay.Laptop;
        // The conditions come after the vendors: with none, or while they hold, a vendor is what is in the way.
        if (a.When is not { } when || when.Evaluate(facts))
            return a.CpuVendor is { Count: > 0 } cpus && facts.Get("cpu.vendor") is string cpu && !cpus.Contains(cpu, StringComparer.OrdinalIgnoreCase)
                ? HardwareInTheWay.Processor : HardwareInTheWay.GraphicsCard;
        var parts = (when.All ?? [when]).Where(c => !c.Evaluate(facts) && ReasonOf(c, facts) == NotApplicableReason.Hardware).SelectMany(c => c.ReferencedFacts()).Select(f => f switch
        {
            "system.laptop" => facts.Get(f) is true ? HardwareInTheWay.Desktop : HardwareInTheWay.Laptop,
            _ => f.Split('.')[0] switch
            {
                "cpu" => HardwareInTheWay.Processor,
                "gpu" => HardwareInTheWay.GraphicsCard,
                "memory" => HardwareInTheWay.Memory,
                "storage" => HardwareInTheWay.Drives,
                _ => (HardwareInTheWay?)null,
            },
        }).Distinct().ToList();
        return parts.Count == 1 ? parts[0] : null;
    }

    /// <summary>What a condition that does not hold is about, by its facts. An unknown fact says nothing about this PC.</summary>
    private static NotApplicableReason ReasonOf(Condition c, Facts facts)
    {
        if (!c.CanEvaluate(facts)) return NotApplicableReason.Other;
        var kinds = c.ReferencedFacts().Select(f => f switch
        {
            // A tweak made for Home alone has its counterpart on the other editions: nothing to offer in Windows Settings
            // there, and Windows would not ignore its value either.
            "os.edition" => c.In?.Any(e => e.GetString() == "Core") == true ? NotApplicableReason.Other : NotApplicableReason.Edition,
            "ucpd.running" => NotApplicableReason.ProtectionDriver,
            "power.personality" => NotApplicableReason.BalancedPlan,
            _ => f.Split('.')[0] switch
            {
                "browser" or "office" => NotApplicableReason.Program,
                "cpu" or "gpu" or "memory" or "storage" or "system" or "power" => NotApplicableReason.Hardware,
                _ => NotApplicableReason.Other,
            },
        }).Distinct().ToList();
        return kinds.Count == 1 ? kinds[0] : NotApplicableReason.Other;
    }

    public static (int Impact, IReadOnlyList<string> Effects, string? ReasonKey) ImpactFor(TweakDefinition t, Facts facts)
    {
        foreach (var o in t.ImpactOverrides)
            if (o.When.Evaluate(facts)) return (o.Gaming, o.Effect ?? t.Impact.Effect, o.ReasonKey);
        return (t.Impact.Gaming, t.Impact.Effect, null);
    }

    private static bool IsPolicyPath(string path) => path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The block reason of a change that would write over a policy this app did not set (<see cref="IsLeftToPolicy"/>).</summary>
    public const string PolicyBlock = "block.policy";

    /// <summary>
    /// The change would write over a value under a Policies key that the organization managing this PC, or another tool on it,
    /// set, or a power setting that a Group Policy overrides. The preflight refuses it, so it stays whatever asks for the
    /// change: the window, an import, the command line or the task at sign-in.
    /// </summary>
    public bool IsLeftToPolicy(TweakDefinition t, Facts facts) => AppliesTo(t, facts) && IsLeftToPolicy(t, facts, null);

    private bool IsLeftToPolicy(TweakDefinition t, Facts facts, BackupView? view)
    {
        // Windows itself says whether a policy overrides a power setting, on every PC.
        if (t.Actions.OfType<PowerSettingAction>().Any(a => a.IsHeldByPolicy(ctx)) && ActionsOf(t, view).Any(a => a is PowerSettingAction && SafeState(a) == ActionState.NotApplied)) return true;
        if (facts.Get("device.managed") is not true) return false;
        var actions = ActionsOf(t, view);
        return HoldsForeignPolicy(t.Id, actions, facts, view) && actions.Any(a => SafeState(a) == ActionState.NotApplied);
    }

    /// <summary>
    /// On a managed PC: there is a policy value that this app did not write. Its own values stay its own to change and to undo,
    /// as long as they hold what it wrote.
    /// </summary>
    private bool HoldsForeignPolicy(string tweakId, IReadOnlyList<TweakAction> actions, Facts facts, BackupView? view) =>
        facts.Get("device.managed") is true
        && actions.OfType<RegistryAction>().Any(a => IsPolicyPath(a.Path) && SafeRead(a) is { Existed: true } now && !WroteItself(tweakId, a, now, view));

    private bool WroteItself(string tweakId, RegistryAction a, StoredValue now, BackupView? view)
    {
        if (BackupOf(tweakId, view)?.Entry(a.TargetKey) is { } entry)
        {
            // Without a written value the run was cut off before it was noted: anything but the original is from that run.
            if (entry.Applied is null ? !now.SameAs(entry.Original) : StillHoldsWhatWasWritten(a, entry)) return true;
        }
        return HeldByAnotherChange(tweakId, a, view);
    }

    // ---------------- preflight / guard rules ----------------

    /// <summary>
    /// The first reason that lasts as long as this PC and this Windows version stay what they are: the version no longer reads
    /// the setting, or a rule of the catalog keeps the change off such a PC (hibernation on a laptop). Null without one.
    /// </summary>
    internal static Block? LastingBlock(TweakDefinition t, Facts facts) => LastingBlocks(t, facts).FirstOrDefault();

    private static IEnumerable<Block> LastingBlocks(TweakDefinition t, Facts facts)
    {
        if (t.BrokenFrom is { } broken && broken.Reached(facts)) yield return new Block("block.brokenFrom", broken.ToString());
        foreach (var c in t.BlockedWhen.Where(c => c.Evaluate(facts))) yield return new Block(c.ReasonKey ?? "block.guardRule");
    }

    public List<Block> Preflight(TweakDefinition t, Facts facts, ApplyOptions options) => Preflight(t, facts, options, null);

    private List<Block> Preflight(TweakDefinition t, Facts facts, ApplyOptions options, BackupView? view)
    {
        var blocks = new List<Block>();
        if (!AppliesTo(t, facts)) blocks.Add(new Block("block.notApplicable"));
        else if (IsLeftToPolicy(t, facts, view)) blocks.Add(new Block(PolicyBlock));
        blocks.AddRange(LastingBlocks(t, facts));
        if (options.Values.TryGetValue(t.Id, out var wanted) && t.Value?.Accepts(wanted) != true) blocks.Add(ValueRefused(t, wanted));
        // A guard whose facts could not be read (a probe failed) fails closed: the danger it guards against may be there.
        if (t.BlockedWhen.Any(c => !c.CanEvaluate(facts)) && blocks.Count == 0) blocks.Add(new Block("block.cannotCheck"));
        if (t.AntiCheatSensitive && facts.Get("anticheat.strict") is true && !options.AcknowledgeAntiCheat)
            blocks.Add(new Block("block.antiCheat", facts.Get("anticheat.strictNames") as string, CanOverride: true));
        // The installed software could not be read (its probe failed): a strict anti-cheat may be there, so it asks as well.
        if (t.AntiCheatSensitive && facts.Get("anticheat.strict") is null && !options.AcknowledgeAntiCheat)
            blocks.Add(new Block("block.antiCheatUnread", CanOverride: true));
        if (t.EffectiveRisk == Risk.Expert && !options.ExpertMode) blocks.Add(new Block("block.expertMode", CanOverride: true));
        // Conflicts: only changes this app made and has not undone. A value that merely matches the other tweak (the
        // Windows default Balanced plan matches power.balancedPlan) is not a change to protect; this tweak's own backup
        // keeps it as the original, so undo brings it back.
        foreach (var other in Conflicts(t, facts, view)) blocks.Add(new Block("block.conflict", other.TweakId) { Other = Resolve(other) });
        // A backup file that cannot be read still holds the true originals: applying again would record the changed
        // values as originals and overwrite it.
        if (store.IsDamaged(t.Id)) blocks.Add(new Block("block.backupDamaged", store.DamagedFile(t.Id)));
        if (HeldByAnotherAccount(t.Id, view)) blocks.Add(new Block("block.otherAccount"));
        if (facts.Get("elevated") is false) blocks.Add(new Block("block.notElevated"));
        return blocks;
    }

    /// <summary>
    /// The changes of other tweaks this one conflicts with: declared in either direction, or by a shared target (the
    /// actions expanded for this PC against what the backups recorded), so neither the catalog nor a fix built at run time
    /// has to name every pair. A tweak that does not apply here is blocked anyway and not expanded.
    /// </summary>
    private List<TweakBackup> Conflicts(TweakDefinition t, Facts facts, BackupView? view)
    {
        var found = new List<TweakBackup>();
        void Add(TweakBackup? b)
        {
            if (b is not null && !string.Equals(b.TweakId, t.Id, StringComparison.Ordinal) && !found.Exists(f => f.TweakId == b.TweakId)) found.Add(b);
        }
        foreach (var id in t.ConflictsWith) Add(BackupOf(id, view));
        var index = TargetsOf(view);
        if (index.IsEmpty || !AppliesTo(t, facts)) return found;
        foreach (var b in index.DeclaringConflictWith(t.Id)) Add(b);
        foreach (var target in ActionsOf(t, view).SelectMany(TargetOverlap.Of).Distinct())
            foreach (var w in index.Writers(target, t.Id))
                Add(w.Backup);
        return found;
    }

    /// <summary>
    /// Whether a change of this app that is not undone wrote what an action writes, from one read of the backups: the check
    /// for leftovers of other tools leaves those alone.
    /// </summary>
    /// <param name="except">Changes that do not count, by tweak id.</param>
    public Func<TweakAction, bool> OwnTargets(Func<string, bool> except)
    {
        var index = TargetsOf(null);
        return index.IsEmpty ? _ => false : a => TargetOverlap.Of(a).Any(t => index.Writers(t, "").Any(w => !except(w.Backup.TweakId)));
    }

    /// <summary>
    /// The ids of <paramref name="tweaks"/> that <see cref="Preflight(TweakDefinition, Facts, ApplyOptions)"/> would block
    /// for a conflict with another change of this app (declared, or a shared target such as one side of a power setting),
    /// from one read of the backups. The re-apply task leaves them for the user instead of failing at every sign-in.
    /// </summary>
    internal IReadOnlySet<string> ConflictingWithAnotherChange(IEnumerable<TweakDefinition> tweaks, Facts facts)
    {
        var view = ReadBackups();
        return tweaks.Where(t => Conflicts(t, facts, view).Count > 0).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The actions for this PC, for the checks before a change; when they cannot be built (an adapter list that fails to read),
    /// the catalog's own. Their plain targets still count; a template then misses what was written per adapter, but the
    /// preflight does not fail. It needs no hive held: templates read the adapters and the power plan, not the Default profile.
    /// </summary>
    private IReadOnlyList<TweakAction> ActionsOf(TweakDefinition t, BackupView? view)
    {
        if (view?.Expanded.GetValueOrDefault(t.Id) is { } expanded) return expanded;
        try
        {
            return Expand(t);
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"{t.Id}: actions for the checks before a change not expanded: {ex.Message}");
            return t.Actions;
        }
    }

    // ---------------- preview ----------------

    public IReadOnlyList<ChangeLine> Preview(TweakDefinition t)
    {
        using var hold = HoldHives(t);
        var backup = PeekBackup(t.Id);
        return Expand(t).SelectMany(IEnumerable<ChangeLine> (a) =>
        {
            try
            {
                return [a.Change(ctx, backup?.Entry(a.TargetKey)?.Original), .. a.Kept(ctx)];
            }
            catch (Exception ex)
            {
                return [new ChangeLine(a.TargetKey, "(unreadable)", ex.Message)];
            }
        }).ToList();
    }

    /// <summary>What this app wrote (before) and what an undo brings back (after), for every target of a backup, worded as in <see cref="Preview"/>.</summary>
    public IReadOnlyList<ChangeLine> Saved(TweakBackup backup) => [.. backup.Entries.Select(e =>
    {
        var action = StoredAction(e);
        string Words(StoredValue value) => action?.InWords(ctx, value) ?? value.Display;
        var (wrote, was) = e.Applied is { } applied ? StoredValue.Apart(applied, Words(applied), e.Original, Words(e.Original)) : ("?", Words(e.Original));
        return new ChangeLine(e.Description, wrote, was, e.Label);
    })];

    /// <summary>
    /// <see cref="Saved"/> for the question before an undo, compared with this PC: a value set since stays, one that already is the
    /// original again has nothing to do. Only for targets that are read quickly and go back as a whole; the others say nothing about it.
    /// </summary>
    public IReadOnlyList<ChangeLine> UndoPreview(TweakDefinition t, TweakBackup backup)
    {
        var lines = Saved(backup);
        var current = new Dictionary<string, TweakAction>();
        foreach (var a in Expand(t)) current.TryAdd(a.TargetKey, a);
        return [.. backup.Entries.Zip(lines, (e, line) =>
        {
            var a = StoredAction(e);
            if (e.Applied is null || a is not (RegistryAction { RemoveKeyOnUndo: null or "" } or ServiceAction or ScheduledTaskAction)) return line;
            if (IsStillThisNumber(t, current.GetValueOrDefault(e.TargetKey)) || StillHoldsWhatWasWritten(a, e) || SafeRead(a) is not { } now) return line;
            return a.HoldsSame(now, e.Original) ? line with { AlreadyBack = true } : line with { Since = a.InWords(ctx, now) };
        })];
    }

    // ---------------- apply ----------------

    /// <summary>
    /// "Apply recommended": applies each batch-safe tweak in order with the normal pipeline (one restore point for the
    /// whole batch, per-tweak rollback). Stops early when the restore point decision is needed, and before the next
    /// change when <paramref name="stop"/> is set (a change is never left half done).
    /// </summary>
    public async Task<IReadOnlyList<BatchItemResult>> ApplyBatchAsync(IEnumerable<TweakDefinition> tweaks, Facts facts,
        ApplyOptions options, IProgress<BatchStep>? progress = null, CancellationToken stop = default)
    {
        var results = new List<BatchItemResult>();
        var list = tweaks.ToList();
        foreach (var t in list)
        {
            if (stop.IsCancellationRequested) break;
            if (!options.TakesTogether(t))
            {
                results.Add(new BatchItemResult(t, new ApplyResult(ApplyOutcome.Blocked, [], Blocks: [new Block("block.notBatchSafe")])));
                continue;
            }
            var done = results.Count;
            progress?.Report(new BatchStep(done, list.Count, t) { Applied = results.LastOrDefault() });
            // The step says the restore point starts; the caller's own hook still runs (the window reads System Protection there).
            var r = await ApplyAsync(t, facts, progress is null ? options : options with
            {
                RestorePointStarting = () =>
                {
                    progress.Report(new BatchStep(done, list.Count, t, RestorePoint: true));
                    options.RestorePointStarting?.Invoke();
                },
            });
            results.Add(new BatchItemResult(t, r));
            if (r.Outcome == ApplyOutcome.NeedsRestorePointDecision) break;
        }
        return results;
    }

    public async Task<ApplyResult> ApplyAsync(TweakDefinition t, Facts facts, ApplyOptions options)
    {
        // A change made in the middle of a search would falsify its answers, and one it turned off must not come back early.
        if (SearchRuns) return new ApplyResult(ApplyOutcome.Blocked, [], Blocks: [new Block(SearchBlock)]);
        // From here on it is the tweak with its number: the policy check too compares with what is really to be written.
        if (t.Value is not null) t = options.Values.TryGetValue(t.Id, out var wanted) && t.Value.Accepts(wanted) ? t.WithValue(wanted) : WithNumber(t, null);
        var blocks = Preflight(t, facts, options);
        if (blocks.Count > 0) return new ApplyResult(ApplyOutcome.Blocked, [], Blocks: blocks);

        var actions = Expand(t);
        var (stop, changes, pendingUndo) = CheckBeforeApply(t, actions);
        if (stop is not null) return stop;

        // Safety net: one restore point per session before the first change (secondary to the JSON backup).
        if (t.Id != RestorePointFrequencyTweak && !await PrepareRestorePointAsync(facts, options)) return new ApplyResult(ApplyOutcome.NeedsRestorePointDecision, changes);
        // Only now: the restore point can take a minute, and the Default profile should not stay loaded meanwhile.
        using var hold = HoldHives(t);

        var opened = OpenBackup(t, changes, out var backup);
        if (opened is not null) return opened;
        // Applied before: a run that fails leaves it whose it was.
        var owner = backup.Entries.Count > 0 ? BackupOwner.Of(backup) : null;
        NoteSetup(backup, t, options);

        // Exports before boot-critical or power-plan changes.
        List<string> runExports;
        try
        {
            runExports = ExportBefore(actions, backup);
        }
        catch (Exception ex)
        {
            return Fail(t, changes, $"Export before change failed: {ex.Message}");
        }

        // Every way out before the change is in place (and the rollback that leaves nothing changed) ends here: the
        // exports made for this run are not needed, and each failed attempt would otherwise leave a .bcd or .pow file.
        void DropRunExports()
        {
            DeleteExports(runExports);
            backup.Exports.RemoveAll(runExports.Contains);
        }
        ApplyResult Abort(ChangeFailure failure)
        {
            DropRunExports();
            return Fail(t, changes, failure.ToString(), [failure]);
        }

        var before = new Dictionary<string, StoredValue>();
        var added = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var replaced = new List<BackupEntry>();
            if (RecordOriginals(t, actions, backup, pendingUndo, before, added, replaced) is { } error) return Abort(error);
            // Runtime tweaks keep one id while their content can change (a service's start type, a game list): the latest
            // definition is what detection compares against; each entry restores itself through its own action.
            if (_catalog.Get(t.Id) is null) backup.Definition = JsonSerializer.Serialize(t, TweakCatalog.JsonOptions);
            store.Save(backup); // persisted before the first write, so a crash mid-way still has the originals
            foreach (var old in replaced) StoredAction(old)?.Forget(ctx);
        }
        catch (Exception ex)
        {
            // Describe or the first save failed: nothing was written.
            return Abort(ChangeFailure.Of(ex));
        }

        // Apply in order; on failure roll back what this run changed (per-tweak transaction).
        var done = new List<TweakAction>();
        foreach (var a in actions.Where(a => before.ContainsKey(a.TargetKey)))
        {
            try
            {
                a.Apply(ctx);
                done.Add(a);
            }
            catch (Exception ex)
            {
                return RollBack(t, changes, backup, owner, done, a, ex, before, added, DropRunExports, options);
            }
        }

        NoteRun(backup, options);
        backup.Value = t.WrittenValue;
        var saved = RecordApplied(t, backup, done, pendingUndo);

        // The data lets the Changes page show the line in the UI language; the message stays English for the log file.
        foreach (var line in changes.Where(l => !l.Kept))
            Log.Info("change", $"{t.Id}: {line.Target}", new { tweak = t.Id, kind = "apply", target = line.Target, label = line.Label, before = line.Before, after = line.After });

        // Verify: re-read every action. "afterRestart" tweaks are confirmed on the next scan after a reboot.
        var ineffective = t.Verify != "afterRestart" && done.Any(a => !a.TakesEffectAfterRestart && SafeState(a) != ActionState.Applied);
        return new ApplyResult(ineffective ? ApplyOutcome.AppliedIneffective : ApplyOutcome.Applied, changes, BackupNotUpdated: !saved) { Value = t.WrittenValue };
    }

    /// <summary>Notes the run in the backup; a change applied again after a reset stays in the run that made it.</summary>
    private static void NoteRun(TweakBackup backup, ApplyOptions options)
    {
        if (options.RunId is { } run && (backup.RunId is null || !options.Reapplies)) backup.RunId = run;
    }

    /// <summary>
    /// Notes the setup that turns the change on, before the first write. A change the user made stays the user's when a setup
    /// contains it too, with their number noted when the setup writes another, and one of a setup becomes the user's when they
    /// apply it by hand (another number): the next switch then leaves it alone. Their number is the one that is there, when it
    /// was changed in Windows since Tunero wrote one.
    /// </summary>
    private void NoteSetup(TweakBackup backup, TweakDefinition t, ApplyOptions options)
    {
        if (options.Reapplies) return;
        if (options.Owners.TryGetValue(t.Id, out var owner)) owner.NoteIn(backup);
        else if (options.Setup is null) (backup.Setup, backup.OwnValue) = (null, null);
        else if (backup.Entries.Count == 0 || backup.Setup is not null) backup.Setup = options.Setup;
        else if (t.Value is not null)
        {
            var own = NumberNow(t) is { } now && t.Value.Accepts(now) && now != backup.Value ? now : backup.OwnValue ?? backup.Value ?? t.RecommendedValue;
            backup.OwnValue = own == t.WrittenValue ? null : own;
        }
    }

    /// <summary>
    /// The state check before an apply: the change lines, the undo still waiting for a restart, and a result when there is
    /// nothing to write (already in place, or nothing readable on this PC).
    /// </summary>
    private (ApplyResult? Stop, IReadOnlyList<ChangeLine> Changes, PendingUndo? PendingUndo) CheckBeforeApply(TweakDefinition t, IReadOnlyList<TweakAction> actions)
    {
        using var hold = HoldHives(t, out var holdError);
        // Without the hive every value reads as unsupported, which is not "already in place".
        if (holdError is not null) return (Fail(t, [], holdError), [], null);
        var changes = Preview(t);
        // After an undo that waits for a restart the running value still matches, but the setting is already reverted.
        var pendingUndo = ActivePendingUndo(t, actions);
        if (pendingUndo is null)
        {
            var states = actions.Select(SafeState).ToList();
            // Nothing to change only when something reads as applied: a tweak whose targets are all missing or unreadable
            // here (no network adapter, a tool that failed) is not "already in place".
            if (!states.Contains(ActionState.NotApplied))
                return (states.Contains(ActionState.Applied) ? new ApplyResult(ApplyOutcome.NothingToDo, changes)
                    : new ApplyResult(ApplyOutcome.Blocked, changes, Blocks: [new Block("block.unsupported")]), changes, null);
        }
        return (null, changes, pendingUndo);
    }

    /// <summary>The tweak's backup, or a new one; a result when it cannot be used (damaged, unreadable, another account's).</summary>
    private ApplyResult? OpenBackup(TweakDefinition t, IReadOnlyList<ChangeLine> changes, out TweakBackup backup)
    {
        backup = null!;
        TweakBackup? existing;
        try
        {
            existing = store.Get(t.Id);
        }
        catch (BackupUnreadableException ex)
        {
            return new ApplyResult(ApplyOutcome.Failed, changes, ex.Message) { Failures = [new(ex.Message)] };
        }
        // Get found the file damaged only now (after the preflight) and moved it aside: it still holds the originals.
        if (existing is null && store.IsDamaged(t.Id))
            return new ApplyResult(ApplyOutcome.Blocked, changes, Blocks: [new Block("block.backupDamaged", store.DamagedFile(t.Id))]);
        // Another account's backup holds the originals: a new one would record that account's changed values instead.
        if (existing is null && store.HeldByAnotherAccount(t.Id))
            return new ApplyResult(ApplyOutcome.Blocked, changes, Blocks: [new Block("block.otherAccount")]);
        backup = existing ?? new TweakBackup
        {
            TweakId = t.Id,
            WindowsBuild = windowsBuild,
            AppVersion = appVersion,
            CatalogVersion = TweakCatalog.Version,
        };
        return null;
    }

    /// <summary>
    /// Exports the BCD store before a boot-critical change and the active power plan before a power change, adds them
    /// to the backup and returns the files. When one fails, the files made so far are removed and the error is thrown.
    /// </summary>
    private List<string> ExportBefore(IReadOnlyList<TweakAction> actions, TweakBackup backup)
    {
        var made = new List<string>();
        try
        {
            if (actions.Any(a => a.IsBootCritical))
            {
                var file = Path.Combine(ctx.ExportFolder, $"bcd-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bcd");
                ctx.Bcd.Export(file);
                made.Add(file);
            }
            if (actions.Any(a => a is PowerSettingAction or PowerSchemeAction))
            {
                var scheme = ctx.Power.ActiveScheme();
                var file = Path.Combine(ctx.ExportFolder, $"power-{scheme}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.pow");
                ctx.Power.Export(scheme, file);
                made.Add(file);
            }
        }
        catch
        {
            DeleteExports(made);
            throw;
        }
        backup.Exports.AddRange(made);
        return made;
    }

    /// <summary>
    /// Reads every target before the change and records its original in the backup (first-original rule: an entry is
    /// written once and never overwritten by a later apply). Fills <paramref name="before"/> with the values read and
    /// <paramref name="added"/> with the entries this run made and <paramref name="replaced"/> with those whose original a
    /// newer one replaces. Returns an error when nothing may be written.
    /// </summary>
    private ChangeFailure? RecordOriginals(TweakDefinition t, IReadOnlyList<TweakAction> actions, TweakBackup backup, PendingUndo? pendingUndo,
        Dictionary<string, StoredValue> before, HashSet<string> added, List<BackupEntry> replaced)
    {
        foreach (var a in actions)
        {
            StoredValue? current;
            try
            {
                current = a.Read(ctx);
            }
            catch (Exception ex)
            {
                // A read that fails is not a target that is absent: skipping it would leave part of the confirmed change
                // unwritten and still report it as applied. Nothing is written yet.
                return new ChangeFailure($"could not be read ({ex.Message}); nothing was changed.", a.TargetKey, a.TargetKey);
            }
            if (current is null) continue; // the target does not exist on this PC
            // Undone and not restarted yet: the setting is the restored original, not the running value.
            if (a.TakesEffectAfterRestart && pendingUndo?.Entries.FirstOrDefault(e => e.TargetKey == a.TargetKey) is { } restored) current = restored.Original;
            before[a.TargetKey] = current;
            if (backup.Entry(a.TargetKey) is not { } entry)
            {
                var label = a.TargetLabel(ctx);
                backup.Entries.Add(entry = new BackupEntry { TargetKey = a.TargetKey, Description = Docs.Labels.Current.Render("en", label), Label = label, Original = current });
                added.Add(a.TargetKey);
            }
            // A startup entry its program put back is deleted again: undo restores this content (the program's
            // current command), not the first one, which may point to a file the program has removed since. The action of
            // this deletion restores it: a moved file is kept under a name of its own each time.
            else if (Startup.StartupTweaks.IsDelete(t) && current.Existed)
            {
                replaced.Add(entry);
                entry = Renew(backup, entry, current, null, JsonSerializer.Serialize(a, TweakCatalog.JsonOptions));
            }
            // A later catalog version writes more under the same target than the action that wrote the change first (the
            // battery side of a power setting): undo goes through this action, with the first original for what was
            // changed before and the value read now for the rest.
            else if (StoredAction(entry) is { } stored && a.WidenOriginal(stored, entry.Original, current) is { } widened)
            {
                entry = Renew(backup, entry, widened, entry.Applied, JsonSerializer.Serialize(a, TweakCatalog.JsonOptions));
            }
            // The action that wrote the change first restores it (Revert): a later catalog version can write less under
            // the same target (one side of a power setting), and its action would leave the rest changed for good.
            entry.Action ??= JsonSerializer.Serialize(a, TweakCatalog.JsonOptions);
        }
        // Nothing could be read (a tool timed out after the state check): no originals, so nothing may be written.
        return before.Count == 0 ? new ChangeFailure("The current values could not be read; nothing was changed.") : null;

        static BackupEntry Renew(TweakBackup backup, BackupEntry entry, StoredValue original, StoredValue? applied, string? action)
        {
            var renewed = new BackupEntry { TargetKey = entry.TargetKey, Description = entry.Description, Label = entry.Label, Original = original, Applied = applied, Action = action };
            backup.Entries[backup.Entries.IndexOf(entry)] = renewed;
            return renewed;
        }
    }

    /// <summary>
    /// After <paramref name="failed"/> threw: rolls back what this run changed, the failed action too (it may have
    /// written part of its change, one adapter keyword or the mains side of a power setting), and keeps the backup only
    /// for targets that stay changed.
    /// </summary>
    private ApplyResult RollBack(TweakDefinition t, IReadOnlyList<ChangeLine> changes, TweakBackup backup, BackupOwner? owner, List<TweakAction> done, TweakAction failed,
        Exception ex, Dictionary<string, StoredValue> before, HashSet<string> added, Action dropRunExports, ApplyOptions options)
    {
        Log.Error("engine", $"{t.Id}: {failed.TargetKey} failed, rolling back {done.Count} action(s) and the failed one", ex);
        owner?.NoteIn(backup);
        // A target counts as stuck only when it no longer reads as before, so a write that Windows refused outright is
        // not reported as half-changed.
        var stuck = new List<TweakAction>();
        foreach (var undo in Enumerable.Reverse(done).Prepend(failed))
        {
            var restored = true;
            try
            {
                undo.Restore(ctx, before[undo.TargetKey]);
            }
            catch (Exception rex)
            {
                restored = false;
                Log.Error("engine", $"rollback of {undo.TargetKey} failed", rex);
            }
            var now = SafeRead(undo);
            // A change that takes effect after a restart still reads as before: only the restore itself tells.
            if (undo.TakesEffectAfterRestart ? !restored : now is not null ? !now.SameAs(before[undo.TargetKey]) : !restored) stuck.Add(undo);
        }
        ctx.Registry.Flush();
        if (stuck.Count > 0)
        {
            // Part of the change is still on the system: keep the backup so Undo can restore it later. Entries this
            // run added for targets that were rolled back cleanly are dropped; they would later read as "reset
            // by Windows" and raise a drift notice.
            backup.Entries.RemoveAll(e => added.Contains(e.TargetKey) && !stuck.Any(s => s.TargetKey == e.TargetKey));
            foreach (var s in stuck)
                if (backup.Entry(s.TargetKey) is { } e) e.Applied = SafeApplied(s);
            backup.LastApplied = DateTimeOffset.Now;
            backup.AppliedOnVersion = WindowsVersion;
            backup.KeptOnVersion = null;
            backup.GoneOnVersion = null;
            backup.LeftAt = null;
            NoteRun(backup, options);
            var kept = SaveAfterChange(() => store.Save(backup), t.Id);
            return Fail(t, changes, $"{ex.Message} (rollback failed for {string.Join(", ", stuck.Select(s => s.TargetKey))}; " +
                (kept ? "the backup is kept, use Undo)" : "the backup could not be updated; it still holds the original values, use Undo)"),
                [ChangeFailure.Of(ex, failed.TargetKey), .. stuck.Select(s => new ChangeFailure("could not be put back", s.TargetKey))]) with { LeftChanged = true };
        }
        // Everything was rolled back: the entries this run added go (with an earlier backup still applied they would
        // read as "reset by Windows"), and the backup goes to history when nothing of this tweak remains applied.
        backup.Entries.RemoveAll(e => added.Contains(e.TargetKey));
        // Nothing of this run is left, so neither are its exports.
        dropRunExports();
        if (backup.Entries.All(e => before.TryGetValue(e.TargetKey, out var b) && b.SameAs(e.Original)))
            SaveAfterChange(() => store.Archive(t.Id), t.Id);
        else
            SaveAfterChange(() => store.Save(backup), t.Id);
        return Fail(t, changes, ex.Message, [ChangeFailure.Of(ex, failed.TargetKey)]);
    }

    /// <summary>
    /// Records what the run wrote and when, after every action succeeded. False when the backup could not be saved: the
    /// change is in place and Undo still has the originals, but the result says so.
    /// </summary>
    private bool RecordApplied(TweakDefinition t, TweakBackup backup, List<TweakAction> done, PendingUndo? pendingUndo)
    {
        ctx.Registry.Flush();
        // A change that takes effect after a restart still reads the old value: record what was written instead, or undo
        // would later take the new running value for a change by Windows and skip it.
        foreach (var a in done)
            if (backup.Entry(a.TargetKey) is { } e) e.Applied = a.MergeApplied(e.Applied, SafeApplied(a));
        backup.LastApplied = DateTimeOffset.Now;
        backup.AppliedOnVersion = WindowsVersion;
        backup.KeptOnVersion = null;
        backup.GoneOnVersion = null;
        backup.LeftAt = null;
        // Undone since Windows started and now put back: Windows started with these values and runs with them all along.
        var inEffect = pendingUndo is { InEffect: true } && done.All(a => pendingUndo.Entries.Any(e => e.TargetKey == a.TargetKey));
        if (!inEffect && (t.Restart || t.Verify == "afterRestart" || done.Any(a => a.TakesEffectAfterRestart))) backup.PendingRestartSince = DateTimeOffset.Now;
        // The originals were saved before the first write; this save adds what was written and when.
        var saved = SaveAfterChange(() => store.Save(backup), t.Id);
        // The change is in place: an undo record that cannot be removed now (a scanner holding the file) must not turn it
        // into a failure. Until the next restart drops it (ActivePendingUndo) the change may read as off after restart,
        // so the result says that the bookkeeping is behind, as for the backup.
        if (pendingUndo is not null && !SaveAfterChange(() => store.ClearPendingUndo(t.Id), t.Id)) saved = false;
        return saved;
    }

    /// <param name="failures">The error per target; without it the error is about no single one.</param>
    private ApplyResult Fail(TweakDefinition t, IReadOnlyList<ChangeLine> changes, string error, IReadOnlyList<ChangeFailure>? failures = null)
    {
        Log.Error("engine", $"{t.Id}: apply failed: {error}");
        return new ApplyResult(ApplyOutcome.Failed, changes, error) { Failures = failures ?? [new(error)] };
    }

    /// <summary>
    /// The restore point before the session's first change, when it is still due. False when none came of it and
    /// <paramref name="options"/> do not say to go on without one: then nothing may be changed. A switch of setups asks for it
    /// before it undoes anything.
    /// </summary>
    internal async Task<bool> PrepareRestorePointAsync(Facts facts, ApplyOptions options)
    {
        if (_restorePointDone || options.WithoutRestorePoint) return true;
        options.RestorePointStarting?.Invoke();
        if (!await EnsureRestorePointAsync(facts, options) && !options.ContinueWithoutRestorePoint) return false;
        _restorePointDone = true;
        return true;
    }

    private async Task<bool> EnsureRestorePointAsync(Facts facts, ApplyOptions caller)
    {
        if (restorePoints.IsEnabled() != true) return false;
        // Lift the 24 h limit through a normal, backed-up tweak, so undo puts the original value back.
        var freq = _catalog.Get(RestorePointFrequencyTweak);
        var lifted = freq is not null && PeekBackup(freq.Id) is null && !store.IsDamaged(freq.Id) &&
                     (await ApplyAsync(freq, facts, new ApplyOptions { ExpertMode = true, ContinueWithoutRestorePoint = true, RunId = caller.RunId })).Outcome
                     is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective;
        var created = await restorePoints.CreateAsync($"Tunero {DateTime.Now:yyyy-MM-dd HH:mm}");
        // No restore point came of it (the user may now cancel the change): the limit goes back as it was.
        if (!created && lifted) Revert(freq!);
        return created;
    }

    // ---------------- undo ----------------

    public RevertResult Revert(TweakDefinition t)
    {
        using var hold = HoldHives(t);
        TweakBackup? backup;
        try
        {
            backup = store.Get(t.Id);
        }
        catch (BackupUnreadableException ex)
        {
            return new RevertResult(false, [], [new(ex.Message)]);
        }
        if (backup is null)
            return store.IsDamaged(t.Id)
                ? new RevertResult(false, [], [new($"The backup file {store.DamagedFile(t.Id)} is damaged; the original values cannot be read from it.")])
                : new RevertResult(true, [], []);
        var skipped = new List<string>();
        var errors = new List<ChangeFailure>();
        var kept = new List<BackupEntry>();
        var restartBound = new List<BackupEntry>();
        // How many values went back (or were back already), and how many hold something else since.
        var (back, foreign, partly) = (0, 0, 0);
        var pending = IsRestartPending(backup);
        // Applied and undone without a restart in between: the change never took effect, so nothing waits.
        var waitsForBoot = t.Restart && !(pending && BootTime() < backup.Created);
        var current = new Dictionary<string, TweakAction>();
        foreach (var a in Expand(t)) current.TryAdd(a.TargetKey, a);
        // Every entry of the backup is restored, also targets the tweak no longer expands to (through the stored action).
        foreach (var entry in Enumerable.Reverse(backup.Entries))
        {
            // The action that wrote the change first: a later catalog version can change an action under the same target
            // (for example write only one side of a power setting), and undo must restore what was written then.
            var a = StoredAction(entry) ?? current.GetValueOrDefault(entry.TargetKey);
            if (a is null)
            {
                kept.Add(entry);
                errors.Add(new("cannot be restored automatically (not part of this change any more)", entry.TargetKey, entry.Description));
                continue;
            }
            try
            {
                // Feature-update-aware: if the value is no longer what we applied, Windows (or the user) changed it: leave it.
                // Not for a change that takes effect after a restart while the restart is pending (the running value is
                // still the old one), nor for backups of version 0.4.0 and older, which stored that old value as applied.
                var waitsForRestart = a.TakesEffectAfterRestart && (pending || entry.Applied?.SameAs(entry.Original) == true);
                var outcome = a.RestoreIfUnchanged(ctx, entry.Original, waitsForRestart || IsStillThisNumber(t, current.GetValueOrDefault(entry.TargetKey)) ? null : entry.Applied);
                if (outcome == RestoreOutcome.ChangedSince)
                {
                    skipped.Add(entry.Description);
                    if (SafeRead(a) is { } now && !a.HoldsSame(now, entry.Original)) foreign++;
                    else back++;
                    continue;
                }
                back++;
                // Parts changed since (one side of a power setting, one adapter keyword) keep the value set since.
                if (outcome == RestoreOutcome.PartlyRestored)
                {
                    skipped.Add(entry.Description);
                    partly++;
                }
                // Also a value that is back at once but that Windows reads only at the start (HAGS): until then the change
                // is still in effect.
                if (a.TakesEffectAfterRestart || waitsForBoot) restartBound.Add(entry);
                Log.Info("change", $"{t.Id}: undo {entry.Description}", new { tweak = t.Id, kind = "undo", target = entry.Description, label = entry.Label, restored = a.InWords(ctx, entry.Original) });
            }
            catch (Exception ex)
            {
                kept.Add(entry);
                errors.Add(ChangeFailure.Of(ex, entry.TargetKey, entry.Description));
                Log.Error("engine", $"undo {t.Id} {a.TargetKey} failed", ex);
            }
        }
        // Before the backup goes: after a power loss a change that is in place again must still have its originals.
        ctx.Registry.Flush();
        if (kept.Count == 0)
        {
            DeleteExports(backup.Exports);
            if (!SaveAfterChange(() => store.Archive(t.Id), t.Id)) errors.Add(new("The values were restored, but the backup file could not be moved to the history."));
        }
        else
        {
            // Only what could not be restored stays: a retry does not report restored targets as "reset by Windows".
            backup.Entries.RemoveAll(e => !kept.Contains(e));
            if (!SaveAfterChange(() => store.Save(backup), t.Id)) errors.Add(new("The backup file could not be updated."));
        }
        // Restored values that take effect after a restart: shown as "off after restart" until then.
        if (restartBound.Count > 0) SaveAfterChange(() => store.SavePendingUndo(new PendingUndo { TweakId = t.Id, Entries = restartBound, UntilBoot = waitsForBoot, InEffect = waitsForBoot && !pending }), t.Id);
        return new RevertResult(errors.Count == 0, skipped, errors)
        {
            Restart = restartBound.Count > 0, SignOut = t.SignOut && skipped.Count < backup.Entries.Count, Kept = errors.Count == 0 && back == 0 && foreign > 0,
            Stays = foreign + partly,
        };
    }

    /// <summary>
    /// Another number inside the range is still this change, whoever set it: an undo brings the first original back. Not a
    /// policy on a managed PC: there a number this app did not write is the organization's, and stays like any other value
    /// changed since (<see cref="HoldsForeignPolicy"/>).
    /// </summary>
    /// <param name="action">The action of <paramref name="t"/> for the value; null when it has none any more.</param>
    private bool IsStillThisNumber(TweakDefinition t, TweakAction? action) =>
        action is not null && t.Value?.TargetOf(action) is not null && SafeState(action) == ActionState.Applied
        && !(action is RegistryAction r && IsPolicyPath(r.Path) && MayBeManaged());

    /// <summary>When it cannot be read, the PC counts as managed: a policy too many can still be removed by hand.</summary>
    private bool MayBeManaged()
    {
        try
        {
            return ctx.IsManaged();
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"could not read whether this PC is managed: {ex.Message}");
            return true;
        }
    }

    /// <summary>
    /// The BCD and power plan exports made before the change: kept while the change is in place (a manual way back),
    /// removed with its complete undo, so the exports folder does not grow with every apply.
    /// </summary>
    private void DeleteExports(IEnumerable<string> exports)
    {
        foreach (var file in exports)
        {
            try
            {
                var folder = Path.GetFullPath(ctx.ExportFolder).TrimEnd('\\');
                // Only in the exports folder. A backup from before the rename to Tunero names the old data folder, whose
                // files moved here with it: the same file name in the exports folder is that export.
                var path = Path.GetFullPath(file);
                if (!string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase)) continue;
                    path = Path.Combine(folder, Path.GetFileName(path));
                }
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Log.Warn("engine", $"export {file} not removed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// A backup write after the system was changed: one retry (antivirus briefly holding the file), then logged. It never
    /// throws, so the caller still reports what was changed. False when it did not succeed.
    /// </summary>
    private static bool SaveAfterChange(Action save, string tweakId)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                save();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 0)
                {
                    Thread.Sleep(250);
                    continue;
                }
                Log.Error("backup", $"{tweakId}: the backup could not be saved after the change", ex);
                return false;
            }
        }
    }

    internal static TweakAction? StoredAction(BackupEntry entry)
    {
        if (entry.Action is not { } json) return null;
        try
        {
            var a = JsonSerializer.Deserialize<TweakAction>(json, TweakCatalog.JsonOptions);
            return a?.TargetKey == entry.TargetKey ? a : null;
        }
        // Not only JSON errors: TargetKey can throw too (a power setting alias a later version no longer knows), and one
        // such entry must not stop the undo of the others (or Undo all).
        catch (Exception ex)
        {
            Log.Warn("engine", $"stored action of {entry.TargetKey} unreadable: {ex.Message}");
            return null;
        }
    }

    private StoredValue? SafeApplied(TweakAction a)
    {
        try
        {
            return a.AppliedValue(ctx);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private StoredValue? SafeRead(TweakAction a)
    {
        try
        {
            return a.Read(ctx);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Several changes are undone: a service that did not start again because one it needs was still turned off gets a second
    /// try after the last one (<see cref="ActionContext.NotStarted"/>).
    /// </summary>
    internal void StartWhatWaited()
    {
        foreach (var name in ctx.NotStarted.Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            if (ctx.Services.IsRunning(name) == false && ctx.Services.TryStart(name)) Log.Info("services", $"{name} runs again now that what it needs is back");
        ctx.NotStarted.Clear();
    }

    /// <summary>
    /// Undoes every backed-up change: catalog tweaks and runtime tweaks (from their stored definition). Also the settings
    /// of "permanent" tweaks: what they deleted (Recall snapshots) does not come back, but their values do, as with their
    /// own Undo. A backup nothing describes any more is reported as failed with the reason, so "Undo all" never claims more
    /// than it did.
    /// </summary>
    /// <param name="instead">Undoes a change in its own way and returns the result; null where the usual undo is to run.</param>
    public IReadOnlyList<(TweakDefinition Tweak, RevertResult Result)> RevertAll(IProgress<BatchStep>? progress = null, Func<TweakDefinition, RevertResult?>? instead = null)
    {
        var results = new List<(TweakDefinition, RevertResult)>();
        ctx.NotStarted.Clear();
        var read = store.ReadAll();
        var total = read.Own.Count + read.Unreadable.Count;
        foreach (var b in read.Own)
        {
            var t = Resolve(b);
            progress?.Report(new BatchStep(results.Count, total, t ?? Placeholder(b.TweakId)) { Undone = results.Count == 0 ? null : results[^1] });
            if (t is null)
                results.Add((Placeholder(b.TweakId), new RevertResult(false, [], [new("This change is not described by this version of the app; undo it on its explanation page or by hand.")])));
            else
                results.Add((t, instead?.Invoke(t) ?? Revert(t)));
        }
        StartWhatWaited();
        // A backup file that cannot be read (damaged, locked, from a newer version) still stands for a change: it is
        // reported as not undone instead of being passed over.
        foreach (var u in read.Unreadable)
            results.Add((Placeholder(Path.GetFileName(u.File)), new RevertResult(false, [], [new($"The backup file {u.File} is {u.Reason}; the change it records was not undone.")])));
        return results;
    }

    /// <summary>A hidden definition without actions for a change this version does not describe.</summary>
    private static TweakDefinition Placeholder(string id) => new()
    {
        Id = id, Category = "Retired", Docs = "retired", Subject = id, Hidden = true,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] }, Actions = [],
    };

    /// <summary>
    /// Every change this app made (catalog and runtime tweaks) whose values are no longer in place. Run after each scan;
    /// a newer Windows version than at the apply is reported as an update's doing, an older one as Windows set back.
    /// </summary>
    /// <param name="known">States the scan just read with the same facts (by tweak id): those tweaks are not read again.</param>
    /// <param name="keptAfterUpdate">
    /// Collects the changes still in place on another Windows version than the one they were last known on, or in place again
    /// after a scan had missed them: recorded with <see cref="ChangeSession.NoteDrift"/>, a later reset on this version is not
    /// blamed on the update. The changes that are gone are recorded with it too (<see cref="TweakBackup.GoneOnVersion"/>).
    /// </param>
    public IReadOnlyList<DriftItem> CheckDrift(Facts facts, IReadOnlyDictionary<string, TweakState>? known = null, ICollection<string>? keptAfterUpdate = null)
    {
        var list = new List<DriftItem>();
        foreach (var backup in store.All())
        {
            // From the backup just read: by id, a runtime tweak's backup would be read from its file once more.
            if (Resolve(backup) is not { } t) continue;
            // A deleted startup entry that is back was put back by its program, not reset by Windows (StartupTweaks.IsDelete).
            if (Startup.StartupTweaks.IsDelete(t) || WritesDefaultProfile(t)) continue;
            // Set back to the Windows default: Windows may change such a value itself later (it switches BITS between manual
            // and automatic), and when another tool sets it again the scan names it again (LeftoverCheck).
            if (Findings.Checks.LeftoverFixes.IsId(t.Id)) continue;
            var state = known is not null && known.TryGetValue(t.Id, out var read) ? read : DetectState(t, facts);
            if (state != TweakState.RevertedByWindows)
            {
                if (keptAfterUpdate is not null && IsNewsThatKept(backup) && (state is TweakState.Applied or TweakState.PendingRestart || IsInPlace(t, backup, state)))
                    keptAfterUpdate.Add(t.Id);
                continue;
            }
            list.Add(new DriftItem(t, backup, KnownInPlaceOn(backup), backup.GoneOnVersion ?? WindowsVersion) { Blocked = LastingBlock(t, facts) });
        }
        return list;
    }

    /// <summary>
    /// A change that is in place although its tweak reads as partly on (an adapter added since), as off (this version asks for
    /// another value) or as without effect on this Windows version: every target it wrote is applied or holds what was written.
    /// </summary>
    private bool IsInPlace(TweakDefinition t, TweakBackup backup, TweakState state)
    {
        if (state is not (TweakState.Partial or TweakState.NotApplied or TweakState.AppliedIneffective)) return false;
        using var hold = HoldHives(t);
        var written = Expand(t).Select(a => (Action: a, Entry: backup.Entry(a.TargetKey), State: SafeState(a)))
            .Where(x => x is { Entry.Applied: not null, State: not ActionState.Unsupported }).ToList();
        return written.Count > 0 && written.All(x => x.State == ActionState.Applied || StillHoldsWhatWasWritten(x.Action, x.Entry!));
    }

    /// <summary>
    /// The Windows version a change was last known to be in place on: where a scan last found it after an update, else its
    /// last apply. Older backups only know the build number of their first apply (compared by build only).
    /// </summary>
    private static string? KnownInPlaceOn(TweakBackup backup) =>
        backup.KeptOnVersion ?? backup.AppliedOnVersion
        ?? (backup.WindowsBuild > 0 ? backup.WindowsBuild.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);

    /// <summary>A change found in place has something to record: another Windows version, or a scan had found it gone.</summary>
    private bool IsNewsThatKept(TweakBackup backup) => backup.GoneOnVersion is not null || backup.LeftAt is not null || DriftItem.IsOtherVersion(KnownInPlaceOn(backup), WindowsVersion);

    /// <summary>
    /// Records what a scan found of these changes on this Windows version: still in place (<see cref="TweakBackup.KeptOnVersion"/>),
    /// so a later reset on this version reads as the user's or a program's doing, not an update's; or gone for the first time
    /// (<see cref="TweakBackup.GoneOnVersion"/>), so a later version does not change what took it away. A change in place again
    /// is no longer one the user left (<see cref="TweakBackup.LeftAt"/>). Only under the change
    /// lock (<see cref="ChangeSession.NoteDrift"/>): each backup is read again and saved, so no change made meanwhile is lost.
    /// </summary>
    internal void NoteDrift(IEnumerable<string> kept, IEnumerable<string> gone)
    {
        foreach (var (id, inPlace) in kept.Select(id => (id, true)).Concat(gone.Select(id => (id, false))))
        {
            try
            {
                if (store.Get(id) is not { } backup || !(inPlace ? IsNewsThatKept(backup) : backup.GoneOnVersion is null)) continue;
                if (inPlace) (backup.KeptOnVersion, backup.GoneOnVersion, backup.LeftAt) = (WindowsVersion, null, null);
                else backup.GoneOnVersion = WindowsVersion;
                store.Save(backup);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Only a hint for the drift notice: the next scan tries again.
                Log.Warn("drift", $"could not record whether {id} is still in place: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Records that the user leaves these changes as they are after somebody turned them back, or no longer does
    /// (<see cref="TweakBackup.LeftAt"/>); returns the ones it recorded. Only bookkeeping: no value on the PC changes and the
    /// originals stay for Undo. A change a search for a cause has turned off is not turned back by anybody: it is passed
    /// over. Only under the change lock (<see cref="ChangeSession.SetLeftAsync"/>).
    /// </summary>
    internal IReadOnlyList<string> SetLeft(IEnumerable<string> ids, bool left)
    {
        var paused = PausedIds();
        var done = new List<string>();
        foreach (var id in ids)
        {
            if (paused.Contains(id))
            {
                Log.Warn("drift", $"{id} is off for the search for a cause, nobody turned it back: no decision about it was recorded");
                continue;
            }
            try
            {
                if (store.Get(id) is not { } backup) continue;
                if (left) backup.GoneOnVersion ??= WindowsVersion;
                backup.LeftAt = left ? DateTimeOffset.Now : null;
                store.Save(backup);
                done.Add(id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("drift", $"could not record that {id} is {(left ? "left as it is" : "no longer left as it is")}: {ex.Message}");
            }
        }
        if (done.Count > 0) Log.Info("drift", left ? "left as they are" : "no longer left as they are", new { changes = string.Join(", ", done) });
        return done;
    }

    /// <summary>The definition of a tweak id: the catalog entry, or the one stored with the backup of a runtime tweak.</summary>
    public TweakDefinition? Resolve(string id)
    {
        if (_catalog.Get(id) is { } t) return t;
        return PeekBackup(id) is { } backup ? Resolve(backup) : null;
    }

    /// <summary>Like <see cref="Resolve(string)"/>, from a backup already read (no second read of its file).</summary>
    public TweakDefinition? Resolve(TweakBackup backup)
    {
        var id = backup.TweakId;
        if (_catalog.Get(id) is { } t) return t;
        if (backup.Definition is { } json)
        {
            try
            {
                return JsonSerializer.Deserialize<TweakDefinition>(json, TweakCatalog.JsonOptions);
            }
            catch (JsonException ex)
            {
                Log.Warn("engine", $"stored definition of {id} unreadable: {ex.Message}");
            }
        }
        return Retired(backup);
    }

    /// <summary>
    /// A catalog tweak that a later version removed: it is no longer offered, but a change made with it must still be
    /// undoable. Undo restores every entry through the action stored with it, so the definition needs no actions.
    /// </summary>
    private static TweakDefinition? Retired(TweakBackup backup) =>
        backup.Entries.Any(e => e.Action is not null) ? Placeholder(backup.TweakId) : null;

    // ---------------- helpers ----------------

    /// <summary>
    /// Keeps the Default profile loaded for a whole call on a tweak that writes it: one load instead of one per value
    /// (each action holds it too). A hive that cannot be loaded is left to the actions, which report it per target.
    /// </summary>
    private IDisposable? HoldHives(TweakDefinition t) => HoldHives(t, out _);

    /// <param name="error">Why the Default profile could not be loaded; null when it is loaded or not needed.</param>
    private IDisposable? HoldHives(TweakDefinition t, out string? error)
    {
        error = null;
        if (!WritesDefaultProfile(t)) return null;
        try
        {
            return ctx.Registry.Hold(Hive.DefaultUser);
        }
        catch (Exception ex)
        {
            Log.Warn("engine", $"{t.Id}: Default profile not loaded: {ex.Message}");
            error = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// A change of the Default profile (Copy to new accounts). Its hive is loaded only for the change, so scans neither
    /// check it for drift nor read its state: the file must be free when Windows creates an account.
    /// </summary>
    public static bool WritesDefaultProfile(TweakDefinition t) => t.Actions.OfType<RegistryAction>().Any(a => a.Hive == Hive.DefaultUser);

    /// <summary>The tweak's actions for this PC: templates expand to their targets (<see cref="TweakAction.Expand"/>).</summary>
    public IReadOnlyList<TweakAction> Expand(TweakDefinition t) => Expand(t, null);

    private IReadOnlyList<TweakAction> Expand(TweakDefinition t, BackupView? view)
    {
        var x = new ExpansionContext(ctx);
        return WithNumber(t, view).Actions.SelectMany(a => a.Expand(x)).ToList();
    }

    // ---------------- the number of a tweak ----------------

    /// <summary>
    /// The tweak with the number that counts for it on this PC (<see cref="NextNumber"/>), so everything that compares or
    /// writes its actions takes a number the user chose for what it is: the change itself, in place. A tweak without a number,
    /// and one whose number was chosen already, stay as they are.
    /// </summary>
    private TweakDefinition WithNumber(TweakDefinition t, BackupView? view)
    {
        if (t.Value is null || t.HasChosenValue) return t;
        var now = NumberNow(t);
        var backup = now is { } n && t.Value.Accepts(n) ? null : BackupOf(t.Id, view);
        return NextNumber(t, now, backup) is { } next && next != t.WrittenValue ? t.WithValue(next) : t;
    }

    private static long? NextNumber(TweakDefinition t, long? now, TweakBackup? backup) => t.Value is not { } value ? null
        : now is { } n && value.Accepts(n) ? n
        : backup?.Value is { } chosen && value.Accepts(chosen) ? chosen
        : t.WrittenValue;

    /// <summary>The number the PC has now where <paramref name="t"/> keeps its own; null when there is none or it cannot be read.</summary>
    private long? NumberNow(TweakDefinition t) =>
        t.Value is { } value && t.Actions.Find(value.Targets[0].Is) is { } action && SafeRead(action) is { Existed: true, Data: { } data } ? ValueTarget.Parse(data) : null;

    /// <summary>The numbers in place now, by tweak id: only of tweaks that have one, and only a number inside their range.</summary>
    public IReadOnlyDictionary<string, long> ValuesOf(IEnumerable<TweakDefinition> tweaks) =>
        tweaks.DistinctBy(t => t.Id).Select(t => (t.Id, t.Value, Now: NumberNow(t))).Where(x => x.Now is { } now && x.Value!.Accepts(now))
            .ToDictionary(x => x.Id, x => x.Now!.Value, StringComparer.Ordinal);

    /// <summary>The block reasons of a number that is not taken.</summary>
    public const string ValueBlock = "block.valueOutOfRange", NoValueBlock = "block.noValue";

    /// <summary>Why <paramref name="value"/> is not taken for <paramref name="t"/>: it has no number to choose, or this one is outside the range.</summary>
    public static Block ValueRefused(TweakDefinition t, long value) => t.Value is { } range
        ? new Block(ValueBlock, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{value} ({range.Min}-{range.Max})"))
        : new Block(NoValueBlock);

    /// <summary>When Windows started; tests set it.</summary>
    internal Func<DateTimeOffset> BootTime { get; set; } = () => DateTimeOffset.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);

    private bool IsRestartPending(TweakBackup backup) => backup.PendingRestartSince is { } since && BootTime() < since;

    /// <summary>
    /// The pending undo of this tweak while it still waits: no boot since the undo, and a restored value is not in
    /// effect yet (it still reads as applied). Otherwise the record is done and removed.
    /// </summary>
    private PendingUndo? ActivePendingUndo(TweakDefinition t, IReadOnlyList<TweakAction> actions)
    {
        if (store.GetPendingUndo(t.Id) is not { } p) return null;
        // A value that cannot be read now (a WMI error) is no proof that the restart happened: the record stays.
        if (BootTime() < p.Since && (p.UntilBoot || actions.Where(a => a.TakesEffectAfterRestart && p.Entries.Any(e => e.TargetKey == a.TargetKey))
                .Any(a => SafeState(a) is ActionState.Applied or ActionState.Unsupported)))
            return p;
        try
        {
            store.ClearPendingUndo(t.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("engine", $"pending undo of {t.Id} not removed: {ex.Message}");
        }
        return null;
    }
}
