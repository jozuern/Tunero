using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;

namespace Optimizer.App.Tests;

/// <summary>
/// Which row the keyboard focus goes to when a page replaces its rows (Services &amp; tasks, Startup). Moving the focus itself
/// needs a window and is not tested here.
/// </summary>
public sealed class RowFocusTests
{
    [Fact]
    public void ARowKeepsItsKeyWhenItIsBuiltAgain()
    {
        using var fx = new AppFixture();
        var table = new StartupViewModel(fx.Host, fx.Services, fx.Runner).Programs;
        StartLine Service() => new(table, new ServiceRowVm(new ServiceRow("Spooler", "Print Spooler", null, ServiceStart.Automatic, true, null, null, null), "en", null!));
        Assert.NotNull(RowFocus.KeyOf(Service()));
        Assert.Equal(RowFocus.KeyOf(Service()), RowFocus.KeyOf(Service()));
        Assert.Null(RowFocus.KeyOf("a text"));
        // An info bar is the same one while it says the same: with its button pressed it keeps the focus or, answered, gives it up.
        Assert.Equal(RowFocus.KeyOf(new Banner("three are gone", true)), RowFocus.KeyOf(new Banner("three are gone", true) { SecondText = "Leave" }));
        Assert.NotEqual(RowFocus.KeyOf(new Banner("three are gone", true)), RowFocus.KeyOf(new Banner("one is gone", true)));

        StartLine Entry(string key) => new(table, new StartupRow(new StartupEntry(StartupKind.LogonTask, "Updater", null, null, @"\Updater", Hive.Machine, true, key), "en", fx.Services, fx.Runner));
        Assert.Equal(RowFocus.KeyOf(Entry("task:a")), RowFocus.KeyOf(Entry("task:a")));
        Assert.NotEqual(RowFocus.KeyOf(Entry("task:a")), RowFocus.KeyOf(Entry("task:b")));
    }

    /// <summary>The same row wherever it is now; after a delete the one that took its place, or the last; none in an empty list.</summary>
    [Theory]
    [InlineData("a,b,c", "b", 0, 1)]
    [InlineData("a,c,d", "b", 1, 1)]
    [InlineData("a,b", "c", 2, 1)]
    [InlineData("", "a", 0, -1)]
    [InlineData("a,b", "c", -1, -1)]
    public void TheFocusGoesToTheRowOrItsPlace(string rows, string key, int index, int expected) =>
        Assert.Equal(expected, RowFocus.IndexAfter(rows.Split(',', StringSplitOptions.RemoveEmptyEntries), key, index));
}
