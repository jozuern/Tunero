using Optimizer.App.Services;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The words of a repair by the title key of its card ("Quick_AudioRestart", "Repair_Title"): what it is for in everyday words
/// in the simple view, the part of Windows and the command it runs in the full one, and in both what happens to open programs.
/// </summary>
internal static class RepairText
{
    public static string Title(string key, bool full) => (full ? null : Text(key + "Plain")) ?? Loc.Instance[key];

    /// <summary>When it helps; in the full view with what it runs.</summary>
    public static string Hint(string key, bool full) => (full ? null : Text(key + "PlainHint")) ?? Text(key + "Hint") ?? Loc.Instance["Repair_Hint"];

    /// <summary>What its button does; empty for the system files, which have a button for each step.</summary>
    public static string Action(string key, bool full) => (full ? null : Text(key + "PlainAction")) ?? Text(key + "Action") ?? "";

    /// <summary>How long it takes and what it does to open programs.</summary>
    public static string? Effect(string key) => Text(key + "Effect");

    /// <summary>The text of a key, null where the resources have none: some repairs have one name for both views.</summary>
    private static string? Text(string key) => Loc.Instance[key] is var text && text != key ? text : null;
}
