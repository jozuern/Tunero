using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>The button of a result row. Nothing reads or changes the system: the results are made here.</summary>
public sealed class FindingRowTests
{
    private static FindingItemViewModel Row(FindingStatus status, TweakDefinition? own, TweakDefinition? shown) =>
        new(new Finding { Id = "F7.nvidiaGlobal", Kind = FindingKind.Finding, Status = status, Impact = 2, Fix = own }, "en", shown);

    /// <summary>
    /// A result that is only worth a look but brings its own fix (the frame cap for G-SYNC with V-Sync) has the button its
    /// page tells the user to press. A catalog tweak that is only linked to such a result adds none.
    /// </summary>
    [Fact]
    public void AResultWithItsOwnFixHasTheButtonItsPageNames()
    {
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        Assert.Equal(Loc.Instance["Fix_Apply"], Row(FindingStatus.Info, fix, fix).ActionText);
        Assert.Equal(Loc.Instance["Fix_Apply"], Row(FindingStatus.Problem, fix, fix).ActionText);
        // Not allowed in this profile: the caller hands over no fix, and the row has no button.
        Assert.Null(Row(FindingStatus.Info, fix, null).ActionText);
        Assert.Null(Row(FindingStatus.Info, null, TweakCatalog.Current.Tweaks.First(t => t.IsBatchSafe && !t.Hidden)).ActionText);
        Assert.Null(Row(FindingStatus.Ok, null, null).ActionText);
    }

    /// <summary>A button that only opens a page goes without the accent: it was the one filled button on the Overview, on a note rated 1.</summary>
    [Fact]
    public void OnlyAFixHasTheAccent()
    {
        var opens = new FindingItemViewModel(new Finding { Id = "F16.startupPrograms", Kind = FindingKind.Finding, Status = FindingStatus.Info, Impact = 1 }, "en", null);
        Assert.Equal(Loc.Instance["Fix_OpenPage"], opens.ActionText);
        Assert.True(opens.OnlyOpensPage);
        var fix = RuntimeFixes.NvidiaFrameCap(141);
        Assert.False(Row(FindingStatus.Problem, fix, fix).OnlyOpensPage);
    }
}
