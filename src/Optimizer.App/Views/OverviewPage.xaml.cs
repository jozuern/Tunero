using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class OverviewPage : UserControl
{
    public OverviewPage() => InitializeComponent();

    /// <summary>
    /// "Recommended changes for this PC": the list and its button stand below the results and the profile. The link
    /// scrolls there and hands the keyboard to the button, so Tab goes on from the list and not from the link.
    /// </summary>
    private void Recommended_Click(object sender, RoutedEventArgs e)
    {
        ApplyRecommendedButton.Focus();
        // One request for the heading and the card together: several in a row do not add up, the last one would win.
        // A section higher than the view starts at its heading.
        RecommendedSection.BringIntoView();
    }

    /// <summary>The info button after the score: a click or a tap opens its tooltip (how the score is counted), a second one closes it.</summary>
    private void ScoreHelp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { ToolTip: ToolTip tip } button) return;
        tip.PlacementTarget = button;
        tip.IsOpen = !tip.IsOpen;
    }
}
