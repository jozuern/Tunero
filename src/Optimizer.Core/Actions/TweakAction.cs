using System.Text.Json.Serialization;

namespace Optimizer.Core.Actions;

public enum ActionState { Applied, NotApplied, Unsupported }

/// <summary>A stored value: whether it existed, its kind and a serialized form. Used for originals and applied values.</summary>
public sealed record StoredValue(bool Existed, string? Kind = null, string? Data = null)
{
    public static readonly StoredValue Missing = new(false);

    /// <summary>A file or a task that is gone: nothing Windows has a default for, so it reads "removed", not "not set".</summary>
    public static StoredValue Removed(string kind) => new(false, kind);

    /// <summary>
    /// The value for people: a whole registry key by its size, a deleted startup file (its bytes stay in the backup) by its
    /// size and a deleted task (its XML) by the program it ran, never the raw content (megabytes of Base64 in a dialog).
    /// </summary>
    public string Display => !Existed ? Kind switch
    {
        NvidiaDrsAction.StoredKind => "(driver default)",
        Startup.StartupFileMoveAction.FileKind or "taskXml" => "(removed)",
        _ => "(not set)",
    } : Kind switch
    {
        "regkey" => RegistryKeyAction.Summary(Data),
        "file" => FormattableString.Invariant($"@file:{Base64Bytes(Data)}"),
        Startup.StartupFileMoveAction.FileKind => FormattableString.Invariant($"@file:{Platform.KeptFile.Parse(Data)?.Size ?? 0}"),
        "taskXml" => Startup.ScheduledTaskXml.Command(Data ?? "") ?? "@task",
        HibernationAction.FileKind => HibernationAction.Display(Data ?? ""),
        _ when IsBytes(Kind) && Data is { Length: > 0 } && Data.Length % 2 == 0 && Data.All(char.IsAsciiHexDigit) => string.Join(' ', Data.Chunk(2).Select(b => new string(b))),
        // A value that exists without data (the right-click menu switches write one) is not "no current value", which is "".
        _ => Data is { Length: > 0 } ? Data : "(empty)",
    };

    /// <summary>Kinds whose data is a registry value's bytes in hex: shown byte by byte, as the Registry Editor does, so no run of digits passes for a number.</summary>
    private static bool IsBytes(string? kind) => kind is "binary" or "none" || kind?.StartsWith("raw:", StringComparison.Ordinal) == true;

    private static long Base64Bytes(string? data) =>
        data is null ? 0 : data.Length / 4L * 3 - (data.EndsWith("==", StringComparison.Ordinal) ? 2 : data.EndsWith('=') ? 1 : 0);

    /// <summary>Same presence and data, and the same registry type when both are registry values (a REG_SZ "1" is not a DWORD 1).</summary>
    public bool SameAs(StoredValue other) =>
        Existed == other.Existed && (!Existed || (SameData(other) &&
                                                  (!IsRegistryKind(Kind) || !IsRegistryKind(other.Kind) || string.Equals(Kind, other.Kind, StringComparison.Ordinal))));

    // A task registered again, or a file moved back, reports the same permissions in other words: its definition decides,
    // and for the file its size, times and attributes.
    private bool SameData(StoredValue other) => string.Equals(Data, other.Data, StringComparison.Ordinal)
        || (Kind == "taskXml" && other.Kind == "taskXml" && Startup.ScheduledTaskXml.SameTask(Data, other.Data))
        || (Kind == Startup.StartupFileMoveAction.FileKind && other.Kind == Kind && Platform.KeptFile.Parse(Data)?.SameFile(Platform.KeptFile.Parse(other.Data)) == true);

    /// <summary>
    /// The words of two values side by side: with their registry types where only those tell them apart, else a text "1" that
    /// becomes a number 1 reads as no change at all.
    /// </summary>
    internal static (string First, string Second) Apart(StoredValue first, string firstWords, StoredValue second, string secondWords) =>
        firstWords == secondWords && first.Existed && second.Existed && RegistryType(first.Kind) is { } one && RegistryType(second.Kind) is { } two && one != two
            ? ($"{firstWords} ({one})", $"{secondWords} ({two})") : (firstWords, secondWords);

    /// <summary>The type as the Registry Editor names it; null for what is no registry value.</summary>
    private static string? RegistryType(string? kind) => kind switch
    {
        "dword" => "REG_DWORD",
        "qword" => "REG_QWORD",
        "string" => "REG_SZ",
        "expandString" => "REG_EXPAND_SZ",
        "multiString" => "REG_MULTI_SZ",
        "binary" => "REG_BINARY",
        "none" => "REG_NONE",
        _ => null,
    };

