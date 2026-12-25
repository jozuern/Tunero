using Optimizer.App.Services;
using Optimizer.Core.Platform;
using Optimizer.Core.Updates;

namespace Optimizer.App.Tests;

/// <summary>
/// What the start shows with the first results: the offer to install, or the Start menu question. The checks (folder
/// rights, a newer installed copy, the signature) are the test's answers; nothing reads this PC's registry or files.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SetupDecisionTests : IDisposable
{
    private const string Downloaded = @"C:\Users\Test\Downloads\Tunero.exe";
    private const string Installed = @"C:\Program Files\Tunero\Tunero.exe";

    private readonly AppSettings _settings = new();
    private readonly List<string> _refreshed = [];
    private readonly List<string> _checked = [];

    public void Dispose() => ChangeGate.Instance.Busy = false;

    private static readonly PackageInstall Winget = new(PackageManager.Winget, "jozuern.Tunero_Microsoft.Winget.Source_8wekyb3d8bbwe", @"C:\TuneroTest\Packages\jozuern.Tunero", Downloaded);

    private SetupDecision Decision(string? exe = Downloaded, bool published = true, bool elevated = true, PackageInstall? package = null,
        bool adminOnly = false, string? newerInstalled = null, bool trusted = true, Action? whileChecking = null, bool portable = false) =>
        new(new InstallFacts(exe, published, elevated, () => package, null), _settings, new SetupChecks(Installed,
            path =>
            {
                _checked.Add("folder");
                return adminOnly;
            },
            () => newerInstalled,
            path =>
            {
                _checked.Add("signature");
                whileChecking?.Invoke();
                return trusted;
            },
            path => _refreshed.Add(path)) { Portable = _ => portable });

    [Fact]
    public async Task ASignedDownloadGetsTheOffer()
    {
        Assert.Equal(new SetupChoice(SetupOffer.InstallCard, true), await Decision().DecideAsync(plainStart: true));
        Assert.Empty(_refreshed);
    }

    /// <summary>A copy on a stick gets the offer too, and the offer says that the file stays there.</summary>
    [Fact]
    public async Task ACopyOnAStickIsOfferedAsACopy() =>
        Assert.Equal(new SetupChoice(SetupOffer.InstallCard, true) { Portable = true }, await Decision(portable: true).DecideAsync(true));

    /// <summary>The note for a first start waits only where the offer may come: anywhere else it would never show.</summary>
    [Fact]
    public void OnlyACopyThatMayGetTheOfferWaitsForIt()
    {
        Assert.True(Decision().MayOffer);
        Assert.False(Decision(published: false).MayOffer);
        Assert.False(Decision(elevated: false).MayOffer);
        Assert.False(Decision(exe: Installed).MayOffer);
        _settings.SetupDeclined = true;
        Assert.False(Decision().MayOffer);
    }

    /// <summary>Only the published exe run elevated can install itself: a build or a run without rights gets the Start menu question and no check runs.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ABuildOrARunWithoutRightsGetsTheStartMenuQuestion(bool published, bool elevated)
    {
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, null), await Decision(published: published, elevated: elevated).DecideAsync(true));
        Assert.Empty(_checked);
    }

    [Fact]
    public async Task WithoutAPathTheStartMenuQuestionComes() =>
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, null), await Decision(exe: null).DecideAsync(true));

    /// <summary>The installed copy refreshes its Installed apps entry (the version after an update) and asks only about the Start menu.</summary>
    [Fact]
    public async Task TheInstalledCopyRefreshesItsEntry()
    {
        var decision = Decision(exe: @"C:\PROGRAM FILES\Tunero\Tunero.exe");
        Assert.True(decision.RunsInstalled(@"C:\PROGRAM FILES\Tunero\Tunero.exe"));
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, null), await decision.DecideAsync(true));
        Assert.Equal([@"C:\PROGRAM FILES\Tunero\Tunero.exe"], _refreshed);
        Assert.Empty(_checked);
    }

    /// <summary>No card, so the start does not read the whole exe for its signature: Settings asks when it is opened.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task AStartThatShowsNoCardLeavesTheInstallToSettings(bool plainStart, bool declined)
    {
        _settings.SetupDeclined = declined;
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, null), await Decision().DecideAsync(plainStart));
        Assert.DoesNotContain("signature", _checked);
        Assert.True(await Decision().CanInstallAsync());
        Assert.Contains("signature", _checked);
    }

    /// <summary>What Settings asks for itself follows the same rules as the offer.</summary>
    [Fact]
    public async Task SettingsOffersTheInstallOnlyWhereItCanWork()
    {
        Assert.False(await Decision(trusted: false).CanInstallAsync());
        _checked.Clear();
        Assert.False(await Decision(published: false).CanInstallAsync());
        Assert.False(await Decision(elevated: false).CanInstallAsync());
        Assert.False(await Decision(exe: null).CanInstallAsync());
        Assert.False(await Decision(exe: Installed).CanInstallAsync());
        Assert.False(await Decision(package: Winget).CanInstallAsync());
        Assert.False(await Decision(adminOnly: true).CanInstallAsync());
        Assert.False(await Decision(newerInstalled: Installed).CanInstallAsync());
        Assert.DoesNotContain("signature", _checked);
    }

    /// <summary>A copy in an admin-only folder is installed already (somewhere else than Program Files): nothing to offer.</summary>
    [Fact]
    public async Task ACopyInAnAdminOnlyFolderIsNotOffered()
    {
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, false), await Decision(adminOnly: true).DecideAsync(true));
        Assert.DoesNotContain("signature", _checked);
    }

    [Fact]
    public async Task APackageManagersCopyIsNotOffered()
    {
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, false), await Decision(package: Winget).DecideAsync(true));
        Assert.DoesNotContain("signature", _checked);
    }

    /// <summary>An older download never replaces a newer installed copy.</summary>
    [Fact]
    public async Task ANewerInstalledCopyIsNotReplaced() =>
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, false), await Decision(newerInstalled: Installed).DecideAsync(true));

    [Fact]
    public async Task AnUnsignedCopyIsNotOffered() =>
        Assert.Equal(new SetupChoice(SetupOffer.StartMenuQuestion, false), await Decision(trusted: false).DecideAsync(true));

    /// <summary>The card covers no progress and no Stop, so a change that started while the signature was checked does not put it off.</summary>
    [Fact]
    public async Task ARunningChangeDoesNotDeferTheCard()
    {
        var decision = Decision(whileChecking: () => ChangeGate.Instance.Busy = true);
        Assert.Equal(new SetupChoice(SetupOffer.InstallCard, true), await decision.DecideAsync(true));
    }

    [Fact]
    public void TheInstalledCopyIsFoundByItsFullPath()
    {
        Assert.True(SetupChecks.IsInstalledCopy(@"C:\Program Files\Tunero\..\Tunero\Tunero.exe", Installed));
        Assert.False(SetupChecks.IsInstalledCopy(Downloaded, Installed));
        Assert.False(SetupChecks.IsInstalledCopy(null, Installed));
    }
}
