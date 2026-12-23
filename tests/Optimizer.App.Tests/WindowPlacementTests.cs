using System.Runtime.ExceptionServices;
using System.Windows;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>
/// Size and place of the main window on small screens. The windows here are never shown and get no handle: the values are
/// set on the object, as they are before Windows shows it.
/// </summary>
public sealed class WindowPlacementTests
{
    private static void WithMainWindowSize(Action<Window> test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                test(new Window { Width = 1440, Height = 960, MinWidth = 1040, MinHeight = 720, WindowStartupLocation = WindowStartupLocation.CenterScreen });
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>
    /// WPF centers the window with the size of its XAML before the size is fitted to the screen: a window that only gets
    /// lower keeps that place, and its title bar ends up above the screen, where nobody can drag or close it.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 1536, 816, 1440, 816, 48, 0, false)]            // 1920 x 1080 at 125 %
    [InlineData(0, 0, 1366, 728, 1366, 728, 0, 0, false)]             // 1366 x 768 at 100 %
    [InlineData(1920, 100, 1536, 816, 1440, 816, 1968, 100, false)]   // the same laptop size as a second screen
    [InlineData(0, 0, 1280, 672, 1280, 672, 0, 0, true)]              // 1920 x 1080 at 150 %: maximized, and on the screen when restored
    public void AWindowMadeSmallerForTheScreenIsPlacedOnItAgain(double x, double y, double areaWidth, double areaHeight,
        double width, double height, double left, double top, bool maximized) => WithMainWindowSize(window =>
    {
        ScreenWorkArea.Fit(window, new Rect(x, y, areaWidth, areaHeight));
        Assert.Equal((width, height, left, top), (window.Width, window.Height, window.Left, window.Top));
        Assert.Equal(maximized ? WindowState.Maximized : WindowState.Normal, window.WindowState);
        Assert.True(window.MinWidth <= areaWidth && window.MinHeight <= areaHeight);
    });

    [Fact]
    public void AWindowThatFitsKeepsThePlaceWindowsGaveIt() => WithMainWindowSize(window =>
    {
        ScreenWorkArea.Fit(window, new Rect(0, 0, 2560, 1392));
        Assert.Equal((1440, 960), (window.Width, window.Height));
        Assert.True(double.IsNaN(window.Left) && double.IsNaN(window.Top));
    });

    /// <summary>Screenshot and speed runs keep the window below the screen: it is neither moved onto it nor maximized.</summary>
    [Fact]
    public void AWindowPlacedByHandStaysThere() => WithMainWindowSize(window =>
    {
        (window.WindowStartupLocation, window.Left, window.Top) = (WindowStartupLocation.Manual, 0, 5000);
        ScreenWorkArea.Fit(window, new Rect(0, 0, 1280, 672));
        Assert.Equal((0, 5000, WindowState.Normal), (window.Left, window.Top, window.WindowState));
        Assert.Equal((1280, 672), (window.Width, window.Height));
    });
}
