using System.Globalization;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Findings.Checks;

/// <summary>
/// V-Sync, G-SYNC and the frame rate limit belong together, and two checks speak about them: F20 (a display's variable
/// refresh rate) and F7 (the global driver settings). Both take their answer from here, so they never give opposite advice:
/// while F20 has something to say about a display, it also says what fits V-Sync and the limit, and F7 stays silent about both.
/// </summary>
public sealed record GsyncAdvice
{
    /// <summary>
    /// A limit this far below the refresh rate keeps a game inside the G-SYNC range. Blur Busters found 2 FPS enough at every
    /// refresh rate they measured and recommends 3.
    /// </summary>
    public const int FpsBelowRefresh = 3;

    /// <summary>G-SYNC is on for at least one display.</summary>
    public required bool GsyncOn { get; init; }

    public required bool VSyncForced { get; init; }

    /// <summary>The global limit; null when there is none.</summary>
    public required uint? Limit { get; init; }

    /// <summary>The fastest display on the NVIDIA card; 0 when unknown.</summary>
    public required double Refresh { get; init; }

    /// <summary>The fastest display with G-SYNC on (a faster one without G-SYNC next to it does not set the limit), else <see cref="Refresh"/>.</summary>
    public required double GsyncRefresh { get; init; }

    /// <summary>
    /// V-Sync is forced on and G-SYNC is off or not certain: whether that is right depends on G-SYNC, so it is not judged
    /// alone. F20 says it where it can; without displays (Remote Desktop) nothing can.
    /// </summary>
    public required bool VSyncDependsOnGsync { get; init; }

    /// <summary>
    /// G-SYNC is on and V-Sync is forced on or left to the game, so a limit below the refresh rate belongs to it. V-Sync forced
    /// off is a choice for the lowest delay, with tearing, and needs none.
    /// </summary>
    public required bool WantsLimit { get; init; }

    /// <summary>That limit is missing: a game faster than the display leaves the G-SYNC range.</summary>
    public required bool SetupMissing { get; init; }

    /// <summary>The setup lacks V-Sync as well as the limit.</summary>
    public bool NeedsVSync => SetupMissing && !VSyncForced;

    /// <summary>
    /// The limit for a display with G-SYNC: 141 at 144 Hz. Null below 60 Hz, where nobody measured it; 59.94 Hz, how many
    /// 60 Hz displays run, is not below.
    /// </summary>
    public static int? CapFor(double refreshHz) => Math.Round(refreshHz) >= 60 ? (int)Math.Floor(refreshHz) - FpsBelowRefresh : null;

    /// <summary>The limit keeps games on this display inside the G-SYNC range.</summary>
    public static bool LimitFits(uint? limit, double refreshHz) => limit is > 0 && CapFor(refreshHz) is { } cap && limit <= cap;

    public static GsyncAdvice For(HardwareProfile p, NvidiaInfo nv)
    {
        var displays = p.Displays?.Where(d => d.AdapterVendor == Vendor.Nvidia).ToList() ?? [];
        var refresh = (displays.Count > 0 ? displays : p.Displays ?? []).Select(d => d.CurrentRefresh.Hz).DefaultIfEmpty(0).Max();
        var on = displays.Where(d => nv.Gsync(d.GdiName) == GsyncState.On).Select(d => d.CurrentRefresh.Hz).ToList();
        var gsyncRefresh = on.DefaultIfEmpty(refresh).Max();
        var limit = nv.FrameRateLimit is > 0 ? nv.FrameRateLimit : null;
        var forced = nv.VSyncMode == Nvapi.VSyncForceOn;
        var wantsLimit = on.Count > 0 && CapFor(gsyncRefresh) is not null && (forced || nv.VSyncMode is null or Nvapi.VSyncPassive);
        return new GsyncAdvice
        {
            GsyncOn = on.Count > 0,
            VSyncForced = forced,
            Limit = limit,
            Refresh = refresh,
            GsyncRefresh = gsyncRefresh,
            VSyncDependsOnGsync = forced && on.Count == 0 && (p.Displays is null || nv.ScreensOff || displays.Any(d => VrrCheck.Judge(d, nv) is { Status: not (FindingStatus.Ok or FindingStatus.Unsupported) })),
            // A limit at or above the refresh rate does not keep games below it either.
            WantsLimit = wantsLimit,
            SetupMissing = wantsLimit && (limit is null || limit >= Math.Floor(gsyncRefresh)),
        };
    }

