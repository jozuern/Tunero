using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>A set of settings for one wish ("Less advertising"), as a tile of the simple view: what it is, how much of it is on, and whether it is the open one.</summary>
public sealed partial class TweakSetTile(TweakSet set) : ObservableObject
{
    public TweakSet Set { get; } = set;
    public string Id => Set.Id;
    public string Title => Set.TitleIn(Loc.Instance.Language);
    public string Text => Set.TextIn(Loc.Instance.Language);

    public SymbolRegular Symbol { get; } = set.Id switch
    {
        TweakSet.Ads => SymbolRegular.SpeakerOff24,
        TweakSet.Privacy => SymbolRegular.EyeOff24,
        TweakSet.Calm => SymbolRegular.WeatherMoon24,
        _ => SymbolRegular.Games24,
    };

    /// <summary>"3 of 7 applied"; null before the first scan and where none of them can be set on this PC.</summary>
    [ObservableProperty] private string? _fact;

    [ObservableProperty] private bool _isOpen;

    /// <summary>Another language: title and text come from the set.</summary>
    public void NotifyWords() => OnPropertyChanged("");
}

/// <summary>
/// One setting in everyday words, with its switch: a row of the simple view. The details behind it are the tweak's. Two rows
/// that say the same are equal, so a rebuild leaves the row somebody works with where it is.
/// </summary>
public sealed record TweakSetRow(TweakItemViewModel Tweak, string Title, string Notice, string? More)
{
    public static TweakSetRow Of(TweakItemViewModel tweak, string lang)
    {
        var plain = PlainTexts.Of(tweak.Tweak.Id, lang);
        // One line more at most, and only when it changes what somebody does next: not in place any more, or not at once.
        var more = tweak.NeedsAttention ? tweak.StatusText : tweak.Tweak.SignOut && tweak is { ShowSwitch: true, IsOn: false } ? Loc.Instance["Badge_TipSignOut"] : null;
        return new TweakSetRow(tweak, plain?.Title ?? tweak.Title, plain?.Notice ?? tweak.Summary, more);
    }

    /// <summary>A card that opens the details beside a switch with the same words: the two are told apart by ear.</summary>
    public string DetailsName => Loc.Instance.Format("Card_DetailsName", Title);

    /// <summary>What a screen reader adds to the name: the state first, then what somebody will notice.</summary>
    public string SpokenText => string.Join(" ", new[] { Tweak.StatusText + ".", Notice, Tweak.NeedsAttention ? null : More }.Where(t => !string.IsNullOrEmpty(t)));

    public string SwitchHelp => string.Join(" ", new[] { Notice, Tweak.SwitchHelp }.Where(t => !string.IsNullOrEmpty(t)));

    public string UndoLabel => Loc.Instance.Format("Changes_UndoName", Title);

    public string SettingsLabel => Loc.Instance.Format("Tweak_OpenSettingsName", Title);

    public override string ToString() => Title;
}
