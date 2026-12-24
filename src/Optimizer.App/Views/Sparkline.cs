using System.Windows;
using System.Windows.Media;
using Optimizer.Core.Measure;

namespace Optimizer.App.Views;

/// <summary>
/// The last two minutes of one live reading as a line on a fixed scale. The newest value is at the right edge and the line
/// grows to the left; a gap (NaN) is time in which nothing was read. It is drawn only when a new value came and the window
/// is not minimized. Decoration for the number above it: screen readers get the value and the peak as text.
/// With <see cref="IsWhole"/> it shows a finished recording from edge to edge, with its spikes as marks.
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    /// <summary>Two minutes of readings every two seconds.</summary>
    public const int Points = 60;

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, (d, _) => ((Sparkline)d).Redraw()));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(0.0, (d, _) => ((Sparkline)d).Redraw()));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(100.0, (d, _) => ((Sparkline)d).Redraw()));

    public static readonly DependencyProperty IsWholeProperty = DependencyProperty.Register(nameof(IsWhole), typeof(bool), typeof(Sparkline),
        new FrameworkPropertyMetadata(false, (d, _) => ((Sparkline)d).Redraw()));

    public static readonly DependencyProperty MarksProperty = DependencyProperty.Register(nameof(Marks), typeof(IReadOnlyList<PlayMark>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, (d, _) => ((Sparkline)d).Redraw()));

    private static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register("MarkBrush", typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register("LineBrush", typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty BaseBrushProperty = DependencyProperty.Register("BaseBrush", typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private Window? _window;
    private bool _stale;

    public Sparkline()
    {
        SetResourceReference(LineBrushProperty, "AccentFillColorDefaultBrush");
        SetResourceReference(BaseBrushProperty, "DividerStrokeColorDefaultBrush");
        SetResourceReference(MarkBrushProperty, "SystemFillColorCautionBrush");
        IsHitTestVisible = false;
        Loaded += (_, _) =>
        {
            if (_window is not null) _window.StateChanged -= WindowStateChanged;
            _window = Window.GetWindow(this);
            if (_window is not null) _window.StateChanged += WindowStateChanged;
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null) _window.StateChanged -= WindowStateChanged;
            _window = null;
        };
    }

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>The values are the whole of something: the first one is at the left edge, however many there are.</summary>
    public bool IsWhole
    {
        get => (bool)GetValue(IsWholeProperty);
        set => SetValue(IsWholeProperty, value);
    }

    /// <summary>Single moments far above the line, each drawn from the ground up to its value.</summary>
    public IReadOnlyList<PlayMark>? Marks
    {
        get => (IReadOnlyList<PlayMark>?)GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    private void Redraw()
    {
        if (_window?.WindowState == WindowState.Minimized) _stale = true;
        else InvalidateVisual();
    }

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        if (!_stale || _window?.WindowState == WindowState.Minimized) return;
        _stale = false;
        InvalidateVisual();
    }

    /// <summary>
    /// The points of the line in a field of this size, one list per stretch without a gap. A value outside the scale stays
    /// on its edge.
    /// </summary>
    /// <param name="points">So many values fill the width.</param>
    internal static IReadOnlyList<IReadOnlyList<Point>> Lines(IReadOnlyList<double> values, double minimum, double maximum, double width, double height, int points = Points)
    {
        var lines = new List<IReadOnlyList<Point>>();
        var line = new List<Point>();
        var span = maximum > minimum ? maximum - minimum : 1;
        for (var i = 0; i < values.Count; i++)
        {
            if (double.IsNaN(values[i]))
            {
                if (line.Count > 0) lines.Add(line);
                line = [];
                continue;
            }
            line.Add(new Point(width - (values.Count - 1 - i) * width / Math.Max(1, points - 1), height - Math.Clamp((values[i] - minimum) / span, 0, 1) * height));
        }
        if (line.Count > 0) lines.Add(line);
        return lines;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 4) return;
        if (GetValue(BaseBrushProperty) is Brush ground) dc.DrawRectangle(ground, null, new Rect(0, height - 1, width, 1));
        if (GetValue(LineBrushProperty) is not Brush brush || Values is not { Count: > 0 } values) return;
        var pen = new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), 4, 4));
        // Half the line's width stays inside at the top, the ground line free at the bottom.
        dc.PushTransform(new TranslateTransform(0, 1));
        if (GetValue(MarkBrushProperty) is Brush color)
            foreach (var mark in Marks ?? [])
            {
                var top = (height - 3) * (1 - Math.Clamp((mark.Ms - Minimum) / Math.Max(1, Maximum - Minimum), 0, 1));
                dc.DrawRectangle(color, null, new Rect(Math.Clamp(mark.Place * width - 1, 0, Math.Max(0, width - 2)), top, 2, height - 2 - top));
            }
        foreach (var line in Lines(values, Minimum, Maximum, width, height - 3, IsWhole ? values.Count : Points))
        {
            if (line.Count == 1)
            {
                dc.DrawEllipse(brush, null, new Point(line[0].X - 1.5, line[0].Y), 1.5, 1.5);
                continue;
            }
            dc.PushOpacity(0.12);
            dc.DrawGeometry(brush, null, Shape(line, height));
            dc.Pop();
            dc.DrawGeometry(null, pen, Shape(line, null));
        }
        dc.Pop();
        dc.Pop();
    }

    /// <param name="ground">Closed down to here: the area under the line.</param>
    private static StreamGeometry Shape(IReadOnlyList<Point> line, double? ground)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(ground is { } y ? new Point(line[0].X, y) : line[0], ground is not null, ground is not null);
            g.PolyLineTo(ground is { } bottom ? [.. line, new Point(line[^1].X, bottom)] : [.. line], ground is null, true);
        }
        shape.Freeze();
        return shape;
    }
}
