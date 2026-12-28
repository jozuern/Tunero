using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Optimizer.App.Views;
using Optimizer.Core.Docs;
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;
using WpfBlock = System.Windows.Documents.Block;
using WpfInline = System.Windows.Documents.Inline;

namespace Optimizer.App.Services;

/// <summary>
/// Markdown -> FlowDocument: headings, paragraphs, lists, bold/italic, inline code and links only.
/// Web links (the sources of every page) are hyperlinks that open through the caller (the app opens them as the
/// signed-in user, never elevated); anything else stays text with its address in a tooltip.
/// </summary>
public static class MarkdownFlow
{
    // Bare addresses (the numbered sources at the end of every page) become links too.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAutoLinks().Build();

    /// <summary>From the edge of the box to its text.</summary>
    internal const double TextInset = 12;

    public static FlowDocument Render(string markdown, Brush foreground, Brush secondary, Brush codeBackground, Brush line, Action<string>? openLink = null,
        Brush? linkBrush = null, PageTerms? terms = null)
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 14,
            Foreground = foreground,
            // The right padding is the pane's gutter: the text ends where the header above it does, and the scroll bar
            // runs in the gutter instead of over the ends of the lines. The left one is room for the focus mark, which
            // ran through the first letters; the box itself stands as far out (Views/ReadingBox.cs), so the text does not move.
            PagePadding = new Thickness(TextInset, 0, 24, 24),
            TextAlignment = TextAlignment.Left,
            // The paragraphs' LineHeight holds for every line: by default a line grows to its tallest run, so the lines of
            // a registry path in the mono font stood further apart than the text around them.
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        var ctx = new Ctx(foreground, secondary, codeBackground, line, openLink, linkBrush, terms);
        foreach (var block in Markdown.Parse(markdown, Pipeline))
            if (Convert(block, ctx) is { } b) doc.Blocks.Add(b);
        return doc;
    }

    /// <summary>The section heading with one of these texts; null when the page has none.</summary>
    public static Paragraph? Heading(FlowDocument page, IReadOnlyCollection<string> texts) =>
        Headings(page).FirstOrDefault(p => texts.Contains(new TextRange(p.ContentStart, p.ContentEnd).Text.Trim()));

    /// <summary>The headings of a page, from top to bottom: only they are semibold as a whole.</summary>
    public static IReadOnlyList<Paragraph> Headings(FlowDocument page) => [.. page.Blocks.OfType<Paragraph>().Where(p => p.FontWeight == FontWeights.SemiBold)];

    /// <summary>The links and explained words of a page, from top to bottom.</summary>
    public static IReadOnlyList<Hyperlink> Links(FrameworkContentElement page) =>
        [.. LogicalTreeHelper.GetChildren(page).OfType<FrameworkContentElement>().SelectMany(c => c is Hyperlink link ? [link] : Links(c))];

    /// <summary>The words a page explains at their first place ("CSM"): its language, its id, and the terms shown so far.</summary>
    public sealed record PageTerms(TermCatalog Catalog, string Language, string? PageId)
    {
        internal HashSet<string> Used { get; } = new(StringComparer.Ordinal);
    }

    private sealed record Ctx(Brush Foreground, Brush Secondary, Brush CodeBackground, Brush Line, Action<string>? OpenLink, Brush? LinkBrush, PageTerms? Terms);

    /// <summary>A hyperlink for an http(s) address when the caller can open links; null otherwise.</summary>
    private static Hyperlink? WebLink(string? url, Ctx ctx)
    {
        if (ctx.OpenLink is not { } open || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return null;
        var link = new Hyperlink { NavigateUri = uri, ToolTip = uri.AbsoluteUri };
        if (ctx.LinkBrush is { } brush) link.Foreground = brush;
        link.RequestNavigate += (_, e) =>
        {
            open(e.Uri.AbsoluteUri);
            e.Handled = true;
        };
        return link;
    }

    private static WpfBlock? Convert(MdBlock block, Ctx ctx)
    {
        switch (block)
        {
            case HeadingBlock { Level: <= 1 } h:
                // Title: display face, generous size
                var title = new Paragraph
                {
                    FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                    FontSize = 20,
                    FontWeight = FontWeights.SemiBold,
                    LineHeight = 28,
                    Margin = new Thickness(0, 4, 0, 10),
                };
                AddInlines(title.Inlines, h.Inline, ctx with { Terms = null });
                return title;
            case HeadingBlock h:
                // Section: semibold in the text color with a hairline above, like the section headings of the pages. Not
                // smaller or paler than the body text, so the sections stand out when the reader skims the pane.
                var hp = new Paragraph
                {
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    LineHeight = 22,
                    BorderBrush = ctx.Line,
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(0, 16, 0, 0),
                    Margin = new Thickness(0, 16, 0, 4),
                };
                AddInlines(hp.Inlines, h.Inline, ctx with { Terms = null });
                return hp;
            case ParagraphBlock p:
                var para = new Paragraph { Margin = new Thickness(0, 0, 0, 8), LineHeight = 20 };
                AddInlines(para.Inlines, p.Inline, ctx);
                return para;
            case ListBlock l:
                var list = new List
                {
                    // Numbered steps keep their numbers; other lists have no marker (style rule: no bullet dots).
                    MarkerStyle = l.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.None,
                    Margin = new Thickness(0, 0, 0, 8),
                    Padding = new Thickness(l.IsOrdered ? 24 : 0, 0, 0, 0),
                };
                if (l.IsOrdered && int.TryParse(l.OrderedStart, out var start)) list.StartIndex = Math.Max(1, start);
                foreach (var item in l.OfType<ListItemBlock>())
                {
                    var li = new ListItem();
                    foreach (var child in item)
                        if (Convert(child, ctx) is { } c)
                        {
                            if (c is Paragraph cp) cp.Margin = new Thickness(0, 0, 0, l.IsOrdered ? 4 : 8);
                            li.Blocks.Add(c);
                        }
                    list.ListItems.Add(li);
                }
                return list;
            case ThematicBreakBlock:
                return new Paragraph(new Run(" ")) { BorderBrush = ctx.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
            case LeafBlock leaf when leaf.Lines.Count > 0:
                return new Paragraph(new Run(leaf.Lines.ToString())) { FontFamily = new FontFamily("Consolas, Cascadia Mono"), Background = ctx.CodeBackground };
            default:
                return null;
        }
    }

    private static void AddInlines(InlineCollection target, ContainerInline? container, Ctx ctx)
    {
        if (container is null) return;
        foreach (var inline in container)
            if (Convert(inline, ctx) is { } wpf) target.Add(wpf);
    }

    /// <summary>Plain text, with the terms in it that this page has not explained yet.</summary>
    private static WpfInline Words(string text, Ctx ctx)
    {
        if (ctx.Terms is not { } terms || terms.Catalog.In(text, terms.Language, terms.PageId, terms.Used) is not { Count: > 0 } places) return new Run(text);
        var span = new Span();
        var at = 0;
        foreach (var place in places)
        {
            if (place.Start > at) span.Inlines.Add(new Run(text[at..place.Start]));
            at = place.Start + place.Length;
            span.Inlines.Add(TermLink.Create(text[place.Start..at], place.Term.Text[terms.Language], ctx.Foreground, ctx.Secondary));
        }
        if (at < text.Length) span.Inlines.Add(new Run(text[at..]));
        return span;
    }

    private static WpfInline? Convert(MdInline inline, Ctx ctx)
    {
        switch (inline)
        {
            case LiteralInline lit:
                return Words(lit.Content.ToString(), ctx);
            case CodeInline code:
                return new Run(code.Content) { FontFamily = new FontFamily("Consolas, Cascadia Mono"), Background = ctx.CodeBackground, FontSize = 12 };
            case LineBreakInline:
                return new LineBreak();
            case EmphasisInline em:
                var span = em.DelimiterCount >= 2 ? (Span)new Bold() : new Italic();
                // Bold text is a name to look for on the screen ("Boot > Secure Boot"), not a word to explain.
                AddInlines(span.Inlines, em, ctx with { Terms = null });
                return span;
            case LinkInline link when !link.IsImage:
                Span text = WebLink(link.Url, ctx) ?? new Span { Foreground = ctx.Secondary, TextDecorations = TextDecorations.Underline, ToolTip = link.Url };
                AddInlines(text.Inlines, link, ctx with { Terms = null });
                if (text.Inlines.Count == 0) text.Inlines.Add(new Run(link.Url));
                return text;
            case AutolinkInline auto:
                if (WebLink(auto.Url, ctx) is { } autoLink)
                {
                    autoLink.FontSize = 12;
                    autoLink.Inlines.Add(new Run(auto.Url));
                    // A screen reader read the whole address, 110 characters for some sources: number and host instead.
                    var order = (auto.Parent?.ParentBlock?.Parent as ListItemBlock)?.Order ?? 0;
                    var host = autoLink.NavigateUri.Host;
                    AutomationProperties.SetName(autoLink, order > 0 ? Loc.Instance.Format("Docs_SourceName", order, host) : host);
                    return autoLink;
                }
                return new Run(auto.Url) { Foreground = ctx.Secondary, FontSize = 12 };
            case DelimiterInline d:
                // An unmatched "[" (for example in "[1][2]", which Markdig first tries as a reference link) stays text.
                var ds = new Span(new Run(d.ToLiteral()));
                AddInlines(ds.Inlines, d, ctx);
                return ds;
            case ContainerInline c:
                var s = new Span();
                AddInlines(s.Inlines, c, ctx);
                return s;
            default:
                Debug.WriteLine($"Markdown inline not rendered: {inline.GetType().Name}");
                return null;
        }
    }
}
