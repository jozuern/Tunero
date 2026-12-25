using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Measure;

/// <summary>The kept result of a play check: the verdict as numbers (the words follow the language) and the graph.</summary>
/// <param name="Game">The exe name of the picked game, which is also the key of the file.</param>
/// <param name="Started">Coordinated Universal Time.</param>
public sealed record PlayResult(string Game, DateTime Started, PlayVerdict Verdict, PlayPlot? Plot)
{
    /// <summary>When the graph begins, in Coordinated Universal Time: the first frames come after the delay. Null in results saved before it was kept.</summary>
    public DateTime? PlotStarted { get; init; }

    /// <summary>The game's name as the list showed it.</summary>
    public string? Title { get; init; }

    public static PlayResult Of(PlaySession session, string game, string? title) =>
        new(game, session.Started, PlayVerdict.Of(session), PlayPlot.Of(session.Frames))
        {
            Title = title,
            PlotStarted = session.Frames.Stretches.Count > 0 ? session.At(session.Frames.Stretches[0].Start) : null,
        };
}

/// <summary>
/// The last play check of each game, one file each in the captures folder beside the benchmark's. It names programs that ran
/// meanwhile, so it stays on the PC, and a new one replaces it. Only <see cref="PresentMon.IsSafeProcessName"/> names get a file.
/// </summary>
public static class PlayStore
{
    private const int Format = 1;
    private const string Prefix = "play-";

    private static readonly JsonSerializerOptions Json = new()
    {
        // A gap in the graph is NaN.
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    private static string? FileFor(string folder, string game) =>
        PresentMon.IsSafeProcessName(game) ? Path.Combine(folder, Prefix + game.ToLowerInvariant() + ".json") : null;

    public static void Save(string folder, PlayResult result)
    {
        if (FileFor(folder, result.Game) is not { } file) return;
        Directory.CreateDirectory(folder);
        var root = JsonSerializer.SerializeToNode(result, Json)!.AsObject();
        root.Insert(0, "Format", Format);
        Platform.DurableFile.WriteAllText(file, root.ToJsonString(Json));
    }

    /// <summary>Null when there is none, or none this version can read: another recording brings a new one.</summary>
    public static PlayResult? Load(string folder, string game)
    {
        if (FileFor(folder, game) is not { } file) return null;
        try
        {
            if (!File.Exists(file)) return null;
            return JsonSerializer.Deserialize<PlayResult>(File.ReadAllText(file), Json)
                is { Verdict: { Pace: not null, Strain: not null, Spikes: not null, Drops: not null, Notes: not null }, Plot: null or { Values: not null, Marks: not null } } result
                && string.Equals(result.Game, game, StringComparison.OrdinalIgnoreCase) ? result : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            Log.Warn("playcheck", $"saved result unreadable: {ex.Message}");
            return null;
        }
    }

    /// <summary>The newest result of any game, for the first look after a start of the app.</summary>
    public static PlayResult? Latest(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            return new DirectoryInfo(folder).EnumerateFiles($"{Prefix}*.json").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Load(folder, f.Name[Prefix.Length..^".json".Length])).FirstOrDefault(r => r is not null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("playcheck", $"saved results not listed: {ex.Message}");
            return null;
        }
    }

    /// <summary>False when the file is still there.</summary>
    public static bool Delete(string folder, string game)
    {
        if (FileFor(folder, game) is not { } file) return true;
        try
        {
            if (Directory.Exists(folder)) File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("playcheck", $"saved result not deleted: {ex.Message}");
            return false;
        }
    }
}
