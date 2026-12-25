using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Optimizer.Core.Logging;

public enum LogLevel { Debug, Info, Warning, Error }

/// <summary>
/// Structured JSON-lines log in the data folder's logs (%ProgramData%\Tunero\logs when elevated). Logging never
/// throws: a failing log must not break a scan.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static string? _file;

    public static string Directory => Platform.DataPaths.Logs;

    public static string? CurrentFile => _file;

    /// <summary>
    /// Whether entries also go to the log file. An elevated process keeps them in memory until the data folder has been
    /// secured (<see cref="Backup.SecureFolder.PrepareRoot"/>), so no write can follow a planted link.
    /// </summary>
    public static bool FileEnabled { get; private set; } = !Platform.DataPaths.ProcessIsElevated;

    private static bool _fileDisabled;

    /// <summary>Starts writing the log file, including the entries logged so far.</summary>
    public static void EnableFile()
    {
        lock (Gate)
        {
            if (FileEnabled || _fileDisabled) return;
            FileEnabled = true;
            foreach (var entry in Session) Append(entry);
        }
    }

    /// <summary>Keeps every entry in memory only, for the rest of the process (tests must not write into the real data folder).</summary>
    public static void DisableFile()
    {
        lock (Gate)
        {
            _fileDisabled = true;
            FileEnabled = false;
        }
    }

    /// <summary>Entries kept in memory; older ones are dropped (the file keeps them).</summary>
    public const int MaxEntries = 10_000;

    private static readonly Queue<LogEntry> Session = new();

    /// <summary>The last <paramref name="max"/> entries of this session, safe to read while other threads log.</summary>
    public static IReadOnlyList<LogEntry> Snapshot(int max)
    {
        lock (Gate) return Session.TakeLast(max).ToList();
    }

    /// <summary>The last <paramref name="max"/> entries that match <paramref name="filter"/>, newest first.</summary>
    public static IReadOnlyList<LogEntry> Newest(Func<LogEntry, bool> filter, int max)
    {
        lock (Gate) return Session.Where(filter).Reverse().Take(max).ToList();
    }

    // Two forms of each: an interpolated text comes in as a LogText, which remembers what was filled in, so that a report can
    // leave names and paths out (LogEntry.Inserted); every other text comes with the code it was written as.
    public static void Debug(string source, LogText message, object? data = null) => Write(LogLevel.Debug, source, message, data);
    public static void Debug(string source, string message, object? data = null, [CallerArgumentExpression(nameof(message))] string code = "") => Write(LogLevel.Debug, source, LogText.Of(message, code), data);
    public static void Info(string source, LogText message, object? data = null) => Write(LogLevel.Info, source, message, data);
    public static void Info(string source, string message, object? data = null, [CallerArgumentExpression(nameof(message))] string code = "") => Write(LogLevel.Info, source, LogText.Of(message, code), data);
    public static void Warn(string source, LogText message, object? data = null) => Write(LogLevel.Warning, source, message, data);
    public static void Warn(string source, string message, object? data = null, [CallerArgumentExpression(nameof(message))] string code = "") => Write(LogLevel.Warning, source, LogText.Of(message, code), data);
    public static void Error(string source, LogText message, Exception? ex = null) => Write(LogLevel.Error, source, message, DataOf(ex));
    public static void Error(string source, string message, Exception? ex = null, [CallerArgumentExpression(nameof(message))] string code = "") => Write(LogLevel.Error, source, LogText.Of(message, code), DataOf(ex));

    private static object? DataOf(Exception? ex) => ex is null ? null : new { type = ex.GetType().FullName, ex.Message, ex.StackTrace };

    private static void Write(LogLevel level, string source, LogText message, object? data)
    {
        string? json;
        try
        {
            json = data is null ? null : JsonSerializer.Serialize(data);
        }
        catch (Exception ex)
        {
            json = JsonSerializer.Serialize(new { unserializable = data!.GetType().FullName, ex.Message });
        }
        var entry = new LogEntry(DateTimeOffset.Now, level, source, message.ToString(), json) { Inserted = message.Inserted };
        lock (Gate)
        {
            Session.Enqueue(entry);
            while (Session.Count > MaxEntries) Session.Dequeue();
            if (FileEnabled) Append(entry);
        }
    }

    /// <summary>Session logs kept: every start writes one, so older ones are removed (the newest are kept for bug reports).</summary>
    public const int KeptFiles = 30;

    private static void Prune()
    {
        try
        {
            foreach (var old in new DirectoryInfo(Directory).GetFiles("session-*.jsonl").OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(KeptFiles))
                old.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An older log in use or not removable: try again at the next start.
        }
    }

    // Open for the whole session: opening and closing the file for every entry (and the virus scan after each close)
    // made every logging thread wait behind the disk. Each line is flushed, so a crash still leaves the full log.
    private static StreamWriter? _writer;

    private static void Append(LogEntry entry)
    {
        try
        {
            if (_file is null)
            {
                System.IO.Directory.CreateDirectory(Directory);
                _file = Path.Combine(Directory, $"session-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.jsonl");
                Prune();
            }
            _writer ??= new StreamWriter(new FileStream(_file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false))
            {
                AutoFlush = true,
            };
            _writer.WriteLine(JsonSerializer.Serialize(entry));
        }
        catch
        {
            // Disk issue: keep the in-memory log only (the next entry tries a new writer).
            var broken = _writer;
            _writer = null;
            try
            {
                broken?.Dispose();
            }
            catch
            {
                // Closing flushes and can fail the same way; logging never throws.
            }
        }
    }
}

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Source, string Message, string? Data)
{
    /// <summary>
    /// The parts of <see cref="Message"/> that were filled in with a text (a path, a name, an error message), three numbers
    /// each: where it starts, how long it is and what it is (<see cref="LogText.Name"/>, <see cref="LogText.ErrorText"/>).
    /// What was written in the code, and numbers, are not among them. Null in files of versions that did not note it.
    /// </summary>
    public IReadOnlyList<int>? Inserted { get; init; }
}

