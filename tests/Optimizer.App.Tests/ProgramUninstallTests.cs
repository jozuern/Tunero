using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// Remove apps &gt; Installed programs with a fake uninstaller: nothing is started, the programs are entries in the
/// registry sandbox and the leftover search is the test's own. Stop ends a queue whose uninstaller does not return, a
/// program that goes after its uninstaller ended is checked for leftovers at the next read, and a read keeps the rows of
/// programs that did not change.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ProgramUninstallTests : IDisposable
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly AppFixture _fx = new();

    /// <summary>The programs the page looked for leftovers of, one list per search.</summary>
    private readonly List<IReadOnlyList<DesktopProgram>> _leftoverSearches = [];

    public void Dispose() => _fx.Dispose();

    private void Install(string name, string version = "1.0")
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\{name}", "DisplayName", "string", name);
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\{name}", "DisplayVersion", "string", version);
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\{name}", "UninstallString", "string", $@"""C:\Program Files\{name}\uninstall.exe""");
    }

    private void Remove(string name)
    {
        using var key = _fx.Pc.Registry.Open(Hive.Machine, Uninstall, writable: true)!;
        key.DeleteSubKeyTree(name);
    }

    private async Task<ProgramsViewModel> Page(Func<UninstallCommand, CancellationToken, Task<int?>> uninstaller)
    {
        var page = new ProgramsViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            RunUninstaller = uninstaller,
            LeftoverSearch = removed =>
            {
                _leftoverSearches.Add(removed);
                return Task.CompletedTask;
            },
        };
        await page.LoadProgramsCommand.ExecuteAsync(null);
        return page;
    }

    /// <summary>
    /// A quiet uninstaller that hangs without a window: Stop ends the queue (it held the change gate, so nothing else could
    /// run and the window could not close). The uninstaller itself is left alone; its row says it may still run.
    /// </summary>
    [Fact]
    public async Task StopEndsAQueueWhoseUninstallerDoesNotReturn()
    {
        Install("Contoso Tool");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = await Page(async (_, ct) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        });
        var row = Assert.Single(page.ProgramRows);
        row.IsSelected = true;

        var queue = page.UninstallSelectedCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(page.IsQueueRunning);
        Assert.True(ChangeGate.Instance.Busy);

        page.StopQueueCommand.Execute(null);
        await queue.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.False(page.IsQueueRunning);
        Assert.False(ChangeGate.Instance.Busy);
        Assert.Equal(Loc.Instance["Programs_MaybeStillRunning"], Assert.Single(page.ProgramRows).StateText);
        Assert.Contains((Loc.Instance.Format("Programs_BulkDone", 0, 1), InfoBarSeverity.Warning), _fx.Host.Results);
        Assert.DoesNotContain(_fx.Host.Results, r => r.Severity == InfoBarSeverity.Error);
    }

    /// <summary>
    /// An uninstaller that starts a copy of itself and ends at once (exit code 0, the program still listed): once the
    /// program is gone, the next read of the list looks for what it left behind, as the queue does.
    /// </summary>
    [Fact]
    public async Task AProgramThatGoesAfterItsUninstallerEndedIsCheckedForLeftovers()
    {
        Install("Contoso Tool");
        Install("Other App");
        var page = await Page((_, _) => Task.FromResult<int?>(0));
        var row = page.ProgramRows.Single(r => r.Name == "Contoso Tool");

        await page.UninstallProgramCommand.ExecuteAsync(row);
        Assert.Equal(Loc.Instance["Programs_MaybeStillRunning"], page.ProgramRows.Single(r => r.Name == "Contoso Tool").StateText);
        Assert.Empty(_leftoverSearches);
        // The Overview's next scan reads the installed programs and games again, which a rescan after a change else reuses.
        Assert.Equal([StaleParts.Current | StaleParts.Programs], _fx.Host.Stale);

        // Refresh while it still runs: nothing yet.
        await page.LoadProgramsCommand.ExecuteAsync(null);
        Assert.Empty(_leftoverSearches);

        Remove("Contoso Tool");
        await page.LoadProgramsCommand.ExecuteAsync(null);
        var searched = Assert.Single(_leftoverSearches);
        Assert.Equal("Contoso Tool", Assert.Single(searched).Name);
        Assert.Equal(Loc.Instance.Format("Programs_RemovedName", "Contoso Tool"), page.ProgramsText);

        // Once only.
        await page.LoadProgramsCommand.ExecuteAsync(null);
        Assert.Single(_leftoverSearches);
    }

    /// <summary>
    /// The first try left the program listed (its uninstaller may still run); a second try removes it. Its leftovers are
    /// searched once, not once by the uninstall and once more by the read of the list that still waited for it to go.
    /// </summary>
    [Fact]
    public async Task ASecondTryThatRemovesAWaitingProgramSearchesItsLeftoversOnce()
    {
        Install("Contoso Tool");
        var tries = 0;
        var page = await Page((_, _) =>
        {
            if (++tries == 2) Remove("Contoso Tool");
            return Task.FromResult<int?>(0);
        });

        await page.UninstallProgramCommand.ExecuteAsync(Assert.Single(page.ProgramRows));
        Assert.Equal(Loc.Instance["Programs_MaybeStillRunning"], Assert.Single(page.ProgramRows).StateText);
        Assert.Empty(_leftoverSearches);

        await page.UninstallProgramCommand.ExecuteAsync(Assert.Single(page.ProgramRows));
        Assert.Empty(page.ProgramRows);
        Assert.Equal("Contoso Tool", Assert.Single(Assert.Single(_leftoverSearches)).Name);
    }

    /// <summary>
    /// A read keeps the row of a program that did not change (an uninstall may be writing to it); a program that changed
    /// gets a new row that keeps its tick.
    /// </summary>
    [Fact]
    public async Task ARefreshKeepsTheRowsOfUnchangedPrograms()
    {
        Install("Contoso Tool");
        Install("Other App");
        var page = await Page((_, _) => Task.FromResult<int?>(0));
        var tool = page.ProgramRows.Single(r => r.Name == "Contoso Tool");
        var other = page.ProgramRows.Single(r => r.Name == "Other App");
        other.IsSelected = true;

        Install("Other App", version: "2.0");
        await page.LoadProgramsCommand.ExecuteAsync(null);

        Assert.Same(tool, page.ProgramRows.Single(r => r.Name == "Contoso Tool"));
        var updated = page.ProgramRows.Single(r => r.Name == "Other App");
        Assert.NotSame(other, updated);
        Assert.True(updated.IsSelected);
        Assert.Equal("2.0", updated.Program.Version);
        Assert.Equal(1, page.SelectedCount);
    }

    /// <summary>The size stands in a column of its own; a program that reports none says so there.</summary>
    [Fact]
    public void AProgramRowShowsItsSizeApart()
    {
        var sized = new ProgramRow(new DesktopProgram("Contoso Tool", "Contoso", "1.0", 1536, null, null, null, false, @"HKLM\X"));
        Assert.True(sized.HasSize);
        Assert.DoesNotContain(sized.SizeText, sized.Meta);
        var unknown = new ProgramRow(new DesktopProgram("Fabrikam", "Fabrikam", "2.0", null, null, null, null, false, @"HKLM\Y"));
        Assert.False(unknown.HasSize);
        Assert.Equal(Loc.Instance["Programs_SizeUnknown"], unknown.SizeText);
    }

    /// <summary>Sizes and dates follow a language switch: the row stays, its meta line is built in the new language.</summary>
    [Fact]
    public void AProgramRowRelabelsItsDates()
    {
        var language = Loc.Instance.Language;
        try
        {
            Loc.Instance.SetLanguage("en");
            var row = new ProgramRow(new DesktopProgram("Contoso Tool", "Contoso", "1.0", 1536, new DateTime(2026, 11, 27), null, null, false, @"HKLM\X"));
            var english = row.Meta;
            var changed = new List<string?>();
            row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            Loc.Instance.SetLanguage("de");
            row.Relabel();

            Assert.Contains(nameof(ProgramRow.Meta), changed);
            Assert.Contains("27.11.2026", row.Meta);
            Assert.NotEqual(english, row.Meta);
            Assert.Contains(nameof(ProgramRow.SizeText), changed);
            Assert.Equal(CleanupViewModel.Size(1536L * 1024), row.SizeText);
        }
        finally
        {
            Loc.Instance.SetLanguage(language);
        }
    }

    /// <summary>
    /// The Uninstall button of one program: Stop ends the wait for an uninstaller that hangs, as in the queue. It held the
    /// change gate, so nothing else could run and the window could not close.
    /// </summary>
    [Fact]
    public async Task StopEndsTheWaitForASingleUninstaller()
    {
        Install("Contoso Tool");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = await Page(async (_, ct) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        });
        var uninstall = page.UninstallProgramCommand.ExecuteAsync(Assert.Single(page.ProgramRows));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(_fx.Runner.Work.StopCommand.CanExecute(null));

        _fx.Runner.Work.StopCommand.Execute(null);
        await uninstall.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(ChangeGate.Instance.Busy);
        var row = Assert.Single(page.ProgramRows);
        Assert.Equal((Loc.Instance["Programs_MaybeStillRunning"], false), (row.StateText, row.IsRemoving));
        Assert.DoesNotContain(_fx.Host.Results, r => r.Severity == InfoBarSeverity.Error);

        // The uninstaller went on and finished: the next read looks for what it left behind.
        Remove("Contoso Tool");
        await page.LoadProgramsCommand.ExecuteAsync(null);
        Assert.Equal("Contoso Tool", Assert.Single(Assert.Single(_leftoverSearches)).Name);
    }

    /// <summary>The search for leftovers waits up to a minute for the folders to settle: other changes can run meanwhile.</summary>
    [Fact]
    public async Task TheSearchForLeftoversDoesNotHoldOtherChangesUp()
    {
        Install("Contoso Tool");
        bool? busy = null;
        var page = new ProgramsViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            RunUninstaller = (_, _) =>
            {
                Remove("Contoso Tool");
                return Task.FromResult<int?>(0);
            },
            LeftoverSearch = _ =>
            {
                busy = ChangeGate.Instance.Busy;
                return Task.CompletedTask;
            },
        };
        await page.LoadProgramsCommand.ExecuteAsync(null);
        await page.UninstallProgramCommand.ExecuteAsync(Assert.Single(page.ProgramRows));
        Assert.False(busy);
    }

    /// <summary>The next program can be uninstalled while the search still runs: its button was off for up to a minute, without a word.</summary>
    [Fact]
    public async Task TheSearchForLeftoversDoesNotHoldTheNextUninstallUp()
    {
        Install("Contoso Tool");
        var search = new TaskCompletionSource();
        var page = new ProgramsViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            RunUninstaller = (_, _) =>
            {
                Remove("Contoso Tool");
                return Task.FromResult<int?>(0);
            },
            LeftoverSearch = _ => search.Task,
        };
        await page.LoadProgramsCommand.ExecuteAsync(null);
        var row = Assert.Single(page.ProgramRows);
        var uninstall = page.UninstallProgramCommand.ExecuteAsync(row);
        Assert.Same(uninstall, await Task.WhenAny(uninstall, Task.Delay(TimeSpan.FromSeconds(5))));
        Assert.True(page.UninstallProgramCommand.CanExecute(row));
        search.SetResult();
    }

    private static LeftoverRow ShortcutRow(string path) => new(new Leftover(LeftoverKind.Shortcut, path, 0), "Contoso Tool");

    /// <summary>Two real files in a temp folder as leftovers; the move is the test's own, so nothing reaches the Recycle Bin.</summary>
    private static ProgramsViewModel WithLeftovers(FakePageHost host, AppServices services, FakeDialogs dialogs, string folder, Func<string, bool> recycle)
    {
        var page = new ProgramsViewModel(host, services, dialogs) { Recycle = recycle, ReadInUse = () => new OrphanEvidence([], []) };
        foreach (var name in new[] { "a.lnk", "b.lnk" })
        {
            var file = System.IO.Path.Combine(folder, name);
            System.IO.File.WriteAllText(file, "x");
            page.Leftovers.Add(ShortcutRow(file));
        }
        return page;
    }

    /// <summary>
    /// Leftovers go to the Recycle Bin as the only change, and an item Windows cannot move stays in the list while the
    /// others go: it ended the whole move with a crash report.
    /// </summary>
    [Fact]
    public async Task ALeftoverThatFailsDoesNotStopTheOthers()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("leftovers");
        try
        {
            bool? busy = null;
            var page = WithLeftovers(_fx.Host, _fx.Services, _fx.Dialogs, folder, path =>
            {
                busy = ChangeGate.Instance.Busy;
                if (path.EndsWith("a.lnk", StringComparison.Ordinal)) throw new InvalidOperationException("Recycle Bin operation failed");
                return true;
            });
            // Another change runs: said before the question, and nothing moves.
            ChangeGate.Instance.Busy = true;
            await page.RecycleLeftoversCommand.ExecuteAsync(null);
            ChangeGate.Instance.Busy = false;
            Assert.Empty(_fx.Dialogs.Asked);
            Assert.Null(busy);

            await page.RecycleLeftoversCommand.ExecuteAsync(null);
            Assert.True(busy);
            Assert.DoesNotContain(Loc.Instance.Format("Storage_RecycleOtherAccount", @"PC\Tester"), Assert.Single(_fx.Dialogs.AskedTexts), StringComparison.Ordinal);
            Assert.Equal(Loc.Instance["Leftovers_Failed"], Assert.Single(page.Leftovers).StateText);
            Assert.Contains((Loc.Instance.Format("Leftovers_Recycled", 1), InfoBarSeverity.Warning), _fx.Host.Results);
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }

    /// <summary>Under a separate administrator account the items land in that account's bin: the question does not promise that they can be restored.</summary>
    [Fact]
    public async Task ASeparateAdministratorIsToldWhoseRecycleBinItIs()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("leftovers");
        try
        {
            var services = new AppServices(_fx.Pc.Context, _fx.Pc.Store,
                new ElevationInfo(true, @"PC\Admin", "S-1-5-21-1-2-3-500", @"PC\Tester", AppFixture.UserSid, AdministratorProtection: false),
                _fx.Pc.RestorePoints, _fx.Pc.ChangeLock, _fx.Host.Profile!.Os);
            var page = WithLeftovers(new FakePageHost(services, _fx.Dialogs), services, _fx.Dialogs, folder, _ => true);
            await page.RecycleLeftoversCommand.ExecuteAsync(null);
            var text = Assert.Single(_fx.Dialogs.AskedTexts);
            Assert.EndsWith(Loc.Instance.Format("Storage_RecycleOtherAccount", @"PC\Admin"), text, StringComparison.Ordinal);
            Assert.DoesNotContain(Loc.Instance.Format("Leftovers_ConfirmText", 2), text, StringComparison.Ordinal);
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }
}
