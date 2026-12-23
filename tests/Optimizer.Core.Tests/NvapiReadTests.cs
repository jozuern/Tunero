using Optimizer.Core.Interop;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>Read-only NVAPI DRS checks on this machine (Category=Hardware). No setting is written or saved.</summary>
public class NvapiReadTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Hardware")]
    public void BaseProfileSettingsAreReadable()
    {
        if (!Nvapi.Available)
        {
            output.WriteLine("NVAPI not available on this machine");
            return;
        }
        using var s = new Nvapi.Session();
        var profile = s.BaseProfile();
        foreach (var (name, id) in new[]
                 {
                     ("PowerMode", Nvapi.SettingPreferredPState), ("FRL", Nvapi.SettingFrameRateLimiter), ("VSync", Nvapi.SettingVSyncMode),
                     ("PreRender", Nvapi.SettingPreRenderLimit), ("ShaderCache", Nvapi.SettingShaderCacheMaxSize), ("Texture", Nvapi.SettingTextureQuality),
                     ("BatteryBoost", Nvapi.SettingBatteryBoostFps), ("GsyncMode", Nvapi.SettingVrrMode),
                 })
        {
            var status = s.GetStatus(profile, id, out var value, out var location);
            output.WriteLine($"{name,-12} status={status} value=0x{value:X} location={location}");
            // 0 = set somewhere, -160 = not set (driver default). -9 would mean our struct layout is wrong.
            Assert.True(status is 0 or -160, $"{name}: NVAPI status {status}");
        }
    }

    /// <summary>
    /// What the driver says about each display and the DLSS override, and that a game's exe is found by its full path: the
    /// values to compare with the NVIDIA App on a real PC.
    /// </summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public void DisplayAndGameProfileReadsAnswer()
    {
        output.WriteLine($"screens off: {Platform.DisplayPower.ScreensOff()?.ToString() ?? "unknown"}");
        if (!Nvapi.Available) return;
        foreach (var gdi in Enumerable.Range(1, 8).Select(i => $@"\\.\DISPLAY{i}"))
            if (Nvapi.VrrInfo(gdi) is { } vrr) output.WriteLine($"{gdi}: {vrr}, adaptive sync disabled: {Nvapi.AdaptiveSyncDisabled(gdi)}");
        using var s = new Nvapi.Session();
        foreach (var (name, id) in new[]
                 {
                     ("GsyncMode", Nvapi.SettingVrrMode), ("GsyncRequest", Nvapi.SettingVrrRequestState), ("DLSS override", Nvapi.SettingDlssOverride), ("DLSS preset", Nvapi.SettingDlssPreset),
                 })
        {
            var status = s.GetStatus(s.BaseProfile(), id, out var value, out var location, out var predefined);
            output.WriteLine($"{name}: status={status} value=0x{value:X} location={location} predefined={predefined}");
            Assert.True(status is Nvapi.Ok or Nvapi.SettingNotFound, $"{name}: NVAPI status {status}");
        }
        var settings = new Actions.SystemNvidiaSettings();
        foreach (var game in Hardware.Probes.SoftwareProbe.Read(Catalog.CatalogData.Current).Games.Where(g => g.Executable is not null))
        {
            var (byPath, byName) = (s.ProfileForExe(game.Executable!, create: false), s.ProfileForExe(Path.GetFileName(game.Executable!), create: false));
            output.WriteLine($"{Path.GetFileName(game.Executable)}: profile {byPath != IntPtr.Zero}, the same by name {byPath == byName}, "
                + string.Join(", ", new[] { Nvapi.SettingVSyncMode, Nvapi.SettingFrameRateLimiter, Nvapi.SettingPreRenderLimit, Nvapi.SettingPreferredPState, Nvapi.SettingDlssPreset }
                    .Select(id => settings.ReadEffective(game.Executable!, id)?.ToString() ?? "not read")));
        }
    }
}
