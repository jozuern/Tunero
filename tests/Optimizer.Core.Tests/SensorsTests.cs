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

    /// <summary>
    /// A clock or power of 0 on the processor is a register that could not be read, not a reading. Elsewhere 0 W is one: a
    /// full battery, an idle graphics card. A peak shows that the sensor works.
    /// </summary>
    [Theory]
    [InlineData("SuperIO", "Fan", 0f, 0f, true)]
    [InlineData("SuperIO", "Fan", 0f, 900f, false)]
    [InlineData("SuperIO", "Power", 0f, 0f, false)]
    [InlineData("Cpu", "Clock", 0f, 0f, true)]
    [InlineData("Cpu", "Power", 0f, 0f, true)]
    [InlineData("Cpu", "Power", 0f, 65f, false)]
    [InlineData("Cpu", "Load", 0f, 0f, false)]
    [InlineData("Battery", "Power", 0f, 0f, false)]
    [InlineData("GpuNvidia", "Clock", 0f, 0f, false)]
    public void ASensorWithNothingBehindItIsEmpty(string hardware, string type, float value, float max, bool empty) =>
        Assert.Equal(empty, new SensorReading("/x/0", "x", hardware, "x", type, value, max).IsEmpty);
}
