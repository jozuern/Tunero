using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Search;

namespace Optimizer.App.ViewModels;

/// <summary>One line in the search results: what it is, a line about it, and where it is.</summary>
/// <param name="LiveSnippet">For a check: its summary for this PC's result (the index holds the text for a problem).</param>
public sealed record SearchResultItem(SearchResult Result, string Where, string? LiveSnippet = null, string? LiveTitle = null)
{
    /// <summary>What kind of thing it is, at a glance: a tweak, a check, a program, a service, a tool; a page has its icon of the navigation.</summary>
    public Wpf.Ui.Controls.SymbolRegular Icon => Result.Kind switch
    {
        SearchKind.Tweak => Wpf.Ui.Controls.SymbolRegular.Wrench20,
        SearchKind.Finding => Wpf.Ui.Controls.SymbolRegular.CheckmarkCircle20,
        SearchKind.DebloatApp or SearchKind.InstalledProgram or SearchKind.AppInstall => Wpf.Ui.Controls.SymbolRegular.Apps20,
        SearchKind.Service or SearchKind.ScheduledTask => Wpf.Ui.Controls.SymbolRegular.Server20,
        SearchKind.StartupEntry => Wpf.Ui.Controls.SymbolRegular.Rocket20,
        SearchKind.Tool => Wpf.Ui.Controls.SymbolRegular.Toolbox20,
        SearchKind.Setting => Wpf.Ui.Controls.SymbolRegular.Settings20,
        SearchKind.NotIncluded => Wpf.Ui.Controls.SymbolRegular.Info20,
        SearchKind.Symptom => Wpf.Ui.Controls.SymbolRegular.QuestionCircle20,
        SearchKind.Page when SearchIndex.PlaceOf(Result.Page, Result.ItemId) is { } at => at.Place.Icon,
        SearchKind.Game => Wpf.Ui.Controls.SymbolRegular.Games20,
        SearchKind.WindowsSetting => Wpf.Ui.Controls.SymbolRegular.Open20,
        _ => Wpf.Ui.Controls.SymbolRegular.Search20,
    };

    public string Title => LiveTitle ?? Result.Title;

    /// <summary>
    /// The line under the title, or null when it would only repeat the title: a service without a description shows its
    /// service name, which is often the title without spaces ("GameInputRedistService" under "GameInput Redist Service").
    /// </summary>
    public string? Snippet => (LiveSnippet ?? Result.Snippet) is { } s && !string.IsNullOrWhiteSpace(s) && Plain(s) != Plain(Title) ? s : null;

    /// <summary>What the app leaves out: its reason is the answer, so it shows whole and not only its first lines.</summary>
    public bool IsReason => Result.Kind == SearchKind.NotIncluded;

    /// <summary>Without case, spaces, hyphens and underscores.</summary>
    private static string Plain(string s) =>
        new(s.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '_' or '\u2010' or '\u2011')).Select(char.ToLowerInvariant).ToArray());

    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Title}, {Where}";
}

