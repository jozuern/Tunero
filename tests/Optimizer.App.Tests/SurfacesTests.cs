using System.Windows.Automation;
using Optimizer.App.Services;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>The tiles are buttons that say their texts themselves: their templates' texts do not reach a screen reader.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class SurfacesTests(RealWindow real)
{
    [Fact]
    public void ATileSaysItsTexts() => real.Run(() => new StatTile(), () =>
    {
        var number = new StatTile { Label = "Free space", Value = "120 GB", Note = "of 931 GB" };
        Assert.Equal(("Free space: 120 GB", "of 931 GB"), (AutomationProperties.GetName(number), AutomationProperties.GetHelpText(number)));
        number.Value = "119 GB";
        number.Note = null;
        Assert.Equal(("Free space: 119 GB", ""), (AutomationProperties.GetName(number), AutomationProperties.GetHelpText(number)));

        var way = new ChoiceTile { Title = "More privacy", Text = "Windows sends less.", Fact = "3 of 8 on" };
        Assert.Equal(("More privacy", "3 of 8 on. Windows sends less"), (AutomationProperties.GetName(way), AutomationProperties.GetHelpText(way)));
        way.IsChosen = true;
        Assert.Equal($"{Loc.Instance["Tile_Chosen"]}. 3 of 8 on. Windows sends less", AutomationProperties.GetHelpText(way));
        return Task.CompletedTask;
    });
}
