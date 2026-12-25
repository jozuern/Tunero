using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The results of one part of the page Health. The part shows them whatever the active profile shows elsewhere: whether
/// this PC is stable does not depend on what it is used for.
/// </summary>
/// <param name="checks">The ids of its checks, in the order in which rows of the same state stand.</param>
/// <param name="foldPassed">Passed checks go under the list, where one line counts them; otherwise each keeps its row.</param>
public sealed partial class HealthPart(IReadOnlyList<string> checks, bool foldPassed) : ObservableObject
{
    public static readonly IReadOnlyList<string> StabilityChecks =
        [UnexpectedRestartCheck.Id, HardwareErrorCheck.Id, GraphicsResetCheck.Id, StorageErrorCheck.Id, ProblemDeviceCheck.Id, DriverPolicyCheck.Id];

    public static readonly IReadOnlyList<string> ProtectionChecks =
        [ProtectionCheck.Id, UpdatesCheck.Id, RescueCheck.Id, DefenderExclusionsCheck.Id, UnusualAutostartCheck.Id, LeftoverCheck.Id, RemoteToolsCheck.Id];

    public static readonly IReadOnlyList<string> ConditionChecks = [DiskHealthCheck.Id, BatteryWearCheck.Id, LowDiskSpaceCheck.Id, SsdFirmwareCheck.Id, TrimCheck.Id];

    public IReadOnlyList<string> Checks { get; } = checks;

    /// <summary>What there is to look at, the most important first.</summary>
    public ObservableCollection<FindingItemViewModel> Rows { get; } = [];

    /// <summary>What needs no look: passed checks, and results the user ignores.</summary>
    public ObservableCollection<FindingItemViewModel> Folded { get; } = [];

    /// <summary>"4 checks passed, 1 ignored", the heading of <see cref="Folded"/>.</summary>
    [ObservableProperty] private string _foldedText = "";

    /// <summary>"2 problems, 1 note": what the page's first line says about this part.</summary>
    [ObservableProperty] private string _answer = "";

    internal void Show(IEnumerable<FindingItemViewModel> rows)
    {
        // What does not exist on this PC (a battery without values, TRIM without an SSD) is no result about its health.
        var all = rows.Where(r => Checks.Contains(r.Finding.Id) && r.Finding.Status != FindingStatus.Unsupported)
            .OrderBy(r => Rank(r.Finding.Status)).ThenBy(r => Array.IndexOf([.. Checks], r.Finding.Id)).ToList();
        var folded = all.Where(r => r.IsIgnored || foldPassed && r.Finding.Status == FindingStatus.Ok).ToList();
        var shown = all.Except(folded).ToList();
        var reserve = shown.Any(r => r.HasRowAction);
        foreach (var row in shown) row.ReservesActionColumn = reserve;
        Fill(Rows, shown);
        Fill(Folded, folded);
        int Count(FindingStatus status, bool reading = false) => all.Count(r => !r.IsIgnored && r.Finding.Status == status && r.Finding.StillReading == reading);
        FoldedText = Text([("Health_Passed", folded.Count(r => !r.IsIgnored)), ("Health_Ignored", folded.Count(r => r.IsIgnored))]);
        var (problems, reading) = (Count(FindingStatus.Problem), Count(FindingStatus.Unknown, reading: true));
        Answer = all.Count == 0 ? Loc.Instance["Health_PartNone"]
            : Text([(problems > 0 ? "Health_Problems" : reading > 0 ? "Health_ProblemsNoneYet" : "Health_ProblemsNone", problems == 0 ? 2 : problems), ("Health_Notes", Count(FindingStatus.Info)),
                ("Health_Reading", reading), ("Health_Unanswered", Count(FindingStatus.Unknown))]);
    }

    /// <summary>The counts above zero in words; a count of one has its own text.</summary>
    private static string Text((string Key, int Count)[] counts) =>
        string.Join(", ", counts.Where(c => c.Count > 0).Select(c => Loc.Instance.Format(c.Count == 1 ? c.Key + "One" : c.Key, c.Count)));

    private static int Rank(FindingStatus s) => s switch { FindingStatus.Problem => 0, FindingStatus.Info => 1, FindingStatus.Unknown => 2, _ => 3 };

    private static void Fill(ObservableCollection<FindingItemViewModel> target, List<FindingItemViewModel> rows)
    {
        target.Clear();
        foreach (var row in rows) target.Add(row);
    }
}
