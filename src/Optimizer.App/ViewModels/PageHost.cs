using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Hardware;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// What a page's view model may use of the window: the result line and links (<see cref="IShell"/>), the last scan
/// (hardware profile, facts, tweak states), the change runner, and the details pane. Pages see this instead of
/// <see cref="MainViewModel"/>, which implements it.
/// </summary>
public interface IPageHost : IShell
{
    AppServices Services { get; }
    ChangeRunner Runner { get; }

    /// <summary>The hardware the last scan read; null before the first scan has finished.</summary>
    HardwareProfile? Profile { get; }

    Facts Facts { get; }
    bool ExpertMode { get; }

    /// <summary>The full view: exact values, paths and package names, and what only it shows.</summary>
    bool FullView { get; }
    HashSet<string> AppliedIds();
    IReadOnlyList<TweakStatus> DeviceStates { get; }
    IEnumerable<TweakItemViewModel> CatalogItems(Func<TweakDefinition, bool> filter);
    TweakDefinition? ResolveTweak(string id);

    /// <summary>A tweak's switch: confirm and apply, or undo (through the runner).</summary>
    Task ToggleAsync(TweakItemViewModel item, bool on);

    /// <summary>The scan that runs now, or a completed task.</summary>
    Task ScanInProgress { get; }

    /// <summary>
    /// A page changed something the last scan read (it cleaned up, removed a program, set a service): the pages that list the
    /// scan's results read the PC again when they are shown, at once when one is open.
    /// </summary>
    void MarkStale(StaleParts parts);

    IAsyncRelayCommand ScanCommand { get; }
    Page CurrentPage { get; }

    /// <summary>The name of what is open, as the navigation has it ("Startup, Services").</summary>
    string OpenName { get; }

    InspectorItem? SelectedItem { get; set; }
    string? VirusTotalKey { get; }
    string? PickSaveFile(string defaultName, string filterName, string extension);
}

/// <summary>What several pages ask the window in the same way.</summary>
internal static class PageHosts
{
    /// <summary>
    /// The title of a change by its id. One built for this PC (a game, a service, a leftover) is in no catalog, and once undone
    /// in no active backup either: the last scan read its page and subject from the archived one. Null when nothing knows it.
    /// </summary>
    public static string? ChangeTitle(IPageHost owner, string id) =>
        owner.ResolveTweak(id) is { } tweak ? owner.Runner.Title(tweak)
        : owner.Profile?.Extras?.OwnChanges?.FirstOrDefault(c => c.TweakId == id) is { } made ? ChangeRunner.StoredTitle(id, made.Page, made.Subject, Loc.Instance.Language)
        : null;
}
