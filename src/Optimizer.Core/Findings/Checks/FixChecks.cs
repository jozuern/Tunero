using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Findings.Checks;

/// <summary>Fixes that depend on this PC's exact values (display mode, game paths) are built at scan time.</summary>
public static class RuntimeFixes
{
    public const string RefreshRateDoc = "fix.refreshRate";
    public const string GpuPreferenceDoc = "fix.gpuPreference";

    // One id per monitor, not per display name: Windows can give the name to another monitor later, whose own fix must not
    // find this one's backup. Without a device path (Windows did not name the monitor) the display name has to do.
    public static TweakDefinition RefreshRate(DisplayInfo d, Func<string, bool>? hasBackup = null) => new()
    {
        Id = d.MonitorDevicePath.Length > 0
            ? TweakIds.OrLegacy($"fix.refreshRate.{TweakIds.Slug(d.MonitorDevicePath)}", EarlierRefreshRateId(d), hasBackup)
            : EarlierRefreshRateId(d),
        Docs = RefreshRateDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 5, Basis = "situational", Effect = ["smooth", "latency"] },
        Risk = Risk.Safe,
        Hidden = true,
        Actions =
        [
            new DisplayModeAction
            {
                GdiName = d.GdiName, Width = d.Width, Height = d.Height, RefreshHz = d.MaxOfferedRefreshAtCurrentResolution,
                MonitorDevicePath = d.MonitorDevicePath.Length > 0 ? d.MonitorDevicePath : null,
            },
        ],
        Fixes = [RefreshRateCheck.Id],
        Sources = ["https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw"],
    };

    /// <summary>The id up to 1.8.5: the display name ("DISPLAY1").</summary>
    private static string EarlierRefreshRateId(DisplayInfo d) => $"fix.refreshRate.{d.GdiName.TrimStart('\\', '.')}";

    /// <summary>
    /// A fix as part of an earlier change of the same setting, while that change is in place. The refresh rate gets the id an
    /// earlier version gave it, while only that id has a backup: a second change on top would list the first as reset by
    /// Windows. The fixes of the global NVIDIA profile share the frame limit: as a change of its own the engine would refuse the
    /// second one, so it joins the first, and one undo restores both. Other fixes stay as they are. The checks know no backups:
    /// <see cref="ScanService.Evaluate"/> asks here, so everybody who shows or applies the fix of a result has the id of its change.
    /// </summary>
    /// <param name="resolve">The definition of a change that is in place (<see cref="TweakEngine.Resolve(string)"/>).</param>
    public static TweakDefinition WithEarlierId(TweakDefinition fix, IEnumerable<DisplayInfo>? displays, Func<string, bool> hasBackup, Func<string, TweakDefinition?> resolve)
    {
        if (fix is { Docs: RefreshRateDoc, Actions: [DisplayModeAction mode] } && displays?.FirstOrDefault(d => d.GdiName == mode.GdiName) is { } display)
            return RefreshRate(display, hasBackup);
        if (!NvidiaGlobalIds.Contains(fix.Id)) return fix;
        var earlier = NvidiaGlobalIds.Where(id => id != fix.Id && hasBackup(id)).Select(resolve).OfType<TweakDefinition>()
            .FirstOrDefault(t => t.Actions.Any(a => fix.Actions.Any(n => n.TargetKey == a.TargetKey)));
        return earlier is null ? fix : new TweakDefinition
        {
            Id = earlier.Id,
            Docs = fix.Docs,
            Category = fix.Category,
            Impact = fix.Impact,
            Risk = fix.Risk,
            Preview = fix.Preview,
            Hidden = fix.Hidden,
            // The earlier change's other settings stay part of it, or undo would leave them out of what it lists.
            Actions = [.. fix.Actions, .. earlier.Actions.Where(a => fix.Actions.All(n => n.TargetKey != a.TargetKey))],
            Fixes = fix.Fixes,
            Sources = fix.Sources,
        };
    }

    /// <summary>The fixes that write the global NVIDIA profile. Each can write the frame rate limit.</summary>
    private static readonly string[] NvidiaGlobalIds = ["fix.nvidiaGlobal", "fix.nvidiaGsyncSetup", "fix.nvidiaFrameCap"];

    public const string NvidiaGlobalDoc = "fix.nvidiaGlobal";
    public const string NvidiaFrameCapDoc = "fix.nvidiaFrameCap";
    public const string NvidiaGsyncSetupDoc = "fix.nvidiaGsyncSetup";
    public const string DlssModelDoc = "fix.dlssModel";
    public const string PowerModeDoc = "fix.powerMode";
    public const string EthernetAutoDoc = "fix.ethernetAuto";

    public static IReadOnlyList<string> DocIds => [RefreshRateDoc, GpuPreferenceDoc, NvidiaGlobalDoc, NvidiaFrameCapDoc, NvidiaGsyncSetupDoc, DlssModelDoc, PowerModeDoc, EthernetAutoDoc, .. LeftoverFixes.DocIds];

    /// <summary>
    /// Removes the global profile's own values for the given settings, so the driver defaults apply again.
    /// <paramref name="frameCap"/>: with G-SYNC the frame rate limit is set to it instead of removed, so this fix alone owns
    /// that setting (a reset to "off" would only make the scan offer <see cref="NvidiaFrameCap"/> or
    /// <see cref="NvidiaGsyncSetup"/> next, which the engine then blocks as a change of the same setting).
    /// </summary>
    public static TweakDefinition NvidiaGlobalReset(IEnumerable<uint> settings, uint? frameCap = null) => new()
    {
        Id = "fix.nvidiaGlobal",
        Docs = NvidiaGlobalDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 4, Basis = "situational", Effect = ["fps", "latency"] },
        Risk = Risk.Safe,
        Preview = true,
        Hidden = true,
        Actions = settings.Select(id => (TweakAction)new NvidiaDrsAction
        {
            Profile = "global",
            SettingId = id,
            Value = id == Nvapi.SettingFrameRateLimiter ? frameCap : null,
        }).ToList(),
        Fixes = [NvidiaGlobalCheck.Id],
        Sources =
        [
            "https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html",
            "https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h",
            "https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/5/",
        ],
    };

    /// <summary>
    /// Global NVIDIA frame rate limit (FRL_FPS_ID, documented in NvApiDriverSettings.h) 3 FPS below the G-SYNC display's
    /// refresh rate. Preview: that the NVIDIA App's "Max Frame Rate" is this setting is not yet confirmed on real hardware.
    /// </summary>
    public static TweakDefinition NvidiaFrameCap(int fps) => new()
    {
        Id = "fix.nvidiaFrameCap",
        Docs = NvidiaFrameCapDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 2, Basis = "situational", Effect = ["latency"] },
        Risk = Risk.Safe,
        Preview = true,
        Hidden = true,
        Actions = [new NvidiaDrsAction { Profile = "global", SettingId = Nvapi.SettingFrameRateLimiter, Value = (uint)fps }],
        Fixes = [NvidiaGlobalCheck.Id],
        Sources =
        [
            "https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h",
            "https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/5/",
        ],
    };

    /// <summary>
    /// The two driver settings that belong to G-SYNC, set and undone together: V-Sync forced on and the global limit 3 FPS below
    /// the refresh rate. For a PC with V-Sync forced on already the limit alone is missing (<see cref="NvidiaFrameCap"/>).
    /// Preview for the same reason as that one.
    /// </summary>
    public static TweakDefinition NvidiaGsyncSetup(int fps) => new()
    {
        Id = "fix.nvidiaGsyncSetup",
        Docs = NvidiaGsyncSetupDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 2, Basis = "situational", Effect = ["latency", "stutter"] },
        Risk = Risk.Safe,
        Preview = true,
        Hidden = true,
        Actions =
        [
            new NvidiaDrsAction { Profile = "global", SettingId = Nvapi.SettingVSyncMode, Value = Nvapi.VSyncForceOn },
            new NvidiaDrsAction { Profile = "global", SettingId = Nvapi.SettingFrameRateLimiter, Value = (uint)fps },
        ],
        Fixes = [NvidiaGlobalCheck.Id],
        Sources =
        [
            "https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h",
            "https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/",
        ],
    };

    /// <summary>
    /// DLSS model K (the first transformer model) wherever a driver profile forces a newer one. Preview: how the NVIDIA App shows
    /// the value it did not write itself is not confirmed on such a card.
    /// </summary>
    public static TweakDefinition DlssModel(IEnumerable<DlssOverride> overrides) => new()
    {
        Id = "fix.dlssModel",
        Docs = DlssModelDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 3, Basis = "situational", Effect = ["fps"] },
        Risk = Risk.Safe,
        Preview = true,
        Hidden = true,
        Actions = overrides.Select(o => (TweakAction)new NvidiaDrsAction { Profile = o.Profile, SettingId = Nvapi.SettingDlssPreset, Value = Nvapi.DlssPresetK }).ToList(),
        Fixes = [DlssModelCheck.Id],
        Sources =
        [
            "https://www.nvidia.com/en-us/geforce/news/dlss-4-5-super-resolution-available-now/",
            "https://www.techspot.com/article/3080-nvidia-dlss-45-vs-dlss-4/",
            "https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h",
        ],
    };

    /// <summary>Power mode "Best performance" while plugged in.</summary>
    public static TweakDefinition PowerModeBestPerformance() => new()
    {
        Id = "fix.powerMode",
        Docs = PowerModeDoc,
        Category = "Fixes",
        // Lower on desktops: Windows ships values for the power modes only on PCs with a battery (see PowerModeCheck).
        Impact = new ImpactInfo { Gaming = 1, Basis = "situational", Effect = ["fps"] },
        ImpactOverrides = [new ImpactOverride { When = new Condition { Fact = "system.laptop", Eq = JsonSerializer.SerializeToElement(true) }, Gaming = 2, ReasonKey = "impact.laptopPowerMode" }],
        Risk = Risk.Safe,
        Hidden = true,
        Actions = [new PowerModeAction { Overlay = FirmwareExtras.OverlayBestPerformance }],
        Fixes = [PowerModeCheck.Id],
        // Same Windows setting as the Quiet profile's power mode: one would silently overwrite the other's backup.
        ConflictsWith = ["quiet.powerModeEfficiency"],
        Sources = ["https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider"],
    };

    // The id is built by hand, from before TweakIds.Slug: it stays, because backups of earlier versions carry it, and an
    // interface GUID is already unique and plain.
    /// <summary>Sets one Ethernet adapter's speed back to auto-negotiation.</summary>
    public static TweakDefinition EthernetAuto(NicDetail nic) => new()
    {
        Id = $"fix.ethernetAuto.{nic.Id.Trim('{', '}').ToLowerInvariant()}",
        Docs = EthernetAutoDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 1, Basis = "situational", Effect = ["none"] },
        Risk = Risk.Safe,
        Preview = true,
        Hidden = true,
        Actions = [new NicPropertyAction { Properties = new(StringComparer.OrdinalIgnoreCase) { ["*SpeedDuplex"] = "0" }, InterfaceGuid = nic.Id, Media = "ethernet" }],
        Fixes = [EthernetSpeedCheck.Id],
        Sources = ["https://learn.microsoft.com/en-us/windows-hardware/drivers/network/enumeration-keywords"],
    };

    public static TweakDefinition GpuPreference(IEnumerable<InstalledGame> games) => GpuPreference(games.SelectMany(g => g.Executables), GpuPreferenceDoc, null);

    /// <summary>
    /// The same for one game, from its row on the Games page: a change of its own, with its own undo. While the change for all
    /// games (<see cref="GpuPreference(IEnumerable{InstalledGame})"/>, the only one up to 1.8.5) holds one of its programs, it
    /// joins that one: the engine would refuse a second change of the same program.
    /// </summary>
    /// <param name="joined">The other programs of the change for all games, to join it; null for a change of its own.</param>
    public static TweakDefinition GpuPreferenceFor(InstalledGame game, IEnumerable<string>? joined = null) =>
        joined is null ? GpuPreference(game.Executables, GpuPreferenceIdOf(game), game.Name) : GpuPreference(game.Executables.Concat(joined), GpuPreferenceDoc, null);

    public static string GpuPreferenceIdOf(InstalledGame game) => $"{GpuPreferenceDoc}.{TweakIds.Slug(game.Executable ?? game.InstallDir)}";

    private static TweakDefinition GpuPreference(IEnumerable<string> programs, string id, string? subject) => new()
    {
        Id = id,
        Subject = subject,
        Docs = GpuPreferenceDoc,
        Category = "Fixes",
        Impact = new ImpactInfo { Gaming = 2, Basis = "situational", Effect = ["fps"] },
        Risk = Risk.Safe,
        Scope = TweakScope.User,
        Hidden = true,
        Actions = programs.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(exe => (TweakAction)new RegistryTokenAction
            {
                Hive = Hive.User,
                Path = GpuPreferences.Key,
                Name = exe,
                Token = GpuPreferences.Token,
                Value = "2",
            })
            .ToList(),
        Fixes = [GpuPreferenceCheck.Id],
        Sources = ["https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/nf-dxgi1_6-idxgifactory6-enumadapterbygpupreference"],
    };
}

