using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// One change that is no longer in place, with its tick: ticked it is applied again, not ticked it stays as it is. The text is
/// why it is listed, the note what applying it means (its tags, a confirmation of its own). One this PC no longer gets
/// (<see cref="DriftItem.Blocked"/>) says why and stays without a tick.
/// </summary>
public sealed class ResetRow(DriftItem item, string reason, string? note)
    : MediaPickRow(item.Tweak.Id, ChangeRunner.TitleOf(item.Tweak, Loc.Instance.Language), reason, note, item is { WindowsUpdatedSince: true, Blocked: null })
{
    public override bool CanTick => item.Blocked is null;

    public TweakDefinition Tweak { get; } = item.Tweak;

    /// <summary>The values now and the ones Tunero would set, read when the list opens.</summary>
    public IReadOnlyList<ChangeLine> Values { get; set; } = [];

    /// <summary>What a screen reader says after the title: the reason, then the note.</summary>
    public string HelpText => Note is null ? Text : $"{Text}. {Note}";
}

/// <summary>
/// The changes that are no longer in place, for the user to decide about each: apply it again or leave it as it is. Ticked from
/// the start are only the ones a Windows update most likely reset; any other may be the user's own doing. Shown inside the usual
/// confirmation (<see cref="ConfirmRequest.Choices"/>), which lists the values too.
/// </summary>
public sealed class ResetChecklist : ObservableObject
{
    /// <summary>From this many rows on, one check box ticks or clears all of them.</summary>
    internal const int SelectAllFrom = 4;

    public ResetChecklist(IEnumerable<DriftItem> items, bool expertMode)
    {
        // What an update reset stands first, as it is what most users came for; the rest keeps its order.
        Rows = items.OrderByDescending(d => d.WindowsUpdatedSince).Select(d => new ResetRow(d, Reason(d), d.Blocked is { } b ? ChangeRunner.BlockText(b, Loc.Instance.Language) : NoteOf(d.Tweak, expertMode))).ToList();
        Picks = new MediaAppGroup("reset", Loc.Instance["Drift_ChooseTitle"], Rows);
        foreach (var row in Rows) row.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Primary));
    }

    public IReadOnlyList<ResetRow> Rows { get; }

    /// <summary>The check box for all of them, with "2 of 5 chosen".</summary>
    public MediaAppGroup Picks { get; }

    public bool OffersAll => Rows.Count >= SelectAllFrom;

    public IReadOnlyList<ResetRow> Ticked => Rows.Where(r => r is { IsChecked: true, CanTick: true }).ToList();

    /// <summary>What stays as it is when the user goes on.</summary>
    public IReadOnlyList<ResetRow> NotTicked => Rows.Except(Ticked).ToList();

    /// <summary>The button: how many are applied again, or that all of them stay as they are.</summary>
    public string Primary => Ticked.Count switch
    {
        0 => Loc.Instance["Drift_ChooseNone"],
        1 => Loc.Instance["Drift_ChooseApplyOne"],
        var n => Loc.Instance.Format("Drift_ChooseApply", n),
    };

    /// <summary>Why the change is no longer in place, as far as the Windows version says.</summary>
    internal static string Reason(DriftItem d) =>
        d.WindowsUpdatedSince ? Loc.Instance.Format("Drift_ResetUpdate", d.AppliedOn, d.Current)
        : d.WindowsSetBack ? Loc.Instance.Format("Drift_ResetSetBack", d.Current, d.AppliedOn)
        : Loc.Instance["Drift_ResetOther"];

    /// <summary>The tags its row on the Tweaks page has, and whether it is asked for on its own afterwards; null without either.</summary>
    private static string? NoteOf(TweakDefinition t, bool expertMode)
    {
        var parts = TweakItemViewModel.BadgesFor(t, Labels.Current, Loc.Instance.Language).Select(b => b.Text).ToList();
        var sentences = new List<string>();
        if (parts.Count > 0) sentences.Add(string.Join(", ", parts));
        if (!t.IsBatchSafe) sentences.Add(Loc.Instance["Drift_OwnConfirmation"]);
        if (t.EffectiveRisk == Risk.Expert && !expertMode) sentences.Add(Loc.Instance["Import_ExpertOff"]);
        return sentences.Count == 0 ? null : string.Join(". ", sentences);
    }
}
