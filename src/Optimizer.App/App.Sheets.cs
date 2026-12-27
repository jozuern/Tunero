using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Backup;
using Optimizer.Core.Actions;
using Optimizer.Core.Setups;
using Optimizer.Core.Tweaks;

namespace Optimizer.App;

/// <summary>
/// The sheet of a change in every state it can have (--confirm-as, and --smoke), with results made up for it: nothing is
/// applied, undone or saved.
/// </summary>
public partial class App
{
    /// <summary>The states --confirm-as knows, in the order a change goes through them.</summary>
    internal static readonly string[] SheetStates = ["running", "done", "restart", "failed", "undone", "undo", "undoall", "setup"];

    /// <summary>The question that leads to the state, for these changes.</summary>
    private static async Task<ConfirmRequest> SheetRequestAsync(string state, IReadOnlyList<TweakDefinition> tweaks, MainViewModel vm)
    {
        var runner = vm.Runner;
        return state switch
        {
            "undo" => runner.UndoRequestFor(tweaks[0], await MadeUpAsync(tweaks[0], 0)),
            "undoall" => runner.UndoAllRequest([.. (await Task.WhenAll(tweaks.Select(MadeUpAsync))).Zip(tweaks, (b, t) => (b, (TweakDefinition?)t))],
                [.. Core.Catalog.CatalogData.Current.Appx.Apps.Take(3).Select(a => a.Label(Loc.Instance.Language))]),
            "setup" => await runner.SetupRequestAsync(new SetupPlan(new Setup("Gaming", []), new ImportPlan([.. tweaks.Take((tweaks.Count + 1) / 2)], [], 0, 0, 0), []),
                await Task.WhenAll(tweaks.Skip((tweaks.Count + 1) / 2).Select(async (t, i) => (t, await MadeUpAsync(t, i))))),
            _ when tweaks is [var one] => await runner.RequestAsync(one, new ApplyOptions(), vm.Facts),
            _ => await runner.BatchRequestAsync(tweaks, Loc.Instance["Tweaks_PickedTurnOnTitle"], Loc.Instance["Tweaks_PickedTurnOnIntro"]),
        };

        // As if it had been changed a while ago, from what the PC has now.
        Task<TweakBackup> MadeUpAsync(TweakDefinition t, int index) => Task.Run(() => new TweakBackup
        {
            TweakId = t.Id, LastApplied = DateTimeOffset.Now.AddHours(-2).AddMinutes(-index),
            Entries = [.. vm.Runner.Values(t).Select(v => new BackupEntry { TargetKey = v.Target, Description = v.Target, Label = v.Label, Original = new StoredValue(true, "text", v.Before), Applied = new StoredValue(true, "text", v.After) })],
        });
    }

    /// <summary>The window that asked, in the state; its sheet says what a run like that says.</summary>
    private static async Task ShowSheetStateAsync(string state, ConfirmWindow window, ChangeSheet sheet)
    {
        if (state is "undo" or "undoall" or "setup") return;
        sheet.Begin(Loc.Instance[sheet.IsBatch ? "Work_Apply" : "Work_ApplyOne"], sheet.IsBatch ? new RelayCommand(() => { }) : null);
        var rows = sheet.Shown;
        if (state == "running")
        {
            var at = rows.Count / 2;
            foreach (var row in rows.Take(at)) row.Ended(new ApplyResult(ApplyOutcome.Applied, []));
            sheet.Step(new BatchStep(at, rows.Count, rows[at].Tweak));
            window.ShowProgress(sheet);
            return;
        }
        foreach (var (row, i) in rows.Select((r, i) => (r, i)))
            row.Ended(state != "failed" ? new ApplyResult(ApplyOutcome.Applied, []) : i switch
            {
                0 when rows.Count > 1 => new ApplyResult(ApplyOutcome.Applied, []),
                2 => new ApplyResult(ApplyOutcome.NothingToDo, []),
                1 or 0 => new ApplyResult(ApplyOutcome.Failed, [], "HKLM\\SOFTWARE\\Example: Access is denied."),
                _ => new ApplyResult(ApplyOutcome.Applied, []),
            });
        if (state == "restart") rows[0].Wait = RowWait.Restart;
        else if (state == "done") foreach (var row in rows) row.Wait = RowWait.None;
        sheet.Finish();
        if (state != "undone") return;
        sheet.Undo = back =>
        {
            foreach (var row in back) row.Ended(new RevertResult(true, [], []));
            return Task.CompletedTask;
        };
        await sheet.UndoRowCommand.ExecuteAsync(rows[0]);
    }

    /// <summary>Opens the exact values as a click does; false where they are open already or there are none.</summary>
    private static async Task<bool> ShowValuesAsync(ConfirmWindow window)
    {
        var button = window.ShowChangesButton.IsVisible ? window.ShowChangesButton : window.RowValuesButton;
        if (!button.IsVisible || window.Sheet is { ShowsValues: true }) return false;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        return true;
    }
}
