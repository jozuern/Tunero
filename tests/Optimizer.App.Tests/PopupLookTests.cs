using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Optimizer.App.Views;
using Wpf.Ui.Controls;
using static Optimizer.App.Tests.RealWindow;
using MenuItem = System.Windows.Controls.MenuItem;

namespace Optimizer.App.Tests;

/// <summary>
/// Menus and tips look like the rest of the app. In 2.0.19 they had the white look of old Windows in both themes: a style
/// with "BasedOn" the style of its own type, in the same dictionary, finds itself there and is based on nothing.
/// </summary>
[Collection(nameof(RealWindowCollection))]
public sealed class PopupLookTests(RealWindow real)
{
    /// <summary>A style of ours for a control that WPF-UI styles as well keeps what it does not set itself: at least the template.</summary>
    [Fact]
    public void NoStyleOfOursLosesTheLookOfItsControl() => real.Run(() => new Grid(), () =>
    {
        var own = Application.Current.Resources;
        // A style of our own for a symbol would lose WPF-UI's as well, if it had one.
        Assert.DoesNotContain(own.MergedDictionaries, d => d.Contains(typeof(SymbolIcon)));
        string[] bare = [.. own.Keys.OfType<Type>().Where(type => own.MergedDictionaries.Any(d => d.Contains(type)) && !HasTemplate((Style)own[type])).Select(type => type.Name)];
        Assert.Empty(bare);
        return Task.CompletedTask;
    });

    private static bool HasTemplate(Style? style) => style is not null
        && (style.Setters.Concat(style.Triggers.OfType<Trigger>().SelectMany(t => t.Setters)).OfType<Setter>().Any(s => s.Property == Control.TemplateProperty) || HasTemplate(style.BasedOn));

    [Fact]
    public void AMenuHasTheColorsOfTheThemeAndItsSymbolsInLine() => real.Run(() => new Grid(), async () =>
    {
        var page = (FrameworkElement)Application.Current.MainWindow!.Content;
        var menu = new ContextMenu { PlacementTarget = page };
        foreach (var (text, symbol) in new[] { ("Show the file", SymbolRegular.FolderOpen24), ("Search the web", SymbolRegular.Search24), ("Delete", SymbolRegular.Delete24) })
            menu.Items.Add(new MenuItem { Header = text, Icon = new SymbolIcon { Symbol = symbol } });
        menu.IsOpen = true;
        await Settle();
        try
        {
            Assert.Same(page.FindResource("ContextMenuBackground"), menu.Background);
            Assert.Same(page.FindResource("ContextMenuForeground"), menu.Foreground);
            Assert.Same(page.FindResource("PopupScale"), menu.LayoutTransform);
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.All(items, item =>
            {
                var (icon, text) = (Middle((FrameworkElement)item.Icon, menu), Middle(Headings.Under(item).OfType<System.Windows.Controls.TextBlock>().Single(t => t.Text == (string)item.Header), menu));
                // 1 px below the middle of the line: there the letters have theirs.
                Assert.InRange(icon.Y - text.Y, 0.4, 1.6);
                Assert.Equal(16, ((SymbolIcon)item.Icon).FontSize);
                Assert.Equal(Middle((FrameworkElement)items[0].Icon, menu).X, icon.X, 0.5);
            });
        }
        finally
        {
            menu.IsOpen = false;
        }
    });

    [Fact]
    public void ATipHasTheColorsOfTheTheme() => real.Run(() => new Grid(), async () =>
    {
        var page = (FrameworkElement)Application.Current.MainWindow!.Content;
        var tip = new ToolTip { Content = "What this means", PlacementTarget = page, IsOpen = true };
        await Settle();
        try
        {
            Assert.Same(page.FindResource("ToolTipBackground"), tip.Background);
            Assert.Same(page.FindResource("ToolTipForeground"), tip.Foreground);
            Assert.Same(page.FindResource("PopupScale"), tip.LayoutTransform);
        }
        finally
        {
            tip.IsOpen = false;
        }
    });

    private static Point Middle(FrameworkElement part, Visual of) => part.TransformToAncestor(of).Transform(new Point(part.ActualWidth / 2, part.ActualHeight / 2));
}
