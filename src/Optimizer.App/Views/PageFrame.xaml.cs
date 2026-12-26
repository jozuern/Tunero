using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Optimizer.App.ViewModels;
using Wpf.Ui.Animations;

namespace Optimizer.App.Views;

/// <summary>
/// What stands right of the navigation: the open place with its sections, notices about the view, and the page. The pages
/// come and go in here (<see cref="Show"/>); the navigation control itself keeps this one content.
/// </summary>
public partial class PageFrame : UserControl
{
    public PageFrame()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) PropertyChangedEventManager.RemoveHandler(old, OnChromeChanged, nameof(MainViewModel.ShowsSections));
            if (e.NewValue is MainViewModel now) PropertyChangedEventManager.AddHandler(now, OnChromeChanged, nameof(MainViewModel.ShowsSections));
        };
    }

    private void OnChromeChanged(object? sender, PropertyChangedEventArgs e) => SetChrome(Page);

    /// <summary>
    /// Whether the page's own title shows. Set on the page itself, and only the open one: a page keeps it while another is
    /// shown. Inherited from the frame, every page lost it on leaving and built its header anew each time it came back.
    /// </summary>
    private void SetChrome(FrameworkElement? page)
    {
        if (page is not null && DataContext is MainViewModel vm) PlaceChrome.SetInPlace(page, vm.ShowsSections);
    }

    /// <summary>A section was chosen in the row over the page, by mouse or keyboard.</summary>
    internal event EventHandler<PlaceSection>? SectionChosen;

    /// <summary>The page that shows now.</summary>
    internal FrameworkElement? Page => Host.Child as FrameworkElement;

    internal void Show(FrameworkElement page)
    {
        if (ReferenceEquals(Host.Child, page)) return;
        SetChrome(page);
        Host.Child = page;
        // Windows' own switch for animations counts here too.
        if (SystemParameters.ClientAreaAnimation) TransitionAnimationProvider.ApplyTransition(page, Transition.FadeInWithSlide, 200);
    }

    /// <summary>The page back at its top, from a click on the place that is open already.</summary>
    internal void ScrollToTop()
    {
        if (Page is not { } page) return;
        foreach (var viewer in Headings.Under(page).OfType<ScrollViewer>().Where(v => v is { IsVisible: true, ScrollableHeight: > 0 })) viewer.ScrollToTop();
    }

    /// <summary>The tab of the open section, which has the keyboard focus while somebody goes along the row.</summary>
    internal TabItem? OpenTab => SectionRow.ItemContainerGenerator.ContainerFromItem(SectionRow.SelectedItem) as TabItem;

    private void SectionRow_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, SectionRow)) return;
        // In a row wider than the window the open one comes into view.
        OpenTab?.BringIntoView();
        if (SectionRow.SelectedItem is SectionItem { Section: var section } && DataContext is MainViewModel vm && vm.CurrentSection != section) SectionChosen?.Invoke(this, section);
    }
}
