using System.Globalization;
using System.Text.Json.Serialization;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// The number of a tweak that the user may choose (days, milliseconds, an hour), inside a range that a source documents.
/// The range goes only as far as the tweak keeps doing what its title says, so Windows' own value lies outside it: a PC
/// whose number is in the range has the tweak on, whoever set it. The number Tunero recommends is not repeated here: it is
/// what the actions write (<see cref="TweakDefinition.RecommendedValue"/>).
/// </summary>
public sealed class TweakValue
{
    public required long Min { get; init; }
    public required long Max { get; init; }

    /// <summary>How far one press of a button in the window moves the number. Every whole number in the range is accepted.</summary>
    public long Step { get; init; } = 1;

    /// <summary>The labels "value.{unit}" and its ".range" and ".name" (see <see cref="Text"/>, <see cref="RangeText"/>, <see cref="Name"/>).</summary>
    public required string Unit { get; init; }

    /// <summary>The number Windows uses without the tweak; null where Windows has none or no source states it.</summary>
    public long? Windows { get; init; }

    /// <summary>The page that states the range; one of the tweak's sources.</summary>
    public required string Source { get; init; }

    /// <summary>What holds the number. The first one is read to know it; the others follow from it.</summary>
    public required List<ValueTarget> Targets { get; init; }

    public bool Accepts(long value) => value >= Min && value <= Max;

    /// <summary>The number of every target for <paramref name="value"/>, in the order of <see cref="Targets"/>: what the unit's label takes.</summary>
    public IReadOnlyList<long> Numbers(long value) => [.. Targets.Select(t => t.For(value))];

    /// <summary>The number in words, as the label of the unit in <paramref name="lang"/> says it ("14 days").</summary>
    public string Text(string lang, long value)
    {
        var labels = Docs.Labels.Current;
        var key = value == 1 && labels.Has(lang, $"value.{Unit}.one") ? $"value.{Unit}.one" : $"value.{Unit}";
        return string.Format(CultureInfo.InvariantCulture, labels.Get(lang, key), [.. Numbers(value).Cast<object>()]);
    }

    /// <summary>The range in words ("1 to 30 days"), and the name of the field that takes the number ("Days").</summary>
    public string RangeText(string lang) => string.Format(CultureInfo.InvariantCulture, Docs.Labels.Current.Get(lang, $"value.{Unit}.range"), Min, Max);

    public string Name(string lang) => Docs.Labels.Current.Get(lang, $"value.{Unit}.name");

    /// <summary>The target the action writes; null for an action that has nothing to do with the number.</summary>
    internal ValueTarget? TargetOf(TweakAction action) => Targets.Find(t => t.Is(action));
}

/// <summary>One place that holds the number of a tweak, or a number that follows from it (the end of a span of hours).</summary>
public sealed class ValueTarget
{
    /// <summary>The name of the registry value, or the system parameter ("menuShowDelay").</summary>
    public required string Name { get; init; }

    public long Add { get; init; }

    /// <summary>The number starts again at 0 from here on (24 for hours of the day); 0 = never.</summary>
    public long Wrap { get; init; }

    internal long For(long value) => Wrap > 0 ? (value + Add) % Wrap : value + Add;

    internal bool Is(TweakAction action) => action switch
    {
        RegistryAction { Delete: false } r => r.Name.Equals(Name, StringComparison.OrdinalIgnoreCase),
        SystemParameterAction p => p.Parameter.ToString().Equals(Name, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>The number the action writes; null for anything but a number.</summary>
    internal static long? NumberOf(TweakAction action) => action switch
    {
        RegistryAction { Delete: false } r => Parse(RegistryAction.Serialize(r.Kind, r.Value)),
        SystemParameterAction p => p.Value,
        _ => null,
    };

    internal static long? Parse(string? data) => long.TryParse(data, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
}
