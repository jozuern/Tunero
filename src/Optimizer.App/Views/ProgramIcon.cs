using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.Core.Apps;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace Optimizer.App.Views;

/// <summary>
/// A program's own icon in a list row, 24 x 24, read late (<see cref="ExeIcons"/>): until it is there, and for a program
/// without one, a neutral app symbol in its place, so the names stay in one line. Decoration for the name beside it:
/// screen readers get nothing from it, and it takes no clicks.
/// </summary>
public sealed class ProgramIcon : FrameworkElement
{
    private const double Side = 24;

    public static readonly DependencyProperty FileProperty = DependencyProperty.Register(nameof(File), typeof(IconFile), typeof(ProgramIcon),
        new FrameworkPropertyMetadata(null, (d, _) => ((ProgramIcon)d).FileChanged()));

    /// <summary>Shown paler: a startup entry that is turned off. Its switch says so in words.</summary>
    public static readonly DependencyProperty IsDimmedProperty = DependencyProperty.Register(nameof(IsDimmed), typeof(bool), typeof(ProgramIcon),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty NeutralBrushProperty = DependencyProperty.Register("NeutralBrush", typeof(Brush), typeof(ProgramIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty SymbolFontProperty = DependencyProperty.Register("SymbolFont", typeof(FontFamily), typeof(ProgramIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly string Neutral = SymbolRegular.AppGeneric24.GetString();

    private ImageSource? _image;
    private bool _asked;

    // At the top of a card with several lines. A default and not a value set here: one from a row's template would lose
    // against that, and a table wants the icon in the middle.
    static ProgramIcon() => VerticalAlignmentProperty.OverrideMetadata(typeof(ProgramIcon), new FrameworkPropertyMetadata(VerticalAlignment.Top, FrameworkPropertyMetadataOptions.AffectsArrange));

    public ProgramIcon()
    {
        Width = Height = Side;
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SetResourceReference(NeutralBrushProperty, "TextFillColorTertiaryBrush");
        SetResourceReference(SymbolFontProperty, "FluentSystemIcons");
        // Only rows that come on screen read their icon: a virtualized list makes no elements for the others.
        Loaded += (_, _) => Ask();
    }

    public IconFile? File
    {
        get => (IconFile?)GetValue(FileProperty);
        set => SetValue(FileProperty, value);
    }

    public bool IsDimmed
    {
        get => (bool)GetValue(IsDimmedProperty);
        set => SetValue(IsDimmedProperty, value);
    }

    /// <summary>The list reuses a row's elements for another program: the old icon goes at once.</summary>
    private void FileChanged()
    {
        _asked = false;
        _image = null;
        InvalidateVisual();
        if (IsLoaded) Ask();
    }

    private void Ask()
    {
        if (_asked || File is not { } file) return;
        _asked = true;
        ExeIcons.LoadLarge(file, image =>
        {
            if (!file.Equals(File)) return;
            _image = image;
            InvalidateVisual();
        });
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (IsDimmed) dc.PushOpacity(0.5);
        if (_image is { } image) dc.DrawImage(image, new Rect(0, 0, Side, Side));
        else if (GetValue(NeutralBrushProperty) is Brush brush && GetValue(SymbolFontProperty) is FontFamily font)
        {
            var symbol = new FormattedText(Neutral, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                Side, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(symbol, new Point((Side - symbol.Width) / 2, (Side - symbol.Height) / 2));
        }
        if (IsDimmed) dc.Pop();
    }
}
