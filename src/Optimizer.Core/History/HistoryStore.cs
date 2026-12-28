using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;

namespace Optimizer.Core.History;

/// <summary>
/// history.jsonl in the data folder: one JSON line per record, only ever added to. A line that was cut off by a power loss,
/// or that a newer version wrote, costs that line and nothing else. Several processes write it (the window, a command line
/// run, the sign-in task), so each write holds history.lock; reading needs no lock. The history is a record and never a
/// condition: no method throws, a failed write is logged and the change it belongs to goes on.
/// </summary>
/// <param name="secure">Elevated: the file belongs to Administrators like the backups, and one that does not is not read.</param>
/// <param name="now">The clock for the age limit; null: the PC's.</param>
/// <param name="wait">How long a write waits for another writer; null: two seconds, writes take milliseconds.</param>
public sealed class HistoryStore(string folder, bool secure, Func<DateTimeOffset>? now = null, TimeSpan? wait = null)
{
    /// <summary>At most this size: the oldest scans go first, since "what did Tunero do in March" matters longer than a scan of then.</summary>
    public const long MaxBytes = 5L << 20;

    /// <summary>At most this age.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(730);

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowOutOfOrderMetadataProperties = true,
    };

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public string File { get; } = Path.Combine(folder, "history.jsonl");
    private string LockFile => Path.Combine(folder, "history.lock");

    /// <summary>The history was started, even if it is empty now (deleted by the user).</summary>
    public bool Exists => System.IO.File.Exists(File);

    /// <summary>Every readable record in the order it was written; empty when there is none or the file cannot be read now.</summary>
    public IReadOnlyList<HistoryRecord> Read() => Lines().Select(Parse).OfType<HistoryRecord>().ToList();

    /// <summary>Like <see cref="Read"/>, without the scans: they are most of the file, and only the comparison of visits needs them.</summary>
    public IReadOnlyList<HistoryRecord> ReadActions() => Lines().Where(l => !IsScan(l)).Select(Parse).OfType<HistoryRecord>().ToList();

    private static bool IsScan(string line) => line.StartsWith("{\"kind\":\"scan\"", StringComparison.Ordinal);

    /// <summary>Adds the records as one write. False (logged) when that was not possible.</summary>
    public bool Append(IReadOnlyCollection<HistoryRecord> records) => records.Count == 0 || Locked("not written", () => Write(records));

    /// <summary>
    /// Starts the history with <paramref name="seed"/> when there is no file yet; true when this call did it. The backups of an
    /// account are only its own to read, so another <paramref name="account"/> (<see cref="HistoryRecorder.Account"/>) that
    /// used Tunero before adds its own changes at its first start; what concerns the whole PC, and every undone change, is
    /// there from the first one on. A line of the file says who has done that. What the user deleted does not come back.
    /// </summary>
    public bool Start(Func<IEnumerable<HistoryRecord>> seed, string? account = null)
    {
        if (Seeded()) return false;
        var started = false;
        Locked("not started", () =>
        {
            // Another process may have started it while this one waited.
            if (Seeded()) return;
            var records = seed().ToList();
            if (Exists)
            {
                var known = ReadLines().Select(Parse).OfType<TweakRecord>().Select(Change).ToHashSet();
                records.RemoveAll(r => r is not TweakRecord own || own.Account != account || known.Contains(Change(own)));
            }
            Write(records, SeededLine(account));
            started = true;
            Log.Info("history", "history started", new { records = records.Count });
        });
        return started;

        // Without any such line the file is an emptied or unreadable one, or its start failed: nothing is added to it.
        bool Seeded() => Exists && Lines().Where(IsSeeded).ToList() is var accounts && (accounts.Count == 0 || accounts.Contains(SeededLine(account)) || accounts.Contains(SeededLine(Everyone)));

        static (Type, string, DateTimeOffset) Change(TweakRecord r) => (r.GetType(), r.Tweak, r.Time);
    }

    private const string Everyone = "*", SeededStart = "{\"kind\":\"seeded\"";

    /// <summary>Not a record: it is never shown, and never pruned, or an account that starts later would not get its own changes.</summary>
    private static string SeededLine(string? account) => $"{SeededStart},\"account\":{JsonSerializer.Serialize(account ?? "")}}}";

    private static bool IsSeeded(string line) => line.StartsWith(SeededStart, StringComparison.Ordinal);

    /// <summary>Forgets everything. The file stays and says that no account's backups are taken over again.</summary>
    public bool Clear() => Locked("not deleted", () =>
    {
        using (var stream = new FileStream(File, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete)) stream.Write(Utf8.GetBytes(SeededLine(Everyone) + "\n"));
        Secure();
    });

    /// <summary>
    /// Drops what is older than <see cref="MaxAge"/>, then the oldest scans and after them the oldest of the rest until the file
    /// is within <see cref="MaxBytes"/>. It is rewritten only when something goes; lines of a newer format are kept by the same rules.
    /// </summary>
    public void Prune()
    {
        if (!Exists) return;
        var limit = Oldest();
        if (Lines() is var seen && !TooLarge(seen) && !seen.Any(l => TimeOf(l) < limit)) return;
        Locked("not pruned", () =>
        {
            var oldest = Oldest();
            // Read again: a line added meanwhile stays. When that fails now, the file stays as it is.
            var lines = ReadLines();
            var kept = lines.Where(l => IsSeeded(l) || TimeOf(l) is { } time && time >= oldest).ToList();
            // A tenth below the limit, so that not every start rewrites a full file.
            var excess = kept.Sum(SizeOf) - (TooLarge(kept) ? MaxBytes / 10 * 9 : long.MaxValue);
            foreach (var scans in new[] { true, false })
            {
                if (excess <= 0) break;
                kept = kept.Where(l =>
                {
                    if (excess <= 0 || IsScan(l) != scans || IsSeeded(l)) return true;
                    excess -= SizeOf(l);
                    return false;
                }).ToList();
            }
            Platform.DurableFile.WriteAllText(File, string.Concat(kept.Select(l => l + "\n")), Secure);
            Log.Info("history", "older history removed", new { kept = kept.Count, removed = lines.Count - kept.Count });
        });

        DateTimeOffset Oldest() => (now?.Invoke() ?? DateTimeOffset.Now) - MaxAge;
        static bool TooLarge(IReadOnlyList<string> lines) => lines.Sum(SizeOf) > MaxBytes;
        static long SizeOf(string line) => Utf8.GetByteCount(line) + 1;
    }

    private void Write(IReadOnlyCollection<HistoryRecord> records, string? seeded = null)
    {
        var isNew = !Exists;
        using (var stream = new FileStream(File, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete))
        {
            var text = new StringBuilder();
            // After a line that was cut off the next one starts on a line of its own.
            if (stream.Length > 0)
            {
                stream.Seek(-1, SeekOrigin.End);
                if (stream.ReadByte() != '\n') text.Append('\n');
            }
            if (seeded is not null) text.Append(seeded).Append('\n');
            foreach (var r in records) text.Append(JsonSerializer.Serialize(r, Json)).Append('\n');
            stream.Seek(0, SeekOrigin.End);
            stream.Write(Utf8.GetBytes(text.ToString()));
            stream.Flush(flushToDisk: true);
        }
        if (isNew) Secure();
    }

    private void Secure() => Secure(File);

    /// <summary>The default owner is set at start; where that failed, the file would not be read again (<see cref="Lines"/>).</summary>
    private void Secure(string file)
    {
        if (secure && !SecureFolder.IsOwnedByAdmins(file)) SecureFolder.MakeOwnedByAdmins(file);
    }

    /// <summary>
    /// The non-empty lines, none when the file is missing. Throws when it cannot be read now (locked) or is not this app's: who
    /// writes the file from what it read must not take that for an empty history.
    /// </summary>
    private List<string> ReadLines()
    {
        if (!Exists) return [];
        if (secure && !SecureFolder.IsOwnedByAdmins(File)) throw new UnauthorizedAccessException($"{File} is not owned by Administrators or SYSTEM");
        using var reader = new StreamReader(new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Utf8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
            if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>The lines to show: none also when the file cannot be read now.</summary>
    private IReadOnlyList<string> Lines()
    {
        try
        {
            return ReadLines();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("history", $"history not readable: {ex.Message}");
            return [];
        }
    }

    internal static HistoryRecord? Parse(string line)
    {
        try
        {
            if (JsonSerializer.Deserialize<HistoryRecord>(line, Json) is not { Format: <= HistoryFormat.Current } record || record.Time == default) return null;
            // The nullable annotations are checked for properties, not inside lists.
            return record switch
            {
                ScanRecord s when s.Results.Any(r => r is null) => null,
                CleanupRecord c when c.Areas.Any(a => a is null) => null,
                _ => record,
            };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The time of any line, also of a kind or format this version does not know; null for a broken one.</summary>
    private static DateTimeOffset? TimeOf(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("time", out var time) && time.ValueKind == JsonValueKind.String
                && time.TryGetDateTimeOffset(out var at) ? at : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> as the only writer, waiting for another one, but not for long.
    /// Nothing leaves here: the history must not turn a change that worked into one that failed.
    /// </summary>
    private bool Locked(string failure, Action work)
    {
        var deadline = DateTime.UtcNow + (wait ?? TimeSpan.FromSeconds(2));
        while (true)
        {
            FileStream held;
            try
            {
                Directory.CreateDirectory(folder);
                held = new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(20);
                continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("history", $"history {failure}: {ex.Message}");
                return false;
            }
            using (held)
            {
                try
                {
                    work();
                    return true;
                }
                catch (Exception ex)
                {
                    Log.Warn("history", $"history {failure}: {ex.Message}");
                    return false;
                }
            }
        }
    }
}
