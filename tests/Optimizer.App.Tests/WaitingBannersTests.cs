using System.IO;
using System.Text.Json;
using Optimizer.App.ViewModels;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;
using Xunit;

namespace Optimizer.App.Tests;

/// <summary>What still waits for a restart or a sign-in is named, with the button for it, and undo says what it cannot bring back.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class WaitingBannersTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", SignOutTweak = "explorer.fullPathTitle";
    private const string TestKey = @"SOFTWARE\TuneroTest\Waiting";

    private readonly WindowFixture _window = new(Mouse, GameMode);
    private readonly string _language = Loc.Instance.Language;

    private MainViewModel Vm => _window.Vm;
    private FakeDialogs Dialogs => _window.App.Dialogs;

    private static string RemovedLog => Path.Combine(DataPaths.Root, "removed-apps.json");

    public WaitingBannersTests() => DeleteLog();

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
        DeleteLog();
    }

    private static void DeleteLog()
    {
        if (File.Exists(RemovedLog)) File.Delete(RemovedLog);
    }

    private static string T(string key, params object[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);

    private static TweakDefinition Test(string name, bool signOut = false) => new()
    {
        Id = "test." + name, Docs = "test." + name, Category = "Test", Hidden = true, Risk = Risk.Safe, SignOut = signOut,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [new RegistryAction { Hive = Hive.Machine, Path = TestKey, Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    private Banner? BannerWith(System.Windows.Input.ICommand command) => Vm.Banners.FirstOrDefault(b => b.Action == command);

    [Fact]
    public void TheRestartBarNamesWhatWaitsForIt() => SingleThread.Run(async () =>
    {
        var detect = _window.Scan.Detect!;
        _window.Scan.Detect = facts => detect(facts).Select(s => s.Tweak.Id == GameMode ? s with { State = TweakState.PendingRestart, HasBackup = true } : s).ToList();
        await Vm.ScanAsync();
        var bar = BannerWith(Vm.RestartWindowsCommand);
        Assert.NotNull(bar);
        Assert.Equal(T("Banner_Restart", Vm.Runner.ShownTitle(TweakCatalog.Current.Get(GameMode)!)), bar.Text);
    });

    [Fact]
    public void TheSignOutBarNamesWhatWaitsAndSignsOutAfterAQuestion() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.Null(BannerWith(Vm.SignOutCommand));
        var t = Test("a", signOut: true);
        Assert.True(await Vm.Runner.ApplyAsync(t));
        await _window.Settled();

        var bar = BannerWith(Vm.SignOutCommand);
        Assert.NotNull(bar);
        Assert.Equal(T("Banner_SignOut", Vm.Runner.ShownTitle(t)), bar.Text);
        Assert.Equal(T("SignOut_Now"), bar.ActionText);

        Dialogs.Asked.Clear();
        Dialogs.Answer = false;
        Vm.SignOutCommand.Execute(null);
        Assert.Equal((0, T("SignOut_Title")), (_window.SignOuts, Assert.Single(Dialogs.Asked)));
        Dialogs.Answer = true;
        Vm.SignOutCommand.Execute(null);
        Assert.Equal((1, 0), (_window.SignOuts, _window.Restarts));

        await Vm.Runner.UndoAsync(t);
        await _window.Settled();
        Assert.Null(BannerWith(Vm.SignOutCommand));
    });

    /// <summary>Tunero was closed without signing out: the note was gone at the next start, though the change still waited.</summary>
    [Theory]
    [InlineData(-1, false, "Banner_SignOut")] // changed since the sign-in
    [InlineData(1, false, null)] // the sign-in came after it
    [InlineData(-1, true, null)] // undone before the sign-in: nothing waits
    public void TheSignOutBarKnowsWhatAnEarlierWindowChanged(int hoursToSignIn, bool undone, string? bar) => SingleThread.Run(async () =>
    {
        var t = TweakCatalog.Current.Get(SignOutTweak)!;
        var session = _window.App.Services.Session;
        Assert.Equal(ApplyOutcome.Applied, (await session.ApplyAsync(t, _window.Scan.BaseFacts, new ApplyOptions(), () => RestorePointChoice.Continue))!.Outcome);
        if (undone) Assert.True((await session.UndoAsync(t)).Success);
        _window.SignedInAt = DateTimeOffset.Now.AddHours(hoursToSignIn);
        await Vm.ScanAsync();
        Assert.Equal(bar is null ? null : T(bar, Vm.Runner.ShownTitle(t)), BannerWith(Vm.SignOutCommand)?.Text);
    });

    /// <summary>"So that this takes effect" stood beside the change the user had just taken back.</summary>
    [Fact]
    public void AnUndoThatWaitsForTheSignInSaysThatItIsOne() => SingleThread.Run(async () =>
    {
        var t = TweakCatalog.Current.Get(SignOutTweak)!;
        await _window.App.Services.Session.ApplyAsync(t, _window.Scan.BaseFacts, new ApplyOptions(), () => RestorePointChoice.Continue);
        _window.SignedInAt = DateTimeOffset.Now.AddMilliseconds(1);
        await Task.Delay(5);
        await Vm.ScanAsync();
        Assert.Null(BannerWith(Vm.SignOutCommand));
        Assert.True(await Vm.Runner.UndoAsync(t));
        await _window.Settled();
        Assert.Equal(T("Banner_SignOutUndone", Vm.Runner.ShownTitle(t)), BannerWith(Vm.SignOutCommand)!.Text);

        var other = Test("a", signOut: true);
        Assert.True(await Vm.Runner.ApplyAsync(other));
        await _window.Settled();
        Assert.Equal($"{T("Banner_SignOut", Vm.Runner.ShownTitle(other))} {T("Banner_SignOutUndone", Vm.Runner.ShownTitle(t))}", BannerWith(Vm.SignOutCommand)!.Text);
    });

    [Fact]
    public void ALongListOfWaitingChangesNamesTheFirstAndCountsTheRest() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        var tweaks = Enumerable.Range(1, 6).Select(i => Test("w" + i, signOut: true)).ToArray();
        await Vm.Runner.ApplyBatchAsync(tweaks, "title", "summary");
        await _window.Settled();
        var names = string.Join(", ", tweaks.Take(4).Select(Vm.Runner.ShownTitle));
        Assert.Equal(T("Banner_SignOut", T("Activity_AndMore", names, 2)), BannerWith(Vm.SignOutCommand)!.Text);
    });

    [Fact]
    public void UndoAllNamesTheAppsItDoesNotBringBack() => SingleThread.Run(async () =>
    {
        var app = CatalogData.Current.Appx.Apps.First(a => a.CanReinstall && !a.Suffix);
        Directory.CreateDirectory(DataPaths.Root);
        File.WriteAllText(RemovedLog, JsonSerializer.Serialize(new List<RemovedApp> { new(app.Name, app.Name + "_x", "1.0", DateTimeOffset.Now) }));
        await Vm.ScanAsync();
        Assert.True(await Vm.Runner.ApplyAsync(Test("a")));
        Dialogs.ConfirmApplyRequests.Clear();
        await Vm.UndoAllCommand.ExecuteAsync(null);
        await _window.Settled();
        var asked = Assert.Single(Dialogs.ConfirmApplyRequests);
        Assert.Contains(app.Label(Loc.Instance.Language), asked.Sheet!.Gone, StringComparison.Ordinal);
    });

    [Fact]
    public void AResultTheSheetShowsIsNotSaidASecondTimeInTheBar() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Dialogs.SheetsStayOpen = true;
        var apply = Vm.Runner.ApplyAsync(Test("a"));
        while (Dialogs.ConfirmApplyCalls == 0 || !Dialogs.ConfirmApplyRequests[^1].Sheet!.IsDone) await Task.Delay(10);
        Assert.False(Vm.ResultOpen);
        Dialogs.ConfirmApplyRequests[^1].Sheet!.NoteClosed();
        Assert.True(await apply);
        await _window.Settled();
        Assert.False(Vm.ResultOpen);
        Dialogs.SheetsStayOpen = false;
        Assert.True(await Vm.Runner.ApplyAsync(Test("b")));
        await _window.Settled();
        Assert.True(Vm.ResultOpen);
    });
}
