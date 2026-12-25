using Optimizer.App.Services;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

/// <summary>One sentence of a play check's result, what to do about it, and the check that has more on it.</summary>
/// <param name="Advice">Empty when there is nothing to do.</param>
/// <param name="Check">The id of the check; null: none fits.</param>
/// <param name="CheckTitle">Its title, for the name of the button.</param>
public sealed record PlayRow(string Text, string Advice, string? Check, string CheckTitle)
{
    /// <summary>What explains the stutter, as far as something came together with it, and what set the pace: in bold.</summary>
    public bool IsMain { get; init; }

    public string CheckName => Loc.Instance.Format("Play_CheckName", CheckTitle);

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Advice.Length > 0 ? $"{Text} {Advice}" : Text;
}

/// <summary>The words for a <see cref="PlayVerdict"/>, in the language of the app.</summary>
internal static class PlayCheckText
{
    private static string T(string key, params object?[] args) => Loc.Instance.Format(key, args);

    private static string Percent(double share) => T("{0:0}", share * 100);

    private static string Number(double value) => T("{0:0}", value);

    private static string Bytes(double value) => ByteSize.Format((long)value);

    /// <summary>"40 s", "12 min", "1.5 h", each as exact as somebody would say it.</summary>
    public static string Length(double seconds) => seconds < 100 ? T("Play_Seconds", Number(seconds)) : seconds < 3600 ? T("Play_Minutes", Number(seconds / 60)) : T("Play_Hours", T("{0:0.#}", seconds / 3600));

    public static string Head(PlayResult result) =>
        T("Play_Head", result.Title ?? result.Game, DateText.DateAndClock(result.Started.ToLocalTime()), Length(result.Verdict.Seconds), Number(result.Verdict.AverageFps));

    public static IReadOnlyList<PlayRow> Rows(PlayVerdict verdict)
    {
        // Who records because a game stutters looks for the reason first.
        List<PlayRow> rows = [.. verdict.Spikes.Where(Coincided).Select(Together), Row(verdict.Pace) with { IsMain = true }, .. verdict.Strain.Select(Row),
            .. verdict.Spikes.Where(l => !Coincided(l)).Select(Row), .. verdict.Drops.Select(Row)];
        rows[0] = rows[0] with { IsMain = true };
        // Two sentences about the same thing (a hot card over the whole time and at the spikes) say once what to do.
        var said = new HashSet<string>();
        return [.. rows.Select(r => r with { Advice = r.Advice.Length > 0 && said.Add(r.Advice) ? r.Advice : "", Check = r.Check is { } check && said.Add(check) ? check : null })];
    }

    public static IReadOnlyList<string> Notes(PlayVerdict verdict) => [.. verdict.Notes.Select(Sentence)];

    /// <summary>The whole result as plain text, for a forum or a friend.</summary>
    public static string Report(PlayResult result) =>
        string.Join(Environment.NewLine, new[] { T("Play_Title"), Head(result) }.Concat(Rows(result.Verdict).Select(r => r.ToString())).Concat(Notes(result.Verdict)));

    /// <summary>The graph in words.</summary>
    public static string Describe(PlayPlot plot)
    {
        var known = plot.Values.Where(v => !double.IsNaN(v)).ToList();
        return T("Play_GraphText", T("{0:0.#}", known.Min()), T("{0:0.#}", known.Max()), plot.Marks.Count == 0 ? "0" : Number(plot.Marks.Max(m => m.Ms)));
    }

    private static PlayRow Row(PlayLine line) => Row(line, Sentence(line));

    private static PlayRow Row(PlayLine line, string text)
    {
        var check = Check(line.Kind);
        var title = check is null ? "" : Optimizer.Core.Docs.DocStore.GetOrEnglish(check, Loc.Instance.Language)?.Title ?? check;
        return new PlayRow(text, Advice(line), check, title);
    }

    // ---------------- Sentences ----------------

    private static string Sentence(PlayLine line) => line.Kind switch
    {
        PlayFinding.TooShort => T("Play_TooShort", Math.Floor(line.Seconds), PlayVerdict.MinSeconds),
        PlayFinding.VSync or PlayFinding.FrameCap or PlayFinding.Steady => T($"Play_{line.Kind}", Number(line.Value), Percent(line.Share)),
        PlayFinding.Changing => T("Play_Changing", string.Join(", ", line.With.Select(Part))),
        PlayFinding.GraphicsCard or PlayFinding.NotGraphicsCard or PlayFinding.GraphicsHeld or PlayFinding.Behind or PlayFinding.LeftOut or PlayFinding.PartlyRead or PlayFinding.OnBattery => T($"Play_{line.Kind}", Percent(line.Share)),
        PlayFinding.GraphicsHeat or PlayFinding.ProcessorHeld => T($"Play_{line.Kind}", Percent(line.Share), Number(line.Value)),
        PlayFinding.GraphicsMemoryFull or PlayFinding.MemoryFull or PlayFinding.CommitFull => T($"Play_{line.Kind}", Percent(line.Share), Bytes(line.Value), Bytes(line.Total)),
        PlayFinding.ProcessorFull => T("Play_ProcessorFull", Number(line.Value)),
        PlayFinding.OtherPrograms => line.Name is null ? T("Play_OtherPrograms", Number(line.Value)) : T("Play_OtherProgramsMost", Number(line.Value), line.Name, Number(line.Total)),
        PlayFinding.Spikes => line.Count == 1 ? T("Play_SpikeOne", Number(line.Value))
            // A result of an earlier version has no moments.
            : T(line.Of == 1 ? "Play_SpikesAtOne" : line.Of > 0 && line.Of < line.Count ? "Play_SpikesAt" : "Play_Spikes", line.Count, Rate(line.Share), Number(line.Value), line.Of),
        PlayFinding.MostlyAtStart => T("Play_MostlyAtStart", line.Count, line.Of),
        PlayFinding.TooFewMoments => line.Count == 1 ? T("Play_TooFewMomentsOne", line.Of) : T("Play_TooFewMoments", line.Count, line.Of),
        PlayFinding.Unexplained => line.Count == line.Of ? T("Play_UnexplainedAll") : line.Count == 1 ? T("Play_UnexplainedOne", line.Of) : T("Play_Unexplained", line.Count, line.Of),
        PlayFinding.PerhapsChance or PlayFinding.UnreadMoments => line.Count == 1 ? T($"Play_{line.Kind}One", line.Of) : T($"Play_{line.Kind}", line.Count, line.Of),
        PlayFinding.Drop => T("Play_Drop", line.At is { } at ? DateText.Clock(at.ToLocalTime()) : "", Number(line.Value), Length(line.Seconds), Number(line.Total)) + " "
            + (line.With.Count == 0 ? T("Play_DropAlone") : T("Play_DropWith", string.Join(", ", line.With.Select(Clause)))),
        PlayFinding.MoreDrops => line.Count == 1 ? T("Play_MoreDropsOne") : T("Play_MoreDrops", line.Count),
        _ => T($"Play_{line.Kind}"),
    };

