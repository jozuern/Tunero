using System.Text.Json;
using System.Text.Json.Serialization;

namespace Optimizer.Core.History;

/// <summary>
/// Version of the lines in history.jsonl. The record kinds, their property names, the finding keys (<c>F17.lowDiskSpace#C:\</c>)
/// and the names of the facts are a stored format: add, never rename or remove, and tests read a saved file of every kind
/// (tests/Optimizer.Core.Tests/Fixtures/history). A line of a newer format is kept in the file and left out when reading.
/// </summary>
public static class HistoryFormat
{
    public const int Current = 1;
}

/// <summary>What started a run of changes.</summary>
[JsonConverter(typeof(NamedOrUnknown<HistorySource>))]
public enum HistorySource
{
    /// <summary>Written by a newer version under a name this one does not know.</summary>
    Unknown,
    Window,
    CommandLine,

    /// <summary>The opt-in task that applies reset changes again (<see cref="Tweaks.ReapplyTask"/>).</summary>
    SignInTask,

    /// <summary>The first sign-in on a PC installed from Tunero's install media.</summary>
    FirstSignIn,

    /// <summary>Taken over from the backups when the history began (<see cref="HistorySeed"/>): who started it is not known.</summary>
    Backups,
}

/// <summary>How an action ended. What changed nothing (blocked, already in place) is not recorded.</summary>
[JsonConverter(typeof(NamedOrUnknown<HistoryResult>))]
public enum HistoryResult
{
    Unknown,
    Done,

    /// <summary>Applied, but Windows did not take the value over. In an undo: another value was set since, and it stays.</summary>
    NoEffect,
    Failed,

    /// <summary>Failed, and part of it is still in place (its backup is kept for Undo).</summary>
    FailedPartly,
}

/// <summary>One line of the history. Time, versions and account are filled in by <see cref="HistoryRecorder"/>.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ScanRecord), "scan")]
[JsonDerivedType(typeof(ChangeRecord), "change")]
[JsonDerivedType(typeof(UndoRecord), "undo")]
[JsonDerivedType(typeof(ReapplyRecord), "reapply")]
[JsonDerivedType(typeof(CleanupRecord), "cleanup")]
[JsonDerivedType(typeof(AppRemovedRecord), "appRemoved")]
[JsonDerivedType(typeof(ProgramUninstalledRecord), "programUninstalled")]
[JsonDerivedType(typeof(QuickFixRecord), "quickFix")]
[JsonDerivedType(typeof(DriverRecord), "driver")]
[JsonDerivedType(typeof(UpdatedRecord), "updated")]
public abstract record HistoryRecord
{
    public int Format { get; init; } = HistoryFormat.Current;
    public DateTimeOffset Time { get; init; }

    /// <summary>Tunero's version ("2.0.0").</summary>
    public string App { get; init; } = "";

    /// <summary>The Windows version ("26300.9550").</summary>
    public string Windows { get; init; } = "";

    /// <summary>
    /// The Windows account it happened for, as a short hash (<see cref="HistoryRecorder.AccountOf"/>): the data folder is
    /// shared by every account, and sign-in programs and user settings differ between them. Null when no account is known.
    /// </summary>
    public string? Account { get; init; }
}

/// <summary>Something that was done: everything one run did shares the run id.</summary>
public abstract record ActionRecord : HistoryRecord
{
    public string Run { get; init; } = "";
    public HistorySource Source { get; init; }
    public HistoryResult Result { get; init; } = HistoryResult.Done;

    /// <summary>Why it failed, as Windows or the tool said it.</summary>
    public string? Error { get; init; }

    /// <summary>
    /// The same per target, for a report that names no program: in <see cref="Error"/> the target and the reason are one text.
    /// Null when nothing failed, and in records of versions that wrote only that.
    /// </summary>
    public IReadOnlyList<FailedTarget>? Failures { get; init; }
}

/// <param name="Reason">As Windows or the tool said it.</param>
/// <param name="Key">The target (<see cref="Actions.TweakAction.TargetKey"/>); null when it was about no single one.</param>
public sealed record FailedTarget(string Reason, string? Key = null);

