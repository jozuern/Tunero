using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Platform;
using Optimizer.Core.Apps;

namespace Optimizer.App.Tests;

/// <summary>
/// Installing a package found in the winget search. winget refuses an installer whose manifest names no scope when one is
/// asked for: after the whole PC and the signed-in user it is asked without one. winget is the fake process runner and
/// the run as the user is the test's own; nothing is installed.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class WingetSearchInstallTests : IDisposable
{
    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    /// <param name="machine">winget's code for --scope machine.</param>
    /// <param name="user">Its code for --scope user as the signed-in user; null: it did not start or not end.</param>
    /// <param name="free">Its code without a scope.</param>
    /// <param name="runs">What was asked for, in order.</param>
    [Theory]
    [InlineData(0, 0, 0, "Apps_Installed", new[] { "machine" })]
    [InlineData(Winget.NoApplicableInstaller, 0, 0, "Apps_Installed", new[] { "machine", "user" })]
    [InlineData(Winget.NoApplicableInstaller, Winget.NoApplicableInstaller, 0, "Apps_Installed", new[] { "machine", "user", "none" })]
    [InlineData(Winget.NoApplicableInstaller, Winget.NoApplicableInstaller, 1603, "Apps_Failed", new[] { "machine", "user", "none" })]
    [InlineData(Winget.NoApplicableInstaller, 5, 0, "Apps_Failed", new[] { "machine", "user" })]
    [InlineData(Winget.NoApplicableInstaller, null, 0, "Apps_UserInstallUnknown", new[] { "machine", "user" })]
    [InlineData(1603, 0, 0, "Apps_Failed", new[] { "machine" })]
    public async Task APackageWithoutAScopeIsInstalledInTheEnd(int machine, int? user, int free, string text, string[] runs)
    {
        var asked = new List<string>();
        _fx.Pc.Processes.StreamHandler = (_, args) =>
        {
            Assert.StartsWith("install --id Audacity.Audacity ", args, StringComparison.Ordinal);
            var scoped = args.Contains(" --scope ", StringComparison.Ordinal);
            if (scoped) Assert.Contains(" --scope machine ", args, StringComparison.Ordinal);
            asked.Add(scoped ? "machine" : "none");
            return (scoped ? machine : free, []);
        };
        var page = new AppsViewModel(_fx.Host, _fx.Services, _fx.Dialogs)
        {
            InstallAsUser = (winget, app) =>
            {
                Assert.Equal((@"C:\User\winget.exe", AppScope.User, "user"), (winget, app.Scope, app.WingetScope));
                asked.Add("user");
                return Task.FromResult(user);
            },
        };
        page.UseWinget(@"C:\Trusted\winget.exe", @"C:\User\winget.exe");
        var row = new WingetResultRow(new WingetSearchResult("Audacity", "Audacity.Audacity", "4.0.2"));
        await page.InstallFoundCommand.ExecuteAsync(row);

        Assert.Equal(runs, asked);
        var code = asked[^1] switch { "machine" => machine, "user" => user ?? 0, _ => free };
        Assert.Equal(Loc.Instance.Format(text, $"0x{code:X8}"), row.StateText);
        Assert.False(row.IsInstalling);
    }

    /// <summary>
    /// Tunero runs under a separate administrator account: a package that names no scope can carry a per-user installer, and
    /// started by the administrator it would land in that account. It is installed as the signed-in user, as the question said.
    /// </summary>
    [Fact]
    public async Task WithASeparateAdministratorAPackageWithoutAScopeIsInstalledAsTheUser()
    {
        var elevation = new ElevationInfo(true, @"PC\Admin", "S-1-5-21-1000000001-1000000002-1000000003-500", @"PC\Tester", AppFixture.UserSid, AdministratorProtection: false);
        var services = new AppServices(_fx.Pc.Context, _fx.Pc.Store, elevation, _fx.Pc.RestorePoints, _fx.Pc.ChangeLock, _fx.Services.Os);
        var elevated = new List<string>();
        _fx.Pc.Processes.StreamHandler = (_, args) =>
        {
            elevated.Add(args);
            return (Winget.NoApplicableInstaller, []);
        };
        var asUser = new List<string?>();
        var page = new AppsViewModel(_fx.Host, services, _fx.Dialogs)
        {
            InstallAsUser = (_, app) =>
            {
                Assert.Equal(AppScope.User, app.Scope);
                asUser.Add(app.WingetScope);
                return Task.FromResult<int?>(app.WingetScope is null ? 0 : Winget.NoApplicableInstaller);
            },
        };
        page.UseWinget(@"C:\Trusted\winget.exe", @"C:\User\winget.exe");
        var row = new WingetResultRow(new WingetSearchResult("Audacity", "Audacity.Audacity", "4.0.2"));
        await page.InstallFoundCommand.ExecuteAsync(row);

        Assert.Contains(" --scope machine ", Assert.Single(elevated), StringComparison.Ordinal);
        Assert.Equal(["user", null], asUser);
        Assert.Equal(Loc.Instance["Apps_Installed"], row.StateText);
    }
}
