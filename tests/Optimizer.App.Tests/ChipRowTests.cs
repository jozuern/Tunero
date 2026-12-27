using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Tests;

[Collection(nameof(RealWindowCollection))]
public sealed class ChipRowTests(RealWindow real)
{
    [Fact]
    public void OneIsAlwaysChosenAndTheListIsToldOnce()
    {
        var told = 0;
        var chips = new ChipRow(["all", "notSet", "changed"], () => told++);
        Assert.Equal("all", chips.Key);
        chips.Selected = null;
        Assert.Equal(("all", 0), (chips.Key, told));
        chips.Key = "changed";
        chips.Key = "changed";
        Assert.Equal(("changed", 1), (chips.Key, told));
    }

    [Fact]
    public void AFilterThatLeavesNothingGoesUnlessItIsChosen()
    {
        var chips = new ChipRow(["all", "changed"], () => { });
        chips.Show("all", "All", 0, hideEmpty: true);
        chips.Show("changed", "Changed by me", 0, hideEmpty: true);
        Assert.Equal((true, false), (chips["all"].IsShown, chips["changed"].IsShown));
        chips.Show("changed", "Changed by me", 3, hideEmpty: true);
        Assert.Equal((true, "Changed by me, 3"), (chips["changed"].IsShown, chips["changed"].ToString()));
    }

    /// <summary>In the window: a click on a chip chooses it, and the words a screen reader gets have the number.</summary>
    [Fact]
    public void TheRowInTheWindow()
    {
        var chips = new ChipRow(["all", "notSet"], () => { });
        chips.Show("all", "All", 224);
        chips.Show("notSet", "Not set", 181);
        ListBox list = null!;
        real.Run(() =>
        {
            list = new ListBox { Style = (Style)Application.Current.FindResource("ChipList"), ItemsSource = chips.All };
            list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(ChipRow.Selected)) { Source = chips });
            return list;
        }, () =>
        {
            Assert.Same(chips["all"], list.SelectedItem);
            list.SelectedIndex = 1;
            Assert.Equal("notSet", chips.Key);
            var items = UIElementAutomationPeer.CreatePeerForElement(list).GetChildren();
            Assert.Equal(["All, 224", "Not set, 181"], items.Select(i => i.GetName()));
            chips.Show("notSet", "Not set", 180);
            Assert.Equal("Not set, 180", items[1].GetName());
            Assert.True(((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1)).ActualHeight >= 32);
            return Task.CompletedTask;
        });
    }
}
