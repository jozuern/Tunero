using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>The info button after a short text: its tooltip, its screen reader text and when it shows. Nothing reads the system.</summary>
public sealed class InfoTipTests
{
    /// <summary>
    /// A tip opened with a click closes like one opened on hover: WPF closes only the tips it opened itself, so it stayed over
    /// the page after the pointer had left. After Enter or a tap the pointer is elsewhere from the start: only the focus, a
    /// press elsewhere or another page closes it.
    /// </summary>
    [Fact]
    public void ATipOpenedByHandCloses()
    {
        Assert.True(InfoTip.ClosesOn(InfoTip.OpenedBy.Mouse, UIElement.MouseLeaveEvent));
        Assert.False(InfoTip.ClosesOn(InfoTip.OpenedBy.KeyboardOrTouch, UIElement.MouseLeaveEvent));
        foreach (var by in new[] { InfoTip.OpenedBy.Mouse, InfoTip.OpenedBy.KeyboardOrTouch })
            foreach (var happened in new[] { UIElement.LostKeyboardFocusEvent, UIElement.PreviewMouseDownEvent, FrameworkElement.UnloadedEvent })
                Assert.True(InfoTip.ClosesOn(by, happened));
        // Opened on hover: WPF's own to close.
        Assert.False(InfoTip.ClosesOn(InfoTip.OpenedBy.Nothing, UIElement.MouseLeaveEvent));
    }

    [Fact]
    public void TheButtonCarriesTheTextAndHidesWithoutIt()
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var button = new Wpf.Ui.Controls.Button();
                InfoTip.SetText(button, "The rest of the intro.");
                Assert.Equal(Visibility.Visible, button.Visibility);
                Assert.Equal("The rest of the intro.", ((TextBlock)((ToolTip)button.ToolTip).Content).Text);
                // Screen readers get the text as help text and a name that says what the button is
                Assert.Equal("The rest of the intro.", AutomationProperties.GetHelpText(button));
                Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(button)));

                // A text that turns empty (a legend while nothing is rated) leaves no empty button behind
                InfoTip.SetText(button, null);
                Assert.Equal(Visibility.Collapsed, button.Visibility);
                InfoTip.SetText(button, "A legend.");
                Assert.Equal(Visibility.Visible, button.Visibility);
                Assert.Equal("A legend.", ((TextBlock)((ToolTip)button.ToolTip).Content).Text);

                // A button the page has named keeps its name
                var named = new Wpf.Ui.Controls.Button();
                AutomationProperties.SetName(named, "How the score is calculated");
                InfoTip.SetText(named, "The rule.");
                Assert.Equal("How the score is calculated", AutomationProperties.GetName(named));
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
