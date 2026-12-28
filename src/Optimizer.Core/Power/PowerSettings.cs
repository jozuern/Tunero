using System.Globalization;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Power;

/// <summary>One of the named choices of a setting. A plan stores its <paramref name="Index"/>, not the value behind it.</summary>
public sealed record PowerSettingOption(uint Index, string Name, string Description);

/// <summary>The numbers a setting takes, with the unit as Windows names it.</summary>
public sealed record PowerSettingRange(uint Min, uint Max, uint Step, string Unit)
{
    public bool Holds(uint value) => value >= Min && value <= Max && (Step <= 1 || (value - Min) % Step == 0);
}

/// <summary>What Windows states about a setting: the same in every plan.</summary>
/// <param name="Hidden">Windows leaves it out of its own power options (POWER_ATTRIBUTE_HIDE), as "powercfg /q" does.</param>
/// <param name="Range">Null for a setting with named choices.</param>
/// <param name="Options">Empty for a setting with a range, and for one of which Windows does not say what it takes.</param>
public sealed record PowerSettingInfo(Guid Group, Guid Id, string Name, string Description, bool Hidden, PowerSettingRange? Range, IReadOnlyList<PowerSettingOption> Options)
{
    public bool Accepts(uint value) => Range is { } range ? range.Holds(value) : Options.Any(o => o.Index == value);

    /// <summary>A value as Windows names it ("Aggressive"), or the number with its unit ("15 Milliseconds").</summary>
    public string Text(uint value) =>
        Options.FirstOrDefault(o => o.Index == value) is { Name.Length: > 0 } option ? option.Name
        : value.ToString(CultureInfo.InvariantCulture) + (Range is { Unit.Length: > 0 } range ? $" {range.Unit}" : "");
}

/// <summary>A group of settings. The settings outside every group have one without a name.</summary>
public sealed record PowerGroupInfo(Guid Id, string Name, string Description, IReadOnlyList<PowerSettingInfo> Settings);

/// <summary>A setting's value on mains or on battery.</summary>
/// <param name="Default">What Windows ships for plans of this type; null when it does not say.</param>
/// <param name="ByPolicy">A Group Policy overrides it, so the plan's value does not count and a new one would change nothing.</param>
public sealed record PowerValue(uint? Now, uint? Default, bool ByPolicy)
{
    public bool DiffersFromDefault => Now is { } now && Default is { } original && now != original;
}

/// <summary>A tweak of the catalog that writes the same setting, and what it writes (null: not this side).</summary>
public sealed record PowerWriter(string TweakId, uint? Mains, uint? Battery);

/// <summary>A value with a consequence people do not expect, as its source states it.</summary>
/// <param name="TextKey">Its sentence in labels.json.</param>
public sealed record PowerCaution(Guid Setting, uint Value, string TextKey, string Source);

/// <summary>Why a value is not written.</summary>
public enum PowerRefusal
{
    /// <summary>The value cannot be read, so an undo would have nothing to go back to.</summary>
    NotRead,
    ByPolicy,
    /// <summary>Windows does not say which values the setting takes.</summary>
    ValuesUnknown,
    /// <summary>Windows does not list this value for the setting.</summary>
    NotAccepted,
}

/// <summary>A setting of the active plan with its values.</summary>
public sealed record PowerSetting(PowerSettingInfo Info, PowerValue Mains, PowerValue Battery, IReadOnlyList<PowerWriter> Writers, IReadOnlyList<PowerCaution> Cautions)
{
    public PowerValue Side(bool battery) => battery ? Battery : Mains;

    /// <summary>Whether the side takes a new value at all; null when it does.</summary>
    public PowerRefusal? Locked(bool battery) =>
        Side(battery) is not { Now: not null } side ? PowerRefusal.NotRead
        : side.ByPolicy ? PowerRefusal.ByPolicy
        : Info.Range is null && Info.Options.Count == 0 ? PowerRefusal.ValuesUnknown
        : null;

