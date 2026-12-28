using System.Windows;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>The field for a number of one's own in the details of a setting that takes one, on a fake PC.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class OwnNumberTests : IDisposable
{
    private const string Files = "explorer.multiSelectMenu", Hours = "updates.activeHoursEvening", Extensions = "explorer.fileExtensions";

    private readonly WindowFixture _window = new(Files, Hours, Extensions);

    public OwnNumberTests() => _window.Scan.BaseFacts.Set("os.edition", "Professional");

    public void Dispose() => _window.Dispose();

    private MainViewModel Vm => _window.Vm;
    private TweakItemViewModel Row(string id) => Vm.Tweaks.Single(t => t.Tweak.Id == id);
    private OwnNumber Field(string id) => (OwnNumber)Row(id).Editor!;

    private void Run(Func<Task> test) => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.CurrentPage = Page.Tweaks;
        await test();
    });

    /// <summary>Off: the field starts with the number Tunero suggests, and its Apply stands in for the one of the row.</summary>
    [Fact]
    public void TheFieldStartsWithTheSuggestedNumber() => Run(() =>
    {
        var row = Row(Files);
        var field = Field(Files);
        Assert.Equal(row.Tweak.RecommendedValue.ToString(), field.Text);
        Assert.True(field.CanApply);
        Assert.Equal((RowAction.Apply, true, false), (row.Action, row.HasAction, row.ShowsAction));
        Assert.Equal(Loc.Instance["Impact_WordsNone"], row.ImpactText);
        Assert.Equal(row.Tweak.Value!.Text("en", row.Tweak.RecommendedValue!.Value), field.Meaning);
        Assert.Contains(field.Meaning, field.Hint, StringComparison.Ordinal);
        // Most settings take no number: nothing changes for them.
        Assert.Null(Row(Extensions).Editor);
        Assert.True(Row(Extensions).ShowsAction);
        return Task.CompletedTask;
    });

    /// <summary>A scan that ends while the reader types makes new rows: what was typed stays, and a number that was applied is the start of the next one.</summary>
    [Fact]
    public void WhatWasTypedStaysAfterAScan() => Run(async () =>
    {
        Vm.SelectedItem = Row(Files);
        var first = Field(Files);
        var typed = (Row(Files).Tweak.Value!.Min + 4).ToString();
        first.Text = typed;
        await Vm.ScanAsync();
        var second = (OwnNumber)Assert.IsType<TweakItemViewModel>(Vm.SelectedItem).Editor!;
        Assert.NotSame(first, second);
        Assert.Equal(typed, second.Text);

        await second.ApplyCommand.ExecuteAsync(null);
        await _window.Settled();
        await Vm.Runner.UndoAsync(Row(Files).Tweak);
        await _window.Settled();
        var after = (OwnNumber)Assert.IsType<TweakItemViewModel>(Vm.SelectedItem).Editor!;
        Assert.Equal(Row(Files).Status_.NextValue.ToString(), after.Text);
    });

    /// <summary>The number goes to Windows, the row names it, and another one takes its place with one undo for both.</summary>
    [Fact]
    public void AnotherNumberIsAppliedOverTheFirst() => Run(async () =>
    {
        var value = Row(Files).Tweak.Value!;
        var before = Stored();
        Field(Files).Text = (value.Min + 4).ToString();
        await Field(Files).ApplyCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal((value.Min + 4, RowAction.Undo), (Row(Files).Status_.CurrentValue, Row(Files).Action));
        Assert.Equal(value.Text("en", value.Min + 4), Row(Files).ValueText);
        // It is set: Apply waits for another number, and Undo is the row's own button.
        Assert.Equal((false, true), (Field(Files).CanApply, Row(Files).ShowsAction));

        Field(Files).MoreCommand.Execute(null);
        Assert.True(Field(Files).CanApply);
        await Field(Files).ApplyCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal(Math.Min(value.Min + 4 + value.Step, value.Max), Row(Files).Status_.CurrentValue);
        Assert.Equal(2, _window.App.Dialogs.ConfirmApplyCalls);
        // The question names the number as the field did.
        Assert.Contains(_window.App.Dialogs.ConfirmApplyRequests[^1].Badges, b => b.Text == Row(Files).ValueText);

        await Vm.ToggleAsync(Row(Files), false);
        await _window.Settled();
        Assert.Equal((false, before), (Row(Files).IsOn, Stored()));
    });

    private string? Stored()
    {
        var target = Row(Files).Tweak.Actions.OfType<RegistryAction>().First();
        return target.Read(_window.App.Pc.Context)?.Data;
    }

    /// <summary>Only a number of the range can be applied, and what is wrong with another one stands under the box.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("abc", true)]
    [InlineData("-5", true)]
    [InlineData("1.5", true)]
    [InlineData("999999999999999999999", true)]
    [InlineData("0", true)]
    public void ANumberOutsideTheRangeIsNotApplied(string text, bool wrong) => Run(async () =>
    {
        var field = Field(Files);
        field.Text = text;
        Assert.Equal((false, wrong, !wrong, ""), (field.CanApply, field.Error is not null, field.ShowsHint, field.Meaning));
        Assert.False(field.ApplyCommand.CanExecute(null));
        // A step from there leads back to a number.
        field.MoreCommand.Execute(null);
        Assert.Equal(Row(Files).Tweak.RecommendedValue.ToString(), field.Text);
        await Task.CompletedTask;
    });

    /// <summary>The steps stop at the ends of the range, and an hour says what follows from it.</summary>
    [Fact]
    public void TheStepsStopAtTheEnds() => Run(() =>
    {
        var value = Row(Hours).Tweak.Value!;
        var field = Field(Hours);
        field.Text = $" {value.Max} ";
        Assert.Equal((false, true), (field.MoreCommand.CanExecute(null), field.LessCommand.CanExecute(null)));
        Assert.Equal(value.Text("en", value.Max), field.Meaning);
        field.Text = value.Min.ToString();
        Assert.Equal((true, false), (field.MoreCommand.CanExecute(null), field.LessCommand.CanExecute(null)));
        return Task.CompletedTask;
    });

    /// <summary>Another program set a number: it stands in the field, and one of one's own can take its place.</summary>
    [Fact]
    public void ANumberSetOutsideCanBeReplaced() => Run(async () =>
    {
        var value = Row(Files).Tweak.Value!;
        foreach (var action in Row(Files).Tweak.WithValue(value.Min).Actions.OfType<RegistryAction>())
            RegistryValue.Write(_window.App.Pc.Registry, action.Hive, action.Path, action.Name, "dword", action.Value.ToString()!);
        await Vm.ScanAsync();
        Assert.True(Row(Files).IsSetOutside);
        Assert.Equal((value.Min.ToString(), false), (Field(Files).Text, Field(Files).CanApply));
        Field(Files).Text = value.Max.ToString();
        await Field(Files).ApplyCommand.ExecuteAsync(null);
        await _window.Settled();
        Assert.Equal((value.Max, true), (Row(Files).Status_.CurrentValue, Row(Files).HasBackup));
        await Vm.ToggleAsync(Row(Files), false);
        await _window.Settled();
        Assert.Equal((value.Min, true), (Row(Files).Status_.CurrentValue, Row(Files).IsSetOutside));
    });
}

