using System.Text.Json;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.History;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// Every entry point leaves its line in the history: the runner's changes, an import as one run, the command line, and what
/// the pages do outside the engine. On the engine's fakes; nothing starts.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class HistoryPagesTests : IDisposable
{
    private static readonly System.Resources.ResourceManager Strings = new("Optimizer.App.Resources.Strings", typeof(Loc).Assembly);

    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    private List<HistoryRecord> Records => [.. _fx.Services.History.Read()];

    private static TweakDefinition Test(string name) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = @"SOFTWARE\TuneroTest\Pages", Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    /// <summary>The import applies a batch, then single changes with their own confirmation, then removes apps: one run around all of it.</summary>
    [Fact]
    public void AnImportIsOneRunAndAPickedUndoIsAnother() => SingleThread.Run(async () =>
    {
        _fx.Pc.RestorePoints.Enabled = true;
        using (_fx.Services.History.BeginRun())
        {
            await _fx.Runner.ApplyBatchAsync([Test("a"), Test("b")], "title", "summary");
            await _fx.Runner.ApplyAsync(Test("c"));
        }
        await _fx.Runner.UndoBatchAsync([Test("a"), Test("b")]);
        var runs = HistoryRuns.From(Records);
        Assert.Equal(2, runs.Count);
        Assert.Equal(["test.a", "test.b", "test.c"], runs[1].Records.OfType<ChangeRecord>().Select(r => r.Tweak).Where(t => t.StartsWith("test.", StringComparison.Ordinal)));
        // The newest first, as Undo all does.
        Assert.Equal(["test.b", "test.a"], runs[0].Records.Cast<UndoRecord>().Select(r => r.Tweak));
        Assert.All(runs, r => Assert.Equal(HistorySource.Window, r.Source));
        // A cancelled confirmation leaves nothing.
        _fx.Dialogs.ConfirmApplyResult = null;
        await _fx.Runner.ApplyAsync(Test("d"));
        Assert.Equal(2, HistoryRuns.From(Records).Count);
    });

    [Fact]
    public async Task TheCommandLineSaysSo()
    {
        await _fx.Services.Session.ApplyAsync(Test("a"), _fx.Host.Facts, new ApplyOptions { ContinueWithoutRestorePoint = true, WithoutRestorePoint = true }, () => RestorePointChoice.Continue);
        Assert.Equal(CommandLineApply.Done, await CommandLineApply.UndoAllAsync(_fx.Services, null));
        var undo = Assert.Single(Records.OfType<UndoRecord>());
        Assert.Equal(("test.a", HistorySource.CommandLine, HistoryResult.Done), (undo.Tweak, undo.Source, undo.Result));
        // The title comes from the record, for a tweak no catalog knows.
        Assert.Equal("test.a", ChangeRunner.TitleOf(undo, "en"));
    }

    /// <summary>Windows installs an update at that moment: the message says so and what to do, instead of an error code only.</summary>
    [Fact]
    public async Task AFixThatMeetsAnotherInstallationSaysToTryAgain()
    {
        var tools = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs) { ReadFeatures = () => new Dictionary<string, string>() };
        await tools.EnsureLoadedAsync();
        _fx.Pc.Processes.Handler = (_, _) => (1, "Virus and spyware definitions update was completed with errors. (0x80070652)");
        await tools.RunQuickFixCommand.ExecuteAsync(tools.QuickFixRows.Single(r => r.Fix.Id == "DefenderUpdate"));
        Assert.Contains(Loc.Instance["Quick_InstallRunning"], _fx.Host.Results[^1].Text);
        Assert.DoesNotContain("completed with errors", _fx.Host.Results[^1].Text);
    }

    /// <summary>The report of chkdsk, reagentc or winget stands in the card: the result bar says where, and announces no text that is not there.</summary>
    [Theory, InlineData("DiskScan"), InlineData("RecoveryEnable"), InlineData("WingetSourceReset")]
    public async Task AFixWithAReportSaysWhereItIs(string id)
    {
        var tools = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs) { ReadFeatures = () => new Dictionary<string, string>() };
        await tools.EnsureLoadedAsync();
        _fx.Pc.Processes.Handler = (_, _) => (0, "REAGENTC.EXE: Operation Successful.");
        var row = tools.QuickFixRows.Single(r => r.Fix.Id == id);
        await tools.RunQuickFixCommand.ExecuteAsync(row);
        if (id != "WingetSourceReset") Assert.Contains("Operation Successful", row.Output, StringComparison.Ordinal);
        foreach (var lang in new[] { "en", "de" })
            Assert.EndsWith(".", Strings.GetString($"Quick_{id}Done", System.Globalization.CultureInfo.GetCultureInfo(lang))!, StringComparison.Ordinal);
    }

    /// <summary>Checking a disk takes minutes. The view or the language was changed meanwhile, which makes new cards: the report was written into the old one.</summary>
    [Fact]
    public async Task AReportFindsItsCardAfterTheViewChanged()
    {
        var tools = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs) { ReadFeatures = () => new Dictionary<string, string>() };
        await tools.EnsureLoadedAsync();
        var row = tools.QuickFixRows.Single(r => r.Fix.Id == "DiskScan");
        _fx.Pc.Processes.Handler = (_, _) =>
        {
            tools.RebuildRepairs();
            return (0, "Windows has scanned the file system and found no problems.");
        };
        await tools.RunQuickFixCommand.ExecuteAsync(row);
        var now = tools.QuickFixRows.Single(r => r.Fix.Id == "DiskScan");
        Assert.NotSame(row, now);
        Assert.Contains("no problems", now.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepairsAndCleanupsAreRecordedWithTheirResult()
    {
        var tools = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs) { ReadFeatures = () => new Dictionary<string, string>() };
        await tools.EnsureLoadedAsync();
        await tools.RunQuickFixCommand.ExecuteAsync(tools.QuickFixRows.Single(r => r.Fix.Id == "Dns"));
        _fx.Pc.Processes.Handler = (_, _) => (1, "failed");
        await tools.RunQuickFixCommand.ExecuteAsync(tools.QuickFixRows.Single(r => r.Fix.Id == "Dns"));
        var cleanup = new CleanupViewModel(_fx.Host, _fx.Services, _fx.Dialogs);
        await cleanup.ComponentCleanupCommand.ExecuteAsync(null);
        _fx.Pc.Processes.Handler = (_, _) => (0, "");
        await cleanup.ComponentCleanupCommand.ExecuteAsync(null);

        Assert.Equal([("Dns", HistoryResult.Done), ("Dns", HistoryResult.Failed)], Records.OfType<QuickFixRecord>().Select(r => (r.Fix, r.Result)));
        // Only the one that worked cleaned anything; DISM does not say how much.
        var cleaned = Assert.Single(Records.OfType<CleanupRecord>());
        Assert.Null(cleaned.Bytes);
        Assert.Equal([OtherAreas.ComponentStore], cleaned.Areas);
    }

    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>A program counts as uninstalled when it left the list, not when its uninstaller ended.</summary>
    [Fact]
    public async Task AProgramIsRecordedOnceItIsGone()
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\Contoso", "DisplayName", "string", "Contoso Tool");
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\Contoso", "UninstallString", "string", @"""C:\Program Files\Contoso\uninstall.exe""");
        var page = new ProgramsViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            RunUninstaller = (_, _) => Task.FromResult<int?>(0),
            FindProblem = _ => null, // the uninstaller of this test is not on the drive
            LeftoverSearch = _ => Task.CompletedTask,
        };
        await page.LoadProgramsCommand.ExecuteAsync(null);
        await page.UninstallProgramCommand.ExecuteAsync(Assert.Single(page.ProgramRows));
        Assert.Empty(Records);

        using (var key = _fx.Pc.Registry.Open(Hive.Machine, Uninstall, writable: true)!) key.DeleteSubKeyTree("Contoso");
        await page.LoadProgramsCommand.ExecuteAsync(null);
        await SingleThread.Until(() => Records.Count > 0, "the record");
        Assert.Equal("Contoso Tool", Assert.IsType<ProgramUninstalledRecord>(Assert.Single(Records)).Name);
    }
}
