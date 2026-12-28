using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.App.Views;

namespace Optimizer.App.ViewModels;

/// <summary>A section in the row over the page.</summary>
public sealed record SectionItem(PlaceSection Section)
{
    public string Name { get; } = Section.Name;

    // What screen readers announce for the tab.
    public override string ToString() => Name;
}

/// <summary>
/// Where the window is and how much it shows. The open page and its tab (<see cref="CurrentPage"/>) stay the one truth: the
/// place and the section follow from them (<see cref="PlaceRegistry.At"/>), so every link and search result that opens a page
/// moves the navigation too. The view (simple or full) decides what the navigation offers, never what can be opened.
/// </summary>
public sealed partial class MainViewModel
{
    private bool? _fullViewForSession;

    /// <summary>
    /// The full view: every place and section, exact values, paths and package names, and the choice to allow risky changes.
    /// Off: the simple view, which shows what everybody needs and names what more there is.
    /// </summary>
    public bool FullView
    {
        get => _fullViewForSession ?? _settings.FullView;
        set
        {
            if (value == FullView) return;
            _fullViewForSession = null;
            _settings.FullView = value;
            _settings.Save();
            ViewChanged();
        }
    }

    public bool SimpleView
    {
        get => !FullView;
        set => FullView = !value;
    }

    /// <summary>The view chosen by a developer switch (--view) for this run; the saved setting stays as it is.</summary>
    internal void ShowFullViewForSession(bool on)
    {
        if (on == FullView) return;
        _fullViewForSession = on;
        ViewChanged();
    }

    /// <summary>From the lines that name what the simple view leaves out.</summary>
    [RelayCommand]
    private void ShowFullView() => FullView = true;

    private void ViewChanged()
    {
        OnPropertyChanged(nameof(FullView));
        OnPropertyChanged(nameof(SimpleView));
        OnPaneChanged();
        ShowChangesTexts();
        OnPropertyChanged(nameof(ShowsReapply));
        _tableWanted = false;
        TweakTableChanged();
        Changes.ViewChanged();
        Tools.ViewSwitched();
        Games.ViewSwitched();
        // Risky changes are offered in the full view only.
        if (AllowRisky)
        {
            OnPropertyChanged(nameof(ExpertMode));
            Rebuild();
        }
        // The rows of the Overview have everyday words in one view and exact names in the other.
        else RebuildFindings();
        OnPropertyChanged(nameof(ShowsChecks));
        OnPropertyChanged(nameof(HeadlineShown));
        ShowSections();
    }

    // ---- the open place ----

    /// <summary>The tab of the open page; 0 for a page without tabs.</summary>
    private int CurrentTab => PageRegistry.Of(CurrentPage).Tabs?.Get(this) ?? 0;

    private (PlaceInfo Place, PlaceSection Section)? _at;

    /// <summary>The place in the navigation that is open.</summary>
    public PlaceInfo CurrentPlace => (_at ??= PlaceRegistry.At(CurrentPage, CurrentTab)).Place;

    public string PlaceTitle => CurrentPlace.Name;

    public string OpenName => PlaceRegistry.NameOf((CurrentPlace, CurrentSection));

    /// <summary>The part of it that is open.</summary>
    public PlaceSection CurrentSection => (_at ??= PlaceRegistry.At(CurrentPage, CurrentTab)).Section;

    /// <summary>The line under the title of a page that has one per tab, and what its info button adds.</summary>
    public string? SectionHint => CurrentSection.HintKey is { } key ? Loc.Instance[key] : null;

    public string? SectionHintMore => CurrentSection.HintMoreKey is { } key ? Loc.Instance[key] : null;

    /// <summary>
    /// The sections of the open place in this view, and the open one also when it belongs to the full view. A place that is
    /// itself part of the full view shows all of them: whoever a link brought there finds the rest beside it.
    /// </summary>
    public IReadOnlyList<SectionItem> Sections { get; private set; } = [];

    public SectionItem? SelectedSection => Sections.FirstOrDefault(s => s.Section == CurrentSection);

    /// <summary>More than one section: the place's name and the row of sections stand over the page, whose own title does not show.</summary>
    public bool ShowsSections => Sections.Count > 1;

    /// <summary>Opened from the search or a link in the simple view, though it belongs to the full one.</summary>
    public bool IsBeyondView => !Shows(CurrentSection) || CurrentPage == Page.Tweaks && CanCloseTweakTable;

    /// <summary>What the open place has more in the full view ("Drivers, Windows features"), or null.</summary>
    public string? MoreInFullView
    {
        get
        {
            if (FullView || IsBeyondView) return null;
            // With the number of what it leaves out, once the list is read.
            if (CurrentPage == Page.Startup && Startup.MoreText is { } rest) return rest;
            var more = string.Join(", ", CurrentPlace.Sections.Where(s => !Shows(s)).Select(s => s.Name));
            if (CurrentPage == Page.Tweaks) return Profile is null ? null : Loc.Instance.Format("TweakSet_MoreInFull", TweaksOfThisPc, more);
            return more.Length == 0 ? null : Loc.Instance.Format("View_MoreHere", more);
        }
    }

    private bool Shows(PlaceSection section) => FullView || section.Level == ViewLevel.Simple;

    /// <summary>Whether the navigation has this place now. The simple view leaves Games out where nobody plays: another goal is chosen and the scan found no game.</summary>
    public bool Shows(PlaceInfo place) => FullView
        || place.Level == ViewLevel.Simple && (place.Id != Place.Games || _state.Usage.Goal == "gaming" || Profile?.Software?.Games is { Count: > 0 });

