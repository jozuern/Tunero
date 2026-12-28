using System.Text.Json;
using System.Text.Json.Serialization;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Measure;

/// <summary>One recorded run. Without a context it was saved by Tunero 1.x, which also recorded the way back into the game.</summary>
public sealed record SavedRun(DateTime Captured, FrameStats Stats, MeasureContext? Context = null)
{
    [JsonIgnore] public bool IsOld => Context is null;
}

/// <summary>Runs recorded under the same conditions: one side of a comparison.</summary>
/// <param name="Id">Unique within the game.</param>
public sealed record RunSet(int Id, IReadOnlyList<SavedRun> Runs)
{
    /// <summary>The user's name for it; without one the set is named after its driver and time.</summary>
    public string? Name { get; init; }

    /// <summary>"A" or "B" for the runs of a file of Tunero 1.x, which knew only those two.</summary>
    public string? OldSide { get; init; }

    /// <summary>The conditions of the last run that knows its own.</summary>
    [JsonIgnore] public MeasureContext? Context => Runs.LastOrDefault(r => r.Context is not null)?.Context;

    [JsonIgnore] public IEnumerable<FrameStats> Stats => Runs.Select(r => r.Stats);

    /// <summary>
    /// What changed while the set was recorded, each part once; its runs should differ in nothing. Every run counts, not only
    /// the first and the last: a change that was forgotten for one run in the middle shifts the average too.
    /// </summary>
    public IReadOnlyList<ContextDifference> DifferencesWithin()
    {
        var contexts = Runs.Select(r => r.Context).OfType<MeasureContext>().ToList();
        return [.. contexts.SelectMany((first, i) => contexts.Skip(i + 1).SelectMany(later => MeasureContext.Differences(first, later))).DistinctBy(d => d.Part).OrderBy(d => d.Part)];
    }
}

/// <summary>The sets of one game, the oldest first.</summary>
/// <param name="Game">The exe name, which is also the key of the file.</param>
public sealed record SavedBenchmark(string Game, DateTime Updated, IReadOnlyList<RunSet> Sets)
{
    /// <summary>The game's name as the list showed it.</summary>
    public string? Title { get; init; }

    /// <summary>The two sets that were compared last (<see cref="RunSet.Id"/>); null for none yet.</summary>
    public int? Before { get; init; }
    public int? After { get; init; }

    public RunSet? Set(int? id) => id is { } wanted ? Sets.FirstOrDefault(s => s.Id == wanted) : null;

    /// <summary>
    /// The game with <paramref name="run"/> added to the set <paramref name="id"/>, or to a new set when there is none of
    /// that id; the id it went to is <paramref name="added"/>.
    /// </summary>
    public SavedBenchmark With(SavedRun run, int? id, out int added)
    {
        if (Set(id) is { } set)
        {
            added = set.Id;
            return Replace(set with { Runs = [.. set.Runs, run] });
        }
        added = Sets.Count == 0 ? 1 : Sets.Max(s => s.Id) + 1;
        return this with { Sets = [.. Sets, new RunSet(added, [run])] };
    }

    public SavedBenchmark Replace(RunSet set) => this with { Sets = [.. Sets.Select(s => s.Id == set.Id ? set : s)] };

    /// <summary>Without one run; a set that loses its last run goes with it.</summary>
    public SavedBenchmark Without(int id, int run)
    {
        if (Set(id) is not { } set) return this;
        IReadOnlyList<SavedRun> rest = [.. set.Runs.Where((_, i) => i != run)];
        return rest.Count == 0 ? Without(id) : Replace(set with { Runs = rest });
    }

    public SavedBenchmark Without(int id) => this with
    {
        Sets = [.. Sets.Where(s => s.Id != id)],
        Before = Before == id ? null : Before,
        After = After == id ? null : After,
    };
}

/// <summary>
/// The benchmark runs per game, one file each in the captures folder, so a change that needs a restart keeps its first runs
/// and a new driver can be held against an old one months later. Only <see cref="PresentMon.IsSafeProcessName"/> names get a
/// file, so a name is always a plain file name. The file of Tunero 1.x has another name and is only read: 1.x would show
/// nothing of the sets and write its next run over them.
/// </summary>
public static class BenchmarkStore
{
    /// <summary>2: named sets with their conditions. Files without a number are of Tunero 1.x (one A and one B per game).</summary>
    private const int Format = 2;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultFolder => Platform.DataPaths.Captures;

    private const string Prefix = "sets-", OldPrefix = "bench-";

    private static string? FileFor(string folder, string game, string prefix = Prefix) =>
        PresentMon.IsSafeProcessName(game) ? Path.Combine(folder, prefix + game.ToLowerInvariant() + ".json") : null;

    /// <summary>
    /// Writes the game's sets. When the file there holds something this version cannot read (damaged, or written by a newer
    /// one), it is kept beside the new one as .bad.
    /// </summary>
    public static void Save(string folder, SavedBenchmark benchmark)
    {
        if (FileFor(folder, benchmark.Game) is not { } file) return;
        Directory.CreateDirectory(folder);
        if (File.Exists(file) && !Read(file, benchmark.Game).Whole) File.Copy(file, file + ".bad", overwrite: true);
        var root = JsonSerializer.SerializeToNode(benchmark, Json)!.AsObject();
        root.Insert(0, "Format", Format);
        Platform.DurableFile.WriteAllText(file, root.ToJsonString(Json));
    }

