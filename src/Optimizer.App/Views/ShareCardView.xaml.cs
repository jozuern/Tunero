using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Optimizer.Core.Reports;

namespace Optimizer.App.Views;

/// <summary>
/// The picture to share, 1200 x 675 (the size chats and forums show without cropping). Only draws the words and numbers of
/// a <see cref="ShareCard"/>; the two bars of a row start at zero and share one scale, so their lengths say what the numbers do.
/// </summary>
public partial class ShareCardView : UserControl
{
    // The runs before are gray, the runs after blue; each bar has its letter and its number beside it, so nothing depends on the color.
    private static readonly Brush Before = Frozen(0x8A, 0x8A, 0x8A), After = Frozen(0x4C, 0xC2, 0xFF), Quiet = Frozen(0xC5, 0xC5, 0xC5);

    /// <summary>The longest bar.</summary>
    private const double BarWidth = 440;

    public ShareCardView(ShareCard card)
    {
        InitializeComponent();
        // Every text is set here, not bound: the view is drawn at once, without a window that would run the bindings.
        Logo.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Tunero;component/Assets/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.MaxBy(f => f.PixelWidth);
        TitleText.Text = card.Title;
        foreach (var part in card.Parts) Parts.Children.Add(new TextBlock { Text = part, FontSize = 20, Margin = new Thickness(0, 0, 32, 4) });
        (FoundHeading.Text, FoundValue.Text, FoundLabel.Text) = (card.Found.Heading, card.Found.Value, card.Found.Label);
        (ChangedHeading.Text, ChangedValue.Text, ChangedLabel.Text) = (card.Changed.Heading, card.Changed.Value, card.Changed.Label);
        Set(FreedText, card.Freed);
        SignatureText.Text = card.Signature;
        if (card.Measured is { } measured) ShowMeasured(measured);
        else ShareTheRoom();
    }

    /// <summary>Nothing was measured: the two numbers stand side by side in the room its card would take.</summary>
    private void ShareTheRoom()
    {
        MeasuredCard.Visibility = Visibility.Collapsed;
        FirstColumn.Width = new GridLength(1, GridUnitType.Star);
        Grid.SetRowSpan(FoundCard, 3);
        Grid.SetRow(ChangedCard, 0);
        Grid.SetRowSpan(ChangedCard, 3);
        Grid.SetColumn(ChangedCard, 2);
    }

    private void ShowMeasured(ShareMeasurement measured)
    {
        MeasuredHeading.Text = measured.Heading;
        GameText.Text = measured.Game;
        Set(ChangeText, measured.Change);
        ResultText.Text = measured.Result;
        Set(RunsText, measured.Runs);
        Set(DiffersText, measured.Differs);
        var longest = measured.Rows.SelectMany(r => new[] { r.AValue, r.BValue ?? 0 }).DefaultIfEmpty(0).Max();
        foreach (var row in measured.Rows)
        {
            Bars.Children.Add(new TextBlock { Text = row.Label, FontSize = 18, Foreground = Quiet, Margin = new Thickness(0, 8, 0, 4) });
            Bars.Children.Add(Bar(row.B is null ? null : "A", row.AValue / longest, row.A, row.B is null ? After : Before));
            if (row is { B: { } text, BValue: { } value }) Bars.Children.Add(Bar("B", value / longest, text, After));
        }
    }

    private static StackPanel Bar(string? name, double share, string value, Brush fill)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        if (name is not null) bar.Children.Add(new TextBlock { Text = name, Width = 24, FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
        bar.Children.Add(new Border { Width = Math.Max(4, (double.IsFinite(share) ? share : 0) * BarWidth), Height = 20, CornerRadius = new CornerRadius(0, 4, 4, 0), Background = fill, VerticalAlignment = VerticalAlignment.Center });
        bar.Children.Add(new TextBlock { Text = value, FontSize = 18, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return bar;
    }

    private static void Set(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>The picture, one pixel per layout pixel whatever the screen's scaling.</summary>
    public static BitmapSource Render(ShareCard card)
    {
        var view = Lay(card);
        var picture = new RenderTargetBitmap(ShareCard.Width, ShareCard.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(view);
        // Without the alpha channel: some programs paste a picture with one onto black.
        var opaque = new FormatConvertedBitmap(picture, PixelFormats.Bgr24, null, 0);
        opaque.Freeze();
        return opaque;
    }

    /// <summary>The view with its places decided, not on screen.</summary>
    internal static ShareCardView Lay(ShareCard card)
    {
        var view = new ShareCardView(card) { Language = System.Windows.Markup.XmlLanguage.GetLanguage(CultureInfo.GetCultureInfo(card.Language == "de" ? "de-DE" : "en-US").IetfLanguageTag) };
        var size = new Size(ShareCard.Width, ShareCard.Height);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        return view;
    }
}