    /// <summary>
    /// What the page of a display without working G-SYNC needs to list its steps in one order: V-Sync that is forced on already,
    /// a limit that fits this display already, else the limit to set. The driver has one limit for all displays, and it follows
    /// the fastest one that can use G-SYNC: a slower one gets its own limit per game ("capPerGame"), or its page would cap the
    /// faster one.
    /// </summary>
    internal static void AddParams(Dictionary<string, string> parameters, HardwareProfile p, NvidiaInfo? nv, DisplayInfo d)
    {
        var cap = CapFor(d.CurrentRefresh.Hz)?.ToString(CultureInfo.InvariantCulture) ?? "";
        var perGame = nv is not null && p.Displays?.Any(o => o.AdapterVendor == Vendor.Nvidia
            && Math.Round(o.CurrentRefresh.Hz) > Math.Round(d.CurrentRefresh.Hz) && nv.Gsync(o.GdiName) != GsyncState.NotPossible) == true;
        parameters["vsyncOn"] = nv is { SettingsRead: true, VSyncMode: Nvapi.VSyncForceOn } ? "yes" : "";
        parameters["capOk"] = nv is { SettingsRead: true } && LimitFits(nv.FrameRateLimit, d.CurrentRefresh.Hz) ? "yes" : "";
        parameters["cap"] = perGame ? "" : cap;
        parameters["capPerGame"] = perGame ? cap : "";
    }
}

/// <summary>Values of NVIDIA driver settings as label keys or text for the "What we found" lists and the per-game profiles.</summary>
public static class NvidiaValues
{
    /// <summary>A value of one of the settings Tunero writes; null (nothing stored) reads as the driver's default.</summary>
    public static string Label(uint settingId, uint? value) => settingId switch
    {
        Nvapi.SettingFrameRateLimiter => value is > 0 and var fps ? $"{fps.ToString(CultureInfo.InvariantCulture)} FPS" : "@off",
        Nvapi.SettingPreferredPState => value switch
        {
            null or Nvapi.PStateOptimalPower => "@nvPowerNormal",
            Nvapi.PStatePreferMax => "@nvPowerMax",
            Nvapi.PStatePreferMin => "@nvPowerMin",
            0 => "@nvPowerAdaptive",
            _ => Hex(value),
        },
        Nvapi.SettingVSyncMode => value switch
        {
            null or Nvapi.VSyncPassive => "@nvVSyncApp",
            Nvapi.VSyncForceOn => "@on",
            Nvapi.VSyncForceOff => "@off",
            _ => Hex(value),
        },
        // "Low Latency Mode: On" in the NVIDIA App and Control Panel is one pre-rendered frame.
        Nvapi.SettingPreRenderLimit => value is > 0 and var frames ? frames.ToString(CultureInfo.InvariantCulture) : "@nvPreRenderApp",
        Nvapi.SettingDlssPreset => DlssPreset(value ?? 0),
        _ => value is null ? "@nvDefault" : Hex(value),
    };

    /// <summary>"K" for 11, as NVIDIA names the presets.</summary>
    public static string DlssPreset(uint value) => value switch
    {
        0 => "@off",
        Nvapi.DlssPresetLatest => "@dlssLatest",
        <= 26 => ((char)('A' + value - 1)).ToString(),
        _ => Hex(value),
    };

    private static string Hex(uint? value) => $"0x{value:X}";
}
