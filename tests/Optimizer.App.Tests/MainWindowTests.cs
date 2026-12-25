using System.IO;
using Optimizer.App.Services;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>What the real window does when it opens and closes (<see cref="RealWindow"/>); the keyboard has <see cref="KeyboardTests"/>.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class MainWindowTests(RealWindow real)
{
    /// <summary>A virus scanner reads the settings file just while the last switch is turned: closing the window writes it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLastSwitchIsWrittenWhenTheWindowIsLeft(bool closes)
    {
        using var fixture = new WindowFixture();
        fixture.Settings.TechnicalDetails = false;
        fixture.Settings.Save();
        real.Run(fixture, async _ =>
        {
            using (new FileStream(AppSettings.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)) fixture.Vm.ShowTechnical = true;
            await Settle();
            Assert.False(AppSettings.Load().TechnicalDetails);
            if (closes) return;
            fixture.Vm.WindowLeft();
            Assert.True(AppSettings.Load().TechnicalDetails);
        });
        Assert.True(AppSettings.Load().TechnicalDetails);
    }
}
