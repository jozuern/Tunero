using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// A short window (a 1280 x 720 laptop screen): the fixed head of a list page (title, intro, the lines under the search
/// box) left room for two or three rows. Set <c>HeadFold.List="True"</c> on the page's scrolling list and
/// <c>HeadFold.Folds="True"</c> on the parts of the head that may give way: while the list is scrolled down they fold, as
/// if they had scrolled away with it, and back at the top of the list they are there again. The search box and the tabs
/// stay. Parts that fold must not bind their own Visibility (it is set here).
/// </summary>
public static class HeadFold
{
    /// <summary>The page's height (layout pixels) below which the head folds: an 800 px high window has 752 (title bar 48).</summary>
    internal const double ShortPage = 752;

    public static readonly DependencyProperty ListProperty = DependencyProperty.RegisterAttached("List", typeof(bool), typeof(HeadFold),
        new PropertyMetadata(false, OnListChanged));

    public static readonly DependencyProperty FoldsProperty = DependencyProperty.RegisterAttached("Folds", typeof(bool), typeof(HeadFold),
        new PropertyMetadata(false));

    public static bool GetList(DependencyObject d) => (bool)d.GetValue(ListProperty);
    public static void SetList(DependencyObject d, bool value) => d.SetValue(ListProperty, value);
    public static bool GetFolds(DependencyObject d) => (bool)d.GetValue(FoldsProperty);
    public static void SetFolds(DependencyObject d, bool value) => d.SetValue(FoldsProperty, value);

    private static void OnListChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement list || e.NewValue is not true) return;
        list.Loaded += (_, _) => Attach(list);
    }

    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("State", typeof(State), typeof(HeadFold));

    private sealed class State
    {
        public required ScrollViewer Viewer;
        public required FrameworkElement Page;
        public bool Folded;
        public List<FrameworkElement>? Parts;
    }

    private static void Attach(FrameworkElement list)
    {
        if (list.GetValue(StateProperty) is State) return;
        // The list's own scroll viewer, or the list is one (a page whose rows sit in a plain ScrollViewer).
        if ((list as ScrollViewer ?? Descendant<ScrollViewer>(list)) is not { } viewer || Ancestor<UserControl>(list) is not { } page) return;
        var state = new State { Viewer = viewer, Page = page };
        list.SetValue(StateProperty, state);
        viewer.ScrollChanged += (_, _) => Update(state);
        page.SizeChanged += (_, _) => Update(state);
        // Another tab replaces the list: its head is there again, not folded by a list that is no longer shown.
        list.Unloaded += (_, _) => Unfold(state);
    }

    /// <summary>
    /// Folds while the list is scrolled in a short page, unfolds at its top. It folds only when the list still scrolls
    /// with the head folded: otherwise the bigger list would scroll back to its top, unfold, and fold again.
    /// </summary>
    private static void Update(State s)
    {
        // Another tab is shown: its page may still change its size, but this list, scrolled as it was left, has no say.
        if (!s.Viewer.IsLoaded) return;
        var parts = s.Parts ??= Parts(s.Page);
        var short_ = s.Page.ActualHeight > 0 && s.Page.ActualHeight < ShortPage;
        bool fold;
        if (!short_ || s.Viewer.VerticalOffset <= 0) fold = false;
        else if (s.Folded) fold = true;
        else fold = s.Viewer.ScrollableHeight > parts.Sum(p => p.ActualHeight + p.Margin.Top + p.Margin.Bottom) + 1;
        if (fold == s.Folded) return;
        s.Folded = fold;
        foreach (var part in parts) part.Visibility = fold ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void Unfold(State s)
    {
        if (!s.Folded) return;
        s.Folded = false;
        foreach (var part in s.Parts ?? []) part.Visibility = Visibility.Visible;
    }

    /// <summary>The parts marked to fold, in the page's visual tree (the head is built when the page is).</summary>
    private static List<FrameworkElement> Parts(DependencyObject root)
    {
        var found = new List<FrameworkElement>();
        var stack = new Stack<DependencyObject>([root]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is FrameworkElement f && GetFolds(f))
            {
                found.Add(f);
                continue;
            }
            // The list's rows never hold a part of the head.
            if (GetList(node)) continue;
            for (var i = VisualTreeHelper.GetChildrenCount(node) - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(node, i));
        }
        return found;
    }

    private static T? Descendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) return hit;
            if (Descendant<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    private static T? Ancestor<T>(DependencyObject node) where T : DependencyObject
    {
        for (var p = VisualTreeHelper.GetParent(node); p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is T hit) return hit;
        return null;
    }
}