/// <summary>An action on one tweak, a catalog one or one built for this PC (a service, a startup entry).</summary>
public abstract record TweakRecord : ActionRecord
{
    public required string Tweak { get; init; }

    /// <summary>The explanation page that holds the title (the tweak's id when it has a page of its own).</summary>
    public string? Page { get; init; }

    /// <summary>What a shared page is about here: the service, the startup entry, the game.</summary>
    public string? Subject { get; init; }

    /// <summary>
    /// The number an applied change wrote (<see cref="Tweaks.TweakDefinition.Value"/>). Null for a change without one, for an
    /// undo, and in records of versions that had none to choose.
    /// </summary>
    public long? Value { get; init; }
}

/// <summary>A change was applied.</summary>
public sealed record ChangeRecord : TweakRecord;

/// <summary>A change was undone.</summary>
public sealed record UndoRecord : TweakRecord;

/// <summary>A change that was no longer in place was applied again: by the sign-in task, or with Apply again in the window.</summary>
public sealed record ReapplyRecord : TweakRecord;

/// <summary>Files were cleaned.</summary>
public sealed record CleanupRecord : ActionRecord
{
    /// <summary>Freed bytes; null where the tool does not say it (the component store).</summary>
    public long? Bytes { get; init; }

    /// <summary>What was cleaned: the ids of the cleanup categories (their labels are the titles), or one of <see cref="OtherAreas"/>.</summary>
    public IReadOnlyList<string> Areas { get; init; } = [];
}

/// <summary>Names for the cleanups that are no category of the list, as <see cref="CleanupRecord.Areas"/> stores them.</summary>
public static class OtherAreas
{
    public const string ComponentStore = "componentStore", DeliveryOptimization = "deliveryOptimization";

    /// <summary>The label of an area: a category's id is the key itself ("cleanup.recycleBin").</summary>
    public static string LabelKey(string area) => area.StartsWith("cleanup.", StringComparison.Ordinal) ? area : $"cleanup.{area}";
}

/// <summary>A preinstalled app was removed; <see cref="Name"/> is its package name.</summary>
public sealed record AppRemovedRecord : ActionRecord
{
    public required string Name { get; init; }
}

/// <summary>An installed program left the list of installed programs after its uninstaller ran.</summary>
public sealed record ProgramUninstalledRecord : ActionRecord
{
    public required string Name { get; init; }
}

/// <summary>A device got a driver from Windows Update, or the driver before it back.</summary>
public sealed record DriverRecord : ActionRecord
{
    public required string Device { get; init; }

    /// <summary>The driver before the last update was put back.</summary>
    public bool Back { get; init; }
}

/// <summary>A repair of the Tools page ran.</summary>
public sealed record QuickFixRecord : ActionRecord
{
    /// <summary><see cref="Tools.QuickFix.Id"/>, or the name of a repair with code of its own (<see cref="OtherFixes"/>).</summary>
    public required string Fix { get; init; }
}

/// <summary>Names for the repairs that are no <see cref="Tools.QuickFix"/>, as <see cref="QuickFixRecord.Fix"/> stores them.</summary>
public static class OtherFixes
{
    public const string Explorer = "Explorer", IconCache = "IconCache", UpdateRepair = "UpdateRepair", Sfc = "Sfc", DismRestore = "DismRestore";
}

/// <summary>The first record of another Tunero version than the one before it.</summary>
public sealed record UpdatedRecord : HistoryRecord
{
    public required string From { get; init; }
    public required string To { get; init; }
}

/// <summary>
/// An enum by its name. A name this version does not know reads as the enum's Unknown member instead of making the whole
/// line unreadable, so a value added later does not lose the rest of the record in an older version.
/// </summary>
public sealed class NamedOrUnknown<T> : JsonConverter<T> where T : struct, Enum
{
    private static readonly T Unknown = Enum.Parse<T>("Unknown");

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return Enum.GetNames<T>().Contains(reader.GetString(), StringComparer.OrdinalIgnoreCase) ? Enum.Parse<T>(reader.GetString()!, ignoreCase: true) : Unknown;
        reader.Skip();
        return Unknown;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
