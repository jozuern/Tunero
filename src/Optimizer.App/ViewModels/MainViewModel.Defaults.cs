using CommunityToolkit.Mvvm.Input;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>
    /// "Set back to Windows default" in the details pane of a setting made outside Tunero: the values Windows ships with,
    /// confirmed and backed up as one change ("Windows default: title") that the Changes page undoes.
    /// </summary>
    // Both take any inspector row, as Ignore does: the buttons stay bound to the selected item while they are hidden, and a
    // command typed to tweaks throws when a result is selected and it is asked whether it can run.
    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task SetWindowsDefaultAsync(InspectorItem? row)
    {
        if (row is not TweakItemViewModel item || WindowsDefaults.Build(item.Tweak) is not { } change) return;
        await Runner.InTurnAsync(() => CurrentRow(item).OffersWindowsDefault ? Runner.ApplyAsync(change) : NothingLeftToDo());
    }

    /// <summary>Opens the page that states the Windows default of the selected setting (the first, when its values cite several).</summary>
    [RelayCommand]
    private void OpenDefaultSource(InspectorItem? row)
    {
        if (row is TweakItemViewModel item && WindowsDefaults.SourcesOf(item.Tweak) is [var first, ..]) OpenLink(first);
    }
}