    // Other actions use the kind for their own purposes (a label, or the raw bytes of a startup entry).
    private static bool IsRegistryKind(string? kind) => kind is "dword" or "qword" or "string" or "expandString" or "multiString" || IsBytes(kind);
}

/// <summary>What an undo did with one target.</summary>
public enum RestoreOutcome
{
    /// <summary>The original is back.</summary>
    Restored,

    /// <summary>Nothing restored: the value is no longer the one this app wrote (Windows or the user changed it).</summary>
    ChangedSince,

    /// <summary>The parts still as applied were restored; parts changed since (one side of a power setting) were left.</summary>
    PartlyRestored,
}

/// <summary>
/// A change target as a label key ("target.service", see Catalog/Data/labels.json) and the parts that stay as they are
/// in every language (names, paths, ids), so each language renders it from its own template. Without a key the target
/// reads the same in every language (a registry path, a file) and its one part is the text.
/// </summary>
public sealed record TargetText
{
    public string? Key { get; init; }
    public IReadOnlyList<string> Args { get; init; } = [];

    public static TargetText Of(string key, params string[] args) => new() { Key = key, Args = args };

    public static TargetText Verbatim(string text) => new() { Args = [text] };

    // Records compare lists by reference: two texts of the same target are equal.
    public bool Equals(TargetText? other) => other is not null && Key == other.Key && Args.SequenceEqual(other.Args);

    public override int GetHashCode() => HashCode.Combine(Key, string.Join('\n', Args));
}

/// <summary>
/// A change that Windows refuses or that Tunero does not make, with a reason people can read: the window says it in its
/// language, logs and records in English. Names in it stand in quotation marks (a report leaves those out).
/// </summary>
public sealed class ChangeRefusedException(TargetText reason, Exception? inner = null) : Exception(Docs.Labels.Current.Render("en", reason), inner)
{
    public TargetText Reason { get; } = reason;
}

/// <summary>
/// One exact change for the confirmation dialog and the generated "What changes" section. <see cref="Target"/> is the
/// English text (logs); <see cref="Label"/>, when set, renders it in the UI language.
/// </summary>
public sealed record ChangeLine(string Target, string Before, string After, TargetText? Label = null)
{
    /// <summary>Not a change: a setting of the user the action takes along (<see cref="TweakAction.Kept"/>). Before and after are the same.</summary>
    public bool Kept { get; init; }

    /// <summary>What was there before this app changed it, from the backup; null when it did not change it.</summary>
    public string? Original { get; init; }

    /// <summary>At an undo: what is there now, set by somebody else since. It stays, and <see cref="After"/> does not come back.</summary>
    public string? Since { get; init; }

    /// <summary>At an undo: the original value is already back.</summary>
    public bool AlreadyBack { get; init; }

    /// <summary>The value there is the one the change writes, by its data and its type; null where only the words are known.</summary>
    public bool? Same { get; init; }

    /// <summary>
    /// The line writes the value that is already there. Lines without a readable current value (a command, an unknown value)
    /// always count as a change.
    /// </summary>
    public bool Unchanged => Same ?? (Before.Length > 0 && Before != "?" && string.Equals(Before, After, StringComparison.Ordinal));

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Target;
}

/// <summary>When the scan starts a slow read of an action, so that the tweak detection finds it done.</summary>
public enum EarlyRead
{
    None,

    /// <summary>Starts a tool (PowerShell, DISM, bcdedit) and shares the result through <see cref="ReadCache"/>: read beside the hardware probes.</summary>
    WithScan,

    /// <summary>
    /// Reads the NVIDIA driver settings: right after the hardware probes, in the session their own NVIDIA read opened
    /// (<see cref="SystemNvidiaSettings.ReadShared"/>, which never opens the settings twice at once).
    /// </summary>
    AfterScan,
}

