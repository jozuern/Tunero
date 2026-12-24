using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

public partial class StoragePage : UserControl
{
    /// <summary>
    /// Content width from which the treemap stands beside the folder list instead of under it: the list needs about
    /// 520 px (fixed columns 304, chevron, icon and margins about 90, the name at least 120) and gets three fifths of
    /// the width, the names being what the list is read by. Below it is only the smallest window.
    /// </summary>
    private const double SideBySideWidth = 1000;

    /// <summary>The page's widest content (StorageWidth in the page resources).</summary>
    private const double ContentMax = 1600;

    /// <summary>Page width from which two drives stand side by side: below it a tile has no room for its buttons in one line.</summary>
    private const double TwoTilesWidth = 760;

    /// <summary>The columns of the drive tiles.</summary>
    public static readonly DependencyProperty TileColumnsProperty = DependencyProperty.Register(nameof(TileColumns), typeof(int), typeof(StoragePage), new PropertyMetadata(1));

    public int TileColumns
    {
        get => (int)GetValue(TileColumnsProperty);
        set => SetValue(TileColumnsProperty, value);
    }

    private StorageViewModel? _storage;

    /// <summary>The running analysis was started with the focus on this page (its button is off meanwhile, and the focus gone).</summary>
    private bool _startedHere;

