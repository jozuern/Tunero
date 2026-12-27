using CommunityToolkit.Mvvm.ComponentModel;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>Anything the inspector can show: findings, advisor items and tweaks share one header and one document.</summary>
public abstract class InspectorItem : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Title;

    public abstract string Key { get; }
    public string Title { get; protected init; } = "";

    /// <summary>
    /// "Telemetry to minimum, Details": the name of a card that opens the details, where the row also has a switch with
    /// the title alone. A screen reader heard the same name twice and could not tell which one changes something.
    /// </summary>
    public string DetailsName => Optimizer.App.Services.Loc.Instance.Format("Card_DetailsName", Title);
    public string Summary { get; protected init; } = "";

    /// <summary>
    /// What a screen reader adds to the row's name: everything the row shows beside its title, the state and the reason
    /// first. A card only said "Off. Affects: Latency", and why it is there stood in text the Tab key never reaches.
    /// </summary>
    public virtual string SpokenText => MetaText;

    /// <summary>The parts that have something to say, each a sentence of its own.</summary>
    protected static string Sentences(params string?[] parts) => string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.TrimEnd('.', ' ') + "."));
    private string? _markdown;
    private Func<string>? _markdownFactory;

    /// <summary>
    /// The inspector document, built on first use and off the UI thread: only the selected item needs it, and building it
    /// for tweaks reads the current values from the system (registry, power settings, bcdedit), which froze the window
    /// for a moment on every selection. Kept per item and language until the next scan or change
    /// (<see cref="ClearMarkdownCache"/>), so the rows a rebuild recreates do not read the system again.
    /// </summary>
    public Task<string> MarkdownAsync()
    {
        // The same row in the other view has another document.
        if (_builtFor != DocumentKey) (_builtFor, _markdown, _markdownTask) = (DocumentKey, null, null);
        if (_markdown is { } ready) return Task.FromResult(ready);
        if (_markdownTask is { IsFaulted: true } or { IsCanceled: true }) _markdownTask = null;
        return _markdownTask ??= BuildMarkdownAsync();
    }

    /// <summary>What a cached document belongs to: more than the row where its text depends on more (<see cref="FindingItemViewModel"/>).</summary>
    protected virtual string DocumentKey => Key;

    private Task<string>? _markdownTask;
    private string? _builtFor;

    // Shared by all items, and a build ends on another thread where there is no window (tests, several of them at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Key, string Lang), string> Cache = [];

    private static int _generation;

    private async Task<string> BuildMarkdownAsync()
    {
        var cacheKey = (DocumentKey, Optimizer.App.Services.Loc.Instance.Language);
        if (Cache.TryGetValue(cacheKey, out var cached)) return _markdown = cached;
        var generation = _generation;
        var factory = _markdownFactory;
        var text = factory is null ? "" : await Task.Run(factory);
        // A build that started before a scan or change cleared the cache holds old values: used once, not cached.
        if (generation == _generation) Cache[cacheKey] = text;
        return _markdown = text;
    }

    /// <summary>After a scan or a change the "What changes" values are different: documents are built again.</summary>
    public static void ClearMarkdownCache()
    {
        _generation++;
        Cache.Clear();
    }

    protected Func<string> MarkdownFactory { init => _markdownFactory = value; }
    public virtual string StatusText { get; protected init; } = "";

    /// <summary>Ok, Problem, Critical, Info, Unknown, Unsupported, Neutral: drives the Fluent status icon.</summary>
    public string Status { get; protected init; } = "";

    public string EffectsText { get; protected init; } = "";

    /// <summary>The words of <see cref="EffectsText"/> not everybody knows, with their meaning ("1 % lows"); null when it has none.</summary>
    public string? EffectsInfo => Optimizer.Core.Docs.TermCatalog.Current.Explain(EffectsText, Optimizer.App.Services.Loc.Instance.Language);

    /// <summary>The id of its explanation page.</summary>
    public virtual string? PageId => null;

    /// <summary>The action opens a place (a Settings page, the BIOS) and changes nothing here.</summary>
    public virtual bool OnlyLeads => false;

    /// <summary>Secondary line of a row: the state, the impact and what it affects, each in its own words (<see cref="Meta"/>).</summary>
    public string MetaText { get; protected init; } = "";

    /// <summary>Gaming impact 0-5 (null = not rated, e.g. game access and critical items).</summary>
    public int? Impact { get; protected init; }

    public string ImpactText { get; protected init; } = "";

    /// <summary>What the rating mark shows: the impact, or null where a mark would mislead (works against the profile, critical).</summary>
    public int? Rating { get; protected init; }

    /// <summary>The impact rests on disputed evidence: the rating mark draws it as outlines.</summary>
    public bool IsDisputed { get; protected init; }
    public string ImpactTooltip { get; protected init; } = "";
    public string? CriticalText { get; protected init; }
    public bool IsCritical => CriticalText is not null;

    /// <summary>Primary action in the inspector ("Fix", "Apply", "Undo"); null = none.</summary>
    public string? ActionText { get; protected init; }

    public bool ActionEnabled { get; protected init; } = true;

    /// <summary>Why the action is not available (block reason), shown under the button.</summary>
    public string? ActionNote { get; protected init; }

    public bool HasAction => ActionText is not null;

    /// <summary>The details pane shows the button of the action; false where the row's own controls (<see cref="Editor"/>) have it.</summary>
    public virtual bool ShowsAction => HasAction;

    /// <summary>Tags (Moderate risk, Restart, Preview): on the row and under the title in the details.</summary>
    public IReadOnlyList<Badge> Badges { get; protected init; } = [];

    /// <summary>
    /// Controls of its own for the details pane, between the state and the explanation: the window draws what this is with the
    /// template for its type. Null for none.
    /// </summary>
    public virtual object? Editor => null;

    /// <summary>A sentence under the title in the details pane, for a state the row only hints at (set outside this app).</summary>
    public string? Note { get; protected init; }

    /// <summary>
    /// The detail line of a row in three parts with their own wording, "Off. Impact 1 of 5. Affects: Latency", instead
    /// of values in a row separated by commas, where nobody could tell a state from an effect.
    /// </summary>
    protected static string Meta(string state, string? impact, string effects) =>
        string.Join(". ", new[]
        {
            state,
            impact,
            effects.Length > 0 ? Optimizer.App.Services.Loc.Instance.Format("Meta_Affects", effects) : null,
        }.Where(x => !string.IsNullOrEmpty(x)));

    /// <summary>Something to look at (a problem or a critical state): tweak rows show their icon only then.</summary>
    public bool NeedsAttention => IsCritical || Status is "Problem" or "Critical";

    public SymbolRegular StatusSymbol => StatusIcons.Symbol(IsCritical ? "Critical" : Status);
    public string StatusBrushKey => StatusIcons.BrushKey(IsCritical ? "Critical" : Status);
}

/// <summary>Fluent status icons and the theme brush key for each status.</summary>
public static class StatusIcons
{
    /// <summary>The status of a result whose part of the PC has not answered yet.</summary>
    public const string Reading = "Reading";

    public static SymbolRegular Symbol(string status) => status switch
    {
        "Ok" => SymbolRegular.CheckmarkCircle20,
        "Problem" => SymbolRegular.Warning20,
        "Critical" => SymbolRegular.ErrorCircle20,
        "Info" => SymbolRegular.Info20,
        "Unknown" => SymbolRegular.QuestionCircle20,
        Reading => SymbolRegular.Clock20,
        "Unsupported" => SymbolRegular.Prohibited20,
        // Neutral (a switch that is off): a filled grey minus. An empty outline circle looked like a radio button to click.
        _ => SymbolRegular.SubtractCircle20,
    };

    public static string BrushKey(string status) => status switch
    {
        "Ok" => "SystemFillColorSuccessBrush",
        "Problem" => "SystemFillColorCautionBrush",
        "Critical" => "SystemFillColorCriticalBrush",
        "Info" => "AccentTextFillColorPrimaryBrush",
        _ => "TextFillColorTertiaryBrush",
    };
}
