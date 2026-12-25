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

    /// <summary>Under the word: a tip needs an element of the window as its place, and the page that shows the text is the one that knows where the word is.</summary>
    internal static void Place(Hyperlink link, ToolTip tip)
    {
        if (ReadingBox.Around(link) is not { } page || page.PlaceOf(link) is not { IsEmpty: false } place) return;
        tip.PlacementTarget = page;
        tip.PlacementRectangle = place;
        tip.Placement = PlacementMode.Bottom;
    }
}
