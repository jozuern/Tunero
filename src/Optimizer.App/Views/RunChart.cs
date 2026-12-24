using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.Core.Measure;

namespace Optimizer.App.Views;

/// <summary>
/// The chart of a benchmark comparison (<see cref="RunPlot"/>): every run of A and B as a dot on one scale, the mean as an
/// upright line, and below them where the real difference lies as a bar around 0. <see cref="Description"/> says the same in
/// words, for screen readers.
/// </summary>
public sealed class RunChart : FrameworkElement
{
    private const double RowHeight = 28, AxisHeight = 24, Gap = 8, LabelWidth = 96, RightMargin = 24, Dot = 4;

    public static readonly DependencyProperty PlotProperty = DependencyProperty.Register(nameof(Plot), typeof(RunPlot), typeof(RunChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string), typeof(RunChart),
        new FrameworkPropertyMetadata(""));

    /// <summary>The name of the row with the difference, in the app's language.</summary>
    public static readonly DependencyProperty DifferenceLabelProperty = DependencyProperty.Register(nameof(DifferenceLabel), typeof(string), typeof(RunChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    private static DependencyProperty Theme(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(RunChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty TextBrushProperty = Theme("TextBrush"), QuietBrushProperty = Theme("QuietBrush"),
        AccentBrushProperty = Theme("AccentBrush"), AxisBrushProperty = Theme("AxisBrush");

    public RunChart()
    {
        SetResourceReference(TextBrushProperty, "TextFillColorPrimaryBrush");
        SetResourceReference(QuietBrushProperty, "TextFillColorSecondaryBrush");
        SetResourceReference(AccentBrushProperty, "AccentFillColorDefaultBrush");
        SetResourceReference(AxisBrushProperty, "ControlStrongStrokeColorDefaultBrush");
    }

    public RunPlot? Plot
    {
        get => (RunPlot?)GetValue(PlotProperty);
        set => SetValue(PlotProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string DifferenceLabel
    {
        get => (string)GetValue(DifferenceLabelProperty);
        set => SetValue(DifferenceLabelProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        if (Plot is not { } plot) return default;
        var height = 2 * RowHeight + AxisHeight + (plot.Difference is null ? 0 : Gap + RowHeight + AxisHeight);
        return new Size(double.IsInfinity(available.Width) ? 480 : available.Width, height);
    }

    /// <summary>Where a value lies between the two ends of a scale.</summary>
    internal static double Place(double value, double min, double max, double left, double right) =>
        left + Math.Clamp((value - min) / (max - min), 0, 1) * (right - left);

    protected override void OnRender(DrawingContext dc)
    {
        if (Plot is not { } plot || Get(TextBrushProperty) is not { } text || Get(QuietBrushProperty) is not { } quiet
            || Get(AccentBrushProperty) is not { } accent || Get(AxisBrushProperty) is not { } axis) return;
        double left = LabelWidth, right = ActualWidth - RightMargin;
        if (right - left < 40) return;
        var line = new Pen(axis, 1);
        line.Freeze();

        Row("A", plot.Before, quiet, 0);
        Row("B", plot.After, accent, RowHeight);
        var y = 2 * RowHeight;
        Axis(y, [(plot.Min, Number(plot.Min)), ((plot.Min + plot.Max) / 2, Number((plot.Min + plot.Max) / 2)), (plot.Max, $"{Number(plot.Max)} FPS")], plot.Min, plot.Max);
        if (plot.Difference is not { } d) return;

        y += AxisHeight + Gap;
        var middle = y + RowHeight / 2;
        Label(DifferenceLabel, y);
        double end = plot.PercentEnd, zero = Place(0, -end, end, left, right);
        dc.DrawLine(line, new Point(Math.Round(zero) + 0.5, y), new Point(Math.Round(zero) + 0.5, y + RowHeight));
        double low = Place(d.Low, -end, end, left, right), high = Place(d.High, -end, end, left, right), change = Place(d.Change, -end, end, left, right);
        dc.PushOpacity(0.4);
        dc.DrawRoundedRectangle(accent, null, new Rect(low, middle - 5, Math.Max(2, high - low), 10), 4, 4);
        dc.Pop();
        dc.DrawRectangle(accent, null, new Rect(change - 1, middle - 9, 2, 18));
        Axis(y + RowHeight, [(-end, Percent(-end)), (0, Percent(0)), (end, Percent(end))], -end, end);

        void Row(string name, IReadOnlyList<double> runs, Brush brush, double top)
        {
            Label(name, top);
            if (runs.Count == 0) return;
            var center = top + RowHeight / 2;
            foreach (var run in runs)
            {
                var at = new Point(Place(run, plot.Min, plot.Max, left, right), center);
                dc.DrawEllipse(brush, null, at, Dot, Dot);
            }
            dc.DrawRectangle(brush, null, new Rect(Place(runs.Average(), plot.Min, plot.Max, left, right) - 1, center - 10, 2, 20));
        }
        void Label(string name, double top)
        {
            var label = Text(name, text);
            label.MaxTextWidth = LabelWidth - 12;
            label.MaxLineCount = 1;
            label.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(label, new Point(0, top + (RowHeight - label.Height) / 2));
        }
        void Axis(double top, (double Value, string Text)[] marks, double min, double max)
        {
            dc.DrawLine(line, new Point(left, top + 0.5), new Point(right, top + 0.5));
            foreach (var (value, name) in marks)
            {
                var x = Place(value, min, max, left, right);
                dc.DrawLine(line, new Point(Math.Round(x) + 0.5, top), new Point(Math.Round(x) + 0.5, top + 4));
                var label = Text(name, quiet);
                dc.DrawText(label, new Point(Math.Min(x - label.Width / 2, ActualWidth - label.Width), top + 5));
            }
        }
    }

    private Brush? Get(DependencyProperty brush) => GetValue(brush) as Brush;

    private static string Number(double value) => Loc.Instance.Format("{0:0.##}", value);

    private static string Percent(double value) => Loc.Instance.Format("{0:+0.##;-0.##;0} %", value);

    private FormattedText Text(string text, Brush brush) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(RunChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(RunChart);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetNameCore() => ((RunChart)Owner).Description;
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
    }
}