/// <summary>
/// Search across the app (Ctrl+F): its pages, tweaks, findings, the lists the pages loaded, tools and settings, pages of
/// Windows Settings, and popular tweaks the app leaves out with the reason. Opening a result goes to its page and shows
/// the item there. What somebody types stays in this process: it is not saved or logged.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The tab each page with tabs shows (bound to the page's tab control), so a search result can pick one.</summary>
    [ObservableProperty] private int _servicesTab;
    [ObservableProperty] private int _debloatTab;
    [ObservableProperty] private int _appsTab;
    [ObservableProperty] private int _toolsTab;
    [ObservableProperty] private int _gamesTab;
    [ObservableProperty] private int _changesTab;

    partial void OnChangesTabChanged(int value) => Changes.History.Reread();

    [ObservableProperty] private string _globalSearch = "";
    [ObservableProperty] private bool _searchResultsOpen;

    public ObservableCollection<SearchResultItem> SearchResults { get; } = [];

    /// <summary>Shown when nothing matches, so an empty list does not look like a search that did not run.</summary>
    [ObservableProperty] private bool _searchEmpty;

    /// <summary>The line above results that are not what was typed ("No exact match. Closest results:"); null when they are.</summary>
    [ObservableProperty] private string? _searchNote;

    /// <summary>What to say when there is nothing to show.</summary>
    [ObservableProperty] private string _searchEmptyText = "";

    private int _searchGeneration;

    /// <summary>The search for the current text: once it is done, <see cref="SearchResults"/> belong to that text.</summary>
    public Task SearchDone { get; private set; } = Task.CompletedTask;

    partial void OnGlobalSearchChanged(string value) => (SearchDone = SearchAsync(value)).Forget("search");

    private async Task SearchAsync(string query)
    {
        var generation = ++_searchGeneration;
        var q = query.Trim();
        if (q.Length < 2)
        {
            SearchResults.Clear();
            SearchResultsOpen = false;
            SearchEmpty = false;
            return;
        }
        // The first search builds the index for the UI language: off the UI thread.
        var answer = await Task.Run(() => _services.Search.Find(q, 20));
        if (generation != _searchGeneration) return; // a newer query is on its way
        SearchResults.Clear();
        foreach (var r in answer.Results) SearchResults.Add(new SearchResultItem(r, WhereText(r), LiveSnippet(r), LiveTitle(r)));
        SearchEmpty = SearchResults.Count == 0;
        SearchEmptyText = Loc.Instance[answer.Match == SearchMatch.UnknownRegistryValue ? "Search_NoSuchValue" : "Search_Empty"];
        SearchNote = answer.Match switch
        {
            SearchMatch.Closest => Loc.Instance["Search_Closest"],
            SearchMatch.SameRegistryKey => Loc.Instance["Search_SameKey"],
            _ => null,
        };
        SearchResultsOpen = true;
        AnnounceSearch();
    }

    /// <summary>The results of the last search once more: the same words typed again start no new one. Nothing before the first and for a text too short.</summary>
    internal void ShowSearchAgain(string text)
    {
        if (SearchResultsOpen || text != GlobalSearch || text.Trim().Length < 2 || SearchResults.Count == 0 && !SearchEmpty) return;
        SearchResultsOpen = true;
        AnnounceSearch();
    }

    /// <summary>The list opens beside the box without taking the focus: say that it is there and how to reach it.</summary>
    private void AnnounceSearch() =>
        _system.Say(SearchEmpty ? SearchEmptyText : string.Join(' ', new[] { SearchNote, Loc.Instance.Format("Search_Announce", SearchResults.Count) }.OfType<string>()));

    /// <summary>
    /// A check that the scan evaluated: its summary for the result on this PC ("All required features are on" for a passed
    /// check, not the problem text the index holds), or null to keep the index's line.
    /// </summary>
    private string? LiveSnippet(SearchResult r)
    {
        if (Evaluated(r) is not { } finding) return null;
        return Optimizer.Core.Docs.DocStore.GetOrEnglish(finding.Id, Loc.Instance.Language) is { } page
               && Optimizer.Core.Docs.DocStore.Summary(page, finding, _state.Usage.Goal) is { Length: > 0 } summary
            ? DateText.Regional(string.Join(' ', summary.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
            : null;
    }

    /// <summary>The title its result has on this PC, for the same reason: the index has the one of the problem.</summary>
    private string? LiveTitle(SearchResult r) => Evaluated(r) is { } finding ? FindingItemViewModel.TitleOf(finding, Loc.Instance.Language) : null;

    private Optimizer.Core.Findings.Finding? Evaluated(SearchResult r) =>
        r.Kind == SearchKind.Finding ? _state.ProfiledFindings.FirstOrDefault(f => f.Id == r.ItemId) : null;

    /// <summary>"Windows tweaks", "Startup, Services" or "Not included in Tunero": where it is, by the names of the navigation; "Page" for the place itself.</summary>
    private static string WhereText(SearchResult r) => r.Kind switch
    {
        SearchKind.NotIncluded => Loc.Instance["Search_NotIncluded"],
        SearchKind.WindowsSetting => Loc.Instance["Search_WindowsSettings"],
        SearchKind.Page when TweakGroupOf(r) is null && Views.PlaceRegistry.All.Any(p => p.NameKey == r.ItemId) => Loc.Instance["Search_Page"],
        _ => SearchIndex.PlaceOf(r.Page, r.ItemId, r.Kind) is { } at ? r.Kind == SearchKind.Page ? at.Place.Name : Views.PlaceRegistry.NameOf(at) : r.Page,
    };

    /// <summary>The group of the Tweaks page a result stands for: its title key holds the group's name.</summary>
    private static string? TweakGroupOf(SearchResult r) =>
        r.Kind == SearchKind.Page && r.ItemId is { } key && key.StartsWith(TweakSection, StringComparison.Ordinal) ? key[TweakSection.Length..].ToLowerInvariant() : null;

    private const string TweakSection = "Tweaks_Section";

    /// <summary>
    /// Why the card of a result is not on its page: its part is missing in this PC, or only the full view has it. Null when it
    /// is there, and before the first scan. The NVIDIA settings of all games have such a line on their own page.
    /// </summary>
    private string? MissingHere(SearchResult r) => r.Kind is not (SearchKind.Tool or SearchKind.Setting) ? null : r.ItemId switch
    {
        "Settings_Expert" when !FullView => Loc.Instance["Search_RiskyNeedsFull"],
        "Startup_SaveSnapshot" when !FullView => Loc.Instance["Search_SnapshotNeedsFull"],
        "Health_Battery" when Profile is { IsLaptop: false } => Loc.Instance["Search_NoBatteryHere"],
        "Quick_BiosRestart" when Tools.Bios.IsUefi == false => $"{Loc.Instance["Search_NoBiosRestartHere"]} {Tools.Bios.OpenKey}".Trim(),
        "Games_Profile" when GamesViewModel.NvidiaCards(Profile?.Gpus).NoNvidia => Loc.Instance["Net_NoNvidiaText"],
        _ => null,
    };

    /// <summary>Goes to the result's page and shows the item: selected in the details pane, or filtered in the page's list.</summary>
    [RelayCommand]
    private void OpenSearchResult(SearchResultItem? item)
    {
        if (item?.Result is not { } r) return;
        SearchResultsOpen = false;
        if (r.Kind == SearchKind.NotIncluded)
        {
            // Not in the app: the reason is the answer, beside the page that is open.
            SelectedItem = LeftOutDetails.Of(r.ItemId);
            return;
        }
        if (r.Kind == SearchKind.WindowsSetting)
        {
            // Only opens the page of Windows Settings, as the signed-in user; Tunero changes nothing there.
            if (r.Url is { } address && !_system.Launch.OpenAsUser(address, null, _services.Elevation))
                ShowResult(Loc.Instance["Tweak_SettingsNotOpened"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            return;
        }
        if (Views.PageRegistry.Named(r.Page) is not { Id: var page, Tabs: var tabs }) return;
        if (MissingHere(r) is { } why)
        {
            ShowResult(why);
            return;
        }
        switch (r.Kind)
        {
            case SearchKind.Tweak when page == Page.Tweaks && _state.Profiled.Any(p => p.Tweak.Id == r.ItemId):
                // The search filter opens the groups and shows the tweak even outside the profile.
                RevealTweak(r.ItemId);
                return;
            case SearchKind.Finding:
                OpenFinding(page, r.ItemId);
                return;
            case SearchKind.Symptom:
                OpenSymptoms(r.ItemId);
                return;
            case SearchKind.Page when TweakGroupOf(r) is { } group:
                RevealTweakGroup(group);
                return;
            case SearchKind.Page when Views.PlaceRegistry.Section(r.ItemId) is { } section:
                OpenSection(section);
                PlaceWanted?.Invoke(this, null);
                return;
            case SearchKind.Setting when r.ItemId?.StartsWith(SearchIndex.ProfileKey, StringComparison.Ordinal) == true:
                // The picker takes the focus; choosing stays with the user.
                OpenOverview();
                return;
            case SearchKind.Game:
                GamesTab = GamesViewModel.TabGames;
                CurrentPage = page;
                Games.RevealAsync(r.ItemId).Forget("search");
                PlaceWanted?.Invoke(this, r);
                return;
            case SearchKind.Service:
                ServicesTab = ServicesViewModel.TabServices;
                ServicesPage.ServiceTable.Reveal(r.ItemId ?? r.Title);
                break;
            case SearchKind.ScheduledTask:
                ServicesTab = ServicesViewModel.TabTasks;
                ServicesPage.TaskTable.Reveal(r.ItemId ?? r.Title);
                break;
            case SearchKind.StartupEntry:
                Startup.Reveal(r.ItemId ?? r.Title);
                break;
            case SearchKind.InstalledProgram:
                DebloatTab = 1;
                Programs.ProgramSearch = r.Title;
                break;
            case SearchKind.DebloatApp:
                DebloatTab = 0;
                break;
            case SearchKind.AppInstall:
                AppsTab = 0;
                Apps.AppCategory = "";
                Apps.WingetQuery = r.Title;
                break;
            case SearchKind.Tool when page == Page.Overview && r.ItemId == "Advisor_Title":
                ShowOwnSteps();
                return;
            default:
                // A tool or setting: the tab that holds it (the item id is its title's string key).
                if (tabs?.TabOf(r.ItemId ?? "") is { } tab) tabs.Set(this, tab);
                if (page == Page.Tools) Tools.Reveal(r.ItemId);
                break;
        }
        CurrentPage = page;
        // The page itself: its title. Anything else: the card or row with this name.
        PlaceWanted?.Invoke(this, r.Kind == SearchKind.Page ? null : r);
    }

    /// <summary>A search result leads to a card or row of the page just opened: its title is on it, or its key (<see cref="Views.SearchPlace"/>); null: the page as a whole. The window brings it into view and gives it the focus.</summary>
    public event EventHandler<SearchResult?>? PlaceWanted;

    /// <summary>
    /// A check from the search, where its result shows (<see cref="ScanState.PlaceOf"/>). Only a passed check needs the
    /// list of them, chosen as over the lists. A check the profile hides opens in the details pane only, as a tweak the
    /// Expert filter hides does, and so does one that is not for this hardware. The index lists every check, also those
    /// without a result on this PC (a battery check on a desktop): the result bar says so instead of opening an empty page.
    /// </summary>
    private void OpenFinding(Page page, string? id)
    {
        if (id is null) return;
        FindingItemViewModel? Listed() => Findings.Concat(Checks).Append(GameAccess).FirstOrDefault(f => f?.Finding.Id == id);
        // Before the first scan there is no result to show yet: the page, which says that the scan is running.
        var place = Profile is null ? FindingPlace.Listed : _state.PlaceOf(id);
        switch (place)
        {
            case FindingPlace.Ignored:
                CurrentPage = Page.Overview;
                ShowIgnored = true;
                SelectedItem = IgnoredItems.FirstOrDefault(f => f.Finding.Id == id);
                break;
            case FindingPlace.Passed:
                CurrentPage = page;
                ShowChecks(Core.Findings.CheckResult.Passed);
                SelectedItem = Listed() ?? PassedResult(id);
                break;
            case FindingPlace.NotForThisPc:
                CurrentPage = page;
                SelectedItem = ResultRow(_state.ProfiledFindings.First(f => f.Id == id));
                break;
            case FindingPlace.HiddenByProfile:
                CurrentPage = page;
                SelectedItem = HiddenByProfile(_state, f => f.Id == id);
                break;
            case FindingPlace.NoResult:
                ShowResult(Loc.Instance["Search_NoResultHere"]);
                break;
            default:
                CurrentPage = page;
                SelectedItem = Listed();
                break;
        }
    }

    /// <summary>The result of a check that is in no list, such as a passed one (also used by the --select developer switch).</summary>
    internal FindingItemViewModel? PassedResult(string id) => _state.ProfiledFindings.FirstOrDefault(f => f.Id == id) is { } passed ? ResultRow(passed) : null;

    /// <summary>The DDU card: Restart to Advanced startup is a repair on Tools.</summary>
    [RelayCommand]
    private void OpenToolsFixes()
    {
        ToolsTab = ToolsViewModel.TabFixes;
        CurrentPage = Page.Tools;
    }

    /// <summary>Tools, tab Network: the other network settings are tweaks, in the Network group of the Tweaks page.</summary>
    [RelayCommand]
    private void OpenTweaksNetwork() => RevealTweakGroup("network");

    /// <summary>Games, tab Graphics driver: Windows' own graphics settings are tweaks, in the Performance group of the Tweaks page.</summary>
    [RelayCommand]
    private void OpenTweaksGraphics() => RevealTweakGroup("performance");

    /// <summary>The power plan page names the active plan; the ones to choose from are tweaks, which the search on the Tweaks page lists together.</summary>
    private void OpenPlanTweaks()
    {
        ShowTweaksUnfiltered(TweakView.All, Loc.Instance["PowerPlan_PlansSearch"]);
        OpenTweakTable();
    }

    /// <summary>A change by its id: a tweak where it can be undone, a fix or anything else on the Changes page.</summary>
    private void ShowChange(string id)
    {
        if (_services.Catalog.Get(id) is { Hidden: false }) RevealTweak(id);
        else CurrentPage = Page.Changes;
    }

    /// <summary>The other way: the driver's settings per game are in the rows of the Games page.</summary>
    [RelayCommand]
    private void OpenGameProfiles()
    {
        GamesTab = GamesViewModel.TabGames;
        CurrentPage = Page.Games;
    }

    /// <summary>
    /// A link that names a page (a tile of the Overview, "Related settings"): its first section. Without that it led to the one
    /// that was open last, "Programs that start" to the drivers.
    /// </summary>
    [RelayCommand]
    private void OpenPage(Page page) => OpenSection(Views.PlaceRegistry.At(page).Section);

    /// <summary>F5: reads the current page again (pages that load their own lists), else scans the PC again.</summary>
    [RelayCommand]
    private void Refresh()
    {
        var reload = Views.PageRegistry.Of(CurrentPage).Reload?.Invoke(this);
        if (reload is not null) reload.Execute(null);
        else if (ScanCommand.CanExecute(null)) ScanCommand.Execute(null);
    }
}
