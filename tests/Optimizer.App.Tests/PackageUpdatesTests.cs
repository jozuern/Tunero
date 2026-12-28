using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Apps;
using Optimizer.Core.Platform;

namespace Optimizer.App.Tests;

/// <summary>
/// "Update all apps" with every package manager it runs, and Chocolatey's update list, without starting anything: the
/// runs (elevated, output read) and the windows opened as the signed-in user are recorded, with the environment the
/// elevated Chocolatey would get.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class PackageUpdatesTests : IDisposable
{
    private AppFixture? _app;

    /// <summary>The app's services on the fake PC, built only for the tests that open the page.</summary>
    private AppFixture App => _app ??= new AppFixture();

    public void Dispose() => _app?.Dispose();

    private const string WingetExe = @"C:\Program Files\WindowsApps\Microsoft.DesktopAppInstaller_1.29.380.0_x64__8wekyb3d8bbwe\winget.exe";
    private const string WingetUser = @"C:\Users\a\AppData\Local\Microsoft\WindowsApps\winget.exe";
    private const string ChocoRoot = @"C:\ProgramData\chocolatey";
    private const string Scoop = @"C:\Users\a\scoop\shims\scoop.ps1";

    private readonly FakeToolRunner _tools = new();
    private List<FakeToolRunner.ToolRun> _runs => _tools.Runs;
    private readonly List<(string File, string? Arguments)> _opened = [];

    /// <summary>Exit codes per program file name; lines each run prints.</summary>
    private readonly Dictionary<string, int> _codes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string[]> _printed = new(StringComparer.OrdinalIgnoreCase);
    private bool _openFails;

    /// <summary>The scripts run as the signed-in user, with the exit code for each by a word in it (0 when none fits; null: no answer).</summary>
    private readonly List<string> _asUser = [];
    private readonly Dictionary<string, int?> _userCodes = [];
    private string[] _userPrints = [];

    public PackageUpdatesTests()
    {
        // What a user could have set: the elevated Chocolatey must not take its root or tools from there.
        _tools.Environment = () => new(StringComparer.OrdinalIgnoreCase) { ["ChocolateyInstall"] = @"C:\Users\a\evil", ["ChocolateyToolsLocation"] = @"C:\Users\a\tools" };
        _tools.Respond = (file, _) => (_codes.GetValueOrDefault(Path.GetFileName(file)), _printed.GetValueOrDefault(Path.GetFileName(file)) ?? []);
    }

    private PackageUpdates Updates(TimeSpan? limit = null, bool wingetCopy = false) => new(new Launch
    {
        Start = _ => throw new InvalidOperationException("nothing starts in this test"),
        OpenAsUser = (file, arguments, _) =>
        {
            _opened.Add((file, arguments));
            return !_openFails;
        },
        RunAsUser = (script, _, lines, limit) =>
        {
            _asUser.Add(script);
            // Updates have no time limit here either; only the Store has one, whose script ends by itself long before.
            Assert.Equal(script == StoreUpdates.Script ? StoreUpdates.Limit : null, limit);
            foreach (var line in _userPrints) lines?.Report(line);
            return Task.FromResult(_userCodes.FirstOrDefault(c => script.Contains(c.Key, StringComparison.Ordinal), new("", 0)).Value);
        },
    }, _tools, null) { OutdatedTimeout = limit ?? TimeSpan.FromMinutes(2), SelfIsWingetCopy = wingetCopy };

    private static PackageManagerInfo Winget(string? user = WingetUser) => new(ManagerKind.Winget, "winget", WingetExe, ManagerRun.Elevated) { UserPath = user };
    private static PackageManagerInfo Choco(ManagerRun run = ManagerRun.Elevated) => new(ManagerKind.Chocolatey, "Chocolatey", Path.Combine(ChocoRoot, "choco.exe"), run) { Root = ChocoRoot };
    private static PackageManagerInfo ScoopManager => new(ManagerKind.Scoop, "Scoop", Scoop, ManagerRun.AsUser);
    private static PackageManagerInfo Store => new(ManagerKind.Store, "Microsoft Store", PackageManagers.StoreUpdatesLink, ManagerRun.AsUser);
    private static PackageManagerInfo Npm => new(ManagerKind.Npm, "npm", @"C:\Program Files\nodejs\npm.cmd", ManagerRun.Copy) { Commands = ["npm update -g"] };

    private sealed class Lines : IProgress<string>
    {
        public List<string> All { get; } = [];
        public void Report(string value) => All.Add(value);
    }

    [Fact]
    public async Task UpdateAllRunsEachManagerItsOwnWay()
    {
        _userPrints = ["from the user's run"];
        var lines = new Lines();
        var results = await Updates().RunAllAsync([Winget(), Choco(), ScoopManager, Store], lines);

        // Elevated with the output read: winget for the whole PC, then Chocolatey from its checked folder.
        Assert.Equal([WingetExe, Path.Combine(ChocoRoot, "choco.exe")], _runs.Select(r => r.File));
        Assert.Equal(Optimizer.Core.Apps.Winget.UpgradeAllArguments("machine"), _runs[0].Arguments);
        Assert.Equal(Chocolatey.UpgradeAllArguments, _runs[1].Arguments);
        Assert.EndsWith("--ignore-http-cache", _runs[1].Arguments);
        Assert.Equal(ChocoRoot, _runs[1].Environment["ChocolateyInstall"]);
        Assert.False(_runs[1].Environment.ContainsKey("ChocolateyToolsLocation"));
        Assert.Same(ToolEncoding.Oem, _runs[1].Options?.Encoding);
        // Updates have no time limit: an installer ended halfway can leave a program half updated.
        Assert.All(_runs, r => Assert.Null(r.Timeout));

        // As the signed-in user, with the output here too and no window: winget's per-user packages, then Scoop with its buckets.
        Assert.Equal([$"& '{WingetUser}' {Optimizer.Core.Apps.Winget.UpgradeAllArguments("user")}", $"& '{Scoop}' update; & '{Scoop}' update *"], _asUser);
        Assert.Equal(["from the user's run", "from the user's run"], lines.All);
        // The Store opens for nobody who was not asked.
        Assert.Empty(_opened);

        Assert.Equal([Loc.Instance["Apps_UpdateAllDone"], Loc.Instance["Apps_UpdateAllUser"], Loc.Instance["Apps_ChocoDone"], Loc.Instance["Apps_ScoopDone"]], results);
    }

    private static string StoreApp(string name) => $$$"""{"type":"item","data":{"packageId":"{{{name}}}_1","displayName":"{{{name}}}","version":"1.0","status":"Started"}}""";
    private static string StoreSaid(string what, string name) => $$$"""{"type":"{{{what}}}","id":"{{{name}}}_1"}""";
    private static string StoreCount(int count) => $$$"""{"type":"completed","data":{"status":"succeeded","count":{{{count}}},"partial":false}}""";

    /// <summary>The Store's updates run here like the others: no window of its own, no second question, and each app is named.</summary>
    [Fact]
    public void TheStoreUpdatesItsAppsInsideTunero() => SingleThread.Run(async () =>
    {
        _userPrints = [StoreApp("Paint"), StoreApp("Notepad"), StoreApp("Terminal"), StoreCount(3), StoreSaid("updated", "Paint"), StoreSaid("updated", "Notepad"), StoreSaid("running", "Terminal")];
        var page = Page(Store);
        await page.UpdateAllCommand.ExecuteAsync(null);
        await SingleThread.Until(() => page.ManagerOutput.Contains(Loc.Instance.Format("Apps_StoreStarted", "Terminal"), StringComparison.Ordinal), "a line for each app the Store starts with");

        Assert.Equal([StoreUpdates.Script], _asUser);
        Assert.Equal([Loc.Instance["Apps_UpdateAllTitle"]], App.Dialogs.Asked);
        Assert.Empty(_opened);
        Assert.Contains(Loc.Instance.Format("Apps_StoreUpdated", "Notepad, Paint"), page.ManagerOutput, StringComparison.Ordinal);
        // Closing the app helps, the Store's window does not.
        Assert.Contains(Loc.Instance.Format("Apps_StoreRunning", "Terminal"), page.ManagerOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("{", page.ManagerOutput, StringComparison.Ordinal);
    });

    /// <summary>Its window opens only after a yes, and is offered only where the command line could not do it or did not finish.</summary>
    [Theory]
    [InlineData(0, 0, true, false, "Apps_StoreNone")]
    [InlineData(0, 1, true, true, "Apps_StoreOpened")]
    [InlineData(0, 1, false, false, "Apps_StoreNotFinished")]
    [InlineData(1, 0, false, false, "Apps_StoreUnknown")]
    [InlineData(null, 0, true, true, "Apps_StoreOpened")]
    [InlineData(StoreUpdates.Offline, 0, true, false, "Apps_StoreOffline")]
    public void TheStoreOpensOnlyAfterAYes(int? code, int left, bool yes, bool opens, string says) => SingleThread.Run(async () =>
    {
        _userCodes["store.exe"] = code;
        _userPrints = [.. left > 0 ? new[] { StoreApp("Paint") } : [], StoreCount(left)];
        App.Dialogs.No = yes ? null : Loc.Instance["Apps_StoreAskTitle"];
        var page = Page(Store);
        await page.UpdateAllCommand.ExecuteAsync(null);

        var asked = says is not ("Apps_StoreNone" or "Apps_StoreOffline");
        Assert.Equal(asked ? [Loc.Instance["Apps_UpdateAllTitle"], Loc.Instance["Apps_StoreAskTitle"]] : [Loc.Instance["Apps_UpdateAllTitle"]], App.Dialogs.Asked);
        if (asked) Assert.StartsWith(code == 0 ? Loc.Instance.Format("Apps_StoreNotFinished", "Paint") : Loc.Instance["Apps_StoreUnknown"], App.Dialogs.AskedTexts[^1], StringComparison.Ordinal);
        Assert.Equal(opens ? [(PackageManagers.StoreUpdatesLink, null)] : [], _opened);
        await SingleThread.Until(() => page.ManagerOutput.Contains(Loc.Instance.Format(says, "Paint"), StringComparison.Ordinal), "the Store's result line");
    });

    /// <summary>
    /// Started from a winget copy of Tunero: winget cannot replace the running exe, so both runs pin Tunero and remove the
    /// pin again, the elevated one and the user's. A pin the user already had stays: pin add
    /// answers it with exit code 0 too, so only pin list before the run tells.
    /// </summary>
    [Fact]
    public async Task AWingetCopyOfTuneroIsPinnedForTheRun()
    {
        var results = await Updates(wingetCopy: true).RunAllAsync([Winget()], new Lines());

        Assert.Equal([Optimizer.Core.Apps.Winget.PinArguments("list"), Optimizer.Core.Apps.Winget.PinArguments("add"),
            Optimizer.Core.Apps.Winget.UpgradeAllArguments("machine"), Optimizer.Core.Apps.Winget.PinArguments("remove")], _runs.Select(r => r.Arguments));
        Assert.All(_runs, r => Assert.Equal(WingetExe, r.File));
        Assert.Contains("pin add --id jozuern.Tunero --exact", _runs[1].Arguments);
        var arguments = Assert.Single(_asUser);
        Assert.Equal(Optimizer.Core.Apps.Winget.UpgradeAllScript(WingetUser, withoutTunero: true), arguments);
        // The exit code is the update's, not the one of the pin's removal.
        Assert.EndsWith("$global:LASTEXITCODE = $code", arguments, StringComparison.Ordinal);
        Assert.Contains($"$pinned = -not ((& '{WingetUser}' pin list --id jozuern.Tunero", arguments);
        Assert.Contains("if ($pinned) {", arguments);
        Assert.Equal([Loc.Instance["Apps_UpdateAllDone"], Loc.Instance["Apps_UpdateAllUser"]], results);

        // The user's own pin: listed before the run, so neither added nor removed.
        _runs.Clear();
        _printed["winget.exe"] = ["Name   Id              Version Source Pin type", "-----------------------------------------", "Tunero jozuern.Tunero 1.7.0   winget Pinning"];
        await Updates(wingetCopy: true).RunAllAsync([Winget(user: null)], new Lines());
        Assert.Equal([Optimizer.Core.Apps.Winget.PinArguments("list"), Optimizer.Core.Apps.Winget.UpgradeAllArguments("machine")], _runs.Select(r => r.Arguments));
    }

    [Fact]
    public void OnlyALineWithTunerosIdIsAPin()
    {
        Assert.False(Optimizer.Core.Apps.Winget.ListsTuneroPin(["There are no pins configured."]));
        Assert.True(Optimizer.Core.Apps.Winget.ListsTuneroPin(["Tunero jozuern.Tunero 1.7.0 winget Pinning"]));
    }

    [Fact]
    public async Task FailuresAreReportedPerManager()
    {
        _codes["winget.exe"] = 1;
        _codes["choco.exe"] = 1;
        _userCodes["scoop.ps1"] = 1;
        var results = await Updates().RunAllAsync([Winget(user: null), Choco(), ScoopManager], new Lines());
        Assert.Equal([Loc.Instance.Format("Apps_UpdateFailed", "0x00000001"), Loc.Instance.Format("Apps_ChocoUpdateFailed", 1),
            Loc.Instance.Format("Apps_ScoopFailed", 1)], results);
        _openFails = true;
        Assert.Equal(Loc.Instance["Apps_StoreNotOpened"], Updates().OpenStore());

        // No answer from a run as the user says so too, for the whole PC and for the user alone.
        (_codes["winget.exe"], _userCodes["winget.exe"], _userCodes["scoop.ps1"]) = (0, null, null);
        Assert.Equal([Loc.Instance["Apps_ScoopNotStarted"]], await Updates().RunAllAsync([ScoopManager], new Lines()));
        Assert.Equal([Loc.Instance["Apps_UpdateAllDone"], Loc.Instance["Apps_UpdateAllUserNotStarted"]], await Updates().RunAllAsync([Winget()], new Lines()));
        Assert.Equal([Loc.Instance["Apps_UpdateAllUserNotStarted"]],
            await Updates().RunAllAsync([new PackageManagerInfo(ManagerKind.Winget, "winget", WingetUser, ManagerRun.AsUser)], new Lines()));
        _userCodes["winget.exe"] = unchecked((int)0x80072EE7);
        Assert.Equal([Loc.Instance["Apps_UpdateAllDone"], Loc.Instance["Apps_NoConnection"]], await Updates().RunAllAsync([Winget()], new Lines()));
    }

    /// <summary>A reboot request (3010) and "nothing to do" (2, enhanced exit codes) are no failures.</summary>
    [Theory]
    [InlineData(3010)]
    [InlineData(2)]
    public async Task ChocolateysOtherSuccessCodes(int code)
    {
        _codes["choco.exe"] = code;
        Assert.Equal([Loc.Instance["Apps_ChocoDone"]], await Updates().RunAllAsync([Choco()], new Lines()));
    }

    /// <summary>Only what the plan may run: an untrusted Chocolatey and the developer tools never start.</summary>
    [Fact]
    public async Task NothingOutsideThePlanRuns()
    {
        var results = await Updates().RunAllAsync([Choco(ManagerRun.NotRun), Npm], new Lines());
        Assert.Empty(_runs);
        Assert.Empty(_opened);
        Assert.Empty(results);
    }

    /// <summary>winget found only as the user's alias: the user's packages, nothing elevated.</summary>
    [Fact]
    public async Task WingetForTheUserOnly()
    {
        var results = await Updates().RunAllAsync([new PackageManagerInfo(ManagerKind.Winget, "winget", WingetUser, ManagerRun.AsUser)], new Lines());
        Assert.Empty(_runs);
        Assert.Equal([Optimizer.Core.Apps.Winget.UpgradeAllScript(WingetUser, withoutTunero: false)], _asUser);
        Assert.Equal([Loc.Instance["Apps_UpdateAllUser"]], results);
    }

    [Fact]
    public void TheQuestionNamesWhatRuns()
    {
        var all = PackageUpdates.ConfirmText([Winget(), Choco(), ScoopManager, Store]);
        Assert.StartsWith(Loc.Instance.Format("Apps_UpdateAllRuns", "winget, Chocolatey, Scoop, Microsoft Store"), all);
        foreach (var key in new[] { "Apps_UpdateAllWinget", "Apps_UpdateAllChoco", "Apps_UpdateAllScoop", "Apps_UpdateAllStore", "Apps_UpdateAllRestart" })
            Assert.Contains(Loc.Instance[key], all);
        // Several package managers in turn: the question says it can take minutes, as the card and the banner do.
        Assert.Contains(Loc.Instance["Hint_TakesMinutesSentence"], all);

        // winget's sentence says what runs: the whole PC and the user's own programs, or one of them alone.
        Assert.DoesNotContain(Loc.Instance["Apps_UpdateAllWingetMachine"], all);
        var machineOnly = PackageUpdates.ConfirmText([Winget(user: null)]);
        Assert.Contains(Loc.Instance["Apps_UpdateAllWingetMachine"], machineOnly);
        Assert.DoesNotContain(Loc.Instance["Apps_UpdateAllWinget"], machineOnly);
        var userOnly = PackageUpdates.ConfirmText([new PackageManagerInfo(ManagerKind.Winget, "winget", WingetUser, ManagerRun.AsUser)]);
        Assert.Contains(Loc.Instance["Apps_UpdateAllWingetUser"], userOnly);
        Assert.DoesNotContain(Loc.Instance["Apps_UpdateAllWinget"], userOnly);

        var wingetOnly = PackageUpdates.ConfirmText([Winget()]);
        Assert.StartsWith(Loc.Instance.Format("Apps_UpdateAllRuns", "winget"), wingetOnly);
        Assert.DoesNotContain(Loc.Instance["Apps_UpdateAllChoco"], wingetOnly);
        Assert.DoesNotContain(Loc.Instance["Apps_UpdateAllScoop"], wingetOnly);
        Assert.DoesNotContain(Loc.Instance["Apps_UpdateAllStore"], wingetOnly);
    }

    [Fact]
    public async Task ChocolateysUpdateListComesFromItsOutdatedCommand()
    {
        _printed["choco.exe"] = ["Chocolatey v2.4.1", "git|2.47.0|2.47.1|false", "jq|1.7|1.7.1|false"];
        _codes["choco.exe"] = 2; // enhanced exit code: outdated packages found
        var list = await Updates().ChocolateyOutdatedAsync(Choco());
        Assert.Equal(["git", "jq"], list!.Select(p => p.Id));
        Assert.Equal(Chocolatey.OutdatedArguments, Assert.Single(_runs).Arguments);
        Assert.Equal(ChocoRoot, _runs[0].Environment["ChocolateyInstall"]);

        _codes["choco.exe"] = 1;
        Assert.Null(await Updates().ChocolateyOutdatedAsync(Choco()));

        // Without a connection to its source choco exits with 0 and lists the installed versions as the newest: could not check.
        _printed["choco.exe"] = ["Unable to load the service index for source https://community.chocolatey.org/api/v2/ ... Unable to connect to source",
            "chocolatey|2.7.4|2.7.4|false", "jq|1.8.2|1.8.2|false"];
        _codes["choco.exe"] = 0;
        Assert.Null(await Updates().ChocolateyOutdatedAsync(Choco()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Updates().ChocolateyOutdatedAsync(Choco(ManagerRun.NotRun)));
    }

    /// <summary>A Chocolatey that does not answer (no connection to a source) is ended after the time limit.</summary>
    [Fact]
    public async Task TheOutdatedCheckHasATimeLimit()
    {
        _tools.Hangs = true;
        await Assert.ThrowsAsync<TimeoutException>(() => Updates(TimeSpan.FromMilliseconds(50)).ChocolateyOutdatedAsync(Choco()));
        Assert.Equal(TimeSpan.FromMilliseconds(50), Assert.Single(_runs).Timeout);
        Assert.Equal(1, _tools.Ended);
        Assert.Equal(TimeSpan.FromMinutes(2), new PackageUpdates(new Launch(), _tools, null).OutdatedTimeout);
    }

    // ---------------- the page ----------------

    private AppsViewModel Page(params PackageManagerInfo[] managers)
    {
        var page = new AppsViewModel(App.Host, App.Services, App.Dialogs, Updates());
        page.SetManagers(managers);
        return page;
    }

    private static PackageManagerInfo Pip(bool commandPrompt = false) =>
        new(ManagerKind.Pip, "pip", @"C:\Program Files\Python313\python.exe", ManagerRun.Copy) { Version = "3.13.1", Commands = ["py -m pip list --outdated"], CommandPrompt = commandPrompt };

    /// <summary>The check never clears the list while one of its packages updates.</summary>
    [Fact]
    public async Task NoCheckWhileAPackageUpdates()
    {
        var page = Page(Choco());
        page.ChocolateyUpdates.Add(new ChocolateyUpdateRow(new ChocolateyOutdated("git", "1", "2")) { IsUpdating = true });
        await page.CheckChocolateyCommand.ExecuteAsync(null);
        Assert.Empty(_runs);
        Assert.Single(page.ChocolateyUpdates);
    }

    /// <summary>Another change, scan or update runs: the check waits for it like every other page operation.</summary>
    [Fact]
    public async Task NoCheckWhileOtherWorkRuns()
    {
        var page = Page(Choco());
        ChangeGate.Instance.Busy = true;
        try
        {
            await page.CheckChocolateyCommand.ExecuteAsync(null);
        }
        finally
        {
            ChangeGate.Instance.Busy = false;
        }
        Assert.Empty(_runs);
        Assert.Equal(Loc.Instance["Change_Busy"], page.ChocolateyNote);
    }

    /// <summary>A language switch keeps a running update's row (its Update button stays off) and relabels it.</summary>
    [Fact]
    public void ALanguageSwitchKeepsTheUpdatingRow()
    {
        var language = Loc.Instance.Language;
        try
        {
            Loc.Instance.SetLanguage("en");
            var page = Page(Choco());
            var row = new ChocolateyUpdateRow(new ChocolateyOutdated("git", "1", "2")) { IsUpdating = true };
            page.ChocolateyUpdates.Add(row);
            Loc.Instance.SetLanguage("de");
            page.SetManagers([Choco()]);
            Assert.Same(row, Assert.Single(page.ChocolateyUpdates));
            Assert.True(row.IsUpdating);
            Assert.Equal(Loc.Instance.Format("Apps_ChocoMeta", "1", "2"), row.Meta);
        }
        finally
        {
            Loc.Instance.SetLanguage(language);
        }
    }

    [Fact]
    public void AnOldChocolateySaysWhy()
    {
        var page = Page(Choco(ManagerRun.NotRun) with { TooOld = true }, Choco(ManagerRun.NotRun) with { Name = "Chocolatey2" });
        Assert.Equal(Loc.Instance["Apps_HowChocoTooOld"], page.Managers[0].Meta);
        Assert.Equal(Loc.Instance["Apps_HowChocoUntrusted"], page.Managers[1].Meta);
        Assert.False(page.CanCheckChocolatey);
    }

    [Fact]
    public void RowsSayWhatEachOneDoes()
    {
        var page = Page(Winget(), Winget(user: null) with { Name = "winget2" }, Store, Pip(), Pip(commandPrompt: true) with { Name = "pip2" });
        Assert.Equal(Loc.Instance["Apps_HowWinget"], page.Managers[0].Meta);
        Assert.Equal(Loc.Instance["Apps_HowWingetMachine"], page.Managers[1].Meta);
        // The Store is a part of it like the others.
        var store = page.Managers[2];
        Assert.True(store.Included);
        Assert.Equal((Loc.Instance["Apps_ManagerIncluded"], Loc.Instance["Apps_HowStore"]), (store.StatusText, store.Meta));
        // pip shows the Python version it belongs to; a quoted python.exe path is for Command Prompt.
        Assert.Equal(Loc.Instance.Format("Apps_PythonVersion", "3.13.1"), page.DeveloperTools[0].VersionText);
        Assert.DoesNotContain(Loc.Instance["Apps_DevInCommandPrompt"], page.DeveloperTools[0].Meta);
        Assert.Contains(Loc.Instance["Apps_DevInCommandPrompt"], page.DeveloperTools[1].Meta);
    }

    /// <summary>Without internet winget looks for its source for 10 to 20 seconds, and nothing on the page said so: the question comes after 5.</summary>
    [Fact]
    public async Task TheQuestionDoesNotWaitForWingetsSource()
    {
        var page = Page(Winget());
        page.UseWinget(WingetExe, null);
        App.Pc.Processes.StreamHandler = (_, arguments) => arguments == Optimizer.Core.Apps.Winget.PinsArguments ? throw new TimeoutException() : (0, []);
        await page.UpdateAllCommand.ExecuteAsync(null);
        Assert.Equal(TimeSpan.FromSeconds(5), Assert.Single(App.Pc.Processes.Streams, r => r.Arguments == Optimizer.Core.Apps.Winget.PinsArguments).Timeout);
        Assert.Equal([Loc.Instance["Apps_UpdateAllTitle"]], App.Dialogs.Asked);
    }

    /// <summary>Update all writes its output and each manager's result to the card: it unfolds, so a failure is seen.</summary>
    [Fact]
    public async Task UpdateAllUnfoldsTheCardWithItsOutput()
    {
        _printed["winget.exe"] = ["(1/1) Found Git"];
        _codes["winget.exe"] = 1;
        var page = Page(Winget());
        Assert.False(page.ManagersExpanded);
        await page.UpdateAllCommand.ExecuteAsync(null);
        Assert.Single(_runs);
        Assert.True(page.ManagersExpanded);
        // The output lines come through a progress callback, which may run a moment after the run has ended.
        await SingleThread.Until(() => page.ManagerOutput.Contains("Found Git", StringComparison.Ordinal), "the winget output in the card");
    }

    /// <summary>The card is folded by default with a one-line summary, and shows for developer tools alone too.</summary>
    [Fact]
    public void TheCardIsFoldedWithASummary()
    {
        var page = Page(Winget(), Choco(), Store, Pip(), Npm);
        Assert.False(page.ManagersExpanded);
        Assert.True(page.HasManagerCard);
        Assert.Equal(Loc.Instance.Format("Apps_ManagersSummary", "winget, Chocolatey, Microsoft Store", 2), page.ManagersSummary);

        // Screen readers hear the summary with the card's name while it is folded.
        Assert.Equal(Loc.Instance["Apps_ManagersTitle"] + ", " + page.ManagersSummary, page.ManagersAutomationName);
        Assert.Equal(Loc.Instance["Apps_ManagersHint"], page.ManagersHint);

        var toolsOnly = Page(Npm);
        Assert.True(toolsOnly.HasManagerCard);
        Assert.Equal(Loc.Instance.Format("Apps_DevToolsSummary", 1), toolsOnly.ManagersSummary);
        Assert.False(Page().HasManagerCard);
    }

    [Fact]
    public async Task OnePackageUpdatesFromTheCheckedFolder()
    {
        var code = await Updates().ChocolateyUpgradeAsync(Choco(), "git", new Lines());
        Assert.Equal(0, code);
        var run = Assert.Single(_runs);
        Assert.Equal(Path.Combine(ChocoRoot, "choco.exe"), run.File);
        Assert.Equal("upgrade git --yes --no-progress --ignore-http-cache", run.Arguments);
        Assert.Equal(ChocoRoot, run.Environment["ChocolateyInstall"]);
        await Assert.ThrowsAsync<ArgumentException>(() => Updates().ChocolateyUpgradeAsync(Choco(), "git & calc", new Lines()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Updates().ChocolateyUpgradeAsync(Choco(ManagerRun.NotRun), "git", new Lines()));
    }
}
