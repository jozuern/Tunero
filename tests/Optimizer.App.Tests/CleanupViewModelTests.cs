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
    /// Clean selected is off while nothing with a size is ticked (also right after a cleanup, when the ticked categories
    /// are empty): pressed, it would do nothing at all. A tick on a category with something in it turns it on.
    /// </summary>
    [Fact]
    public void CleanSelectedIsOffWhileNothingWithASizeIsTicked()
    {
        using var app = new AppFixture();
        var cleanup = new CleanupViewModel(app.Host, app.Services, app.Dialogs);
        Assert.False(cleanup.CleanCommand.CanExecute(null));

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
        Assert.Equal(Loc.Instance.Format("Cleanup_Total", CleanupViewModel.Size(4096)), cleanup.TotalText);

        full.Checked = false;
        raised = 0;
        cleanup.SelectionChangedCommand.Execute(null);
        Assert.True(raised > 0);
        // Only the empty category is still ticked: nothing to clean.
        Assert.True(empty.Selected);
        Assert.False(cleanup.CleanCommand.CanExecute(null));
        Assert.Equal(Loc.Instance.Format("Cleanup_Total", CleanupViewModel.Size(0)), cleanup.TotalText);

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
}
