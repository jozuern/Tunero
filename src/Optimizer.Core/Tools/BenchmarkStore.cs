using System.Text.Json;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Tools;

/// <summary>One captured run: A (before the change) or B (after it).</summary>
public sealed record SavedRun(string Side, DateTime Captured, FrameStats Stats);

/// <summary>The runs of one game, in capture order.</summary>
public sealed record SavedBenchmark(string Game, DateTime Updated, IReadOnlyList<SavedRun> Runs);

/// <summary>
/// The benchmark runs per game, one file each in the captures folder: a change that needs a restart keeps the A runs.
/// Only <see cref="PresentMon.IsSafeProcessName"/> names get a file, so a name is always a plain file name.
/// </summary>
public static class BenchmarkStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultFolder => Platform.DataPaths.Captures;

    private const string Prefix = "bench-";

    private static string? FileFor(string folder, string game) =>
        PresentMon.IsSafeProcessName(game) ? Path.Combine(folder, Prefix + game.ToLowerInvariant() + ".json") : null;

    public static void Save(string folder, SavedBenchmark runs)
    {
        if (FileFor(folder, runs.Game) is not { } file) return;
        Directory.CreateDirectory(folder);
        Platform.DurableFile.WriteAllText(file, JsonSerializer.Serialize(runs, Json));
    }

    /// <summary>The saved runs of <paramref name="game"/>, or null when there are none (or the file cannot be read).</summary>
    public static SavedBenchmark? Load(string folder, string game) => FileFor(folder, game) is { } file ? Read(file, game) : null;

    /// <summary>The runs saved last, of whichever game.</summary>
    public static SavedBenchmark? Latest(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            return Directory.EnumerateFiles(folder, Prefix + "*.json")
                .Select(f => Read(f, null))
                .Where(b => b is not null)
                .MaxBy(b => b!.Updated);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("benchmark", $"saved runs not listed: {ex.Message}");
            return null;
        }
    }

    public static void Delete(string folder, string game)
    {
        if (FileFor(folder, game) is not { } file) return;
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("benchmark", $"saved runs not deleted: {ex.Message}");
        }
    }

    /// <summary>A file that names another game than its own (copied by hand) or holds no runs counts as none.</summary>
    private static SavedBenchmark? Read(string file, string? game)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var saved = JsonSerializer.Deserialize<SavedBenchmark>(File.ReadAllText(file));
            if (saved?.Runs is not { Count: > 0 } || saved.Game is null || !PresentMon.IsSafeProcessName(saved.Game)) return null;
            if (!string.Equals(FileFor(Path.GetDirectoryName(file)!, saved.Game), file, StringComparison.OrdinalIgnoreCase)) return null;
            if (game is not null && !string.Equals(saved.Game, game, StringComparison.OrdinalIgnoreCase)) return null;
            return saved.Runs.Any(r => r?.Stats is null || r.Side is not ("A" or "B")) ? null : saved;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            Log.Warn("benchmark", $"saved runs unreadable: {ex.Message}");
            return null;
        }
    }
}