/// <summary>
/// One step of a tweak. Every action can read its current state, describe the change, apply it and restore a
/// stored original. Actions never decide policy (that is the engine's and the guard rules' job).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RegistryAction), "registry")]
[JsonDerivedType(typeof(RegistryKeyAction), "registryKey")]
[JsonDerivedType(typeof(OwnTaskAction), "ownTask")]
[JsonDerivedType(typeof(RegistryBitsAction), "registryBits")]
[JsonDerivedType(typeof(RegistryTokenAction), "registryToken")]
[JsonDerivedType(typeof(RegistryBinaryBitsAction), "registryBinaryBits")]
[JsonDerivedType(typeof(ServiceAction), "service")]
[JsonDerivedType(typeof(PowerSettingAction), "powerSetting")]
[JsonDerivedType(typeof(PowerSchemeAction), "powerScheme")]
[JsonDerivedType(typeof(BcdAction), "bcd")]
[JsonDerivedType(typeof(ScheduledTaskAction), "scheduledTask")]
[JsonDerivedType(typeof(HibernationAction), "hibernation")]
[JsonDerivedType(typeof(MemoryCompressionAction), "memoryCompression")]
[JsonDerivedType(typeof(DisplayModeAction), "displayMode")]
[JsonDerivedType(typeof(NvidiaDrsAction), "nvidiaDrs")]
[JsonDerivedType(typeof(PowerModeAction), "powerMode")]
[JsonDerivedType(typeof(NicPropertyAction), "nicProperty")]
[JsonDerivedType(typeof(DnsAction), "dns")]
[JsonDerivedType(typeof(Dns6Action), "dns6")]
[JsonDerivedType(typeof(AccessibilityShortcutAction), "accessibilityShortcut")]
[JsonDerivedType(typeof(SystemParameterAction), "systemParameter")]
[JsonDerivedType(typeof(DohAutoUpgradeAction), "dohAutoUpgrade")]
[JsonDerivedType(typeof(ReservedStorageAction), "reservedStorage")]
[JsonDerivedType(typeof(Startup.StartupApprovedAction), "startupApproved")]
[JsonDerivedType(typeof(Startup.StartupFileDeleteAction), "startupFileDelete")]
[JsonDerivedType(typeof(Startup.StartupFileMoveAction), "startupFileMove")]
[JsonDerivedType(typeof(Startup.ScheduledTaskDeleteAction), "scheduledTaskDelete")]
[JsonDerivedType(typeof(Tools.OptionalFeatureAction), "optionalFeature")]
[JsonDerivedType(typeof(Tools.OptionalCapabilityAction), "optionalCapability")]
public abstract class TweakAction
{
    /// <summary>Stable key of the changed target, used for the first-original backup rule.</summary>
    public abstract string TargetKey { get; }

    /// <summary>
    /// What this action writes, for the conflict check by shared target: a change of another tweak that wrote an
    /// overlapping target blocks this one (and the other way round). By default the whole <see cref="TargetKey"/>;
    /// actions that write only part of a value (bits, tokens, one side of a power setting) name that part, so tweaks that
    /// share a value but not a part do not conflict. A method, so it is not written into backups.
    /// </summary>
    public virtual IEnumerable<SharedTarget> SharedTargets() => [new(TargetKey)];

    /// <summary>The value this action writes (for drift detection and feature-update-aware undo).</summary>
    public abstract StoredValue Desired(ActionContext c);

    /// <summary>Current value of the target, or null when the target does not exist on this PC (-> Unsupported).</summary>
    public abstract StoredValue? Read(ActionContext c);

    public abstract void Apply(ActionContext c);

    /// <summary>Writes a stored original back (deleting the target when it did not exist).</summary>
    public abstract void Restore(ActionContext c, StoredValue original);

    /// <summary>
    /// The actions this one stands for on this PC. A template gives one per target ("{nic}" one per active network
    /// interface, a power setting the active plan, adapter properties every adapter of the medium); a plain action is itself.
    /// </summary>
    public virtual IEnumerable<TweakAction> Expand(ExpansionContext x) => [this];

    /// <summary>The changed target as a label key and its parts, e.g. "target.service" and "Spooler".</summary>
    public abstract TargetText TargetLabel(ActionContext c);

    /// <summary>The target in English, e.g. "HKLM\SYSTEM\...\HwSchMode" or "Service Spooler (start type)": logs, backups, errors.</summary>
    public string Describe(ActionContext c) => Docs.Labels.Current.Render("en", TargetLabel(c));

    /// <summary>Boot configuration and similar changes that the app's own undo cannot fix if the PC does not start.</summary>
    public virtual bool IsBootCritical => false;

    /// <summary>
    /// The change takes effect only after a restart and <see cref="Read"/> returns the running value, so the old value
    /// until then (memory compression). The engine stores the desired value as applied and undoes it also before the restart.
    /// </summary>
    public virtual bool TakesEffectAfterRestart => false;

    /// <summary>
    /// Applying or undoing it can take several minutes, longer while Windows installs updates: DISM installing or removing
    /// a Windows feature, or any DISM call while Windows' own servicing (TiWorker) runs, which DISM waits for. The tweak
    /// gets a tag, its confirmation says so and the progress banner too (<see cref="Tweaks.TweakDefinition.TakesMinutes"/>).
    /// </summary>
    public virtual bool TakesMinutes => false;

    /// <summary>Whether the scan reads this action's state ahead of the tweak detection (<see cref="Tweaks.TweakEngine.PrefetchReads"/>).</summary>
    public virtual EarlyRead EarlyRead => EarlyRead.None;

    /// <summary>
    /// What the backup records as applied after <see cref="Apply"/> ran on this instance: the value read back, or the
    /// desired value for a change that waits for a restart. Actions that need to remember how they applied (a power plan
    /// that was created rather than found) add that to the value.
    /// </summary>
    public virtual StoredValue? AppliedValue(ActionContext c) => TakesEffectAfterRestart ? Desired(c) : Read(c);

