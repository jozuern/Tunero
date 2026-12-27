using Optimizer.App.Services;
using Optimizer.App.ViewModels;

using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The details pane has two names for a tweak or a check: in the simple view the everyday words lead and say what somebody
/// will notice, in the full view the exact name. The other one stands under it.
/// </summary>
[Collection(nameof(RealWindowCollection))]
public sealed class PaneNameTests(RealWindow real)
{
    private const string Mouse = "input.mouseAccelOff";

    [Fact]
    public void EachViewStartsWithItsOwnName()
    {
        using var fixture = new WindowFixture(Mouse, "gpu.gameMode");
        real.Run(fixture, async window =>
        {
            var vm = fixture.Vm;
            var lang = Loc.Instance.Language;
            var (exact, plain) = (vm.Runner.Title(TweakCatalog.Current.Get(Mouse)!), PlainTexts.Of(Mouse, lang)!);
            vm.FullView = false;
            vm.ShowTweakCommand.Execute(Mouse);
            await RealWindow.Settle();
            Assert.Equal((plain.Title, exact, plain.Notice), (window.DetailsTitle.Text, window.DetailsOtherName.Text, window.DetailsNotice.Text));
            Assert.True(window.DetailsOtherName.IsVisible && window.DetailsNotice.IsVisible);

            vm.FullView = true;
            await RealWindow.Settle();
            Assert.Equal((exact, plain.Title), (window.DetailsTitle.Text, window.DetailsOtherName.Text));
            Assert.True(window.DetailsOtherName.IsVisible);
            Assert.False(window.DetailsNotice.IsVisible);
        });
    }

    /// <summary>"Your monitor runs slower than it can" is no name for a check that found nothing, or could not read.</summary>
    [Theory]
    [InlineData(FindingStatus.Problem, true)]
    [InlineData(FindingStatus.Ok, false)]
    [InlineData(FindingStatus.Unknown, false)]
    public void ACheckHasItsEverydayNameOnlyWhenItFoundSomething(FindingStatus status, bool everyday)
    {
        var row = new FindingItemViewModel(new Finding { Id = "F1.refresh", Kind = FindingKind.Finding, Status = status, Impact = 4 }, "en");
        var name = PaneName.Of(row, fullView: false, "en");
        Assert.Equal(everyday ? PlainTexts.Of("F1.refresh", "en")!.Title : row.Title, name.Title);
        Assert.Equal(everyday ? row.Title : null, name.Other);
        Assert.Equal(row.Title, PaneName.Of(row, fullView: true, "en").Title);
    }

    /// <summary>A change for one device keeps the device in its exact name, which stays in sight.</summary>
    [Fact]
    public void ARowWithoutEverydayWordsKeepsItsName()
    {
        var left = LeftOutDetails.Of("uacOff")!;
        Assert.Equal(new PaneName(left.Title), PaneName.Of(left, fullView: false, "en"));
        Assert.Equal(new PaneName(left.Title), PaneName.Of(left, fullView: true, "en"));
    }
}
