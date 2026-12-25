using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public enum Page { Overview, Games, Performance, Tweaks, Startup, Debloat, Cleanup, Storage, Apps, Health, Tools, Services, InstallMedia, Changes, Hardware, Settings }

/// <summary>A notice at the top of the page (Fluent InfoBar).</summary>
public sealed record Banner(string Text, bool IsWarning)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;

    public InfoBarSeverity Severity => IsWarning ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;

    /// <summary>Optional button in the info bar (e.g. "Apply again").</summary>
    public string? ActionText { get; init; }

    public System.Windows.Input.ICommand? Action { get; init; }

    public SymbolRegular ActionIcon { get; init; } = SymbolRegular.ArrowSync20;

    /// <summary>What the button's command gets (a change's id).</summary>
    public string? ActionParameter { get; init; }

    /// <summary>A second button beside the first ("Leave as they are"); null for none.</summary>
    public string? SecondText { get; init; }

    public System.Windows.Input.ICommand? Second { get; init; }

    public string? SecondParameter { get; init; }
}

public sealed record SummaryItem(string Label, string Value)
{
    /// <summary>Optional second line under the value (secondary text), for example the model under a disk size.</summary>
    public string? Detail { get; init; }

    /// <summary>Optional usage bar under the value, 0 to 1 (used share of a volume).</summary>
    public double? Fill { get; init; }

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Label}: {Value}";
}

public sealed record HwSection(string Title, IReadOnlyList<SummaryItem> Items)
{
    public SymbolRegular Icon { get; init; } = SymbolRegular.Info24;

    /// <summary>IDs and raw values, shown only with "Technical details" on (and always in the copied text and the report).</summary>
    public IReadOnlyList<SummaryItem> Technical { get; init; } = [];

    /// <summary>A link under the card to the page that acts on it (Drives: Storage), with its text; null for none.</summary>
    public Page? OpensPage { get; init; }
    public string? LinkText { get; init; }

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;
}

/// <summary>A summary tile at the top of the System info page.</summary>
public sealed record HwTile(string Caption, string Value, string Detail, SymbolRegular Icon)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Caption}: {Value}, {Detail}";
}

/// <summary>A line of text between the groups of the Tweaks page: what the groups below it have in common.</summary>
public sealed record TweakHeadingRow(string Title, string Note)
{
    public override string ToString() => $"{Title}. {Note}";
}

