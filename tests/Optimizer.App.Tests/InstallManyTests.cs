using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// Install and update: several ticked apps in one run, and the apps Update all leaves out for good. winget is the fake process
/// runner, a run as the signed-in user is the test's own; nothing is installed, pinned or looked for on this PC.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class InstallManyTests : IDisposable
{
    private const string Winget64 = @"C:\Trusted\winget.exe";
    private readonly AppFixture _fx = new();
    private readonly List<string> _runs = [];

    /// <summary>winget's exit code for an id; everything else ends well.</summary>
    private readonly Dictionary<string, int> _codes = [];

    public InstallManyTests() => _fx.Pc.Processes.StreamHandler = (file, args) =>
    {
        Assert.Equal(Winget64, file);
        _runs.Add(args);
        var id = args.Split(' ').SkipWhile(a => a != "--id").ElementAtOrDefault(1);
        return (id is null ? 0 : _codes.GetValueOrDefault(id), []);
    };

    public void Dispose() => _fx.Dispose();

    private AppsViewModel Page()
    {
        var page = new AppsViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            InstallAsUser = (_, app) =>
            {
                _runs.Add($"user {app.Id}");
                return Task.FromResult<int?>(_codes.TryGetValue(app.Id, out var code) ? code : 0);
            },
        };
        page.UseWinget(Winget64, @"C:\User\winget.exe");
        page.ShowApps();
        return page;
    }

    private static AppRow Row(AppsViewModel page, string id) => page.Apps.Single(r => r.App.Id == id);

    private static List<AppRow> Machine(AppsViewModel page, int count) => page.Apps.Where(r => !r.PerUser).Take(count).ToList();

    /// <summary>The question names the apps in the order they are installed in: the ones for the whole PC, then the ones for the account.</summary>
    [Fact]
    public void TheQuestionNamesTheAppsInTheOrderOfTheRun()
    {
        static ImportApp App(string name, AppScope scope) => new(new AppEntry { Id = "Vendor." + name, Name = name, Scope = scope }, true);
        var text = AppsViewModel.ConfirmText([App("Chat", AppScope.User), App("Archive", AppScope.Machine), App("Runtime", AppScope.Machine)]);
        Assert.Contains("Archive, Runtime, Chat", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TickedAppsAreInstalledAfterOneQuestion() => SingleThread.Run(async () =>
    {
        var page = Page();
        Assert.False(page.HasSelection);
        Assert.Equal(ControlAppearance.Primary, page.CheckAppearance);
        var user = page.Apps.First(r => r.PerUser);
        var (good, bad) = (Machine(page, 2)[0], Machine(page, 2)[1]);
        _codes[bad.App.Id] = 1603;
        foreach (var row in new[] { user, bad, good }) row.IsSelected = true;
        Assert.Equal((3, true, ControlAppearance.Secondary), (page.SelectedCount, page.HasSelection, page.CheckAppearance));

        await page.InstallSelectedCommand.ExecuteAsync(null);

        // One question that names them all, and the one that goes to the user's account.
        Assert.Equal([Loc.Instance["Apps_InstallManyTitle"]], _fx.Dialogs.Asked);
        var question = _fx.Dialogs.AskedTexts.Single();
        Assert.All(new[] { user, bad, good }, r => Assert.Contains(r.Name, question, StringComparison.Ordinal));
        Assert.Contains(Loc.Instance.Format("Apps_InstallManyUser", user.Name), question, StringComparison.Ordinal);
        // One after the other, the user's own last.
        Assert.Equal(3, _runs.Count);
        Assert.All(_runs.Take(2), r => Assert.StartsWith("install --id ", r, StringComparison.Ordinal));
        Assert.Equal($"user {user.App.Id}", _runs[2]);
        // A failure does not end the run: its row says it and stays ticked, the others are done.
        Assert.Equal((true, true, false), (good.Installed, user.Installed, bad.Installed));
        Assert.Equal((false, false, true), (good.IsSelected, user.IsSelected, bad.IsSelected));
        Assert.Equal(Loc.Instance.Format("Apps_Failed", "0x00000643"), bad.StateText);
        Assert.Equal(1, page.SelectedCount);
        var (text, severity) = _fx.Host.Results[^1];
        Assert.Equal(InfoBarSeverity.Warning, severity);
        Assert.Contains(Loc.Instance.Format("Apps_ManyFailed", $"{bad.Name} (0x00000643)"), text, StringComparison.Ordinal);
    });

    /// <summary>
    /// Without a connection the rows and the result say so in words and name the page that helps, by the titles it has there;
    /// winget's code alone told nobody. An app that failed for another reason keeps its code.
    /// </summary>
    [Fact]
    public void AMissingConnectionIsSaidInWords() => SingleThread.Run(async () =>
    {
        var page = Page();
        var rows = Machine(page, 3);
        foreach (var row in rows.Take(2)) _codes[row.App.Id] = unchecked((int)0x80072EE7);
        _codes[rows[2].App.Id] = 1603;
        foreach (var row in rows) row.IsSelected = true;
        await page.InstallSelectedCommand.ExecuteAsync(null);

        var why = Loc.Instance["Apps_NoConnection"];
        Assert.All(rows.Take(2), r => Assert.Equal(why, r.StateText));
        Assert.Equal(string.Join(" ", Loc.Instance.Format("Apps_ManyNotInstalled", $"{rows[0].Name}, {rows[1].Name}"), why, Loc.Instance.Format("Apps_ManyFailed", $"{rows[2].Name} (0x00000643)")), _fx.Host.Results[^1].Text);
        var title = Optimizer.Core.Catalog.CatalogData.Current.Symptoms.Symptoms.Single(s => s.Id == "noInternet").Title;
        foreach (var lang in new[] { "en", "de" })
        {
            var text = Loc.In(lang, "Apps_NoConnection");
            Assert.Contains(title[lang], text, StringComparison.Ordinal);
            Assert.Contains(Loc.In(lang, "Place_Fix"), text, StringComparison.Ordinal);
        }
    });

    [Fact]
    public void WithoutAYesNothingIsInstalled() => SingleThread.Run(async () =>
    {
        var page = Page();
        Machine(page, 1)[0].IsSelected = true;
        _fx.Dialogs.Answer = false;
        await page.InstallSelectedCommand.ExecuteAsync(null);
        Assert.Empty(_runs);
        Assert.True(page.HasSelection);
        page.ClearSelectionCommand.Execute(null);
        Assert.False(page.HasSelection);
        // Nothing ticked: no question either.
        await page.InstallSelectedCommand.ExecuteAsync(null);
        Assert.Single(_fx.Dialogs.Asked);
    });

    /// <summary>Stop lets the installer that runs finish and starts no other; the rest is named and stays ticked.</summary>
    [Fact]
    public void StopEndsTheRunBeforeTheNextApp() => SingleThread.Run(async () =>
    {
        var page = Page();
        var rows = Machine(page, 3);
        foreach (var row in rows) row.IsSelected = true;
        _fx.Pc.Processes.StreamHandler = (_, args) =>
        {
            _runs.Add(args);
            _fx.Runner.Work.StopCommand.Execute(null);
            return (0, []);
        };
        await page.InstallSelectedCommand.ExecuteAsync(null);
        Assert.Single(_runs);
        Assert.Equal([true, false, false], rows.Select(r => r.Installed));
        Assert.Equal([rows[1], rows[2]], page.Apps.Where(r => r.IsSelected));
        Assert.All(rows.Skip(1), r => Assert.Equal(Loc.Instance["Apps_NotStarted"], r.StateText));
        Assert.Contains(Loc.Instance.Format("Apps_ManyNotStarted", $"{rows[1].Name}, {rows[2].Name}"), _fx.Host.Results[^1].Text, StringComparison.Ordinal);
    });

    /// <summary>The ticks outlive the rows (a language switch builds them again), and an installed app cannot be ticked.</summary>
    [Fact]
    public void TicksStayWhenTheRowsAreBuiltAgain()
    {
        var page = Page();
        var id = Machine(page, 1)[0].App.Id;
        Row(page, id).IsSelected = true;
        page.ShowApps();
        Assert.True(Row(page, id).IsSelected);
        page.ShowInstalled(Row(page, id));
        Assert.Equal((false, false), (Row(page, id).IsSelected, Row(page, id).CanSelect));
        page.Tick([id]);
        Assert.False(Row(page, id).IsSelected);
        page.ShowApps();
        Assert.False(page.HasSelection);
    }

    /// <summary>
    /// A program that is not on the app list came from a file, which names an id only: it is tried for the whole PC, then for
    /// the user, then without a scope, always with the arguments Tunero writes.
    /// </summary>
    [Fact]
    public void AProgramOffTheListIsInstalledByItsIdOnly() => SingleThread.Run(async () =>
    {
        var page = Page();
        _codes["Vendor.App"] = Winget.NoApplicableInstaller;
        var result = await page.InstallManyAsync([new ImportApp(new AppEntry { Id = "Vendor.App", Name = "Vendor.App" }, false)]);
        Assert.Equal([Winget.InstallArguments("Vendor.App", "machine"), "user Vendor.App", Winget.InstallArguments("Vendor.App")], _runs);
        Assert.Equal(InfoBarSeverity.Warning, result!.Severity);
    });

    // ---- left out of Update all ----

    private static readonly string[] Pins =
    [
        "Name          Id              Version  Source Pin type", "-----------------------------------------------------", "Contoso Notes Contoso.Notes   2.1      winget Pinning",
        "Tunero        jozuern.Tunero  2.0.0    winget Pinning",
    ];

    [Fact]
    public void AnAppIsLeftOutOfUpdateAllForGoodAndComesBack() => SingleThread.Run(async () =>
    {
        var page = Page();
        string[] upgrades = ["Name          Id            Version Available", "--------------------------------------------", "Contoso Notes Contoso.Notes 2.0     2.1", "Vendor Tool   Vendor.Tool   1.0     1.1"];
        var pinned = false;
        _fx.Pc.Processes.StreamHandler = (file, args) =>
        {
            Assert.Equal(Winget64, file);
            _runs.Add(args);
            if (args == Winget.UpgradesArguments) return (0, upgrades);
            if (args == Winget.PinsArguments) return (0, pinned ? Pins : ["There are no pins configured."]);
            if (args == Winget.PinArguments("add", "Contoso.Notes")) pinned = true;
            else if (args == Winget.PinArguments("remove", "Contoso.Notes")) pinned = false;
            else Assert.Fail(args);
            return (0, []);
        };
        await page.CheckUpdatesCommand.ExecuteAsync(null);
        Assert.Equal(["Contoso Notes", "Vendor Tool"], page.Upgrades.Select(u => u.Name));
        Assert.Equal((true, false), (page.HasUpgradeCard, page.HasLeftOut));

        await page.LeaveOutCommand.ExecuteAsync(page.Upgrades[0]);
        Assert.Contains(Winget.PinArguments("add", "Contoso.Notes"), _runs);
        Assert.Equal(["Vendor Tool"], page.Upgrades.Select(u => u.Name));
        Assert.Equal(["Contoso Notes"], page.LeftOut.Select(u => u.Name));

        // The next check reads the pins from winget; Tunero's own, which Update all sets for a run, is not the user's.
        await page.CheckUpdatesCommand.ExecuteAsync(null);
        Assert.Equal(["Contoso Notes"], page.LeftOut.Select(u => u.Name));

        await page.TakeBackCommand.ExecuteAsync(page.LeftOut[0]);
        Assert.False(pinned);
        Assert.False(page.HasLeftOut);
    });

    [Fact]
    public void APinThatFailsLeavesTheListAsItIs() => SingleThread.Run(async () =>
    {
        var page = Page();
        _codes["Vendor.Tool"] = 5;
        await page.LeaveOutCommand.ExecuteAsync(new UpgradeRow(new WingetUpgrade("Vendor Tool", "Vendor.Tool", "1.0", "1.1")));
        Assert.Empty(page.LeftOut);
        Assert.Equal((Loc.Instance.Format("Apps_PinFailed", "Vendor Tool", "0x00000005"), InfoBarSeverity.Warning), _fx.Host.Results[^1]);
    });

    /// <summary>The question before Update all names what stays as it is.</summary>
    [Fact]
    public void TheQuestionNamesWhatIsLeftOut()
    {
        var winget = new PackageManagerInfo(ManagerKind.Winget, "winget", Winget64, ManagerRun.Elevated);
        Assert.Contains(Loc.Instance.Format("Apps_UpdateAllLeftOut", "Contoso Notes, Vendor Tool"), PackageUpdates.ConfirmText([winget], ["Contoso Notes", "Vendor Tool"]), StringComparison.Ordinal);
        Assert.DoesNotContain(Loc.Instance.Format("Apps_UpdateAllLeftOut", "").Trim(' ', '.'), PackageUpdates.ConfirmText([winget], []), StringComparison.Ordinal);
    }
}