    /// <summary>The same for one value.</summary>
    public PowerRefusal? Refuses(bool battery, uint value) => Locked(battery) ?? (Info.Accepts(value) ? null : PowerRefusal.NotAccepted);
}

public sealed record PowerGroup(Guid Id, string Name, string Description, IReadOnlyList<PowerSetting> Settings);

/// <summary>The active power plan with every setting it has.</summary>
/// <param name="Name">As Windows names it.</param>
/// <param name="Type">The one of Windows' three plans it was made from, whose defaults are shown; null when Windows does not say.</param>
/// <param name="MadeBy">The tweak that creates a plan of this name; null for every other plan.</param>
public sealed record PowerPlan(Guid Id, string Name, Guid? Type, string? MadeBy, IReadOnlyList<PowerGroup> Groups)
{
    public IEnumerable<PowerSetting> Settings => Groups.SelectMany(g => g.Settings);

    public PowerSetting? Find(Guid group, Guid setting) => Settings.FirstOrDefault(s => s.Info.Group == group && s.Info.Id == setting);
}

/// <summary>
/// Every setting of the active power plan, also those Windows hides, and a change of one of them. Mains and battery are
/// changes of their own, as in <see cref="PowerChoices"/>, so one can be undone without the other. Another plan than the
/// active one is never read or written, and a change never touches whether Windows hides the setting.
/// </summary>
public static class PowerSettings
{
    public const string DocId = "power.setting", Category = "PowerPlan";

    private const string IdPrefix = "power.setting.";
    private const string Pages = "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/";

    /// <summary>Only what the linked page says about the value: no guess about heat or damage. Values are the numbers a plan stores.</summary>
    public static readonly IReadOnlyList<PowerCaution> Cautions =
    [
        new(new("0e796bdb-100d-47d6-a2d5-f7d2daa51f51"), 0, "powerCaution.noPassword", Pages + "no-subgroup-settings-prompt-for-password-on-resume"),
        new(new("abfc2519-3608-4c2a-94ea-171b0ed546ab"), 0, "powerCaution.noSleep", Pages + "sleep-settings-allow-sleep-states"),
        new(new("a4b195f5-8225-47d8-8012-9d41369786e2"), 0, "powerCaution.requestsIgnored", Pages + "sleep-settings-allow-system-required-requests"),
        new(PowerAliases.Resolve("RTCWAKE"), 0, "powerCaution.noWakeTimers", Pages + "sleep-settings-automatically-wake-for-tasks"),
        new(PowerAliases.Resolve("LIDACTION"), 0, "powerCaution.lidNothing", Pages + "power-button-and-lid-settings-lid-switch-close-action"),
        new(new("637ea02f-bbcb-4015-8e2c-a1c7b9c0b546"), 0, "powerCaution.criticalNothing", Pages + "battery-settings-critical-battery-action"),
        new(new("5d76a2ca-e8c0-402f-a133-2158492d58ad"), 1, "powerCaution.neverIdle", "https://learn.microsoft.com/en-us/previous-versions/mt422913(v=vs.85)"),
    ];

