using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// The headings of a page as places for the keyboard: Ctrl+Down and Ctrl+Up go from one to the next, a page opened by the
/// search or a link starts at its title. A heading takes the focus only this way. It is no Tab stop: Tab goes on from it to
/// the first control under it, and a screen reader reads it with the line of text below.
/// </summary>
public static class Headings
{
    /// <summary>On a list that builds only the rows in view: some of its rows have a heading, so the next one can be further down.</summary>
    public static readonly DependencyProperty InRowsProperty = DependencyProperty.RegisterAttached("InRows", typeof(bool), typeof(Headings), new PropertyMetadata(false));

    public static bool GetInRows(DependencyObject list) => (bool)list.GetValue(InRowsProperty);
    public static void SetInRows(DependencyObject list, bool value) => list.SetValue(InRowsProperty, value);

    /// <summary>The visible headings in <paramref name="view"/>, from top to bottom.</summary>
    public static IReadOnlyList<TextBlock> Of(DependencyObject view) => [.. Under(view).OfType<TextBlock>().Where(IsHeading)];

    /// <summary>The first of them, the title of a page. It stands at the top: found without going through a long page.</summary>
    public static TextBlock? First(DependencyObject view) => Under(view).OfType<TextBlock>().FirstOrDefault(IsHeading);

    private static bool IsHeading(TextBlock t) => AutomationProperties.GetHeadingLevel(t) != AutomationHeadingLevel.None && !string.IsNullOrWhiteSpace(t.Text);

    /// <summary>The next heading after <paramref name="from"/> (1) or the one before it (-1), in the order of the page; null: there is none.</summary>
    public static TextBlock? Next(DependencyObject view, DependencyObject? from, int step)
    {
        TextBlock? before = null, last = null;
        var passed = from is null;
        // A table's row stands for the heading in it: down from it comes the next one, not its own.
        var row = from as TableRow;
        foreach (var e in Under(view))
        {
            if (ReferenceEquals(e, from))
            {
                if (step < 0) return before;
                passed = true;
                continue;
            }
            if (e is not TextBlock t || !IsHeading(t)) continue;
            if (passed && step > 0 && (row is null || !row.IsAncestorOf(t))) return t;
            before = t;
            last = t;
        }
        // Not found from its place (a control in a menu, a row scrolled away): from the start or the end of the page.
        return step > 0 ? null : from is null || !passed ? last : null;
    }

    /// <summary>On the way from <paramref name="from"/> to <paramref name="to"/> (null: the end of the page) <paramref name="list"/> is passed.</summary>
    internal static bool LiesBetween(DependencyObject view, DependencyObject? from, DependencyObject list, DependencyObject? to, int step)
    {
        var order = Under(view).ToList();
        var (start, at, end) = (from is null ? -1 : order.IndexOf(from), order.IndexOf(list), to is null ? -1 : order.IndexOf(to));
        if (step > 0) return at > start && (to is null || at < end);
        return (start < 0 || at < start) && (to is null || at > end);
    }

    /// <summary>
    /// Focuses a heading or any other text of the page, in view; <paramref name="help"/> is read after it, else the text below
    /// it. In a table its row takes the focus, so that the arrow keys go on from there.
    /// </summary>
    public static bool Focus(TextBlock text, string? help = null)
    {
        if (TableList.RowOf(text) is { } at)
        {
            at.List.FocusRow(at.List.ItemContainerGenerator.IndexFromContainer(at.Row));
            return at.Row.IsKeyboardFocused || ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(at.Row)), at.Row);
        }
        text.Focusable = true;
        KeyboardNavigation.SetIsTabStop(text, false);
        text.SetResourceReference(FrameworkElement.FocusVisualStyleProperty, "DefaultControlFocusVisualStyle");
        // A place's title keeps the focus while the place changes: the text it was given for the one before is no longer true.
        text.LostKeyboardFocus -= Clear;
        if (GetHasOurHelp(text)) ForgetHelp(text);
        if (AutomationProperties.GetHelpText(text).Length == 0 && (help ?? Below(text)) is { Length: > 0 } more)
        {
            AutomationProperties.SetHelpText(text, more);
            text.SetValue(HasOurHelpProperty, true);
            text.LostKeyboardFocus += Clear;
        }
        text.BringIntoView();
        return text.Focus() || ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(text)), text);

        static void Clear(object sender, KeyboardFocusChangedEventArgs e)
        {
            var text = (TextBlock)sender;
            text.LostKeyboardFocus -= Clear;
            ForgetHelp(text);
        }

        static void ForgetHelp(TextBlock text)
        {
            text.ClearValue(AutomationProperties.HelpTextProperty);
            text.ClearValue(HasOurHelpProperty);
        }
    }

    /// <summary>The help text of a heading is the one <see cref="Focus"/> gave it, and none of its own.</summary>
    private static readonly DependencyProperty HasOurHelpProperty = DependencyProperty.RegisterAttached("HasOurHelp", typeof(bool), typeof(Headings), new PropertyMetadata(false));

    private static bool GetHasOurHelp(DependencyObject text) => (bool)text.GetValue(HasOurHelpProperty);

    /// <summary>The line under a heading ("Try them from top to bottom"): the next text of the same panel.</summary>
    private static string? Below(TextBlock heading)
    {
        if (heading.Parent is not Panel panel) return null;
        return panel.Children.Cast<UIElement>().SkipWhile(c => !ReferenceEquals(c, heading)).Skip(1).FirstOrDefault(c => c.IsVisible) is TextBlock { Text: var text } next && !IsHeading(next) ? text : null;
    }

    /// <summary>Everything visible under <paramref name="parent"/>, from top to bottom.</summary>
    internal static IEnumerable<DependencyObject> Under(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { IsVisible: false }) continue;
            yield return child;
            foreach (var deeper in Under(child)) yield return deeper;
        }
    }
}
