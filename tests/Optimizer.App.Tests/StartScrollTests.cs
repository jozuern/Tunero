using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Startup;
using static Optimizer.App.Tests.RealWindow;
using static Optimizer.App.Tests.StartTestRows;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App.Tests;

/// <summary>
/// The programs of Startup used the way people do, everything at once: scroll while a switch reads the list again, search,
/// filter, fold, open the details, change the window and the page, with the focus on a row all the while. Release 2.0.19 went out
/// with a table that broke within a minute of this, and every other test was green.
/// </summary>
[Collection(nameof(RealWindowCollection))]
public sealed class StartScrollTests(RealWindow real)
{
    // Always the same steps for a number. The table of 2.0.19 broke with 2 and with 4.
    [Theory]
    [InlineData(true, 2)]
    [InlineData(true, 4)]
    [InlineData(true, 5)]
    [InlineData(false, 2)]
    [InlineData(false, 4)]
    public void TheListStandsWhateverHappensWhileItScrolls(bool full, int seed)
    {
        using var fixture = new WindowFixture("input.mouseAccelOff");
        fixture.Settings.FullView = full;
        var errors = new List<string>();
        real.Run(fixture, async window =>
        {
            fixture.Vm.CurrentPage = Page.Startup;
            await Settle();
            await Until(() => !fixture.Vm.Startup.IsLoading, "the list");
            var on = Enumerable.Repeat(true, 72).ToArray();
            void Fill() => fixture.Vm.Startup.ShowRows(on.Select((enabled, i) => Row(
                Entry(i % 7 == 0 ? StartupKind.StartupFolder : StartupKind.RunKey, i % 5 == 0 ? $"Program {i:000} with a rather long name for a program" : $"Program {i:000}", enabled: enabled),
                i % 3 == 0 ? OfWindows : i % 4 == 0 ? Unsigned : Vendor)));
            (window.Width, window.Height) = (1435, 980);
            Fill();
            await Settle();
            var view = (FrameworkElement)window.GetService(PageRegistry.Of(Page.Startup).View)!;
            var model = fixture.Vm.Startup.Programs;
            var list = Headings.Under(view).OfType<ItemsControl>().First(l => l is TableList or ItemList && l.IsVisible && l.Items.Count > 8);
            var viewer = Headings.Under(list).OfType<ScrollViewer>().First();
            List<FrameworkElement> Rows() => [.. Headings.Under(list).OfType<FrameworkElement>().Where(r => r is ContentPresenter or TableRow && r.IsVisible && r.DataContext is StartLine && list.ItemContainerGenerator.IndexFromContainer(r) >= 0)];
            var random = new Random(seed);
            var steps = new List<string>();
            var dispatcher = Dispatcher.CurrentDispatcher;
            void Failed(object sender, DispatcherUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                errors.Add($"{e.Exception.GetType().Name} {e.Exception.StackTrace?.Split('\n').Skip(1).FirstOrDefault()?.Trim()} after {string.Join(", ", steps.TakeLast(12))}");
            }
            dispatcher.UnhandledException += Failed;
            try
            {
                for (var step = 0; step < 200 && errors.Count == 0; step++)
                {
                    var (notches, turn) = (random.Next(1, 9), random.Next(3) > 0 ? -120 : 120);
                    steps.Add($"wheel {notches * turn}");
                    for (var n = 0; n < notches; n++)
                        _ = dispatcher.BeginInvoke(() =>
                        {
                            if (list.IsVisible) viewer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, turn) { RoutedEvent = UIElement.MouseWheelEvent });
                        }, DispatcherPriority.Input);
                    var priority = random.Next(2) == 0 ? DispatcherPriority.Input : DispatcherPriority.Send;
                    void Do(string what, Action act)
                    {
                        steps.Add(what);
                        _ = dispatcher.BeginInvoke(act, priority);
                    }
                    void Switch(int at)
                    {
                        if (at < on.Length) on[at] = !on[at];
                        Fill();
                    }
                    switch (random.Next(26))
                    {
                        case 0: { var at = random.Next(on.Length); Do($"switch {at}", () => Switch(at)); break; }
                        case 1: Do("read again", Fill); break;
                        case 2: Do("fold", () => { if (model.Rows.OfType<StartGroup>().ToList() is { Count: > 0 } groups) model.GroupCommand.Execute(groups[random.Next(groups.Count)]); }); break;
                        case 3: Do("details", () => { if (model.Lines.Count > 0) model.OpenItem = model.OpenItem is null ? model.Lines[random.Next(model.Lines.Count)] : null; }); break;
                        case 4: Do("search", () => model.Search = model.Search.Length == 0 ? $"{random.Next(10)}" : ""); break;
                        case 5: Do("size", () => (window.Width, window.Height) = (random.Next(1000, 1900), random.Next(620, 1100))); break;
                        case 6: Do("page", () => fixture.Vm.CurrentPage = fixture.Vm.CurrentPage == Page.Startup ? Page.Overview : Page.Startup); break;
                        case 7: Do("end", viewer.ScrollToEnd); break;
                        case 8: Do("top", viewer.ScrollToTop); break;
                        case 9: Do("many more or fewer", () => { on = random.Next(2) == 0 ? on[..Math.Max(8, on.Length / 3)] : [.. on, .. Enumerable.Repeat(true, 60)]; Fill(); }); break;
                        case <= 13:
                            Do("focus", () =>
                            {
                                if (Rows() is not { Count: > 0 } rows) return;
                                var row = rows[random.Next(rows.Count)];
                                (Headings.Under(row).OfType<ButtonBase>().LastOrDefault(b => b.Focusable && b.IsVisible && b.IsEnabled) as UIElement ?? row).Focus();
                            });
                            break;
                        case <= 17: Do("switch the focused one", () => { if (Keyboard.FocusedElement is FrameworkElement { DataContext: StartLine line }) Switch(int.Parse(line.Name.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture)); }); break;
                        case <= 21: Do("a few more or fewer", () => { on = on.Length > 40 ? on[..^random.Next(1, 12)] : [.. on, .. Enumerable.Repeat(true, 40)]; Fill(); }); break;
                        case <= 23: Do("filter", () => { var chips = model.Chips.All.Where(c => c.IsShown).ToList(); model.Chips.Selected = chips[random.Next(chips.Count)]; }); break;
                    }
                    if (random.Next(3) == 0) await Settle();
                    else if (random.Next(3) == 0) await Task.Delay(random.Next(1, 30));
                    else await dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                }
                // And it still shows its rows, down to the last one.
                fixture.Vm.CurrentPage = Page.Startup;
                model.Search = "";
                model.Chips.Selected = model.Chips.All[0];
                on = Enumerable.Repeat(true, 72).ToArray();
                Fill();
                await Settle();
                viewer.ScrollToEnd();
                await Settle();
                if (errors.Count == 0) Assert.Contains(Rows(), r => ReferenceEquals(r.DataContext, list.Items.OfType<StartLine>().Last()));
            }
            finally
            {
                dispatcher.UnhandledException -= Failed;
            }
        });
        Assert.Empty(errors);
    }
}
