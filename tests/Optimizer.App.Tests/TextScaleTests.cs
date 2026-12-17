using Optimizer.App.Services;

namespace Optimizer.App.Tests;

public class TextScaleTests
{
    /// <summary>
    /// The default follows Windows' Text size up to 150 %, the largest size the pages still fit; a choice in Settings
    /// wins over it.
    /// </summary>
    [Theory]
    [InlineData(0, 100, 1.0)]
    [InlineData(0, 125, 1.25)]
    [InlineData(0, 225, 1.5)]
    [InlineData(0, 40, 1.0)]
    [InlineData(130, 225, 1.3)]
    [InlineData(115, 100, 1.15)]
    [InlineData(400, 100, 1.5)]
    public void TheFactorFollowsWindowsUnlessSettingsChoose(int setting, int windowsPercent, double expected) =>
        Assert.Equal(expected, TextScale.For(setting, windowsPercent), 3);

    [Fact]
    public void TheChoicesStayWithinTheLimit() =>
        Assert.All(TextScale.Choices, c => Assert.InRange(c, 100, TextScale.Max));

    /// <summary>An older settings file has no text size: it follows Windows.</summary>
    [Fact]
    public void ANewSettingFollowsWindows() => Assert.Equal(0, new AppSettings().TextSize);
}
