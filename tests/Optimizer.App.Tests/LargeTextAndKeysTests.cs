using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Tweaks;
using static Optimizer.App.Tests.RealWindow;
using Page = Optimizer.App.ViewModels.Page;
using TableRow = Optimizer.App.Views.TableRow;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Optimizer.App.Tests;

/// <summary>What somebody meets who works without a mouse and with large text, in the real window: each of these went wrong for a tester.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class LargeTextAndKeysTests(RealWindow real)
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Extensions = "explorer.fileExtensions", Menu = "explorer.classicContextMenu";

    private void Open(bool full, Func<MainWindow, WindowFixture, Task> test)
    {
        using var fixture = new WindowFixture(Mouse, GameMode, Extensions, Menu);
        fixture.Settings.FullView = full;
        real.Run(fixture, window => test(window, fixture));
    }

    private static DependencyObject? Focus => Keyboard.FocusedElement as DependencyObject;

    private static FrameworkElement View(MainWindow window, Page page) => (FrameworkElement)window.GetService(PageRegistry.Of(page).View)!;

    private static IEnumerable<T> Shown<T>(DependencyObject under) => Headings.Under(under).OfType<T>();

    // ---- texts behind a button ----

    /// <summary>
    /// The keyboard focus opens the tip as the pointer does. Enter closed it then, and there was no other way to read it: now
    /// Enter keeps it open until Escape.
    /// </summary>
    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void TheKeyboardKeepsATipOpen(Key key)
    {
        Wpf.Ui.Controls.Button info = null!;
        real.Run(() =>
        {
            info = new Wpf.Ui.Controls.Button();
            InfoTip.SetText(info, "The rest of the intro.");
            return new StackPanel { Children = { info, new Button { Content = "Next" } } };
        }, async () =>
        {
            var tip = (ToolTip)info.ToolTip;
            info.Focus();
            tip.PlacementTarget = info;
            tip.IsOpen = true;   // as WPF does a moment after the focus came
            await Settle();
            await Press(key);
            Assert.True(tip.IsOpen);
            await Press(key);
            Assert.False(tip.IsOpen);
            await Press(key);
            Assert.True(tip.IsOpen);
            await Press(Key.Escape);
            Assert.False(tip.IsOpen);
            await Press(key);
            await Press(Key.Tab);
            Assert.False(tip.IsOpen);
        });
    }

    /// <summary>Tips and menus open in windows of their own, which the size of the page did not reach: 12 pixels beside text of 150 %.</summary>
    [Fact]
    public void TipsAndMenusHaveTheSizeOfTheText()
    {
        Button button = null!;
        var before = TextScale.Factor;
        real.Run(() => button = new Button { Content = "More", ToolTip = new ToolTip { Content = "What it does" }, ContextMenu = new ContextMenu { Items = { new MenuItem { Header = "Copy" } } } }, async () =>
        {
            try
            {
                foreach (var size in new[] { 1.5, 1.0 })
                {
                    TextScale.Set(size);
                    var tip = (ToolTip)button.ToolTip;
                    tip.PlacementTarget = button.ContextMenu!.PlacementTarget = button;
                    foreach (var popup in new Control[] { tip, button.ContextMenu })
                    {
                        void Show(bool open) => popup.SetCurrentValue(popup is ToolTip ? ToolTip.IsOpenProperty : ContextMenu.IsOpenProperty, open);
                        Show(true);
                        await Settle();
                        var text = Shown<TextBlock>(popup).First();
                        var drawn = text.TransformToAncestor(Top(popup)).TransformBounds(new Rect(0, 0, 100, 100));
                        Assert.Equal(size * 100, drawn.Width, 1.0);
                        Show(false);
                        await Settle();
                    }
                }
            }
            finally
            {
                TextScale.Set(before);
            }
        });

        static Visual Top(DependencyObject e)
        {
            while (VisualTreeHelper.GetParent(e) is { } parent) e = parent;
            return (Visual)e;
        }
    }

    // ---- where the focus goes ----

    /// <summary>Right of the last button of the page there is nothing: the arrow key went into the navigation, to whatever stood at that height.</summary>
    [Fact]
    public void AnArrowKeyStaysOnThePage() => Open(full: true, async (window, fixture) =>
    {
        fixture.Vm.CurrentPage = Page.Changes;
        await Settle();
        var info = Shown<Wpf.Ui.Controls.Button>(window.Area).First(b => InfoTip.GetText(b) is { Length: > 0 } && b.IsVisible);
        foreach (var key in new[] { Key.Right, Key.Left, Key.Down, Key.Up })
        {
            info.Focus();
            await Press(key);
            Assert.Equal(MainWindow.WindowPart.Page, window.PartOf(Focus));
        }
    });

    /// <summary>Ctrl with a number twice: the title kept the focus and the name of the first place's tab.</summary>
    [Fact]
    public void ThePlacesTitleNamesItsOwnTab() => Open(full: true, async (window, fixture) =>
    {
        var places = fixture.Vm.ShownPlaces.Select((p, i) => (p, i)).Where(x => x.p.Sections.Count > 1).Take(2).ToList();
        foreach (var (_, index) in places)
        {
            window.GoToPlace(index);
            await Settle();
            Assert.Same(window.PageStart, Focus);
            Assert.Equal(fixture.Vm.CurrentSection.Name, AutomationProperties.GetHelpText(window.PageStart!));
        }
        window.SearchBox.Focus();
        Assert.Equal("", AutomationProperties.GetHelpText(window.PageStart!));
    });

    /// <summary>
    /// The window with the result stays open while the rows are built again, so nobody was on the row at that moment: closed, it
    /// left the focus at the page's title, twelve Tabs from the row.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void AfterTheResultWindowTheRowHasTheFocusAgain(bool full, bool cancelledBefore) => Open(full, async (window, fixture) =>
    {
        // In the simple view the set for games is open, which has it too.
        fixture.Vm.CurrentPage = Page.Tweaks;
        if (full) fixture.Vm.OpenAllTweakGroupsCommand.Execute(null);
        await Settle();
        Wpf.Ui.Controls.ToggleSwitch Switch() => Shown<Wpf.Ui.Controls.ToggleSwitch>(View(window, Page.Tweaks)).Single(s => RowFocus.KeyOf(s.DataContext)?.EndsWith(Mouse, StringComparison.Ordinal) == true);
        await Until(() => Shown<Wpf.Ui.Controls.ToggleSwitch>(View(window, Page.Tweaks)).Any(), "the switches");
        Window? sheet = null;
        var cancel = cancelledBefore;
        fixture.App.Dialogs.Confirming = _ =>
        {
            sheet = new Window { Owner = window, Width = 300, Height = 200, Content = new Button { Content = "Done" } };
            sheet.Show();
            sheet.Activate();
            if (!cancel) return new ConfirmResult(false);
            Close(sheet);
            return null;
        };
        Switch().Focus();
        if (cancelledBefore)
        {
            await Press(Key.Space);
            // The switch is off until the cancelled change is over, and only then has the focus again: an idle window is not enough.
            await Until(() => sheet is not null, "the question");
            await fixture.Settled();
            await Settle();
            Assert.Same(Switch(), Focus);
            cancel = false;
        }
        await Press(Key.Space);
        await Until(() => fixture.App.Services.Store.Exists(Mouse), "the change");
        await fixture.Settled();
        await Settle();
        ((Button)sheet!.Content).Focus();
        Close(sheet);
        await Settle();
        Assert.Same(Switch(), Focus);

        // Windows makes the owner the active window again. On the hidden desktop of the tests it leaves that out while somebody
        // works at this PC, so it is done here.
        void Close(Window dialog)
        {
            dialog.Close();
            SetActiveWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle);
        }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetActiveWindow(IntPtr window);
}