/// <summary>
/// F4: games may run on the integrated GPU (laptops with hybrid graphics, desktops with the iGPU enabled).
/// Reads the per-app GPU preference (HKU\&lt;user&gt;\...\UserGpuPreferences) for each detected game. Information, not a
/// problem: the graphics driver's own profiles can route a game to the dedicated GPU without a Windows preference, and
/// the app cannot see that. Games from the Xbox app are left out: Windows can keep the preference of a packaged app under
/// its app id instead of a path, so a value written for the path could do nothing and still read as set.
/// </summary>
public sealed class GpuPreferenceCheck(IRegistryRoots? registry) : IFindingCheck
{
    public const string Id = "F4.gpuPreference";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Gpus is null) yield break;
        if (!GpuPreferences.Matter(p)) yield break;
        if (p.Software is null)
        {
            if (p.ProbeFailed("Software")) yield return Finding.NotRead(Id);
            yield break;
        }
        var games = p.Software.Games.Where(GpuPreferences.Readable).ToList();
        if (games.Count == 0) yield break;
        if (registry is null)
        {
            yield return new Finding { Id = Id, Kind = FindingKind.Finding, Status = FindingStatus.Unknown, Impact = 2, Effects = [Effect.Fps] };
            yield break;
        }

        var missing = games.Where(g => GpuPreferences.Of(registry, g) != GpuChoice.HighPerformance).ToList();

        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = missing.Count > 0 ? FindingStatus.Info : FindingStatus.Ok,
            Impact = 2,
            Effects = [Effect.Fps],
            Facts =
            [
                new("fact.gpusDetected", Docs.Labels.List(p.Gpus.Where(g => g.Kind is GpuKind.Integrated or GpuKind.Discrete)
                    .Select(g => Docs.Labels.Compose("gpuWithKind", g.Name, g.Kind == GpuKind.Integrated ? "@gpuKindIntegrated" : "@gpuKindDiscrete")))),
                .. missing.Take(FactValues.MaxGames).Select(g => new Fact("fact.gameWithoutPreference", g.Name)),
                .. FactValues.MoreGames(missing.Count),
            ],
            Fix = missing.Count > 0 ? RuntimeFixes.GpuPreference(missing) : null,
            Params = new Dictionary<string, string>
            {
                ["count"] = missing.Count.ToString(),
                ["dgpu"] = p.Gpus.First(g => g.Kind == GpuKind.Discrete).Name,
            },
        };
    }
}
