using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The name of a table's row with what stands before and after it, on one line: the name is cut off when the column is too
/// narrow, and the tags after it stay whole and close to it. Three children: before, the name, after.
/// </summary>
public class NameCell : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count != 3) throw new InvalidOperationException("NameCell takes what is before the name, the name, and what is after it.");
        var (before, name, after) = (InternalChildren[0], InternalChildren[1], InternalChildren[2]);
        var free = new Size(double.PositiveInfinity, availableSize.Height);
        before.Measure(free);
        after.Measure(free);
        var others = before.DesiredSize.Width + after.DesiredSize.Width;
        name.Measure(new Size(Math.Max(0, availableSize.Width - others), availableSize.Height));
        var width = others + name.DesiredSize.Width;
        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), InternalChildren.Cast<UIElement>().Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (before, name, after) = (InternalChildren[0], InternalChildren[1], InternalChildren[2]);
        var room = Math.Max(0, finalSize.Width - before.DesiredSize.Width - after.DesiredSize.Width);
        var named = Math.Min(room, name.DesiredSize.Width);
        before.Arrange(new Rect(0, 0, before.DesiredSize.Width, finalSize.Height));
        name.Arrange(new Rect(before.DesiredSize.Width, 0, named, finalSize.Height));
        after.Arrange(new Rect(before.DesiredSize.Width + named, 0, after.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
