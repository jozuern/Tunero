using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The script window: one change, the ticked ones or everything Tunero changed as a PowerShell script or a .reg file, each
/// also as the way back. It shows the whole text before it is copied or saved, and runs nothing. The texts come from
/// <see cref="ScriptSet"/>.
/// </summary>
public sealed partial class ScriptViewModel : ObservableObject
{
    private readonly ScriptSet _set;
    private readonly IDialogs _dialogs;
    private readonly DateTime _now;

    /// <param name="title">What the script is about: a change by name, or how many.</param>
    public ScriptViewModel(ScriptSet set, string title, IDialogs dialogs, DateTime now)
    {
        (_set, Title, _dialogs, _now) = (set, title, dialogs, now);
        _file = Written();
    }

    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;
    internal Action<string?> Say { get; init; } = Announcer.Say;

    public string Title { get; }

    /// <summary>A .reg file instead of a PowerShell script.</summary>
    [ObservableProperty] private bool _isReg;

    public bool IsPowerShell
    {
        get => !IsReg;
        set => IsReg = !value;
    }

    /// <summary>The script that takes the changes back.</summary>
    [ObservableProperty] private bool _isUndo;

    private ScriptFile _file;

    public string Text => _file.Text;

    /// <summary>The changes are in the script; without any there is nothing to copy or save.</summary>
    public bool HasChanges => _file.Written > 0;

    /// <summary>"Not in it: 2 of 5 changes", or why there is nothing in it; null when all of them are.</summary>
    public string? LeftOutText => _file.LeftOut.Count == 0 ? null
        : HasChanges ? Loc.Instance.Format("ScriptWindow_LeftOut", _file.LeftOut.Count, _set.Changes.Count)
        : Loc.Instance[IsUndo && _set.Changes.All(c => c.Undo is null) ? "ScriptWindow_NoUndo" : IsReg ? "ScriptWindow_NoReg" : "ScriptWindow_NoPowerShell"];

    /// <summary>How the file is used.</summary>
    public string Hint => Loc.Instance[IsReg ? "ScriptWindow_HintReg" : "ScriptWindow_HintPowerShell"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    [ObservableProperty] private InfoBarSeverity _statusSeverity;

    public bool HasStatus => Status is not null;

    partial void OnIsRegChanged(bool value) => Write();

    partial void OnIsUndoChanged(bool value) => Write();

    private ScriptFile Written()
    {
        var lang = Loc.Instance.Language;
        return _set.Write(IsReg ? ScriptFormat.Reg : ScriptFormat.PowerShell, IsUndo, lang, t => ChangeRunner.TitleOf(t, lang), AppInfo.Text);
    }

    private void Write()
    {
        Status = null;
        _file = Written();
        foreach (var name in new[] { nameof(IsPowerShell), nameof(Text), nameof(HasChanges), nameof(LeftOutText), nameof(Hint) }) OnPropertyChanged(name);
        CopyCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Copy()
    {
        var done = CopyText(Text);
        Show(Loc.Instance[done ? "Report_Copied" : "Log_CopyFailed"], done ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }

    // Concurrent: a command that is off while it runs takes the focus off its button.
    [RelayCommand(CanExecute = nameof(HasChanges), AllowConcurrentExecutions = true)]
    private async Task SaveAsync()
    {
        var (file, undo) = (_file, IsUndo);
        var name = $"{Loc.Instance[undo ? "ScriptWindow_FileUndo" : "ScriptWindow_File"]}-{_now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}{file.Extension}";
        if (_dialogs.PickSaveFile(name, Loc.Instance[IsReg ? "ScriptWindow_TypeReg" : "ScriptWindow_TypePowerShell"], file.Extension) is not { } path) return;
        try
        {
            await Task.Run(() => SafeDelete.WriteReplacing(path, file.Bytes()));
            Log.Info("script", $"saved: {file.Format}", new { changes = file.Written, undo });
            Show(Loc.Instance.Format("Report_Saved", Path.GetFileName(path)), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("script", $"not saved: {ex.Message}");
            Show(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
        }
    }

    private void Show(string text, InfoBarSeverity severity)
    {
        StatusSeverity = severity;
        Status = text;
        Say(text);
    }
}
