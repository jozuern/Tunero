using Optimizer.App.Services;

namespace Optimizer.App.Tests;

/// <summary>
/// Runs its classes one after another, never beside each other: they share process-wide state that one test changes for
/// a moment. That is the change gate (<see cref="ChangeGate.Instance"/>: Busy, Scanning, Refreshing, Updating), the language of
/// <c>Loc.Instance</c>, the region of <c>DateText</c>, files in the shared data folder (<c>DataPaths.Root</c>) and the in-memory log ring.
/// </summary>
[CollectionDefinition(nameof(ChangeGateCollection), DisableParallelization = true)]
public sealed class ChangeGateCollection;

/// <summary>The change gate as a new app starts with it.</summary>
internal static class TestGate
{
    /// <summary>Clears Busy, Scanning, Refreshing and Updating, which a test may leave set when it fails halfway.</summary>
    public static void Reset()
    {
        ChangeGate.Instance.Busy = false;
        ChangeGate.Instance.Scanning = false;
        ChangeGate.Instance.Refreshing = false;
        ChangeGate.Instance.Updating = false;
    }
}
