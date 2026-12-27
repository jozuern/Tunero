using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// What is about to change, with every exact value, before anything is written. With a <see cref="ChangeSheet"/> it stays
/// the same window to the end: the rows get their marks while the changes are made, then the result with its undo.
/// </summary>
public partial class ConfirmWindow : FluentWindow
{
    /// <summary>Work that ends sooner goes from the question straight to the result: a progress bar for a tenth of a second only flickers.</summary>
    internal static readonly TimeSpan ShowProgressAfter = TimeSpan.FromMilliseconds(400);

    /// <summary>The width of the full view's list: the value columns stand beside the titles of the rows.</summary>
    private const double WideWidth = 920;

    private readonly bool _needsAck;
    private readonly bool _canApply;
    private readonly ChangeSheet? _sheet;

    /// <summary>What the window shows, for the developer switches.</summary>
    internal ChangeSheet? Sheet => _sheet;
    private readonly bool _isUndo;
    private readonly ScrollViewer ContentScroll;
    private DispatcherTimer? _progress;
    private TaskCompletionSource<ConfirmResult?>? _answer;
    private IntPtr _ownerOff;

    /// <summary>
    /// One line of the table; <see cref="Unchanged"/> when the value already is what the change writes (After then says
    /// so). A list of choices (the review before a build) has no "now" values: the new value then takes the room of both
    /// columns.
    /// </summary>
    /// <param name="Kept">A setting the change takes along: After is its value, in the same type as Before, and not the words "Already set".</param>
    /// <param name="InWords">The target has a name (<see cref="ChangeLine.Label"/>) and is no path: the row uses the font of the texts.</param>
    internal sealed record Row(string Target, string Before, string After, bool Unchanged, bool InWords, bool ListOnly = false, bool Kept = false)
    {
        public bool SaysAlreadySet => Unchanged && !Kept;
        public int AfterColumn => ListOnly ? 1 : 2;
        public int AfterSpan => ListOnly ? 2 : 1;

        /// <summary>"Now: " and "New: " in front of the values, for a list where a heading over the columns would be far away.</summary>
        public string BeforeLabel { get; init; } = "";
        public string AfterLabel { get; init; } = "";
    }

