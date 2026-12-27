using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// Which rows of the tweaks' table can be ticked and what the bar under it can do with them: apply what is off and safe to
/// apply together (the batch of Apply recommended), undo a change of this app, set back to Windows' own value. And what the
/// button in a row's details does. Rows of catalog tweaks; nothing reads or changes the system.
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
        // Partly in place, by this app or by something else: the rest can be applied.
        Assert.True(Row(BatchSafe, TweakState.Partial).Pick.HasFlag(PickKind.TurnOn));
        Assert.Equal(PickKind.TurnOn | PickKind.Undo, Row(BatchSafe, TweakState.Partial, backup: true).Pick & (PickKind.TurnOn | PickKind.Undo));
    }

    [Fact]
    public void ChangeThatNeedsItsOwnConfirmationIsNotApplied()
    {
        var row = Row(NotBatchSafe, TweakState.NotApplied);
        Assert.Equal(PickKind.Alone, row.Pick);
        // A script or a setup takes it, so it can be ticked; the bar says that Apply leaves it out.
        Assert.True(row.CanPick);
        row.IsPicked = true;
        Assert.True(row.IsPicked);
    }

    [Fact]
    public void ChangesOfThisAppAreUndone()
    {
        Assert.Equal(PickKind.Undo, Row(NotBatchSafe, TweakState.Applied, backup: true).Pick);
        // Windows reset it: it can be applied again, or given up.
        Assert.Equal(PickKind.TurnOn | PickKind.Undo, Row(BatchSafe, TweakState.RevertedByWindows, backup: true).Pick);
        Assert.Null(Row(NotBatchSafe, TweakState.Applied, backup: true).PickNote);
        // Whatever the setting is now: not for this PC, not readable, taken over by a policy.
        foreach (var state in new[] { TweakState.NotApplicable, TweakState.Unsupported, TweakState.EnforcedByPolicy })
        {
            var row = Row(BatchSafe, state, backup: true);
            Assert.Equal((PickKind.Undo, RowAction.Undo, true, true, false), (row.Pick, row.Action, row.ActionEnabled, row.OffersUndo, row.ShowSwitch));
            Assert.True(row.CanPick);
            Assert.Equal((RowAction.None, false, false), (Row(BatchSafe, state).Action, Row(BatchSafe, state).OffersUndo, Row(BatchSafe, state).CanPick));
            Assert.Equal($"{Row(BatchSafe, state).Note} {Loc.Instance["Tweak_LockedUndoTip"]}", row.Note);
        }
        Assert.False(Row(BatchSafe, TweakState.Applied, backup: true).OffersUndo);
    }

    /// <summary>
    /// Every row has a check box: one that cannot be ticked is off and says why (an empty gap where the box should be looked as
    /// if it failed to draw). What is set already can be ticked, for a script or a setup; there is nothing to apply or undo.
    /// </summary>
    [Fact]
    public void OnlyWhatThisAppCannotChangeCannotBeTicked()
    {
        var noDefault = TweakCatalog.Current.Tweaks.First(t => t.IsBatchSafe && !t.Hidden && !WindowsDefaults.Offers(t));
        var row = Row(noDefault, TweakState.Applied);
        Assert.Equal((PickKind.None, true, null), (row.Pick, row.CanPick, row.PickNote));
        // Windows' own value is known: that is one thing the bar can do with it.
        Assert.Equal(PickKind.Default, Row(TweakCatalog.Current.Tweaks.First(t => t.IsBatchSafe && !t.Hidden && WindowsDefaults.Offers(t)), TweakState.Applied).Pick);
        var locked = Row(BatchSafe, TweakState.NotApplicable);
        Assert.Equal((PickKind.None, false), (locked.Pick, locked.CanPick));
        Assert.Equal(Loc.Instance["Tweak_NotApplicableTip"], locked.PickNote);
        locked.IsPicked = true;
        Assert.False(locked.IsPicked);
        // Blocked here: a script for another PC takes it, Apply does not.
        var blocked = Row(BatchSafe, TweakState.NotApplied, false, new Block("block.notDesktop"));
        Assert.Equal((PickKind.None, true), (blocked.Pick, blocked.CanPick));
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
    /// A closed group shows what is picked in it: its box is empty, ticked or in between, and its line says how many. With the
    /// groups closed, "Select all shown" picked 145 tweaks and no group showed any of it.
    /// </summary>
    [Fact]
    public void AGroupShowsItsPicks()
    {
        var rows = TweakCatalog.Current.Tweaks.Where(t => t.IsBatchSafe && !t.Hidden).Take(2).Select(t => Row(t, TweakState.NotApplied)).ToList();
        var undo = Row(NotBatchSafe, TweakState.Applied, backup: true);
        var locked = Row(NotBatchSafe, TweakState.NotApplicable);
        var group = new TweakGroupRow("privacy", "Privacy", Wpf.Ui.Controls.SymbolRegular.EyeOff24, "0 of 4 on", [.. rows, undo, locked]);
        Assert.Equal([.. rows, undo], group.Pickable);
        Assert.False(group.PickState);
        Assert.Equal("0 of 4 on", group.SummaryShown);

        var changed = new List<string?>();
        group.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        rows[0].IsPicked = true;
        group.PicksChanged();
        Assert.Null(group.PickState);
        Assert.Contains(nameof(TweakGroupRow.PickState), changed);
        Assert.Equal(Loc.Instance.Format("Tweaks_GroupPicked", "0 of 4 on", 1), group.SummaryShown);
        Assert.EndsWith(group.SummaryShown, group.RowName, StringComparison.Ordinal);

        // The row this app cannot change cannot be ticked, so it does not keep the box from being ticked.
        rows[1].IsPicked = undo.IsPicked = true;
        Assert.True(group.PickState);

        // What the profile advises against is not turned on by one click on its heading, only undone.
        Assert.Equal([undo], new TweakGroupRow("avoid", "Not for this profile", Wpf.Ui.Controls.SymbolRegular.Warning24, "", [.. rows, undo]) { TicksToApply = false }.Pickable);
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
