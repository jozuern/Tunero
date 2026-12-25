using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.App.Services;

namespace Optimizer.App.Views;

/// <summary>
/// A page of text to read: the explanation in the details pane, a report. It has a caret like any text, so the arrow keys
/// go through it by line, word and letter, Shift marks, Ctrl+C copies, and a screen reader reads each line on the way; the
/// viewer WPF has for documents only scrolls with the arrow keys and reads nothing. Nothing can be typed, links and
/// explained words work as before. Its look (no border of its own, a focus mark) is in App.xaml.
/// </summary>
public sealed class ReadingBox : RichTextBox
{
    public ReadingBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = true;
        // Links and explained words take the mouse and Tab
        IsDocumentEnabled = true;
        IsUndoEnabled = false;
        AllowDrop = false;
    }

    /// <summary>
    /// Shows a page, from its start; null empties the box. <paramref name="samePage"/>: the page shown now, drawn again
    /// (a new theme, a scan that ended): the caret and the view stay where the reader is.
    /// </summary>
    internal void Show(FlowDocument? page, bool samePage = false)
    {
        var place = samePage ? Document.ContentStart.GetOffsetToPosition(CaretPosition) : 0;
        var scrolled = samePage ? VerticalOffset : 0;
        _padding = page?.PagePadding;
        Document = page ?? new FlowDocument();
        KeepPadding();
        if (place > 0 && Document.ContentStart.GetPositionAtOffset(place) is { } at) CaretPosition = at;
        if (scrolled <= 0)
        {
            ScrollToHome();
            return;
        }
        Dispatcher.BeginInvoke(() =>
        {
            if (ReferenceEquals(Document, page)) ScrollToVerticalOffset(scrolled);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>The section after (1) or before (-1) the caret: it goes to the top of the view, the caret to its heading. False: there is none.</summary>
    internal bool GoToSection(int step)
    {
        var headings = MarkdownFlow.Headings(Document);
        // From inside a heading the one before is the one above it; from the text under it, the heading itself.
        var next = step > 0
            ? headings.FirstOrDefault(h => h.ContentStart.CompareTo(CaretPosition) > 0)
            : headings.LastOrDefault(h => h.ContentEnd.CompareTo(CaretPosition) < 0);
        if (next is null)
        {
            if (step > 0 || CaretPosition.CompareTo(Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward)) <= 0) return false;
            // Above the first heading: the start of the page
            CaretPosition = Document.ContentStart;
            ScrollToHome();
            return true;
        }
        GoTo(next);
        return true;
    }

    /// <summary>The same for the keys: the heading is read out, or that there is none left. A link that had the focus gives it back to the text.</summary>
    internal void ReadSection(int step)
    {
        if (FocusedLink is not null) Focus();
        Announcer.Say(GoToSection(step) ? TextOf(CaretPosition.Paragraph) : Loc.Instance["Keys_NoMoreSections"]);
    }

    /// <summary>Puts the caret in front of <paramref name="block"/> and the block at the top of the view, with what follows it in sight.</summary>
    internal void GoTo(Block block)
    {
        CaretPosition = block.ContentStart;
        UpdateLayout();
        var at = block.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (!at.IsEmpty) ScrollToVerticalOffset(VerticalOffset + at.Top - 8);
    }

    private Thickness? _padding;

    /// <summary>A RichTextBox gives every page it takes its own padding of 5 px at the sides, also when its template comes: the text ran under the scroll bar.</summary>
    private void KeepPadding()
    {
        if (_padding is { } own) Document.PagePadding = own;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        KeepPadding();
    }

    /// <summary>Where a word of the page is in this box; its first line when it breaks.</summary>
    internal Rect PlaceOf(Inline word)
    {
        var start = word.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        var end = word.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        return !start.IsEmpty && !end.IsEmpty && Math.Abs(start.Top - end.Top) < 1 ? Rect.Union(start, end) : start;
    }

    private Hyperlink? FocusedLink => (Keyboard.FocusedElement ?? FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this))) as Hyperlink;

    /// <summary>
    /// Tab and Shift+Tab through the links and explained words: from the text to the first one after the caret, from one to
    /// the next. False: there is none on that way, and Tab leaves the page. WPF knows no stops inside a text box.
    /// </summary>
    internal bool GoToLink(bool forward)
    {
        var links = MarkdownFlow.Links(Document).Where(l => l is { Focusable: true, IsEnabled: true }).ToList();
        var at = FocusedLink is { } focused ? links.IndexOf(focused) : -1;
        if (at == 0 && !forward)
        {
            // Back from the first one: the text itself (Focus alone leaves a window that is not in front as it was)
            if (!Focus()) FocusManager.SetFocusedElement(FocusManager.GetFocusScope(this), this);
            return true;
        }
        var next = at >= 0 ? links.ElementAtOrDefault(forward ? at + 1 : at - 1) : forward ? links.FirstOrDefault(l => l.ContentStart.CompareTo(CaretPosition) >= 0) : null;
        if (next is null) return false;
        // The caret goes along: the arrow keys read on from the link.
        CaretPosition = next.ContentStart;
        next.Focus();
        next.BringIntoView();
        return true;
    }

    /// <summary>
    /// Tab goes through the links. Ctrl+Down and Ctrl+Up: the next and the previous section, as on the pages (<see cref="Headings"/>);
    /// in the main window its own handler does the same before the key gets here. An arrow key on a link goes on in the text.
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift) e.Handled = GoToLink(Keyboard.Modifiers == ModifierKeys.None);
        else if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown && FocusedLink is not null) Focus();
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Down or Key.Up)
        {
            ReadSection(e.Key == Key.Down ? 1 : -1);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    /// <summary>The page this text, link or box belongs to; null for anything else.</summary>
    internal static ReadingBox? Around(DependencyObject element)
    {
        for (DependencyObject? e = element; e is not null; e = LogicalTreeHelper.GetParent(e))
            if (e is ReadingBox page) return page;
        return null;
    }

    /// <summary>All of the page as plain text; empty without one.</summary>
    internal string PlainText => ClipboardText.WithoutBreaks(new TextRange(Document.ContentStart, Document.ContentEnd).Text).Trim();

    private static string? TextOf(Paragraph? line) => line is null ? null : new TextRange(line.ContentStart, line.ContentEnd).Text;
}
