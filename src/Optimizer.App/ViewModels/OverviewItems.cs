using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Findings;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>A part of the Overview another page or the search leads to: it scrolls into view and takes the keyboard focus.</summary>
public enum OverviewPlace
{
    /// <summary>The question what this PC is for.</summary>
    Profile,

    /// <summary>The sentence at the top.</summary>
    Top,

    /// <summary>"To do".</summary>
    Todo,

    /// <summary>The checks with their filters.</summary>
    Checks,

    /// <summary>The card with what the last changes came to.</summary>
    Result,

    /// <summary>The top of the page, with "What's new".</summary>
    News,
}

/// <summary>One check in the row of bars: one bar each, whatever came of it.</summary>
public sealed record CheckBar(Finding Finding, CheckResult Result)
{
    /// <summary>Read from its page when the pointer is on the bar: nobody looks at sixty titles.</summary>
    public string Title => FindingItemViewModel.TitleOf(Finding, Loc.Instance.Language);
}

/// <summary>
/// One row of "To do" in words: a step of the user's own, a setting that does not fit what the PC is for, or what Tunero can
/// improve, which opens to a list with check boxes. The row opens the details, its button does the next thing.
/// </summary>
public sealed partial class TodoRow : ObservableObject
{
    public required TodoKind Kind { get; init; }

    /// <summary>The same row after the next scan.</summary>
    public required string Key { get; init; }

    public required string Title { get; init; }

    /// <summary>One line: what it is about, how long it takes and what it costs, or why it is left to the user.</summary>
    public string? Text { get; init; }

    /// <summary>Why it is back; null for every other row.</summary>
    public string? Again { get; init; }

    public required SymbolRegular Symbol { get; init; }
    public required string BrushKey { get; init; }

    /// <summary>The result behind an own step or a decision, with its steps and its fix.</summary>
    public FindingItemViewModel? Result { get; init; }

    /// <summary>What works against the goal.</summary>
    public AgainstLine? Setting { get; init; }

    /// <summary>The first row, where the page has no other button that leads on.</summary>
    public bool IsLead { get; set; }

    /// <summary>The key of what the details show for it, which marks the row while they are open.</summary>
    internal string? OpensKey { get; init; }

    /// <summary>What Tunero can improve: the row opens in its place.</summary>
    public bool IsSettings => Kind == TodoKind.Settings;

    /// <summary>The list under the row is open, or the details show it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(ButtonLabel), nameof(IsExpanded))]
    private bool _isOpen;

    public bool IsExpanded => IsSettings && IsOpen;

    public string ButtonText => Loc.Instance[Kind switch
    {
        TodoKind.OwnStep => "Todo_ShowHow",
        TodoKind.Against when Setting is { CanUndo: true } => "Tweak_Undo",
        TodoKind.Settings when IsOpen => "Todo_CloseList",
        TodoKind.Settings => "Todo_LookAtThem",
        _ => "Todo_LookAtIt",
    }];

    /// <summary>What a screen reader says for the button: "Show me how" alone does not tell which row it belongs to.</summary>
    public string ButtonLabel => $"{ButtonText}: {Title}";

    public string SpokenText => string.Join(" ", new[] { Text, Result?.ImpactText, Again }.Where(t => !string.IsNullOrEmpty(t)).Select(t => t!.TrimEnd('.') + "."));

    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>A line of a card that tells something: an icon for the eye, all of it in the text.</summary>
public sealed record CardLine(string Text, SymbolRegular Icon, string BrushKey)
{
    public override string ToString() => Text;
}

/// <summary>What the last confirmed changes came to, until the user closes it.</summary>
public sealed record ResultCard(string Title, IReadOnlyList<CardLine> Lines)
{
    /// <summary>Ids of the changes that wait for a restart: the card has the button for it, and the notice above stays away for them.</summary>
    public IReadOnlyList<string> Restart { get; init; } = [];
    public bool OffersRestart => Restart.Count > 0;

    /// <summary>Something was applied, so there is something to see on Changes.</summary>
    public bool HasChanges { get; init; }

    /// <summary>In a gaming profile: the way to the benchmark, which measures what changed.</summary>
    public bool OffersMeasure { get; init; }

    /// <summary>What a screen reader says for the card, one line after the other.</summary>
    public string Spoken => string.Join(" ", Lines.Select(l => l.Text.TrimEnd('.') + ".").Prepend(Title.TrimEnd('.') + "."));
}

/// <summary>"Since your last visit": at most six lines, each opens its place.</summary>
public sealed record SinceCard(string Title, IReadOnlyList<VisitRow> Rows);

/// <summary>A line of "What's new", which opens <paramref name="Page"/>. Its icon is the page's own in the navigation.</summary>
public sealed record NewsRow(string Title, string Text, Page Page)
{
    public Wpf.Ui.Controls.SymbolRegular Symbol => Views.PlaceRegistry.At(Page).Place.Icon;
    public override string ToString() => Title;
}

/// <summary>"What's new": one line with the most important news, which opens the others.</summary>
public sealed record NewsCard(string Title, string Text, IReadOnlyList<NewsRow> Rows);

/// <summary>A number of this PC with the page behind it.</summary>
/// <param name="Share">Used part of a whole, 0 to 1; null: there is none.</param>
/// <param name="IsLow">The whole is nearly used up; the note says it in words.</param>
public sealed record FactTile(Page Page, SymbolRegular Symbol, string Caption, string Value, string? Note, double? Share = null, bool IsLow = false)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Caption.TrimEnd(':')}: {Value}";
}
