using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class OverviewPage : UserControl
{
    public OverviewPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.ProfileWanted -= OnProfileWanted;
            if (e.NewValue is MainViewModel now) now.ProfileWanted += OnProfileWanted;
        };
    }

    /// <summary>The search opened a usage profile: its card in view and the box ready. Nothing is chosen for the user.</summary>
    private void OnProfileWanted(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        ProfileChoice.Focus();
        ProfileCard.BringIntoView();
    }, DispatcherPriority.ContextIdle);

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
