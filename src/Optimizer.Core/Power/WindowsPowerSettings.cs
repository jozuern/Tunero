using System.Runtime.InteropServices;
using System.Text;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Power;

/// <summary>What Windows knows about the settings of its power plans, besides their values. Read only.</summary>
public interface IPowerSettingReader
{
    /// <summary>Every setting of the plan by group, also those Windows hides, with the texts in the language where Windows has them.</summary>
    IReadOnlyList<PowerGroupInfo> Groups(Guid plan, string language);

    /// <summary>One setting, for a change that names it; null when this Windows does not have it.</summary>
    PowerSettingInfo? Describe(Guid group, Guid setting, string language);

    /// <summary>The plan a plan was made from, as Windows calls it its type: Balanced, High performance or Power saver.</summary>
    Guid? TypeOf(Guid plan);

    /// <summary>What Windows ships for plans of that type.</summary>
    (uint? Mains, uint? Battery) Defaults(Guid planType, Guid group, Guid setting);

    /// <summary>A Group Policy overrides the value: what a plan says then does not count.</summary>
    bool SetByPolicy(Guid setting, bool battery);
}

/// <summary>
/// The documented functions of powrprof.dll (https://learn.microsoft.com/windows/win32/power/power-management-functions). It
/// only reads, so a test may use it on this PC.
/// </summary>
public sealed class WindowsPowerSettings : IPowerSettingReader
{
    /// <summary>The most choices one setting may have here; the longest list Windows 11 26H2 ships has seven.</summary>
    private const int MaxOptions = 256;

    private delegate uint TextRead(byte[]? buffer, ref uint size);

    public IReadOnlyList<PowerGroupInfo> Groups(Guid plan, string language) => InLanguage(language, () =>
        // Windows does not list the settings outside every group; powercfg puts them first too.
        Enumerate(plan, null).Where(g => g != PowerProbe.NoSubgroup).Prepend(PowerProbe.NoSubgroup).Select(group =>
        {
            // The settings outside every group: asked for their name, Windows answers with the plan's.
            var named = group != PowerProbe.NoSubgroup;
            return new PowerGroupInfo(group,
                named ? Text((byte[]? b, ref uint n) => Native.PowerReadFriendlyName(IntPtr.Zero, plan, group, IntPtr.Zero, b, ref n)) : "",
                named ? Text((byte[]? b, ref uint n) => Native.PowerReadDescription(IntPtr.Zero, plan, group, IntPtr.Zero, b, ref n)) : "",
                Enumerate(plan, group).Select(setting => Info(plan, group, setting)).ToList());
        }).ToList());

    public PowerSettingInfo? Describe(Guid group, Guid setting, string language) => InLanguage(language, () =>
        // Any plan knows the names; Balanced exists on every PC. A setting that is not there has no value either.
        Native.PowerReadACValueIndex(IntPtr.Zero, PowerProbe.PersonalityBalanced, group, setting, out _) == 0
            ? Info(PowerProbe.PersonalityBalanced, group, setting) : null);

    private static PowerSettingInfo Info(Guid plan, Guid group, Guid setting)
    {
        var range = Range(group, setting);
        return new PowerSettingInfo(group, setting,
            Text((byte[]? b, ref uint n) => Native.PowerReadFriendlyName(IntPtr.Zero, plan, group, setting, b, ref n)),
            Text((byte[]? b, ref uint n) => Native.PowerReadDescription(IntPtr.Zero, plan, group, setting, b, ref n)),
            (Native.PowerReadSettingAttributes(group, setting) & Native.PowerAttributeHide) != 0,
            range,
            // A range answers this too, with its own name for every number.
            range is null ? Options(group, setting) : []);
    }

    /// <summary>Null for a setting with named choices: only one with a range has a step.</summary>
    private static PowerSettingRange? Range(Guid group, Guid setting) =>
        Native.PowerReadValueIncrement(IntPtr.Zero, group, setting, out var step) == 0
        && Native.PowerReadValueMin(IntPtr.Zero, group, setting, out var min) == 0
        && Native.PowerReadValueMax(IntPtr.Zero, group, setting, out var max) == 0
            ? new PowerSettingRange(min, max, step, Text((byte[]? b, ref uint n) => Native.PowerReadValueUnitsSpecifier(IntPtr.Zero, group, setting, b, ref n)))
            : null;

