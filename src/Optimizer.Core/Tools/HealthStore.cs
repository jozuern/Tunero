using System.Text.Json;
using System.Text.Json.Nodes;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tools;

/// <summary>Results of on-demand measurements (throttle check, benchmarks) kept between scans in the app's data folder.</summary>
public static class HealthStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultFolder => Platform.DataPaths.Root;

    /// <summary>How many throttle checks are kept, the newest included.</summary>
    public const int MaxThrottleResults = 10;

    private const string Format = "Format", Earlier = "Earlier";

    /// <summary>The newest throttle check; null when there is none.</summary>
    public static ThrottleResult? LoadThrottle(string folder) => LoadThrottles(folder).FirstOrDefault();

    /// <summary>
    /// The kept throttle checks, newest first. throttle.json is the newest result itself, as before 2.0 (older versions
    /// still read it), with the ones before it in a list beside its own values. A damaged entry only costs itself.
    /// </summary>
    public static IReadOnlyList<ThrottleResult> LoadThrottles(string folder)
    {
        var file = Path.Combine(folder, "throttle.json");
        try
        {
            if (!File.Exists(file) || JsonNode.Parse(File.ReadAllText(file)) is not JsonObject root) return [];
            var earlier = root[Earlier] as JsonArray;
            return new[] { (JsonNode?)root }.Concat(earlier ?? []).Select(ReadThrottle).OfType<ThrottleResult>().Take(MaxThrottleResults).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("health", $"throttle results unreadable: {ex.Message}");
            return [];
        }
    }

    /// <summary>The check to compare the newest one with: the one before it with the same kind of load.</summary>
    public static ThrottleResult? Before(IReadOnlyList<ThrottleResult> newestFirst) =>
        newestFirst.Skip(1).FirstOrDefault(r => r.OwnLoad == newestFirst[0].OwnLoad);

    private static ThrottleResult? ReadThrottle(JsonNode? node)
    {
        try
        {
            // Without its shares a result says nothing (a file cut off or written by hand).
            return node.Deserialize<ThrottleResult>() is { GpuReasonShare: not null } result ? result : null;
        }
        catch (JsonException ex)
        {
            Log.Warn("health", $"one throttle result left out: {ex.Message}");
            return null;
        }
    }

    /// <summary>Saves a new result in front of the kept ones; the oldest goes when there are too many.</summary>
    public static void SaveThrottle(string folder, ThrottleResult result)
    {
        Directory.CreateDirectory(folder);
        var root = JsonSerializer.SerializeToNode(result)!.AsObject();
        root[Format] = 1;
        root[Earlier] = new JsonArray(LoadThrottles(folder).Take(MaxThrottleResults - 1).Select(r => JsonSerializer.SerializeToNode(r)).ToArray());
        Platform.DurableFile.WriteAllText(Path.Combine(folder, "throttle.json"), root.ToJsonString(Json));
    }
}
