using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The field in the details of a tweak that takes a number of one's own (<see cref="TweakValue"/>): how many days updates wait,
/// when the active hours start. Its Apply takes the place of the row's own, which would set the suggested number.
/// </summary>
public sealed partial class OwnNumber : ObservableObject
{
    private readonly TweakItemViewModel _row;
    private readonly IPageHost _owner;
    private readonly TweakValue _value;
    private readonly string _lang;
    private readonly long? _now;
    private readonly string _start;
    private string _text;

    internal OwnNumber(TweakItemViewModel row, TweakValue value, IPageHost owner, string lang)
    {
        (_row, _value, _owner, _lang) = (row, value, owner, lang);
        _now = row.IsOn ? row.Status_.CurrentValue : null;
        _text = _start = Plain(_now ?? row.Status_.NextValue ?? row.Tweak.RecommendedValue ?? value.Min);
        Hint = row.Tweak.RecommendedValue is { } suggested
            ? Loc.Instance.Format("Value_Hint", value.RangeText(lang), value.Text(lang, suggested))
            : Loc.Instance.Format("Value_HintRange", value.RangeText(lang));
    }

    public string Label => _value.Name(_lang);

    /// <summary>The setting and the field, for screen readers.</summary>
    public string Name => $"{_row.Title}: {Label}";

    /// <summary>"Apply", or "Apply again" for what something turned back.</summary>
    public string ApplyText => _row.Action == RowAction.ApplyAgain ? _row.ActionText! : Loc.Instance["Confirm_Apply"];

    public string ApplyName => $"{ApplyText}: {_row.Title}";

    /// <summary>What the field takes and what Tunero would set.</summary>
    public string Hint { get; }

    /// <summary>Bound to the box.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (value == _text) return;
            _text = value;
            OnPropertyChanged("");
            LessCommand.NotifyCanExecuteChanged();
            MoreCommand.NotifyCanExecuteChanged();
            ApplyCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>The PC was read again, which makes a new row: what somebody typed into the box of the old one stays.</summary>
    internal void TakeOver(OwnNumber old)
    {
        if (old._text != old._start) Text = old._text;
    }

    /// <summary>The number in the box; null while it holds none the setting takes.</summary>
    internal long? Chosen => long.TryParse(_text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && _value.Accepts(number) ? number : null;

    /// <summary>What the number stands for: "14 days", or for the hour the active hours start "17:00 to 11:00".</summary>
    public string Meaning => Chosen is { } number ? _value.Text(_lang, number) : "";

    /// <summary>What is wrong with the number; an empty box is only not filled in yet.</summary>
    public string? Error => Chosen is not null || _text.Trim().Length == 0 ? null : Loc.Instance.Format("PowerPlan_NotInRange", Plain(_value.Min), Plain(_value.Max));

    public bool ShowsHint => Error is null;

    /// <summary>What a screen reader adds to the box.</summary>
    public string BoxHelp => Error ?? $"{Meaning}. {Hint}";

    /// <summary>Why it cannot be applied on this PC, or a warning that comes with it; the row's own button would say it.</summary>
    public string? Note => _row.ActionNote;

    /// <summary>Off for the number that is set already, unless the setting is not in effect as a whole.</summary>
    public bool CanApply => _row.Status_.Blocks.All(b => b.CanOverride) && Chosen is { } number && (number != _now || _row.Action is RowAction.Apply or RowAction.ApplyAgain);

    private bool CanLess => Chosen is not { } number || number > _value.Min;
    private bool CanMore => Chosen is not { } number || number < _value.Max;

    [RelayCommand(CanExecute = nameof(CanLess))]
    private void Less() => Move(-_value.Step);

    [RelayCommand(CanExecute = nameof(CanMore))]
    private void More() => Move(_value.Step);

    /// <summary>One step up or down, to the end of the range at most; from a number that is none back to the suggested one.</summary>
    private void Move(long by) => Text = Plain(Chosen is { } number ? Math.Clamp(number + by, _value.Min, _value.Max) : _row.Tweak.RecommendedValue ?? _value.Min);

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => Chosen is { } number
        ? _owner.Runner.InTurnAsync(() => _owner.Runner.ApplyAsync(_row.Tweak, new ApplyOptions { Values = new Dictionary<string, long> { [_row.Tweak.Id] = number } })) : Task.CompletedTask;

    private static string Plain(long value) => value.ToString(CultureInfo.InvariantCulture);

    public override string ToString() => Name;
}