    private static List<PowerSettingOption> Options(Guid group, Guid setting)
    {
        var options = new List<PowerSettingOption>();
        for (uint i = 0; i < MaxOptions; i++)
        {
            var index = i;
            var name = Text((byte[]? b, ref uint n) => Native.PowerReadPossibleFriendlyName(IntPtr.Zero, group, setting, index, b, ref n), out var found);
            if (!found) break;
            options.Add(new PowerSettingOption(index, name, Text((byte[]? b, ref uint n) => Native.PowerReadPossibleDescription(IntPtr.Zero, group, setting, index, b, ref n))));
        }
        return options;
    }

    public Guid? TypeOf(Guid plan)
    {
        if (PowerProbe.PersonalityBalanced == plan || PowerProbe.PersonalityHighPerformance == plan || PowerProbe.PersonalityPowerSaver == plan) return plan;
        uint size = 16;
        var buffer = new byte[16];
        return Native.PowerReadACValue(IntPtr.Zero, plan, PowerProbe.NoSubgroup, PowerProbe.SchemePersonality, out _, buffer, ref size) == 0 && size == 16
            ? new Guid(buffer) : null;
    }

    /// <summary>
    /// Only for one of the three types: for a GUID it does not know, the function answers with a number that no plan has and
    /// reports no error (seen on 26H2).
    /// </summary>
    public (uint? Mains, uint? Battery) Defaults(Guid planType, Guid group, Guid setting) =>
        planType != PowerProbe.PersonalityBalanced && planType != PowerProbe.PersonalityHighPerformance && planType != PowerProbe.PersonalityPowerSaver ? (null, null)
        : (Native.PowerReadACDefaultIndex(IntPtr.Zero, planType, group, setting, out var mains) == 0 ? mains : null,
            Native.PowerReadDCDefaultIndex(IntPtr.Zero, planType, group, setting, out var battery) == 0 ? battery : null);

    /// <summary>
    /// Only the documented answer for a policy counts: without administrator rights the function also says "access denied" for
    /// a setting that only administrators may change (the password after sleep).
    /// </summary>
    public bool SetByPolicy(Guid setting, bool battery) =>
        Native.PowerSettingAccessCheck(battery ? Native.AccessDcPowerSettingIndex : Native.AccessAcPowerSettingIndex, setting) == Native.ErrorAccessDisabledByPolicy;

    /// <summary>The groups of a plan, or the settings of one group.</summary>
    private static List<Guid> Enumerate(Guid plan, Guid? group)
    {
        var found = new List<Guid>();
        for (uint i = 0; ; i++)
        {
            uint size = 16;
            if (Native.PowerEnumerate(IntPtr.Zero, plan, group ?? Guid.Empty, group is null ? Native.AccessSubgroup : Native.AccessIndividualSetting, i, out var id, ref size) != 0) return found;
            found.Add(id);
        }
    }

    private static string Text(TextRead read) => Text(read, out _);

    private static string Text(TextRead read, out bool found)
    {
        uint size = 0;
        read(null, ref size);
        found = false;
        if (size == 0) return "";
        var buffer = new byte[size];
        found = read(buffer, ref size) == 0;
        return found ? Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim() : "";
    }

    /// <summary>
    /// Windows takes these texts from its own files in the language of the thread, and in its own language where it has no
    /// files for that one (a PC without the language pack).
    /// </summary>
    private static T InLanguage<T>(string language, Func<T> read)
    {
        // Two zeros end the list, the second one comes with the string.
        var set = Native.SetThreadPreferredUILanguages(Native.MuiLanguageName, (language == "de" ? "de-DE" : "en-US") + "\0", out _);
        try
        {
            return read();
        }
        finally
        {
            if (set) Native.SetThreadPreferredUILanguages(Native.MuiLanguageName, null, out _);
        }
    }
}