/// <summary>
/// Heading row of a group on the Tweaks page: recommended, on but working against the profile, or a category. A click
/// opens or closes it; the rows of an open group follow it in the same list, so the list still builds only the cards
/// in view.
/// </summary>
public sealed partial class TweakGroupRow(string key, string title, SymbolRegular icon, string summary, IReadOnlyList<TweakItemViewModel> items) : ObservableObject
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public SymbolRegular Icon { get; } = icon;
    public string Summary { get; } = summary;
    public IReadOnlyList<TweakItemViewModel> Items { get; } = items;

    /// <summary>
    /// What "Apply" in the heading applies: the group's tweaks that are not applied yet and safe to apply together (safe, fully
    /// reversible, not boot-critical, no anti-cheat concern, not a preview), with nothing blocking them.
    /// </summary>
    public IReadOnlyList<TweakItemViewModel> Applicable { get; } = ApplicableOf(items);

    /// <summary>
    /// Off, Safe risk and batch-safe, and nothing blocks it (missing admin rights block every row alike: the button is
    /// then off with the rest of the page). Alternatives that exclude each other (the power plans) are left out: which
    /// one to use is a choice, not something to turn on all at once. So is what the user left turned back.
    /// </summary>
    private static List<TweakItemViewModel> ApplicableOf(IReadOnlyList<TweakItemViewModel> items)
    {
        var candidates = items.Where(i => !i.IsOn && !i.Status_.LeftAsIs && i.CanToggle && i.Tweak.IsBatchSafe && i.Tweak.EffectiveRisk == Risk.Safe
                                          && i.Status_.Blocks.All(b => b.ReasonKey == "block.notElevated")).ToList();
        // Declared or by a shared target: of two tweaks on one setting the engine would block the second.
        return candidates.Where(i => !candidates.Any(o => o != i && TargetOverlap.Conflict(i.Tweak, o.Tweak))).ToList();
    }

    /// <summary>False for the group of what the profile advises against: its heading offers no Apply.</summary>
    public bool OffersApplyAll { get; init; } = true;

    public bool CanApplyAll => OffersApplyAll && Applicable.Count > 0;

    public string ApplyAllText => Loc.Instance.Format("Tweaks_GroupApply", Applicable.Count);

    /// <summary>False where a strong tweak is no invitation: what the profile advises against, ignored ones, and what this app cannot change.</summary>
    public bool ShowsBest { get; init; } = true;

    /// <summary>
    /// The highest rating among the tweaks of the group that are not set yet and can be, so a closed group says whether it is
    /// worth opening. Disputed ratings and changes the user left turned back do not count; null without any.
    /// </summary>
    public int? Best { get => ShowsBest ? field : null; } = items
        .Where(i => !i.IsOn && !i.Status_.LeftAsIs && !i.IsLocked && !i.IsDisputed && i.Rating > 0 && i.Status_.Blocks.All(b => b.ReasonKey == "block.notElevated" || b.CanOverride))
        .Max(i => i.Rating);

    public string BestText => Best is { } best ? Loc.Instance.Format("Tweaks_GroupBest", best) : "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chevron))]
    private bool _isExpanded;

    public SymbolRegular Chevron => IsExpanded ? SymbolRegular.ChevronUp20 : SymbolRegular.ChevronDown20;

    /// <summary>Select mode: the heading has a check box for its rows and says how many are picked, also while it is closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryShown), nameof(AutomationName))]
    private bool _showPick;

    /// <summary>
    /// The rows the heading's check box picks. In the group of what the profile advises against only the changes to undo, for
    /// the reason it offers no Turn on.
    /// </summary>
    public IReadOnlyList<TweakItemViewModel> Pickable => field ??= Items.Where(i => i.Pick == PickKind.Undo || i.CanPick && OffersApplyAll).ToList();

    private int PickedCount => Items.Count(i => i.IsPicked);

    public bool CanPick => Pickable.Count > 0;

    /// <summary>All picked, none, or some (null: the box shows a dash).</summary>
    public bool? PickState => PickedCount == 0 ? false : Items.All(i => i.IsPicked || !i.CanPick) ? true : null;

    public string SummaryShown => ShowPick && PickedCount > 0 ? Loc.Instance.Format("Tweaks_GroupPicked", Summary, PickedCount) : Summary;

    /// <summary>What a screen reader says for the check box.</summary>
    public string PickLabel => Loc.Instance.Format("Tweaks_GroupPickName", Title);

    /// <summary>A row was picked or cleared, here or through another group's alternative.</summary>
    public void PicksChanged()
    {
        OnPropertyChanged(nameof(PickState));
        OnPropertyChanged(nameof(SummaryShown));
        OnPropertyChanged(nameof(AutomationName));
    }

    /// <summary>What screen readers announce for the heading.</summary>
    public string AutomationName => $"{Title}, {SummaryShown}";

    public override string ToString() => AutomationName;
}

public sealed record ChangeRecordItem(string TweakId, string Title, string When, string Details, string StateText, string Status, bool CanUndo)
{
    // What screen readers announce for this item in a list or combo box: a change no longer in place with that and why.
    public override string ToString() => IsGone ? string.Join(", ", new[] { Title, StateText, ResetText }.OfType<string>()) : Title;

    /// <summary>Set when the change is no longer in place and the user has not decided about it: why (Windows update or other) for the row.</summary>
    public string? ResetText { get; init; }

    /// <summary>No longer in place and open: the row offers to leave it as it is.</summary>
    public bool IsReset => ResetText is not null;

    /// <summary>No longer in place, and the user leaves it that way.</summary>
    public bool IsLeft { get; init; }

    /// <summary>No longer in place, decided or not: the row offers to apply it again.</summary>
    public bool IsGone => IsReset || IsLeft;

    /// <summary>The definition, for the search box and the details; null for a change this version does not know.</summary>
    public Optimizer.Core.Tweaks.TweakDefinition? Tweak { get; init; }

    /// <summary>When it was applied last, and in which run (null in backups of 1.x).</summary>
    public DateTime Time { get; init; }
    public string? RunId { get; init; }

    public IReadOnlyList<Optimizer.Core.Tweaks.Symptom> CanAffect => Tweak?.CanAffect ?? [];

    /// <summary>
    /// The change does something now: not while it waits for a restart, is off for the test, was set back or is not used by
    /// Windows. True also when its state cannot be read.
    /// </summary>
    public bool InEffect { get; init; } = true;

    /// <summary>
    /// "You may notice it here: Picture or display": the side effects its page names, whatever its rating (this is where to look
    /// when something stopped working, no promise). Null for a change nobody notices.
    /// </summary>
    public string? NoticeText => InEffect ? NoticeOf(CanAffect) : null;