/// <summary>The same field in the window.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class OwnNumberShownTests(RealWindow real)
{
    private const string Files = "explorer.multiSelectMenu";

    private static IEnumerable<T> Shown<T>(DependencyObject under) where T : FrameworkElement => Headings.Under(under).OfType<T>().Where(e => e.IsVisible);

    /// <summary>The details pane draws it, the arrow keys move the number, Enter applies it, and the keyboard is still in the box afterwards.</summary>
    [Fact]
    public void TheKeyboardSetsANumber()
    {
        using var fixture = new WindowFixture(Files, "explorer.fileExtensions");
        fixture.Settings.FullView = true;
        real.Run(fixture, async window =>
        {
            fixture.Vm.CurrentPage = Page.Tweaks;
            TweakItemViewModel Row() => fixture.Vm.Tweaks.Single(t => t.Tweak.Id == Files);
            fixture.Vm.SelectedItem = Row();
            await Settle();
            var view = Shown<OwnNumberView>(window).Single();
            Assert.DoesNotContain(Shown<Wpf.Ui.Controls.Button>(window), b => Equals(b.Content, Loc.Instance["Tweak_TurnOn"]) && b.Command == fixture.Vm.RunActionCommand);
            view.Box.Focus();
            await Settle();
            var suggested = Row().Tweak.RecommendedValue!.Value;
            await Press(Key.Down);
            Assert.Equal((suggested - Row().Tweak.Value!.Step).ToString(), view.Box.Text);
            await Press(Key.Enter);
            await fixture.Settled();
            await Until(() => Row().HasBackup, "the number is applied");
            await Settle();
            Assert.Equal(suggested - Row().Tweak.Value!.Step, Row().Status_.CurrentValue);
            Assert.True(Shown<OwnNumberView>(window).Single().Box.IsKeyboardFocused);
        });
    }
}
