using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Docs;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>Main window: Fluent title bar, NavigationView rail, pages, details pane.</summary>
public partial class MainWindow : FluentWindow, IServiceProvider
{
    private readonly MainViewModel _vm;
    private readonly Dictionary<Type, FrameworkElement> _pages = [];

    /// <summary>What stands right of the navigation: the open place, its sections and the page.</summary>
    internal PageFrame Area { get; } = new();

    /// <summary>Chosen in the navigation or in the row of sections: the focus stays there.</summary>
    private bool _choosing;

    /// <summary>Closing waits for a stopped install media build to clean up.</summary>
    private bool _closingAfterBuild;

    static MainWindow() => MenuButtonClick.Register();

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        Area.DataContext = vm;
        // The result of the last action lies over the end of the page: above the bars that stand there, not on them.
        ResultPane.RenderTransform = _resultLift;
        ResultPane.IsVisibleChanged += (_, e) =>
        {
            Body.LayoutUpdated -= LiftResult;
            if (e.NewValue is true) Body.LayoutUpdated += LiftResult;
        };
        AddHandler(ActionBar.ShownEvent, (RoutedEventHandler)((_, e) => _actionBar = e.OriginalSource as ActionBar));
        Area.SectionChosen += (_, section) => Choose(() => vm.OpenSection(section));
        BuildNavigation();
        // Left open over midnight, "Last scan today" would be wrong when the user comes back.
        Activated += (_, _) => vm.ShowLastScan();
        vm.SectionOpened += (_, _) =>
        {
            ShowOpenPage();
            if (!_choosing) LandAsync().Forget("focus");
        };
        // The screen is the one the window opens on, which need not be the primary one.
        SourceInitialized += (_, _) => ScreenWorkArea.Fit(this, ScreenWorkArea.Of(this));
        Loaded += (_, _) =>
        {
            Nav.ReplaceContent(Area, vm);
            ShowOpenPage();
        };
        // Coming back from Windows Settings, where many problems are solved, the results are read again. A dialog of this
        // window is no other place: an answer to it is no return.
        Deactivated += (_, _) =>
        {
            if (OwnedWindows.Count == 0) vm.WindowLeft();
        };
        Activated += (_, _) => vm.WindowReturned();
        // The title bar lays out its parts after the window: center the search box once that is done.
        Loaded += (_, _) => Dispatcher.BeginInvoke(CenterSearchBox, System.Windows.Threading.DispatcherPriority.Loaded);
        Loaded += (_, _) => SetTitleBarIcon(System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
        Loaded += (_, _) => IconButtonNames.Apply(this);
        Loaded += (_, _) => Dispatcher.BeginInvoke(NavTabStops, System.Windows.Threading.DispatcherPriority.Loaded);
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => _showOpenPage = NavScroll.Follow(Nav, OpenPlaceItem), System.Windows.Threading.DispatcherPriority.Loaded);
        // A rebuild (after every change and scan) creates new rows: the keyboard focus goes back to the same row.
        // The switch of a change is off until then, so its place counts and not what is around it.
        vm.Rebuilding += (_, _) => _rebuildFocus = RowFocus.Capture(Nav, Place);
        vm.Rebuilt += (_, _) =>
        {
            if (_rebuildFocus is not { } mark) return;
            _rebuildFocus = null;
            Dispatcher.BeginInvoke(() =>
            {
                if (Keyboard.FocusedElement is not FrameworkElement { IsVisible: true } now || now.DataContext is null || IsLeftOver(now)) RowFocus.Restore(Nav, mark);
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        };
        DpiChanged += (_, e) => SetTitleBarIcon(e.NewDpi.DpiScaleX);
        vm.PropertyChanged += OnViewModelChanged;
        vm.StepsWanted += (_, _) => ShowStepsIfWanted();
        SizeChanged += (_, _) =>
        {
            FitPanes();
            CenterSearchBox();
        };
        ApplyTextScale();
        TextScale.Changed += ApplyTextScale;
        Closed += (_, _) => TextScale.Changed -= ApplyTextScale;
        Closed += (_, _) => vm.WindowClosed();
        // Closing ends the process, and with it the threads of a change in progress: a batch, an undo, a winget run or
        // an app removal would stop halfway. The window stays open until the change has finished.
        Closing += async (_, e) =>
        {
            // An install media build can stop safely: asked first, it stops and cleans up (unmount, work folder), then the
            // window closes.
            if (vm.InstallMedia.IsBuilding)
            {
                e.Cancel = true;
                if (_closingAfterBuild) return;
                if (MessageWindow.Show(this, Loc.Instance["Media_CloseTitle"], Loc.Instance["Media_CloseText"], Loc.Instance["Confirm_Cancel"], Loc.Instance["Media_CloseStop"]) != 1)
                    return;
                _closingAfterBuild = true;
                try
                {
                    // Out of the Closing event first: a build that ended while the question was open leaves nothing to wait
                    // for, and Close below would run inside the event, which WPF answers with an exception.
                    await System.Windows.Threading.Dispatcher.Yield();
                    await vm.InstallMedia.StopAndWaitAsync();
                }
                finally
                {
                    _closingAfterBuild = false;
                }
                if (!ChangeGate.Instance.Busy) Close();
                return;
            }
            if (!ChangeGate.Instance.Busy) return;
            e.Cancel = true;
            vm.ShowResult(Loc.Instance["Close_WhileBusy"], InfoBarSeverity.Warning);
        };
        // The mouse's back button, before the navigation control takes it for itself.
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.XButton1 || !vm.GoBackCommand.CanExecute(null) || vm.SetupShown) return;
            vm.GoBackCommand.Execute(null);
            e.Handled = true;
        };
        PreviewKeyDown += (_, e) =>
        {
            // The setup screen covers the pages: no search and no scan under it (Install would then wait for the scan).
            if (vm.SetupShown && e.Key != Key.Tab) return;
            // Ctrl+F searches the whole app; F5 reads the page or the PC again.
            if (e.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.F5)
            {
                vm.RefreshCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Tab) e.Handled = TabFromPlace(Keyboard.Modifiers);
            // Alt+Left comes as a system key.
            else if (e is { Key: Key.System, SystemKey: Key.Left } && Keyboard.Modifiers == ModifierKeys.Alt || e.Key == Key.BrowserBack)
            {
                GoBack();
                e.Handled = true;
            }
            // F6 goes round the parts of the window, as in Windows apps with panes; Ctrl+Down goes from section to section.
            else if (MoveByKey(e.Key, Keyboard.Modifiers)) e.Handled = true;
        };
        SetUpKeyboard();
        ReopenResults();
        // Escape closes the details pane, but only once no control used the key: bubbling, so an open drop-down (a filter
        // of the page) closes its list first and the explanation being read stays. The search box clears itself.
        KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && !e.Handled && !vm.SearchResultsOpen) vm.SelectedItem = null;
        };
    }

    /// <summary>The lines between the items, which show in the full view.</summary>
    private readonly List<(FrameworkElement Line, bool Footer)> _lines = [];

    /// <summary>
    /// The navigation from <see cref="PlaceRegistry"/>, in its order. An item has no page type of its own: several places can
    /// share a page (Tools), so a click opens the place through the view model, and the open one is marked here
    /// (<see cref="ShowOpenPage"/>).
    /// </summary>
    private void BuildNavigation()
    {
        foreach (var place in PlaceRegistry.All)
        {
            if (place.LineBefore)
            {
                var line = new NavigationViewItemSeparator { Style = (Style)FindResource("NavLine") };
                _lines.Add((line, place.Footer));
                (place.Footer ? Nav.FooterMenuItems : Nav.MenuItems).Add(line);
            }
            var item = NavItem.For(place);
            item.Click += (_, _) => OpenFromNavigation(place);
            (place.Footer ? Nav.FooterMenuItems : Nav.MenuItems).Add(item);
        }
        ShowPlaces();
    }

    private void OpenFromNavigation(PlaceInfo place)
    {
        // A click on the open place leads back to its top.
        if (_vm.CurrentPlace == place) Area.ScrollToTop();
        else Choose(() => _vm.OpenPlace(place.Id));
    }

    private void Choose(Action open)
    {
        _choosing = true;
        try
        {
            open();
        }
        finally
        {
            _choosing = false;
        }
    }

    /// <summary>The places of the view that is on; the room this leaves is measured again.</summary>
    private void ShowPlaces()
    {
        var shown = _vm.ShownPlaces;
        foreach (var item in PlaceItems) item.Visibility = shown.Contains(item.Place) ? Visibility.Visible : Visibility.Collapsed;
        FitHeight();
    }

    private readonly TranslateTransform _resultLift = new();

    /// <summary>The bar for ticked rows that came up last; it may be on a page that is not open.</summary>
    private ActionBar? _actionBar;

    /// <summary>After each layout while a result shows: above the bar about a run, and 8 px above the bar for ticked rows.</summary>
    private void LiftResult(object? sender, EventArgs e)
    {
        var lift = Area.WorkBanner.IsVisible ? Area.WorkBanner.ActualHeight : 0;
        if (_actionBar is { IsVisible: true } bar && Area.Page is { } page && page.IsAncestorOf(bar) && VisualTreeHelper.GetParent(page) is UIElement host)
        {
            // Where the page is laid out, not where it is on its way in: it slides for a moment when it opens.
            var top = host.TranslatePoint(default, Body).Y + VisualTreeHelper.GetOffset(page).Y + bar.TranslatePoint(default, page).Y;
            lift = Math.Max(lift, Body.ActualHeight - ResultPane.Margin.Bottom - (top - 8));
        }
        _resultLift.Y = -lift;
    }

    /// <summary>The page of the open section, and its place marked in the navigation.</summary>
    private void ShowOpenPage()
    {
        Area.Show((FrameworkElement)GetService(PageRegistry.Of(_vm.CurrentPage).View)!);
        foreach (var item in PlaceItems)
        {
            var open = item.Place == _vm.CurrentPlace;
            if (open == item.IsActive) continue;
            if (open) item.Activate(Nav);
            else item.Deactivate(Nav);
        }
        _showOpenPage?.Invoke();
    }

    private void RailSwitch_Click(object sender, RoutedEventArgs e) => _vm.FullView = !_vm.FullView;

    /// <summary>
    /// The result bar's close button comes from WPF-UI's template with an icon only. The bar is collapsed when the window
    /// loads, so its template is not there yet: the button is named each time the bar shows.
    /// </summary>
    private void ResultBar_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            Dispatcher.BeginInvoke(() => IconButtonNames.Apply(ResultBar), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SearchBox_SizeChanged(object sender, SizeChangedEventArgs e) => CenterSearchBox();

    /// <summary>
    /// The title bar puts its center content right after the title: the box is moved to the middle of the window, as in
    /// Windows 11 apps (never closer than 24 px to the title).
    /// </summary>
    private void CenterSearchBox()
    {
        if (!SearchBox.IsLoaded || ActualWidth <= 0) return;
        var left = SearchBox.TranslatePoint(new Point(0, 0), this).X - SearchBox.Margin.Left;
        var wanted = (ActualWidth - SearchBox.ActualWidth) / 2 - left;
        SearchBox.Margin = new Thickness(Math.Max(24, wanted), 6, 0, 6);
    }

    /// <summary>A new result message is announced by screen readers (the text is a live region).</summary>
    private void AnnounceResult()
    {
        if (System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(ResultMessage) is { } peer)
            peer.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    /// <summary>In the search box: Down moves into the results, Enter opens the first one, Escape clears the search.</summary>
    private void SearchBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case System.Windows.Input.Key.Down:
                e.Handled = true;
                WithCurrentResultsAsync(() =>
                {
                    _vm.SearchResultsOpen = true;
                    SearchList.SelectedIndex = 0;
                    Dispatcher.BeginInvoke(() => (SearchList.ItemContainerGenerator.ContainerFromIndex(0) as UIElement)?.Focus(),
                        System.Windows.Threading.DispatcherPriority.Input);
                }).Forget("search");
                break;
            case System.Windows.Input.Key.Enter:
                e.Handled = true;
                WithCurrentResultsAsync(() => OpenResult(_vm.SearchResults[0])).Forget("search");
                break;
            case System.Windows.Input.Key.Escape:
                _vm.GlobalSearch = "";
                _vm.SearchResultsOpen = false;
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Shows the results again when somebody types the same words once more, or clicks into the box that still holds them: to
    /// the search it is the same text, so nothing ran and no list came.
    /// </summary>
    private void ReopenResults()
    {
        // A moment after the box has handed its text over (its Delay).
        _sameWords = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _sameWords.Tick += (_, _) =>
        {
            _sameWords.Stop();
            ShowResultsAgainAsync().Forget("search");
        };
        SearchBox.TextChanged += (_, _) =>
        {
            _sameWords.Stop();
            if (SearchBox.IsKeyboardFocusWithin) _sameWords.Start();
        };
        var closed = false;
        SearchBox.PreviewMouseLeftButtonDown += (_, _) => closed = !_vm.SearchResultsOpen;
        SearchBox.PreviewMouseLeftButtonUp += (_, _) =>
        {
            // After the click: on the box's clear button it empties the text.
            if (closed) Dispatcher.BeginInvoke(() => ShowResultsAgainAsync().Forget("search"), System.Windows.Threading.DispatcherPriority.Input);
            closed = false;
        };
    }

    private System.Windows.Threading.DispatcherTimer? _sameWords;

    private async Task ShowResultsAgainAsync()
    {
        await _vm.SearchDone;
        if (SearchBox.IsKeyboardFocusWithin) _vm.ShowSearchAgain(SearchBox.Text);
    }

    /// <summary>
    /// Acts on the results of what is in the box now: the box hands its text over 200 ms after the last key and the search
    /// takes a moment more, so a quick Enter opened the first result of the search before. Nothing happens without results,
    /// or when typing went on meanwhile.
    /// </summary>
    private async Task WithCurrentResultsAsync(Action act)
    {
        SearchBox.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        var text = SearchBox.Text;
        await _vm.SearchDone;
        if (SearchBox.Text == text && _vm.SearchResults.Count > 0) act();
    }

    private void SearchList_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter && SearchList.SelectedItem is SearchResultItem item)
        {
            OpenResult(item);
            e.Handled = true;
        }
        else if (e.Key == System.Windows.Input.Key.Escape)
        {
            _vm.SearchResultsOpen = false;
            SearchBox.Focus();
            e.Handled = true;
        }
        else if (e.Key == System.Windows.Input.Key.Back && SearchBox.Text.Length > 0)
        {
            TypeInSearchBox(SearchBox.Text[..^1]);
            e.Handled = true;
        }
    }

    /// <summary>Whoever goes on typing after an arrow key means the search, not a row that starts with this letter.</summary>
    private void SearchList_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        if (e.Text.Length == 0 || char.IsControl(e.Text[0])) return;
        TypeInSearchBox(SearchBox.Text + e.Text);
        e.Handled = true;
    }

    private void TypeInSearchBox(string text)
    {
        SearchBox.Focus();
        SearchBox.Text = text;
        SearchBox.CaretIndex = text.Length;
    }

    private void SearchList_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SearchList.SelectedItem is SearchResultItem item) OpenResult(item);
    }

    private void OpenResult(SearchResultItem item)
    {
        _sameWords?.Stop();
        _vm.OpenSearchResultCommand.Execute(item);
        SearchList.SelectedItem = null;
    }

    /// <summary>Scrolls the navigation to the open page's item (<see cref="NavScroll"/>); null until the window is loaded.</summary>
    private Action? _showOpenPage;

    private RowFocus.Mark? _rebuildFocus;

    /// <summary>The row the details were opened from, for the focus to go back to when they close.</summary>
    private RowFocus.Mark? _detailsOpener;

    /// <summary>The key of the row whose details are open; null: none.</summary>
    private string? _detailsOf;

    /// <summary>
    /// Opened by keyboard, the details take the focus, so a screen reader reads them and Tab reaches their buttons;
    /// closed, the focus goes back to the row they belong to. With the mouse the focus stays where it was.
    /// </summary>
    private void MoveFocusWithDetails()
    {
        // The rows were built again (a filter while somebody types, the end of a scan): the same details, nobody opened them.
        if (_vm.SelectedItem?.Key == _detailsOf) return;
        _detailsOf = _vm.SelectedItem?.Key;
        var byKeyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        if (_vm.SelectedItem is null)
        {
            var focusWasInDetails = IsInDetails(Keyboard.FocusedElement as DependencyObject) || Keyboard.FocusedElement is null;
            if (_detailsOpener is { } opener && focusWasInDetails)
                Dispatcher.BeginInvoke(() => RowFocus.Restore(Nav, opener), System.Windows.Threading.DispatcherPriority.Loaded);
            _detailsOpener = null;
            return;
        }
        if (IsInDetails(Keyboard.FocusedElement as DependencyObject)) return;
        // Opened by the search, the focus was in its box: Esc then leads to the item's row in the list.
        _detailsOpener = RowFocus.Capture(Nav) ?? new RowFocus.Mark(_vm.SelectedItem.Key, typeof(ClickCard));
        if (byKeyboard) Dispatcher.BeginInvoke(FocusDetails, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>The explanation of the open details: its name is the item's title, and the arrow keys go through its lines.</summary>
    private void FocusDetails()
    {
        if (_vm.SelectedItem is null) return;
        if (!IsInDetails(Keyboard.FocusedElement as DependencyObject)) _detailsOpener = RowFocus.Capture(Nav) ?? _detailsOpener;
        DetailsViewer.Focus();
    }

    private bool IsInDetails(DependencyObject? element)
    {
        for (var e = element; e is not null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (ReferenceEquals(e, DetailsPane)) return true;
        return false;
    }

    /// <summary>
    /// The navigation pane is one Tab stop, as in Windows Settings (its footer another): Tab moves on to the page, the arrow
    /// keys move between all places. Sixteen Tab stops before every page were the first thing a keyboard user met.
    /// </summary>
    private void NavTabStops()
    {
        Nav.ApplyTemplate();
        foreach (var part in new[] { "PART_MenuItemsItemsControl", "PART_FooterMenuItemsItemsControl" })
            if (Nav.Template?.FindName(part, Nav) is UIElement items)
            {
                KeyboardNavigation.SetTabNavigation(items, KeyboardNavigationMode.Once);
                KeyboardNavigation.SetDirectionalNavigation(items, KeyboardNavigationMode.Contained);
                items.KeyDown += (_, e) => ArrowKeys.Move(PlaceItems, e, System.Windows.Input.Key.Up, System.Windows.Input.Key.Down);
            }
    }

    /// <summary>
    /// Builds the pages not yet visited in the order they are likely opened (<see cref="PageInfo.BuildAhead"/>), one at a time while the window is idle, and lays each out once at the size of the
    /// current page, outside the window: the first visit of a page took 100 to 500 ms (its XAML, then its controls'
    /// templates in the first layout), the second a tenth of that. Each page takes two turns of the dispatcher (its XAML,
    /// then its layout), each after half a second without input, so they rarely meet a click: a layout takes up to a few
    /// hundred milliseconds (the Hardware page's longest). Nothing a page does on Loaded runs here, and no page
    /// reads its data (that starts when it is opened, or in <see cref="MainViewModel.PreloadPagesAsync"/>).
    /// </summary>
    public async Task BuildPagesAheadAsync()
    {
        // The last mouse or keyboard input in the window: a step waits for a short pause, so it does not hold up the user
        long lastInput = 0;
        void Note(object? sender, ProcessInputEventArgs e)
        {
            if (e.StagingItem.Input is MouseEventArgs or KeyboardEventArgs or StylusEventArgs or TouchEventArgs) lastInput = Environment.TickCount64;
        }
        async Task Pause()
        {
            while (true)
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var quiet = Environment.TickCount64 - lastInput;
                if (quiet >= AheadQuietMs) return;
                await Task.Delay((int)(AheadQuietMs - quiet));
            }
        }
        InputManager.Current.PostProcessInput += Note;
        try
        {
            await BuildPagesAheadAsync(Pause);
        }
        finally
        {
            InputManager.Current.PostProcessInput -= Note;
        }
    }

    /// <summary>How long the window must have had no input before a page is built ahead.</summary>
    private const int AheadQuietMs = 500;

    /// <summary>The same with another wait before each step (the smoke run waits for nobody's input).</summary>
    internal async Task BuildPagesAheadAsync(Func<Task> pause)
    {
        foreach (var view in PageRegistry.Ahead.Select(p => p.View))
        {
            await pause();
            if (_pages.ContainsKey(view) || !IsVisible) continue;
            if (!_pages.TryGetValue(PageRegistry.Of(_vm.CurrentPage).View, out var shown) || shown.ActualWidth <= 0 || shown.ActualHeight <= 0) return;
            var size = new Size(shown.ActualWidth, shown.ActualHeight);
            // Two steps, each its own turn of the dispatcher, so input waits at most for one of them
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var page = (FrameworkElement)GetService(view)!;
            var built = watch.ElapsedMilliseconds;
            await pause();
            // Opened meanwhile: the window lays it out itself
            if (!IsVisible || VisualTreeHelper.GetParent(page) is not null) continue;
            watch.Restart();
            page.Measure(size);
            page.Arrange(new Rect(size));
            Optimizer.Core.Logging.Log.Debug("page", $"{view.Name} built ahead (XAML {built} ms, layout {watch.ElapsedMilliseconds} ms)", new { ms = built + watch.ElapsedMilliseconds });
        }
    }

    /// <summary>Pages are created once and share the main view model.</summary>
    public object? GetService(Type serviceType)
    {
        if (PageRegistry.ForView(serviceType) is null) return null;
        if (!_pages.TryGetValue(serviceType, out var page))
        {
            page = (FrameworkElement)Activator.CreateInstance(serviceType)!;
            page.DataContext = _vm;
            _pages[serviceType] = page;
        }
        return page;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // A new text in the open bar, or the bar opening (ShowResult sets the text first, while a bar that closed by itself
        // is still closed): either way the result is read out once.
        // Not every percent of a download: a hundred assertive announcements cut each other and everything else off.
        if (e.PropertyName is nameof(MainViewModel.ResultText) or nameof(MainViewModel.ResultOpen) && _vm.ResultOpen && !_vm.ResultIsQuiet) Dispatcher.BeginInvoke(AnnounceResult);
        if (e.PropertyName == nameof(MainViewModel.SelectedItem))
        {
            RenderDetails();
            FitPanes();
            MoveFocusWithDetails();
        }
        // The full view has the exact values first.
        if (e.PropertyName == nameof(MainViewModel.FullView)) RenderDetails();
        if (e.PropertyName == nameof(MainViewModel.ShownPlaces)) ShowPlaces();
    }

    /// <summary>Window width below which the open pane and the details pane together leave the page too narrow.</summary>
    private const double NarrowWidth = 1320;

    private bool _paneCollapsedForDetails;

    /// <summary>
    /// In a narrow window the open details pane takes the room of the navigation pane, which folds to the rail (as
    /// NavigationView does in WinUI); it opens again when the details close or the window gets wide enough.
    /// </summary>
    private void FitPanes()
    {
        FitHeight();
        // The details pane never leaves the page less room than it needs for a readable list; the width it was dragged
        // to comes back when the window is wide enough again.
        DetailsPane.Width = Math.Clamp(_vm.DetailsWide ? DetailsMax : _detailsWidth, DetailsMin, DetailsMax);
        ShowWidthButton();
        var crowded = _vm.SelectedItem is not null && ActualWidth > 0 && LayoutWidth < NarrowWidth;
        if (crowded && Nav.IsPaneOpen)
        {
            Nav.IsPaneOpen = false;
            _paneCollapsedForDetails = true;
        }
        else if (!crowded && _paneCollapsedForDetails)
        {
            // The details no longer need the room. A window that got too short for the open pane meanwhile keeps the
            // rail, and the pane opens when it is tall enough again (FitHeight).
            _paneCollapsedForDetails = false;
            if (LayoutHeight >= RailHeight) Nav.IsPaneOpen = true;
            else _paneCollapsedForHeight = true;
        }
    }

    /// <summary>
    /// Below this height the places take the compact item height and the lines between them go: the full view then fits a
    /// 1366 x 768 screen above the taskbar.
    /// </summary>
    private const double CompactHeight = 760;

    /// <summary>32 rather than the 36 of Windows Settings: with ten places and two in the footer this is what a low window has room for.</summary>
    private const double CompactItemHeight = 32;

    /// <summary>
    /// Below this height the pane folds to the rail, as in WinUI. Above it the names stay, also with large text on a small
    /// screen, where they are needed most; what does not fit scrolls (<see cref="NavScroll"/>).
    /// </summary>
    private const double RailHeight = 480;

    private bool _paneCollapsedForHeight;

    private bool _compactNav;

    private void FitHeight()
    {
        if (ActualHeight <= 0) return;
        var compact = LayoutHeight < CompactHeight;
        foreach (var (line, footer) in _lines) line.Visibility = footer || _vm.FullView && !compact ? Visibility.Visible : Visibility.Collapsed;
        if (compact != _compactNav)
        {
            _compactNav = compact;
            foreach (var item in PlaceItems)
            {
                item.Height = compact ? CompactItemHeight : double.NaN;
                // The part that draws the highlight is at least 40 px high in WPF-UI's template: in a lower item its bottom
                // corners were cut off and the icon and text sat below its middle.
                item.ApplyTemplate();
                if (item.Template?.FindName("MainBorder", item) is not FrameworkElement highlight) continue;
                if (compact) highlight.MinHeight = CompactItemHeight;
                else highlight.ClearValue(MinHeightProperty);
            }
        }
        var tooShort = LayoutHeight < RailHeight;
        if (tooShort && Nav.IsPaneOpen)
        {
            Nav.IsPaneOpen = false;
            _paneCollapsedForHeight = true;
        }
        else if (!tooShort && _paneCollapsedForHeight)
        {
            _paneCollapsedForHeight = false;
            // Details in a narrow window still need the room: FitPanes opens the pane when they close.
            if (!_paneCollapsedForDetails) Nav.IsPaneOpen = true;
        }
    }

    private const double DetailsMin = 340;

    /// <summary>The width the details pane is given (460 until its edge is dragged); narrow windows show less of it.</summary>
    private double _detailsWidth = 460;

    /// <summary>
    /// Widest details pane: at most 45 % of the window, and the page keeps at least 640 px (the rail and a list whose
    /// rows still have room for their text next to the switch; with 520 px a row's summary ran over six lines).
    /// </summary>
    private double DetailsMax => Math.Max(DetailsMin, Math.Min(LayoutWidth - 640, LayoutWidth * 0.45));

    /// <summary>
    /// The window's size in the units of the scaled content (<see cref="TextScale"/>): at 130 % a 1440 px wide window
    /// lays out its pages like a 1108 px one, so the limits that fold the panes are measured against that.
    /// </summary>
    private double LayoutWidth => ActualWidth / TextScale.Factor;

    private double LayoutHeight => AppTitleBar.ActualHeight + (ActualHeight - AppTitleBar.ActualHeight) / TextScale.Factor;

    /// <summary>Scales the content below the title bar and fits the panes to the room that leaves.</summary>
    private void ApplyTextScale()
    {
        var f = TextScale.Factor;
        Body.LayoutTransform = f > 1.001 ? new System.Windows.Media.ScaleTransform(f, f) : System.Windows.Media.Transform.Identity;
        if (IsLoaded) FitPanes();
    }

    /// <summary>Dragging the left edge of the details pane: to the left makes it wider.</summary>
    private void DetailsResize_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        _detailsWidth = Math.Clamp(DetailsPane.Width - e.HorizontalChange, DetailsMin, DetailsMax);
        DetailsPane.Width = _detailsWidth;
        _vm.DetailsWide = false;
        ShowWidthButton();
    }

    /// <summary>The same without a mouse: as wide as the window allows, and back.</summary>
    private void DetailsWidth_Click(object sender, RoutedEventArgs e)
    {
        _vm.DetailsWide = !_vm.DetailsWide;
        FitPanes();
    }

    /// <summary>The button only where it makes a difference: in a narrow window the pane is as wide as it can be.</summary>
    private void ShowWidthButton()
    {
        WidthButton.Visibility = _vm.DetailsWide || DetailsMax >= _detailsWidth + 40 ? Visibility.Visible : Visibility.Collapsed;
        WidthIcon.Symbol = _vm.DetailsWide ? SymbolRegular.PanelRightContract20 : SymbolRegular.PanelRightExpand20;
        var name = Loc.Instance[_vm.DetailsWide ? "Details_Narrower" : "Details_Wider"];
        WidthButton.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(WidthButton, name);
    }

    /// <summary>
    /// Renders the selected item's explanation (re-run after theme changes so brushes match). The document is built in
    /// the background; the title shows at once, and a result for an item that is no longer selected is dropped.
    /// </summary>
    public void RenderDetails() => RenderDetailsAsync().Forget("inspector");

    private async Task RenderDetailsAsync()
    {
        if (_vm.SelectedItem is not { } item)
        {
            EmptyDetails();
            return;
        }
        var pending = item.MarkdownAsync();
        // The same row built again (a scan ended while somebody reads) or drawn again: the page stays until the new one is there.
        var same = _explained == item.Key;
        if (!pending.IsCompleted && !same) EmptyDetails();
        var markdown = await pending;
        if (!ReferenceEquals(_vm.SelectedItem, item)) return;
        Show(markdown, item.PageId, same);
        _explained = item.Key;
        ShowStepsIfWanted();
    }

    /// <summary>Nothing is shown and nothing counts as shown: the row that was there is drawn again when the user goes back to it.</summary>
    private void EmptyDetails()
    {
        DetailsViewer.Show(null);
        (_explained, _drawn) = (null, null);
    }

    /// <summary>The row whose page the details show; null: none yet.</summary>
    private string? _explained;

    /// <summary>
    /// "Show steps" on a row: the page opens at its steps. The heading differs by what the result is (a problem is fixed, a
    /// note is not), and it goes to the top of the pane, so the steps under it are in view and not only their title.
    /// </summary>
    private void ShowStepsIfWanted()
    {
        if (_vm.SelectedItem is not { } item || _explained != item.Key || !_vm.TakeStepsWanted(item)) return;
        var page = DetailsViewer.Document;
        // Loaded: after the pane has its width and the page its lines.
        Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(DetailsViewer.Document, page) || MarkdownFlow.Heading(page, DocHeadings.Steps(Loc.Instance.Language)) is not { } heading) return;
            FocusDetails();
            DetailsViewer.GoTo(heading);
            Announcer.Say(new TextRange(heading.ContentStart, heading.ContentEnd).Text);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Show(string markdown, string? pageId, bool same)
    {
        // The pane header shows the title (the row's, with its subject); the page's own heading would repeat it.
        markdown = LeadingTitle().Replace(markdown, "", 1);
        Brush B(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
        Brush[] brushes =
        [
            B("TextFillColorPrimaryBrush", Brushes.White),
            B("TextFillColorSecondaryBrush", Brushes.Gray),
            B("SubtleFillColorSecondaryBrush", Brushes.DimGray),
            B("DividerStrokeColorDefaultBrush", Brushes.DimGray),
            B("AccentTextFillColorPrimaryBrush", Brushes.DodgerBlue),
        ];
        // Most scans change nothing about it: what somebody marked in it and the link they are on stay.
        if (same && _drawn is { } drawn && drawn.Markdown == markdown && drawn.Language == Loc.Instance.Language && drawn.Brushes.SequenceEqual(brushes)) return;
        _drawn = (markdown, Loc.Instance.Language, brushes);
        DetailsViewer.Show(MarkdownFlow.Render(markdown, brushes[0], brushes[1], brushes[2], brushes[3],
            url => _vm.OpenLinkCommand.Execute(url),
            brushes[4],
            new MarkdownFlow.PageTerms(TermCatalog.Current, Loc.Instance.Language, pageId)), same);
    }

    /// <summary>The text the details show and what it was drawn with.</summary>
    private (string Markdown, string Language, Brush[] Brushes)? _drawn;

    /// <summary>The whole explanation as text, with its title: to send it to somebody or to read it elsewhere.</summary>
    private void CopyDetails_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedItem is not { } item) return;
        var text = $"{_vm.PaneName?.Text ?? item.Title}{Environment.NewLine}{Environment.NewLine}{DetailsViewer.PlainText}";
        if (ClipboardText.TryCopy(text)) _vm.ShowResult(Loc.Instance["Details_Copied"], InfoBarSeverity.Success);
        else _vm.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    /// <summary>
    /// Text copied out of the details goes to the clipboard as it reads: the document has invisible breaks in the registry
    /// paths, so that they wrap at a key, and a path pasted with them is not found by the Registry Editor or a script.
    /// </summary>
    private void DetailsViewer_Copying(object sender, DataObjectCopyingEventArgs e)
    {
        if (e.IsDragDrop || e.DataObject.GetData(DataFormats.UnicodeText) is not string text) return;
        e.CancelCommand();
        e.Handled = true;
        if (!ClipboardText.TryCopy(ClipboardText.WithoutBreaks(text))) _vm.ShowResult(Loc.Instance["Log_CopyFailed"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    [GeneratedRegex(@"\A\s*#[ \t][^\r\n]*(\r?\n)?")]
    private static partial Regex LeadingTitle();

    /// <summary>
    /// Title bar icon: the hand-tuned bitmap for the current scaling (16, 24 or 32 px for a 16 px slot), never a
    /// scaled-down large icon, which would look blurry at small sizes.
    /// </summary>
    private void SetTitleBarIcon(double scale)
    {
        var size = scale >= 1.75 ? 32 : scale >= 1.25 ? 24 : 16;
        // The window's markup already shows the 16 px one: at 100 % nothing is decoded a second time.
        if (size == _titleIconSize) return;
        _titleIconSize = size;
        var image = new System.Windows.Media.Imaging.BitmapImage(new Uri($"pack://application:,,,/Assets/icon-{size}.png"));
        image.Freeze();
        TitleIcon.Source = image;
    }

    /// <summary>The size of the bitmap the title bar shows (MainWindow.xaml starts with icon-16.png).</summary>
    private int _titleIconSize = 16;
}
