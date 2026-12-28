using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>The window of a change with the app's styles: one window from the question to the result, for mouse and keyboard, on small screens too.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class ConfirmWindowTests(RealWindow real)
{
    private static string T(string key, params object[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);

    private static TweakDefinition Test(string name, bool restart = false) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe, Restart = restart,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = "SOFTWARE\\TuneroTest", Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    private static SheetRow Row(string name, string? asks = null, bool restart = false) => new(Test(name, restart), "Change " + name)
    {
        Notice = "What people notice about it.", Asks = asks, Tags = [new Optimizer.App.ViewModels.Badge("Restart", false)], Values = [new ChangeLine($@"HKLM\SOFTWARE\TuneroTest\{name}", "0", "1")],
    };

    private static ChangeSheet Sheet(int rows, bool values = false) => new([.. Enumerable.Range(1, rows).Select(i => Row($"{i}"))], isBatch: true) { ShowsValues = values };

    private static ConfirmRequest Request(ChangeSheet sheet) => new("Turn these on?", "They go together.", [], [], [], null, false) { Sheet = sheet };

    private static readonly ApplyResult Applied = new(ApplyOutcome.Applied, []);

    /// <summary>Opens the window over a main one as the app does, and closes what is left of it.</summary>
    private void Open(ConfirmRequest request, Func<ConfirmWindow, Task<ConfirmResult?>, Task> test) => real.Run(() => new Border(), async () =>
    {
        var main = Application.Current.MainWindow!;
        var window = new ConfirmWindow(request) { Owner = main };
        var answer = window.AskAsync();
        try
        {
            await Settle();
            // The keys of a test go to the main window of the app.
            Application.Current.MainWindow = window;
            await test(window, answer);
        }
        finally
        {
            Application.Current.MainWindow = main;
            if (window.IsVisible) window.Close();
        }
        Assert.True(IsWindowEnabled(new WindowInteropHelper(main).Handle));
    });

    private static void Click(ButtonBase button)
    {
        Assert.True(button.IsVisible && button.IsEnabled, $"{button.Name} cannot be pressed");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        button.Command?.Execute(button.CommandParameter);
    }

    private static List<T> Shown<T>(DependencyObject parent) where T : FrameworkElement => [.. All<T>(parent).Where(e => e.IsVisible)];

    private static IEnumerable<T> All<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var below in All<T>(child)) yield return below;
        }
    }

    private static List<CheckBox> Ticks(ConfirmWindow window) => [.. Shown<CheckBox>(window.ContentList).Where(c => c != window.AllRows)];

    [Fact]
    public void AnUndoSaysWhichValuesStay()
    {
        var line = new ChangeLine(@"HKLM\SOFTWARE\TuneroTest\a", "1", "5");
        var rows = ConfirmWindow.RowsOf([line with { Since = "7" }, line with { AlreadyBack = true }, line]);
        Assert.Equal([("5", false), (T("Confirm_Stays", "7"), true), (T("Confirm_AlreadyBack"), true)], rows.Select(r => (r.After, r.Unchanged)));
    }

    [Fact]
    public void OneWindowFromTheQuestionToTheResult()
    {
        var sheet = Sheet(6);
        Open(Request(sheet), async (window, answer) =>
        {
            Assert.False(IsWindowEnabled(new WindowInteropHelper(window.Owner).Handle));
            Assert.Equal(6, Ticks(window).Count);
            Assert.Equal((T("Sheet_Go", 6), T("Sheet_Ticked", 6, 6), true), (window.ApplyButton.Content, window.TickedCount.Text, window.AllRows.IsVisible));
            Ticks(window)[1].IsChecked = false;
            await Settle();
            Assert.Equal((T("Sheet_Go", 5), (bool?)null), (window.ApplyButton.Content, window.AllRows.IsChecked));

            Click(window.ApplyButton);
            Assert.NotNull(await answer);
            Assert.True(window.IsVisible);
            Assert.False(window.ApplyButton.IsEnabled);

            sheet.Begin("Applying");
            sheet.Step(new BatchStep(0, 5, sheet.Rows[0].Tweak));
            await Until(() => window.RunPanel.IsVisible, "the progress");
            Assert.Equal(("Applying", T("Work_Count", 1, 5), false), (window.TitleText.Text, window.RunCount.Text, window.QuestionPanel.IsVisible));
            Assert.Empty(Ticks(window));
            Assert.Equal(1 + 5, window.ContentList.Items.Count); // the row without its tick has left
            // One that is done could be undone only after the run: until then nothing offers it.
            sheet.Rows[0].Ended(Applied);
            await Settle();
            Assert.Equal((0, false), (Shown<Wpf.Ui.Controls.Button>(window.ContentList).Count, sheet.UndoRowCommand.CanExecute(sheet.Rows[0])));

            foreach (var row in sheet.Ticked) row.Ended(Applied);
            sheet.Finish();
            await Settle();
            Assert.Equal((T("Sheet_DoneChanged", 5), true, false), (window.Headline.Text, window.ResultHead.IsVisible, window.RunPanel.IsVisible));
            Assert.Equal((T("Sheet_Close"), T("Sheet_UndoAll", 5), false), (window.DoneButton.Content, window.UndoAllButton.Content, window.LeaveButton.IsVisible));
            Assert.Same(window.DoneButton, Keyboard.FocusedElement);
            Assert.Equal(5, Shown<Wpf.Ui.Controls.Button>(window.ContentList).Count(b => AutomationProperties.GetName(b).Length > 0));

            Assert.False(sheet.Closed.IsCompleted);
            Click(window.DoneButton);
            await sheet.Closed;
            Assert.False(window.IsVisible);
        });
    }

    /// <summary>"Only if you tick it" is about the ticks and leaves with them; the two halves of a setup keep their headings.</summary>
    [Fact]
    public void AHeadingAboutTheTicksLeavesWithThem()
    {
        SheetRow In(string name, string group) => new(Test(name), "Change " + name) { Group = group };
        foreach (var setup in new[] { null, "Gaming" })
        {
            var sheet = new ChangeSheet([In("a", "First"), In("b", "Second")], isBatch: true) { Setup = setup };
            Open(Request(sheet), async (window, answer) =>
            {
                string[] Headings() => [.. window.ContentList.Items.OfType<SheetGroup>().Select(g => g.Title)];
                Assert.Equal(["First", "Second"], Headings());
                Click(window.ApplyButton);
                await answer;
                sheet.Begin("Applying");
                sheet.Rows[0].Ended(Applied);
                sheet.Rows[1].Ended(new ApplyResult(ApplyOutcome.Failed, []));
                sheet.Finish();
                await Settle();
                Assert.Equal(setup is null ? [] : [T("Sheet_MarkFailed"), "First"], Headings());
            });
        }
    }

    /// <summary>What did not work is the first thing under the headline, wherever it stood in the list.</summary>
    [Fact]
    public void WhatFailedStandsFirstInTheResult()
    {
        var sheet = Sheet(6, values: true);
        Open(Request(sheet), async (window, answer) =>
        {
            Click(window.ApplyButton);
            await answer;
            sheet.Begin("Applying");
            foreach (var (row, i) in sheet.Rows.Select((r, i) => (r, i))) row.Ended(i == 4 ? new ApplyResult(ApplyOutcome.Failed, [], "Access is denied.") : Applied);
            sheet.Finish();
            await Settle();
            Assert.Equal([4, 0, 1, 2, 3, 5], window.ContentList.Items.OfType<SheetRow>().Select(r => sheet.Rows.ToList().IndexOf(r)));
            Assert.Equal(T("Sheet_FailedFirst"), window.DoneText.Text);
            // "Now: 0, New: 1" was for the question.
            Assert.DoesNotContain(Shown<TextBlock>(window.ContentList), t => t.Text.Contains("TuneroTest", StringComparison.Ordinal));
        });
    }

    /// <summary>An undo is one sentence too: its values wait behind the link, and a list opened to read them shows them.</summary>
    [Fact]
    public void TheValuesOfAnUndoAreFoldedInTheSimpleView()
    {
        ConfirmRequest Undo(bool values) => new("Undo one", "It goes back.", [new ChangeLine("HKLM\\Key\\Value", "1", "0")], [], [], null, true)
        {
            Sheet = new ChangeSheet([Row("one")], isBatch: false, undoes: true) { ShowsValues = values },
        };
        foreach (var full in new[] { true, false })
            Open(Undo(full), async (window, _) =>
            {
                await Settle();
                Assert.Equal((full, !full), (window.ChangeList.IsVisible, window.ShowChangesButton.IsVisible));
            });
        Open(Undo(false) with { ViewOnly = true }, async (window, _) =>
        {
            await Settle();
            Assert.True(window.ChangeList.IsVisible);
        });
    }

    /// <summary>Work of a moment shows no progress in between: the window goes from the question to the result.</summary>
    [Fact]
    public void AQuickChangeDoesNotFlicker()
    {
        var sheet = new ChangeSheet([Row("one")], isBatch: false);
        Open(new ConfirmRequest("Change one", "What it does.", [new ChangeLine("HKLM\\Key\\Value", "0", "1")], [], [], null, false) { Sheet = sheet }, async (window, answer) =>
        {
            Assert.Empty(Ticks(window)); // one change has its name in the title and no tick
            Click(window.ApplyButton);
            await answer;
            sheet.Begin("Applying");
            await Settle();
            Assert.Equal((false, "Change one"), (window.RunPanel.IsVisible, window.TitleText.Text));
            sheet.Rows[0].Ended(Applied);
            sheet.Finish();
            await Task.Delay(ConfirmWindow.ShowProgressAfter + TimeSpan.FromMilliseconds(100));
            await Settle();
            Assert.Equal((false, true, T("Sheet_DoneChangedOne"), false), (window.RunPanel.IsVisible, window.ResultHead.IsVisible, window.Headline.Text, window.UndoAllButton.IsVisible));
        });
    }

    [Fact]
    public void EscapeCancelsTheQuestionLeavesTheRunAloneAndClosesTheResult()
    {
        Open(Request(Sheet(2)), async (window, answer) =>
        {
            await Press(Key.Escape);
            Assert.Null(await answer);
            Assert.False(window.IsVisible);
        });
        var sheet = Sheet(2);
        Open(Request(sheet), async (window, answer) =>
        {
            Click(window.ApplyButton);
            await answer;
            sheet.Begin("Applying");
            await Until(() => window.RunPanel.IsVisible, "the progress");
            await Press(Key.Escape);
            Assert.True(window.IsVisible);
            sheet.Finish();
            await Settle();
            await Press(Key.Escape);
            Assert.False(window.IsVisible);
        });
    }

    /// <summary>Closed in the middle, the changes go on: whoever waits for the sheet waits no longer.</summary>
    [Fact]
    public void TheWindowCanBeClosedWhileTheChangesRun()
    {
        var sheet = Sheet(2);
        Open(Request(sheet), async (window, answer) =>
        {
            Click(window.ApplyButton);
            await answer;
            sheet.Begin("Applying");
            await Until(() => window.RunPanel.IsVisible, "the progress");
            Assert.Equal(T("Sheet_Background"), window.FooterText.Text);
            window.Close();
            Assert.Equal((true, false), (sheet.Closed.IsCompleted, sheet.IsShown));
            sheet.Finish();
        });
    }

    [Fact]
    public void ARestartStandsBesideLaterAndSaysWhatWaits()
    {
        var restarted = 0;
        var sheet = new ChangeSheet([Row("now"), Row("boot", restart: true)], isBatch: true) { Restart = () => restarted++ };
        Open(Request(sheet), async (window, answer) =>
        {
            Click(window.ApplyButton);
            await answer;
            sheet.Begin("Applying");
            foreach (var row in sheet.Rows) row.Ended(Applied);
            sheet.Finish();
            await Settle();
            Assert.Equal((T("Restart_Now"), T("Sheet_Later"), true), (window.LeaveButton.Content, window.DoneButton.Content, window.WaitBar.IsOpen));
            Assert.Contains("Change boot", window.WaitBar.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Change now", window.WaitBar.Message, StringComparison.Ordinal);
            Assert.Same(window.DoneButton, Keyboard.FocusedElement);
            Click(window.LeaveButton);
            Assert.Equal((1, true), (restarted, window.IsVisible));
        });
    }

    /// <summary>What asks on its own starts without a tick, and then nothing is done by Enter alone: the first tick has the focus.</summary>
    [Fact]
    public void AListWithAQuestionOfItsOwnIsNotAnsweredByEnter() =>
        Open(Request(new ChangeSheet([Row("a"), Row("own", asks: "It cannot be undone.")], isBatch: true)), async (window, answer) =>
        {
            Assert.Equal([true, false], Ticks(window).Select(t => t.IsChecked));
            Assert.Same(Ticks(window)[0], Keyboard.FocusedElement);
            await Press(Key.Enter);
            Assert.False(answer.IsCompleted);
            await Press(Key.Space);
            Assert.Equal((T("Sheet_GoNone"), false), (window.ApplyButton.Content, window.ApplyButton.IsEnabled));
        });

    [Fact]
    public void ExactValuesOpenInTheFullViewAndOnRequestInTheSimpleOne()
    {
        foreach (var full in new[] { true, false })
            Open(Request(Sheet(3, values: full)), async (window, _) =>
            {
                bool Values() => Shown<TextBlock>(window.ContentList).Any(t => t.Text.Contains("TuneroTest", StringComparison.Ordinal));
                Assert.Equal((full, T(full ? "Sheet_HideValues" : "Sheet_ShowValues")), (Values(), window.RowValuesButton.Content));
                Click(window.RowValuesButton);
                await Settle();
                Assert.Equal(!full, Values());
            });
    }

    /// <summary>
    /// All 170 changes at once on a laptop with 1366 x 768 pixels and texts at 150 %: only the rows in view are built, the
    /// window ends above the taskbar, and the buttons are in it.
    /// </summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ALongListStaysOnASmallScreen(double textSize)
    {
        const double workArea = 720;
        real.Run(() => new Border(), () =>
        {
            ScreenWorkArea.HeightForShots = workArea;
            TextScale.Set(textSize);
            return Task.CompletedTask;
        });
        try
        {
            var sheet = Sheet(170, values: true);
            Open(Request(sheet), async (window, _) =>
            {
                Assert.InRange(window.ActualHeight, 300, workArea);
                Assert.InRange(Ticks(window).Count, 2, 60);
                var button = window.ApplyButton.TransformToAncestor(window).TransformBounds(new Rect(window.ApplyButton.RenderSize));
                Assert.InRange(button.Bottom, 0, window.ActualHeight);
                Assert.InRange(button.Right, 0, window.ActualWidth);
                var scroll = Shown<ScrollViewer>(window.ContentList)[0];
                scroll.ScrollToEnd();
                await Settle();
                scroll.ScrollToEnd();
                await Settle();
                Assert.Contains(Ticks(window), t => AutomationProperties.GetName(t) == "Change 170");
            });
        }
        finally
        {
            real.Run(() => new Border(), () =>
            {
                ScreenWorkArea.HeightForShots = null;
                TextScale.Set(1);
                return Task.CompletedTask;
            });
        }
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr window);
}
