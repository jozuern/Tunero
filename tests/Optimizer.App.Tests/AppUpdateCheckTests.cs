using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Apps;

namespace Optimizer.App.Tests;

/// <summary>
/// Install &amp; update: Update only where "Check for updates" found a newer version in winget. Before a check nothing is
/// known, so no row offers it; after Update all the rows are back to that state.
/// </summary>
public sealed class AppUpdateCheckTests
{
    private static AppRow Row(bool installed = true, AppScope scope = AppScope.Machine) =>
        new(new AppEntry { Id = "7zip.7zip", Name = "7-Zip", Scope = scope }, "en", installed);

    [Fact]
    public void UpdateShowsOnlyWithANewerVersion()
    {
        var row = Row();
        Assert.False(row.CanUpdate);
        Assert.Equal(Loc.Instance["Apps_Installed"], row.StateText);

        row.ShowUpdate(new WingetUpgrade("7-Zip 23.01 (x64 edition)", "7zip.7zip", "23.01.00.0", "26.04"));
        Assert.True(row.CanUpdate);
        Assert.Equal(Loc.Instance.Format("Apps_UpdateAvailable", "23.01.00.0", "26.04"), row.StateText);

        row.ShowUpdate(null);
        Assert.False(row.CanUpdate);
        Assert.Equal(Loc.Instance["Apps_UpToDate"], row.StateText);

        row.ForgetUpdateCheck();
        Assert.False(row.CanUpdate);
        Assert.Equal(Loc.Instance["Apps_Installed"], row.StateText);
    }

    /// <summary>Not installed, or installed per user (it updates in its own installer): the check changes nothing.</summary>
    [Fact]
    public void OtherRowsKeepTheirState()
    {
        var missing = Row(installed: false);
        missing.ShowUpdate(null);
        Assert.Equal("", missing.StateText);
        Assert.False(missing.CanUpdate);

        var perUser = Row(scope: AppScope.User);
        perUser.ShowUpdate(new WingetUpgrade("7-Zip", "7zip.7zip", "1", "2"));
        Assert.Equal(Loc.Instance["Apps_Installed"], perUser.StateText);
        Assert.False(perUser.CanUpdate);
    }
}
