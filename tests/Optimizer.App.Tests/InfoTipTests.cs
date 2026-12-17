using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>The info button after a short text: its tooltip, its screen reader text and when it shows. Nothing reads the system.</summary>
public sealed class InfoTipTests
{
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
