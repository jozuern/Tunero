using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>What the details of a tweak offer beside its button: its Windows Settings page, its registry paths and values.</summary>
public sealed partial class MainViewModel
{
    // Every command here takes any inspector row, as SetWindowsDefault does: the buttons stay bound while they are hidden.

    /// <summary>
    /// Opens the page of Windows Settings with the switch of a tweak that Windows keeps from working here. The address comes
    /// from the catalog, whose loader takes only addresses of Windows Settings.
    /// </summary>
    [RelayCommand]
    private void OpenWindowsSettings(object? row)
    {
        if (row is TweakItemViewModel { Status_.SettingsUri: { } page }) OpenSettingsPage(page);
    }

    /// <summary>The Undo button of a row without a switch (<see cref="TweakItemViewModel.OffersUndo"/>).</summary>
    [RelayCommand]
    private Task UndoRowAsync(object? row) => row is TweakItemViewModel { OffersUndo: true } tweak ? RunActionAsync(tweak) : Task.CompletedTask;

    /// <summary>Opens a page of Windows Settings as the signed-in user; the address is one the app or its catalog names.</summary>
    private void OpenSettingsPage(string page)
    {
        if (!_system.Launch.OpenAsUser(page, null, _services.Elevation)) ShowResult(Loc.Instance["Tweak_SettingsNotOpened"], InfoBarSeverity.Warning);
    }

    /// <summary>The paths of what the tweak changes, one per line, as the details name them.</summary>
    [RelayCommand]
    private async Task CopyTweakPathsAsync(InspectorItem? row)
    {
        if (row is not TweakItemViewModel item) return;
        // The targets of some actions are read from the system (a power plan, a network adapter).
        var paths = await Task.Run(() => ChangeRunner.ShortTargets(_services.Engine.Preview(item.Tweak)).Select(c => c.Target).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        Copy(string.Join(Environment.NewLine, paths), "Tweak_PathsCopied");
    }

    [RelayCommand]
    private void CopyTweakScript(InspectorItem? row) => CopyScript(row, undo: false);

    [RelayCommand]
    private void CopyTweakUndoScript(InspectorItem? row) => CopyScript(row, undo: true);

    private void CopyScript(InspectorItem? row, bool undo)
    {
        if (row is not TweakItemViewModel item) return;
        var scripts = _services.Engine.ScriptValues(item.Tweak);
        if (scripts is not null && undo && scripts.Undo is null)
        {
            ShowResult(Loc.Instance["Tweak_ScriptNoUndo"], InfoBarSeverity.Warning);
            return;
        }
        var values = undo ? scripts?.Undo : scripts?.Apply;
        if (values is null || TweakScript.Write(values, ScriptComments(item.Tweak, undo)) is not { } text)
        {
            ShowResult(Loc.Instance["Tweak_ScriptFailed"], InfoBarSeverity.Warning);
            return;
        }
        Copy(text, undo ? "Tweak_UndoScriptCopied" : "Tweak_ScriptCopied");
    }

    /// <summary>What a script does not do has to stand in the script: it is read on another PC, without this window.</summary>
    private List<string> ScriptComments(TweakDefinition t, bool undo)
    {
        var comments = new List<string>
        {
            Loc.Instance.Format(undo ? "Script_TitleUndo" : "Script_Title", Runner.Title(t), Version),
            Loc.Instance[undo ? "Script_NoteUndo" : "Script_Note"],
        };
        if (t.Scope == TweakScope.User || t.Actions.OfType<Optimizer.Core.Actions.RegistryAction>().Any(a => a.Hive == Optimizer.Core.Actions.Hive.User))
            comments.Add(Loc.Instance["Script_User"]);
        if (t.Restart) comments.Add(Loc.Instance["Script_Restart"]);
        else if (t.SignOut) comments.Add(Loc.Instance["Script_SignOut"]);
        return comments;
    }

    [RelayCommand]
    private void OpenRegistryKey(InspectorItem? row)
    {
        if (row is not TweakItemViewModel item || RegistryEditor.KeyOf(item.Tweak) is not { } key) return;
        if (!_system.OpenRegistryKey(key.Hive, key.Path)) ShowResult(Loc.Instance["Tweak_RegeditNotOpened"], InfoBarSeverity.Warning);
    }

    private void Copy(string text, string doneKey)
    {
        if (_system.CopyText(text)) ShowResult(Loc.Instance[doneKey]);
        else ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }
}
