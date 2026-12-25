using Optimizer.Core.Backup;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Measure;

namespace Optimizer.Core.Reports;

/// <summary>Everything a report is made from, as the window has it. Nothing here is a text for the report: only <see cref="ReportBuilder"/> writes one.</summary>
public sealed record ReportInput
{
    public required HardwareProfile Profile { get; init; }

    /// <summary>The results as the active profile shows them (order and rating).</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>The results the user put on the ignore list.</summary>
    public IReadOnlyList<Finding> Ignored { get; init; } = [];

    /// <summary>The result has a Fix button in the window: its own fix, or a tweak of the catalog.</summary>
    public Func<Finding, bool> CanFix { get; init; } = f => f.Fix is not null;

    /// <summary>The changes that are on: this account's backups.</summary>
    public IReadOnlyList<TweakBackup> Changes { get; init; } = [];
    public IReadOnlyList<UnreadableBackup> Unreadable { get; init; } = [];
    public IReadOnlyList<HistoryRecord> History { get; init; } = [];

    /// <summary>The runs measured last; null when there are none.</summary>
    public SavedBenchmark? Benchmark { get; init; }

    public DateTime Now { get; init; } = DateTime.Now;
    public DateTime? Scanned { get; init; }
    public string AppVersion { get; init; } = "";

    /// <summary>The active usage profile's goal (<see cref="Profiles.UsageProfile.Goal"/>) and its name in a language.</summary>
    public string Goal { get; init; } = Docs.DocStore.DefaultGoal;
    public Func<string, string> ProfileName { get; init; } = _ => "Gaming";

    /// <summary>A repair's title by its id and the language; null for one this version does not know.</summary>
    public Func<string, string, string?> RepairTitle { get; init; } = (_, _) => null;

    /// <summary>Names no report may hold, besides those the scan read (<see cref="ReportCleaner.NamesOfThisPc"/>).</summary>
    public IReadOnlyList<string?> Names { get; init; } = [];
}

/// <param name="Language">"en" or "de", whatever the window's is.</param>
/// <param name="ProgramNames">Names of programs and games on this PC may be in it.</param>
public sealed record ReportOptions(string Language, bool ProgramNames = false);

/// <summary>A finished report: words only, each already checked. The texts can hold the marks <see cref="ReportMarkup"/> knows.</summary>
public sealed record Report
{
    public required string Language { get; init; }
    public required string Title { get; init; }
    public required string Made { get; init; }
    public required string Verdict { get; init; }
    public required string Score { get; init; }
    public IReadOnlyList<ReportGroup> Groups { get; init; } = [];
    public string? Ignored { get; init; }
    public required string ChangesTitle { get; init; }
    public required string ChangesIntro { get; init; }

    /// <summary>"3 changes by Tunero are on."</summary>
    public required string ChangesOn { get; init; }
    public IReadOnlyList<ReportDay> Days { get; init; } = [];

    /// <summary>The titles of the changes that are on, for the short form.</summary>
    public IReadOnlyList<string> Active { get; init; } = [];
    public required string UndoTitle { get; init; }

    /// <summary>Empty when nothing Tunero changed is on.</summary>
    public IReadOnlyList<string> Undo { get; init; } = [];
    public required string HardwareTitle { get; init; }
    public IReadOnlyList<ReportLine> Hardware { get; init; } = [];
    public required ReportBenchmark Benchmark { get; init; }
    public required string Privacy { get; init; }

    /// <summary>The last line of the short form: the version, the day and the address.</summary>
    public required string Signature { get; init; }
}

public enum ReportGroupKind { Problems, Notes, Unknown }

public sealed record ReportGroup(ReportGroupKind Kind, string Title, IReadOnlyList<ReportItem> Items)
{
    public string? Intro { get; init; }
}

/// <summary>One result.</summary>
public sealed record ReportItem(string Title, string Summary)
{
    /// <summary>"Impact 3 of 5" or "Critical"; null for a result without a rating.</summary>
    public string? Rating { get; init; }

    /// <summary>"In the BIOS, about 10 minutes, free." and what can go wrong.</summary>
    public string? Effort { get; init; }
    public IReadOnlyList<ReportLine> Facts { get; init; } = [];

    /// <summary>"First step" or, for a note, "What you can do".</summary>
    public string? StepTitle { get; init; }
    public string? Step { get; init; }

    /// <summary>The page with all steps on tunero.dev, and the words for it.</summary>
    public required ReportLine Page { get; init; }
}

public sealed record ReportLine(string Label, string Value);

public sealed record ReportDay(DateOnly Day, IReadOnlyList<ReportChange> Changes)
{
    public string Title => Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}

/// <param name="What">"Applied: Game Mode".</param>
/// <param name="Detail">What it does, in a sentence.</param>
/// <param name="Undo">How to get it back when Undo in Tunero is not the way; null: it is, or there is nothing to undo.</param>
public sealed record ReportChange(string What, string? Detail = null, string? Undo = null);

/// <summary>The last benchmark; without one, <see cref="Lines"/> is empty and <see cref="Result"/> says that nothing was measured.</summary>
public sealed record ReportBenchmark(string Title, IReadOnlyList<ReportLine> Lines, string Result);
