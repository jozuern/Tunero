using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Findings;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>A part of the Overview another page or the search leads to: it scrolls into view and takes the keyboard focus.</summary>
public enum OverviewPlace
{
    /// <summary>The profile picker.</summary>
    Profile,

    /// <summary>"You change this yourself".</summary>
    OwnSteps,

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

/// <summary>"Problems: 3" over the lists: how many checks came out this way, and the switch that shows only them.</summary>
public sealed partial class ResultChip(CheckResult result, SymbolRegular icon, string brushKey, string textKey, Action<ResultChip> toggled) : ObservableObject
{
    public CheckResult Result { get; } = result;
    public SymbolRegular Icon { get; } = icon;
    public string BrushKey { get; } = brushKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAny), nameof(Text))]
    private int _count;

    [ObservableProperty] private bool _isOn;

    public bool HasAny => Count > 0;
    public string Text => Loc.Instance.Format(textKey, Count);

    /// <summary>The same count in another language.</summary>
    public void Relabel() => OnPropertyChanged(nameof(Text));

    partial void OnIsOnChanged(bool value) => toggled(this);

    public override string ToString() => Text;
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

/// <summary>A line of "What's new"; <paramref name="Page"/>: the page it is about, which the line opens.</summary>
public sealed record NewsRow(string Text, Page? Page)
{
    public string? OpenLabel => Page is { } page ? $"{Loc.Instance["Fix_OpenPage"]}: {Views.PlaceRegistry.NameOf(Views.PlaceRegistry.At(page))}" : null;
    public override string ToString() => Text;
}

public sealed record NewsCard(string Title, IReadOnlyList<NewsRow> Rows);

/// <summary>A number of this PC with the page behind it.</summary>
/// <param name="Share">Used part of a whole, 0 to 1; null: there is none.</param>
public sealed record FactTile(Page Page, string Caption, string Value, string Detail, double? Share = null)
{
    /// <summary>What a screen reader says for the tile.</summary>
    public string Spoken => Detail.Length > 0 ? $"{Caption.TrimEnd(':')}: {Value}, {Detail}" : $"{Caption.TrimEnd(':')}: {Value}";
    public override string ToString() => Spoken;
}
