using System.Text.Json;
using System.Text.Json.Nodes;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tools;

/// <summary>The kept throttle checks a scan goes by (<see cref="HealthStore.Judged"/>).</summary>
/// <param name="Last">The one the processor is judged by.</param>
/// <param name="Previous">The one before it with the same kind of load, to compare with.</param>
/// <param name="Game">The one the graphics card is judged by: a cooling test does not load it.</param>
public sealed record JudgedThrottles(ThrottleResult? Last, ThrottleResult? Previous, ThrottleResult? Game);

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
        try
        {
            return ReadThrottles(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("health", $"throttle results unreadable: {ex.Message}");
            return [];
        }
    }

    /// <summary>Throws when the file is there and cannot be read now: that is not an empty one.</summary>
    private static List<ThrottleResult> ReadThrottles(string folder)
    {
        var file = Path.Combine(folder, "throttle.json");
        if (!File.Exists(file)) return [];
        var json = Platform.DurableFile.ReadAllText(file);
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root) return [];
            var earlier = root[Earlier] as JsonArray;
            return new[] { (JsonNode?)root }.Concat(earlier ?? []).Select(ReadThrottle).OfType<ThrottleResult>().Take(MaxThrottleResults).ToList();
        }
        catch (JsonException ex)
        {
            Log.Warn("health", $"throttle results unreadable: {ex.Message}");
            return [];
        }
    }

    /// <summary>The check to compare the newest one with: the one before it with the same kind of load. A cooling test that was stopped compares with nothing.</summary>
    public static ThrottleResult? Before(IReadOnlyList<ThrottleResult> newestFirst)
    {
        static bool CutShort(ThrottleResult r) => r is { OwnLoad: true, StoppedEarly: true };
        return newestFirst.Count == 0 || CutShort(newestFirst[0]) ? null : newestFirst.Skip(1).FirstOrDefault(r => r.OwnLoad == newestFirst[0].OwnLoad && !CutShort(r));
    }

    /// <summary>
    /// What a scan judges. A cooling test and a game load the PC differently, so what one of them found stays until a finished
    /// check of the same kind no longer finds it, for as long as a result counts as recent (<paramref name="maxAge"/>).
    /// </summary>
    public static JudgedThrottles Judged(IReadOnlyList<ThrottleResult> newestFirst, TimeSpan maxAge)
    {
        ThrottleResult? Of(bool ownLoad)
        {
            var kind = newestFirst.Where(r => r.OwnLoad == ownLoad && r.CountsForScan).ToList();
            foreach (var r in kind.TakeWhile(r => kind[0].Measured - r.Measured <= maxAge))
            {
                if (r.FoundSomething) return r;
                if (!r.StoppedEarly) break;
            }
            return kind.FirstOrDefault();
        }
        ThrottleResult? game = Of(false), cooling = Of(true);
        var (last, other) = game is null || cooling is not null && cooling.Measured > game.Measured ? (cooling, game) : (game, cooling);
        if (last is { CpuThrottled: false } && other is { CpuThrottled: true } && last.Measured - other.Measured <= maxAge) last = other;
        return new JudgedThrottles(last, last is null ? null : Before([.. newestFirst.SkipWhile(r => !ReferenceEquals(r, last))]), game);
    }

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

    /// <summary>Saves a new result in front of the kept ones; the oldest goes when there are too many. Throws, and keeps the file, when it cannot be read or written now.</summary>
    public static void SaveThrottle(string folder, ThrottleResult result)
    {
        Directory.CreateDirectory(folder);
        var root = JsonSerializer.SerializeToNode(result)!.AsObject();
        root[Format] = 1;
        root[Earlier] = new JsonArray(ReadThrottles(folder).Take(MaxThrottleResults - 1).Select(r => JsonSerializer.SerializeToNode(r)).ToArray());
        Platform.DurableFile.WriteAllText(Path.Combine(folder, "throttle.json"), root.ToJsonString(Json));
    }
}
