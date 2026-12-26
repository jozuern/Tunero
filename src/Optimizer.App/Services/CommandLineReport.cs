using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Platform;
using Optimizer.Core.Power;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

/// <summary>Where a run without the window writes its result (--log; null: it is only printed), and whether as JSON (--json).</summary>
public sealed record CliLog(string? Path, bool Json = false)
{
    public static implicit operator CliLog?(string? path) => path is null ? null : new CliLog(path);
}

/// <summary>
/// One entry of the JSON result. <paramref name="Part"/>, <paramref name="Result"/>, <paramref name="Reason"/> and
/// <paramref name="Needs"/> are fixed words of the format (CONTRIBUTING, "Changes file and JSON result"); <paramref name="Title"/> and
/// <paramref name="Text"/> are for people, in the app's language.
/// </summary>
/// <param name="Id">The id of the catalog, or the name the entry has in the file.</param>
internal sealed record CliItem(string Part, string Id, string Title, string Result)
{
    /// <summary>Why it is left out: the name of the <see cref="SkipReason"/>.</summary>
    public string? Reason { get; init; }

    /// <summary>What keeps a change for the app: preview, expert, boot, antiCheat, notReversible, caution.</summary>
    public IReadOnlyList<string>? Needs { get; init; }

    public string? Text { get; init; }

    /// <summary>--status: Tunero made the change and can undo it.</summary>
    public bool? ByTunero { get; init; }

    /// <summary>--status: a change of Tunero that was turned back and that the user leaves that way (true, or not written).</summary>
    public bool? Left { get; init; }

    /// <summary>--status: whether what the change sets reads as Windows ships it: same, different, unknown.</summary>
    public string? WindowsDefault { get; init; }

    /// <summary>The change was applied and works only after a restart.</summary>
    public bool? Restart { get; init; }

    /// <summary>--list and --status: safe, moderate or expert.</summary>
    public string? Risk { get; init; }

    /// <summary>--list and --status: turning the change on or off works only after a restart.</summary>
    public bool? NeedsRestart { get; init; }

    /// <summary>--list and --status: the number on this PC (<see cref="TweakStatus.CurrentValue"/>), for a change that takes one.</summary>
    public long? Value { get; init; }

    /// <summary>--list and --status: the numbers the change takes.</summary>
    public long? Min { get; init; }

    public long? Max { get; init; }
}

/// <summary>
/// The result of a run without the window: the lines for the log and, for --json, one entry per change. The JSON is a
/// contract with other people's scripts: <see cref="Format"/> goes up when a field or a word changes its meaning or goes away,
/// not when one is added.
/// </summary>
internal sealed class CliReport(string command)
{
    public const string Kind = "tunero-report";
    public const int Format = 1;

    /// <summary>For what is printed: a pipe has no fixed encoding, and with every other character escaped it needs none.</summary>
    private static readonly Lazy<JsonSerializerOptions> Ascii = new(() => new JsonSerializerOptions(Options!) { Encoder = JavaScriptEncoder.Default });

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Umlauts as they are: the file is read by people and scripts, never put into a web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Command { get; } = command;
    public List<string> Lines { get; } = [];
    public List<CliItem> Items { get; } = [];

    public string ToJson(int exitCode, string? windowsBuild, bool ascii = false) => JsonSerializer.Serialize(new
    {
        kind = Kind,
        format = Format,
        app = AppInfo.Text,
        windows = windowsBuild,
        command = Command,
        exitCode,
        restart = Items.Any(i => i.Restart == true),
        messages = Lines,
        items = Items,
    }, ascii ? Ascii.Value : Options);

    /// <summary>"notForThisPc" from <c>NotForThisPc</c>: the words of the format are the names of the enums.</summary>
    public static string Word<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>What keeps a change from being applied together with the others.</summary>
    public static IReadOnlyList<string> NeedsOf(TweakDefinition t)
    {
        var needs = new List<string>();
        if (t.Preview) needs.Add("preview");
        if (t.EffectiveRisk == Risk.Expert) needs.Add("expert");
        if (t.IsBootCritical) needs.Add("boot");
        if (t.AntiCheatSensitive) needs.Add("antiCheat");
        if (t.Reversibility != Reversibility.Reversible) needs.Add("notReversible");
        if (PowerSettings.CautionsOf(t).Count > 0) needs.Add("caution");
        return needs;
    }

