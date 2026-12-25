using Optimizer.Core.Actions;
using Optimizer.Core.Network;

namespace Optimizer.Core.Tests;

/// <summary>The signed-in user's network drives as the registry lists them (sandbox), and whether programs run as administrator see them.</summary>
public sealed class NetworkDrivesTests : IDisposable
{
    private readonly SandboxRegistry _registry = new();

    public void Dispose() => _registry.Dispose();

    private void Map(string letter, string? path)
    {
        using var key = _registry.Open(Hive.User, $@"Network\{letter}", writable: true, create: true)!;
        if (path is not null) key.SetValue("RemotePath", path);
    }

    [Fact]
    public void WithoutNetworkDrivesNothingIsListed() => Assert.Empty(NetworkDrives.Of(_registry));

    [Fact]
    public void DrivesAreListedByLetter()
    {
        Map("Z", @"\\nas\backup");
        Map("m", @"\\nas\movies");
        Map("X", null);          // left over without a path
        Map("LPT1", @"\\pc\printer");
        Assert.Equal([new NetworkDrive("M:", @"\\nas\movies"), new NetworkDrive("Z:", @"\\nas\backup")], NetworkDrives.Of(_registry));
    }

    /// <summary>The value the catalog tweak writes is the one that is read here.</summary>
    [Fact]
    public void TheTweakLinksTheSessions()
    {
        Assert.False(NetworkDrives.AreLinked(_registry));
        var set = Assert.IsType<RegistryAction>(Assert.Single(Tweaks.TweakCatalog.Current.Get(NetworkDrives.TweakId)!.Actions));
        RegistryValue.Write(_registry, set.Hive, set.Path, set.Name, "dword", "1");
        Assert.True(NetworkDrives.AreLinked(_registry));
        RegistryValue.Write(_registry, set.Hive, set.Path, set.Name, "dword", "0");
        Assert.False(NetworkDrives.AreLinked(_registry));
    }
}
