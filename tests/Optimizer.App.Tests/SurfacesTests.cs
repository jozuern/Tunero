using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.Views;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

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

    /// <summary>
    /// The card is as high as what it says: without a note there is no empty line under the text. Its button stands at the end, and
    /// under the text where the card is narrow; the focus can go to its sentence.
    /// </summary>
    [Fact]
    public void TheCardFitsWhatItSays()
    {
        HeroCard? card = null;
        var (host, button) = ((StackPanel?)null, (Button?)null);
        real.Run(() =>
        {
            button = new Button { Content = "Improve 3 settings" };
            card = new HeroCard { Symbol = SymbolRegular.Warning24, Title = "2 things need you.", Text = "The list below says what to do.", Action = button };
            return host = new StackPanel { Width = 860, Children = { card } };
        }, async () =>
        {
            Point At() => button!.TransformToAncestor(card!).Transform(new Point(0, 0));
            // The picture's plate and the card's insets.
            var height = card!.ActualHeight;
            Assert.Equal(64 + 2 * 24 + 2, height, 4.0);
            Assert.True(At().X > 600, $"{At()}");

            card.Content = "Reading: drives";
            await RealWindow.Settle();
            Assert.True(card.ActualHeight > height);
            card.Content = null;
            await RealWindow.Settle();
            Assert.Equal(height, card.ActualHeight);

            host!.Width = 500;
            await RealWindow.Settle();
            Assert.True(At().X < 200 && At().Y > 80, $"{At()}");
            // A button that is not offered leaves no gap where it would stand.
            button!.Visibility = Visibility.Collapsed;
            await RealWindow.Settle();
            Assert.Equal(height, card.ActualHeight);
            Assert.True(card.FocusTitle());
            Assert.Equal("2 things need you.", (Keyboard.FocusedElement as TextBlock)?.Text);
        });
    }
}