    /// <summary>"graphics card 35 %"; a frame limit with its frame rate, because there can be two.</summary>
    private static string Part(PlayLine line) => line is { Kind: PlayFinding.FrameCap, Value: > 0 } ? T("Play_PartFrameCapAt", Number(line.Value), Percent(line.Share)) : T($"Play_Part{line.Kind}", Percent(line.Share));

    private static string Rate(double perTenMinutes) => T(perTenMinutes < 1 ? "{0:0.#}" : "{0:0}", perTenMinutes);

    private static bool Coincided(PlayLine line) => ClauseOf(line.Kind) is not null;

    private static PlayRow Together(PlayLine line) => Row(line,
        T("Play_Together", line.Count, line.Of, Clause(line)) + " " + (line.Share < 0.001 ? T("Play_OtherwiseNever") : T("Play_Otherwise", T("{0:0.#}", line.Share * 100))));

    /// <summary>What was so at the same time, as the end of a sentence: "OneDrive worked much more than usual".</summary>
    private static string Clause(PlayLine line) => T(ClauseOf(line.Kind) ?? "{0}", line.Name ?? Number(line.Value));

    private static string? ClauseOf(PlayFinding kind) => kind switch
    {
        PlayFinding.BusyProgram or PlayFinding.BusyDrive or PlayFinding.ProcessorFull or PlayFinding.ProcessorHeld or PlayFinding.GraphicsHeat or PlayFinding.GraphicsHeld
            or PlayFinding.GraphicsMemoryFull or PlayFinding.MemoryFull => $"Play_With{kind}",
        // Only at a drop: the pace of that time.
        PlayFinding.VSync or PlayFinding.Steady => $"Play_With{kind}",
        PlayFinding.FrameCap => "Play_WithCap",
        _ => null,
    };

    // ---------------- What to do ----------------

    private static string Advice(PlayLine line) => line.Kind switch
    {
        PlayFinding.GraphicsCard => T("Play_GraphicsCardDo"),
        PlayFinding.VSync => T("Play_VSyncDo"),
        PlayFinding.FrameCap or PlayFinding.Steady => T("Play_CapDo"),
        PlayFinding.Drop when line.With.Any(l => l.Kind is PlayFinding.VSync or PlayFinding.FrameCap or PlayFinding.Steady) => T("Play_DropCapDo"),
        PlayFinding.NotGraphicsCard => T("Play_NotGraphicsCardDo"),
        PlayFinding.TooShort => T("Play_TooShortDo"),
        PlayFinding.GeneratedFrames => T("Play_GeneratedFramesDo"),
        PlayFinding.GraphicsMemoryFull => T("Play_GraphicsMemoryFullDo"),
        PlayFinding.GraphicsHeat => T("Play_GraphicsHeatDo"),
        PlayFinding.GraphicsHeld => T("Play_GraphicsHeldDo"),
        PlayFinding.ProcessorHeld => T("Play_ProcessorHeldDo"),
        PlayFinding.BusyProgram when line.Name is { } name => T("Play_BusyProgramDo", name),
        PlayFinding.ProcessorFull or PlayFinding.OtherPrograms or PlayFinding.BusyProgram => T("Play_ProgramsDo"),
        PlayFinding.BusyDrive => T("Play_BusyDriveDo"),
        PlayFinding.MemoryFull or PlayFinding.CommitFull => T("Slow_CloseSome"),
        PlayFinding.Unexplained => T("Play_UnexplainedDo"),
        _ => "",
    };

    /// <summary>The check that has the steps.</summary>
    internal static string? Check(PlayFinding kind) => kind switch
    {
        PlayFinding.VSync => "F1.refresh",
        PlayFinding.FrameCap or PlayFinding.Steady => "F7.nvidiaGlobal",
        PlayFinding.GraphicsMemoryFull => "A.videoMemory",
        PlayFinding.GraphicsHeat or PlayFinding.GraphicsHeld or PlayFinding.ProcessorHeld => "F23.throttling",
        PlayFinding.ProcessorFull or PlayFinding.OtherPrograms or PlayFinding.BusyProgram => "F11.backgroundCpu",
        PlayFinding.BusyDrive => "F12.gamesOnHdd",
        PlayFinding.MemoryFull or PlayFinding.CommitFull => "F13.lowRam",
        _ => null,
    };
}
