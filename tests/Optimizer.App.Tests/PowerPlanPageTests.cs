using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Tests;
using Page = Optimizer.App.ViewModels.Page;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>Power plan in the real window: the list, the values in the details pane, and both by keyboard.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class PowerPlanPageTests(RealWindow real)
{
    private static FrameworkElement View(MainWindow window, Page page) => (FrameworkElement)window.GetService(PageRegistry.Of(page).View)!;

    private static IEnumerable<T> Shown<T>(DependencyObject under) where T : FrameworkElement => Headings.Under(under).OfType<T>().Where(e => e.IsVisible);

    private sealed class Listener(List<string> problems) : TraceListener
    {
        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (message is not null && BindingMessages.Problem(message) is { } problem) problems.Add(problem);
        }
    }

    [Fact]
    public void AValueIsChangedInTheDetailsByKeyboard()
    {
        using var fixture = new WindowFixture("input.mouseAccelOff");
        var pc = fixture.App.Pc;
        pc.PowerSettings.Describes = true;
        var key = (pc.Power.Active, FakePowerSettings.Processor, FakePowerSettings.CheckTime);
        (pc.Power.Ac[key], pc.Power.Dc[key]) = (15, 30);
        fixture.Settings.FullView = true;
        real.Run(fixture, async window =>
        {
            var problems = new List<string>();
            using var listener = new Listener(problems);
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
            // As in the smoke run: a binding with a fallback is a warning, one without it an error.
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            try
            {
                var model = fixture.Vm.PowerPlan;
                fixture.Vm.CurrentPage = Page.PowerPlan;
                await Until(() => model.Rows.Count > 0, "the plan's settings");
                model.ShowHidden = true;
                await Settle();
                var table = Shown<TableList>(View(window, Page.PowerPlan)).Single();
                var row = model.Rows.OfType<PowerSettingRow>().Single(r => r.Setting.Info.Id == FakePowerSettings.CheckTime);
                var item = (ListBoxItem)table.ItemContainerGenerator.ContainerFromItem(row);
                item.Focus();
                await Press(Key.Enter);
                await Until(() => Shown<PowerSettingView>(window).Any(), "the values in the details");
                Assert.Same(row, fixture.Vm.SelectedItem);
                var view = Shown<PowerSettingView>(window).Single();
                // This PC has no battery: one side, a number with its range, and no list of choices.
                var box = Assert.Single(Shown<Wpf.Ui.Controls.TextBox>(view));
                Assert.Empty(Shown<ComboBox>(view));
                Assert.Equal("15", box.Text);

                box.Focus();
                box.SelectAll();
                await Type("99999");
                Assert.NotNull(row.Sides.Single().Error);
                await Press(Key.Enter);
                Assert.Equal(15u, pc.Power.Ac[key]);

                box.SelectAll();
                await Type("20");
                Assert.Null(row.Sides.Single().Error);
                await Press(Key.Enter);
                await fixture.Settled();
                await Until(() => row.Sides.Single().CanUndo, "the change with its undo");
                Assert.Equal((20u, 30u), (pc.Power.Ac[key], pc.Power.Dc[key]));
                // The keyboard stays with this value.
                Assert.True(Keyboard.FocusedElement is DependencyObject focus && RowFocus.IsWithin(focus, Shown<PowerSettingView>(window).Single()));

                // Another kind of row: its side is a list of choices.
                fixture.Vm.SelectedItem = model.Rows.OfType<PowerSettingRow>().Single(r => r.Setting.Info.Id == FakePowerSettings.Boost);
                await Settle();
                Assert.Single(Shown<ComboBox>(Shown<PowerSettingView>(window).Single()));
                // A row of another page has no values to set.
                fixture.Vm.SelectedItem = null;
                await Settle();
                Assert.Empty(Shown<PowerSettingView>(window));
            }
            finally
            {
                PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Distinct()));
        });
    }

    [Fact]
    public void DriverDelaysShowsItsResultAndEveryControlHasAName()
    {
        using var fixture = new WindowFixture("input.mouseAccelOff");
        fixture.Settings.FullView = true;
        real.Run(fixture, async window =>
        {
            fixture.Vm.CurrentPage = Page.DriverDelays;
            await Settle();
            var view = View(window, Page.DriverDelays);
            Assert.Empty(Shown<TableList>(view));
            fixture.Vm.Delays.ShowDemo();
            await Settle();
            Assert.Equal(fixture.Vm.Delays.Rows.Count, Shown<TableList>(view).Single().Items.Count);
            Assert.Single(Shown<HeroCard>(view));
            foreach (var control in Shown<Control>(view).Where(c => c is Button or ListBox or ComboBox or CheckBox))
                Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(control)?.GetName()), $"{control.GetType().Name} without a name");
        });
    }
}