    /// <summary>
    /// The saved sets of <paramref name="game"/>, or null when there are none (or the file cannot be read). Runs that
    /// Tunero 1.x recorded after the sets were written (the user went back to it) come as sets of their own; what it had
    /// before is in the sets already, or was deleted there.
    /// </summary>
    public static SavedBenchmark? Load(string folder, string game)
    {
        if (FileFor(folder, game) is not { } file) return null;
        var (saved, old) = (Read(file, game).Benchmark, Read(FileFor(folder, game, OldPrefix)!, game).Benchmark);
        if (saved is null || old is null) return saved ?? old;
        var since = old.Sets.Select(s => s with { Runs = [.. s.Runs.Where(r => r.Captured > saved.Updated)] }).Where(s => s.Runs.Count > 0).ToList();
        var next = saved.Sets.Max(s => s.Id) + 1;
        return since.Count == 0 ? saved : saved with { Sets = [.. saved.Sets, .. since.Select((s, i) => s with { Id = next + i })], Updated = since.SelectMany(s => s.Runs).Max(r => r.Captured) };
    }

    /// <summary>The runs saved last, of whichever game.</summary>
    public static SavedBenchmark? Latest(string folder) => All(folder).MaxBy(b => b.Updated);

    /// <summary>Every game with saved runs.</summary>
    public static IReadOnlyList<SavedBenchmark> All(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return [];
            var games = new[] { Prefix, OldPrefix }.SelectMany(p => Directory.EnumerateFiles(folder, p + "*.json").Select(f => Path.GetFileNameWithoutExtension(f)[p.Length..]));
            return [.. games.Distinct(StringComparer.OrdinalIgnoreCase).Select(g => Load(folder, g)).OfType<SavedBenchmark>()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("benchmark", $"saved runs not listed: {ex.Message}");
            return [];
        }
    }

    /// <summary>False when the file is still there.</summary>
    public static bool Delete(string folder, string game)
    {
        if (FileFor(folder, game) is not { } file) return true;
        try
        {
            if (!Directory.Exists(folder)) return true;
            // The old one first: with the sets gone and it still there, the runs of 1.x would be back.
            File.Delete(FileFor(folder, game, OldPrefix)!);
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("benchmark", $"saved runs not deleted: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Reads what it can: a run or a set it cannot read costs only itself. A file that names another game than its own
    /// (copied by hand) or holds no runs counts as none. Whole: nothing in it was left out.
    /// </summary>
    private static (SavedBenchmark? Benchmark, bool Whole) Read(string file, string game)
    {
        try
        {
            if (!File.Exists(file)) return (null, true);
            using var json = JsonDocument.Parse(Platform.DurableFile.ReadAllText(file));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, nameof(SavedBenchmark.Game)) is not { } name || !string.Equals(name, game, StringComparison.OrdinalIgnoreCase)) return (null, false);

            var whole = (Number(root, nameof(Format)) ?? 1) <= Format;
            List<SavedRun> RunsOf(IEnumerable<JsonElement> elements)
            {
                var runs = new List<SavedRun>();
                foreach (var element in elements)
                    if (Run(element) is { } run) runs.Add(run);
                    else whole = false;
                return runs;
            }
            var sets = new List<RunSet>();
            foreach (var set in Items(root, nameof(SavedBenchmark.Sets)))
            {
                if (Number(set, nameof(RunSet.Id)) is not { } id || sets.Any(s => s.Id == id) || RunsOf(Items(set, nameof(RunSet.Runs))) is not { Count: > 0 } runs) whole = false;
                else sets.Add(new RunSet(id, runs) { Name = Text(set, nameof(RunSet.Name)), OldSide = Text(set, nameof(RunSet.OldSide)) });
            }
            int? before = Number(root, nameof(SavedBenchmark.Before)), after = Number(root, nameof(SavedBenchmark.After));
            // Tunero 1.x: one list of runs, each with its side.
            var old = Items(root, nameof(RunSet.Runs)).ToLookup(r => Text(r, "Side"));
            foreach (var side in new[] { "A", "B" })
            {
                if (!old.Contains(side) || RunsOf(old[side]) is not { Count: > 0 } runs) continue;
                var id = sets.Count + 1;
                sets.Add(new RunSet(id, runs) { OldSide = side });
                if (side == "A") before = id;
                else after = id;
            }
            if (sets.Count == 0) return (null, whole);
            var updated = root.TryGetProperty(nameof(SavedBenchmark.Updated), out var u) && u.ValueKind == JsonValueKind.String && u.TryGetDateTime(out var at)
                ? at : sets.SelectMany(s => s.Runs).Max(r => r.Captured);
            var saved = new SavedBenchmark(name, updated, sets) { Title = Text(root, nameof(SavedBenchmark.Title)) };
            return (saved with { Before = saved.Set(before)?.Id, After = saved.Set(after)?.Id }, whole);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("benchmark", $"saved runs unreadable: {ex.Message}");
            return (null, false);
        }
    }

    private static SavedRun? Run(JsonElement element)
    {
        try
        {
            // The side of an old run and any field of a newer version are passed over.
            return element.Deserialize<SavedRun>() is { Stats.AverageFps: > 0 } run ? run : null;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            Log.Warn("benchmark", $"a saved run is unreadable: {ex.Message}");
            return null;
        }
    }

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];

    private static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static int? Number(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
