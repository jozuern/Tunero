using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Startup;
using static Optimizer.App.Tests.RealWindow;
using static Optimizer.App.Tests.StartTestRows;
using Page = Optimizer.App.ViewModels.Page;
using TableRow = Optimizer.App.Views.TableRow;

namespace Optimizer.App.Tests;

/// <summary>The pages of the place Startup in the real window: which view shows what, the columns that give way, the keys and the menu of a row.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class StartPageViewTests(RealWindow real)
{
    private void Open(bool full, Func<MainWindow, WindowFixture, Task> test, params StartupRow[] more)
    {
        using var fixture = new WindowFixture("input.mouseAccelOff");
        fixture.Settings.FullView = full;
        real.Run(fixture, async window =>
        {
            fixture.Vm.CurrentPage = Page.Startup;
            await Settle();
            await Until(() => !fixture.Vm.Startup.IsLoading, "the list");
            fixture.Vm.Startup.ShowRows([
                Row(Entry(StartupKind.RunKey, "Discord"), Vendor, Known, now: new(Running: true, Impact: StartImpact.Large)),
                Row(Entry(StartupKind.RunKey, "Steam with a rather long name for a program"), Unsigned),
                Row(Entry(StartupKind.LogonTask, "Updater", enabled: false), Vendor),
                Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), Vendor),
                .. more,
            ]);
            await Settle();
            await test(window, fixture);
        });
    }

    /// <summary>A program the catalog describes, one that can be off.</summary>
    private static StartupProgram Known => new() { Id = "test", Name = "Discord", File = "Discord.exe", Advice = StartupAdvice.CanBeOff, WhatEn = "Chat.", WhatDe = "Chat.", OffEn = "You are offline.", OffDe = "Du bist offline." };

    private static FrameworkElement View(MainWindow window) => (FrameworkElement)window.GetService(PageRegistry.Of(Page.Startup).View)!;

    private static IEnumerable<T> Shown<T>(DependencyObject under) where T : FrameworkElement => Headings.Under(under).OfType<T>().Where(e => e.IsVisible);

    private static TableRow RowOf(MainWindow window, string name) => Shown<TableRow>(View(window)).Single(r => r.DataContext is StartLine l && l.Name == name);

    [Fact]
    public void TheSimpleViewHasAListAndTheFullViewATable() => Open(full: false, async (window, fixture) =>
    {
        var view = View(window);
        Assert.Single(Shown<StartPrograms>(view));
        Assert.Empty(Shown<StartSection>(view));
        // Each switch says which program it is for.
        var switches = Shown<Wpf.Ui.Controls.ToggleSwitch>(view).Select(s => new { s, Name = UIElementAutomationPeer.CreatePeerForElement(s).GetName() }).ToList();
        Assert.Equal(["Discord", "Steam with a rather long name for a program", "Updater"], switches.Select(s => ((StartLine)s.s.DataContext).Name));
        Assert.All(switches, s => Assert.Contains(((StartLine)s.s.DataContext).Name, s.Name, StringComparison.Ordinal));
        var texts = Shown<System.Windows.Controls.TextBlock>(view).Select(t => t.Text).ToList();
        Assert.Contains(Loc.Instance.Format("Start_ImpactLine", Loc.Instance["Impact_Large"]), texts);
        Assert.Contains(Loc.Instance["Start_MakerUnknown"], texts);
        Assert.DoesNotContain(Loc.Instance["Startup_TagUnsigned"], texts);
        Assert.Single(texts, t => t == Loc.Instance["Startup_AdviceCanBeOff"]);

        fixture.Vm.FullView = true;
        await Settle();
        Assert.Empty(Shown<StartPrograms>(view));
        Assert.Single(Shown<StartSection>(view));
        Assert.Equal(3, Shown<TableRow>(view).Count());
        Assert.Single(Shown<System.Windows.Controls.TextBlock>(RowOf(window, "Discord")), t => t.Text == Loc.Instance["Startup_AdviceCanBeOff"]);
    });

    /// <summary>A narrow page keeps the name, the impact and the switch; the rest comes with the room for it, and the heads stand over their columns.</summary>
    [Fact]
    public void ColumnsGiveWayOnANarrowPage() => Open(full: true, async (window, _) =>
    {
        var view = View(window);
        string[] Heads() => [.. Shown<SortHead>(view).Select(h => h.Key)];
        window.Width = 1040;
        await StandsStill(view);
        var narrow = Heads();
        Assert.Contains("Name", narrow);
        Assert.Contains("On", narrow);
        Assert.DoesNotContain("Signature", narrow);
        window.Width = 2200;
        await StandsStill(view);
        var wide = Heads();
        Assert.Equal(["Name", "About", "Publisher", "State", "Start", "Impact", "Signature", "On"], wide);
        // With more rows than fit: the scroll bar takes its width from the heads as well.
        foreach (var width in new[] { 1040.0, 1300, 1600, 2200 })
        {
            window.Width = width;
            await StandsStill(view);
            Assert.Contains(Shown<System.Windows.Controls.Primitives.ScrollBar>(view), b => b.Orientation == Orientation.Vertical);
            var row = RowOf(window, "Discord");
            var name = Shown<System.Windows.Controls.TextBlock>(row).Single(t => t.Text == "Discord");
            Assert.Equal(name.TranslatePoint(new Point(), view).X, HeadText("Name").TranslatePoint(new Point(), view).X, 2.0);
            var flip = Shown<Wpf.Ui.Controls.ToggleSwitch>(row).Single();
            Assert.Equal(flip.TranslatePoint(new Point(), view).X, HeadText("On").TranslatePoint(new Point(), view).X, 2.0);
            // The icon stands in the middle of its row, as the name does.
            var icon = Shown<ProgramIcon>(row).Single();
            Assert.Equal(Middle(name), Middle(icon), 1.5);
            // The long name has room to be read.
            Assert.True(Shown<System.Windows.Controls.TextBlock>(RowOf(window, "Steam with a rather long name for a program")).First(t => t.Text.StartsWith("Steam", StringComparison.Ordinal)).ActualWidth > 120, $"{width}");
        }

        double Middle(FrameworkElement e) => e.TranslatePoint(new Point(0, e.ActualHeight / 2), view).Y;
        System.Windows.Controls.TextBlock HeadText(string key) => Shown<System.Windows.Controls.TextBlock>(Shown<SortHead>(view).Single(h => h.Key == key)).First();
    }, [.. Enumerable.Range(1, 40).Select(i => Row(Entry(StartupKind.RunKey, $"Tool {i}"), Vendor))]);

    /// <summary>A usual name with its tag can be read as a whole at the usual widths of the window: what the program does gives way first.</summary>
    [Fact]
    public void AUsualNameIsNotCutOff() => Open(full: true, async (window, _) =>
    {
        foreach (var width in new[] { 1300.0, 1440, 1600, 1920 })
        {
            window.Width = width;
            await StandsStill(View(window));
            foreach (var name in new[] { "Microsoft Edge Update", "NVIDIA GeForce Experience" })
            {
                var text = Shown<System.Windows.Controls.TextBlock>(RowOf(window, name)).First(t => t.Text == name);
                var whole = new System.Windows.Controls.TextBlock { Text = name, FontSize = text.FontSize, FontFamily = text.FontFamily, FontWeight = text.FontWeight };
                whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(text.ActualWidth >= whole.DesiredSize.Width - 1, $"{name} at {width}: {text.ActualWidth:0} of {whole.DesiredSize.Width:0}");
            }
        }
    }, Row(Entry(StartupKind.RunKey, "Microsoft Edge Update"), Vendor, Known), Row(Entry(StartupKind.RunKey, "NVIDIA GeForce Experience"), Vendor, Known));

    /// <summary>The simple list has its left edge where the page has it, and nothing of a card is cut off on the right.</summary>
    [Fact]
    public void TheSimpleListFitsThePage() => Open(full: false, async (window, _) =>
    {
        var view = View(window);
        foreach (var width in new[] { 1040.0, 1440, 2200 })
        {
            window.Width = width;
            await StandsStill(view);
            var title = Shown<System.Windows.Controls.TextBlock>(view).First(t => t.Text == Loc.Instance["Startup_Title"]).TranslatePoint(new Point(), view).X;
            var card = Shown<Wpf.Ui.Controls.Card>(view).First();
            Assert.Equal(title, card.TranslatePoint(new Point(), view).X, 2.0);
            Assert.Equal(title, Shown<Wpf.Ui.Controls.TextBox>(view).First().TranslatePoint(new Point(), view).X, 2.0);
            var list = Shown<ScrollViewer>(view).First(s => Headings.Under(s).Contains(card));
            Assert.True(card.TranslatePoint(new Point(card.ActualWidth, 0), list).X <= list.ViewportWidth, $"{width}");
            var more = Shown<Wpf.Ui.Controls.Button>(card).Last();
            Assert.True(more.TranslatePoint(new Point(more.ActualWidth, 0), card).X <= card.ActualWidth, $"{width}");
        }
    }, [.. Enumerable.Range(1, 40).Select(i => Row(Entry(StartupKind.RunKey, $"Tool {i}"), Vendor))]);

    [Fact]
    public void ARowWorksByKeyboard() => Open(full: true, async (window, fixture) =>
    {
        var table = fixture.Vm.Startup.Programs;
        RowOf(window, "Discord").Focus();
        await Press(Key.Space);
        Assert.True(table.Named("Discord").IsPicked);
        // The bar for the ticked rows stands under the table, with its buttons.
        Assert.Contains(Shown<Wpf.Ui.Controls.Button>(View(window)), b => Equals(b.Content, Loc.Instance["Start_TurnOff"]));
        await Press(Key.A, ModifierKeys.Control);
        Assert.Equal(3, table.Picks.Count);
        await Press(Key.Enter);
        await Until(() => fixture.Vm.SelectedItem is StartDetails, "the details");
        Assert.Equal("Discord", fixture.Vm.SelectedItem!.Title);
        // They have what the row's menu has, as buttons with a name.
        var buttons = Shown<Wpf.Ui.Controls.HyperlinkButton>(window).Where(b => b.DataContext is StartAction).ToList();
        Assert.Equal(table.Named("Discord").Actions.Select(a => a.Label), buttons.Select(b => AutomationProperties.GetName(b)));
    });

    [Fact]
    public void TheMenuOfARowHasWhatItCanDo() => Open(full: true, (window, fixture) =>
    {
        var line = fixture.Vm.Startup.Programs.Named("Discord");
        var items = StartMenu.Of(line).Items.OfType<System.Windows.Controls.MenuItem>().ToList();
        Assert.Equal(line.Actions.Select(a => (a.Text, a.Label, a.Command)), items.Select(i => ((string)i.Header, AutomationProperties.GetName(i), i.Command)));
        // The simple list: no registry and no key to get first, but what everybody understands.
        string[] plain = [.. StartMenu.Of(line, simple: true).Items.OfType<System.Windows.Controls.MenuItem>().Select(i => (string)i.Header)];
        Assert.Equal([Loc.Instance["Startup_ShowFile"], Loc.Instance["Startup_CopyLocation"], Loc.Instance["Startup_SearchWeb"], Loc.Instance["Startup_Delete"]], plain);
        var more = Shown<Wpf.Ui.Controls.Button>(RowOf(window, "Discord")).Single();
        Assert.Equal(line.MoreLabel, AutomationProperties.GetName(more));
        return Task.CompletedTask;
    });
}
