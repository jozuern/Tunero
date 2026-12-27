using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// The Tools page (<see cref="ToolsViewModel"/>): start priority rules go through the engine (confirmation, backup) into
/// Image File Execution Options in the registry sandbox, Remove undoes a rule of this app and backs up a rule of another
/// program before removing it, and a quick fix runs as the only change. The features are the test's list; DISM and the quick fix's tools are the fake
/// process runner; nothing starts.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ToolsViewModelTests : IDisposable
{
    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    private static string PerfOptions(string exe) => $@"{StartupScanner.Ifeo}\{exe}\PerfOptions";

    private StoredValue Cpu(string exe) => RegistryValue.Read(_fx.Pc.Registry, Hive.Machine, PerfOptions(exe), "CpuPriorityClass");

    private async Task<ToolsViewModel> Page()
    {
        var page = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs)
        {
            ReadFeatures = () => new Dictionary<string, string> { ["VirtualMachinePlatform"] = "Enabled" },
        };
        await page.EnsureLoadedAsync();
        return page;
    }

    /// <summary>The page shows the features it was given, not this PC's.</summary>
    [Fact]
    public async Task TheFeaturesComeFromTheReader() => Assert.Single((await Page()).Features);

    /// <summary>
    /// A repair's report stays in its card when the page reads its features again (F5, or a change made elsewhere): chkdsk
    /// takes minutes, and its report went to a row that was no longer shown.
    /// </summary>
    [Fact]
    public async Task TheReportOfARepairSurvivesAReload()
    {
        var page = await Page();
        var row = page.QuickFixRows[0];
        row.Output = "Windows has scanned the file system and found no problems.";
        await page.ReloadAsync();
        Assert.Same(row, page.QuickFixRows[0]);
        Assert.NotNull(page.QuickFixRows[0].Output);
    }

    private static void Pick(ToolsViewModel page, CpuPriority cpu) => page.NewPriority = page.PriorityChoices.Single(c => c.Key == cpu.ToString());

    [Fact]
    public async Task AProgramPathIsNoRuleName()
    {
        var page = await Page();
        page.NewPriorityExe = @"C:\Games\game.exe";
        await page.AddPriorityRuleCommand.ExecuteAsync(null);

        Assert.Equal(Loc.Instance["Prio_InvalidName"], page.PriorityNote);
        Assert.Equal(0, _fx.Dialogs.ConfirmApplyCalls);
        Assert.Empty(ProgramPriority.Read(_fx.Pc.Registry));
    }

    /// <summary>Add rule waits for a program name: with an empty field it would only show a note about a folder.</summary>
    [Fact]
    public async Task AddRuleWaitsForAProgram()
    {
        var page = await Page();
        Assert.False(page.AddPriorityRuleCommand.CanExecute(null));
        page.NewPriorityExe = "   ";
        Assert.False(page.AddPriorityRuleCommand.CanExecute(null));
        page.NewPriorityExe = "game.exe";
        Assert.True(page.AddPriorityRuleCommand.CanExecute(null));
        page.NewPriorityExe = "";
        Assert.False(page.AddPriorityRuleCommand.CanExecute(null));
    }

    [Fact]
    public async Task ARuleIsAddedListedAndRemovedByItsUndo()
    {
        var page = await Page();
        page.NewPriorityExe = "game.exe";
        Pick(page, CpuPriority.High);
        await page.AddPriorityRuleCommand.ExecuteAsync(null);

        Assert.Equal(((int)CpuPriority.High).ToString(System.Globalization.CultureInfo.InvariantCulture), Cpu("game.exe").Data);
        var row = Assert.Single(page.PriorityRules);
        Assert.Equal(("game.exe", Loc.Instance["Prio_High"]), (row.Exe, row.CpuText));
        Assert.Equal("", page.NewPriorityExe);
        var ours = ProgramPriority.Tweak("game.exe", CpuPriority.High, lowIo: false);
        Assert.True(_fx.Services.Store.Exists(ours.Id));

        // Remove on a rule of this app is its undo: the key is as before, and no second change is left on Changes.
        await page.RemovePriorityRuleCommand.ExecuteAsync(row);
        Assert.True(_fx.Dialogs.ConfirmApplyRequests[^1].IsUndo);
        Assert.False(Cpu("game.exe").Existed);
        Assert.Empty(page.PriorityRules);
        Assert.False(_fx.Services.Store.Exists(ours.Id));
        Assert.False(_fx.Services.Store.Exists(ProgramPriority.RemoveTweak("game.exe").Id));
    }

    [Fact]
    public async Task RemovingAnotherProgramsRuleBacksItUp()
    {
        // Set by another tool: Realtime, which this app does not offer.
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, PerfOptions("other.exe"), "CpuPriorityClass", "dword", "4");
        var page = await Page();
        var row = Assert.Single(page.PriorityRules);
        Assert.Equal(Loc.Instance.Format("Prio_Other", 4), row.CpuText);

        await page.RemovePriorityRuleCommand.ExecuteAsync(row);
        Assert.False(_fx.Dialogs.ConfirmApplyRequests[^1].IsUndo);
        Assert.False(Cpu("other.exe").Existed);
        Assert.Empty(page.PriorityRules);

        // The removal is a change with the old value as its original: undoing it brings the rule back.
        var remove = ProgramPriority.RemoveTweak("other.exe");
        Assert.True(await _fx.Runner.UndoAsync(remove));
        Assert.Equal("4", Cpu("other.exe").Data);
    }

    [Fact]
    public async Task ACancelledRuleKeepsTheForm()
    {
        var page = await Page();
        _fx.Dialogs.ConfirmApplyResult = null;
        page.NewPriorityExe = "game.exe";
        await page.AddPriorityRuleCommand.ExecuteAsync(null);

        Assert.Equal(1, _fx.Dialogs.ConfirmApplyCalls);
        Assert.Equal("game.exe", page.NewPriorityExe);
        Assert.False(Cpu("game.exe").Existed);
        Assert.Empty(page.PriorityRules);
    }

    [Fact]
    public async Task AQuickFixWaitsItsTurnLikeAChange()
    {
        var page = await Page();
        var dns = page.QuickFixRows.Single(r => r.Fix.Id == "Dns");
        static bool Flushed(IEnumerable<string> calls) => calls.Any(c => c.EndsWith("ipconfig.exe /flushdns", StringComparison.OrdinalIgnoreCase));

        // Another change runs: the fix does not start and the page says why.
        ChangeGate.Instance.Busy = true;
        await page.RunQuickFixCommand.ExecuteAsync(dns);
        Assert.False(Flushed(_fx.Pc.Processes.Calls));
        Assert.Contains((Loc.Instance["Change_Busy"], InfoBarSeverity.Warning), _fx.Host.Results);

        ChangeGate.Instance.Busy = false;
        await page.RunQuickFixCommand.ExecuteAsync(dns);
        Assert.True(Flushed(_fx.Pc.Processes.Calls));
        Assert.Contains((Loc.Instance["Quick_DnsDone"], InfoBarSeverity.Success), _fx.Host.Results);
    }

    /// <summary>
    /// While another change runs, the tools that ask first say so at once: nobody reads and confirms a question only to
    /// be refused afterwards (as on Remove apps and Cleanup).
    /// </summary>
    [Fact]
    public async Task WhileAnotherChangeRunsNoToolAsks()
    {
        var page = await Page();
        var winsock = page.QuickFixRows.Single(r => r.Fix.Id == "Winsock");
        Assert.True(winsock.Fix.Confirm);
        // The page's own read of the Windows features has run by now: only what the three commands start counts.
        var started = _fx.Pc.Processes.Calls.Count;
        ChangeGate.Instance.Busy = true;
        try
        {
            await page.RepairUpdateCommand.ExecuteAsync(null);
            await page.RunQuickFixCommand.ExecuteAsync(page.QuickRestartRows.Single(r => r.Key == "Quick_Explorer"));
            await page.RunQuickFixCommand.ExecuteAsync(winsock);
        }
        finally
        {
            ChangeGate.Instance.Busy = false;
        }
        Assert.Empty(_fx.Dialogs.Asked);
        Assert.Equal(started, _fx.Pc.Processes.Calls.Count);
        Assert.Equal(3, _fx.Host.Results.Count(r => r == (Loc.Instance["Change_Busy"], InfoBarSeverity.Warning)));
    }

    /// <summary>
    /// The network fixes in the order to try them: the flush and the address renewal first, the resets that need a
    /// restart last (the caption above them says to go from top to bottom).
    /// </summary>
    [Fact]
    public async Task NetworkFixesGoFromTheGentlestToTheResets()
    {
        var page = await Page();
        var rows = page.QuickNetworkRows.ToList();
        Assert.Equal(["Dns", "IpRenew", "Winsock", "TcpIpReset"], rows.Select(r => r.Fix.Id));
        var firstRestart = rows.FindIndex(r => r.NeedsRestart);
        Assert.All(rows.Skip(firstRestart), r => Assert.True(r.NeedsRestart, r.Fix.Id));
    }

    /// <summary>
    /// The rule of another program was removed here; a rule of one's own for the same program replaces that change (both
    /// write the same values) instead of being refused as a conflict, and keeps the first program's rule as the original.
    /// </summary>
    [Fact]
    public async Task ARuleCanFollowTheRemovalOfAnotherPrograms()
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, PerfOptions("game.exe"), "CpuPriorityClass", "dword", "4");
        var page = await Page();
        await page.RemovePriorityRuleCommand.ExecuteAsync(Assert.Single(page.PriorityRules));
        Assert.Empty(page.PriorityRules);

        page.NewPriorityExe = "game.exe";
        Pick(page, CpuPriority.High);
        await page.AddPriorityRuleCommand.ExecuteAsync(null);
        Assert.Equal(((int)CpuPriority.High).ToString(System.Globalization.CultureInfo.InvariantCulture), Cpu("game.exe").Data);
        var ours = ProgramPriority.Tweak("game.exe", CpuPriority.High, lowIo: false);
        Assert.False(_fx.Services.Store.Exists(ProgramPriority.RemoveTweak("game.exe").Id));
        Assert.True(await _fx.Runner.UndoAsync(ours));
        Assert.Equal("4", Cpu("game.exe").Data);
    }
}
