using System.Windows;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// How full a drive is, as one bar: the used part, at its end what the selected cleanup would free, and a line where the
/// free space the user wants begins. Drawn, not built from controls, and not told to screen readers: the text beside it says
/// the same in numbers.
/// </summary>
public sealed class SpaceBar : FrameworkElement
{
    private const double Bar = 8, Overhang = 3, MinPart = 3;

    public static readonly DependencyProperty TotalProperty = Number(nameof(Total));
    public static readonly DependencyProperty FreeProperty = Number(nameof(Free));
    public static readonly DependencyProperty SelectedProperty = Number(nameof(Selected));
    public static readonly DependencyProperty GoalProperty = Number(nameof(Goal));
    public static readonly DependencyProperty LowProperty = DependencyProperty.Register(nameof(Low), typeof(bool), typeof(SpaceBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty TrackBrushProperty = Brush("TrackBrush");
    private static readonly DependencyProperty UsedBrushProperty = Brush("UsedBrush");
    private static readonly DependencyProperty LowBrushProperty = Brush("LowBrush");
    private static readonly DependencyProperty SelectedBrushProperty = Brush("SelectedBrush");
    private static readonly DependencyProperty GoalBrushProperty = Brush("GoalBrush");

    private static DependencyProperty Number(string name) => DependencyProperty.Register(name, typeof(long), typeof(SpaceBar),
        new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));

    private static DependencyProperty Brush(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(SpaceBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public SpaceBar()
    {
        Height = Bar + 2 * Overhang;
        IsHitTestVisible = false;
        // References, as {DynamicResource}: a theme switch draws the bar again.
        SetResourceReference(TrackBrushProperty, "ControlStrongFillColorDisabledBrush");
        SetResourceReference(UsedBrushProperty, "ControlStrongFillColorDefaultBrush");
        SetResourceReference(LowBrushProperty, "SystemFillColorCautionBrush");
        SetResourceReference(SelectedBrushProperty, "AccentFillColorDefaultBrush");
        SetResourceReference(GoalBrushProperty, "TextFillColorPrimaryBrush");
    }

    /// <summary>Bytes of the drive; 0: nothing is drawn.</summary>
    public long Total { get => (long)GetValue(TotalProperty); set => SetValue(TotalProperty, value); }
    public long Free { get => (long)GetValue(FreeProperty); set => SetValue(FreeProperty, value); }

    /// <summary>Bytes of this drive the selection would free.</summary>
    public long Selected { get => (long)GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }

    /// <summary>Free bytes the user wants; 0: no line.</summary>
    public long Goal { get => (long)GetValue(GoalProperty); set => SetValue(GoalProperty, value); }

    /// <summary>Almost full: the used part in the caution color.</summary>
    public bool Low { get => (bool)GetValue(LowProperty); set => SetValue(LowProperty, value); }

    /// <summary>
    /// The right end of the used part that stays, of the part the selection frees, and the goal line, in pixels. What the
    /// selection frees keeps a few pixels, however large the drive is; the goal is null without one, or beyond the drive.
    /// </summary>
    internal static (double Stays, double Used, double? Goal) Layout(double width, long total, long free, long selected, long goal)
    {
        if (total <= 0 || width <= 0) return (0, 0, null);
        var used = Math.Clamp((double)(total - free) / total, 0, 1) * width;
        var part = selected <= 0 ? 0 : Math.Min(used, Math.Max(MinPart, (double)selected / total * width));
        return (used - part, used, goal > 0 && goal < total ? (1 - (double)goal / total) * width : null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Total <= 0 || ActualWidth <= 0) return;
        var (stays, used, goal) = Layout(ActualWidth, Total, Free, Selected, Goal);
        dc.PushClip(new RectangleGeometry(new Rect(0, Overhang, ActualWidth, Bar), Bar / 2, Bar / 2));
        dc.DrawRectangle((Brush?)GetValue(TrackBrushProperty), null, new Rect(0, Overhang, ActualWidth, Bar));
        dc.DrawRectangle((Brush?)GetValue(Low ? LowBrushProperty : UsedBrushProperty), null, new Rect(0, Overhang, stays, Bar));
        if (used > stays) dc.DrawRectangle((Brush?)GetValue(SelectedBrushProperty), null, new Rect(stays, Overhang, used - stays, Bar));
        dc.Pop();
        if (goal is { } x) dc.DrawRectangle((Brush?)GetValue(GoalBrushProperty), null, new Rect(Math.Clamp(Math.Round(x) - 1, 0, Math.Max(0, ActualWidth - 2)), 0, 2, Bar + 2 * Overhang));
    }
}