    public StoragePage()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Layout();
        DataContextChanged += (_, _) =>
        {
            if (_storage is not null)
            {
                _storage.TreeChanged -= OnTreeChanged;
                _storage.PropertyChanged -= OnStorageChanged;
                _storage.AnalysisShown -= OnAnalysisShown;
            }
            _storage = (DataContext as MainViewModel)?.Storage;
            if (_storage is not null)
            {
                _storage.TreeChanged += OnTreeChanged;
                _storage.PropertyChanged += OnStorageChanged;
                _storage.AnalysisShown += OnAnalysisShown;
            }
            ShowCrumbs();
            Layout();
        };
        Crumbs.IsVisibleChanged += (_, _) => ShowCrumbs();
    }

    /// <summary>
    /// WPF-UI's breadcrumb bar marks its last item when it loads and throws when that item has no container yet: loaded
    /// inside a hidden tab (an analysis that opens on another tab), it ended in the error message. It gets its items
    /// only while it is visible, when its containers are made.
    /// </summary>
    private void ShowCrumbs() => Crumbs.ItemsSource = Crumbs.IsVisible ? _storage?.Crumbs : null;

    private void OnStorageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StorageViewModel.HasSeveralDrives)) Layout();
        else if (e.PropertyName == nameof(StorageViewModel.IsAnalyzing) && _storage?.IsAnalyzing == true) _startedHere = IsKeyboardFocusWithin;
    }

    /// <summary>
    /// A result came or a folder of it was asked for: the button that did it is gone with its view, so the focus goes to the
    /// selected folder, else the first one. A user who went on to something outside the page meanwhile stays there.
    /// </summary>
    private void OnAnalysisShown(object? sender, EventArgs e)
    {
        var elsewhere = Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true } focused and not Window && !IsAncestorOf(focused);
        if (!IsVisible || elsewhere || !(IsKeyboardFocusWithin || _startedHere)) return;
        _startedHere = false;
        if (_storage?.Tab == StorageViewModel.TabFolders && (FolderList.SelectedItem ?? FolderList.Items.Cast<object>().FirstOrDefault()) is { } row) FocusRow(row);
    }

    // Entries removed (same tree) or texts in another language: the map lays itself out again.
    private void OnTreeChanged(object? sender, EventArgs e) => Map.Rebuild();

    /// <summary>
    /// Wide: list and map side by side, both as tall as the tab. Narrow: the map under the list at a fixed height, and
    /// the tab scrolls. Either way as wide as the header and the other tabs.
    /// </summary>
    private void Layout()
    {
        var available = ActualWidth - PageWidthConverter.Padding;
        if (available <= 0) return;
        TileColumns = _storage?.HasSeveralDrives == true && available >= TwoTilesWidth ? 2 : 1;
        var width = Math.Min(ContentMax, available);
        var wide = width >= SideBySideWidth;
        FoldersContent.Width = width;
        FoldersScroll.VerticalScrollBarVisibility = wide ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        GapColumn.Width = new GridLength(wide ? 16 : 0);
        ListColumn.Width = new GridLength(wide ? 3 : 1, GridUnitType.Star);
        MapColumn.Width = wide ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
        ListRow.Height = wide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        GapRow.Height = new GridLength(wide ? 0 : 16);
        MapRow.Height = wide ? new GridLength(0) : GridLength.Auto;
        Grid.SetRow(MapCard, wide ? 0 : 2);
        Grid.SetColumn(MapCard, wide ? 2 : 0);
        ListCard.Height = wide ? double.NaN : 360;
        MapCard.Height = wide ? double.NaN : 480;
    }

    private void FolderList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // An entry picked on the map: its row comes into view.
        if (FolderList.SelectedItem is { } row) FolderList.ScrollIntoView(row);
    }

    /// <summary>Left and Right close and open folders as in a tree; Enter shows the folder on the map.</summary>
    private void FolderList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Right after an analysis the first row has the focus and nothing is selected: the keys act on that row.
        if (_storage is null || (FolderList.SelectedItem ?? (e.OriginalSource as FrameworkElement)?.DataContext) is not TreeRow row) return;
        if (e.Key is Key.Left or Key.Right or Key.Enter) FolderList.SelectedItem ??= row;
        switch (e.Key)
        {
            case Key.Left:
                _storage.CollapseOrSelectParent(row);
                break;
            case Key.Right:
                _storage.ExpandOrSelectChild(row);
                break;
            case Key.Enter:
                _storage.OpenFolder(row.Entry);
                break;
            default:
                return;
        }
        e.Handled = true;
        FocusSelectedRow();
    }

    /// <summary>
    /// The double-clicked row opens on the map. Not the selected row: a double-click on another row's chevron does not
    /// select that row (the button takes the click), and the list still reports the double-click. A click on a button
    /// (the chevron) opens nothing.
    /// </summary>
    private void FolderList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_storage is null || e.OriginalSource is not DependencyObject source) return;
        for (var node = source; node is not null and not System.Windows.Controls.ListViewItem; node = ParentOf(node))
            if (node is System.Windows.Controls.Primitives.ButtonBase) return;
        if (ItemsControl.ContainerFromElement(FolderList, source) is FrameworkElement { DataContext: TreeRow row })
            _storage.OpenFolder(row.Entry);
    }

    /// <summary>The visual parent, or the logical one for text parts (a Run is no Visual).</summary>
    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
            ? System.Windows.Media.VisualTreeHelper.GetParent(node)
            : LogicalTreeHelper.GetParent(node);

    /// <summary>Keyboard focus follows the selected row (after a collapse or a move to the parent).</summary>
    private void FocusSelectedRow()
    {
        if (FolderList.SelectedItem is { } row) FocusRow(row);
    }

    private void FocusRow(object row)
    {
        FolderList.ScrollIntoView(row);
        Dispatcher.BeginInvoke(() => (FolderList.ItemContainerGenerator.ContainerFromItem(row) as UIElement)?.Focus(),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Map_EntryActivated(object? sender, int folder) => _storage?.OpenFolder(folder);

    /// <summary>The legend lists the groups the map draws (each entry's Tag is its group).</summary>
    private void Map_GroupsShown(object? sender, EventArgs e)
    {
        foreach (var entry in Legend.Children.OfType<FrameworkElement>())
            if (entry.Tag is string name && Enum.TryParse<Optimizer.Core.Storage.FileGroup>(name, out var group))
                entry.Visibility = Map.Shows(group) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Crumbs_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is FolderCrumb crumb) _storage?.OpenFolder(crumb.Entry);
    }
}