    /// <summary>The places of the navigation in this view, from top to bottom; also the open one, which a link or a search can lead to from every view.</summary>
    public IReadOnlyList<PlaceInfo> ShownPlaces => [.. PlaceRegistry.All.Where(p => Shows(p) || p == CurrentPlace)];

    /// <summary>What the Changes page is for: who wants to undo something is told that they can, the full view names the values.</summary>
    public string ChangesHint => Loc.Instance[FullView ? "Changes_Hint" : "Changes_HintPlain"];

    /// <summary>What the backup is; how its files lie on the drive only in the full view.</summary>
    public string BackupsHint => Loc.Instance[FullView ? "Changes_BackupsText" : "Changes_BackupsPlain"];
    public string NewAccountsHint => Loc.Instance[FullView ? "NewUsers_Text" : "NewUsers_TextPlain"];

    /// <summary>After a switch of the view or the language.</summary>
    private void ShowChangesTexts()
    {
        OnPropertyChanged(nameof(ChangesHint));
        OnPropertyChanged(nameof(BackupsHint));
        OnPropertyChanged(nameof(NewAccountsHint));
    }

    /// <summary>The section each place was left at, for this session.</summary>
    private readonly Dictionary<Place, PlaceSection> _lastSections = [];

    /// <summary>From the navigation: the place at the section it was left at, or its first one in this view.</summary>
    public void OpenPlace(Place id)
    {
        var place = PlaceRegistry.Of(id);
        if (place == CurrentPlace) return;
        if (id == Place.Tweaks) LeaveNotForThisPc();
        OpenSection(_lastSections.TryGetValue(id, out var last) && Shows(last) ? last : place.Sections.FirstOrDefault(Shows) ?? place.Sections[0]);
    }

    /// <summary>Another section is open (not: the same one in another view or language).</summary>
    internal event EventHandler? SectionOpened;

    public void OpenSection(PlaceSection section)
    {
        // The tab first: until the page is open it moves nothing, so one step is one change.
        if (section.Tab is { } tab) PageRegistry.Of(section.Page).Tabs!.Set(this, tab);
        CurrentPage = section.Page;
    }

    /// <summary>The tabs of the pages are properties of this class, or of the page's own view model: either way a new tab can be another section.</summary>
    private void WatchTabs()
    {
        ShowSections();
        WatchStartTables();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ServicesTab) or nameof(DebloatTab) or nameof(AppsTab) or nameof(ToolsTab) or nameof(GamesTab) or nameof(HealthTab)) Moved();
        };
        Startup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartupViewModel.SelectedTab)) Moved();
            else if (e.PropertyName == nameof(StartupViewModel.MoreText)) OnPropertyChanged(nameof(MoreInFullView));
        };
    }

    /// <summary>The page or its tab changed: the place, the section and the way back follow.</summary>
    private void Moved()
    {
        var now = PlaceRegistry.At(CurrentPage, CurrentTab);
        var before = _at;
        _at = now;
        if (before is { } was)
        {
            if (was.Section == now.Section) return;
            if (now.Section.Page != Page.Tweaks) WantTweakTable(false);
            _lastSections[was.Place.Id] = was.Section;
            if (!_goingBack)
            {
                _way.Add(was.Section);
                if (_way.Count > 50) _way.RemoveAt(0);
            }
            // The details belong to a row of the section that was left.
            if (was.Section.Page == now.Section.Page) SelectedItem = null;
        }
        _lastSections[now.Place.Id] = now.Section;
        ShowSections();
        GoBackCommand.NotifyCanExecuteChanged();
        SectionOpened?.Invoke(this, EventArgs.Empty);
    }

    private void ShowSections()
    {
        // The same list stays the same: a new one would build the row again and take the keyboard focus from the tab in use.
        var sections = CurrentPlace.Sections.Where(s => Shows(s) || s == CurrentSection || CurrentPlace.Level == ViewLevel.Full).Select(s => new SectionItem(s)).ToList();
        if (!sections.SequenceEqual(Sections))
        {
            Sections = sections;
            OnPropertyChanged(nameof(Sections));
        }
        foreach (var name in new[] { nameof(CurrentPlace), nameof(PlaceTitle), nameof(CurrentSection), nameof(SectionHint), nameof(SectionHintMore), nameof(SelectedSection), nameof(ShowsSections), nameof(IsBeyondView), nameof(MoreInFullView), nameof(ShownPlaces) })
            OnPropertyChanged(name);
    }

    // ---- the way back ----

    /// <summary>The sections that were open before, the last one at the end.</summary>
    private readonly List<PlaceSection> _way = [];

    private bool _goingBack;

    private bool CanGoBack() => _way.Count > 0 || LeavesList;

    /// <summary>A symptom's list that was opened from its tile: the first step back is to the tiles.</summary>
    private bool LeavesList => CurrentPage == Page.Symptoms && Symptoms.FromTile;

    /// <summary>Alt+Left, the back button of the mouse and the one in the title bar: the section that was open before.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack()
    {
        if (LeavesList)
        {
            Symptoms.Close();
            return;
        }
        var to = _way[^1];
        _way.RemoveAt(_way.Count - 1);
        _goingBack = true;
        try
        {
            OpenSection(to);
        }
        finally
        {
            _goingBack = false;
        }
        GoBackCommand.NotifyCanExecuteChanged();
    }
}
