using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>
/// What the mouse wheel does over a drop-down and over a list inside a scrolling page, and when a page's head folds. The
/// parts are laid out in a window that is never shown (without WS_VISIBLE), so nothing appears on the desktop.
/// </summary>
public sealed class WheelAndFoldTests
{
    private const int Notch = -Mouse.MouseWheelDeltaForOneLine;

    private static readonly Lazy<bool> Registered = new(() =>
    {
        ComboBoxWheel.Register();
        return true;
    });

    /// <summary>Lays <paramref name="content"/> out at this size and runs the test on its thread.</summary>
    private static void Host(double height, Func<FrameworkElement> content, Action<FrameworkElement, Action> test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var root = content();
                (root.Width, root.Height) = (400, height);
                using var source = new HwndSource(new HwndSourceParameters("test") { WindowStyle = 0, Width = 400, Height = (int)height }) { RootVisual = root };
                void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => root.UpdateLayout(), DispatcherPriority.ApplicationIdle);
                Settle();
                test(root, Settle);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }

    /// <summary>One notch down as WPF sends it: the tunneling event first, the bubbling one only when nobody took it.</summary>
    private static bool Wheel(UIElement over)
    {
        var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, Notch) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        over.RaiseEvent(preview);
        if (preview.Handled) return true;
        over.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, Notch) { RoutedEvent = UIElement.MouseWheelEvent });
        return false;
    }

    /// <summary>
    /// The wheel over a closed drop-down scrolls the page: WPF's ComboBox took the next entry instead, so reading on after
    /// choosing a profile changed the profile with every notch and saved it.
    /// </summary>
    [Fact]
    public void TheWheelOverAClosedDropDownScrollsThePage()
    {
        _ = Registered.Value;
        Host(300, () =>
        {
            var panel = new StackPanel();
            panel.Children.Add(new ComboBox { ItemsSource = new[] { "One", "Two", "Three" }, SelectedIndex = 0 });
            panel.Children.Add(new Border { Height = 2000 });
            return new ScrollViewer { Content = panel };
        }, (root, settle) =>
        {
            var page = (ScrollViewer)root;
            var box = (ComboBox)((StackPanel)page.Content).Children[0];
            Assert.True(Wheel(box));
            settle();
            Assert.Equal(0, box.SelectedIndex);
            Assert.True(page.VerticalOffset > 0);
        });
    }

    /// <summary>
    /// A ScrollViewer inside a scrolling page (Left behind on Remove apps) passes the wheel on at its end, also when it is the
    /// element marked itself and not a list around one: it held the wheel, and the buttons below stayed out of view.
    /// </summary>
    [Theory]
    [InlineData(40, true)]
    [InlineData(900, false)]
    public void AnInnerScrollViewerPassesTheWheelOnAtItsEnd(double innerHeight, bool pageScrolls) => Host(300, () =>
    {
        var inner = new ScrollViewer { MaxHeight = 200, Content = new Border { Height = innerHeight } };
        ScrollChain.SetEnabled(inner, true);
        var panel = new StackPanel();
        panel.Children.Add(inner);
        panel.Children.Add(new Border { Height = 2000 });
        return new ScrollViewer { Content = panel };
    }, (root, settle) =>
    {
        var page = (ScrollViewer)root;
        var inner = (ScrollViewer)((StackPanel)page.Content).Children[0];
        Wheel((Border)inner.Content);
        settle();
        Assert.Equal(pageScrolls, page.VerticalOffset > 0);
        Assert.Equal(!pageScrolls, inner.VerticalOffset > 0);
        inner.ScrollToEnd();
        settle();
        Wheel((Border)inner.Content);
        settle();
        Assert.True(page.VerticalOffset > 0);
    });

    /// <summary>
    /// The last card of a list keeps the page's bottom padding, inside what scrolls: outside the list it cut the last card in
    /// view through its text above an empty strip. It moves on when the list grows and leaves no gap behind.
    /// </summary>
    [Fact]
    public void OnlyTheLastItemHasRoomAfterIt() => Host(300, () =>
    {
        var row = new FrameworkElementFactory(typeof(Border));
        row.SetValue(FrameworkElement.HeightProperty, 100.0);
        var list = new ItemList
        {
            ItemTemplate = new DataTemplate { VisualTree = row },
            ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel))),
            ItemsSource = new System.Collections.ObjectModel.ObservableCollection<object>(Enumerable.Range(0, 10).Select(_ => new object())),
        };
        var viewer = new FrameworkElementFactory(typeof(ScrollViewer));
        viewer.SetValue(ScrollViewer.CanContentScrollProperty, true);
        viewer.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        list.Template = new ControlTemplate(typeof(ItemList)) { VisualTree = viewer };
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        ItemList.SetEndSpace(list, 24);
        return list;
    }, (root, settle) =>
    {
        var list = (ItemList)root;
        var items = (System.Collections.ObjectModel.ObservableCollection<object>)list.ItemsSource;
        var viewer = (ScrollViewer)System.Windows.Media.VisualTreeHelper.GetChild(list, 0);
        double[] Rooms() => Enumerable.Range(0, items.Count).Select(i => list.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement c ? c.Margin.Bottom : 0).ToArray();
        void End()
        {
            // Twice: the panel knows the real heights only once the last rows are built.
            for (var i = 0; i < 2; i++)
            {
                viewer.ScrollToEnd();
                settle();
            }
        }

        Assert.All(Rooms(), r => Assert.Equal(0, r));
        End();
        Assert.Equal([.. new double[9], 24], Rooms());
        // Scrolled to the end, the last card is whole and the room is below it.
        var last = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(9);
        Assert.Equal(300 - 24, last.TranslatePoint(new Point(0, 100), viewer).Y, 1);

        items.Add(new object());
        End();
        Assert.Equal([.. new double[10], 24], Rooms());
        items.RemoveAt(10);
        settle();
        Assert.Equal([.. new double[9], 24], Rooms());

        // Scrolled away, the container serves another row, without the room.
        viewer.ScrollToHome();
        settle();
        Assert.All(Rooms().SkipLast(1), r => Assert.Equal(0, r));
    });

    /// <summary>
    /// The head folds for the list that is shown. Remove apps, scrolled down, then the tab Installed programs: a window resize
    /// folded title and Refresh for the hidden list, and nothing on the open tab brought them back.
    /// </summary>
    [Fact]
    public void AHiddenListDoesNotFoldTheHead() => Host(500, () =>
    {
        var head = new Border { Height = 100 };
        HeadFold.SetFolds(head, true);
        var list = new ScrollViewer { Content = new Border { Height = 3000 } };
        HeadFold.SetList(list, true);
        var grid = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        grid.Children.Add(head);
        grid.Children.Add(new Border { Child = list });
        return new UserControl { Content = grid };
    }, (root, settle) =>
    {
        var parts = ((DockPanel)((UserControl)root).Content).Children;
        var (head, tab) = ((Border)parts[0], (Border)parts[1]);
        var list = (ScrollViewer)tab.Child;
        list.ScrollToVerticalOffset(600);
        settle();
        Assert.Equal(Visibility.Collapsed, head.Visibility);

        // The other tab: the list goes, scrolled as it is, and the head is back.
        tab.Child = null;
        settle();
        Assert.Equal(Visibility.Visible, head.Visibility);
        root.Height = 480;
        settle();
        Assert.Equal(Visibility.Visible, head.Visibility);

        // Back on its tab the list folds the head again.
        tab.Child = list;
        settle();
        list.ScrollToVerticalOffset(700);
        settle();
        Assert.Equal(Visibility.Collapsed, head.Visibility);
    });
}