    public ConfirmWindow(ConfirmRequest request)
    {
        InitializeComponent();
        (_sheet, _isUndo) = (request.Sheet, request.IsUndo);
        DataContext = _sheet;
        if (_sheet is { IsBatch: true, ShowsValues: true }) Width = WideWidth;
        ContentList.ApplyTemplate();
        ContentScroll = (ScrollViewer)ContentList.Template.FindName("Scroll", ContentList);
        Services.TextScale.ApplyTo(this, Root);
        Loaded += (_, _) => DialogFit.ToWorkArea(this);
        Loaded += (_, _) => IconButtonNames.Apply(this);
        DialogFit.StopWhileScrolling(ContentScroll);
        System.Windows.Automation.AutomationProperties.SetName(ContentScroll, request.Title);
        TitleText.Text = request.Title;
        Title = request.Title;
        SummaryText.Text = request.Summary;
        SummaryText.Visibility = string.IsNullOrWhiteSpace(request.Summary) ? Visibility.Collapsed : Visibility.Visible;
        NoticeText.Text = request.Notice ?? "";
        NoticeText.Visibility = request.Notice is null || request.IsUndo ? Visibility.Collapsed : Visibility.Visible;
        BadgeList.ItemsSource = request.Badges;
        BadgeList.Visibility = request.Badges.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        DurationNote.Content = request.Duration;
        DurationNote.Visibility = request.Duration is null ? Visibility.Collapsed : Visibility.Visible;
        // Every value already is what the change writes: applying would only save a backup of the same values. The blue bar
        // then says it all: no red reasons why it cannot be applied, no warnings about what it would do.
        var nothingToDo = NothingToApply(request);
        var (blocks, warnings) = Notes(request, nothingToDo);
        BlockList.ItemsSource = blocks;
        BlockList.Visibility = blocks.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        WarningList.ItemsSource = warnings;
        WarningList.Visibility = warnings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        // Without a bar the group and its margin go too, so the space under the tags stays the same.
        FirstNote.Message = request.Note ?? "";
        FirstNote.IsOpen = request.Note is not null && !nothingToDo && request.Blocks.Count == 0;
        NoteBars.Visibility = blocks.Count == 0 && warnings.Count == 0 && !nothingToDo && !FirstNote.IsOpen ? Visibility.Collapsed : Visibility.Visible;
        ItemNames.ItemsSource = request.Items;
        ItemsHeader.Text = Loc.Instance.Format("Confirm_ItemsHeader", request.Items.Count);
        ItemsPanel.Visibility = request.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var rows = RowsOf(request.Changes);
        ChangeList.ItemsSource = rows;
        if (ListsChoicesOnly(request))
        {
            ChangeList.ItemsSource = rows = rows.Select(r => r with { ListOnly = true, InWords = true }).ToList();
            ColumnHeader.Visibility = Visibility.Collapsed;
        }
        var (before, after) = ColumnKeys(request);
        NowHeader.Text = Loc.Instance[before];
        NewHeader.Text = Loc.Instance[after];
        ApplyButton.Content = request.Primary ?? Loc.Instance[request.IsUndo ? "Confirm_Undo" : "Confirm_Apply"];
        NothingToDo.IsOpen = nothingToDo;
        _canApply = request.Blocks.Count == 0 && !nothingToDo;
        ApplyButton.Visibility = nothingToDo ? Visibility.Collapsed : Visibility.Visible;
        // Nothing to apply says it all (the blue bar): no footer about the red notes, and the only button closes, since
        // there is nothing to cancel.
        if (nothingToDo) CancelButton.Content = Loc.Instance["Common_Close"];
        FooterText.Text = nothingToDo ? ""
            : request.Blocks.Count > 0 ? Loc.Instance["Confirm_Blocked"]
            : request.Footer ?? Loc.Instance[request.IsUndo ? "Confirm_UndoKeeps" : "Confirm_Backup"];
        _needsAck = request.AntiCheatWarning is not null;
        // The acknowledgement only matters while the change can be made at all.
        AntiCheatAck.Visibility = _needsAck && _canApply ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton.IsEnabled = _canApply && !_needsAck;
        // Enter applies only a change without notes: one that warns (data it deletes, Windows' start, a preview) is applied
        // with a click or Tab to Apply, after the notes were in view. The focus starts on the button Enter would press, so a
        // screen reader reads the dialog from there and Tab order stays the reading order.
        ApplyButton.IsDefault = warnings.Count == 0 && blocks.Count == 0;
        // The simple view (the default for new users): the registry table is one click away, not the first thing
        // read when deciding whether a change is safe, nor whether to undo it. A change with nothing to apply and a list
        // somebody opened to read it keep it open.
        if (!request.ViewOnly && !nothingToDo && !(_sheet?.ShowsValues ?? (request.IsUndo || ShowsValues()))) ShowChanges(false, request.Changes.Count);
        if (request.ViewOnly)
        {
            // What Tunero wrote and what it keeps to write back: the Changes page's way to read a change without Undo.
            ApplyButton.Visibility = Visibility.Collapsed;
            ApplyButton.IsDefault = false;
            CancelButton.Content = Loc.Instance["Common_Close"];
            CancelButton.IsDefault = true;
            FooterText.Text = request.Footer ?? "";
        }
        if (_sheet is not null) AttachSheet(_sheet, request);
        Loaded += (_, _) => FocusStart();
    }

    /// <summary>
    /// The lines of the table. A value that already is what the change writes says so instead of repeating the number, and goes
    /// below the real changes: "0" under Now and New read like a change. A setting the change takes along shows its value on
    /// both sides: that it stays is what the line is for.
    /// </summary>
    internal static List<Row> RowsOf(IEnumerable<ChangeLine> changes) => changes
        .Select(c => c.Kept
            ? new Row(ChangeRunner.ShortTarget(c), Show(c.Before), Show(c.After), true, InWords(c), Kept: true)
            : IsUnchanged(c)
            ? new Row(ChangeRunner.ShortTarget(c), Show(c.Before), Loc.Instance["Confirm_AlreadySet"], true, InWords(c))
            : new Row(ChangeRunner.ShortTarget(c), Show(c.Before), Show(c.After), false, InWords(c)))
        .OrderBy(r => r.Unchanged)
        .ToList();

    /// <summary>
    /// The names of the two value columns. An undo lists what Tunero wrote and what it kept, not what is there now: a value
    /// somebody changed since is another one, and Undo leaves it alone.
    /// </summary>
    internal static (string Before, string After) ColumnKeys(ConfirmRequest request) =>
        request.ViewOnly ? ("Confirm_SetByTunero", "Confirm_Original")
        : request.IsUndo ? ("Confirm_SetByTunero", "Confirm_Restore")
        : ("Confirm_Now", "Confirm_New");

    internal static bool InWords(ChangeLine c) => c.Label?.Key is { } key && !key.StartsWith("target.registry", StringComparison.Ordinal);

