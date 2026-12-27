namespace Optimizer.Core.Tweaks;

/// <summary>A part of Windows people see all day and take for broken when it suddenly looks different.</summary>
public enum LookArea { Taskbar, Start, ContextMenu, Explorer, Desktop, Windows }

/// <summary>
/// The tweaks that change how Windows looks, not only what it does: whoever turns one on is told before, so that a taskbar
/// without the search box is no surprise. By hand and not by category: "Personalize" also holds the default printer and the
/// sound during a call. LookChangeTests asks about every tweak whose everyday words name one of these parts.
/// </summary>
public static class LookChange
{
    private static readonly Dictionary<string, LookArea[]> Areas = new(StringComparer.Ordinal)
    {
        ["background.widgetsOff"] = [LookArea.Taskbar],
        ["background.widgetsBoardOff"] = [LookArea.Taskbar],
        ["personalize.taskbarSearchHidden"] = [LookArea.Taskbar],
        ["personalize.taskbarSearchIcon"] = [LookArea.Taskbar],
        ["personalize.taskViewHidden"] = [LookArea.Taskbar],
        ["personalize.taskViewHiddenHome"] = [LookArea.Taskbar],
        ["personalize.taskbarLeft"] = [LookArea.Taskbar],
        ["personalize.clockSeconds"] = [LookArea.Taskbar],
        ["personalize.taskbarNeverCombine"] = [LookArea.Taskbar],
        ["personalize.taskbarMainDisplayOnly"] = [LookArea.Taskbar],
        ["personalize.taskbarOwnWindows"] = [LookArea.Taskbar],
        ["focus.notificationCenterOff"] = [LookArea.Taskbar],
        ["focus.taskbarBadgesOff"] = [LookArea.Taskbar],
        ["personalize.startRecentlyAddedHidden"] = [LookArea.Start],
        ["personalize.startRecentlyAddedHiddenHome"] = [LookArea.Start],
        ["personalize.startMostUsedHidden"] = [LookArea.Start],
        ["personalize.startRecommendedOff"] = [LookArea.Start],
        ["personalize.startAllPins"] = [LookArea.Start],
        ["personalize.startWebsitesHidden"] = [LookArea.Start],
        ["personalize.startCategoryViewHidden"] = [LookArea.Start],
        ["privacy.recentFilesOff"] = [LookArea.Start, LookArea.Explorer],
        ["explorer.classicContextMenu"] = [LookArea.ContextMenu],
        ["explorer.menuGiveAccessOff"] = [LookArea.ContextMenu],
        ["explorer.menuPreviousVersionsOff"] = [LookArea.ContextMenu],
        ["explorer.menuTerminalOff"] = [LookArea.ContextMenu],
        ["explorer.menuCastOff"] = [LookArea.ContextMenu],
        ["explorer.menuShareOff"] = [LookArea.ContextMenu],
        ["explorer.fileExtensions"] = [LookArea.Explorer],
        ["explorer.driveLettersFirst"] = [LookArea.Explorer],
        ["explorer.hiddenFiles"] = [LookArea.Explorer],
        ["explorer.compactView"] = [LookArea.Explorer],
        ["explorer.itemCheckboxes"] = [LookArea.Explorer],
        ["explorer.fullPathTitle"] = [LookArea.Explorer],
        ["explorer.homeGalleryHidden"] = [LookArea.Explorer],
        ["explorer.thisPcFolders"] = [LookArea.Explorer],
        ["office.launchToThisPc"] = [LookArea.Explorer],
        ["personalize.desktopThisPc"] = [LookArea.Desktop],
        ["personalize.darkMode"] = [LookArea.Windows],
        ["personalize.accentTitleBars"] = [LookArea.Windows],
        ["visual.bestPerformance"] = [LookArea.Windows],
        ["visual.transparencyOff"] = [LookArea.Windows],
    };

    internal static IEnumerable<string> Ids => Areas.Keys;

    /// <summary>What looks different after this change, also after setting it back to the Windows default or undoing it.</summary>
    public static IReadOnlyList<LookArea> Of(TweakDefinition t) =>
        Areas.GetValueOrDefault(WindowsDefaults.TweakIdOf(t.Id)) ?? [];

    /// <summary>The same for several changes, each part once and in the order of <see cref="LookArea"/>.</summary>
    public static IReadOnlyList<LookArea> Of(IEnumerable<TweakDefinition> tweaks) => [.. tweaks.SelectMany(Of).Distinct().Order()];
}
