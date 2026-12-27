using System.Globalization;
using Optimizer.Core.Findings;
using Optimizer.Core.History;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Reports;

/// <summary>
/// The words and numbers of the picture to share. Every number is counted or measured on this PC; there is no comparison
/// with other PCs, and where nothing was measured the picture has no part for it. Plain text: the picture has no markup.
/// </summary>
public sealed record ShareCard
{
    public const int Width = 1200, Height = 675;

    public required string Language { get; init; }
    public required string Title { get; init; }

    /// <summary>Processor, graphics card, memory, display.</summary>
    public IReadOnlyList<string> Parts { get; init; } = [];
    public required ShareNumber Found { get; init; }
    public required ShareNumber Changed { get; init; }

    /// <summary>"12 GB freed by cleanups"; null when no cleanup freed anything.</summary>
    public string? Freed { get; init; }

    /// <summary>Null when nothing was measured: an empty box about it told whoever got the picture nothing.</summary>
    public ShareMeasurement? Measured { get; init; }
    public required string Signature { get; init; }

    /// <summary>All words, for a screen reader and for the tests.</summary>
    public string Text => string.Join('\n', ((string?[])
    [
        Title, .. Parts, $"{Found.Heading}: {Found.Value} {Found.Label}", $"{Changed.Heading}: {Changed.Value} {Changed.Label}", Freed,
        .. Measured is { } m ? (string?[])[$"{m.Heading}: {m.Game}", .. m.Rows.Select(r => r.B is null ? $"{r.Label}: {r.A}" : $"{r.Label}: A {r.A}, B {r.B}"), m.Change, m.Result, m.Runs, m.Differs] : [], Signature,
    ]).Where(t => !string.IsNullOrEmpty(t)));
}

public sealed record ShareNumber(string Heading, string Value, string Label);

/// <param name="Rows">Average and 1 % low for A and, when there is one, B.</param>
/// <param name="Change">"+8.3 %" only when the runs prove a difference.</param>
public sealed record ShareMeasurement(string Heading, string Game, IReadOnlyList<ShareRow> Rows, string? Change, string Result)
{
    /// <summary>The runs of each side and the day of the last one.</summary>
    public string? Runs { get; init; }

    /// <summary>What was different between the sides (a new driver, a tweak): the difference in FPS can come from any of it.</summary>
    public string? Differs { get; init; }
}

/// <param name="AValue">The number behind <paramref name="A"/>, for the length of its bar.</param>
public sealed record ShareRow(string Label, string A, string? B, double AValue, double? BValue);

public static partial class ReportBuilder
{
    public static ShareCard Card(ReportInput input, ReportOptions options) => InLanguage(options.Language, () => new Work(input, options).Card());

    internal sealed partial class Work
    {
        private static string Plain(string text) => ReportMarkup.Plain(text);

        public ShareCard Card()
        {
            var shown = _input.Findings.Where(f => f.Status != FindingStatus.Unsupported).ToList();
            int problems = shown.Count(f => f.IsProblem), changes = _input.Changes.Count(b => b.LeftAt is null);
            // What could not be checked is no check.
            var checks = shown.Count(f => f.Status != FindingStatus.Unknown);
            var freed = _input.History.OfType<CleanupRecord>().Sum(c => Math.Max(0, c.Bytes ?? 0));
            var number = CultureInfo.CurrentCulture;
            var measured = CardMeasurement();
            return new ShareCard
            {
                Language = _lang,
                Title = T(measured is null ? "card.titleNotMeasured" : "card.title"),
                Parts = [.. CardParts().Select(Plain).Where(p => p.Length > 0)],
                Found = new ShareNumber(T("card.found"), problems.ToString(number), T(problems == 1 ? "card.problemOne" : "card.problemMany", checks)),
                Changed = new ShareNumber(T("card.changed"), changes.ToString(number), T(changes == 1 ? "card.changeOne" : "card.changeMany")),
                Freed = freed > 0 ? T("card.freed", ByteSize.Format(freed)) : null,
                Measured = measured,
                Signature = Plain(T("short.last", Version, Day(_input.Now), Website["https://".Length..])),
            };
        }

        private IEnumerable<string> CardParts()
        {
            var p = _input.Profile;
            if (p.Cpu is { } cpu) yield return Gate.Text(cpu.ShortName);
            foreach (var g in Cards(p).Take(1)) yield return Gate.Text(g.ShortName);
            if (Memory(p.Memory) is { } memory) yield return memory;
            if ((p.Displays ?? []).OrderByDescending(d => d.IsPrimary).FirstOrDefault() is { } display) yield return Mode(display);
        }

        private ShareMeasurement? CardMeasurement()
        {
            var (a, b) = Sets();
            if (a is null) return null;
            ShareRow Row(string key, Func<FrameStats, double> value)
            {
                var (before, after) = (a.Stats.Average(value), b?.Stats.Average(value));
                return new ShareRow(T(key), Fps(before), after is { } fps ? Fps(fps) : null, before, after);
            }
            var compared = b is null ? null : RunComparer.Compare(a.Stats, b.Stats, r => r.AverageFps);
            return new ShareMeasurement(T("card.measured"), Plain(Game), [Row("bench.average", r => r.AverageFps), Row("bench.low", r => r.OnePercentLowFps)],
                compared?.Result is Comparison.Better or Comparison.Worse or Comparison.TooSmall ? compared.ChangePercent.ToString("+0.0;-0.0", CultureInfo.CurrentCulture) + " %" : null,
                b is null ? T("bench.single") : BenchmarkResult(a, b))
            {
                Runs = b is null ? $"{T("bench.runs")}: {a.Runs.Count}" : $"{T("bench.runs")}: {RunCounts(a, b)}",
                Differs = b is not null && MeasureContext.Differences(a.Context, b.Context) is { Count: > 0 } differs
                    // One difference with both values; of several only which they are: the picture has two lines for them.
                    ? Plain($"{T("bench.differs")}: {(differs.Count == 1 ? Difference(differs[0]) : string.Join(", ", differs.Select(d => T($"bench.diff.{d.Part}"))))}") : null,
            };
        }
    }
}