    /// <summary>The button with the focus when the dialog opens: the one Enter presses, Cancel where nothing takes Enter.</summary>
    private Wpf.Ui.Controls.Button StartButton => ApplyButton.IsDefault && ApplyButton.IsEnabled ? ApplyButton : CancelButton;

    /// <summary>A change (not an undo) whose every line writes the value that is already there.</summary>
    internal static bool NothingToApply(ConfirmRequest request) =>
        !request.IsUndo && request.Changes.Count > 0 && request.Changes.All(IsUnchanged);

    /// <summary>
    /// A list of choices (the review before a build): no line has a "now" value. A registry value that exists without data
    /// is not one of them, it reads "empty" (<see cref="StoredValue.Display"/>).
    /// </summary>
    internal static bool ListsChoicesOnly(ConfirmRequest request) =>
        request.Changes.Count > 0 && request.Changes.All(c => c.Before.Length == 0);

    /// <summary>The reasons it cannot be applied and the warnings, the anti-cheat one last; none when there is nothing to apply.</summary>
    internal static (IReadOnlyList<string> Blocks, IReadOnlyList<string> Warnings) Notes(ConfirmRequest request, bool nothingToDo) =>
        nothingToDo ? ([], [])
            : (request.Blocks, request.AntiCheatWarning is null ? request.Warnings : [.. request.Warnings, request.AntiCheatWarning]);

    /// <summary>
    /// The line writes the value that is already there. Lines without a readable current value (a command, an unknown
    /// value) always count as a change.
    /// </summary>
    private static bool IsUnchanged(ChangeLine c) =>
        c.Before.Length > 0 && c.Before != "?" && string.Equals(c.Before, c.After, StringComparison.Ordinal);

    /// <summary>Placeholders in the current language, also inside combined values ("Key=(not set), Key2=0").</summary>
    private static string Show(string value)
    {
        var lang = Loc.Instance.Language;
        var labels = Optimizer.Core.Docs.Labels.Current;
        return labels.Display(lang, value).Replace("(not set)", labels.Get(lang, "value.notSet"), StringComparison.Ordinal)
            .Replace("(driver default)", labels.Get(lang, "value.driverDefault"), StringComparison.Ordinal);
    }

    public bool Acknowledged => AntiCheatAck.IsChecked == true;

    private void AntiCheat_Changed(object sender, RoutedEventArgs e) => ApplyButton.IsEnabled = _canApply && (!_needsAck || Acknowledged);

    /// <summary>The exact values are open in the full view and one click away in the simple one.</summary>
    private static bool ShowsValues() =>
        (Application.Current?.MainWindow?.DataContext as MainViewModel)?.FullView ?? true;

    private void ShowChanges(bool shown, int count)
    {
        var v = shown ? Visibility.Visible : Visibility.Collapsed;
        ChangesHeader.Visibility = v;
        ChangesSeparator.Visibility = v;
        ChangeList.Visibility = v;
        if (ColumnHeader.Tag is null) ColumnHeader.Tag = ColumnHeader.Visibility;
        ColumnHeader.Visibility = shown ? (Visibility)ColumnHeader.Tag : Visibility.Collapsed;
        ShowChangesButton.Content = Loc.Instance.Format("Confirm_ShowChanges", count);
        ShowChangesButton.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowChanges_Click(object sender, RoutedEventArgs e)
    {
        ShowChanges(true, 0);
        // The window grew downward with the table: back up from under the taskbar.
        DialogFit.ToWorkArea(this);
        ContentScroll.ScrollToVerticalOffset(ChangesHeader.TranslatePoint(new Point(0, 0), ContentItem).Y);
        // The link had the focus and is gone: on to the values where they scroll, else to the button the dialog opened with.
        if (!ContentScroll.Focusable || !ContentScroll.Focus()) StartButton.Focus();
    }
}

/// <summary>
/// The value lines of a row of the list, in the order of the table of a single change. Built for the rows in view only,
/// with what each side is in words: a list can have changes to make beside changes to undo.
/// </summary>
internal sealed class SheetValues : IValueConverter
{
    public static readonly SheetValues Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not SheetRow row) return null;
        var (before, after) = row.TakesBack ? ("Sheet_ValueSet", "Sheet_ValueBack") : ("Sheet_ValueNow", "Sheet_ValueNew");
        return ConfirmWindow.RowsOf(row.Values).Select(v => v.Before.Length == 0 ? v with { AfterLabel = Label(after) }
            : v with { BeforeLabel = Label(before), AfterLabel = v.SaysAlreadySet ? "" : Label(after) }).ToList();

        static string Label(string key) => Loc.Instance.Format(key, "");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
