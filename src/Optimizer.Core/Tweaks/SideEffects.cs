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
        [Power.PowerSettings.DocId] = t => t.Actions is [PowerSettingAction p] ? OfPowerSetting(p) : [],
        [BrokenUninstall.DocId] = _ => [Symptom.Apps],
        ["startup.runkey"] = t => TurnsOff(t) ? OfProgram(t) : [],
        ["startup.startupfolder"] = t => TurnsOff(t) ? OfProgram(t) : [],
        ["startup.logontask"] = t => TurnsOff(t) ? [.. OfProgram(t), Symptom.Updates] : [],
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

    /// <summary>Programs that keep a folder in step with their cloud storage only while they run, as their entry is named.</summary>
    private static readonly string[] CloudStorage = ["OneDrive", "GoogleDrive", "Google Drive", "Dropbox", "iCloud", "MEGAsync", "Nextcloud", "ownCloud", "pCloud", "Proton Drive"];

    /// <summary>A program that no longer starts at sign-in: with one for cloud storage the files are no longer up to date.</summary>
    private static List<Symptom> OfProgram(TweakDefinition t) =>
        t.Subject is { } name && CloudStorage.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase)) ? [Symptom.Files, Symptom.Apps] : [Symptom.Apps];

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

    private static readonly Guid Password = new("0e796bdb-100d-47d6-a2d5-f7d2daa51f51"), NetworkInStandby = new("f15576e8-98b7-4186-b944-eafa664402d9");

    /// <summary>
    /// By the group the setting is in, as Windows sorts them (https://learn.microsoft.com/windows-hardware/customize/power-settings/configure-power-settings).
    /// A group of a driver can be about anything it does: the PC's speed and heat are what such settings trade.
    /// </summary>
    private static List<Symptom> OfPowerSetting(PowerSettingAction p) =>
        p.SettingId == Password ? [Symptom.SignIn]
        : p.SettingId == NetworkInStandby ? [Symptom.Network, Symptom.Sleep]
        : PowerGroups.GetValueOrDefault(p.GroupId) ?? [Symptom.Performance, Symptom.Heat];

    private static readonly Dictionary<Guid, List<Symptom>> PowerGroups = new()
    {
        // Sleep, buttons and lid, battery
        [new("238c9fa8-0aad-41ed-83f4-97be242c8f20")] = [Symptom.Sleep],
        [new("4f971e89-eebd-4455-a8de-9e59040e7347")] = [Symptom.Sleep],
        [new("e73a048d-bf27-4f12-9731-8b2076e8891f")] = [Symptom.Sleep],
        // Video, display, energy saver (it dims the screen and slows the processor)
        [new("9596fb26-9850-41fd-ac3e-f7c3c00afd4b")] = [Symptom.Display],
        [new("7516b95f-f776-4464-8c53-06167f40cc99")] = [Symptom.Display],
        [new("de830923-a562-41af-a086-e3a2c6bad2da")] = [Symptom.Display, Symptom.Performance],
        // Wireless adapter
        [new("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1")] = [Symptom.Network],
    };

    private static bool TurnsOff(TweakDefinition t) => t.Actions.Any(a => a is ServiceAction { StartType: not (ServiceStart.Automatic or ServiceStart.AutomaticDelayed) }
        or StartupApprovedAction { Enabled: false } or ScheduledTaskAction { Enabled: false } or OptionalFeatureAction { Enabled: false } or OptionalCapabilityAction { Installed: false });

    private static bool TurnsUpdatesOn(TweakAction a) =>
        a is ServiceAction { Name: "UsoSvc" or "BITS" } || a is RegistryAction r && r.Path.Contains(@"\WindowsUpdate", StringComparison.OrdinalIgnoreCase);
}
