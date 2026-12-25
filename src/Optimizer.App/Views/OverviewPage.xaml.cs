using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class OverviewPage : UserControl
{
    public OverviewPage()
    {
        InitializeComponent();
        foreach (var list in new ItemsControl[] { FilteredList, PlanList, ExcludedList, OwnStepsList, AgainstList, NotesList, UnreadList, IgnoredList }) RowFocus.Keep(list, Next);
        // An info bar that was answered is gone: on to the sentence below the bars, not to a button of another one.
        RowFocus.Keep(BannerList, Next, sameOnly: true);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.OverviewWanted -= OnWanted;
            if (e.NewValue is MainViewModel now) now.OverviewWanted += OnWanted;
        };
    }

    /// <summary>Another page, the search or a finished change leads to a part of the page: it comes into view and takes the focus.</summary>
    private void OnWanted(object? sender, OverviewPlace place) => Dispatcher.BeginInvoke(() =>
    {
        // The result of a change comes seconds after it: who types or works elsewhere by then stays there.
        if (place == OverviewPlace.Result && !RowFocus.IsFree(Keyboard.FocusedElement, this, PrimaryButton)) return;
        FrameworkElement target = place switch
        {
            OverviewPlace.Profile => ProfilePicker,
            OverviewPlace.OwnSteps => OwnStepsTitle,
            OverviewPlace.Result => ResultTitle,
            _ => NewsTitle,
        };
        // Nothing the user has to change: the sentence at the top says so.
        if (!target.IsVisible) target = VerdictText;
        // The focus first: it scrolls as well, but only until the heading is in view at the lower edge.
        target.Focus();
        UpdateLayout();
        // The picker and the news stand at the top of the page; a heading comes with what is under it.
        if (place is OverviewPlace.Profile or OverviewPlace.News) Page.BringIntoView(new Rect(0, 0, 1, 1));
        else target.BringIntoView(new Rect(0, -8, target.ActualWidth, Window.GetWindow(this)?.ActualHeight ?? target.ActualHeight));
    }, DispatcherPriority.ContextIdle);

    /// <summary>The last row of a list is gone and the list with it: the focus goes on to the sentence that counts what is left.</summary>
    private void Next() => VerdictText.Focus();

    /// <summary>A card's close button goes with its card: the focus would be nowhere, and the next Tab would start at the window's top.</summary>
    private void Dismiss_Click(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (sender is UIElement { IsVisible: false }) VerdictText.Focus();
    }, DispatcherPriority.Loaded);
}
