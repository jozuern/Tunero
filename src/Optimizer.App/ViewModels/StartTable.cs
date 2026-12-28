using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>The columns a table of the place Startup can have; each table shows some of them (<see cref="Views.StartSection"/>).</summary>
public enum StartColumn { Name, About, Place, Start, Last, Next, Publisher, State, Impact, Signature, VirusTotal, On }

/// <summary>
/// What starts with Windows or runs by itself, as its table shows it: a program, a task, a driver or another entry
/// (<see cref="StartupRow"/>), or a service (<see cref="ServiceRowVm"/>). What is not known is null: the cell stays empty.
/// </summary>
public interface IStartRow
{
    /// <summary>The same after every new read: the tick, the open details and the comparison with a snapshot go by it.</summary>
    string Key { get; }

    string DisplayName { get; }
    IconFile? Icon { get; }
    bool IsDimmed { get; }

    /// <summary>Stands in the second group, which is closed at first. Before the signature is read this is told by the place of the file.</summary>
    bool IsWindows { get; }

    /// <summary>Made by somebody other than Microsoft.</summary>
    bool IsFromOthers { get; }

    /// <summary>Runs right now; null when that cannot be told.</summary>
    bool? IsRunning { get; }

    /// <summary>Starts without anybody opening it.</summary>
    bool IsAutomatic { get; }

    bool IsTurnedOff { get; }

    /// <summary>Not signed, or with a signature that is not valid.</summary>
    bool LacksSignature { get; }

    bool NeedsAttention { get; }

    /// <summary>Added or changed since the snapshot it was compared with.</summary>
    bool IsNew { get; set; }

    /// <summary>The program or library it runs.</summary>
    string? File { get; }

    /// <summary>Where it is registered: a registry key, a folder or the path of a task.</summary>
    string Location { get; }

    /// <summary>The registry key it is registered in; null for a file or a task.</summary>
    (Hive Hive, string Path)? RegistryKey { get; }

    /// <summary>What a web search for it asks: names, never a path.</summary>
    string SearchWords { get; }

    /// <summary>Why it stays as it is, where there is nothing to switch or choose; null when there is.</summary>
    string? LockReason { get; }

    string? Cell(StartColumn column);

    /// <summary>What it is for and what is missing without it, each a paragraph of the details.</summary>
    IEnumerable<string> Explanation { get; }

    /// <summary>Everything known about it, for the details.</summary>
    IEnumerable<StartFact> Facts { get; }

    /// <summary>What a column sorts by, where that is not its text.</summary>
    object? SortValue(StartColumn column) => Cell(column);

    bool Matches(string words);

    void ShowVirusTotal(VirusTotalResult result, string lang);

    /// <summary>The address of VirusTotal's report about its file; null without one.</summary>
    string? ReportUrl { get; }
}

/// <summary>What a table needs of its page.</summary>
internal interface IStartPage
{
    Task ReloadAsync();

    IDisposable OwnChange();

    VirusTotalCheck VirusTotal { get; }

    /// <summary>The row with this signature, read again just now.</summary>
    IStartRow WithSignature(IStartRow row, SignatureInfo signature);

    /// <summary>The list is being read, or the signatures of its files.</summary>
    bool IsLoading { get; }

    void OpenSettings();
}

/// <summary>
/// One line of a table. It stays the same object while the page reads its list again or the signatures arrive (the row behind
/// it is exchanged, <see cref="Show"/>), so the list does not jump and the tick, the focus and the open details stay.
/// </summary>
public sealed class StartLine : ObservableObject, IPickRow
{
    internal StartLine(StartTable table, IStartRow row) => (Table, Row) = (table, row);

    internal StartTable Table { get; }

    public IStartRow Row { get; private set; }

    internal void Show(IStartRow row)
    {
        Row = row;
        Refresh();
    }

    /// <summary>The row says something else now.</summary>
    internal void Refresh() => OnPropertyChanged("");

    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public string Key => Row.Key;
    public string Name => Row.DisplayName;
    public IconFile? Icon => Row.Icon;
    public bool IsDimmed => Row.IsDimmed;
    public bool NeedsAttention => Row.NeedsAttention;

    /// <summary>Why it is worth a look: "Not signed, Runs a script"; null when it is not.</summary>
    public string? AttentionText => !NeedsAttention ? null : string.Join(", ", Entry?.AttentionTags.Select(t => t.Text) ?? [Signature ?? ""]);

