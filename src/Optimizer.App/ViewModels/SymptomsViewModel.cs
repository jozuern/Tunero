using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>One thing somebody can notice, on its tile.</summary>
/// <param name="Examples">Other words for it, among which the reader finds their own.</param>
/// <param name="Fact">How many results of the last scan have to do with it; null for none.</param>
public sealed record SymptomTile(string Id, SymbolRegular Icon, string Title, string Examples, string? Fact)
{
    public override string ToString() => Title;
}

/// <summary>A heading over the tiles that belong together.</summary>
public sealed record SymptomGroupRow(string Id, string Title, IReadOnlyList<SymptomTile> Tiles)
{
    public override string ToString() => Title;
}

/// <summary>A result of the last scan that has to do with the symptom, in the words of the view.</summary>
/// <param name="Row">The row of the result, with its button and its details.</param>
public sealed record SymptomResultRow(FindingItemViewModel Row, string Title, string Text)
{
    public override string ToString() => Title;
}

/// <summary>Something to do by hand, a repair, a test or a place of the app.</summary>
/// <param name="ButtonText">What its button does; null where the reader does it without the PC.</param>
public sealed record SymptomStepRow(string Id, SymbolRegular Icon, string Title, string? Detail, string? ButtonText = null, IRelayCommand? Open = null)
{
    /// <summary>A repair that ran from here: it says so in place of what it would do.</summary>
    public bool IsDone { get; init; }

    /// <summary>"Open" alone does not tell a screen reader which row it belongs to.</summary>
    public string ButtonName => Loc.Instance.Format("Symptom_ButtonName", ButtonText, Title);

    public override string ToString() => Title;
}

/// <summary>A setting Tunero can change for the symptom: with a box, or after a look at its details for one that asks first.</summary>
public sealed partial class SymptomChangeRow(TweakDefinition tweak, string title, string? text) : ObservableObject
{
    public TweakDefinition Tweak { get; } = tweak;
    public string Title { get; } = title;
    public string? Text { get; } = text;

    /// <summary>It goes with the others in one confirmation; false for one with a confirmation of its own.</summary>
    public bool CanTick { get; init; }

    /// <summary>It was changed from here and is on.</summary>
    public bool IsMade { get; init; }
    public bool NeedsALook => !CanTick && !IsMade;

    /// <summary>What became of it: "Changed. It works after a restart.", or why it was not changed.</summary>
    public string? Outcome { get; init; }

    [ObservableProperty] private bool _isTicked;

    internal Action<SymptomChangeRow>? Ticked { get; init; }

    partial void OnIsTickedChanged(bool value) => Ticked?.Invoke(this);

    public string DetailsName => Loc.Instance.Format("Common_DetailsName", Title);
    public string LookName => Loc.Instance.Format("Symptom_ButtonName", Loc.Instance["Symptom_Look"], Title);
    public string UndoName => Loc.Instance.Format("Symptom_ButtonName", Loc.Instance["Tweak_Undo"], Title);
    public string SpokenText => string.Join(" ", new[] { Text, Outcome }.Where(t => !string.IsNullOrEmpty(t)));

    public override string ToString() => Title;
}

/// <summary>A numbered part of the list for a symptom. A part without rows does not exist, so the numbers have no gaps.</summary>
public sealed record SymptomPartView(int Number, string Title, string Hint, IReadOnlyList<SymptomStepRow> Steps)
{
    /// <summary>The settings of the part "Tunero can change this"; its <see cref="Steps"/> are the links to more of them.</summary>
    public IReadOnlyList<SymptomChangeRow> Changes { get; init; } = [];

    /// <summary>For a screen reader, which reads the number and the heading as one.</summary>
    public string Name => Loc.Instance.Format("Symptom_PartName", Number, Title);
}

/// <summary>What there is for the open symptom: what the last scan found, then what to do, from what is free to what is not. It names no cause.</summary>
/// <param name="Sentence">The symptom in one sentence, so the reader sees whether it is theirs.</param>
/// <param name="Results">The open results, problems first.</param>
/// <param name="ResultsText">How its checks came out where nothing is open; null when something is, or when it has none.</param>
/// <param name="PassedText">How many of its checks found nothing; null for none.</param>
/// <param name="PassedNames">Which ones, behind the info button.</param>
/// <param name="UnreadText">The checks that could not answer; null for none.</param>
public sealed record SymptomGuide(string Id, SymbolRegular Icon, string Title, string Sentence, IReadOnlyList<SymptomResultRow> Results, string? ResultsText,
    string? PassedText, string? PassedNames, string? UnreadText)
{
    public SymptomPartView? First { get; init; }
    public SymptomPartView? Change { get; init; }
    public SymptomPartView? Measure { get; init; }
    public SymptomPartView? Later { get; init; }

    /// <summary>What Tunero knows about the cause: nothing, or that what the scan found can be it.</summary>
    public string CauseText => Loc.Instance[Results.Count > 0 ? "Symptom_HonestFound" : "Symptom_Honest"];

    /// <summary>What a screen reader hears when it opens: the title and what the scan found.</summary>
    public string Spoken => string.Join(" ", new[] { $"{Title}.", Results.Count > 0 ? $"{Loc.Instance["Symptom_Found"]}: {Results.Count}." : ResultsText, UnreadText }.Where(t => !string.IsNullOrEmpty(t)));
}

