using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Search;
using Wpf.Ui.Controls;
using Page = Optimizer.App.ViewModels.Page;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Optimizer.App.Views;

/// <summary>
/// The window by keyboard: F6 goes round its parts, Ctrl+Down and Ctrl+Up go from section to section, a page that opens
/// takes the focus, and a control that goes away leaves it where it was.
/// </summary>
public partial class MainWindow
{
    /// <summary>The parts F6 goes through, in this order.</summary>
    internal enum WindowPart
    {
        Search,
        Navigation,
        Page,
        Details,
        Result,
    }

    private static readonly int PartCount = Enum.GetValues<WindowPart>().Length;

    /// <summary>What has the focus; in a window that is not in front, what will have it (the hidden runs of the developer switches).</summary>
    private DependencyObject? Focused => (Keyboard.FocusedElement ?? (IsActive ? null : FocusManager.GetFocusedElement(this))) as DependencyObject;

    private FrameworkElement ShownPage => (FrameworkElement)GetService(PageRegistry.Of(_vm.CurrentPage).View)!;

    private void SetUpKeyboard()
    {
        GotKeyboardFocus += (_, e) => FocusMoved(e.NewFocus as DependencyObject);
        // A window that closes over this one (a confirmation) gives the focus back to the control that had it. Turned off by
        // now, because its change runs, it cannot take it, and WPF leaves the focus nowhere: no key comes here any more, F6
        // and Ctrl+F included. On the window, the keys work and the control is found again (KeepPlace, and the rebuilt rows).
        Activated += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (IsActive && Keyboard.FocusedElement is null) Keyboard.Focus(this);
        }, DispatcherPriority.Input);
        _vm.PlaceWanted += (_, wanted) => LandAsync(wanted).Forget("focus");
        ResultPane.IsKeyboardFocusWithinChanged += (_, e) => _vm.HoldResult(e.NewValue is true);
        // Closed with its own button, or by the link to the changes: the focus was in it and would be nowhere.
        ResultPane.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false && ResultPane.IsKeyboardFocusWithin) Dispatcher.BeginInvoke(() => EnterPart(WindowPart.Page), DispatcherPriority.Input);
        };
    }

    /// <summary>F6, Shift+F6, Ctrl+Down and Ctrl+Up. True: the key was used.</summary>
    private bool MoveByKey(Key key, ModifierKeys with)
    {
        if (_vm.SetupShown) return false;
        return (key, with) switch
        {
            (Key.F6, ModifierKeys.None) => GoToPart(1),
            (Key.F6, ModifierKeys.Shift) => GoToPart(-1),
            (Key.Down, ModifierKeys.Control) when !UsesArrows(Focused) => GoToSection(1),
            (Key.Up, ModifierKeys.Control) when !UsesArrows(Focused) => GoToSection(-1),
            (>= Key.D1 and <= Key.D9, ModifierKeys.Control) => GoToPlace(key - Key.D1),
            (>= Key.NumPad1 and <= Key.NumPad9, ModifierKeys.Control) => GoToPlace(key - Key.NumPad1),
            _ => false,
        };
    }

    /// <summary>Ctrl+1 to Ctrl+9: the places in the order of the navigation, as it shows now.</summary>
    internal bool GoToPlace(int index)
    {
        if (_vm.ShownPlaces.ElementAtOrDefault(index) is not { } place) return false;
        if (place == _vm.CurrentPlace) FocusTitle();
        else _vm.OpenPlace(place.Id);
        return true;
    }

    private void GoBack()
    {
        if (_vm.GoBackCommand.CanExecute(null)) _vm.GoBackCommand.Execute(null);
    }

    /// <summary>The next (1) or previous (-1) part of the window that shows now.</summary>
    internal bool GoToPart(int step)
    {
        // From nowhere the first stop is the page.
        var at = PartOf(Focused) is { } now ? (int)now : step > 0 ? (int)WindowPart.Navigation : (int)WindowPart.Details;
        for (var i = 1; i < PartCount; i++)
            if (EnterPart((WindowPart)((at + step * i + i * PartCount) % PartCount))) return true;
        return false;
    }

    internal WindowPart? PartOf(DependencyObject? element)
    {
        for (var e = element; e is not null; e = Above(e))
        {
            if (ReferenceEquals(e, SearchBox) || ReferenceEquals(e, SearchList)) return WindowPart.Search;
            if (ReferenceEquals(e, ResultPane)) return WindowPart.Result;
            if (ReferenceEquals(e, DetailsPane)) return WindowPart.Details;
            // The place's name, its sections and the notices over the page belong to it
            if (ReferenceEquals(e, ShownPage) || ReferenceEquals(e, Area)) return WindowPart.Page;
            if (ReferenceEquals(e, Nav)) return WindowPart.Navigation;
        }
        return null;
    }

    private static DependencyObject? Above(DependencyObject e) =>
        (e is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(e) : null) ?? LogicalTreeHelper.GetParent(e);

    private bool EnterPart(WindowPart part)
    {
        switch (part)
        {
            case WindowPart.Search:
                if (!TakesFocus(SearchBox)) return false;
                // After the focus: WPF-UI's box puts the caret at the end as it takes it, and the selection was gone.
                SearchBox.SelectAll();
                return true;
            case WindowPart.Navigation:
                // Opened from the search in the simple view, a part of the full view has no item there.
                return (OpenPlaceItem() is { IsVisible: true } item ? item : PlaceItems.FirstOrDefault(i => i.IsVisible)) is { } to && TakesFocus(to);
            case WindowPart.Page:
                return ReturnToPage() || FocusTitle();
            case WindowPart.Details when _vm.SelectedItem is not null && DetailsPane.IsVisible:
                FocusDetails();
                return true;
            case WindowPart.Result when ResultPane.IsVisible:
                return Headings.Focus(ResultMessage, help: "");
            default:
                return false;
        }
    }

    /// <summary>The item of the open place in the navigation.</summary>
    internal NavItem? OpenPlaceItem() => PlaceItems.FirstOrDefault(i => i.Place == _vm.CurrentPlace);

    /// <summary>The items of all places, from top to bottom; those the simple view leaves out are not visible.</summary>
    internal IEnumerable<NavItem> PlaceItems => Nav.MenuItems.OfType<NavItem>().Concat(Nav.FooterMenuItems.OfType<NavItem>());

    private static bool TakesFocus(UIElement element) => element.Focus() || ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(element)), element);

    /// <summary>Where a page starts: the name of its place when that stands over it, else its own title.</summary>
    internal TextBlock? PageStart => _vm.ShowsSections ? Area.PlaceTitle : Headings.First(ShownPage);

    private bool FocusTitle() => PageStart is { } title && Headings.Focus(title, help: _vm.ShowsSections ? _vm.CurrentSection.Name : null);

    /// <summary>Text boxes, lists and drop-downs have their own use for Ctrl with an arrow key; a table's groups are headings of the page.</summary>
    private static bool UsesArrows(DependencyObject? focused) => focused is not TableRow && focused is TextBoxBase and not ReadingBox or System.Windows.Controls.PasswordBox or ComboBox or Selector or ListBoxItem or System.Windows.Controls.MenuItem or Slider or System.Windows.Controls.TreeViewItem;

    /// <summary>The next or previous heading of the page, or of the explanation while the focus is in the details.</summary>
    internal bool GoToSection(int step)
    {
        var place = Place;
        if (PartOf(place) == WindowPart.Details)
        {
            // The window gets the key before the explanation does. From the buttons over it, down leads into it.
            var inText = DetailsViewer.IsKeyboardFocusWithin;
            if (!inText) FocusDetails();
            if (inText || step > 0) DetailsViewer.ReadSection(step);
            return true;
        }
        var view = ShownPage;
        var from = PartOf(place) == WindowPart.Page ? place : null;
        // The bar about a run stands under the page: up from it comes the page's last heading, down there is nothing more.
        if (from is not null && Area.WorkBanner.IsAncestorOf(from))
        {
            if (step < 0 && (Headings.Next(view, null, -1) is { } end && Headings.Focus(end) || FocusTitle())) return true;
            Announcer.Say(Loc.Instance["Keys_NoMoreSections"]);
            return true;
        }
        // The place's name and the notices stand over the page: down from them comes its first heading, up there is only the name.
        if (from is not null && !RowFocus.IsWithin(from, view))
        {
            if (step < 0)
            {
                if (ReferenceEquals(from, PageStart) || !FocusTitle()) Announcer.Say(Loc.Instance["Keys_NoMoreSections"]);
                return true;
            }
            from = null;
        }
        // A long list builds only the rows in view, so one with headings in its rows is left only when it has none further on:
        // it scrolls and looks again. Somebody who comes from outside starts at its near end, wherever it was scrolled to.
        var lists = Headings.Under(view).OfType<ScrollViewer>().Where(v => v.ScrollableHeight > 0 && v.TemplatedParent is ItemsControl list && Headings.GetInRows(list))
            .Select(v => (Viewer: v, List: (ItemsControl)v.TemplatedParent, Was: v.VerticalOffset)).ToList();
        var heading = Headings.Next(view, from, step);
        foreach (var (viewer, list, _) in step > 0 ? lists : Enumerable.Reverse(lists))
        {
            bool InList() => heading is not null && RowFocus.IsWithin(heading, list);
            if (from is not null && RowFocus.IsWithin(from, list)) RowFocus.BringBack(list, from);
            else if (InList() || Headings.LiesBetween(view, from, list, heading, step))
            {
                if (step > 0) viewer.ScrollToTop();
                else viewer.ScrollToEnd();
                viewer.UpdateLayout();
            }
            else continue;
            do heading = Headings.Next(view, from, step);
            while (!InList() && Scroll(viewer, step));
            if (InList()) break;
        }
        if (heading is not null) return Headings.Focus(heading);
        if (step < 0 && _vm.ShowsSections && FocusTitle()) return true;
        foreach (var l in lists) l.Viewer.ScrollToVerticalOffset(l.Was);
        Announcer.Say(Loc.Instance["Keys_NoMoreSections"]);
        return true;
    }

    private static bool Scroll(ScrollViewer viewer, int step)
    {
        var was = viewer.VerticalOffset;
        if (step > 0) viewer.PageDown();
        else viewer.PageUp();
        viewer.UpdateLayout();
        return Math.Abs(viewer.VerticalOffset - was) > 0.5;
    }

    // Where the focus was on the page, for F6 back to it: the control, and its row in case the rows are built again.
    private (WeakReference<UIElement> Control, RowFocus.Mark? Row, Page Page)? _lastOnPage;

    private bool ReturnToPage()
    {
        if (_lastOnPage is not { } last || last.Page != _vm.CurrentPage) return false;
        // A list uses its rows again: the control can stand for another one by now.
        var control = last.Control.TryGetTarget(out var was) && was.IsVisible && PartOf(was) == WindowPart.Page
            && (last.Row is null || RowFocus.KeyOf((was as FrameworkElement)?.DataContext) == last.Row.Value.Key) ? was : null;
        if (control is { IsEnabled: true, Focusable: true }) return TakesFocus(control);
        if (last.Row is { } row && RowFocus.Show(ShownPage, row)) return true;
        // Turned off while its work runs: the heading above it, and Tab goes on from there.
        return control is not null && Headings.Next(ShownPage, control, -1) is { } heading && Headings.Focus(heading);
    }

    /// <summary>The way up from the control that has the focus: what is left of it says where the focus goes when the control is gone.</summary>
    private DependencyObject[] _way = [];

    /// <summary>
    /// Nobody went on from the last control of <see cref="_way"/>, and the focus is only on something around it: WPF gives it
    /// to the next one up that takes it when a control goes away or is turned off, on a page mostly the part that scrolls.
    /// </summary>
    private bool IsLeftOver(DependencyObject? focus) => focus is not null && _way.Skip(1).Contains(focus);

    /// <summary>
    /// The focus came to <paramref name="to"/> because the control that had it is off or gone. What is around a control that
    /// is gone and is one itself (the box of a closed list, the card of a row) is a good place to be.
    /// </summary>
    private bool IsLost(DependencyObject? to) => ReferenceEquals(to, this)
        || IsLeftOver(to) && _way[0] is UIElement last && (last.IsVisible ? !last.IsEnabled : !KeyboardNavigation.GetIsTabStop(to!));

    /// <summary>Where somebody is: the control with the focus, or the one that had it and is off now.</summary>
    private DependencyObject? Place => Focused is var at && IsLeftOver(at) && _way[0] is UIElement { IsVisible: true } off ? off : at;

    private void FocusMoved(DependencyObject? to)
    {
        // The results of the search lie over the page. A click beside them closes them, and so does whoever leaves by keyboard.
        if (to is not null && !ReferenceEquals(to, this) && PartOf(to) != WindowPart.Search) _vm.SearchResultsOpen = false;
        var isLost = IsLost(to);
        if (isLost || to is null || PartOf(to) is not { } part)
        {
            // The pages that know better where to go on do that first.
            if (isLost && _way.Length > 0 && InputManager.Current.MostRecentInputDevice is KeyboardDevice) Dispatcher.BeginInvoke(KeepPlace, DispatcherPriority.ContextIdle);
            return;
        }
        var way = new List<DependencyObject>();
        for (DependencyObject? e = to; e is not null; e = Above(e)) way.Add(e);
        _way = [.. way];
        if (part == WindowPart.Page && to is UIElement control)
            _lastOnPage = (new WeakReference<UIElement>(control), control is FrameworkElement { DataContext: var data } && RowFocus.KeyOf(data) is { } key ? RowFocus.Mark.Of(key, (FrameworkElement)control) : null, _vm.CurrentPage);
    }

    /// <summary>
    /// The control with the focus is gone (a card that was answered, a row that was deleted) or turned off while its work
    /// runs. WPF leaves the focus on what is around it then, in the end on the window: a screen reader falls silent, and the
    /// next Tab starts at the top. Turned off, the control gets it back when it can be used again; gone, the heading above its
    /// place takes it. A row that was only built again, behind the window with a change's result for example, gets it back.
    /// Nothing happens to somebody who went on meanwhile.
    /// </summary>
    private void KeepPlace()
    {
        if (!IsActive || _way is not [var last, .. var above] || !IsLeftOver(Keyboard.FocusedElement as DependencyObject)) return;
        if (last is UIElement { IsVisible: true } control && PartOf(control) is not null)
        {
            if (!control.IsEnabled)
            {
                control.IsEnabledChanged += Again;
                control.IsVisibleChanged += Again;
                return;
            }
            if (control.Focus()) return;
        }
        if (_lastOnPage is { Row: { } row } on && on.Page == _vm.CurrentPage && on.Control.TryGetTarget(out var was) && ReferenceEquals(was, last) && RowFocus.Show(ShownPage, row)) return;
        var left = above.OfType<UIElement>().FirstOrDefault(e => e.IsVisible && PartOf(e) is not null);
        if (left is not null && PartOf(left) == WindowPart.Details) FocusDetails();
        else if (left is null || PartOf(left) != WindowPart.Page) EnterPart(WindowPart.Page);
        // It was on a page that has made room for another one: what is left stands around the pages.
        else if (!RowFocus.IsWithin(left, ShownPage)) FocusTitle();
        else if (Headings.Next(ShownPage, left, -1) is { } heading) Headings.Focus(heading);
        else FocusTitle();

        // It can be used again, or it went away after all.
        void Again(object sender, DependencyPropertyChangedEventArgs e)
        {
            var control = (UIElement)sender;
            control.IsEnabledChanged -= Again;
            control.IsVisibleChanged -= Again;
            Dispatcher.BeginInvoke(KeepPlace, DispatcherPriority.ContextIdle);
        }
    }

    /// <summary>
    /// Tab while the control with the focus is turned off: on from its place, not from the top of the page. True: done.
    /// </summary>
    private bool TabFromPlace(ModifierKeys with)
    {
        if (!IsLeftOver(Keyboard.FocusedElement as DependencyObject) || with is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        return _way is [UIElement { IsVisible: true, IsEnabled: false } off, ..] && PartOf(off) is not null
            && off.MoveFocus(new TraversalRequest(with == ModifierKeys.None ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous));
    }

    private int _landing;

    /// <summary>What the last page opened by the search or a link went to: "" for its title, or the name that was looked for. For the smoke run.</summary>
    internal string? LandedOn { get; private set; }

    /// <summary>
    /// A page opened by the search, a link or a button on another page: the focus stayed on what was pressed, on a page that
    /// is gone. It goes to the page's title, or to the tool or setting that was looked for (<paramref name="wanted"/>), which
    /// can come into being a moment later, when the page has read its data (until then the title has it). A page that puts
    /// the focus somewhere itself (a row, a group, the details) has done so by then and keeps it. Somebody who went on
    /// meanwhile (to the next search, into a menu) or scrolled is left alone.
    /// </summary>
    private async Task LandAsync(SearchResult? wanted = null)
    {
        var turn = ++_landing;
        var section = _vm.CurrentSection;
        var pressed = Focused;
        LandedOn = null;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (IsOver()) return;
        // The page has a place of its own.
        if (PartOf(Focused) is WindowPart.Page or WindowPart.Details && !IsTitle(Focused) && !ReferenceEquals(Focused, pressed)) return;
        if (wanted is not null && LandOn(wanted)) return;
        if (FocusTitle()) LandedOn = "";
        if (wanted is null) return;

        // After the title has come into view: from now on it is the user who scrolls. New content changes how much there is to scroll.
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        var (view, start, scrolled) = (ShownPage, Focused, false);
        ScrollChangedEventHandler note = (_, e) => scrolled |= e.VerticalChange != 0 && e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0;
        view.AddHandler(ScrollViewer.ScrollChangedEvent, note);
        try
        {
            for (var wait = 0; wait < 40; wait++)
            {
                await Task.Delay(100);
                if (IsOver() || scrolled) return;
                if (Focused is { } now && !ReferenceEquals(now, start) && !IsTitle(now) && !ReferenceEquals(now, this) && !IsLeftOver(now)) return;
                if (LandOn(wanted)) return;
            }
        }
        finally
        {
            view.RemoveHandler(ScrollViewer.ScrollChangedEvent, note);
        }

        bool IsOver() => turn != _landing || _vm.CurrentSection != section || _vm.SetupShown;
        bool IsTitle(DependencyObject? element) => element is not null && ReferenceEquals(element, PageStart);
    }

    /// <summary>The focus goes to the place on the open page that stands for this result. False: it is not there (yet).</summary>
    private bool LandOn(SearchResult wanted)
    {
        // The name of a section stands over the page: its tab, or the title where no other section shows.
        if (PlaceRegistry.Section(wanted.ItemId) == _vm.CurrentSection)
        {
            LandedOn = wanted.Title;
            return _vm.ShowsSections && Area.OpenTab is { } tab && TakesFocus(tab) || FocusTitle();
        }
        if (PlaceOnPage(wanted) is not { } found) return false;
        LandedOn = wanted.Title;
        // A button, a tab or a folding card with this name takes the focus itself, any other name on the page as a heading does.
        if (found is TextBlock text && ControlAround(text) is null) Headings.Focus(text, help: _vm.OpenName);
        else if (TakesFocus(ControlAround(found) ?? found)) found.BringIntoView();
        return true;
    }

    /// <summary>The visible text or control of the page that stands for this result. One in a folded card opens it, and a long list goes to its row.</summary>
    private FrameworkElement? PlaceOnPage(SearchResult wanted)
    {
        var shown = Headings.Under(ShownPage).OfType<FrameworkElement>().ToList();
        // A list builds only the rows in view. A row is announced by what it is called, so that finds the one to build.
        if (!shown.Exists(e => IsPlaceOf(e, wanted)) && shown.OfType<ItemsControl>().Any(l => l is not ComboBox && RowFocus.Build(l, i => i.ToString() == wanted.Title)))
            shown = Headings.Under(ShownPage).OfType<FrameworkElement>().ToList();
        if ((shown.Find(e => IsKeyOf(e, wanted)) ?? shown.Find(e => e is TextBlock t && t.Text == wanted.Title) ?? shown.Find(e => e is Control { Focusable: true, IsEnabled: true } && IsNamed(e, wanted))) is { } place) return place;
        if (shown.OfType<Expander>().FirstOrDefault(e => e is { IsExpanded: false, IsEnabled: true, Content: DependencyObject content } && InTree(content).Any(c => IsPlaceOf(c, wanted))) is { } folded) folded.IsExpanded = true;
        return null;
    }

    /// <summary>The page has this place, but it does not show now: nothing to undo yet, no scan of the drive.</summary>
    internal bool HidesPlace(SearchResult wanted) => InTree(ShownPage).Any(e => IsPlaceOf(e, wanted));

    private static bool IsPlaceOf(DependencyObject e, SearchResult wanted) => IsKeyOf(e, wanted) || e is TextBlock t && t.Text == wanted.Title || IsNamed(e, wanted);

    private static bool IsKeyOf(DependencyObject e, SearchResult wanted) => wanted.ItemId is { } key && SearchPlace.GetKey(e) == key;

    private static bool IsNamed(DependencyObject e, SearchResult wanted) =>
        System.Windows.Automation.AutomationProperties.GetName(e) == wanted.Title || e is ContentControl { Content: string content } && content == wanted.Title || e is HeaderedContentControl { Header: string header } && header == wanted.Title;

    /// <summary>Everything under it, shown or not: a tab that never opened exists only as it was written, a row only as it was built.</summary>
    private static IEnumerable<DependencyObject> InTree(DependencyObject at)
    {
        var seen = new HashSet<DependencyObject>();
        var next = new Stack<DependencyObject>([at]);
        while (next.TryPop(out var e))
        {
            if (!seen.Add(e)) continue;
            yield return e;
            foreach (var child in LogicalTreeHelper.GetChildren(e).OfType<DependencyObject>()) next.Push(child);
            if (e is not Visual) continue;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++) next.Push(VisualTreeHelper.GetChild(e, i));
        }
    }

    private static Control? ControlAround(DependencyObject text)
    {
        for (var e = text; e is not null and not UserControl and not TabControl; e = Above(e))
            if (e is ButtonBase { Focusable: true, IsEnabled: true } or TabItem) return (Control)e;
        return null;
    }
}