    /// <summary>The same line before the change is made, in its confirmation.</summary>
    internal static string? NoticeOf(IReadOnlyList<Optimizer.Core.Tweaks.Symptom> canAffect) => canAffect.Count == 0 ? null
        : Loc.Instance.Format("Changes_Notice", string.Join("; ", canAffect.Select(s => Labels.Current.Get(Loc.Instance.Language, $"symptom.{s}"))));

    public bool HasDetails => Tweak is not null;

    /// <summary>What a screen reader says for the row's buttons ("Undo Show file extensions").</summary>
    public string UndoLabel => Loc.Instance.Format("Changes_UndoName", Title);

    public string ReapplyLabel => Loc.Instance.Format("Changes_ApplyAgainName", Title);

    public string LeaveLabel => Loc.Instance.Format("Drift_LeaveName", Title);

    public string ValuesLabel => Loc.Instance.Format("Changes_ValuesName", Title);

    public string DetailsLabel => Loc.Instance.Format("Common_DetailsName", Title);

    /// <summary>The row's line, the state first: "On, 16.12.2026 20:14, values: 9" ("Values: 9 On" read as nine values that are on).</summary>
    public string MetaText => string.Join(", ", new[] { StateText, When, Details }.Where(x => x.Length > 0));
}

public sealed record LogLine(string Time, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Time} {Text}";
}

/// <summary>
/// One line of the checklist: what, why, and its impact. Lines can be unticked, so the user applies only what they agree
/// with; a line the list leaves out has a button of its own.
/// </summary>
public sealed partial class RecommendationLine(string title, string reason, int impact, TweakDefinition? tweak = null, Action? selectionChanged = null) : ObservableObject
{
    public string Title { get; } = title;
    public string Reason { get; } = reason;

    /// <summary>The line's rating mark (the impact for the profile) and its words for screen readers and the tooltip.</summary>
    public int Rating { get; } = impact;
    public string ImpactText { get; } = Loc.Instance.Format("Impact_Short", impact);
    public bool IsDisputed { get; } = tweak?.Impact.Basis == "disputed";
    public TweakDefinition? Tweak { get; } = tweak;

    [ObservableProperty] private bool _isSelected = true;

    partial void OnIsSelectedChanged(bool value) => selectionChanged?.Invoke();

    /// <summary>The catalog tweak the line's ignore button ignores; null = no button.</summary>
    public string? IgnoreTweakId { get; init; }

    /// <summary>A line the checklist leaves out: the problem it solves, over why it is left out.</summary>
    public string? Solves { get; init; }

    /// <summary>A line the checklist leaves out, and nothing it needs first is missing: it has a button of its own.</summary>
    public bool CanApply { get; init; }

    /// <summary>What a screen reader adds to the check box: why the line is there and how much it does.</summary>
    public string SpokenText => string.Join(" ", new[] { Solves, Reason, Rating > 0 ? ImpactText : null }.Where(p => !string.IsNullOrEmpty(p)).Select(p => p!.TrimEnd('.') + "."));

    public string DetailsLabel => Loc.Instance.Format("Common_DetailsName", Title);
    public string ApplyLabel => $"{Loc.Instance["Tweak_TurnOn"]}: {Title}";

    /// <summary>The ignore button's name with the line's title: a list of lines read "Ignore this setting" again and again.</summary>
    public string IgnoreLabel => Loc.Instance.Format("Rec_AgainstIgnoreName", Title);

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;
}

/// <summary>A usage profile in the picker.</summary>
public sealed record ProfileOption(string Id, string Name, string Description, SymbolRegular Icon)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;
}

/// <summary>
/// A setting on this PC that works against the active profile: Undo when this app made it, otherwise Details, whose page
/// says how to change it back (the app has no original value to restore).
/// </summary>
public sealed record AgainstLine(string TweakId, string Title, string Reason, bool CanUndo)
{
    public bool SetOutside => !CanUndo;

    /// <summary>What a screen reader says for the row's buttons.</summary>
    public string UndoLabel => Loc.Instance.Format("Changes_UndoName", Title);

    public string DetailsLabel => Loc.Instance.Format("Common_DetailsName", Title);

    /// <summary>The ignore button's name: with the row's title, so a list of rows does not read "Ignore this setting" several times.</summary>
    public string IgnoreLabel => Loc.Instance.Format("Rec_AgainstIgnoreName", Title);

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;
}