    /// <summary>
    /// The applied value to record when the backup already has one from an earlier apply (apply again after Windows or the
    /// user changed the value). By default the new one; an action keeps what only the earlier apply could know.
    /// </summary>
    public virtual StoredValue? MergeApplied(StoredValue? earlier, StoredValue? now) => now;

    /// <summary>
    /// When the backup's entry for this target was written by <paramref name="stored"/>, an earlier version of this action
    /// that changes less of the target (a later catalog version adds the battery side of a power setting): the original
    /// to keep, with the first original for what <paramref name="stored"/> changed and <paramref name="current"/> for the
    /// rest. Undo then goes through this action and restores everything it writes. Null (the default) when
    /// <paramref name="stored"/> already restores everything this action writes.
    /// </summary>
    public virtual StoredValue? WidenOriginal(TweakAction stored, StoredValue original, StoredValue current) => null;

    /// <summary>The same action writing another number, for a tweak whose number the user chooses (<see cref="Tweaks.TweakValue"/>).</summary>
    internal virtual TweakAction WithNumber(long value) => throw new NotSupportedException($"{TargetKey} takes no number");

    public virtual ActionState State(ActionContext c)
    {
        var current = Read(c);
        if (current is null) return ActionState.Unsupported;
        return current.SameAs(Desired(c)) ? ActionState.Applied : ActionState.NotApplied;
    }

    /// <summary>
    /// Undo check: is the value we applied still in place? (If not, Windows or the user changed it and undo leaves it.)
    /// Actions whose target is shared or scheme-specific override this.
    /// </summary>
    public virtual bool IsStillApplied(ActionContext c, StoredValue applied) => Read(c) is not { } current || HoldsSame(current, applied);

    /// <summary>Two stored values are the same in what this action writes. One that writes only a part of a value overrides this.</summary>
    internal virtual bool HoldsSame(StoredValue a, StoredValue b) => a.SameAs(b);

    /// <summary>
    /// Undo of one target: restores the original unless the value is no longer what this app wrote. Null
    /// <paramref name="applied"/> restores unconditionally. Actions made of several parts (mains and battery, several
    /// adapter keywords) override this to compare and restore each part on its own.
    /// </summary>
    public virtual RestoreOutcome RestoreIfUnchanged(ActionContext c, StoredValue original, StoredValue? applied)
    {
        if (applied is not null && !IsStillApplied(c, applied)) return RestoreOutcome.ChangedSince;
        Restore(c, original);
        return RestoreOutcome.Restored;
    }

    /// <summary>
    /// A newer original took the place of the one this action recorded (a deleted entry came back and is deleted again), so
    /// nothing restores it any more: what the action keeps beside the backup goes.
    /// </summary>
    public virtual void Forget(ActionContext c)
    {
    }

    /// <summary>
    /// Nothing to read means that the thing itself is not there (a service, a scheduled task), not that Windows keeps it to
    /// itself: the list of values says so, and that there is nothing to change.
    /// </summary>
    protected virtual bool UnreadIsMissing => false;

    /// <param name="original">What was there before this app changed it, when it did.</param>
    public ChangeLine Change(ActionContext c, StoredValue? original = null)
    {
        var current = Read(c);
        var desired = Desired(c);
        var label = TargetLabel(c);
        var (now, then) = current is null ? UnreadIsMissing ? ("(not here)", "(nothing to do)") : ("(unavailable)", Show(c, desired)) : StoredValue.Apart(current, Show(c, current), desired, Show(c, desired));
        return new ChangeLine(Docs.Labels.Current.Render("en", label), now, then, label)
        {
            Same = current is null ? null : HoldsSame(current, desired),
            Original = original is null ? null : Show(c, original),
        };
    }

    /// <summary>
    /// Settings of the user this action takes along instead of replacing them, for the confirmation (a new power plan keeps
    /// the sleep times of the plan before it).
    /// </summary>
    public virtual IEnumerable<ChangeLine> Kept(ActionContext c) => [];

    /// <summary>A value as the preview shows it. Actions that store an id (a power plan GUID) show its name instead.</summary>
    protected virtual string Show(ActionContext c, StoredValue value) => value.Display;

    /// <summary>A value of a backup in the words of the preview; as the file has it when it cannot be read any more.</summary>
    internal string InWords(ActionContext c, StoredValue value)
    {
        try
        {
            return Show(c, value);
        }
        catch (Exception ex)
        {
            Logging.Log.Warn("engine", $"{TargetKey}: stored value not worded: {ex.Message}");
            return value.Display;
        }
    }
}
