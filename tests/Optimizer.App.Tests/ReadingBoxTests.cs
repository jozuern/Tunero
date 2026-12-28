using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.Views;
using Optimizer.Core.Docs;

namespace Optimizer.App.Tests;

/// <summary>
/// The explanation as a text to read: its sections and links by keyboard, and what stays when it is drawn again. The box is
/// laid out in a window that is never shown (without WS_VISIBLE), so nothing appears on the desktop.
/// </summary>
public sealed class ReadingBoxTests
{
    [Fact]
    public void TheSectionsFollowEachOtherInBothDirections() => Host(box =>
    {
        var headings = MarkdownFlow.Headings(box.Document);
        Assert.Equal(6, headings.Count);
        foreach (var heading in headings.Skip(1))
        {
            Assert.True(box.GoToSection(1));
            Assert.Same(heading, box.CaretPosition.Paragraph);
        }
        Assert.False(box.GoToSection(1));
        foreach (var heading in headings.SkipLast(1).Reverse())
        {
            Assert.True(box.GoToSection(-1));
            Assert.Same(heading, box.CaretPosition.Paragraph);
        }
        // From the text under a heading back to it, not to the one above.
        box.CaretPosition = ((Paragraph)headings[3].NextBlock).ContentEnd;
        Assert.True(box.GoToSection(-1));
        Assert.Same(headings[3], box.CaretPosition.Paragraph);
    });

    [Fact]
    public void ASectionComesToTheTopOfTheView() => Host(box =>
    {
        box.GoToSection(1);
        box.UpdateLayout();
        var heading = box.CaretPosition.Paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        Assert.InRange(heading.Top, 0, 24);
    });

    /// <summary>WPF has no Tab stops inside a text box: without this the sources and the explained words were out of reach.</summary>
    [Fact]
    public void TabGoesThroughLinksAndExplainedWords() => Host(box =>
    {
        var links = MarkdownFlow.Links(box.Document);
        Assert.Equal(7, links.Count);   // the first CSM and six links
        box.Focus();
        foreach (var link in links)
        {
            Assert.True(box.GoToLink(forward: true));
            Assert.True(TheFocusIsOn(box, link));
        }
        Assert.False(box.GoToLink(forward: true));
        foreach (var link in links.SkipLast(1).Reverse())
        {
            Assert.True(box.GoToLink(forward: false));
            Assert.True(TheFocusIsOn(box, link));
        }
        // From the first one back to the text, and from there out of the page
        box.GoToLink(forward: false);
        Assert.True(TheFocusIsOn(box, box));
        Assert.False(box.GoToLink(forward: false));
    });

    [Fact]
    public void FromTheTextTabGoesToTheNextLinkBelow() => Host(box =>
    {
        box.Focus();
        box.GoToSection(1);
        box.GoToSection(1);
        Assert.True(box.GoToLink(forward: true));
        Assert.True(TheFocusIsOn(box, MarkdownFlow.Links(box.Document).Single(l => l.NavigateUri?.AbsolutePath == "/3")));
    });

    /// <summary>A new theme or the end of a scan draws the page again: who is reading stays there. Another page starts at its top.</summary>
    [Fact]
    public void TheSamePageDrawnAgainKeepsThePlace() => Host(box =>
    {
        box.GoToSection(1);
        box.GoToSection(1);
        box.UpdateLayout();
        var (offset, place) = (box.VerticalOffset, box.Document.ContentStart.GetOffsetToPosition(box.CaretPosition));
        Assert.True(offset > 100);
        box.Show(Page(), samePage: true);
        Settle(box);
        Assert.Equal(place, box.Document.ContentStart.GetOffsetToPosition(box.CaretPosition));
        Assert.Equal(offset, box.VerticalOffset, 1.0);
        box.Show(Page());
        Settle(box);
        Assert.Equal(0, box.VerticalOffset);
    });

    /// <summary>The page keeps the gutter for the scroll bar, which a RichTextBox replaces with its own padding.</summary>
    [Fact]
    public void ThePageKeepsItsPadding() => Host(box =>
    {
        var own = new Thickness(MarkdownFlow.TextInset, 0, 24, 24);
        Assert.Equal(own, box.Document.PagePadding);
        box.Show(Page());
        Settle(box);
        Assert.Equal(own, box.Document.PagePadding);
    });

    /// <summary>The tip of an explained word opens under the word, not at the edge of the page.</summary>
    [Fact]
    public void TheTipOfAWordIsUnderIt() => Host(box =>
    {
        var word = MarkdownFlow.Links(box.Document)[0];
        var tip = (ToolTip)word.ToolTip;
        TermLink.Place(word, tip);
        Assert.Same(box, tip.PlacementTarget);
        var place = box.PlaceOf(word);
        Assert.Equal(place, tip.PlacementRectangle);
        Assert.InRange(place.Width, 10, 60);
        Assert.InRange(place.Top, 20, 120);
    });

    [Fact]
    public void ThePageCanBeCopiedAsText() => Host(box =>
    {
        Assert.StartsWith("Section 1", box.PlainText, StringComparison.Ordinal);
        Assert.Contains("Link 6", box.PlainText, StringComparison.Ordinal);
        box.Show(null);
        Assert.Equal("", box.PlainText);
    });

    private static bool TheFocusIsOn(ReadingBox box, DependencyObject element) =>
        ReferenceEquals(Keyboard.FocusedElement ?? FocusManager.GetFocusedElement(FocusManager.GetFocusScope(box)), element);

    private static FlowDocument Page() => MarkdownFlow.Render(
        string.Join("\n", Enumerable.Range(1, 6).Select(i => $"## Section {i}\n\nThe CSM is off. {string.Concat(Enumerable.Repeat("Many words follow here. ", 30))}[Link {i}](https://example.com/{i})\n")),
        Brushes.Black, Brushes.Gray, Brushes.White, Brushes.Gray, _ => { }, terms: new MarkdownFlow.PageTerms(TermCatalog.Current, "en", null));

    private static void Settle(ReadingBox box) => Dispatcher.CurrentDispatcher.Invoke(box.UpdateLayout, DispatcherPriority.ApplicationIdle);

    private static void Host(Action<ReadingBox> test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var box = new ReadingBox { Width = 400, Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                box.Show(Page());
                var root = new Border { Child = box };
                FocusManager.SetIsFocusScope(root, true);   // as a window is
                using var source = new HwndSource(new HwndSourceParameters("test") { WindowStyle = 0, Width = 400, Height = 300 }) { RootVisual = root };
                Settle(box);
                test(box);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