    /// <summary>The active plan; null when it cannot be read. It reads about a thousand texts: off the UI thread.</summary>
    /// <param name="language">The language of the app ("en" or "de"): Windows' own texts come in it when Windows has them.</param>
    public static PowerPlan? Read(IPowerManager power, IPowerSettingReader reader, TweakCatalog catalog, string language)
    {
        var id = power.ActiveScheme();
        if (id == Guid.Empty) return null;
        var type = reader.TypeOf(id);
        var writers = Writers(catalog);
        var groups = reader.Groups(id, language)
            .Select(g => new PowerGroup(g.Id, NameOf(g, language), g.Description,
                g.Settings.Select(s =>
                {
                    var info = s.Name.Length > 0 ? s : s with { Name = s.Id.ToString() };
                    var (mains, battery) = type is { } t ? reader.Defaults(t, g.Id, s.Id) : (null, null);
                    return new PowerSetting(info, new PowerValue(power.ReadAc(id, g.Id, s.Id), mains, reader.SetByPolicy(s.Id, battery: false)),
                        new PowerValue(power.ReadDc(id, g.Id, s.Id), battery, reader.SetByPolicy(s.Id, battery: true)),
                        writers.GetValueOrDefault((g.Id, s.Id)) ?? [], Cautions.Where(c => c.Setting == s.Id).ToList());
                }).ToList()))
            // powercfg starts with the settings outside every group: hidden and rarely of use, they come last here.
            .Where(g => g.Settings.Count > 0).OrderBy(g => g.Id == PowerProbe.NoSubgroup).ToList();
        var name = power.Schemes().FirstOrDefault(s => s.Id == id).Name ?? "";
        return new PowerPlan(id, name, type, MadeBy(catalog, name), groups);
    }

    /// <summary>Two groups have no name in Windows: the settings outside every group, and the one for video (seen on 26H2). They get one of ours.</summary>
    private static string NameOf(PowerGroupInfo g, string language) =>
        g.Name.Length > 0 ? g.Name
        : g.Id == PowerProbe.NoSubgroup ? Labels.Current.Get(language, "powerPlan.noGroup")
        : g.Id == Media ? Labels.Current.Get(language, "powerPlan.media")
        : g.Id.ToString();

    private static readonly Guid Media = new("9596fb26-9850-41fd-ac3e-f7c3c00afd4b");

    /// <summary>
    /// The same plan with its values read again, without the texts: after a change. Null when another plan is active now,
    /// so the caller reads that one.
    /// </summary>
    public static PowerPlan? WithValues(PowerPlan plan, IPowerManager power, IPowerSettingReader reader) =>
        power.ActiveScheme() != plan.Id ? null : plan with
        {
            Groups = plan.Groups.Select(g => g with
            {
                Settings = g.Settings.Select(s => s with
                {
                    Mains = s.Mains with { Now = power.ReadAc(plan.Id, g.Id, s.Info.Id), ByPolicy = reader.SetByPolicy(s.Info.Id, battery: false) },
                    Battery = s.Battery with { Now = power.ReadDc(plan.Id, g.Id, s.Info.Id), ByPolicy = reader.SetByPolicy(s.Info.Id, battery: true) },
                }).ToList(),
            }).ToList(),
        };

