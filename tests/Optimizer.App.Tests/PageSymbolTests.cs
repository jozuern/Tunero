using System.Windows;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Wpf.Ui.Controls;
using static Optimizer.App.Tests.RealWindow;
using Button = Wpf.Ui.Controls.Button;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App.Tests;

/// <summary>
/// A button with nothing but a symbol is an empty box when the symbol does not arrive. A binding in <c>ui:Button.Icon</c> that
/// looks for an ancestor finds none while its page is built out of sight, and does not look again: only a page the app starts
/// with has the symbol then, as in every picture. So each page is opened here as people open it, after the start.
/// </summary>
[Collection(nameof(RealWindowCollection))]
public sealed class PageSymbolTests(RealWindow real)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EverySymbolOnAPageIsThere(bool full)
    {
        using var fixture = new WindowFixture("gpu.gameMode", "explorer.fileExtensions", "input.mouseAccelOff");
        fixture.Settings.FullView = full;
        real.Run(fixture, async window =>
        {
            // As in the app a few seconds after the start.
            await window.BuildPagesAheadAsync(Settle);
            var empty = new List<string>();
            foreach (var page in Enum.GetValues<Page>())
            {
                fixture.Vm.CurrentPage = page;
                await Settle();
                foreach (var button in Headings.Under(window.Area).OfType<Button>().Where(b => b.IsVisible))
                    if (button.Icon is SymbolIcon { Symbol: SymbolRegular.Empty }) empty.Add($"{page}: {button.Content ?? button.ToolTip}");
            }
            Assert.Empty(empty.Distinct());
        });
    }
}
