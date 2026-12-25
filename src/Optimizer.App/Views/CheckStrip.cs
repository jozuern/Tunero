using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;

namespace Optimizer.App.Views;

/// <summary>
/// The scan at a glance: one bar per check, the problems tall and in the caution color, then what is worth a look, what
/// is still being read or could not be read, and what passed. The pointer on a bar names the check and a click opens it. The counts next to it say
/// the same in words and are the way for the keyboard: sixty Tab stops would be one too many, so the strip is none.
/// </summary>
public sealed class CheckStrip : FrameworkElement
{
    private const double BarWidth = 5;
    private const double Gap = 3;
    private const double RowHeight = 28;
    private const double RowGap = 8;
    private const double Radius = 1.5;

    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(nameof(Bars), typeof(IReadOnlyList<CheckBar>), typeof(CheckStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((CheckStrip)d).Point(-1)));

    /// <summary>Runs with the bar that was clicked.</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(CheckStrip));

    private static readonly DependencyProperty ProblemBrushProperty = BrushProperty("ProblemBrush");
    private static readonly DependencyProperty NoteBrushProperty = BrushProperty("NoteBrush");
    private static readonly DependencyProperty UnreadBrushProperty = BrushProperty("UnreadBrush");
    private static readonly DependencyProperty PassedBrushProperty = BrushProperty("PassedBrush");

    private readonly ToolTip _tip = new() { Placement = PlacementMode.Top };
    private int _pointed = -1;

    public CheckStrip()
    {
        SetResourceReference(ProblemBrushProperty, "SystemFillColorCautionBrush");
        SetResourceReference(NoteBrushProperty, "AccentFillColorDefaultBrush");
        SetResourceReference(UnreadBrushProperty, "ControlStrongStrokeColorDefaultBrush");
        SetResourceReference(PassedBrushProperty, "SystemFillColorSuccessBrush");
        ToolTipService.SetInitialShowDelay(this, 200);
    }

    public IReadOnlyList<CheckBar>? Bars
    {
        get => (IReadOnlyList<CheckBar>?)GetValue(BarsProperty);
        set => SetValue(BarsProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    private static DependencyProperty BrushProperty(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(CheckStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How many bars stand in one row of this width; the rest goes on in the next one.</summary>
    internal static int PerRow(double width) => double.IsInfinity(width) ? int.MaxValue : Math.Max(1, (int)((width + Gap) / (BarWidth + Gap)));

    /// <summary>The place of a bar, its foot on the row's lower edge.</summary>
    internal static Rect PlaceOf(int index, int perRow, CheckResult result)
    {
        var height = result switch { CheckResult.Problem => 28.0, CheckResult.Note => 20.0, _ => 12.0 };
        var (row, column) = Math.DivRem(index, perRow);
        return new Rect(column * (BarWidth + Gap), row * (RowHeight + RowGap) + RowHeight - height, BarWidth, height);
    }

    /// <summary>The bar at a point: its whole column counts, a bar alone is too thin to hit. -1: none.</summary>
    internal static int IndexAt(Point at, int perRow, int count)
    {
        var column = (int)(at.X / (BarWidth + Gap));
        var row = (int)(at.Y / (RowHeight + RowGap));
        var index = row * perRow + column;
        return at.X < 0 || at.Y < 0 || column >= perRow || index >= count ? -1 : index;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Bars is not { Count: > 0 } bars) return default;
        var perRow = PerRow(availableSize.Width);
        var rows = (bars.Count + perRow - 1) / perRow;
        return new Size(Math.Min(bars.Count, perRow) * (BarWidth + Gap) - Gap, rows * (RowHeight + RowGap) - RowGap);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Bars is not { Count: > 0 } bars) return;
        // The gaps belong to the bars beside them: without a background the pointer would fall through.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var perRow = PerRow(RenderSize.Width);
        var outline = new Pen((Brush)GetValue(UnreadBrushProperty), 1);
        for (var i = 0; i < bars.Count; i++)
        {
            var place = PlaceOf(i, perRow, bars[i].Result);
            switch (bars[i].Result)
            {
                case CheckResult.Problem:
                    drawing.DrawRoundedRectangle((Brush)GetValue(ProblemBrushProperty), null, place, Radius, Radius);
                    break;
                case CheckResult.Note:
                    drawing.DrawRoundedRectangle((Brush)GetValue(NoteBrushProperty), null, place, Radius, Radius);
                    break;
                case CheckResult.Reading or CheckResult.Unread:
                    // Half a pixel in, so the line is one sharp pixel.
                    drawing.DrawRoundedRectangle(null, outline, new Rect(place.X + 0.5, place.Y + 0.5, place.Width - 1, place.Height - 1), Radius, Radius);
                    break;
                default:
                    drawing.PushOpacity(i == _pointed ? 1 : 0.5);
                    drawing.DrawRoundedRectangle((Brush)GetValue(PassedBrushProperty), null, place, Radius, Radius);
                    drawing.Pop();
                    break;
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point(At(e));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Point(-1);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (At(e) is >= 0 and var index && Command is { } command && command.CanExecute(Bars![index])) command.Execute(Bars[index]);
    }

    private int At(MouseEventArgs e) => IndexAt(e.GetPosition(this), PerRow(RenderSize.Width), Bars?.Count ?? 0);

    private void Point(int index)
    {
        if (index == _pointed) return;
        _pointed = index;
        InvalidateVisual();
        if (index < 0 || Bars is not { } bars)
        {
            ToolTip = null;
            return;
        }
        _tip.Content = bars[index].Title;
        _tip.PlacementRectangle = PlaceOf(index, PerRow(RenderSize.Width), CheckResult.Problem);
        ToolTip = _tip;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>A picture with a name (the counts).</summary>
    private sealed class Peer(CheckStrip owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(CheckStrip);
    }
}
