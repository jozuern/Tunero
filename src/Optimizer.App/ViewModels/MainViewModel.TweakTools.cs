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

    /// <summary>The change of the details as a script, with the number it has or would get.</summary>
    [RelayCommand]
    private Task ShowTweakScriptAsync(InspectorItem? row) => row is TweakItemViewModel item ? ShowScriptAsync(e => e.ScriptsFor([item.Tweak]), item.Title) : Task.CompletedTask;

    /// <summary>The ticked changes as one script, also those that are set already: it is for another PC.</summary>
    [RelayCommand]
    private Task ShowPickedScriptAsync()
    {
        var tweaks = _picks.Values.Select(r => r.Tweak).ToList();
        return ShowScriptAsync(e => e.ScriptsFor(tweaks), tweaks is [var one] ? Runner.Title(one) : Loc.Instance.Format("ScriptWindow_TitleMany", tweaks.Count));
    }

    /// <summary>Everything Tunero changed on this PC as one script.</summary>
    [RelayCommand]
    private Task ShowChangesScriptAsync() => ShowScriptAsync(e => e.ScriptsForChanges(), Loc.Instance["ScriptWindow_TitleAll"]);

    /// <summary>What each change writes and what was there before is read from this PC, not on the window's thread.</summary>
    private async Task ShowScriptAsync(Func<TweakEngine, ScriptSet> read, string title)
    {
        var set = await Task.Run(() => read(_services.Engine));
        if (set.Changes.Count == 0) ShowResult(Loc.Instance["Changes_ScriptNone"]);
        else _dialogs.ShowScript(new ScriptViewModel(set, title, _dialogs, _system.Now()));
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
