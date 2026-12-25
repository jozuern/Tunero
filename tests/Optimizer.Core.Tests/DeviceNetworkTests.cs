using Optimizer.Core.Actions;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public class DeviceNetworkTests
{
    private static CpuInfo Cpu(int cores, int threads, bool hybrid = false, int performanceCores = 8) => TestData.Cpu9700K() with
    {
        Cores = cores,
        Threads = threads,
        CoresByEfficiencyClass = hybrid ? new Dictionary<int, int> { [0] = cores - performanceCores, [1] = performanceCores } : new Dictionary<int, int> { [0] = cores },
    };

    [Theory]
    [InlineData(8, 8, false, 2)]     // i7-9700K: core 2
    [InlineData(8, 16, false, 4)]    // SMT: first thread of core 2
    [InlineData(16, 24, true, 4)]    // hybrid with SMT P-cores first
    [InlineData(24, 24, true, null)] // hybrid without SMT: interleaved numbering, no default
    [InlineData(2, 4, false, null)]  // too few cores
    public void AffinityTarget(int cores, int threads, bool hybrid, int? expected) =>
        Assert.Equal(expected, DeviceTweaks.AffinityTarget(Cpu(cores, threads, hybrid)));

    /// <summary>An i5-1235U: its two P-cores are the logical processors 0 to 3, so 4 is already an E-core.</summary>
    [Fact]
    public void AffinityTargetIsNeverAnEfficiencyCore()
    {
        Assert.Null(DeviceTweaks.AffinityTarget(Cpu(10, 12, hybrid: true, performanceCores: 2)));
        Assert.Equal(4, DeviceTweaks.AffinityTarget(Cpu(12, 16, hybrid: true, performanceCores: 4)));
    }

    [Fact]
    public void DeviceTweaksOnlyForMsiCapableDevicesAndNvidiaGames()
    {
        var p = new HardwareProfile
        {
            Os = TestData.Os(),
            Cpu = TestData.Cpu9700K(),
            Gpus = [TestData.Gpu("NVIDIA GeForce RTX 2070", Vendor.Nvidia, null)],
            Software = new SoftwareInfo([], [], []) { Games = [new InstalledGame("Counter-Strike 2", "Steam", @"D:\cs2", @"D:\cs2\game\bin\win64\cs2.exe")] },
            Extras = new HardwareExtras
            {
                MsiDevices =
                [
                    new MsiDevice(@"PCI\VEN_10DE&DEV_1F02\4&1", "RTX 2070", "gpu", 0x3, 1, null),
                    new MsiDevice(@"PCI\VEN_8086&DEV_15BC\3", "I219-V", "nic", 0x1, null, null), // line-based only
                ],
            },
        };
        var tweaks = DeviceTweaks.Build(p);
        var msi = Assert.Single(tweaks, t => t.Id.StartsWith("device.msi.", StringComparison.Ordinal));
        Assert.True(msi.IsBootCritical);
        Assert.Equal(Risk.Expert, msi.EffectiveRisk);
        Assert.False(msi.IsBatchSafe);
        var reg = Assert.IsType<RegistryAction>(msi.Actions.Single());
        Assert.Equal(@"SYSTEM\CurrentControlSet\Enum\PCI\VEN_10DE&DEV_1F02\4&1\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties", reg.Path);

        var affinity = Assert.Single(tweaks, t => t.Id.StartsWith("device.affinity.", StringComparison.Ordinal));
        var mask = affinity.Actions.OfType<RegistryAction>().Single(a => a.Name == "AssignmentSetOverride");
        Assert.Equal("0400000000000000", mask.Value.GetString()); // 1 << 2, KAFFINITY little endian

        // Since 2.0 the power mode per game is on the game's own row; a change 1.x made is still described and undone.
        Assert.DoesNotContain(tweaks, t => t.Id.StartsWith("nvidia.game.", StringComparison.Ordinal));
        var game = DeviceTweaks.NvidiaGameMaxPerformance(p.Software!.Games[0]);
        Assert.Equal(DeviceTweaks.NvidiaGameId(p.Software.Games[0].Executable!), game.Id);
        Assert.Equal("Counter-Strike 2", game.Subject);
        var drs = Assert.IsType<NvidiaDrsAction>(game.Actions.Single());
        Assert.Equal((Nvapi.SettingPreferredPState, Nvapi.PStatePreferMax), (drs.SettingId, drs.Value!.Value));
    }

    /// <summary>The driver knows programs by file name: two copies of one program are one line, two programs are two.</summary>
    [Fact]
    public void AGameProfileNamesEveryProgramOnce()
    {
        InstalledGame Game(params string[] exes) => new("Game", "Steam", @"D:\g", exes[0]) { Executables = exes };
        string[] Profiles(InstalledGame g) => DeviceTweaks.NvidiaGameMaxPerformance(g).Actions.OfType<NvidiaDrsAction>().Select(a => a.Profile).ToArray();
        Assert.Equal([@"D:\g\multiexe\Six.exe"], Profiles(Game(@"D:\g\multiexe\Six.exe", @"D:\g\Six.exe")));
        Assert.Equal([@"D:\g\cod.exe", @"D:\g\sp\sp26-cod.exe"], Profiles(Game(@"D:\g\cod.exe", @"D:\g\sp\sp26-cod.exe")));
    }

    [Fact]
    public void DnsQueryPacketFollowsRfc1035()
    {
        var q = DnsBenchmark.BuildQuery(0x1234, "www.example.com");
        Assert.Equal([0x12, 0x34, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0], q[..12]);
        Assert.Equal(3, q[12]);
        Assert.Equal("www"u8.ToArray(), q[13..16]);
        Assert.Equal([0, 0, 1, 0, 1], q[^5..]);
        Assert.True(DnsBenchmark.IsAnswerTo([0x12, 0x34, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0], 0x1234));
        Assert.False(DnsBenchmark.IsAnswerTo([0x12, 0x34, 0x81, 0x83, 0, 1, 0, 0, 0, 0, 0, 0], 0x1234)); // NXDOMAIN
        Assert.False(DnsBenchmark.IsAnswerTo([0x12, 0x35, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0], 0x1234));
        Assert.Equal(2.5, DnsBenchmark.Median([1, 2, 3, 4]));
    }

    /// <summary>
    /// The benchmark's public servers are the DNS presets of the catalog: each measured address is the first server of the
    /// preset that "Use the fastest" offers, and every preset with servers is measured. A preset added or changed in the
    /// catalog without the benchmark would measure an old address or offer nothing.
    /// </summary>
    [Fact]
    public void TheBenchmarkMeasuresTheDnsPresetsOfTheCatalog()
    {
        var presets = TweakCatalog.Current.Tweaks.Where(t => t.Id.StartsWith("network.dns.", StringComparison.Ordinal))
            .Select(t => (t.Id, Servers: t.Actions.OfType<DnsAction>().Single().Servers))
            .Where(p => p.Servers != "dhcp")
            .ToList();
        Assert.NotEmpty(presets);
        foreach (var (name, address) in DnsBenchmark.PublicServers)
        {
            var id = DnsBenchmark.PresetFor(address);
            Assert.True(id is not null, $"{name}: no preset");
            var servers = presets.Single(p => p.Id == id).Servers;
            Assert.Equal(address.ToString(), servers.Split(',')[0].Trim());
        }
        Assert.Equal(presets.Select(p => p.Id).Order(), DnsBenchmark.PublicServers.Select(s => DnsBenchmark.PresetFor(s.Address)).Order());
    }

    /// <summary>IPv6 resolvers count as current servers (IPv4 first); Windows' fec0:: placeholders do not.</summary>
    [Fact]
    public void CurrentServersIncludeIpv6ButNotSiteLocalPlaceholders()
    {
        var servers = DnsBenchmark.Usable([
            System.Net.IPAddress.Parse("2a02:908::1"), System.Net.IPAddress.Parse("fec0:0:0:ffff::1"),
            System.Net.IPAddress.Parse("192.168.1.1"), System.Net.IPAddress.Parse("192.168.1.1"),
        ]);
        Assert.Equal(["192.168.1.1", "2a02:908::1"], servers.Select(s => s.ToString()));
    }

    /// <summary>
    /// WMI sets DNS servers only on a connected adapter. The undo for one that is disconnected (code 84) or unplugged (no
    /// row) writes them into the key Windows reads when the adapter comes back; only an adapter without a key is unknown.
    /// </summary>
    [Fact]
    public void DnsServersOfADisconnectedAdapterAreRestoredInItsKey()
    {
        using var registry = new SandboxRegistry();
        var adapter = new Guid("a1b2c3d4-0000-4000-8000-000000000001");
        var path = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapter:B}";
        string? Servers() => RegistryValue.Read(registry, Hive.Machine, path, "NameServer").Data;
        RegistryValue.Write(registry, Hive.Machine, path, "NameServer", "string", "1.1.1.1,1.0.0.1");

        SystemNetworkManager.Finish(registry, adapter, null, code: null);
        Assert.Equal("", Servers());
        SystemNetworkManager.Finish(registry, adapter, ["192.168.1.1", "9.9.9.9"], SystemNetworkManager.IpNotEnabled);
        Assert.Equal("192.168.1.1,9.9.9.9", Servers());

        // Done by WMI: nothing left to write. Another error stays one, and nothing is written beside it.
        SystemNetworkManager.Finish(registry, adapter, null, code: 0);
        SystemNetworkManager.Finish(registry, adapter, null, code: 1);
        Assert.Throws<InvalidOperationException>(() => SystemNetworkManager.Finish(registry, adapter, null, code: 70));
        Assert.Equal("192.168.1.1,9.9.9.9", Servers());
        Assert.Throws<InvalidOperationException>(() => SystemNetworkManager.Finish(registry, Guid.NewGuid(), null, code: null));
    }

    [Fact]
    public void CatalogParsesNewActionTypes()
    {
        var c = TweakCatalog.Current;
        var nic = Assert.IsType<NicPropertyAction>(c.Get("network.nicPowerSavingOff")!.Actions.Single());
        Assert.Equal("ethernet", nic.Media);
        Assert.Equal("0", nic.Properties["*EEE"]);
        Assert.Equal(24u, Assert.IsType<NicPropertyAction>(c.Get("network.nicAllowPowerOffOff")!.Actions.Single()).Dwords["PnPCapabilities"]);
        var shader = Assert.IsType<NvidiaDrsAction>(c.Get("nvidia.shaderCacheUnlimited")!.Actions.Single());
        Assert.Equal((Nvapi.SettingShaderCacheMaxSize, Nvapi.ShaderCacheUnlimited), (shader.SettingId, shader.Value!.Value));
        var dns = c.Get("network.dns.cloudflare")!;
        Assert.Equal("{nic}", Assert.IsType<DnsAction>(dns.Actions[0]).InterfaceGuid);
        Assert.Equal("{nic}", Assert.IsType<Dns6Action>(dns.Actions[1]).InterfaceGuid);
        Assert.Contains("network.dns.google", dns.ConflictsWith);
        Assert.Equal(Risk.Expert, c.Get("network.interruptModerationOff")!.EffectiveRisk);
    }

    [Fact]
    public void RecommendationPlanPutsFixesFirstAndExcludesUnsafe()
    {
        var fix = Findings.Checks.RuntimeFixes.PowerModeBestPerformance();
        var finding = new Finding { Id = "F8.powerMode", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 3, Fix = fix };
        var safe = TweakCatalog.Current.Get("gpu.gameMode")!;
        var expert = TweakCatalog.Current.Get("network.interruptModerationOff")!;
        TweakStatus S(TweakDefinition t) => new(t, TweakState.NotApplied, t.Impact.Gaming, [], null, true, [], false);

        var gaming = Catalog.CatalogData.Current.Profiles.Default;
        var plan = Recommendations.Build(Profiles.ProfileView.For(gaming, [S(safe), S(expert)], new Facts()), [finding]);
        Assert.Equal(["fix.powerMode", "gpu.gameMode"], plan.Items.Select(i => i.Tweak.Id));
        Assert.Same(finding, plan.Items[0].FixesFinding);
        Assert.Equal("network.interruptModerationOff", Assert.Single(plan.Excluded).Tweak.Id);
    }
}
