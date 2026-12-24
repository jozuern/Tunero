using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>
/// The last starts of Windows as bars, the newest on the right, from 0 seconds up. The number stands over the newest and
/// the longest one; every other bar says its own in a tooltip. <see cref="Description"/> says all of them for screen
/// readers.
/// </summary>
public sealed class BootChart : FrameworkElement
{
    private const double PlotHeight = 88, LabelHeight = 20, BarWidth = 20, Gap = 12, Corner = 4;

    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(nameof(Bars), typeof(IReadOnlyList<BootBar>), typeof(BootChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string), typeof(BootChart),
        new FrameworkPropertyMetadata(""));

    private static DependencyProperty Theme(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(BootChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty TextBrushProperty = Theme("TextBrush"), QuietBrushProperty = Theme("QuietBrush"),
        AccentBrushProperty = Theme("AccentBrush"), AxisBrushProperty = Theme("AxisBrush");

    /// <summary>The bar under the pointer, whose tooltip is open.</summary>
    private int _pointed = -1;

    public BootChart()
    {
        SetResourceReference(TextBrushProperty, "TextFillColorPrimaryBrush");
        SetResourceReference(QuietBrushProperty, "ControlStrongFillColorDefaultBrush");
        SetResourceReference(AccentBrushProperty, "AccentFillColorDefaultBrush");
        SetResourceReference(AxisBrushProperty, "DividerStrokeColorDefaultBrush");
        HorizontalAlignment = HorizontalAlignment.Left;
        SnapsToDevicePixels = true;
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 0);
    }

    public IReadOnlyList<BootBar>? Bars
    {
        get => (IReadOnlyList<BootBar>?)GetValue(BarsProperty);
        set => SetValue(BarsProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    protected override Size MeasureOverride(Size available) => Bars is not { Count: > 0 } bars ? default
        : new Size(bars.Count * (BarWidth + Gap) + Gap, LabelHeight + PlotHeight + 1);

    protected override void OnRender(DrawingContext dc)
    {
        if (Bars is not { Count: > 0 } bars || GetValue(TextBrushProperty) is not Brush text || GetValue(QuietBrushProperty) is not Brush quiet
            || GetValue(AccentBrushProperty) is not Brush accent || GetValue(AxisBrushProperty) is not Brush axis) return;
        // The whole area answers the pointer, not only the bars: a short bar is hard to hit.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var bottom = LabelHeight + PlotHeight;
        var longest = bars.Max(b => b.Seconds);
        for (var i = 0; i < bars.Count; i++)
        {
            var height = Math.Max(2, bars[i].Seconds / longest * PlotHeight);
            var left = Gap + i * (BarWidth + Gap);
            // Round at the top only: the lower corners lie under the base line and are cut off with it.
            dc.PushClip(new RectangleGeometry(new Rect(left, bottom - height, BarWidth, height)));
            dc.DrawRoundedRectangle(bars[i].Since ? accent : quiet, null, new Rect(left, bottom - height, BarWidth, height + Corner), Corner, Corner);
            dc.Pop();
            if (i != bars.Count - 1 && i != Longest(bars)) continue;
            var label = new FormattedText(Math.Round(bars[i].Seconds).ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(label, new Point(left + (BarWidth - label.Width) / 2, bottom - height - label.Height - 2));
        }
        dc.DrawRectangle(axis, null, new Rect(0, bottom, ActualWidth, 1));
    }

    /// <summary>The newest of the longest bars.</summary>
    internal static int Longest(IReadOnlyList<BootBar> bars)
    {
        var at = 0;
        for (var i = 1; i < bars.Count; i++)
            if (bars[i].Seconds >= bars[at].Seconds) at = i;
        return at;
    }

    /// <summary>The bar whose column (with half of the gap on each side) holds this place; -1 for none.</summary>
    internal static int BarAt(double x, int count)
    {
        var i = (int)Math.Floor((x - Gap / 2) / (BarWidth + Gap));
        return i >= 0 && i < count ? i : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = BarAt(e.GetPosition(this).X, Bars?.Count ?? 0);
        if (i == _pointed) return;
        _pointed = i;
        ToolTip = i < 0 ? null : Bars![i].Text;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(BootChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(BootChart);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetNameCore() => ((BootChart)Owner).Description;
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
    }
}
