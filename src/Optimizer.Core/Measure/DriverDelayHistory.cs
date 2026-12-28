using System.Text.Json;
using System.Text.Json.Nodes;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Measure;

/// <summary>What one measurement of driver delays said, without its table.</summary>
/// <param name="LongestUs">The longest of the calls over the limit, or of all when none is.</param>
/// <param name="Driver">The file it belongs to; empty when Windows named none.</param>
public sealed record DriverDelayEntry(DateTimeOffset Measured, int Seconds, int Calls, int LongCalls, double LongestUs, string Driver)
{
    /// <summary>The entry of a result; null for one without numbers.</summary>
    public static DriverDelayEntry? Of(DriverDelayResult r, DateTimeOffset now) => r.Longest is not var (driver, kind) ? null
        : new DriverDelayEntry(now, (int)Math.Round(r.Run.Measured.TotalSeconds), r.Calls, r.LongCalls, driver.Of(kind).LongestUs, driver.File.Name);
}

/// <summary>The last measurements of driver delays, newest first: driver-delays.json in the data folder.</summary>
public static class DriverDelayHistory
{
    public const int MaxEntries = 10;

    private const string Format = "Format", Results = "Results";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static string FileIn(string folder) => Path.Combine(folder, "driver-delays.json");

    /// <summary>A damaged entry only costs itself, a damaged file its entries.</summary>
    public static IReadOnlyList<DriverDelayEntry> Load(string folder)
    {
        try
        {
            return ReadAll(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("delays", $"kept driver delays unreadable: {ex.Message}");
            return [];
        }
    }

    /// <summary>Throws when the file is there and cannot be read now: that is not an empty one.</summary>
    private static List<DriverDelayEntry> ReadAll(string folder)
    {
        if (!File.Exists(FileIn(folder))) return [];
        var json = DurableFile.ReadAllText(FileIn(folder));
        try
        {
            return JsonNode.Parse(json) is JsonObject root && root[Results] is JsonArray results ? [.. results.Select(Read).OfType<DriverDelayEntry>().Take(MaxEntries)] : [];
        }
        catch (JsonException ex)
        {
            Log.Warn("delays", $"kept driver delays unreadable: {ex.Message}");
            return [];
        }
    }

    private static DriverDelayEntry? Read(JsonNode? node)
    {
        try
        {
            return node.Deserialize<DriverDelayEntry>() is { Driver: not null, Calls: > 0 } entry ? entry : null;
        }
        catch (JsonException ex)
        {
            Log.Warn("delays", $"one kept measurement left out: {ex.Message}");
            return null;
        }
    }

    /// <summary>Puts a new one in front; the oldest goes when there are too many. Throws, and keeps the file, when it cannot be read or written now.</summary>
    public static void Add(string folder, DriverDelayEntry entry)
    {
        Directory.CreateDirectory(folder);
        var root = new JsonObject { [Format] = 1, [Results] = new JsonArray([.. ReadAll(folder).Take(MaxEntries - 1).Prepend(entry).Select(e => JsonSerializer.SerializeToNode(e))]) };
        DurableFile.WriteAllText(FileIn(folder), root.ToJsonString(Json));
    }
}
