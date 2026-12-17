using Optimizer.Core.Actions;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Tests;

/// <summary>
/// The Tools page's feature list: from Win32_OptionalFeature (fast), from DISM while servicing waits for a restart (WMI has
/// no pending states) and whenever WMI gives no answer.
/// </summary>
public sealed class FeatureQuickReadTests : IDisposable
{
    private readonly SandboxRegistry _registry = new();
    private readonly FakeProcesses _processes = new();

    public FeatureQuickReadTests()
    {
        _processes.Handler = (file, args) => file == "dism.exe" && args.Contains("/Get-Features")
            ? (0, "Feature Name | State\n------------ | ----\nTelnetClient | Enable Pending\nSMB1Protocol | Disabled")
            : null;
    }

    public void Dispose() => _registry.Dispose();

    private bool DismRan => _processes.Calls.Any(c => c.Contains("/Get-Features"));

    [Fact]
    public void WithoutAPendingRestartTheStatesComeFromWmi()
    {
        var map = OptionalFeatureAction.ReadAllQuick(_processes, _registry,
            () => [("TelnetClient", 1), ("SMB1Protocol", 2), ("WorkFolders-Client", 3), ("Odd", 4)]);
        Assert.False(DismRan);
        Assert.Equal("Enabled", map["TelnetClient"]);
        Assert.Equal("Disabled", map["SMB1Protocol"]);
        // Absent is DISM's Disabled with Payload Removed; Unknown is left out as DISM's other states are
        Assert.Equal("Disabled", map["workfolders-client"]);
        Assert.False(map.ContainsKey("Odd"));
    }

    [Fact]
    public void APendingRestartReadsDismForItsPendingStates()
    {
        _registry.Open(Hive.Machine, RestartPendingCheck.ServicingKey, writable: true, create: true)!.Dispose();
        var wmiAsked = false;
        var map = OptionalFeatureAction.ReadAllQuick(_processes, _registry, () =>
        {
            wmiAsked = true;
            return [("TelnetClient", 2)];
        });
        Assert.False(wmiAsked);
        Assert.True(DismRan);
        Assert.Equal("Enabled", map["TelnetClient"]);
    }

    [Fact]
    public void AFailingOrEmptyWmiAnswerFallsBackToDism()
    {
        var failed = OptionalFeatureAction.ReadAllQuick(_processes, _registry, () => throw new InvalidOperationException("WMI stuck"));
        Assert.Equal("Disabled", failed["SMB1Protocol"]);
        _processes.Calls.Clear();
        var empty = OptionalFeatureAction.ReadAllQuick(_processes, _registry, () => []);
        Assert.True(DismRan);
        Assert.Equal("Enabled", empty["TelnetClient"]);
    }

    [Fact]
    [Trait("Category", "Hardware")]
    public void ThisPcListsItsFeaturesThroughWmi()
    {
        // Read-only and without administrator rights; every Windows 11 PC has these two features in some state
        var states = OptionalFeatureAction.ReadWmi().ToDictionary(f => f.Name, f => f.InstallState, StringComparer.OrdinalIgnoreCase);
        Assert.True(states.Count > 50, $"only {states.Count} features");
        Assert.Contains(states["SMB1Protocol"], new[] { 1, 2, 3 });
        Assert.Contains(states["Microsoft-Windows-Subsystem-Linux"], new[] { 1, 2, 3 });
    }
}
