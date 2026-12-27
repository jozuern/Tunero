using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Debloat;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;
using DebloatItem = Optimizer.Core.Debloat.DebloatItem;

namespace Optimizer.App.Tests;

/// <summary>
/// One result line for a command of several parts (Apply again, an import): a failure stays in it with its severity, and
/// the note the command adds comes after it, not in its place. The changes are start types of two fake services, applied
/// through the change runner on fakes; removing an app is a fake PowerShell run. On one thread, as in the window: a batch
/// reports its steps to the thread that started it, and from pool threads they met the progress list while it changed.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ReportedResultsTests : IDisposable
{
    private readonly AppFixture _fx = new();
    private readonly TweakDefinition _good;
    private readonly TweakDefinition _bad;

    public ReportedResultsTests()
    {
        _good = StartType("TuneroTestVendorUpdater");
        _bad = StartType("TuneroTestOtherUpdater");
        _fx.Pc.Services.FailOnWrite.Add("TuneroTestOtherUpdater");
    }

    public void Dispose() => _fx.Dispose();

    private TweakDefinition StartType(string name)
    {
        _fx.Pc.Services.Start[name] = ServiceStart.Automatic;
        var row = new ServiceRow(name, name, null, ServiceStart.Automatic, true, @"""C:\Program Files\Vendor\updater.exe""", @"C:\Program Files\Vendor\updater.exe", null)
        {
            Signature = new SignatureInfo(SignatureStatus.Signed, "Vendor Inc.", Catalog: false, MicrosoftRoot: false),
        };
        return ServiceManager.Change(row, ServiceStart.Manual)!;
    }

    private string Failed => Loc.Instance.Format("Result_BatchFailedNames", _fx.Runner.Title(_bad));
    /// <summary>A change no longer in place that is not ticked in the list: it stays as it is, and the note says so.</summary>
    private static readonly TweakDefinition Other = TweakCatalog.Current.Visible.First(t => t.IsBatchSafe);
    private string LeftNote => Loc.Instance.Format("Drift_LeftOne", _fx.Runner.Title(Other));

    private async Task<(ResultMessage? Text, bool Decided)> Decide(params (TweakDefinition Tweak, bool Ticked)[] changes)
    {
        _fx.Pc.Store.Save(new TweakBackup { TweakId = Other.Id });
        var list = new ResetChecklist(changes.Select(c => new DriftItem(c.Tweak, new TweakBackup { TweakId = c.Tweak.Id }, "26300.1000", "26300.1000")), expertMode: false);
        foreach (var (row, change) in list.Rows.Zip(changes)) row.IsChecked = change.Ticked;
        using var reported = new ReportedResults(_fx.Runner);
        return await MainViewModel.DecideAsync(_fx.Runner, list, reported, () => false);
    }

    [Fact]
    public void ApplyAgainKeepsAFailureNextToTheNote() => SingleThread.Run(async () =>
    {
        var (line, _) = await Decide((_good, true), (_bad, true), (Other, false));
        Assert.NotNull(line);
        Assert.Contains(Failed, line.Text, StringComparison.Ordinal);
        Assert.EndsWith(LeftNote, line.Text, StringComparison.Ordinal);
        Assert.Equal(InfoBarSeverity.Warning, line.Severity);
    });

    [Fact]
    public void ApplyAgainSaysOnlyWhatHappened() => SingleThread.Run(async () =>
    {
        // Nothing ticked: the note is the whole answer.
        Assert.Equal((new ResultMessage(LeftNote, InfoBarSeverity.Informational), true), await Decide((Other, false)));
        // Refused or cancelled: its reason stays, without a note as if something had been decided.
        _fx.Dialogs.ConfirmApplyResult = null;
        Assert.Equal((null, false), await Decide((_good, true), (Other, false)));
    });

    private async Task<(ResultMessage? Line, bool Changed)> Import(ImportPlan plan, string? skipped, ResultMessage? removal = null)
    {
        using var reported = new ReportedResults(_fx.Runner);
        return (await MainViewModel.ImportAsync(_fx.Runner, plan, skipped, new MainViewModel.ImportSteps(_ => null, _ => Task.FromResult(removal), _ => Task.FromResult<ResultMessage?>(null)), reported), reported.Changed);
    }

    [Fact]
    public void AnImportKeepsAFailureNextToTheSkippedCounts() => SingleThread.Run(async () =>
    {
        var (line, changed) = await Import(new ImportPlan([_good, _bad], [], 3, 0, 0), "Skipped: 3.");
        Assert.NotNull(line);
        Assert.Contains(Failed, line.Text, StringComparison.Ordinal);
        Assert.EndsWith("Skipped: 3.", line.Text, StringComparison.Ordinal);
        Assert.Equal(InfoBarSeverity.Warning, line.Severity);
        Assert.True(changed);
    });

    /// <summary>Changes with a confirmation of their own are in the same sheet as the others: one line names what failed, and a cancelled sheet reports nothing.</summary>
    [Fact]
    public void AnImportKeepsWhatTheSingleChangesReported() => SingleThread.Run(async () =>
    {
        var (line, _) = await Import(new ImportPlan([], [_good, _bad], 1, 0, 0), "Skipped: 1.");
        Assert.NotNull(line);
        Assert.Equal(InfoBarSeverity.Warning, line.Severity);
        Assert.StartsWith(Loc.Instance.Format("Result_BatchApplied", 1), line.Text, StringComparison.Ordinal);
        Assert.Contains(Failed, line.Text, StringComparison.Ordinal);
        Assert.Single(_fx.Dialogs.ConfirmApplyRequests);

        _fx.Dialogs.ConfirmApplyResult = null;
        var (cancelled, changed) = await Import(new ImportPlan([], [_good], 1, 0, 0), "Skipped: 1.");
        Assert.Equal(new ResultMessage("Skipped: 1.", InfoBarSeverity.Informational), cancelled);
        Assert.False(changed);
    });

    [Fact]
    public void ACancelledImportStopsAndTheRemovalJoinsTheLine() => SingleThread.Run(async () =>
    {
        var app = new DebloatItem(new AppxEntry { Name = "Contoso.Notes" }, new InstalledAppx("Contoso.Notes", "Contoso.Notes_1", "1.0", false), null);
        var (line, _) = await Import(new ImportPlan([], [], 0, 0, 0) { Apps = [app] }, null, new ResultMessage("Apps removed: 1.", InfoBarSeverity.Success));
        Assert.Equal(new ResultMessage("Apps removed: 1.", InfoBarSeverity.Success), line);

        _fx.Dialogs.ConfirmApplyResult = null;
        (line, _) = await Import(new ImportPlan([_good], [], 2, 0, 0) { Apps = [app] }, "Skipped: 2.", new ResultMessage("Apps removed: 1.", InfoBarSeverity.Success));
        Assert.Null(line);
    });

    /// <summary>
    /// The apps of an imported file are asked for as on Remove apps: with their package names and the ones that may not come
    /// back. A failed removal is logged, and the next app is still removed.
    /// </summary>
    [Fact]
    public void AppsAreRemovedTheSameWayFromTheFileAndFromThePage() => SingleThread.Run(async () =>
    {
        DebloatItem App(string name, AppxReinstall reinstall) =>
            new(new AppxEntry { Name = name, Title = name.Split('.')[1], Reinstall = reinstall }, new InstalledAppx(name, name + "_1", "1.0", false), null);
        DebloatItem[] apps = [App("Contoso.Notes", AppxReinstall.Store), App("Contoso.Radio", AppxReinstall.None)];
        Assert.Equal("Notes (Contoso.Notes), Radio (Contoso.Radio)", AppRemoval.Names(apps, "en"));
        Assert.Equal("Remove?\n\n" + Loc.Instance.Format("Debloat_ConfirmSelectedNoStore", "Radio"), AppRemoval.WithoutStore("Remove?", apps, "en"));
        Assert.Equal("Remove?", AppRemoval.WithoutStore("Remove?", apps[..1], "en"));

        var runs = 0;
        _fx.Pc.Processes.Handler = (_, _) => ++runs == 1 ? (1, "in use") : (0, "");
        var folder = TestFolders.Create("app-removal");
        try
        {
            Assert.Equal([("Notes", "in use")], await AppRemoval.RunAsync(new DebloatService(_fx.Pc.Processes, folder), apps, "en", _fx.Services.History));
            Assert.Equal(2, runs);
            // Only the app that went is in the history.
            Assert.Equal("Contoso.Radio", Assert.IsType<Optimizer.Core.History.AppRemovedRecord>(Assert.Single(_fx.Services.History.Read())).Name);
            Assert.Contains(Optimizer.Core.Logging.Log.Snapshot(50), e => e.Source == "debloat" && e.Message.Contains("Contoso.Notes not removed: in use", StringComparison.Ordinal));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    });
}
