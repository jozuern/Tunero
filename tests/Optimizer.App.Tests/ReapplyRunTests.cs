using System.IO;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;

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

    private void RegisterOlderTask()
    {
        var xml = ReapplyTask.Xml(Exe, AppFixture.UserSid).Replace($" {ReapplyTask.AccountArgument} {AppFixture.UserSid}", "", StringComparison.Ordinal);
        var action = new OwnTaskAction { Path = ReapplyTask.TaskPath(AppFixture.UserSid), Xml = xml };
        action.Apply(_fx.Pc.Context);
        _fx.Pc.Store.Save(new() { TweakId = ReapplyTask.TweakId, Entries = [new() { TargetKey = action.TargetKey, Description = "task", Original = StoredValue.Missing, Applied = action.Desired(_fx.Pc.Context) }] });
    }

    /// <summary>The old task's own run replaces it; today's, which runs as SYSTEM, has nothing to replace and must not register anything for itself.</summary>
    [Theory]
    [InlineData(AppFixture.UserSid, true)]
    [InlineData("S-1-5-18", false)]
    public async Task OnlyTheUsersOwnRunRenewsTheTask(string processSid, bool renewed)
    {
        RegisterOlderTask();
        await CommandLineApply.RenewTaskAsync(As(processSid, AppFixture.UserSid), Exe);
        Assert.Equal(renewed, _fx.Pc.Tasks.Xml[ReapplyTask.TaskPath(AppFixture.UserSid)].Contains(ReapplyTask.AccountArgument, StringComparison.Ordinal));
    }

    /// <summary>Another Tunero is changing the PC: the task stays as it is until the next start, and nothing fails.</summary>
    [Fact]
    public async Task ATaskIsNotRenewedBesideAnotherChange()
    {
        RegisterOlderTask();
        _fx.Pc.ChangeLock.HeldByOther = true;
        await CommandLineApply.RenewTaskAsync(_fx.Services, Exe);
        Assert.DoesNotContain(ReapplyTask.AccountArgument, _fx.Pc.Tasks.Xml[ReapplyTask.TaskPath(AppFixture.UserSid)], StringComparison.Ordinal);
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
