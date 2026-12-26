using System.Windows;
using System.Windows.Interop;
using Optimizer.App.Views;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>A new window is painted once more after its first frame, which WPF sometimes loses.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class FirstFrameTests(RealWindow real)
{
    [Fact]
    public void AWindowIsPaintedAgainAfterItsFirstFrame()
    {
        FirstFrame.Register();
        using var fixture = new WindowFixture();
        var paints = -1;
        real.Run(fixture, async main =>
        {
            const int paint = 0x000F;
            var dialog = new MessageWindow("Title", "Text", "Close") { Owner = main };
            var rendered = false;
            dialog.SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(dialog).Handle)!.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
            {
                if (message == paint && rendered) paints++;
                return IntPtr.Zero;
            });
            dialog.ContentRendered += (_, _) => (rendered, paints) = (true, 0);
            dialog.Show();
            await RealWindow.Until(() => rendered, "the first frame");
            await RealWindow.Settle();
            dialog.Close();
        });
        Assert.Equal(1, paints);
    }
}
