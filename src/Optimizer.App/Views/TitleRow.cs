using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The first row of <see cref="PageHeader"/>: the title, and the page's command at the right edge. Where both do not fit
/// beside each other (a small window with large text and several buttons) the command stands under the title, at its left:
/// a column that only takes what is left would squeeze the title until it breaks inside a word.
/// </summary>
public class TitleRow : Panel
{
    private const double Beside = 16, Under = 8;

    private bool _stacked;

    private UIElement? Title => InternalChildren.Count > 0 ? InternalChildren[0] : null;

    private UIElement? Command => InternalChildren.Count > 1 ? InternalChildren[1] : null;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Title is not { } title) return default;
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        title.Measure(free);
        Command?.Measure(free);
        var command = Command?.DesiredSize ?? default;
        if (command.Width == 0)
        {
            _stacked = false;
            title.Measure(availableSize);
            return title.DesiredSize;
        }

        _stacked = title.DesiredSize.Width + Beside + command.Width > availableSize.Width;
        if (!_stacked) return new Size(title.DesiredSize.Width + Beside + command.Width, Math.Max(title.DesiredSize.Height, command.Height));
        title.Measure(availableSize);
        Command!.Measure(availableSize);
        return new Size(Math.Max(title.DesiredSize.Width, Command.DesiredSize.Width), title.DesiredSize.Height + Under + Command.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Title is not { } title) return finalSize;
        var command = Command?.DesiredSize ?? default;
        if (_stacked)
        {
            title.Arrange(new Rect(0, 0, finalSize.Width, title.DesiredSize.Height));
            Command!.Arrange(new Rect(new Point(0, title.DesiredSize.Height + Under), command));
            return finalSize;
        }

        title.Arrange(new Rect(0, 0, command.Width == 0 ? finalSize.Width : Math.Max(0, finalSize.Width - Beside - command.Width), finalSize.Height));
        Command?.Arrange(new Rect(Math.Max(0, finalSize.Width - command.Width), 0, command.Width, finalSize.Height));
        return finalSize;
    }
}