    public bool IsNew => Row.IsNew;

    public string? About => Row.Cell(StartColumn.About);
    public string? Place => Row.Cell(StartColumn.Place);
    public string? Start => Row.Cell(StartColumn.Start);
    public string? Last => Row.Cell(StartColumn.Last);
    public string? Next => Row.Cell(StartColumn.Next);
    public string? Publisher => Row.Cell(StartColumn.Publisher);
    public string? State => Row.Cell(StartColumn.State);
    public string? Impact => Row.Cell(StartColumn.Impact);
    public string? Signature => Row.Cell(StartColumn.Signature);
    public string? VirusTotal => Row.Cell(StartColumn.VirusTotal);

    /// <summary>The address of VirusTotal's report about its file; null without one.</summary>
    public string? ReportUrl => Row.ReportUrl;

    /// <summary>With no description, who made it: shown only while the maker has no column of its own.</summary>
    public string? PublisherForAbout => About is null ? Publisher : null;

    /// <summary>The entry with a switch; null for one without (<see cref="FixedState"/>) and for a service, which has start types.</summary>
    public StartupRow? Switch => Row is StartupRow { CanToggle: true } row ? row : null;

    /// <summary>On or off where there is no switch.</summary>
    public string? FixedState => (Row as StartupRow)?.ReadOnlyState;

    /// <summary>The service, for the box with its start types.</summary>
    public ServiceRowVm? Service => Row as ServiceRowVm;

    public string? LockReason => Row.LockReason;
    public bool IsLocked => LockReason is not null && (Row is ServiceRowVm || FixedState is not null);

    /// <summary>A service or a driver whose start type cannot be chosen here.</summary>
    public bool IsStartLocked => Service is { IsLocked: true };

    /// <summary>The start type in full, and why it stays as it is.</summary>
    public string? StartTip => IsStartLocked ? $"{Start}\n{LockReason}" : Start;

    /// <summary>The simple view's line: what the program does, or that nobody described it.</summary>
    public StartupRow? Entry => Row as StartupRow;

    /// <summary>The simple view's tags: what is worth a look, in everyday words. "Not signed" says nothing to most people, "Maker unknown" does.</summary>
    public IReadOnlyList<AttentionTag> PlainTags => [.. (Entry?.AttentionTags ?? []).Select(t =>
        t.Text == Loc.Instance["Startup_TagUnsigned"] ? new AttentionTag(Loc.Instance["Start_MakerUnknown"], Loc.Instance["Start_MakerHelp"]) : t)];

    public string? ImpactLine => Impact is { } words ? Loc.Instance.Format("Start_ImpactLine", words) : null;

    public string MoreLabel => Loc.Instance.Format("Startup_MoreOptionsName", Name);

    // ---- for the list ----

    public string RowName => Name;

    /// <summary>What the eye reads in the row: why to look at it first, then the columns, those that are not clear by themselves with their name.</summary>
    public string? RowHelp => string.Join(". ", new[]
    {
        AttentionText is { } why ? Loc.Instance.Format("Startup_AttentionSpoken", why) : null,
        IsNew ? Loc.Instance["Startup_New"] : null,
        Row is StartupRow { Entry.Enabled: not null } entry ? Loc.Instance[entry.IsOn ? "Startup_Enabled" : "Startup_Disabled"] : null,
        Entry?.Advice?.Text,
        State, Start, About, Publisher,
        ImpactLine,
        Signature is { } s ? $"{Loc.Instance["Start_HeadSignature"]}: {s}" : null,
        IsLocked ? LockReason : null,
    }.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!.TrimEnd('.', ' ')));

    // Every row has a box, also one that stays as it is: its signature can be checked and it can be copied, and a change
    // of several names what it left out.
    public bool CanPick => true;

    public bool IsPicked
    {
        get => Table.Picks.Has(Key);
        set
        {
            if (value == IsPicked) return;
            Table.Picks.Set(Key, value);
            OnPropertyChanged();
        }
    }

    internal void PickChanged() => OnPropertyChanged(nameof(IsPicked));

    public string? PickNote => null;
    public string PickLabel => Loc.Instance.Format("Start_PickName", Name);

    /// <summary>What can be done with the row beside its switch: its menu, and the buttons of its details.</summary>
    public IReadOnlyList<StartAction> Actions => Table.ActionsOf(this);
}