    public void Applied(TweakDefinition t, ApplyResult result)
    {
        var title = ChangeRunner.TitleOf(t, Loc.Instance.Language);
        var done = result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective;
        var line = ChangeRunner.ResultLine(t, title, result);
        Lines.Add(line);
        Items.Add(new CliItem("change", t.Id, title, Word(result.Outcome)) { Text = done ? null : line, Restart = done && t.Restart ? true : null });
    }

    public void NeedsApp(TweakDefinition t)
    {
        var title = ChangeRunner.TitleOf(t, Loc.Instance.Language);
        // The other reasons are a property of the change; this one is about its value, so it is said in words.
        var caution = PowerSettings.CautionsOf(t) is [var c, ..] ? Labels.Current.Get(Loc.Instance.Language, c.TextKey) : null;
        Lines.Add(Loc.Instance.Format("Cli_NeedsApp", caution is null ? title : $"{title}. {caution}"));
        Items.Add(new CliItem("change", t.Id, title, "needsApp") { Needs = NeedsOf(t), Text = caution });
    }

    public void Skipped(SkippedEntry s)
    {
        var lang = Loc.Instance.Language;
        var (title, reason) = (ViewModels.ImportChecklist.TitleOf(s, lang), ViewModels.ImportChecklist.ReasonOf(s, lang));
        Lines.Add(Loc.Instance.Format("Cli_Skipped", title, reason));
        Items.Add(new CliItem(Word(s.Part), s.Tweak?.Id ?? s.Name, title, "skipped") { Reason = Word(s.Reason), Text = reason });
    }

    public void Status(TweakStatus s, DefaultMatch match)
    {
        var lang = Loc.Instance.Language;
        var title = ChangeRunner.TitleOf(s.Tweak, lang);
        Lines.Add(Loc.Instance.Format("Cli_StatusLine", StateText(s, lang), title, s.Tweak.Id));
        StatusItem(s, match);
    }

    public static string StateText(TweakStatus s, string lang) => Labels.Current.Get(lang, s.LeftAsIs ? "state.LeftAsIs" : $"state.{s.State}");

    public void StatusItem(TweakStatus s, DefaultMatch match) => Items.Add(new CliItem("change", s.Tweak.Id, ChangeRunner.TitleOf(s.Tweak, Loc.Instance.Language), Word(s.State))
    {
        ByTunero = s.HasBackup, Left = s.LeftAsIs ? true : null, WindowsDefault = Word(match),
        Risk = Word(s.Tweak.EffectiveRisk), NeedsRestart = s.Tweak.Restart, Value = s.CurrentValue, Min = s.Tweak.Value?.Min, Max = s.Tweak.Value?.Max,
    });
}

/// <summary>What --allow lets a run without the window do, each only because the switch names it.</summary>
internal sealed record CliAllow(bool Preview = false, bool Expert = false, bool RemoveApps = false)
{
    /// <summary>The names --allow takes.</summary>
    public static readonly IReadOnlyList<string> Names = ["preview", "expert", "remove-apps"];

    /// <summary>The value of --allow (null: nothing), or the first name in it that is none.</summary>
    public static (CliAllow Allow, string? Unknown) Parse(string? value)
    {
        var parts = (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Has(string name) => parts.Contains(name, StringComparer.OrdinalIgnoreCase);
        return (new CliAllow(Has(Names[0]), Has(Names[1]), Has(Names[2])), parts.FirstOrDefault(p => !Names.Contains(p, StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Whether the switch covers this change. Four kinds stay in the app whatever it says, because somebody has to see what they
    /// risk: changes to the boot configuration, changes that can keep a game's anti-cheat from starting, changes that
    /// delete data for good, and power plan settings with a consequence people do not expect (no password after sleep).
    /// </summary>
    public bool Covers(TweakDefinition t) =>
        !t.IsBootCritical && !t.AntiCheatSensitive && t.Reversibility == Reversibility.Reversible && PowerSettings.CautionsOf(t).Count == 0
        && (Preview || !t.Preview) && (Expert || t.EffectiveRisk != Risk.Expert);
}
