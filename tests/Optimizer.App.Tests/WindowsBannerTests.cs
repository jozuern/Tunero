using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Platform;

namespace Optimizer.App.Tests;

/// <summary>
/// The Overview's banner about the Windows build: an Insider build newer than the validated ones gets one banner, not
/// two, and no banner shows the raw flighting values of the registry (they are in System info).
/// </summary>
public sealed class WindowsBannerTests
{
    private const string Build = "26320.10137";

    [Fact]
    public void AnInsiderBuildNewerThanTheValidatedOnesIsOneWarning()
    {
        var banner = Assert.Single(MainViewModel.WindowsBanners(OsGateResult.SupportedNotValidated, insider: true, Build));
        Assert.True(banner.IsWarning);
        Assert.Equal(Loc.Instance.Format("Banner_InsiderNotValidated", Build), banner.Text);
        Assert.Contains(Build, banner.Text);
    }

    [Fact]
    public void EachStateAloneKeepsItsOwnBanner()
    {
        var newer = Assert.Single(MainViewModel.WindowsBanners(OsGateResult.SupportedNotValidated, insider: false, Build));
        Assert.Equal((Loc.Instance.Format("Banner_NotValidated", Build), true), (newer.Text, newer.IsWarning));

        var insider = Assert.Single(MainViewModel.WindowsBanners(OsGateResult.Supported, insider: true, Build));
        Assert.Equal((Loc.Instance["Banner_Insider"], false), (insider.Text, insider.IsWarning));
        Assert.DoesNotContain('=', insider.Text);

        Assert.Empty(MainViewModel.WindowsBanners(OsGateResult.Supported, insider: false, Build));
        // 24H2 in the Release Preview channel: no longer supported, and still an Insider PC.
        Assert.Equal([Loc.Instance["Banner_Unsupported"], Loc.Instance["Banner_Insider"]],
            MainViewModel.WindowsBanners(OsGateResult.Unsupported, insider: true, "26100.1").Select(b => b.Text));
    }
}
