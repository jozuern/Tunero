using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Platform;

namespace Optimizer.App.Tests;

/// <summary>
/// Remove apps &gt; Installed programs without uninstalling anything: the programs come from the uninstall list in the
/// registry sandbox. Uninstall selected is always there and only on with a tick and no queue running (the first tick
/// does not move the list); the line beside it says how to select, then how many are; the count above the list reads
/// as on Startup.
/// </summary>
public sealed class InstalledProgramsListTests : IDisposable
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    /// <summary>The page after its read of <paramref name="names"/>, each a program with its own uninstaller in the sandbox of <paramref name="fx"/>.</summary>
    private static async Task<ProgramsViewModel> Page(AppFixture fx, params string[] names)
    {
        foreach (var name in names)
        {
            RegistryValue.Write(fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\{name}", "DisplayName", "string", name);
            RegistryValue.Write(fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\{name}", "UninstallString", "string", $@"""C:\Program Files\{name}\uninstall.exe""");
        }
        var page = new ProgramsViewModel(fx.Host, fx.Services, fx.Dialogs);
        await page.LoadProgramsCommand.ExecuteAsync(null);
        return page;
    }

    [Fact]
    public async Task UninstallSelectedWaitsForATickAndNoQueue()
    {
        var page = await Page(_fx, "Contoso Tool", "Discord");
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(page.CanUninstallSelected);
        Assert.Equal(Loc.Instance["Programs_SelectHint"], page.ProgramSelectionText);

        page.ProgramRows[0].IsSelected = true;
        Assert.True(page.CanUninstallSelected);
        Assert.Equal(Loc.Instance.Format("Debloat_SelectedCount", 1), page.ProgramSelectionText);
        Assert.Contains(nameof(ProgramsViewModel.CanUninstallSelected), changed);
        Assert.Contains(nameof(ProgramsViewModel.ProgramSelectionText), changed);

        // While a queue runs the button stays where it is, off.
        changed.Clear();
        page.IsQueueRunning = true;
        Assert.False(page.CanUninstallSelected);
        Assert.Contains(nameof(ProgramsViewModel.CanUninstallSelected), changed);
        page.IsQueueRunning = false;
        Assert.True(page.CanUninstallSelected);

        page.ProgramRows[0].IsSelected = false;
        Assert.False(page.CanUninstallSelected);
        Assert.Equal(Loc.Instance["Programs_SelectHint"], page.ProgramSelectionText);
    }

    /// <summary>
    /// Apps installed outside the page (the first sign-in of the install media, PawnIO on Health) show as installed, also in
    /// rows built later, and Installed programs lists them: both kept the state from before the install until Refresh.
    /// </summary>
    [Fact]
    public void AppsInstalledElsewhereShowAsInstalled() => SingleThread.Run(async () =>
    {
        var page = await Page(_fx, "Contoso Tool");
        var apps = new AppsViewModel(_fx.Host, _fx.Services, _fx.Dialogs, programsPage: page);
        apps.ShowApps();
        var undetectable = apps.Apps.First(r => r.App.Detect.Length <= 1).App.Id;
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\Discord", "DisplayName", "string", "Discord");
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\Discord", "UninstallString", "string", @"""C:\Program Files\Discord\uninstall.exe""");

        apps.InstalledElsewhere(["Discord.Discord", undetectable]);
        Assert.True(apps.Apps.Single(r => r.App.Id == "Discord.Discord").Installed);
        await SingleThread.Until(() => page.ProgramRows.Any(r => r.Name == "Discord"), "the new program to be listed");
        apps.ShowApps();
        Assert.True(apps.Apps.Single(r => r.App.Id == undetectable).Installed);
        Assert.True(apps.Apps.Single(r => r.App.Id == "Discord.Discord").Installed);
    });

    /// <summary>
    /// The read of the programs that follows an install leaves "Installed" on an app it cannot find: the catalog has no
    /// pattern for some apps, and an installer may register late. Once a read finds the app, the reads say again whether
    /// it is there, so its uninstall shows.
    /// </summary>
    [Fact]
    public async Task AnAppInstalledHereStaysInstalledUntilAReadFindsIt()
    {
        var page = await Page(_fx, "Contoso Tool");
        // Install & update on the same programs, as in the window: every read of them updates its app list.
        var apps = new AppsViewModel(_fx.Host, _fx.Services, _fx.Dialogs, programsPage: page);
        apps.ShowApps();
        var undetectable = apps.Apps.First(r => r.App.Detect.Length <= 1);
        var discord = apps.Apps.Single(r => r.App.Id == "Discord.Discord");
        Assert.False(undetectable.Installed);
        Assert.False(discord.Installed);
        apps.ShowInstalled(undetectable);
        apps.ShowInstalled(discord);

        await page.LoadProgramsCommand.ExecuteAsync(null);
        Assert.True(undetectable.Installed);
        Assert.Equal(Loc.Instance["Apps_Installed"], undetectable.StateText);
        Assert.True(discord.Installed);

        // A language switch builds the rows again: they keep it too.
        apps.ShowApps();
        Assert.True(apps.Apps.Single(r => r.App.Id == undetectable.App.Id).Installed);
        discord = apps.Apps.Single(r => r.App.Id == "Discord.Discord");
        Assert.True(discord.Installed);

        // The installer has registered Discord, then the user uninstalls it: the row follows the reads again.
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"{Uninstall}\Discord", "DisplayName", "string", "Discord");
        await page.LoadProgramsCommand.ExecuteAsync(null);
        Assert.True(discord.Installed);
        using (var key = _fx.Pc.Registry.Open(Hive.Machine, Uninstall, writable: true))
            key!.DeleteSubKeyTree("Discord");
        await page.LoadProgramsCommand.ExecuteAsync(null);
        Assert.False(discord.Installed);
        Assert.Equal("", discord.StateText);
    }

    [Fact]
    public async Task TheCountReadsAsOnStartup()
    {
        var page = await Page(_fx, "Contoso Tool", "Discord");
        Assert.Equal(Loc.Instance.Format("Programs_Count", 2), page.ProgramsText);
        page.ProgramSearch = "disc";
        Assert.Equal(Loc.Instance.Format("Programs_CountFiltered", 1, 2), page.ProgramsText);
        Assert.False(page.ProgramsNoMatch);
        page.ProgramSearch = "nothing like it";
        Assert.True(page.ProgramsNoMatch);

        using var other = new AppFixture();
        var one = await Page(other, "Contoso Tool");
        Assert.Equal(Loc.Instance["Programs_CountOne"], one.ProgramsText);
    }
}
