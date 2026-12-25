using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Optimizer.Core.Reports;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Everything that can leave the PC as a report: one command per form, for the Overview's "Share result" menu, the Changes
/// page and Settings. Each opens the same window (<see cref="ReportViewModel"/>), which shows the content before it is
/// copied or saved.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>A report needs a scan; the problem report does not, since a failed scan can be the problem.</summary>
    private bool CanReport => Profile is not null;

    /// <summary>About 25 lines for a forum or a chat.</summary>
    [RelayCommand(CanExecute = nameof(CanReport))]
    private Task CopyResultAsync() => ShowReportAsync(ReportForm.Short);

    /// <summary>The whole report as a web page or Markdown.</summary>
    [RelayCommand(CanExecute = nameof(CanReport))]
    private Task SaveReportAsync() => ShowReportAsync(ReportForm.WebPage);

    /// <summary>The picture with what was found, changed and measured.</summary>
    [RelayCommand(CanExecute = nameof(CanReport))]
    private Task SharePictureAsync() => ShowReportAsync(ReportForm.Picture);

    /// <summary>Settings > Diagnostics: one file for whoever helps with Tunero.</summary>
    [RelayCommand]
    private Task SaveProblemReportAsync() => ShowReportAsync(ReportForm.Problem);

    /// <param name="benchmark">The game on the benchmark card; null: the one measured last. A picture of a benchmark names its game.</param>
    internal async Task ShowReportAsync(ReportForm form, SavedBenchmark? benchmark = null) =>
        _dialogs.ShowReport(await ReportAsync(form, benchmark));

    internal async Task<ReportViewModel> ReportAsync(ReportForm form, SavedBenchmark? benchmark = null)
    {
        // As the Overview has them: problems first, then notes, then what could not be checked (stable within each).
        IReadOnlyList<Finding> findings = [.. _state.ProfiledFindings.OrderBy(f => f.Status switch { FindingStatus.Problem => 0, FindingStatus.Info => 1, FindingStatus.Unknown => 2, _ => 3 })];
        var fixable = findings.Where(f => FixFor(f) is not null).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var (ignored, usage, scanned, now) = (_state.IgnoredFindings, _state.Usage, _state.LastScanTime, _system.Now());
        var profile = Profile ?? new HardwareProfile { Os = _services.Os, Elevation = _services.Elevation };
        var (expert, language, pages) = (ExpertMode, Loc.Instance.Language, Enum.GetNames<Page>());
        var (input, problem) = await Task.Run(() =>
        {
            var backups = _services.Store.ReadAll();
            return (new ReportInput
            {
                Profile = profile,
                Findings = findings,
                Ignored = ignored,
                CanFix = f => fixable.Contains(f.Key),
                Changes = backups.Own,
                Unreadable = backups.Unreadable,
                History = _services.History.Read(),
                Benchmark = benchmark ?? _system.LastBenchmark(),
                Now = now,
                Scanned = scanned,
                AppVersion = AppInfo.Text,
                Goal = usage.Goal,
                ProfileName = lang => Loc.In(lang, $"Profile_{usage.Id}"),
                RepairTitle = HistoryText.RepairTitle,
                Names = ReportCleaner.NamesOfThisPc(_services.ProfilePath),
            }, new ProblemInput
            {
                ExpertMode = expert,
                UiLanguage = language,
                KnownWords = pages,
                Log = form == ReportForm.Problem ? Log.Snapshot(ProblemReport.LogLines) : [],
                Older = form == ReportForm.Problem ? _system.OlderLogs() : [],
            });
        });
        var report = new ReportViewModel(input, problem, form, _dialogs, pictureNamesItsGame: benchmark is not null) { CopyText = _system.CopyText, CopyPicture = _system.CopyPicture, Say = _system.Say };
        await report.Built; // the window opens with its content
        return report;
    }

    /// <summary>Log lines for the clipboard, as the problem report has them: without the names, folders and ids the log file itself keeps.</summary>
    private string SharedLines(IEnumerable<LogEntry> entries, HardwareProfile? profile)
    {
        var shared = new SharedLog(ReportCleaner.ForLog(profile, ReportCleaner.NamesOfThisPc(_services.ProfilePath)), Enum.GetNames<Page>());
        return string.Join(Environment.NewLine, entries.Select(shared.Line));
    }

    private void ReportsAvailable()
    {
        CopyResultCommand.NotifyCanExecuteChanged();
        SaveReportCommand.NotifyCanExecuteChanged();
        SharePictureCommand.NotifyCanExecuteChanged();
    }
}