/// <summary>
/// The text of a log line together with what was filled into it. The log is for the user's own PC and holds everything;
/// what goes into a problem report is decided from here: the words of the code may leave, a filled-in name may not.
/// </summary>
[InterpolatedStringHandler]
public readonly struct LogText
{
    public const int Name = 0, ErrorText = 1;

    private readonly StringBuilder _text;
    private readonly List<int> _inserted = [];

    public LogText(int literalLength, int formattedCount) => _text = new StringBuilder(literalLength + formattedCount * 16);

    /// <summary>The filled-in texts (<see cref="LogEntry.Inserted"/>).</summary>
    public IReadOnlyList<int> Inserted => _inserted ?? [];

    public override string ToString() => _text?.ToString() ?? "";

    public void AppendLiteral(string text) => _text.Append(text);

    /// <param name="code">What stands in the braces: "ex.Message" says that the text is an error message.</param>
    public void AppendFormatted<T>(T value, int alignment = 0, string? format = null, [CallerArgumentExpression(nameof(value))] string code = "")
    {
        var text = value is IFormattable f ? f.ToString(format, CultureInfo.CurrentCulture) : value?.ToString() ?? "";
        var start = _text.Length;
        _text.Append(alignment >= 0 ? text.PadLeft(alignment) : text.PadRight(-alignment));
        if (text.Length == 0 || value is not null && IsPlain(value) || code.EndsWith("GetType().Name", StringComparison.Ordinal)) return;
        _inserted.Add(start);
        _inserted.Add(_text.Length - start);
        _inserted.Add(KindOf(code));
    }

    /// <summary>A text that is not interpolated where it is logged. Written there in quotation marks, it is the code's own; anything else counts as filled in.</summary>
    internal static LogText Of(string message, string code)
    {
        var text = new LogText(message.Length, 0);
        text.AppendLiteral(message);
        // Also one of two texts: removed ? "removed" : "kept".
        if (message.Length > 0 && !code.Contains('"' + message + '"', StringComparison.Ordinal)) text._inserted.AddRange([0, message.Length, KindOf(code)]);
        return text;
    }

    private static int KindOf(string code) => code.EndsWith("Message", StringComparison.Ordinal) ? ErrorText : Name;

    /// <summary>A number, a time or one of a fixed set of words.</summary>
    private static bool IsPlain(object value) =>
        value is bool or Enum or TimeSpan or DateTime or DateTimeOffset or DateOnly or Version || value.GetType().IsPrimitive && value is not char || value is decimal;
}
