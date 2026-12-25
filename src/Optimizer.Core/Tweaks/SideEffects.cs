using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Interop;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// What can stop working after a change that is built in code, by its explanation page and what it writes (the tweaks of the
/// catalog name it in their entry). Here and not where each of them is built, so a change an earlier version stored has it
/// too: 1.8.5 kept the definition without this field.
/// </summary>
public static class SideEffects
{
    private static readonly Dictionary<string, Func<TweakDefinition, List<Symptom>>> ByPage = new(StringComparer.Ordinal)
    {
        [RuntimeFixes.RefreshRateDoc] = _ => [Symptom.Display],
        [RuntimeFixes.GpuPreferenceDoc] = _ => [Symptom.Heat],
        // It takes a limit away or raises it, so no game gets slower.
        [RuntimeFixes.NvidiaGlobalDoc] = _ => [Symptom.Heat],
        [RuntimeFixes.NvidiaFrameCapDoc] = _ => [Symptom.Performance],
        [RuntimeFixes.NvidiaGsyncSetupDoc] = _ => [Symptom.Performance],
        [RuntimeFixes.DlssModelDoc] = _ => [Symptom.Display],
        [RuntimeFixes.PowerModeDoc] = _ => [Symptom.Heat],
        [RuntimeFixes.EthernetAutoDoc] = _ => [Symptom.Network],
        [LeftoverFixes.Doc] = t => t.Actions.Any(TurnsUpdatesOn) ? [Symptom.Updates] : [],
        [LeftoverFixes.BootDoc] = t => t.Actions.Any(a => a is BcdAction { Element: "testsigning" }) ? [Symptom.Apps] : [],
        [DeviceTweaks.MsiDoc] = t => [t.Id.StartsWith("device.msi.nic.", StringComparison.Ordinal) ? Symptom.Network : Symptom.Display],
        [DeviceTweaks.AffinityDoc] = _ => [Symptom.Performance],
        [DeviceTweaks.NvidiaGameDoc] = _ => [Symptom.Heat],
        [NvidiaGameProfile.Doc] = OfGameProfile,
        ["service.change"] = t => TurnsOff(t) ? [Symptom.Apps] : [],
        ["feature.change"] = t => TurnsOff(t) ? [Symptom.Apps] : [],
        ["capability.change"] = t => TurnsOff(t) ? [Symptom.Apps] : [],
        // A rule that is taken away again leaves the program as Windows starts it.
        ["priority.change"] = t => t.Actions.All(a => a is RegistryAction { Delete: true }) ? [] : [Symptom.GameStart, Symptom.Performance],
        [PowerChoices.DocId] = t => t.Actions is [PowerSettingAction p] ? OfPowerChoice(p) : [],
        [BrokenUninstall.DocId] = _ => [Symptom.Apps],
        ["startup.runkey"] = t => TurnsOff(t) ? [Symptom.Apps] : [],
        ["startup.startupfolder"] = t => TurnsOff(t) ? [Symptom.Apps] : [],
        ["startup.logontask"] = t => TurnsOff(t) ? [Symptom.Apps, Symptom.Updates] : [],
        ["startup.service"] = t => TurnsOff(t) ? [Symptom.Apps] : [],
        // The value blocks the extension: deleting it turns the extension on.
        ["startup.shellextension"] = t => t.Actions.All(a => a is RegistryAction { Delete: true }) ? [] : [Symptom.Files, Symptom.Apps],
        ["startup.imagehijack"] = _ => [Symptom.Apps],
        ["startup.delete"] = t => t.Actions switch
        {
            [ScheduledTaskDeleteAction] => [Symptom.Apps, Symptom.Updates],
            [RegistryKeyAction] when t.Id.StartsWith("startup.delete.exploreraddon.", StringComparison.Ordinal) => [Symptom.Files, Symptom.Apps],
            _ => [Symptom.Apps],
        },
        // The task starts Tunero and nothing else, and the template for new accounts touches none that exists.
        [ReapplyTask.TweakId] = _ => [],
        [NewUserDefaults.Id] = _ => [],
    };

    /// <summary>The pages with an entry here: every page of a change that is not in the catalog.</summary>
    public static IReadOnlyCollection<string> Pages => ByPage.Keys;

    public static List<Symptom> Of(TweakDefinition t) => ByPage.TryGetValue(t.DocId, out var of) ? of(t) : [];

    private static List<Symptom> OfGameProfile(TweakDefinition t)
    {
        var values = t.Actions.OfType<NvidiaDrsAction>().ToList();
        var list = new List<Symptom>();
        // V-Sync ends the frame rate at the refresh rate, a limit below it.
        if (values.Any(a => a is { SettingId: Nvapi.SettingVSyncMode, Value: Nvapi.VSyncForceOn } or { SettingId: Nvapi.SettingFrameRateLimiter, Value: > Nvapi.FrameRateLimitOff })) list.Add(Symptom.Performance);
        if (values.Any(a => a is { SettingId: Nvapi.SettingVSyncMode, Value: Nvapi.VSyncForceOff })) list.Add(Symptom.Display);
        if (values.Any(a => a is { SettingId: Nvapi.SettingFrameRateLimiter, Value: Nvapi.FrameRateLimitOff } or { SettingId: Nvapi.SettingPreferredPState, Value: Nvapi.PStatePreferMax })) list.Add(Symptom.Heat);
        return list;
    }

    private static List<Symptom> OfPowerChoice(PowerSettingAction p) => p.Setting switch
    {
        "VIDEOIDLE" => [Symptom.Display],
        // A lid that does nothing: the laptop runs on in the bag.
        "LIDACTION" when (p.Ac ?? p.Dc) == 0 => [Symptom.Sleep, Symptom.Heat],
        _ => [Symptom.Sleep],
    };

    private static bool TurnsOff(TweakDefinition t) => t.Actions.Any(a => a is ServiceAction { StartType: not (ServiceStart.Automatic or ServiceStart.AutomaticDelayed) }
        or StartupApprovedAction { Enabled: false } or ScheduledTaskAction { Enabled: false } or OptionalFeatureAction { Enabled: false } or OptionalCapabilityAction { Installed: false });

    private static bool TurnsUpdatesOn(TweakAction a) =>
        a is ServiceAction { Name: "UsoSvc" or "BITS" } || a is RegistryAction r && r.Path.Contains(@"\WindowsUpdate", StringComparison.OrdinalIgnoreCase);
}
