using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>The window's result bar and links without a window: records what was shown, opened and whether the app shut down.</summary>
internal sealed class FakeShell : IShell
{
    private readonly List<(string Text, InfoBarSeverity Severity)> _results = [];

    /// <summary>What was shown so far (a copy: the update's download progress arrives from other threads).</summary>
    public List<(string Text, InfoBarSeverity Severity)> Results
    {
        get
        {
            lock (_results) return [.. _results];
        }
    }

    public List<string> Links { get; } = [];
    public bool ShutDown { get; private set; }

    public void ShowResult(string text, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        lock (_results) _results.Add((text, severity));
    }
    /// <summary>The lines that only said how far the work is; they are in <see cref="Results"/> too.</summary>
    public List<string> Progress
    {
        get
        {
            lock (_results) return [.. _progress];
        }
    }

    private readonly List<string> _progress = [];

    public void ShowProgress(string text)
    {
        lock (_results) _progress.Add(text);
        ShowResult(text);
    }

    public void OpenLink(string url) => Links.Add(url);
    public void Shutdown() => ShutDown = true;
}

/// <summary>The dialogs of the app without a window: each answer is set by the test, each question is recorded.</summary>
internal sealed class FakeDialogs : IDialogs
{
    public bool Answer { get; set; } = true;

    /// <summary>The one question that gets a no while the others get <see cref="Answer"/>.</summary>
    public string? No { get; set; }
    public UninstallChoice Uninstall { get; set; } = UninstallChoice.Cancel;
    public List<string> Asked { get; } = [];
    public List<Optimizer.Core.Backup.BackupCounts> Uninstalls { get; } = [];

    /// <summary>What the confirmation returns (null: cancelled), and what it was asked.</summary>
    public ConfirmResult? ConfirmApplyResult { get; set; }
    public List<ConfirmRequest> ConfirmApplyRequests { get; } = [];
    public int ConfirmApplyCalls => ConfirmApplyRequests.Count;

    public ConfirmResult? ConfirmApply(ConfirmRequest request)
    {
        ConfirmApplyRequests.Add(request);
        return Confirming is { } answer ? answer(request) : ConfirmApplyResult;
    }

    /// <summary>A window shows the sheet of each confirmation and stays open with its result, until the test closes it (<see cref="ChangeSheet.NoteClosed"/>).</summary>
    public bool SheetsStayOpen { get; set; }

    public Task<ConfirmResult?> AskInSheetAsync(ConfirmRequest request)
    {
        var answer = ConfirmApply(request);
        if (answer is not null && SheetsStayOpen) request.Sheet?.Open();
        return Task.FromResult(answer);
    }

    /// <summary>Answers each confirmation by what it asks (ticks in its list included), in place of <see cref="ConfirmApplyResult"/>.</summary>
    public Func<ConfirmRequest, ConfirmResult?>? Confirming { get; set; }

    /// <summary>What each restore point question was told: was System Protection on?</summary>
    public List<bool> RestorePointQuestions { get; } = [];

    public RestorePointChoice AskRestorePoint(bool protectionOn)
    {
        RestorePointQuestions.Add(protectionOn);
        return RestorePointChoice.Cancel;
    }
    public bool ConfirmExpertMode() => false;

    /// <summary>What each uninstall question was told about the PawnIO driver.</summary>
    public List<bool> UninstallPawnIo { get; } = [];

    public UninstallChoice ConfirmUninstall(Optimizer.Core.Backup.BackupCounts backups, string dataFolder, bool pawnIoInstalled)
    {
        Uninstalls.Add(backups);
        UninstallPawnIo.Add(pawnIoInstalled);
        return Uninstall;
    }

    /// <summary>Runs when a question is asked, before it is answered (another change that starts meanwhile).</summary>
    public Action? Asking { get; set; }

    /// <summary>The texts of the questions asked, in the order of <see cref="Asked"/>.</summary>
    public List<string> AskedTexts { get; } = [];

    /// <summary>Whether each question gave the primary button the focus, in the order of <see cref="Asked"/>.</summary>
    public List<bool> AskedFocusPrimary { get; } = [];

    /// <summary>The primary button of each question, in the order of <see cref="Asked"/>.</summary>
    public List<string> AskedPrimary { get; } = [];

    /// <summary>The link of each question, in the order of <see cref="Asked"/>.</summary>
    public List<DialogLink?> AskedLinks { get; } = [];

    public bool Ask(string title, string text, string primary, bool focusPrimary = false, DialogLink? link = null)
    {
        AskedLinks.Add(link);
        AskedFocusPrimary.Add(focusPrimary);
        AskedPrimary.Add(primary);
        Asked.Add(title);
        AskedTexts.Add(text);
        Asking?.Invoke();
        return title != No && Answer;
    }

    /// <summary>What the user types when asked for a name (null: cancelled), and the questions so far.</summary>
    public Func<NameQuestion, string?> Naming { get; set; } = q => q.Name;
    public List<NameQuestion> NameQuestions { get; } = [];

    public string? AskName(NameQuestion question)
    {
        NameQuestions.Add(question);
        return Naming(question) is { } typed && question.Check(typed).Allowed ? typed : null;
    }

    /// <summary>What the save dialog returns (null: cancelled), and how it was asked: name, file type, extension, caption.</summary>
    public string? SaveFile { get; set; }
    public List<(string Name, string Filter, string Extension, string? Title)> SaveRequests { get; } = [];

    public string? PickSaveFile(string defaultName, string filterName, string extension, string? folder = null, string? title = null)
    {
        SaveRequests.Add((defaultName, filterName, extension, title));
        return SaveFile;
    }

    /// <summary>The report windows that would have opened.</summary>
    public List<ReportViewModel> Reports { get; } = [];

    public void ShowReport(ReportViewModel report) => Reports.Add(report);

    /// <summary>The script windows that would have opened.</summary>
    public List<ScriptViewModel> Scripts { get; } = [];

    public void ShowScript(ScriptViewModel script) => Scripts.Add(script);

    /// <summary>What the open dialog returns (null: cancelled).</summary>
    public string? OpenFile { get; set; }

    public string? PickOpenFile(string filterName, string extension) => OpenFile;

    /// <summary>The checklists of the imports so far, and what the user does with one: goes on with the ticks as they are, until a test says otherwise.</summary>
    public List<Optimizer.App.ViewModels.ImportChecklist> Imports { get; } = [];
    public Func<Optimizer.App.ViewModels.ImportChecklist, bool> OnImport { get; set; } = _ => true;

    public bool PickImport(Optimizer.App.ViewModels.ImportChecklist checklist)
    {
        Imports.Add(checklist);
        return OnImport(checklist);
    }
}