    /// <summary>The tweaks of the catalog by the power setting they write.</summary>
    private static Dictionary<(Guid Group, Guid Setting), List<PowerWriter>> Writers(TweakCatalog catalog) =>
        catalog.Tweaks.Where(t => !t.Hidden)
            .SelectMany(t => t.Actions.OfType<PowerSettingAction>().Select(a => (Key: (a.GroupId, a.SettingId), Writer: new PowerWriter(t.Id, a.Ac, a.Dc))))
            .GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Select(x => x.Writer).ToList());

    private static string? MadeBy(TweakCatalog catalog, string name) =>
        name.Length == 0 ? null : catalog.Tweaks.FirstOrDefault(t => t.Actions.OfType<PowerSchemeAction>()
            .Any(a => a.DuplicateFrom is not null && (a.Name == name || a.FormerNames.Contains(name))))?.Id;

    /// <summary>
    /// The change that writes <paramref name="value"/> on one side of the active plan. The times and buttons of Power and
    /// sleep get that page's own change: two changes of one value would block each other. Null when the value is refused
    /// (<see cref="PowerSetting.Refuses"/> says why).
    /// </summary>
    public static TweakDefinition? Tweak(PowerSetting setting, bool battery, uint value)
    {
        if (setting.Refuses(battery, value) is not null) return null;
        var info = setting.Info;
        if (ChoiceOf(info) is { } kind) return PowerChoices.Tweak(kind, battery, value);
        return new TweakDefinition
        {
            Id = IdFor(info, battery),
            Docs = DocId,
            Subject = Labels.Compose(battery ? "powerSetting.battery" : "powerSetting.mains", info.Name),
            Category = Category,
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Risk = Risk.Moderate,
            Hidden = true,
            Actions = [new PowerSettingAction { Subgroup = info.Group.ToString(), Setting = info.Id.ToString(), Ac = battery ? null : value, Dc = battery ? value : null }],
            Sources = ["https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powerwriteacvalueindex"],
        };
    }

    /// <summary>The id of the change of one side, also to find its backup.</summary>
    public static string IdFor(PowerSettingInfo info, bool battery) =>
        ChoiceOf(info) is { } kind ? PowerChoices.IdFor(kind, battery) : $"{IdPrefix}{TweakIds.Slug($"{info.Id:N}/{info.Group:N}")}.{(battery ? "dc" : "ac")}";

    /// <summary>A change this page or Power and sleep made.</summary>
    public static bool IsOwn(string tweakId) =>
        tweakId.StartsWith(IdPrefix, StringComparison.Ordinal) || tweakId.StartsWith(PowerChoices.IdPrefix, StringComparison.Ordinal);

    /// <summary>What to say before this change is made: the cautions of the values it writes, on the page and in every other place that confirms it.</summary>
    public static IReadOnlyList<PowerCaution> CautionsOf(TweakDefinition t) =>
        t.Actions.OfType<PowerSettingAction>().SelectMany(a => Cautions.Where(c => c.Setting == a.SettingId && (a.Ac == c.Value || a.Dc == c.Value))).ToList();

    /// <summary>
    /// The change of this app that wrote a side of a setting and is not undone: the id of a tweak, of a change this page made
    /// (<see cref="IsOwn"/>) or of a fix. Only what was written to this plan counts, since another plan has values of its own.
    /// </summary>
    public static IReadOnlyDictionary<(Guid Group, Guid Setting, bool Battery), string> ChangedBy(PowerPlan plan, IEnumerable<TweakBackup> backups)
    {
        var by = new Dictionary<(Guid, Guid, bool), string>();
        foreach (var backup in backups)
            foreach (var entry in backup.Entries.Where(e => e.TargetKey.StartsWith("pwr:", StringComparison.Ordinal)))
            {
                // A backup from before the plan was recorded stands for every plan, as in the conflict check.
                if (TweakEngine.StoredAction(entry) is not PowerSettingAction action || (action.Scheme is { } scheme && scheme != plan.Id)) continue;
                if (action.Ac is not null) by.TryAdd((action.GroupId, action.SettingId, false), backup.TweakId);
                if (action.Dc is not null) by.TryAdd((action.GroupId, action.SettingId, true), backup.TweakId);
            }
        return by;
    }

    /// <summary>What a change of one setting (<see cref="Tweak"/>) writes, and what this plan has there now; null for any other change.</summary>
    /// <param name="text">The words for a value, as the page about the plan has them.</param>
    public static (string New, string? Now)? TextsOf(PowerPlan plan, TweakDefinition t, Func<PowerSettingInfo, uint, string> text)
    {
        if (!IsOwn(t.Id) || t.Actions is not [PowerSettingAction action] || (action.Ac ?? action.Dc) is not { } value) return null;
        if (plan.Find(action.GroupId, action.SettingId) is not { } setting) return null;
        return (text(setting.Info, value), setting.Side(battery: action.Ac is null).Now is { } now ? text(setting.Info, now) : null);
    }

    private static PowerChoiceKind? ChoiceOf(PowerSettingInfo info)
    {
        foreach (var kind in Enum.GetValues<PowerChoiceKind>())
        {
            var (group, setting) = PowerChoices.Setting(kind);
            if (PowerAliases.Resolve(setting) == info.Id && PowerAliases.Resolve(group) == info.Group) return kind;
        }
        return null;
    }
}
