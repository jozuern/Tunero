using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Reports;

/// <summary>
/// Log lines for a problem report or the clipboard. Of a message only what the code itself wrote stays, with numbers and
/// the ids of Tunero's own catalog; every other text that was filled in becomes a word in angle brackets, an error message
/// loses what stands in quotation marks. The log file on the PC keeps everything.
/// </summary>
public sealed partial class SharedLog
{
    /// <summary>In place of a filled-in text, and of a whole message whose parts an older version did not note.</summary>
    public const string Text = "<text>";

    private readonly ReportCleaner _cleaner;
    private readonly HashSet<string> _known;

    /// <param name="known">Words of the program that may stay when they were filled in (page names, probe names).</param>
    public SharedLog(ReportCleaner cleaner, IEnumerable<string> known)
    {
        _cleaner = cleaner;
        _known = new HashSet<string>(known, StringComparer.Ordinal) { "apply", "undo" };
        _known.UnionWith(TweakCatalog.Current.Tweaks.Select(t => t.Id));
        _known.UnionWith(DocStore.Ids);
        _known.UnionWith(QuickFixes.All.Select(f => f.Id));
    }

    /// <summary>"14:03:11 WARN  scan: Storage timed out {ms: 20000}", with the lines of a stack trace below it.</summary>
    public string Line(LogEntry entry)
    {
        var level = entry.Level switch { LogLevel.Warning => "WARN", LogLevel.Error => "ERROR", LogLevel.Info => "INFO", _ => "DEBUG" };
        var source = Source().IsMatch(entry.Source) ? entry.Source : Text;
        return $"{entry.Time.LocalDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} {level,-5} {source}: {Message(entry)}{Data(entry.Data)}";
    }

    internal string Message(LogEntry entry)
    {
        if (entry.Inserted is not { } inserted) return Text;
        var text = new StringBuilder();
        var at = 0;
        for (var i = 0; i + 2 < inserted.Count; i += 3)
        {
            var (start, length) = (inserted[i], inserted[i + 1]);
            // A line somebody edited: nothing of it can be told apart any more.
            if (start < at || length < 0 || start + length > entry.Message.Length) return Text;
            text.Append(entry.Message, at, start - at);
            var value = entry.Message.Substring(start, length);
            text.Append(inserted[i + 2] == LogText.ErrorText ? _cleaner.CleanError(value) : IsOurs(value.Trim()) ? value : ReportCleaner.Name);
            at = start + length;
        }
        text.Append(entry.Message, at, entry.Message.Length - at);
        return OneLine(_cleaner.Clean(text.ToString()));
    }

    /// <summary>An id of the catalog, a word of the program, or a number of up to three parts (a version, never an address).</summary>
    private bool IsOurs(string value) => _known.Contains(value) || Number().IsMatch(value);

    private string Data(string? json)
    {
        if (json is null) return "";
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return "";
            var parts = new List<string>();
            var trace = "";
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!PropertyName().IsMatch(property.Name)) continue;
                if (property is { Name: "StackTrace", Value.ValueKind: JsonValueKind.String })
                    trace = string.Concat(Frames(property.Value.GetString()!).Take(12).Select(l => $"\n    {_cleaner.Clean(l)}"));
                else parts.Add($"{property.Name}: {Value(property.Name, property.Value)}");
            }
            return (parts.Count == 0 ? "" : $" {{{string.Join(", ", parts)}}}") + trace;
        }
        catch (JsonException)
        {
            return "";
        }
    }

    private string Value(string name, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        JsonValueKind.Null => "null",
        JsonValueKind.Array => $"[{value.GetArrayLength()}]",
        JsonValueKind.String => value.GetString()! switch
        {
            "" => "\"\"",
            var text when IsOurs(text) => text,
            // The type of an exception is a name of the program or of .NET.
            var text when name == "type" && TypeName().IsMatch(text) => text,
            var text when name is "Message" or "reason" or "Error" => $"\"{OneLine(_cleaner.CleanError(text))}\"",
            _ => Text,
        },
        _ => Text,
    };

    /// <summary>The methods of a stack trace without the folder of the source file: "Optimizer.Core.X.Y(String a):line 12".</summary>
    internal static IEnumerable<string> Frames(string trace) =>
        trace.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("---", StringComparison.Ordinal)).Select(l => FrameLine().Match(l) is { Success: true } m ? m.Value + SourceLine().Match(l).Value : Text);

    private static string OneLine(string text)
    {
        var line = Whitespace().Replace(text, " ").Trim();
        return line.Length > 500 ? line[..500] : line;
    }

    [GeneratedRegex(@"^[a-z]{1,30}\z")]
    private static partial Regex Source();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]{0,40}\z")]
    private static partial Regex PropertyName();

    [GeneratedRegex(@"^-?\d{1,10}(\.\d{1,10}){0,2}\z")]
    private static partial Regex Number();

    [GeneratedRegex(@"^(?:System|Optimizer|Microsoft|MS|Wpf)\.[A-Za-z0-9_.+`]{1,120}\z|^[A-Za-z]{1,60}Exception\z")]
    private static partial Regex TypeName();

    // The words around it come from .NET in the language of Windows ("at", "bei"); the method and its line are all that is needed.
    [GeneratedRegex(@"(?:Optimizer|System|Microsoft|MS|Wpf|CommunityToolkit|LibreHardwareMonitor|Markdig|DiskInfoToolkit|HidSharp|BlackSharp|RAMSPDToolkit)\.[\w.+`<>|\[\],]+\([^()\\/:]*\)")]
    private static partial Regex FrameLine();

    [GeneratedRegex(@":line \d{1,6}$")]
    private static partial Regex SourceLine();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>What the sessions before this one logged as warnings and errors.</summary>
public static class OlderLogs
{
    /// <summary>One earlier session: when it began, and its warnings and errors.</summary>
    public sealed record Session(DateTimeOffset Started, IReadOnlyList<LogEntry> Problems);

    /// <summary>Reads the newest session files of <paramref name="folder"/>, without this session's own; a file or line that cannot be read is skipped.</summary>
    public static IReadOnlyList<Session> Read(string folder, string? current, int files = 5, int perFile = 40)
    {
        var sessions = new List<Session>();
        try
        {
            if (!Directory.Exists(folder)) return [];
            foreach (var file in new DirectoryInfo(folder).GetFiles("session-*.jsonl").Where(f => !string.Equals(f.FullName, current, StringComparison.OrdinalIgnoreCase))
                         .OrderByDescending(f => f.Name, StringComparer.Ordinal).Take(files))
            {
                try
                {
                    using var reader = new StreamReader(new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                    DateTimeOffset? started = null;
                    var problems = new Queue<LogEntry>();
                    while (reader.ReadLine() is { } line)
                    {
                        if (Parse(line) is not { } entry) continue;
                        started ??= entry.Time;
                        if (entry.Level < LogLevel.Warning) continue;
                        problems.Enqueue(entry);
                        if (problems.Count > perFile) problems.Dequeue();
                    }
                    if (started is { } at && problems.Count > 0) sessions.Add(new Session(at, [.. problems]));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // In use or not readable: the report has the other sessions.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No folder to list: a report without the earlier sessions.
        }
        return sessions;
    }

    private static LogEntry? Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<LogEntry>(line) is { Message: not null, Source: not null } entry ? entry : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
