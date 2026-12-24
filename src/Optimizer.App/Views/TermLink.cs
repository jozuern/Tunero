using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.Core.Docs;

namespace Optimizer.App.Views;

/// <summary>
/// A word of an explanation page with a dotted line under it: its tooltip explains it. Hover shows the tip, a click or Enter
/// opens it (Tab stops at the word like at a link), and screen readers get the sentences as the word's help text. The word
/// keeps the color of the text around it: it leads nowhere, so it is no link in the accent color.
/// </summary>
internal static class TermLink
{
    public static Hyperlink Create(string word, string text, Brush foreground, Brush line)
    {
        var tip = new ToolTip { Content = InfoTip.TipText(text) };
        var link = new Hyperlink(new Run(word)) { Foreground = foreground, ToolTip = tip, TextDecorations = Dotted(line) };
        AutomationProperties.SetName(link, Loc.Instance.Format("Docs_TermName", word));
        AutomationProperties.SetHelpText(link, text);
        var byHand = new InfoTip.ByHand(link, tip, () => Place(link, tip));
        link.Click += (_, _) =>
        {
            // The tip takes no focus: said once, so Enter answers with the explanation and not with silence.
            if (byHand.Toggle(Window.GetWindow(link))) Announcer.Say(text);
        };
        link.MouseLeave += byHand.Close;
        link.LostKeyboardFocus += byHand.Close;
        link.Unloaded += byHand.Close;
        link.KeyDown += byHand.KeyDown;
        return link;
    }

    private static TextDecorationCollection Dotted(Brush line)
    {
        var pen = new Pen(line, 1) { DashStyle = new DashStyle([1, 2], 0), DashCap = PenLineCap.Flat };
        return [new TextDecoration(TextDecorationLocation.Underline, pen, 2, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel)];
    }

    /// <summary>Under the word: a tip needs an element of the window as its place, and the page that draws the text is the one that knows where the word is.</summary>
    private static void Place(Hyperlink link, ToolTip tip)
    {
        if (Host(link) is not { } host || ((IContentHost)host).GetRectangles(link) is not { Count: > 0 } places) return;
        tip.PlacementTarget = host;
        tip.PlacementRectangle = places[0];
        tip.Placement = PlacementMode.Bottom;
    }

    private static UIElement? Host(Hyperlink link)
    {
        DependencyObject? at = link;
        while (at is FrameworkContentElement text) at = text.Parent;
        return at is null ? null : Find(at);

        static UIElement? Find(DependencyObject from)
        {
            if (from is UIElement and IContentHost and not System.Windows.Controls.TextBlock) return (UIElement)from;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
                if (Find(VisualTreeHelper.GetChild(from, i)) is { } found) return found;
            return null;
        }
    }
}
