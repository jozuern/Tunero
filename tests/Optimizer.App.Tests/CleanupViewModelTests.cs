using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Cleanup;

namespace Optimizer.App.Tests;

/// <summary>
/// The Cleanup page without the window. The rows get their sizes from fake scans, so no folder is read, measured or
/// cleaned: nothing here calls the cleanup engine.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class CleanupViewModelTests
{
    private static CleanupRow Row(string id, long bytes)
    {
        var category = new CleanupCategory(id, [@"C:\nowhere\" + id]);
        var row = new CleanupRow(category, "en");
        row.SetScan(new CleanupScan(category, bytes, bytes > 0 ? 3 : 0, []));
        return row;
    }

    /// <summary>
    /// A screen reader hears the size and the warning with the check box's name: "Recycle Bin, check box" alone said
    /// neither how much goes nor that it goes for good.
    /// </summary>
    [Fact]
    public void TheCheckBoxSaysSizeAndWarning()
    {
        using var app = new AppFixture();
        var category = new CleanupCategory("cleanup.windowsTemp", [@"C:\nowhere"], WarningKey: "cleanup.warn.temp");
        var row = new CleanupRow(category, "en");
        row.SetScan(new CleanupScan(category, 4096, 3, []));
        Assert.Equal($"{row.SizeText.TrimEnd('.')}. {row.Warning}", row.HelpText);
        Assert.Contains("3", row.HelpText);
    }

    /// <summary>
    /// The two cleanups below the list report in the result bar, each by its name: a bare "Done." under both cards seemed to
    /// belong to the one right above it. A failure names the tool's last line, or its exit code when it printed nothing.
    /// </summary>
    [Theory]
    [InlineData(true, "Cleanup_ComponentDone")]
    [InlineData(false, "Cleanup_DoDone")]
    public async Task TheOtherCleanupsReportByName(bool components, string doneKey)
    {
        using var app = new AppFixture();
        var cleanup = new CleanupViewModel(app.Host, app.Services, app.Dialogs);
        async Task<(string Text, Wpf.Ui.Controls.InfoBarSeverity Severity)> Run(int exitCode, string output)
        {
            app.Pc.Processes.Handler = (_, _) => (exitCode, output);
            app.Host.Results.Clear();
            await (components ? cleanup.ComponentCleanupCommand : cleanup.DeliveryOptimizationCleanupCommand).ExecuteAsync(null);
            return Assert.Single(app.Host.Results);
        }
        Assert.Equal((Loc.Instance[doneKey], Wpf.Ui.Controls.InfoBarSeverity.Success), await Run(0, "The operation completed successfully.\r\n"));
        Assert.Equal((Loc.Instance.Format("Result_Error", "Error: 87"), Wpf.Ui.Controls.InfoBarSeverity.Error), await Run(87, "Deployment tool\r\n\r\nError: 87\r\n\r\n"));
        Assert.Equal((Loc.Instance.Format("Result_Error", "5"), Wpf.Ui.Controls.InfoBarSeverity.Error), await Run(5, " \r\n"));
    }

    /// <summary>
    /// Clean selected is off while nothing with a size is ticked (also right after a cleanup, when the ticked categories
    /// are empty): pressed, it would do nothing at all. A tick on a category with something in it turns it on.
    /// </summary>
    [Fact]
    public void CleanSelectedIsOffWhileNothingWithASizeIsTicked()
    {
        using var app = new AppFixture();
        var cleanup = new CleanupViewModel(app.Host, app.Services, app.Dialogs);
        Assert.False(cleanup.CleanCommand.CanExecute(null));
        // Nothing is read yet: "Tick something in the list first." would be no answer.
        Assert.False(cleanup.NeedsATick);

        var full = Row("cleanup.windowsTemp", 4096);
        var empty = Row("cleanup.errorReports", 0);
        cleanup.Rows.Add(full);
        cleanup.Rows.Add(empty);
        var raised = 0;
        cleanup.CleanCommand.CanExecuteChanged += (_, _) => raised++;

        // As the check box does: the tick changes, then the command runs.
        cleanup.SelectionChangedCommand.Execute(null);
        Assert.True(raised > 0);
        Assert.True(cleanup.CleanCommand.CanExecute(null));
        Assert.False(cleanup.NeedsATick);
        Assert.Equal(Loc.Instance.Format("Cleanup_Total", CleanupViewModel.Size(4096), CleanupViewModel.Size(4096)), cleanup.TotalText);

        full.Checked = false;
        raised = 0;
        cleanup.SelectionChangedCommand.Execute(null);
        Assert.True(raised > 0);
        // Only the empty category is still ticked: nothing to clean.
        Assert.True(empty.Selected);
        Assert.False(cleanup.CleanCommand.CanExecute(null));
        Assert.True(cleanup.NeedsATick);
        Assert.Equal(Loc.Instance.Format("Cleanup_Total", CleanupViewModel.Size(0), CleanupViewModel.Size(4096)), cleanup.TotalText);

        full.Checked = true;
        cleanup.SelectionChangedCommand.Execute(null);
        Assert.True(cleanup.CleanCommand.CanExecute(null));
    }

    /// <summary>
    /// The confirmation names every folder a category empties, whatever the technical details switch shows on the page:
    /// Settings promises them in every confirmation, and this is the page that deletes for good.
    /// </summary>
    [Fact]
    public void TheConfirmationNamesTheFolders()
    {
        var temp = Row("cleanup.windowsTemp", 4096);
        var reports = Row("cleanup.errorReports", 2048);

        var list = CleanupViewModel.ConfirmList([temp, reports]);

        Assert.Equal($"{temp.Title}: {CleanupViewModel.Size(4096)}\n{temp.FoldersText}\n\n{reports.Title}: {CleanupViewModel.Size(2048)}\n{reports.FoldersText}", list);
        Assert.Contains(@"C:\nowhere\cleanup.windowsTemp", list);
    }

    /// <summary>
    /// The two cards below the list clean one thing each: their confirmations name it as the card does, and the button does
    /// not speak of the ticked categories above.
    /// </summary>
    [Fact]
    public async Task TheCardsBelowTheListAskAboutThemselves()
    {
        using var app = new AppFixture();
        app.Dialogs.Answer = false;
        var cleanup = new CleanupViewModel(app.Host, app.Services, app.Dialogs);
        await cleanup.ComponentCleanupCommand.ExecuteAsync(null);
        await cleanup.DeliveryOptimizationCleanupCommand.ExecuteAsync(null);
        Assert.Equal([Loc.Instance["Cleanup_ComponentTitle"], Loc.Instance["Cleanup_DoTitle"]], app.Dialogs.Asked);
        Assert.All(app.Dialogs.AskedPrimary, p => Assert.Equal(Loc.Instance["Cleanup_RunClean"], p));
        Assert.Contains("StartComponentCleanup", app.Dialogs.AskedTexts[0], StringComparison.Ordinal);
    }
}
