using System.Globalization;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tools;

/// <summary>The times and buttons of "Power" in Windows Settings that Tools offers.</summary>
public enum PowerChoiceKind { ScreenOff, Sleep, PowerButton, Lid }

/// <summary>One of them on one side (mains or battery) of the active power plan.</summary>
/// <param name="Now">The value in use: seconds with 0 for never, or the number of a button action.</param>
/// <param name="Options">What can be chosen, in the order shown; <paramref name="Now"/> is always one of them.</param>
public sealed record PowerChoice(PowerChoiceKind Kind, bool Battery, uint Now, IReadOnlyList<uint> Options)
{
    public bool IsTime => PowerChoices.IsTime(Kind);
}

/// <summary>
/// When the screen turns off and the PC goes to sleep, and what the power button and the lid do: documented settings of the
/// active power plan, each a change with a backup like every other. Mains and battery are changes of their own, so
/// one can be undone without the other.
/// </summary>
public static class PowerChoices
{
    public const string DocId = "power.choice", Category = "PowerChoices", IdPrefix = "power.choice.";

    /// <summary>The times Windows Settings offers, in minutes; 0 is never.</summary>
    private static readonly uint[] Minutes = [1, 2, 3, 5, 10, 15, 20, 25, 30, 45, 60, 120, 180, 240, 300, 0];

    private const uint Nothing = 0, SleepNow = 1, Hibernate = 2, ShutDown = 3;

    public static bool IsTime(PowerChoiceKind kind) => kind is PowerChoiceKind.ScreenOff or PowerChoiceKind.Sleep;

    /// <summary>
    /// What this PC has: the battery side and the lid only on a laptop, hibernation only where the firmware supports it. A
    /// setting that cannot be read is left out.
    /// </summary>
    public static IReadOnlyList<PowerChoice> Read(IPowerManager power, bool laptop)
    {
        var scheme = power.ActiveScheme();
        var hibernation = power.HibernationSupported() == true;
        var list = new List<PowerChoice>();
        foreach (var kind in Enum.GetValues<PowerChoiceKind>())
        {
            if (kind == PowerChoiceKind.Lid && !laptop) continue;
            var (subgroup, setting) = Setting(kind);
            foreach (var battery in laptop ? new[] { false, true } : [false])
            {
                Guid sub = PowerAliases.Resolve(subgroup), set = PowerAliases.Resolve(setting);
                if ((battery ? power.ReadDc(scheme, sub, set) : power.ReadAc(scheme, sub, set)) is { } now)
                    list.Add(new PowerChoice(kind, battery, now, Options(kind, now, hibernation)));
            }
        }
        return list;
    }

    private static List<uint> Options(PowerChoiceKind kind, uint now, bool hibernation)
    {
        List<uint> options = IsTime(kind) ? [.. Minutes.Select(m => m * 60)] : hibernation ? [Nothing, SleepNow, Hibernate, ShutDown] : [Nothing, SleepNow, ShutDown];
        if (options.Contains(now)) return options;
        // A value set elsewhere that is not on the list stays visible: a time in its place, another action at the end.
        var at = IsTime(kind) ? options.FindIndex(o => o == 0 || o > now) : options.Count;
        options.Insert(at, now);
        return options;
    }

    public static (string Subgroup, string Setting) Setting(PowerChoiceKind kind) => kind switch
    {
        PowerChoiceKind.ScreenOff => ("SUB_VIDEO", "VIDEOIDLE"),
        PowerChoiceKind.Sleep => ("SUB_SLEEP", "STANDBYIDLE"),
        PowerChoiceKind.PowerButton => ("SUB_BUTTONS", "PBUTTONACTION"),
        _ => ("SUB_BUTTONS", "LIDACTION"),
    };

    public static string IdFor(PowerChoiceKind kind, bool battery) => $"{IdPrefix}{kind.ToString().ToLowerInvariant()}.{(battery ? "dc" : "ac")}";

    /// <summary>Engine tweak that sets the value (backup and undo like every other change).</summary>
    public static TweakDefinition Tweak(PowerChoiceKind kind, bool battery, uint value)
    {
        var (subgroup, setting) = Setting(kind);
        return new TweakDefinition
        {
            Id = IdFor(kind, battery),
            Docs = DocId,
            // A label key (SubjectPrefix): the setting has a name in each language.
            Subject = $"{SubjectPrefix}{kind}{(battery ? "Dc" : "Ac")}",
            Category = Category,
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Risk = Risk.Safe,
            Hidden = true,
            Actions = [new PowerSettingAction { Subgroup = subgroup, Setting = setting, Ac = battery ? null : value, Dc = battery ? value : null }],
            Sources =
            [
                IsTime(kind) ? kind == PowerChoiceKind.Sleep ? SleepSource : ScreenSource
                    : kind == PowerChoiceKind.Lid ? LidSource : ButtonSource,
            ],
        };
    }

    /// <summary>Start of a <see cref="TweakDefinition.Subject"/> that is a label key instead of a name.</summary>
    public const string SubjectPrefix = "@powerChoice.";

    private const string Docs = "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/";
    private const string ScreenSource = Docs + "display-settings-display-idle-timeout", SleepSource = Docs + "sleep-settings-sleep-idle-timeout",
        ButtonSource = Docs + "power-button-and-lid-settings-power-button-action", LidSource = Docs + "power-button-and-lid-settings-lid-switch-close-action";

    /// <summary>
    /// The value from before the first change, when undoing <paramref name="backup"/> brings back exactly this one on the active
    /// plan: choosing it again is an undo, not one more change. Null when the backup also holds another plan.
    /// </summary>
    public static uint? Original(TweakBackup? backup, IPowerManager power, bool battery)
    {
        if (backup?.Entries is not [{ Original: { Existed: true, Data: { } data } }]) return null;
        var parts = data.Split(';');
        return parts.Length >= 3 && Guid.TryParse(parts[0], out var scheme) && scheme == power.ActiveScheme()
            && uint.TryParse(parts[battery ? 2 : 1], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
