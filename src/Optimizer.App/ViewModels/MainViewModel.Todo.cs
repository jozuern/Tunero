using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// "To do" on the Overview: one list by importance (<see cref="OverviewNumbers.Todo"/>). What the user does has a row for each
/// step, what Tunero can improve is one row that opens to a list with check boxes, applied together after one confirmation.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>So many rows show before "Show all": a longer list is read by nobody.</summary>
    internal const int FirstTodos = 5;

    public ObservableCollection<TodoRow> Todos { get; } = [];

    /// <summary>"Show all 8", or "Show fewer"; null when the list is short enough.</summary>
    [ObservableProperty] private string? _todosMoreText;

    private bool _allTodos;

    /// <summary>The row for what Tunero can improve is open.</summary>
    private bool _settingsOpen;

    /// <summary>What Tunero can improve, each with a check box.</summary>
    public ObservableCollection<RecommendationLine> Recommendations { get; } = [];

    /// <summary>What is recommended but decided one by one, with the reason.</summary>
    public ObservableCollection<RecommendationLine> RecommendationsExcluded { get; } = [];

    /// <summary>The problems a line of the plan solves, for the line's reason and its details.</summary>
    private readonly Dictionary<RecommendationLine, Finding> _solvedByLine = [];

    /// <summary>One of the changes can change the frame rate, and the PC is for games: measuring comes before the changes.</summary>
    [ObservableProperty] private bool _offersMeasureFirst;

    /// <summary>What a tweak or check is called here: in everyday words, in the full view by its technical name.</summary>
    private string NameOf(TweakDefinition t) => FullView ? Runner.Title(t) : PlainTexts.Of(t.Id, Loc.Instance.Language)?.Title ?? Runner.Title(t);

    private string NameOf(Finding f)
    {
        var lang = Loc.Instance.Language;
        return (FullView ? null : PlainTexts.Of(f, lang)?.Title) ?? FindingItemViewModel.TitleOf(f, lang);
    }

    private void BuildRecommendations()
    {
        BuildTiles();
        var lang = Loc.Instance.Language;
        string Titles(IEnumerable<Finding> findings) => string.Join("; ", findings.Select(f => FindingItemViewModel.TitleOf(f, lang)));
        string Reason(RecommendedItem i) => !FullView && PlainTexts.Of(i.Tweak.Id, lang) is { } plain ? plain.Notice
            : Numbers.SolvedBy(i) is { Count: > 0 } solved ? Loc.Instance.Format("Rec_Fixes", Titles(solved))
            : i.ReasonKey is { } k ? Labels.Current.Get(lang, k) : Loc.Instance["Rec_Matches"];
        _solvedByLine.Clear();
        // The eye ignores the line's tweak only, a fix's too: the problem it fixes stays listed and counted (its details can
        // ignore it). A fix built for this PC has no button: it is no catalog tweak the Tweaks page could list again.
        RecommendationLine Line(RecommendedItem i, string reason, bool alone)
        {
            var line = new RecommendationLine(NameOf(i.Tweak), reason, i.Impact, i.Tweak, alone ? null : UpdatePrimary)
            {
                CanApply = alone && i.Blocked is null,
                IgnoreTweakId = _state.Profiled.Any(p => p.Tweak.Id == i.Tweak.Id) ? i.Tweak.Id : null,
            };
            if (Numbers.SolvedBy(i) is [var first, ..]) _solvedByLine[line] = first;
            return line;
        }
        ShowPlan(Recommendations, Numbers.Settings.Select(i => Line(i, Reason(i), alone: false)).ToList());
        RecommendationsExcluded.Clear();
        foreach (var i in Numbers.UpToYou) RecommendationsExcluded.Add(Line(i, WhyAlone(i), alone: true));
        UpdateIgnoredTweaksText();
        HasRecommendations = Recommendations.Count > 0;
        OffersMeasureFirst = InGamingProfile && Numbers.Settings.Any(i => i.Impact > 0
            && (i.FixesFinding?.Effects ?? i.Tweak.Impact.Effect).Any(e => e is Effect.Fps or Effect.Lows or Effect.Stutter));
        BuildTodos();
        BuildVerdict();
        BuildResultCard();
    }

    /// <summary>
    /// The plan's lines anew, with the ticks the user took away: a rebuild (a switch on the page, the background CPU
    /// sample) ticked them again, and the button then applied what was left out.
    /// </summary>
    internal static void ShowPlan(ICollection<RecommendationLine> shown, IReadOnlyList<RecommendationLine> lines)
    {
        var unticked = shown.Where(l => !l.IsSelected).Select(l => l.Tweak?.Id).ToHashSet(StringComparer.Ordinal);
        shown.Clear();
        foreach (var line in lines)
        {
            if (unticked.Contains(line.Tweak?.Id)) line.IsSelected = false;
            shown.Add(line);
        }
    }

    /// <summary>Why a change is not part of the ones applied together.</summary>
    internal static string WhyAlone(RecommendedItem i) =>
        i.Blocked is { } b ? ChangeRunner.BlockText(b, Loc.Instance.Language)
        : Loc.Instance[i.Tweak switch
        {
            { EffectiveRisk: Risk.Expert } => "Todo_WhyRisky",
            { AntiCheatSensitive: true } => "Todo_WhyAntiCheat",
            { Reversibility: Reversibility.Permanent } => "Todo_WhyDeletes",
            { Reversibility: Reversibility.Reinstall } => "Todo_WhyReinstall",
            { IsBootCritical: true } => "Todo_WhyBoot",
            _ => "Todo_WhyOther",
        }];

    private void BuildTodos()
    {
        var rows = RowsByKey();
        var entries = Numbers.Todo;
        if (entries.Count <= FirstTodos) _allTodos = false;
        Todos.Clear();
        foreach (var entry in _allTodos ? entries : First(entries)) Todos.Add(RowOf(entry, rows));
        // Where nothing can be improved with one click, the first thing to do is what the page leads to.
        if (Todos.Count > 0 && Recommendations.Count == 0) Todos[0].IsLead = true;
        TodosMoreText = entries.Count <= FirstTodos ? null : _allTodos ? Loc.Instance["Dash_NotesFewer"] : Loc.Instance.Format("Todo_ShowAll", entries.Count);
        MarkOpenTodo();
    }

    /// <summary>The most important ones. What Tunero can improve is always among them: the big button is about that row, and it would be hidden just where most is to do.</summary>
    internal static IReadOnlyList<TodoEntry> First(IReadOnlyList<TodoEntry> entries)
    {
        var first = entries.Take(FirstTodos).ToList();
        if (entries.Skip(FirstTodos).FirstOrDefault(e => e.Kind == TodoKind.Settings) is { } settings) first[^1] = settings;
        return first;
    }

    private TodoRow RowOf(TodoEntry entry, Dictionary<string, FindingItemViewModel> rows)
    {
        var (t, lang) = (Loc.Instance, Loc.Instance.Language);
        switch (entry)
        {
            case { Kind: TodoKind.Settings }:
                var (settings, open) = (Numbers.Settings, Numbers.UpToYou);
                var named = settings.Count > 0 ? settings : open;
                return new TodoRow
                {
                    Kind = entry.Kind, Key = "todo:settings", Symbol = SymbolRegular.Sparkle24, BrushKey = "AccentTextFillColorPrimaryBrush",
                    Title = settings.Count > 0 ? Counted("Todo_Improve", settings.Count) : Counted("Todo_UpToYou", open.Count),
                    Text = Named([.. named.Select(i => NameOf(i.Tweak))]),
                };
            case { Setting: { } p }:
                var setting = new AgainstLine(p.Tweak.Id, NameOf(p.Tweak), p.ReasonKey is { } k ? Labels.Current.Get(lang, k) : "", p.Status.HasBackup);
                return new TodoRow
                {
                    Kind = entry.Kind, Key = "todo:against:" + p.Tweak.Id, Symbol = SymbolRegular.Warning24, BrushKey = StatusIcons.BrushKey("Problem"),
                    Title = t.Format("Todo_Against", setting.Title, ProfileName(_state.Usage)), Setting = setting, OpensKey = TweakItemViewModel.KeyOf(p.Tweak),
                    Text = string.Join(" ", new[] { setting.Reason, setting.SetOutside ? t["Rec_AgainstOutside"] + "." : "" }.Where(x => x.Length > 0)),
                };
            default:
                var f = entry.Problem!;
                var row = rows.GetValueOrDefault(FindingItemViewModel.KeyOf(f)) ?? ResultRow(f);
                var plain = PlainTexts.Of(f, lang);
                var subject = f.Subject is { } own ? Labels.Current.Value(lang, own) : null;
                var detail = entry.Kind == TodoKind.Decision ? entry.Item is { } item ? WhyAlone(item) : t["Rec_LookFirst"]
                    // "On the hardware itself, about 1 hour" alone frightens who does not know yet what it is about.
                    : FullView ? row.EffortText ?? plain?.Notice : plain?.Notice ?? row.EffortText;
                return new TodoRow
                {
                    Kind = entry.Kind, Key = "todo:" + row.Key, Result = row, OpensKey = row.Key, Again = row.ShownAgainText,
                    Symbol = SymbolRegular.Warning24, BrushKey = StatusIcons.BrushKey("Problem"), Title = plain?.Title ?? row.Title,
                    // The full view names the check as everywhere else; what it is about is part of that name.
                    Text = plain is not null && FullView ? $"{ReportedResults.Sentence(row.Title)} {detail}"
                        : subject is { Length: > 0 } s && !(plain?.Title ?? row.Title).Contains(s, StringComparison.OrdinalIgnoreCase) ? $"{About(s)} {detail}" : detail,
                };
        }
    }

    /// <summary>What a result is about, before its sentence: "Samsung SSD 990 PRO." and "C:".</summary>
    private static string About(string subject) => subject.TrimEnd('\\', '.') is var s && s.EndsWith(':') ? s : s + ".";

    /// <summary>As many names as one line of the row holds, at least one and at most three, and how many more there are.</summary>
    internal static string Named(IReadOnlyList<string> names)
    {
        const int line = 110;
        var shown = 1;
        while (shown < Math.Min(names.Count, 3) && names.Take(shown + 1).Sum(n => n.Length + 2) <= line) shown++;
        return string.Join("; ", names.Take(shown)) + (names.Count > shown ? " " + Loc.Instance.Format("Drift_More", names.Count - shown) : "");
    }

    partial void OnSelectedItemChanged(InspectorItem? value)
    {
        OnPaneChanged();
        MarkOpenTodo();
    }

    /// <summary>What the details pane calls the row it explains; null while it is closed.</summary>
    public PaneName? PaneName => SelectedItem is { } item ? NamesOf(item) : null;

    /// <summary>The tags under it. "Undocumented" is about the value in the registry, which the simple view does not show; the explanation says it in a sentence.</summary>
    public IReadOnlyList<Badge> PaneBadges => SelectedItem is not { } item ? []
        : FullView ? item.Badges : [.. item.Badges.Where(b => b.Text != Labels.Current.Get(Loc.Instance.Language, "badge.undocumented"))];

    /// <summary>The note under the state.</summary>
    public string? PaneNote => !FullView && SelectedItem is TweakItemViewModel { PlainNote: { } plain } ? plain : SelectedItem?.Note;

    private void OnPaneChanged()
    {
        foreach (var name in new[] { nameof(PaneName), nameof(PaneBadges), nameof(PaneNote) }) OnPropertyChanged(name);
    }

    /// <summary>The names of a row in this view: a message about it calls it what its list and its details do.</summary>
    private PaneName NamesOf(InspectorItem item) => PaneName.Of(item, FullView, Loc.Instance.Language);

    /// <summary>The details or the list under a row show what it is about: the row says so.</summary>
    private void MarkOpenTodo()
    {
        foreach (var row in Todos) row.IsOpen = row.IsSettings ? _settingsOpen : row.OpensKey is { } key && key == SelectedItem?.Key;
    }

    [RelayCommand]
    private void ToggleTodos()
    {
        _allTodos = !_allTodos;
        BuildTodos();
    }

    /// <summary>A click on a row: its details, or the list under it.</summary>
    [RelayCommand]
    private void OpenTodo(TodoRow? row)
    {
        if (row is null) return;
        if (row.IsSettings)
        {
            _settingsOpen = !_settingsOpen;
            MarkOpenTodo();
        }
        else if (row.Result is { } result) SelectedItem = result;
        else if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == row.Setting?.TweakId) is { } p) SelectedItem = PaneRow(p);
    }

    /// <summary>Only an undo waits for a running change; showing something does not.</summary>
    private bool CanTakeTodo(TodoRow? row) => CanChange || row?.Setting is not { CanUndo: true };

    /// <summary>The button of a row: the steps of the page, Undo, or what a click on the row opens.</summary>
    [RelayCommand(CanExecute = nameof(CanTakeTodo))]
    private async Task TakeTodoAsync(TodoRow? row)
    {
        if (row is { Kind: TodoKind.OwnStep, Result: { } step }) ShowSteps(step);
        else if (row?.Setting is { CanUndo: true } setting) await UndoRecordCommand.ExecuteAsync(setting.TweakId);
        else OpenTodo(row);
    }

    /// <summary>A line of the list: the problem it solves, or the recommended change itself, in the details.</summary>
    [RelayCommand]
    private void ShowPlanLine(RecommendationLine? line)
    {
        if (line is null) return;
        if (_solvedByLine.TryGetValue(line, out var finding)) OpenResult(finding);
        else if (_state.Profiled.FirstOrDefault(p => p.Tweak.Id == line.Tweak?.Id) is { } p) SelectedItem = PaneRow(p);
    }

    /// <summary>A line that is decided on its own: its change with its confirmation.</summary>
    [RelayCommand(CanExecute = nameof(CanApplyPlanLine))]
    private async Task ApplyPlanLineAsync(RecommendationLine? line)
    {
        if (line?.Tweak is not { } tweak) return;
        await FromOverviewAsync(() => Runner.InTurnAsync(() => RecommendationsExcluded.Any(l => l.Tweak?.Id == tweak.Id) ? Runner.ApplyAsync(tweak) : NothingLeftToDo()));
    }

    private bool CanApplyPlanLine(RecommendationLine? line) => CanChange;
}
