using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>The first row of a page: the command stands beside the title while both fit, and under it otherwise.</summary>
public sealed class PageHeaderTests
{
    /// <summary>With large text in a small window the title of the Overview was squeezed until it broke inside the word.</summary>
    [Theory]
    [InlineData(400, 200, 0, 40)] // room to spare: the command ends at the right edge
    [InlineData(316, 116, 0, 40)] // title, gap and command fit exactly
    [InlineData(300, 0, 48, 88)]
    public void TheCommandGoesUnderATitleItWouldSqueeze(double width, double left, double top, double height) => OnSta(() =>
    {
        var title = new Border { MinWidth = 100, Height = 40 };
        var command = new Border { Width = 200, Height = 40 };
        var row = Row(width, title, command);

        Assert.Equal(new Point(0, 0), title.TranslatePoint(default, row));
        Assert.Equal(new Point(left, top), command.TranslatePoint(default, row));
        Assert.Equal(height, row.ActualHeight);
        Assert.True(title.ActualWidth >= 100);
    });

    [Fact]
    public void WithoutACommandTheTitleHasTheWholeWidth() => OnSta(() =>
    {
        var title = new Border { MinWidth = 100, Height = 40 };
        var row = Row(110, title, new Border { Visibility = Visibility.Collapsed });

        Assert.Equal(40, row.ActualHeight);
        Assert.Equal(110, title.ActualWidth);
    });

    private static TitleRow Row(double width, UIElement title, UIElement command)
    {
        var row = new TitleRow { Children = { title, command } };
        row.Measure(new Size(width, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, width, row.DesiredSize.Height));
        return row;
    }

    private static void OnSta(Action test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                test();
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
}