/// <summary>The heading of a group in a table.</summary>
public sealed class StartGroup : ObservableObject, IGroupRow
{
    internal StartGroup(string key, bool isExpanded) => (Key, _isExpanded) = (key, isExpanded);

    public string Key { get; }
    public string Name { get; private set; } = "";
    public int Count { get; private set; }

    private bool _isExpanded;

    public bool IsExpanded
    {
        get => _isExpanded;
        internal set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged("");
        }
    }

    public SymbolRegular Chevron => IsExpanded ? SymbolRegular.ChevronDown20 : SymbolRegular.ChevronRight20;

    internal IReadOnlyList<StartLine> Lines { get; private set; } = [];

    /// <summary>All ticked, none, or some (null: the box shows a dash).</summary>
    public bool? PickState => StartTable.PickStateOf(Lines);

    public string PickLabel => Loc.Instance.Format("Tweaks_GroupPickName", Name);

    internal void PicksChanged() => OnPropertyChanged(nameof(PickState));

    // As the lines' own: the row's look asks every row for it.
    public bool IsPicked => false;

    internal void Show(string name, IReadOnlyList<StartLine> lines)
    {
        Lines = lines;
        (Name, Count) = (name, lines.Count);
        OnPropertyChanged("");
    }

    public string RowName => $"{Name}, {Count}";
    public string? RowHelp => Loc.Instance[IsExpanded ? "Start_GroupOpen" : "Start_GroupClosed"];
    public override string ToString() => RowName;
}

/// <summary>The rows of a table. A few that come or go do so one by one, so the list keeps its place; another order or many at once is one Reset.</summary>
public sealed class StartRows : ObservableCollection<ITableRow>
{
    /// <summary>So many single steps cost the list less than drawing it anew.</summary>
    private const int Few = 40;

    internal void Show(IReadOnlyList<ITableRow> rows)
    {
        if (Items.SequenceEqual(rows)) return;
        var after = new HashSet<ITableRow>(rows, ReferenceEqualityComparer.Instance);
        var before = new HashSet<ITableRow>(Items, ReferenceEqualityComparer.Instance);
        var goes = Items.Count(r => !after.Contains(r));
        var comes = rows.Count(r => !before.Contains(r));
        if (Items.Count == 0 || goes + comes > Few || !Items.Where(after.Contains).SequenceEqual(rows.Where(before.Contains)))
        {
            Items.Clear();
            foreach (var row in rows) Items.Add(row);
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            return;
        }
        for (var i = Items.Count - 1; i >= 0; i--)
            if (!after.Contains(Items[i])) RemoveAt(i);
        for (var i = 0; i < rows.Count; i++)
            if (i >= Items.Count || !ReferenceEquals(Items[i], rows[i])) Insert(i, rows[i]);
    }
}

/// <summary>
/// One table of the place Startup: the programs, the tasks, the services, the drivers, or the other places. It holds the
/// lines, the search, the filters with their numbers, the order, the ticks and the row whose details are open; what can be
/// done with a row or with several is in the other part of the class. The page reads the entries and hands them over
/// (<see cref="Show"/>).
/// </summary>
public sealed partial class StartTable : ObservableObject
{
    public const string All = "all", Running = "running", Automatic = "automatic", Others = "others", Unsigned = "unsigned", Off = "off", Look = "look", New = "new";

    private readonly IPageHost _owner;
    private readonly AppServices _services;
    private readonly IStartPage _page;

