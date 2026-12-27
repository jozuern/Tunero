using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>Which of WPF's binding messages fail the smoke run: the ones it also writes for working bindings do not, everything else does.</summary>
public sealed class BindingMessagesTests
{
    private static string PathError(string property, string type) =>
        $"BindingExpression path error: '{property}' property not found on 'object' ''{type}' (HashCode=64038971)'. BindingExpression:Path={property}; " +
        $"DataItem='{type}' (HashCode=64038971); target element is 'TextBlock' (Name=''); target property is 'Text' (type 'String')";

    [Theory]
    [InlineData("SwitchText", "TweakGroupRow", false)]     // the tweak rows have it: a container changes from one to the other
    [InlineData("SummaryShown", "TweakItemViewModel", false)]
    [InlineData("InstallLabel", "AppsListFoot", false)]
    [InlineData("SwitchTxt", "TweakGroupRow", true)]       // no row of the list has it: a typing error
    [InlineData("SwitchText", "FindingItemViewModel", true)]
    [InlineData("InstallLabel", "TweakGroupRow", true)]    // another list's row
    public void OnlyRowsOfOneListExcuseEachOther(string property, string type, bool problem) =>
        Assert.Equal(problem, BindingMessages.Problem(PathError(property, type)) is not null);

    [Theory]
    [InlineData("System.Windows.Controls.UserControl", false)]
    [InlineData("System.Windows.Window", false)]
    [InlineData("System.Windows.Controls.ListBoxItem", true)]
    public void OnlyThePageAndTheWindowMayComeLater(string ancestor, bool problem) =>
        Assert.Equal(problem, BindingMessages.Problem($"Cannot find source for binding with reference 'RelativeSource FindAncestor, AncestorType='{ancestor}', AncestorLevel='1''. " +
            "BindingExpression:Path=DataContext.SelectCommand; DataItem=null; target element is 'ClickCard' (Name=''); target property is 'Command' (type 'ICommand')") is not null);

    [Fact]
    public void ARowsMessageNamesNoSingleRow() =>
        Assert.Equal(BindingMessages.Problem(PathError("Gone", "ServiceRowVm")), BindingMessages.Problem(PathError("Gone", "ServiceRowVm").Replace("64038971", "7")));
}
