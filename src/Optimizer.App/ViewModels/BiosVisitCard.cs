using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;

namespace Optimizer.App.ViewModels;

/// <summary>One setting on the card for the next visit to the BIOS.</summary>
/// <param name="Path">The menu path of this board, in the BIOS' own words; null where it is not known.</param>
/// <param name="Value">What to choose or look for; null when the path names the value.</param>
/// <param name="Unchecked">Said when the path comes from another board of the maker; null otherwise.</param>
public sealed record BiosVisitRow(string Title, string? Path, string? Value, string? Unchecked)
{
    public override string ToString() => string.Join(". ", new[] { Title, Path, Value, Unchecked }.OfType<string>());
}

/// <summary>Everything the open results need in the BIOS (<see cref="BiosVisit"/>) as the card on the Overview.</summary>
public sealed class BiosVisitCard
{
    public BiosVisitCard(BiosVisit visit, IReadOnlyDictionary<string, string> values, string lang, bool canRestart)
    {
        var labels = Labels.Current;
        Title = visit.Lines.Count switch
        {
            0 => Loc.Instance["Bios_TitleLater"],
            1 => Loc.Instance["Bios_TitleOne"],
            var n => Loc.Instance.Format("Bios_Title", n),
        };
        Rows = visit.Lines.Select(l => new BiosVisitRow(
            l.NoteKey is { } note ? $"{l.Title(labels, lang)} ({labels.Get(lang, note)})" : l.Title(labels, lang),
            l.Path.Length > 0 ? l.Path : null,
            l.Value(labels, lang) is { Length: > 0 } value ? value : null,
            l.Unchecked ? labels.Get(lang, "bios.unchecked") : null)).ToList();
        Notes = visit.Notes(values, labels, lang);
        Text = visit.Text(values, labels, lang);
        CanRestart = canRestart && Rows.Count > 0;
    }

    public string Title { get; }
    public IReadOnlyList<BiosVisitRow> Rows { get; }
    public bool HasRows => Rows.Count > 0;

    /// <summary>What to know before the visit: the recovery key, the way back, what has to wait.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>The list for Copy.</summary>
    public string Text { get; }

    /// <summary>Only a PC that starts with UEFI can restart into its BIOS.</summary>
    public bool CanRestart { get; }
}
