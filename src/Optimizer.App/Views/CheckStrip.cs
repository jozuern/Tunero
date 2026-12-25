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
    private BarGrid _grid = BarGrid.For(0, double.PositiveInfinity);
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

    /// <summary>Where the bars stand: so many in a row, and so many pixels from one to the next.</summary>
    internal readonly record struct BarGrid(int Count, int PerRow, int Step)
    {
        private const int Widest = 8, Narrowest = 5;

        private static int GapOf(int step) => step == Widest ? 3 : 2;

        private static int Fit(double width, int step) => double.IsInfinity(width) ? int.MaxValue : Math.Max(1, (int)((width + GapOf(step)) / step));

        /// <summary>
        /// As few rows as the narrowest bars need, and then the widest bars that fit into them: with one width for every PC,
        /// the sixty-first check stood alone in a second row and looked like a mistake.
        /// </summary>
        public static BarGrid For(int count, double width)
        {
            var rows = RowsOf(count, Fit(width, Narrowest));
            var step = Widest;
            while (step > Narrowest && RowsOf(count, Fit(width, step)) > rows) step--;
            return new BarGrid(count, Fit(width, step), step);
        }

        private static int RowsOf(int count, int perRow) => (int)(((long)count + perRow - 1) / perRow);

        public Size Size => Count == 0 ? default : new Size(Math.Min(Count, PerRow) * Step - GapOf(Step), RowsOf(Count, PerRow) * (RowHeight + RowGap) - RowGap);

        /// <summary>The place of a bar, its foot on the row's lower edge.</summary>
        public Rect PlaceOf(int index, CheckResult result)
        {
            var height = result switch { CheckResult.Problem => 28.0, CheckResult.Note => 20.0, _ => 12.0 };
            var (row, column) = Math.DivRem(index, PerRow);
            return new Rect(column * Step, row * (RowHeight + RowGap) + RowHeight - height, Step - GapOf(Step), height);
        }

        /// <summary>The bar at a point: its whole column counts, a bar alone is too thin to hit. -1: none.</summary>
        public int IndexAt(Point at)
        {
            var column = (int)(at.X / Step);
            var index = (int)(at.Y / (RowHeight + RowGap)) * PerRow + column;
            return at.X < 0 || at.Y < 0 || column >= PerRow || index >= Count ? -1 : index;
        }
    }

    protected override Size MeasureOverride(Size availableSize) => (_grid = BarGrid.For(Bars?.Count ?? 0, availableSize.Width)).Size;

    protected override void OnRender(DrawingContext drawing)
    {
        if (Bars is not { Count: > 0 } bars) return;
        // The gaps belong to the bars beside them: without a background the pointer would fall through.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var outline = new Pen((Brush)GetValue(UnreadBrushProperty), 1);
        for (var i = 0; i < bars.Count; i++)
        {
            var place = _grid.PlaceOf(i, bars[i].Result);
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

    private int At(MouseEventArgs e) => _grid.IndexAt(e.GetPosition(this));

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
        _tip.PlacementRectangle = _grid.PlaceOf(index, CheckResult.Problem);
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