    internal StartTable(StartupTab tab, IPageHost owner, AppServices services, IStartPage page)
    {
        (Tab, _owner, _services, _page) = (tab, owner, services, page);
        Chips = new ChipRow([All, Running, Automatic, Others, Unsigned, Look, Off, New], Fill);
        _own = new StartGroup("windows", isExpanded: false);
        _others = new StartGroup("others", isExpanded: true);
        Sort.Changed += (_, _) => Fill();
        Picks.Changed += (_, _) => PicksChanged();
        if (page is INotifyPropertyChanged reading)
            reading.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IStartPage.IsLoading)) OnPropertyChanged(nameof(BusyText));
            };
        if (owner is INotifyPropertyChanged host)
            host.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IPageHost.SelectedItem)) OpenItem = Line((owner.SelectedItem as StartDetails)?.Line.Key);
            };
        NameChips();
    }

    /// <summary>Which of the tables this is.</summary>
    public StartupTab Tab { get; }

    /// <summary>What the list shows now: the lines, with headings while nothing is searched, filtered or sorted.</summary>
    public StartRows Rows { get; } = [];

    /// <summary>The list has headings now. Without them Ctrl+Down leaves it at once instead of building every row to look for one.</summary>
    [ObservableProperty] private bool _isGrouped;

    /// <summary>Every line of the table, in its own order.</summary>
    internal IReadOnlyList<StartLine> Lines { get; private set; } = [];

    /// <summary>The first group as it stands in the list without a search or filter: what the simple view shows.</summary>
    internal IEnumerable<StartLine> OwnLines => Lines.Where(l => !l.Row.IsWindows);

    public ChipRow Chips { get; }
    public TableSort Sort { get; } = new();
    public PickSet Picks { get; } = new();

    private readonly StartGroup _own, _others;

    private string _language = Loc.Instance.Language;

    [ObservableProperty] private string _search = "";

    partial void OnSearchChanged(string value) => Fill();

    /// <summary>The signatures are being read: what goes by them is not counted yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BusyText))]
    private bool _isChecking;

    /// <summary>What the page does with the list right now; null when it is complete.</summary>
    public string? BusyText => IsChecking ? Loc.Instance["Start_Checking"] : _page.IsLoading ? Loc.Instance["Start_Reading"] : null;

    /// <summary>The table has entries, but the search and the filter leave none.</summary>
    [ObservableProperty] private bool _noMatch;

    /// <summary>The page read its list and this table got nothing.</summary>
    [ObservableProperty] private bool _isEmpty;

    /// <summary>Windows measured the last start: the programs have an impact to show.</summary>
    [ObservableProperty] private bool _hasImpact;

    /// <summary>VirusTotal was asked about one of the files: what it said has a column.</summary>
    [ObservableProperty] private bool _hasVirusTotal;

    /// <summary>The rows that run this file have VirusTotal's answer now.</summary>
    internal void VirusTotalFound(string file)
    {
        var lines = Lines.Where(l => string.Equals(l.Row.File, file, StringComparison.OrdinalIgnoreCase)).ToList();
        if (lines.Count == 0) return;
        HasVirusTotal = true;
        foreach (var line in lines) line.Refresh();
        ShowDetailsAgain();
    }

    /// <summary>The line whose details are open: it is marked in the list.</summary>
    [ObservableProperty] private StartLine? _openItem;

    /// <summary>The rows changed: another list, another filter, or new words in the same one.</summary>
    internal event EventHandler? Filled;

    // ---- the words over the list ----

    /// <summary>The names of the columns in this table, by <see cref="StartColumn"/>.</summary>
    public IReadOnlyDictionary<string, string> Heads => Enum.GetValues<StartColumn>().ToDictionary(c => c.ToString(), c => Loc.Instance[HeadKey(c)]);

    private string HeadKey(StartColumn column) => (column, Tab) switch
    {
        (StartColumn.About, StartupTab.Advanced) => "Start_HeadRuns",
        (StartColumn.Place, StartupTab.Tasks) => "Start_HeadFolder",
        (StartColumn.Place, StartupTab.Services) => "Start_HeadService",
        (StartColumn.Place, StartupTab.Drivers) => "Start_HeadFile",
        (StartColumn.Start, StartupTab.SignIn) => "Start_HeadFrom",
        (StartColumn.Start, StartupTab.Tasks) => "Start_HeadWhen",
        _ => $"Start_Head{column}",
    };

    public string SearchHint => Loc.Instance[Tab switch
    {
        StartupTab.Tasks => "Task_Search",
        StartupTab.Services => "Svc_Search",
        _ => "Startup_Search",
    }];

    /// <summary>What a screen reader says for the list, and for its filters.</summary>
    public string ListName => StartupViewModel.TabName(Tab);

    private void NameChips()
    {
        var rows = Lines.Select(l => l.Row).ToList();
        var words = Search.Trim();
        var found = words.Length == 0 ? rows : [.. rows.Where(r => r.Matches(words))];
        _looksDiffer = rows.Any(r => r is { NeedsAttention: true, LacksSignature: false });
        void Show(string key, string name, bool known = true)
        {
            var count = found.Count(r => Passes(r, key));
            // A filter that would leave nothing goes, but not while somebody types: its number says 0 then.
            Chips.Show(key, Loc.Instance[name], known && rows.Count > 0 ? count : null, hideEmpty: known && count == 0 && !rows.Any(r => Passes(r, key)));
        }
        Show(All, "Start_All");
        Show(Running, "Start_Running");
        Show(Automatic, Tab == StartupTab.SignIn ? "Start_TurnedOn" : "Start_Automatic");
        Show(Others, "Start_Others", !IsChecking);
        Show(Unsigned, "Startup_TagUnsigned", !IsChecking);
        Show(Look, "Start_Look", !IsChecking);
        Show(Off, "Start_TurnedOff");
        Show(New, "Start_New");
    }

    /// <summary>Something else than a missing signature is a reason to look at a row: otherwise "Worth a look" is "Not signed" a second time.</summary>
    private bool _looksDiffer;

    private bool Passes(IStartRow row, string filter) => filter switch
    {
        Running => row.IsRunning == true,
        Automatic => row.IsAutomatic,
        // The rows of the group with that name: the chip counted one more, a driver of another maker that Windows brings along.
        // The programs have no such group: Microsoft's own, like OneDrive, stand among the others there.
        Others => Tab == StartupTab.SignIn ? row.IsFromOthers : !row.IsWindows,
        Unsigned => row.LacksSignature,
        Look => row.NeedsAttention && _looksDiffer,
        Off => row.IsTurnedOff,
        New => row.IsNew,
        _ => true,
    };

    // ---- the kinds of places ----

    /// <summary>The kinds of entries the table holds, after "All"; only the other places have more than one that means something.</summary>
    public ObservableCollection<FilterOption> Kinds { get; } = [];

    [ObservableProperty] private FilterOption? _selectedKind;

    private bool _namingKinds;

    partial void OnSelectedKindChanged(FilterOption? value)
    {
        if (!_namingKinds) Fill();
    }

    public bool HasKinds => Tab == StartupTab.Advanced;

    /// <summary>Built again after a read or a change of the language; the chosen kind stays.</summary>
    private void NameKinds()
    {
        if (!HasKinds) return;
        var chosen = SelectedKind?.Key ?? "";
        _namingKinds = true;
        try
        {
            Kinds.Clear();
            Kinds.Add(new FilterOption("", Loc.Instance["Startup_AllKinds"]));
            foreach (var (key, text) in Lines.Select(l => l.Row).OfType<StartupRow>().Select(r => (Key: r.Entry.Kind.ToString(), Text: r.KindText)).Distinct().OrderBy(k => k.Text, StringComparer.CurrentCultureIgnoreCase))
                Kinds.Add(new FilterOption(key, text));
            SelectedKind = Kinds.FirstOrDefault(k => k.Key == chosen) ?? Kinds[0];
        }
        finally
        {
            _namingKinds = false;
        }
    }

    // ---- the list ----

    /// <summary>
    /// The entries of a new read, or the same ones with more known about them. A line whose entry is still there stays; new
    /// ones are put in by name.
    /// </summary>
    /// <param name="keepOrder">The same entries in other words: every line keeps its place, also where its name is written another way now.</param>
    internal void Show(IEnumerable<IStartRow> rows, bool checking, bool keepOrder = false)
    {
        // Two entries can have one key (a value listed twice): each takes a line of its own.
        var old = Lines.GroupBy(l => l.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => new Queue<StartLine>(g), StringComparer.OrdinalIgnoreCase);
        var lines = rows.Select(row =>
        {
            if (!old.TryGetValue(row.Key, out var waiting) || !waiting.TryDequeue(out var line)) return new StartLine(this, row);
            line.Show(row);
            return line;
        }).ToList();
        if (keepOrder)
        {
            var places = Lines.Select((l, i) => (l, i)).ToDictionary(x => x.l, x => x.i);
            Lines = [.. lines.OrderBy(l => places.GetValueOrDefault(l, int.MaxValue))];
        }
        else Lines = [.. lines.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)];
        IsChecking = checking;
        IsEmpty = Lines.Count == 0;
        HasVirusTotal = Lines.Any(l => l.VirusTotal is not null);
        // Another language: the names of the columns and what stands in the bar are other ones, too.
        if (_language != Loc.Instance.Language) OnPropertyChanged("");
        _language = Loc.Instance.Language;
        Picks.KeepOnly(Lines.Select(l => l.Key));
        NameKinds();
        Fill();
        ShowDetailsAgain();
    }

    /// <summary>What a row says changed without a new read (a switch, a comparison): the numbers follow, and no row goes from under the pointer.</summary>
    internal void Refresh(bool fill = false)
    {
        foreach (var line in Lines) line.Refresh();
        if (fill) Fill();
        else
        {
            NameChips();
            Filled?.Invoke(this, EventArgs.Empty);
        }
        ShowDetailsAgain();
    }

    /// <summary>One line has another row behind it (its signature was read again).</summary>
    internal void Exchange(StartLine line, IStartRow row) => line.Show(row);

    internal StartLine? Line(string? key) => key is null ? null : Lines.FirstOrDefault(l => string.Equals(l.Key, key, StringComparison.OrdinalIgnoreCase));

    private void Fill()
    {
        NameChips();
        var words = Search.Trim();
        var kind = SelectedKind?.Key is { Length: > 0 } k ? k : null;
        var chosen = Lines.Where(l => Passes(l.Row, Chips.Key) && (kind is null || l.Row is StartupRow r && r.Entry.Kind.ToString() == kind) && (words.Length == 0 || l.Row.Matches(words))).ToList();
        List<ITableRow> rows = [];
        IsGrouped = Chips.Key == All && words.Length == 0 && Sort.Key is null && chosen.Any(l => l.Row.IsWindows) && chosen.Any(l => !l.Row.IsWindows);
        if (IsGrouped)
        {
            Add(_others, Tab == StartupTab.SignIn ? "Start_GroupPrograms" : "Start_GroupOthers", [.. chosen.Where(l => !l.Row.IsWindows)]);
            Add(_own, Tab == StartupTab.SignIn ? "Start_GroupWindows" : "Start_GroupMicrosoft", [.. chosen.Where(l => l.Row.IsWindows)]);
        }
        else rows.AddRange(Sort.Order(chosen, (l, key) => l.Row.SortValue(Enum.Parse<StartColumn>(key))));
        Rows.Show(rows);
        NoMatch = Lines.Count > 0 && rows.Count == 0;
        OnPropertyChanged(nameof(AllPickState));
        Filled?.Invoke(this, EventArgs.Empty);

        void Add(StartGroup group, string name, List<StartLine> lines)
        {
            group.Show(Loc.Instance[name], lines);
            rows.Add(group);
            if (group.IsExpanded) rows.AddRange(lines);
        }
    }

    /// <summary>Opens or closes a group.</summary>
    [RelayCommand]
    private void Group(object? row)
    {
        if (row is not StartGroup group) return;
        group.IsExpanded = !group.IsExpanded;
        Fill();
    }

    /// <summary>Everything again: no search, no filter, the list's own order.</summary>
    [RelayCommand]
    internal void ShowAll()
    {
        if (Kinds.Count > 0) SelectedKind = Kinds[0];
        Search = "";
        Chips.Key = All;
        Sort.Clear();
    }

    /// <summary>From the search over all pages: the entry by its name, whatever was chosen here before.</summary>
    internal void Reveal(string words)
    {
        ShowAll();
        Search = words;
    }

    // ---- the details ----

    /// <summary>Shows what is known about a row beside the list, with everything that can be done with it.</summary>
    [RelayCommand]
    private void Open(object? row)
    {
        if (row is not StartLine line) return;
        _owner.SelectedItem = new StartDetails(this, line);
        OpenItem = line;
    }

    /// <summary>After a new read: the open details say what is true now, and close when their entry is gone.</summary>
    private void ShowDetailsAgain()
    {
        if (_owner.SelectedItem is not StartDetails open || open.Table != this) return;
        if (Line(open.Line.Key) is not { } line) _owner.SelectedItem = null;
        else if (!open.IsCurrent(line)) _owner.SelectedItem = new StartDetails(this, line);
        OpenItem = Line((_owner.SelectedItem as StartDetails)?.Line.Key);
    }
}
