using Optimizer.Core.Backup;

namespace Optimizer.Core.Tests;

/// <summary>System Protection counts only when it covers the system drive (VM, 2026-12-17: D: alone was taken for on).</summary>
public sealed class RestorePointProtectionTests
{
    private const string C = @"\\?\Volume{dfa5aefb-857a-4b59-bdb9-4e9a8eb4d25f}\";
    private const string D = @"\\?\Volume{2d51dece-8469-4567-a810-d311fa8daafe}\";

    [Fact]
    public void ProtectionOnTheSystemDriveCounts() =>
        Assert.True(RestorePointService.ProtectsSystemDrive([C + ":(C%3A)"], C, "C"));

    [Fact]
    public void ProtectionOnAnotherDriveOnlyDoesNotCount() =>
        Assert.False(RestorePointService.ProtectsSystemDrive([D + ":RPD (D%3A)"], C, "C"));

    [Fact]
    public void BothDrivesCount() =>
        Assert.True(RestorePointService.ProtectsSystemDrive([D + ":RPD (D%3A)", C + ":(C%3A)"], C, "C"));

    [Fact]
    public void WithoutTheVolumeNameTheDriveLetterDecides()
    {
        Assert.True(RestorePointService.ProtectsSystemDrive([C + ":(C%3A)"], null, "C"));
        Assert.False(RestorePointService.ProtectsSystemDrive([D + ":RPD (D%3A)"], null, "C"));
    }

    [Fact]
    public void WithoutTheListItIsUnknown()
    {
        Assert.Null(RestorePointService.ProtectsSystemDrive(null, C, "C"));
        Assert.Null(RestorePointService.ProtectsSystemDrive([], C, "C"));
    }
}