/// <summary>
/// "What do you notice?": tiles for what people come with, and for the chosen one a list on the same page. The rows are built
/// by <see cref="MainViewModel"/> from the last scan; what the user ticked, changed and repaired here is kept in this class,
/// so it is still there after the scan that follows every change.
/// </summary>
public sealed partial class SymptomsViewModel : ObservableObject
{
    private readonly MainViewModel _window;
    private readonly Action<string> _say;

    /// <summary>What the user ticked or unticked; the other rows have the tick the page chose.</summary>
    private readonly Dictionary<string, bool> _ticks = new(StringComparer.Ordinal);

    /// <summary>What was changed or tried from here while the symptom is open.</summary>
    private readonly Dictionary<string, BatchItemResult> _made = new(StringComparer.Ordinal);

    /// <summary>The repairs that ran from here, by the title key of their card.</summary>
    private readonly HashSet<string> _repaired = new(StringComparer.Ordinal);

    internal SymptomsViewModel(MainViewModel window, Action<string> say)
    {
        _window = window;
        _say = say;
        window.Runner.Applied += (_, done) => Keep(done);
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.FullView)) window.BuildSymptoms();
            else if (e.PropertyName == nameof(MainViewModel.CanChange)) NotifyCommands();
        };
    }

    public ObservableCollection<SymptomGroupRow> Groups { get; } = [];

    /// <summary>The list of the open symptom; null while the tiles show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTiles))]
    private SymptomGuide? _guide;

    public bool ShowsTiles => Guide is null;

    /// <summary>The symptom that is open; null while the tiles show.</summary>
    public string? OpenId { get; private set; }

    /// <summary>The list was opened from a tile, so the way back leads to the tiles; one that a link opened leads back to where the link is.</summary>
    internal bool FromTile { get; private set; }

    /// <summary>A symptom was opened: its list shows from the top.</summary>
    internal event EventHandler? Opened;

    /// <summary>The tiles show again: the id of the one to go on from.</summary>
    internal event EventHandler<string>? Closed;

    /// <summary>A link asks for a group of tiles: its id.</summary>
    internal event EventHandler<string>? GroupWanted;

    [RelayCommand]
    private void Open(string id) => Open(id, fromTile: true);

    internal void Open(string id, bool fromTile)
    {
        if (OpenId != id)
        {
            _ticks.Clear();
            _made.Clear();
            _repaired.Clear();
        }
        (OpenId, FromTile) = (id, fromTile);
        // The details belong to a row of what showed before.
        _window.SelectedItem = null;
        _window.BuildSymptoms();
        _window.GoBackCommand.NotifyCanExecuteChanged();
        if (Guide is { } guide) _say(guide.Spoken);
        Opened?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Back() => Close();

    /// <summary>Back to the tiles.</summary>
    /// <param name="group">The group to show; null: the tile of the list that closes.</param>
    internal void Close(string? group = null)
    {
        var was = OpenId;
        (OpenId, FromTile) = (null, false);
        if (was is not null)
        {
            _window.SelectedItem = null;
            _window.BuildSymptoms();
            _window.GoBackCommand.NotifyCanExecuteChanged();
        }
        if (group is not null) GroupWanted?.Invoke(this, group);
        else if (was is not null) Closed?.Invoke(this, was);
    }

    /// <summary>From <see cref="MainViewModel"/>, after every scan and every change: the tiles, and the open list.</summary>
    internal void Show(IReadOnlyList<SymptomGroupRow> groups, SymptomGuide? guide)
    {
        // The same tiles stay the same, with the keyboard focus on one of them.
        if (!groups.Select(Words).SequenceEqual(Groups.Select(Words)))
        {
            Groups.Clear();
            foreach (var g in groups) Groups.Add(g);
        }
        Guide = guide;
        NotifyCounts();

        static string Words(SymptomGroupRow g) => string.Join('\n', g.Tiles.Select(t => t.ToString() + t.Examples + t.Fact).Prepend(g.Title));
    }

    // ---- what Tunero can change ----

    internal BatchItemResult? MadeOf(string id) => _made.GetValueOrDefault(id);
    internal bool WasRepaired(string titleKey) => _repaired.Contains(titleKey);

    /// <summary>The user's own choice for a row, else <paramref name="usual"/>.</summary>
    internal bool TickOf(string id, bool usual) => _ticks.GetValueOrDefault(id, usual);

    /// <summary>A box was ticked or cleared. Of two settings that exclude each other (the power plans) only one stays ticked.</summary>
    internal void OnTicked(SymptomChangeRow row)
    {
        _ticks[row.Tweak.Id] = row.IsTicked;
        if (row.IsTicked && Guide?.Change is { } part)
            foreach (var other in part.Changes.Where(o => o != row && o.IsTicked && TargetOverlap.Conflict(o.Tweak, row.Tweak)).ToList()) other.IsTicked = false;
        NotifyCounts();
    }

    private IReadOnlyList<SymptomChangeRow> Ticked => [.. (Guide?.Change?.Changes ?? []).Where(r => r.CanTick && r.IsTicked)];
    private IReadOnlyList<SymptomChangeRow> Made => [.. (Guide?.Change?.Changes ?? []).Where(r => r.IsMade)];

    /// <summary>Rows with a box are left: once all are changed the button has nothing to do any more.</summary>
    public bool OffersApply => Guide?.Change?.Changes.Any(r => r.CanTick) == true;

    public bool NeedsATick => Ticked.Count == 0;

    /// <summary>"Change 3 settings".</summary>
    public string ApplyText => Ticked.Count switch
    {
        0 => Loc.Instance["Symptom_ApplyNone"],
        1 => Loc.Instance["Symptom_ApplyOne"],
        var n => Loc.Instance.Format("Symptom_ApplyMany", n),
    };

    /// <summary>What was changed from here and is still on; null for nothing.</summary>
    public string? MadeText => Made.Count switch
    {
        0 => null,
        1 => Loc.Instance["Symptom_MadeOne"],
        var n => Loc.Instance.Format("Symptom_MadeMany", n),
    };

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(OffersApply));
        OnPropertyChanged(nameof(NeedsATick));
        OnPropertyChanged(nameof(ApplyText));
        OnPropertyChanged(nameof(MadeText));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        ApplyCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
        UndoAllCommand.NotifyCanExecuteChanged();
    }

    private bool CanChange() => _window.CanChange;
    private bool CanApply() => _window.CanChange && Ticked.Count > 0;

    /// <summary>The ticked settings in one confirmation. During the scan after a change it waits, and takes what is still ticked then.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => _window.Runner.InTurnAsync(async () =>
    {
        if (Guide is not { } guide) return;
        var chosen = Ticked.Select(r => r.Tweak).ToList();
        if (chosen.Count == 0) _window.ShowResult(Loc.Instance["Result_NothingToDo"]);
        else await _window.Runner.ApplyBatchAsync(chosen, guide.Title, Loc.Instance["Symptom_ApplyIntro"]);
    });

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task UndoAsync(SymptomChangeRow row) => _window.Runner.InTurnAsync(() => _window.Runner.UndoAsync(row.Tweak));

    /// <summary>Everything that was changed for this symptom, in one step: it did not help.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task UndoAllAsync() => _window.Runner.InTurnAsync(async () =>
    {
        if (Guide is { } guide) await _window.Runner.UndoBatchAsync(Made.Select(r => r.Tweak).ToList(), guide.Title);
    });

    /// <summary>The setting in the details, with its own button.</summary>
    [RelayCommand]
    private void ShowDetails(SymptomChangeRow row) => _window.ShowSymptomTweak(row.Tweak.Id);

    /// <summary>What a run changed among the rows of the open list; also from the details, where a setting that asks first is changed.</summary>
    private void Keep(AppliedChanges done)
    {
        if (_window.CurrentPage != Page.Symptoms || Guide?.Change is not { } part) return;
        foreach (var result in done.Results.Where(r => part.Changes.Any(c => c.Tweak.Id == r.Tweak.Id)))
        {
            _made[result.Tweak.Id] = result;
            // Undone later, it waits without a tick.
            _ticks[result.Tweak.Id] = false;
        }
    }

    // ---- repairs ----

    /// <summary>A repair from the list: the same question and result as on its card, and the row then says that it ran.</summary>
    internal async Task RepairAsync(string titleKey)
    {
        var id = OpenId;
        if (!await _window.Tools.RunRepairAsync(titleKey) || OpenId != id) return;
        _repaired.Add(titleKey);
        _window.BuildSymptoms();
    }
}
