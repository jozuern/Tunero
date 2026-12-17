using Optimizer.Core.Tools;

namespace Optimizer.Core.Tests;

public sealed class SensorsTests
{
    /// <summary>After an uninstall the service key stays until a restart, marked for deletion: PawnIO counts as removed.</summary>
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, false)]
    [InlineData(false, null, false)]
    public void APawnIoServiceMarkedForDeletionIsNotInstalled(bool keyExists, int? deleteFlag, bool installed) =>
        Assert.Equal(installed, Sensors.IsInstalled(keyExists, deleteFlag));
}
