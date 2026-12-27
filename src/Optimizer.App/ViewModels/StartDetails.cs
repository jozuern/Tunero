using System.Text;
using Optimizer.App.Services;

namespace Optimizer.App.ViewModels;

/// <summary>One thing known about an entry, for its details.</summary>
/// <param name="Head">Its name; null for a sentence that stands by itself.</param>
/// <param name="IsCode">A path, a command or a name inside Windows: written as it is, in the font for code.</param>
public sealed record StartFact(string? Head, string Text, bool IsCode = false);

/// <summary>
/// The details of a line of the tables: what it does, everything known about it in words, and what can be done with it
/// (<see cref="InspectorItem.Editor"/>: the switch or the start types, its file, its registry key).
/// </summary>
public sealed class StartDetails : InspectorItem
{
    private readonly string _text, _language;

    internal StartDetails(StartTable table, StartLine line)
    {
        Table = table;
        Line = line;
        _language = Loc.Instance.Language;
        _text = Document(line.Row);
        Title = line.Name;
        (Status, StatusText) = StateOf(line);
        Badges = line.Entry?.Advice is { } advice ? [new Badge(advice.Text, false, advice.Tip)] : [];
        Note = line.LockReason;
        MarkdownFactory = () => _text;
    }

    public StartTable Table { get; }
    public StartLine Line { get; }

    internal static string KeyOf(StartTable table, string line) => $"start:{table.Tab}:{line}";

    public override string Key => KeyOf(Table, Line.Key);

    // The text is part of it: a new read of the list says other things about the same entry.
    protected override string DocumentKey => Key + "\n" + _text;

    public override object Editor => this;

    /// <summary>What the row's menu has, as buttons.</summary>
    public IReadOnlyList<StartAction> Actions => Line.Actions;

    /// <summary>False when the line says something else now than when this was opened.</summary>
    internal bool IsCurrent(StartLine line) => line == Line && _language == Loc.Instance.Language && Title == line.Name && Note == line.LockReason
        && (Status, StatusText) == StateOf(line) && _text == Document(line.Row);

    private static (string Status, string Text) StateOf(StartLine line) => line switch
    {
        { AttentionText: { } why } => ("Problem", why),
        { Entry: { Entry.Enabled: not null } entry } => (entry.IsOn ? "Ok" : "Neutral", Loc.Instance[entry.IsOn ? "Startup_Enabled" : "Startup_Disabled"]),
        { State: { } state } => (line.Row.IsRunning == true ? "Ok" : "Neutral", state),
        _ => ("Info", line.Place ?? line.Start ?? ""),
    };

    private static string Document(IStartRow row)
    {
        var text = new StringBuilder();
        foreach (var about in row.Explanation) text.Append(Escape(about)).Append("\n\n");
        text.Append("## ").Append(Loc.Instance["Start_FactsTitle"]).Append("\n\n");
        foreach (var fact in row.Facts)
        {
            if (fact.Head is { } head) text.Append("**").Append(Escape(head)).Append("**  \n");
            text.Append(fact.IsCode ? Code(fact.Text) : Escape(fact.Text)).Append("\n\n");
        }
        return text.ToString();
    }

    /// <summary>A name of somebody else's program is text, whatever characters it has.</summary>
    internal static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var c in text.ReplaceLineEndings(" "))
        {
            // Markdown takes a backslash before any of these as "the character itself".
            if (char.IsAscii(c) && char.IsPunctuation(c) || c is '<' or '>' or '`' or '|' or '~' or '^' or '=' or '+' or '$') escaped.Append('\\');
            escaped.Append(c);
        }
        return escaped.ToString();
    }

    /// <summary>In a code span nothing is escaped: its marks are longer than any run of the same character in the text.</summary>
    internal static string Code(string text)
    {
        var plain = text.ReplaceLineEndings(" ").Trim();
        var marks = "`";
        while (plain.Contains(marks, StringComparison.Ordinal)) marks += "`";
        return plain.Length == 0 ? "" : $"{marks} {plain} {marks}";
    }
}
