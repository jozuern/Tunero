using CommunityToolkit.Mvvm.ComponentModel;

namespace Optimizer.App.Services;

/// <summary>
/// Whether a change may start now. Only one change runs at a time, and none while a full scan reads the system (its result
/// would be stale at once) or while the app replaces itself with an update. Switches and change buttons bind to
/// <see cref="CanChange"/>; the runner checks it again, because a click can arrive before the binding updates. The quick
/// rescan after a change (<see cref="Refreshing"/>) locks nothing: a click meanwhile waits in the runner until it is over
/// (<see cref="ChangeRunner.InTurnAsync"/>).
/// </summary>
public sealed partial class ChangeGate : ObservableObject
{
    public static ChangeGate Instance { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    private bool _busy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    private bool _scanning;

    /// <summary>
    /// The quick rescan runs, which follows a change and takes a moment: the switches stay on, or turning on several one
    /// after the other meant waiting for the whole list to come back after each.
    /// </summary>
    [ObservableProperty] private bool _refreshing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    private bool _updating;

    public bool CanChange => !Busy && !Scanning && !Updating;
}
