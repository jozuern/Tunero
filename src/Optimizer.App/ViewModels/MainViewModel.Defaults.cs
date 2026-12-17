using CommunityToolkit.Mvvm.Input;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>
    /// "Set back to Windows default" in the details pane of a setting made outside Tunero: the values Windows ships with,
    /// confirmed and backed up as one change ("Windows default: title") that the Changes page undoes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task SetWindowsDefaultAsync(TweakItemViewModel? item)
    {
        if (item is null || WindowsDefaults.Build(item.Tweak) is not { } change) return;
        await Runner.ApplyAsync(change);
    }

    /// <summary>Opens the page that states the Windows default of the selected setting (the first, when its values cite several).</summary>
    [RelayCommand]
    private void OpenDefaultSource(TweakItemViewModel? item)
    {
        if (item is not null && WindowsDefaults.SourcesOf(item.Tweak) is [var first, ..]) OpenLink(first);
    }
}
