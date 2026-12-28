using System.IO;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Platform;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;
using Optimizer.Core.Updates;

namespace Optimizer.App.Tests;

/// <summary>
/// The re-apply task's run around its scan (the changes themselves: Optimizer.Core.Tests' ReapplyTaskTests), and what the
/// box says when the window cannot open. Everything on the fakes of <see cref="AppFixture"/>; no scan runs.
/// </summary>
public sealed class ReapplyRunTests : IDisposable
{
    private const string Exe = @"C:\Program Files\Tunero\Tunero.exe";
    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    private AppServices As(string processSid, string? sessionSid) => new(_fx.Pc.Context, _fx.Pc.Store,
        new ElevationInfo(true, "process", processSid, null, sessionSid, AdministratorProtection: false), _fx.Pc.RestorePoints, _fx.Pc.ChangeLock, _fx.Services.Os);

    /// <summary>Started as SYSTEM without an account (by hand, or with one that is no person's): SYSTEM's own settings are never read or changed for the user's.</summary>
    [Fact]
    public async Task ARunAsSystemThatNamesNoAccountDoesNothing()
    {
        var log = Path.Combine(_fx.ProfileFolder, "run.txt");
        Assert.Equal(CommandLineApply.Done, await CommandLineApply.ReapplyAsync(As("S-1-5-18", null), log));
        Assert.Contains(Loc.Instance["Cli_AccountNotSignedIn"], File.ReadAllText(log), StringComparison.Ordinal);
        Assert.Empty(_fx.Pc.Tasks.Xml);
    }

    private void RegisterOlderTask(string exe = Exe) => RegisterOlderTask(_fx, exe);

    /// <summary>The task as 1.8.5 registered it for this fixture's account, with its backup.</summary>
    internal static void RegisterOlderTask(AppFixture fx, string exe = Exe)
    {
        var action = new OwnTaskAction { Path = ReapplyTask.TaskPath(AppFixture.UserSid), Xml = File.ReadAllText(RepoPaths.Of185("task.xml")).Replace(Exe, exe, StringComparison.Ordinal) };
        action.Apply(fx.Pc.Context);
        fx.Pc.Store.Save(new() { TweakId = ReapplyTask.TweakId, Entries = [new() { TargetKey = action.TargetKey, Description = "task", Original = StoredValue.Missing, Applied = action.Desired(fx.Pc.Context) }] });
    }

    /// <summary>A copy that says itself who can change it: whether Tunero is installed on the PC that runs the tests must not count.</summary>
    private static InstallFacts Installed(bool isAdminOnly) => new(Exe, isPublishedExe: true, elevated: true, () => null, null, _ => isAdminOnly);

    /// <summary>The task starts the exe elevated without asking: only one that nobody but an administrator can change.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATaskIsOnlyForACopyThatOnlyAdministratorsCanChange(bool isAdminOnly) => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture(system => system with { Install = Installed(isAdminOnly) });
        RegisterOlderTask(window.App);
        Assert.Equal(isAdminOnly, window.Vm.ReapplyAvailable);
        await window.Vm.RenewReapplyTaskAsync();
        Assert.Equal(isAdminOnly, TaskIsRenewed(window.App));
    });

    internal static bool TaskIsRenewed(AppFixture fx) => fx.Pc.Tasks.Xml[ReapplyTask.TaskPath(AppFixture.UserSid)].Contains(ReapplyTask.AccountArgument, StringComparison.Ordinal);

    /// <summary>The old task's own run replaces it; today's, which runs as SYSTEM, has nothing to replace and must not register anything for itself.</summary>
    [Theory]
    [InlineData(AppFixture.UserSid, true)]
    [InlineData("S-1-5-18", false)]
    public async Task OnlyTheUsersOwnRunRenewsTheTask(string processSid, bool renewed)
    {
        RegisterOlderTask();
        await CommandLineApply.RenewTaskAsync(As(processSid, AppFixture.UserSid), Exe);
        Assert.Equal(renewed, TaskIsRenewed(_fx));
    }

    /// <summary>
    /// The version before the update can still come back, and it knows neither the new task nor its arguments: the task keeps
    /// its form until the update is through, also in the task's own run at the next sign-in.
    /// </summary>
    [Fact]
    public async Task ATaskKeepsItsFormWhileTheVersionBeforeCanComeBack()
    {
        var exe = Path.Combine(_fx.ProfileFolder, "Tunero.exe");
        File.WriteAllText(exe + ".old", "the version before");
        RegisterOlderTask(exe);
        await CommandLineApply.RenewTaskAsync(_fx.Services, exe);
        Assert.False(TaskIsRenewed(_fx));

        new UpdateFallback(exe, Path.Combine(_fx.ProfileFolder, "updates"), new(2, 0, 0)).Finish();
        await CommandLineApply.RenewTaskAsync(_fx.Services, exe);
        Assert.True(TaskIsRenewed(_fx));
    }

    /// <summary>
    /// The first scan of an updated version failed: the version before it stays, with the task it knows, until a scan has
    /// worked. That one ends the update, also when it is the second.
    /// </summary>
    [Fact]
    public void TheFirstScanThatWorksEndsTheUpdate() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture(system => system with { Install = Installed(isAdminOnly: true) });
        RegisterOlderTask(window.App);
        var (exe, updates) = (Path.Combine(window.App.ProfileFolder, "Tunero.exe"), Path.Combine(window.App.ProfileFolder, "updates"));
        File.WriteAllText(exe + ".old", "the version before");
        UpdateFallback Start() => new(exe, updates, new(2, 0, 0), _ => true, _ => new(1, 8, 5), _ => 1);
        var fallback = Start();
        Assert.Null(fallback.Begin());

        window.Scan.Fails = run => run == 1;
        var scan = window.Vm.ScanAsync();
        var update = window.Vm.FinishUpdateAsync(fallback);
        await scan;
        await window.Settled();
        Assert.Equal((false, true, true, false), (update.IsCompleted, fallback.Available, File.Exists(exe + ".old"), TaskIsRenewed(window.App)));

        await window.Vm.ScanAsync();
        await update;
        Assert.Equal((false, false, true), (fallback.Available, File.Exists(exe + ".old"), TaskIsRenewed(window.App)));
        Assert.Empty(Directory.EnumerateFiles(updates));
    });

    /// <summary>Another Tunero is changing the PC: the task stays as it is until the next start, and nothing fails.</summary>
    [Fact]
    public async Task ATaskIsNotRenewedBesideAnotherChange()
    {
        RegisterOlderTask();
        _fx.Pc.ChangeLock.HeldByOther = true;
        await CommandLineApply.RenewTaskAsync(_fx.Services, Exe);
        Assert.False(TaskIsRenewed(_fx));
    }

    /// <summary>The app that undoes changes by click did not start: its error names the way without the window and other versions, and the one before the update only while it is there.</summary>
    [Fact]
    public void TheErrorOfAFailedStartNamesTheWaysOut()
    {
        var text = App.StartFailedText("Something broke.", Exe, previousIsThere: false);
        Assert.StartsWith("Something broke.", text, StringComparison.Ordinal);
        Assert.Contains($"\"{Exe}\" --undo-all", text, StringComparison.Ordinal);
        Assert.Contains("https://github.com/jozuern/Tunero/releases", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Loc.Instance["Startup_FailedPrevious"], text, StringComparison.Ordinal);
        Assert.EndsWith(Loc.Instance["Startup_FailedPrevious"], App.StartFailedText("Something broke.", Exe, previousIsThere: true), StringComparison.Ordinal);
    }
}
