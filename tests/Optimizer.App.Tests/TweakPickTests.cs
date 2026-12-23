using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// Which Tweaks page rows Select mode can pick: off and safe to apply together (the batch of Apply recommended) to turn on,
/// a change of this app to undo, nothing else. And what the button in a row's details does. Rows of catalog tweaks; nothing
/// reads or changes the system.
/// </summary>
public sealed class TweakPickTests
{
    private static readonly TweakDefinition BatchSafe = TweakCatalog.Current.Tweaks.First(t => t.IsBatchSafe && !t.Hidden);
    private static readonly TweakDefinition NotBatchSafe = TweakCatalog.Current.Tweaks.First(t => !t.IsBatchSafe && !t.Hidden);

    private static TweakItemViewModel Row(TweakDefinition t, TweakState state, bool backup = false, params Block[] blocks) =>
        new(new TweakStatus(t, state, 2, [], null, false, blocks, backup), "en", null!, null);

    [Fact]
    public void OffAndBatchSafeTurnsOn()
    {
        Assert.Equal(PickKind.TurnOn, Row(BatchSafe, TweakState.NotApplied).Pick);
        // Missing admin rights block every row alike (the page says so once): the row can still be picked.
        Assert.Equal(PickKind.TurnOn, Row(BatchSafe, TweakState.NotApplied, false, new Block("block.notElevated")).Pick);
        // Another hard block keeps it out.
        Assert.Equal(PickKind.None, Row(BatchSafe, TweakState.NotApplied, false, new Block("block.notDesktop")).Pick);
    }

    [Fact]
    public void ChangeThatNeedsItsOwnConfirmationIsNotPicked()
    {
        var row = Row(NotBatchSafe, TweakState.NotApplied);
        Assert.Equal(PickKind.None, row.Pick);
        Assert.Equal(Loc.Instance["Tweaks_PickAlone"], row.PickNote); // off, with the reason as its tooltip
        row.IsPicked = true;
        Assert.False(row.IsPicked);
    }

    [Fact]
    public void ChangesOfThisAppAreUndone()
    {
        Assert.Equal(PickKind.Undo, Row(NotBatchSafe, TweakState.Applied, backup: true).Pick);
        Assert.Equal(PickKind.Undo, Row(BatchSafe, TweakState.RevertedByWindows, backup: true).Pick);
        Assert.Null(Row(NotBatchSafe, TweakState.Applied, backup: true).PickNote);
    }

    /// <summary>
    /// Every row has a check box in Select mode: one that cannot be picked is off and says why (an empty gap where the box
    /// should be looked as if it failed to draw).
    /// </summary>
    [Fact]
    public void OnOutsideThisAppIsNotPicked()
    {
        var row = Row(BatchSafe, TweakState.Applied);
        Assert.Equal(PickKind.None, row.Pick);
        Assert.Equal(Loc.Instance["Tweaks_PickAlreadySet"], row.PickNote);
        Assert.Equal(Loc.Instance["Tweaks_PickPartly"], Row(BatchSafe, TweakState.Partial).PickNote);
        var locked = Row(BatchSafe, TweakState.NotApplicable);
        Assert.Equal(PickKind.None, locked.Pick);
        Assert.Equal(Loc.Instance["Tweak_NotApplicableTip"], locked.PickNote);
        // Blocked: the block's own reason.
        Assert.False(string.IsNullOrEmpty(Row(BatchSafe, TweakState.NotApplied, false, new Block("block.notDesktop")).PickNote));
    }

    [Fact]
    public void PickReportsTheChange()
    {
        var row = Row(BatchSafe, TweakState.NotApplied);
        var changes = 0;
        row.PickChanged = _ => changes++;
        row.IsPicked = true;
        row.IsPicked = true;
        row.IsPicked = false;
        Assert.Equal(2, changes);
    }

    /// <summary>
    /// A change of this app that is only partly in place, because a newer version sets one more value or an adapter was added
    /// since, offers to apply it again. With Undo as the only button there was no way to get the rest.
    /// </summary>
    [Theory]
    [InlineData(TweakState.Partial, true, RowAction.ApplyAgain)]
    [InlineData(TweakState.Partial, false, RowAction.Apply)]
    [InlineData(TweakState.RevertedByWindows, true, RowAction.ApplyAgain)]
    [InlineData(TweakState.Applied, true, RowAction.Undo)]
    [InlineData(TweakState.Applied, false, RowAction.None)]
    [InlineData(TweakState.NotApplied, false, RowAction.Apply)]
    public void ThePartlyAppliedChangeOffersToApplyTheRest(TweakState state, bool hasBackup, RowAction expected) =>
        Assert.Equal(expected, TweakItemViewModel.ActionFor(state, canChange: true, hasBackup));
}
